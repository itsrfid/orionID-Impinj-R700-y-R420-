using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Serilog;

namespace ImpinjMiddleware.Config
{
    public static class AppSettings
    {
        private static readonly object _settingsFileLock = new();
        public static IConfigurationRoot Configuration { get; private set; } = null!;
        public static string SettingsFilePath { get; private set; } = string.Empty;

        public static string ApiUrl =>
            Configuration["ApiUrl"] ?? "http://0.0.0.0:5000";

        public static string ApiKey =>
            Configuration["ApiSettings:Key"] ?? string.Empty;

        public static string ConnectionString =>
            Configuration.GetConnectionString("DefaultConnection") ?? string.Empty;

        //Para poder cambiar el numero de lectores desde appsettigs.json
        //public static int MaxReaders =>
        //  int.TryParse(Configuration["MaxReaders"], out var value)
        //        ? value
        //        : 4;

        //Define el numero de lectores desde aqui aunque en appsettings.json lo cambie, esto con la finalidad
        //de discriminar el No. de lectores segun la licencia del usuario
        public static int MaxReaders => 9;

        public static int ReaderPollingInterval =>
            int.TryParse(Configuration["ReaderPollingInterval"], out var value)
                ? value
                : 5000;

        public static int ReaderLivenessSeconds =>
            int.TryParse(Configuration["ReaderLivenessSeconds"], out var value)
                ? value
                : 60;

        /// <summary>
        /// Segundos a esperar entre reintentos de reconexión de lector.
        /// Si no está en appsettings.json, usa 10 segundos.
        /// </summary>
        public static int ReconnectDelaySeconds =>
            int.TryParse(Configuration["ReconnectDelaySeconds"], out var value)
                ? value
                : 10;

        // (Opcional) Atajos para la sección Serilog,
        // por si en algún momento necesitamos leerlos desde otro lado.
        public static string SerilogMinimumLevel =>
            Configuration["Serilog:MinimumLevel"] ?? "Information";

        public static bool SerilogWriteToConsole =>
            bool.TryParse(Configuration["Serilog:WriteToConsole"], out var value)
                ? value
                : true;

        public static bool SerilogWriteToFile =>
            bool.TryParse(Configuration["Serilog:WriteToFile"], out var value)
                ? value
                : true;

        public static bool SerilogWriteToEventLog =>
            bool.TryParse(Configuration["Serilog:WriteToEventLog"], out var value)
                ? value
                : false;

        public static AntennaConfigurationDefaults AntennaDefaults =>
            Configuration.GetSection("AntennaDefaults").Get<AntennaConfigurationDefaults>()
            ?? new AntennaConfigurationDefaults();

        public static List<AntennaPortDefaults> GetAntennaDefaultsForReader(string ip)
        {
            var defaults = AntennaDefaults;

            var readerDefaults = defaults.Readers.FirstOrDefault(reader =>
                string.Equals(reader.Ip, ip, StringComparison.OrdinalIgnoreCase));

            if (readerDefaults?.Antennas?.Any() == true)
                return readerDefaults.Antennas;

            return defaults.Global ?? new List<AntennaPortDefaults>();
        }

        public static void SaveAntennaDefaultsForReader(string ip, IEnumerable<AntennaPortDefaults> antennas)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(ip);
            ArgumentNullException.ThrowIfNull(antennas);

            lock (_settingsFileLock)
            {
                var settingsPath = SettingsFilePath;
                if (string.IsNullOrWhiteSpace(settingsPath))
                    throw new InvalidOperationException("La ruta de appsettings.json no está inicializada.");

                JsonObject root;
                if (File.Exists(settingsPath))
                {
                    var json = File.ReadAllText(settingsPath);
                    root = JsonNode.Parse(
                        json,
                        documentOptions: new JsonDocumentOptions
                        {
                            CommentHandling = JsonCommentHandling.Skip,
                            AllowTrailingCommas = true
                        })?.AsObject() ?? new JsonObject();
                }
                else
                {
                    root = new JsonObject();
                }

                var antennaDefaults = root["AntennaDefaults"] as JsonObject ?? new JsonObject();
                root["AntennaDefaults"] = antennaDefaults;

                var readers = antennaDefaults["Readers"] as JsonArray ?? new JsonArray();
                antennaDefaults["Readers"] = readers;

                JsonObject? readerConfig = null;
                foreach (var node in readers.OfType<JsonObject>())
                {
                    if (string.Equals(node["Ip"]?.GetValue<string>(), ip, StringComparison.OrdinalIgnoreCase))
                    {
                        readerConfig = node;
                        break;
                    }
                }

                if (readerConfig == null)
                {
                    readerConfig = new JsonObject();
                    readers.Add(readerConfig);
                }

                readerConfig["Ip"] = ip;

                var antennasArray = new JsonArray();
                foreach (var antenna in antennas
                    .Where(a => a.PortNumber >= 1 && a.PortNumber <= 4)
                    .OrderBy(a => a.PortNumber))
                {
                    antennasArray.Add(new JsonObject
                    {
                        ["PortNumber"] = antenna.PortNumber,
                        ["IsEnabled"] = antenna.IsEnabled,
                        ["TxPowerInDbm"] = antenna.TxPowerInDbm,
                        ["RxSensitivityInDbm"] = antenna.RxSensitivityInDbm
                    });
                }

                readerConfig["Antennas"] = antennasArray;

                File.WriteAllText(settingsPath, root.ToJsonString(new JsonSerializerOptions
                {
                    WriteIndented = true
                }));

                Configuration.Reload();

                Log.Information("Se persistió la configuración de antenas del lector {Ip}", ip);
                //Log.Information("Se persistió la configuración de antenas del lector {Ip} en {Path}", ip, settingsPath);
            }
        }

        public static void Load()
        {
            SettingsFilePath = Path.GetFullPath("appsettings.json");

            Configuration = new ConfigurationBuilder()
                .AddJsonFile(SettingsFilePath, optional: false, reloadOnChange: true)
                .Build();

            Console.WriteLine("appsettings.json cargado desde: " + SettingsFilePath);
        }
    }
}
