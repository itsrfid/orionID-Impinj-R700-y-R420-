using Impinj.OctaneSdk;
using ImpinjMiddleware.Config;
using ImpinjMiddleware.Database;
using ImpinjMiddleware.Models;
using ImpinjMiddleware.ReaderService; // ReaderManager.TryRegisterTag
using Serilog;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace ImpinjMiddleware.ReaderService
{
    /// <summary>
    /// Wrapper para SpeedwayReader, con:
    /// - Polling con QueryTags()
    /// - De-dup global de EPC entre lectores
    /// - Reconexión automática
    /// </summary>
    public class ImpinjReaderWrapper
    {
        private const double MaxTxPowerInDbm = 33;
        private const double DefaultTxPowerInDbm = 30;
        private const int MaxRxSensitivityInDbm = -90;
        private const int DefaultRxSensitivityInDbm = -80;
       
        private readonly ImpinjReader _reader;
        private readonly object _readerSync = new();
        private bool _stopping;
        private bool _isReconnecting;
        private readonly object _lock = new();
        private readonly List<AntennaState> _antennaCache = CreateDefaultAntennaCache();
        private bool _isConnected;
        private Timer? _pollTimer;

        public ImpinjReaderWrapper(string ip)
        {
            _reader = new ImpinjReader();
            Ip = ip;
        }

        public string Ip { get; }
        public bool IsConnected => _isConnected;
        public DateTime? LastRead { get; private set; }

        public void Connect()
        {
            _stopping = false;

            Log.Information("Intentando conectar con el lector {Ip}", Ip);

            if (!ConnectInternal())
            {
                Log.Error("No se pudo establecer conexión inicial con el lector {Ip}.", Ip);
            }
        }

        /// <summary>
        /// Conecta y configura el lector:
        /// - Conecta a la IP
        /// - Aplica Settings básicos de reporte
        /// - Inicia lectura continua y polling con QueryTags()
        /// </summary>
        private bool ConnectInternal()
        {
            try
            {
                lock (_readerSync)
                {
                    // Si venimos de una conexión previa, intentamos cerrar
                    if (_isConnected)
                    {
                        try { _reader.Disconnect(); } catch { /* ignoramos */ }
                        _isConnected = false;
                    }

                    // Eventos de conexión
                    _reader.ConnectionLost -= OnDisconnected;
                    _reader.ConnectionLost += OnDisconnected;
                    _reader.TagsReported -= OnTagsReported;
                    _reader.TagsReported += OnTagsReported;

                    // Conexión
                    _reader.Connect(Ip);
                    _isConnected = true;

                    _reader.ApplyDefaultSettings();

                    // En lectores legacy como R420 conviene partir de la configuración
                    // actual del equipo para no introducir parámetros custom que su firmware no soporte.
                    Settings settings = _reader.QuerySettings();

                    // Config de reporte
                    settings.Report.Mode = ReportMode.WaitForQuery;
                    settings.Report.IncludeAntennaPortNumber = true;
                    settings.Report.IncludeFirstSeenTime = true;

                    EnsureAntennaPorts(settings);
                    ApplyConfiguredAntennaDefaults(settings);
                    _reader.ApplySettingsWithoutFactoryReset(settings);
                    RefreshAntennaCache(settings);
                    _reader.Start();
                }

                // Arrancamos Polling con QueryTags
                StartPolling();

                Log.Information("Lector {Ip} conectado y configurado correctamente.", Ip);
                return true;
            }
            catch (OctaneSdkException ex)
            {
                Log.Error(ex, "Error de Octane SDK al conectar/configurar lector {Ip}", Ip);
                _isConnected = false;
                return false;
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error inesperado al conectar/configurar lector {Ip}", Ip);
                _isConnected = false;
                return false;
            }
        }

        /// <summary>
        /// Arranca el Timer que solicita al lector los tags acumulados con QueryTags().
        /// </summary>
        private void StartPolling()
        {
            _pollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            _pollTimer?.Dispose();
            _pollTimer = null;

            int intervalMs = AppSettings.ReaderPollingInterval;

            _pollTimer = new Timer(_ => PollTags(), null, 0, intervalMs);

            Log.Information(
                "Polling de tags iniciado para el lector {Ip} (intervalo: {Interval} ms)",
                Ip,
                intervalMs
            );
        }

        /// <summary>
        /// Método llamado por el Timer; solicita el buffer acumulado del lector con QueryTags().
        /// Las lecturas se procesan de manera asíncrona en OnTagsReported.
        /// </summary>
        private void PollTags()
        {
            if (_stopping)
                return;

            try
            {
                if (!_isConnected)
                {
                    HandleConnectionLost("Reader no conectado en PollTags");
                    return;
                }

                lock (_readerSync)
                {
                    _reader.QueryTags();
                }
            }
            catch (OctaneSdkException ex)
            {
                Log.Error(ex, "Error de Octane SDK leyendo tags desde el lector {Ip}", Ip);
                HandleConnectionLost("OctaneSdkException en PollTags");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error inesperado leyendo tags desde el lector {Ip}", Ip);
                HandleConnectionLost("Exception general en PollTags");
            }
        }

        private void OnTagsReported(ImpinjReader reader, TagReport report)
        {
            try
            {
                if (_stopping || !_isConnected || report?.Tags == null || report.Tags.Count == 0)
                    return;

                foreach (Tag tag in report.Tags)
                {
                    string epc = NormalizeEpc(tag.Epc);

                    if (!ReaderManager.TryRegisterTag(epc, Ip))
                    {
                        Log.Debug("Tag {Epc} ignorado o ya registrado recientemente por el lector {Ip}", epc, Ip);
                        continue;
                    }

                    LastRead = DateTime.Now;

                    var tagRead = new TagRead
                    {
                        Tag = epc,
                        ReadTime = DateTime.Now,
                        Antenna = tag.AntennaPortNumber,
                        ReaderIp = Ip
                    };

                    TagRepository.InsertTag(tagRead);
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error inesperado procesando reporte de tags del lector {Ip}", Ip);
            }
        }

        /// <summary>
        /// Obtiene un snapshot de las 4 antenas desde el cache local para exponerlo en la API y en el dashboard.
        /// Evita consultar QuerySettings() en caliente mientras el lector está leyendo tags.
        /// </summary>
        public IReadOnlyList<AntennaState> GetAntennaStates()
        {
            lock (_antennaCache)
            {
                return _antennaCache
                    .OrderBy(a => a.PortNumber)
                    .Select(a => new AntennaState
                    {
                        PortNumber = a.PortNumber,
                        IsEnabled = a.IsEnabled,
                        TxPowerInDbm = a.TxPowerInDbm,
                        RxSensitivityInDbm = a.RxSensitivityInDbm
                    })
                    .ToList();
            }
        }

        /// <summary>
        /// Actualiza el estado, potencia y sensibilidad de una antena específica del lector actual.
        /// </summary>
        public (bool Success, string Message, IReadOnlyList<AntennaState>? Antennas) UpdateAntennaConfig(
            int portNumber,
            bool? isEnabled,
            double? txPowerInDbm,
            int? rxSensitivityInDbm)
        {
            if (portNumber < 1 || portNumber > 4)
                return (false, "El número de antena debe estar entre 1 y 4.", null);

            if (!_isConnected)
                return (false, $"El lector {Ip} no está conectado.", GetAntennaStates());

            if (txPowerInDbm.HasValue && (txPowerInDbm.Value < 10.0 || txPowerInDbm.Value > MaxTxPowerInDbm))
                return (false, $"La potencia debe estar entre 10 y {MaxTxPowerInDbm} dBm.", GetAntennaStates());

            if (rxSensitivityInDbm.HasValue && (rxSensitivityInDbm.Value > -30 || rxSensitivityInDbm.Value < MaxRxSensitivityInDbm))
                return (false, $"La sensibilidad debe estar entre -30 y {MaxRxSensitivityInDbm} dBm.", GetAntennaStates());

            try
            {
                lock (_readerSync)
                {
                    var settings = _reader.QuerySettings();
                    EnsureAntennaPorts(settings);

                    var antenna = settings.Antennas
                        .Cast<AntennaConfig>()
                        .FirstOrDefault(a => a.PortNumber == portNumber);
                    if (antenna == null)
                    {
                        antenna = new AntennaConfig { PortNumber = (ushort)portNumber };
                        settings.Antennas.Add(antenna);
                    }

                    if (isEnabled.HasValue)
                        antenna.IsEnabled = isEnabled.Value;

                    if (txPowerInDbm.HasValue)
                        antenna.TxPowerInDbm = txPowerInDbm.Value;

                    if (rxSensitivityInDbm.HasValue)
                        antenna.RxSensitivityInDbm = rxSensitivityInDbm.Value;

                    _reader.ApplySettings(settings);
                    AppSettings.SaveAntennaDefaultsForReader(Ip, BuildAntennaDefaults(settings));
                    RefreshAntennaCache(settings);
                }

                Log.Information(
                    "Configuración actualizada y persistida para lector {Ip}, antena {Port}. Enabled={Enabled}, Tx={Tx}, Rx={Rx}",
                    Ip,
                    portNumber,
                    isEnabled,
                    txPowerInDbm,
                    rxSensitivityInDbm);

                return (true, "Configuración de antena actualizada correctamente.", GetAntennaStates());
            }
            catch (OctaneSdkException ex)
            {
                Log.Error(ex, "Error del SDK al actualizar la antena {Port} del lector {Ip}", portNumber, Ip);
                return (false, $"El lector rechazó la configuración de la antena ({ex.Message}).", GetAntennaStates());
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error inesperado al actualizar la antena {Port} del lector {Ip}", portNumber, Ip);
                return (false, "Ocurrió un error inesperado al guardar la antena.", GetAntennaStates());
            }
        }

        /// <summary>
        /// Crea un estado base para las 4 antenas cuando aún no hay configuración consultada del lector.
        /// </summary>
        private static List<AntennaState> CreateDefaultAntennaCache()
        {
            return Enumerable.Range(1, 4)
                .Select(port => new AntennaState
                {
                    PortNumber = port,
                    IsEnabled = false,
                    TxPowerInDbm = 0,
                    RxSensitivityInDbm = (int)DefaultRxSensitivityInDbm
                })
                .ToList();
        }

        /// <summary>
        /// Normaliza el EPC para persistirlo de forma consistente en la base:
        /// mayúsculas y sin espacios, evitando depender del formato visual de ToString().
        /// </summary>
        private static string NormalizeEpc(object? epc)
        {
            if (epc == null)
                return string.Empty;

            var rawValue = epc.ToString();

            if (string.IsNullOrWhiteSpace(rawValue))
                return string.Empty;

            return string.Concat(rawValue.Where(c => !char.IsWhiteSpace(c))).ToUpperInvariant();
        }

        /// <summary>
        /// Garantiza que siempre existan 4 antenas configurables dentro de los settings del lector.
        /// </summary>
        private static void EnsureAntennaPorts(Settings settings)
        {
            for (var port = 1; port <= 4; port++)
            {
                if (settings.Antennas.Cast<AntennaConfig>().Any(a => a.PortNumber == port))
                    continue;

                settings.Antennas.Add(new AntennaConfig
                {
                    PortNumber = (ushort)port,
                    IsEnabled = false,
                    TxPowerInDbm = 0,
                    RxSensitivityInDbm = DefaultRxSensitivityInDbm
                });
            }
        }

        /// <summary>
        /// Sobrescribe la configuración del lector con los valores por defecto definidos en appsettings.json.
        /// Si no hay una entrada para una IP concreta, usa la configuración global.
        /// </summary>
        private void ApplyConfiguredAntennaDefaults(Settings settings)
        {
            var configuredAntennas = AppSettings.GetAntennaDefaultsForReader(Ip);
            if (configuredAntennas.Count == 0)
                return;

            foreach (var configuredAntenna in configuredAntennas.Where(a => a.PortNumber >= 1 && a.PortNumber <= 4))
            {
                var antenna = settings.Antennas
                    .Cast<AntennaConfig>()
                    .FirstOrDefault(a => a.PortNumber == configuredAntenna.PortNumber);

                if (antenna == null)
                {
                    antenna = new AntennaConfig { PortNumber = (ushort)configuredAntenna.PortNumber };
                    settings.Antennas.Add(antenna);
                }

                // Siempre aplicamos el estado habilitada/deshabilitada definido en configuración.
                antenna.IsEnabled = configuredAntenna.IsEnabled;

                // Solo forzamos potencia y sensibilidad si la antena queda habilitada.
                if (configuredAntenna.IsEnabled)
                {
                    antenna.TxPowerInDbm = configuredAntenna.TxPowerInDbm;
                    antenna.RxSensitivityInDbm = configuredAntenna.RxSensitivityInDbm;
                }

                Log.Information(
                    "Aplicando defaults desde appsettings.json al lector {Ip}, antena {Port}: Enabled={Enabled}, Tx={Tx}, Rx={Rx}",
                    Ip,
                    configuredAntenna.PortNumber,
                    configuredAntenna.IsEnabled,
                    configuredAntenna.TxPowerInDbm,
                    configuredAntenna.RxSensitivityInDbm);
            }
        }

        /// <summary>
        /// Actualiza la caché local de antenas para poder responder aunque el lector se desconecte temporalmente.
        /// </summary>
        private void RefreshAntennaCache(Settings settings)
        {
            var configuredAntennas = AppSettings.GetAntennaDefaultsForReader(Ip);

            lock (_antennaCache)
            {
                _antennaCache.Clear();

                foreach (var port in Enumerable.Range(1, 4))
                {
                    // Buscamos la configuración que vino del appsettings para este puerto
                    var configJson = configuredAntennas.FirstOrDefault(a => a.PortNumber == port);

                    // Buscamos lo que realmente quedó en el objeto settings del lector
                    var antenna = settings.Antennas
                        .Cast<AntennaConfig>()
                        .FirstOrDefault(a => a.PortNumber == port);

                    _antennaCache.Add(new AntennaState
                    {
                        PortNumber = port,
                        // Si está en el JSON usamos ese estado, si no, lo que diga el lector u opcionalmente false
                        IsEnabled = configJson?.IsEnabled ?? antenna?.IsEnabled ?? false,

                        // Si la antena está habilitada, mostramos su potencia real. Si está apagada, mostramos 0 o su valor del JSON.
                        TxPowerInDbm = (configJson?.IsEnabled == true)
                            ? (antenna?.TxPowerInDbm ?? configJson.TxPowerInDbm)
                            : (configJson?.TxPowerInDbm ?? 0.0),

                        RxSensitivityInDbm = (configJson?.IsEnabled == true)
                            ? (int)Math.Round(antenna?.RxSensitivityInDbm ?? configJson.RxSensitivityInDbm)
                            : (configJson?.RxSensitivityInDbm ?? -80)
                    });
                }
            }
        }
        /// <summary>
        /// Construye una lista de configuraciones de antenas por defecto a partir de la configuración actual del lector.
        /// </summary>
        private static List<AntennaPortDefaults> BuildAntennaDefaults(Settings settings)
        {
            return Enumerable.Range(1, 4)
                .Select(port =>
                {
                    var antenna = settings.Antennas
                        .Cast<AntennaConfig>()
                        .FirstOrDefault(a => a.PortNumber == port);

                    return new AntennaPortDefaults
                    {
                        PortNumber = port,
                        IsEnabled = antenna?.IsEnabled ?? false,
                        TxPowerInDbm = antenna?.TxPowerInDbm ?? DefaultTxPowerInDbm,
                        RxSensitivityInDbm = (int)Math.Round(antenna?.RxSensitivityInDbm ?? DefaultRxSensitivityInDbm)
                    };
                })
                .ToList();
        }


        private void OnDisconnected(ImpinjReader reader)
        {
            _isConnected = false;
            Log.Warning("Conexión perdida con el lector en la IP: {Ip}", Ip);

            // Tu lógica de reconexión
            HandleConnectionLost("Evento ConnectionLost");
        }

        private void HandleConnectionLost(string reason)
        {
            if (_stopping)
                return;

            lock (_lock)
            {
                if (_isReconnecting)
                    return;

                _isReconnecting = true;
            }

            Log.Warning(
                "Conexión perdida con el lector {Ip}. Motivo: {Reason}. Iniciando reconexión.",
                Ip,
                reason
            );

            try
            {
                _pollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
                _pollTimer?.Dispose();
                _pollTimer = null;
            }
            catch
            {
                // ignorar
            }

            Task.Run(async () =>
            {
                while (!_stopping)
                {
                    try
                    {
                        Log.Information("Reintentando conexión con el lector {Ip}...", Ip);

                        if (ConnectInternal())
                        {
                            lock (_lock)
                            {
                                _isReconnecting = false;
                            }

                            Log.Information("Reconectado correctamente al lector {Ip}", Ip);
                            break;
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.Error(ex,
                            "Error al reconectar con el lector {Ip}, reintentando en {Seconds}s",
                            Ip,
                            AppSettings.ReconnectDelaySeconds);
                    }

                    await Task.Delay(TimeSpan.FromSeconds(AppSettings.ReconnectDelaySeconds));
                }
            });
        }

        public void Disconnect()
        {
            _stopping = true;

            try
            {
                _pollTimer?.Change(Timeout.Infinite, Timeout.Infinite);
                _pollTimer?.Dispose();
                _pollTimer = null;
            }
            catch
            {
                // ignorar
            }

            try
            {
                lock (_readerSync)
                {
                    if (_isConnected)
                    {
                        try { _reader.Stop(); } catch { /* ignorar */ }
                        _reader.Disconnect();
                    }

                    _reader.TagsReported -= OnTagsReported;
                    _reader.ConnectionLost -= OnDisconnected;
                    _isConnected = false;
                }
                Log.Information("Desconectado del lector {Ip}", Ip);
            }
            catch (OctaneSdkException ex)
            {
                Log.Error(ex, "Error al desconectar del lector {Ip}", Ip);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error inesperado al desconectar del lector {Ip}", Ip);
            }
        }
    }
}
