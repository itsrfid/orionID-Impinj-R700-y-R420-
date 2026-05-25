using ImpinjMiddleware.Config;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace ImpinjMiddleware.Utils
{
    public static class Logger
    {
        // Switch que permite cambiar el nivel en runtime
        public static LoggingLevelSwitch LevelSwitch { get; private set; }
            = new LoggingLevelSwitch(LogEventLevel.Information);

        public static void Init()
        {
            var levelString = AppSettings.SerilogMinimumLevel;

            if (!Enum.TryParse(levelString, true, out LogEventLevel initialLevel))
            {
                initialLevel = LogEventLevel.Information;
            }

            LevelSwitch.MinimumLevel = initialLevel;

            bool writeConsole = AppSettings.SerilogWriteToConsole;
            bool writeFile = AppSettings.SerilogWriteToFile;
            bool writeEventLog = AppSettings.SerilogWriteToEventLog;

            // Base y directorio de logs
            var baseDir = AppContext.BaseDirectory;
            var logDir = Path.Combine(baseDir, "Logs");
            Directory.CreateDirectory(logDir); // crea la carpeta si no existe

            var logPath = Path.Combine(logDir, "impinj-log.txt");

            var cfg = new LoggerConfiguration()
                .MinimumLevel.ControlledBy(LevelSwitch)
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .MinimumLevel.Override("System", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.Hosting", LogEventLevel.Warning)
                .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning);

            if (writeConsole)
                cfg = cfg.WriteTo.Console();

            if (writeFile)
            {
                cfg = cfg.WriteTo.File(
                    logPath,
                    rollingInterval: RollingInterval.Day,
                    retainedFileCountLimit: 7,
                    shared: true
                );
            }

            if (writeEventLog)
                cfg = cfg.WriteTo.EventLog("ImpinjMiddleware", manageEventSource: true);

            Log.Logger = cfg.CreateLogger();
        }


        public static LogEventLevel GetLevel() => LevelSwitch.MinimumLevel;

        public static bool TrySetLevel(string levelName, out LogEventLevel newLevel)
        {
            if (!Enum.TryParse(levelName, true, out newLevel))
            {
                return false;
            }

            LevelSwitch.MinimumLevel = newLevel;
            Log.Information("Nivel de log cambiado dinámicamente a {Level}", newLevel);
            return true;
        }

        public static void Stop()
        {
            Log.CloseAndFlush();
        }
    }
}
