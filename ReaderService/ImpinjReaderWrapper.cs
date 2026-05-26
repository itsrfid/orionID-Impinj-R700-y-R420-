using System;
using System.Threading;
using System.Threading.Tasks;
using Impinj.OctaneSdk;
using ImpinjMiddleware.Config;
using ImpinjMiddleware.Database;
using ImpinjMiddleware.Models;
using ImpinjMiddleware.ReaderService; // ReaderManager.TryRegisterTag
using Serilog;

namespace ImpinjMiddleware.ReaderService
{
    /// <summary>
    /// Wrapper para SpeedwayReader, con:
    /// - Polling con QueryTags(1)
    /// - De-dup global de EPC entre lectores
    /// - Reconexión automática
    /// </summary>
    public class ImpinjReaderWrapper
    {
        private readonly SpeedwayReader _reader;
        private bool _stopping;
        private bool _isReconnecting;
        private readonly object _lock = new();

        private bool _isConnected;
        private Timer? _pollTimer;

        public ImpinjReaderWrapper(string ip)
        {
            _reader = new SpeedwayReader();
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
        /// - Inicia Polling con QueryTags(1)
        /// </summary>
        private bool ConnectInternal()
        {
            try
            {
                // Si venimos de una conexión previa, intentamos cerrar
                if (_isConnected)
                {
                    try { _reader.Disconnect(); } catch { /* ignoramos */ }
                    _isConnected = false;
                }

                // Logging interno del SDK (nivel Error)
                _reader.LogLevel = Impinj.OctaneSdk.LogLevel.Error;

                // Eventos de conexión
                _reader.Connected -= OnConnected;
                _reader.Disconnected -= OnDisconnected;
                _reader.Connected += OnConnected;
                _reader.Disconnected += OnDisconnected;

                // Conexión
                _reader.Connect(Ip);
                _isConnected = true;

                // Limpia settings anteriores
                _reader.ClearSettings();

                // QueryFactorySettings es la API del SDK
                Settings settings = _reader.QueryFactorySettings();


                // Config de reporte
                settings.Report.Mode = ReportMode.WaitForQuery;
                settings.Report.IncludeAntennaPortNumber = true;
                settings.Report.IncludeFirstSeenTime = true;

                _reader.ApplySettings(settings);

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
        /// Arranca el Timer que hace Polling con QueryTags(1)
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
        /// Método llamado por el Timer; hace QueryTags(1)
        /// y mete a BD sólo EPC nuevos (de-dup global).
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

                TagReport report = _reader.QueryTags(1);

                if (report == null || report.Tags == null || report.Tags.Count == 0)
                    return;

                foreach (Tag tag in report.Tags)
                {
                    string epc = tag.Epc.ToString();

                    // De-dup global entre todos los lectores
                    if (!ReaderManager.TryRegisterTag(epc))
                        continue;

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
            catch (OctaneSdkException ex)
            {
                Log.Error(ex, "Error de Octane SDK leyendo tags desde el lector {Ip}", Ip);
                HandleConnectionLost("OctaneSdkException en PollTags");
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Error inesperado leyendo tags desde el lector {Ip}", Ip);
            }
        }

        private void OnConnected(object? sender, ConnectionChangedEventArgs e)
        {
            _isConnected = true;
            Log.Information("Evento Connected recibido para el lector {Ip}", Ip);
        }

        private void OnDisconnected(object? sender, ConnectionChangedEventArgs e)
        {
            _isConnected = false;
            Log.Warning("Evento Disconnected recibido para el lector {Ip}", Ip);
            HandleConnectionLost("Evento Disconnected");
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
                if (_isConnected)
                {
                    _reader.Disconnect();
                }

                _isConnected = false;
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
