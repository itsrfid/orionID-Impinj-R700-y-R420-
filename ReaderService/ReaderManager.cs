using ImpinjMiddleware.Config;
using ImpinjMiddleware.ReaderService;
using ImpinjMiddleware.Models;
using Serilog;

namespace ImpinjMiddleware.ReaderService
{
    public static class ReaderManager
    {
        private static readonly List<ImpinjReaderWrapper> _readers = new();
        private static readonly HashSet<string> _seenTags = new();
        private static readonly object _tagsLock = new();

        public static void StartAllReaders()
        {
            var ips = AppSettings.Configuration.GetSection("ReaderIPs").Get<string[]>();
            // Verifica si hay Ips en appsetting.json
            if (ips == null) 
            {
                Log.Warning("No se encontraron IP'S de lectores en la configuración");
                return; 
            }

            int intentos = 0;
            int exitosos = 0;

            foreach (var ip in ips.Take(AppSettings.MaxReaders))
            {
                intentos++;
                try
                {
                    Log.Information("Intentando conectar al lector con {ip}...", ip);
                    var reader = new ImpinjReaderWrapper(ip);
                    reader.Connect();

                    //Agregamos a exitoso si conecto
                    if (reader.IsConnected)
                    {
                        _readers.Add(reader);
                        exitosos++;
                        Log.Information("Lector {ip} Conectado existosamente.", ip);
                    }
                    else
                    {
                        Log.Warning("No se pudo conectar al lector con ip: {ip}", ip);
                    }
                }
                catch (Exception ex) 
                {
                    Log.Error(ex, "Error crítico al intentar conectar el lector {IP}", ip);
                }
            }

            // Reporte final real
            if (exitosos == 0 && intentos > 0)
            {
                Log.Error("Se intentaron iniciar {Intentos} lectores pero NINGUNO se conectó.", intentos);
            }
            else
            {
                Log.Information("Resumen de inicio: {Exitosos} de {Intentos} lectores iniciados correctamente.", exitosos, intentos);
            }

            //Log.Information("Se iniciaron {Count} lectores", _readers.Count);
        }

        /// <summary>
        /// De-dup por combinación de EPC y Lector.
        /// </summary>
        public static bool TryRegisterTag(string epc, string readerIp)
        {
            lock (_tagsLock)
            {
                // Creamos una llave única que combine el Tag y la IP del Lector
                // Ejemplo: "EPC123_192.168.1.100"
                string compositeKey = $"{epc}_{readerIp}";

                if (_seenTags.Contains(compositeKey))
                    return false;

                _seenTags.Add(compositeKey);
                return true;
            }
        }

        public static IEnumerable<object> GetStatuses()
        {
            var now = DateTime.Now;
            var livenessSeconds = AppSettings.ReaderLivenessSeconds;

            foreach (var r in _readers)
            {
                var lastRead = r.LastRead;
                double? secondsSinceLastRead = null;

                if (lastRead.HasValue)
                    secondsSinceLastRead = (now - lastRead.Value).TotalSeconds;

                // Determinamos cuál de los 4 estados corresponde
                string statusText;

                // 1. Estado: Reconnecting (Reconectando)
                // Nota: Si no tienes 'IsReconnecting', puedes usar una propiedad similar de tu lógica de reconexión
                if (!r.IsConnected && r.IsReconnecting)
                {
                    statusText = "Reconnection";
                }
                // 2. Estado: Offline (Desconectado)
                else if (!r.IsConnected)
                {
                    statusText = "Offline";
                }
                // 3. Estado: Online (Conectado pero sin lecturas vivas)
                else if (!lastRead.HasValue || secondsSinceLastRead.Value > livenessSeconds)
                {
                    statusText = "Online";
                }
                // 4. Estado: Operando (Conectado y leyendo activamente)
                else
                {
                    statusText = "Operando";
                }

                yield return new
                {
                    // Nos aseguramos de enviar SIEMPRE la IP configurada; si por alguna razón 
                    // r.Ip se limpia en el SDK, usamos un fallback para que el Front no lo descarte
                    ip = r.Ip,
                    isConnected = r.IsConnected,
                    status = statusText,
                    antennas = r.GetAntennaStates()
                };
            }
        }

        /// <summary>
        /// Busca un lector activo por IP para consultar o modificar sus antenas.
        /// </summary>
        public static ImpinjReaderWrapper? GetReader(string ip)
        {
            return _readers.FirstOrDefault(r =>
                string.Equals(r.Ip, ip, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Devuelve la configuración actual de antenas del lector solicitado.
        /// </summary>
        public static IReadOnlyList<AntennaState>? GetAntennaStates(string ip)
        {
            return GetReader(ip)?.GetAntennaStates();
        }

        /// <summary>
        /// Aplica cambios de una antena específica delegando la operación al wrapper del lector.
        /// </summary>
        public static (bool Success, string Message, IReadOnlyList<AntennaState>? Antennas) UpdateAntenna(
            string ip,
            int portNumber,
            AntennaUpdateRequest request)
        {
            var reader = GetReader(ip);
            if (reader == null)
                return (false, $"No se encontró un lector con IP {ip}.", null);

            return reader.UpdateAntennaSettings(
                portNumber,
                request.IsEnabled,
                request.TxPowerInDbm,
                request.RxSensitivityInDbm);
        }

        public static void DisconnectAll()
        {
            foreach (var reader in _readers)
            {
                reader.Disconnect();
            }

            _readers.Clear();

            lock (_tagsLock)
            {
                _seenTags.Clear();
            }
        }
    }
}
