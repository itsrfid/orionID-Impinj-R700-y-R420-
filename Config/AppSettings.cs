using ImpinjMiddleware.Models;

namespace ImpinjMiddleware.Config
{
    public static class AppSettings
    {
        public static IConfigurationRoot Configuration { get; private set; }

        public static string ApiUrl =>
            Configuration["ApiUrl"] ?? "http://0.0.0.0:5000";

        public static string ApiKey =>
            Configuration["ApiSettings:Key"];

        public static string ConnectionString =>
            Configuration.GetConnectionString("DefaultConnection");

        public static int MaxReaders =>
            int.TryParse(Configuration["MaxReaders"], out var value)
                ? value
                : 4;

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

        public static void Load()
        {
            Configuration = new ConfigurationBuilder()
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
                .Build();

            Console.WriteLine("appsettings.json cargado desde: " + System.IO.Path.GetFullPath("appsettings.json"));
        }
    }
}
