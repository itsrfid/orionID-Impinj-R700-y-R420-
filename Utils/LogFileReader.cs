using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace ImpinjMiddleware.Utils
{
    public static class LogFileReader
    {
        public static string ReadTail(int lines)
        {
            try
            {
                var logDir = Path.Combine(AppContext.BaseDirectory, "Logs");
                if (!Directory.Exists(logDir))
                    return "No hay directorio de logs.";

                // Serilog crea archivos tipo impinj-log20251128.txt
                var files = Directory.GetFiles(logDir, "impinj-log*.txt");
                if (files.Length == 0)
                    return "No hay archivos de log.";

                var last = files.OrderByDescending(f => f).First();
                return TailFile(last, lines);
            }
            catch (Exception ex)
            {
                return $"Error leyendo logs: {ex.Message}";
            }
        }

        private static string TailFile(string path, int lines)
        {
            var resultLines = new List<string>();

            // Abrimos con FileShare.ReadWrite para que no importe que Serilog lo esté usando
            using (var fs = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite))
            using (var sr = new StreamReader(fs, Encoding.UTF8))
            {
                while (!sr.EndOfStream)
                {
                    var line = sr.ReadLine();
                    if (line != null)
                        resultLines.Add(line);
                }
            }

            if (resultLines.Count <= lines)
                return string.Join(Environment.NewLine, resultLines);

            return string.Join(
                Environment.NewLine,
                resultLines.Skip(resultLines.Count - lines)
            );
        }
    }
}
