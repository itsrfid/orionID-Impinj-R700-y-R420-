using ImpinjMiddleware.Database;
using ImpinjMiddleware.ReaderService;
using ImpinjMiddleware.Models;
using ImpinjMiddleware.Utils;

namespace ImpinjMiddleware.Api
{
    public static class ImpinjApi
    {
        public static void MapImpinjApi(this WebApplication app)
        {
            // Obtiene la APIKEY
            app.MapGet("/api/config", () => Results.Ok(
                new
                {
                    apikey = Config.AppSettings.ApiKey
                }));

            // Info básica de la API
            app.MapGet("/api/info", () => Results.Ok(new
            {
                name = "Impinj Middleware",
                version = "1.0.0",
                time = DateTime.Now
            }));

            // Health check simple
            app.MapGet("/api/health", () => Results.Ok(new
            {
                status = "OK",
                time = DateTime.Now
            }));

            // Nivel actual de logging
            app.MapGet("/api/logging/level", () =>
            {
                var level = Logger.GetLevel().ToString();
                return Results.Ok(new { current_level = level });
            });

            // Cambiar nivel de logging en caliente
            app.MapPost("/api/logging/level/{level}", (string level) =>
            {
                if (!Logger.TrySetLevel(level, out var newLevel))
                {
                    return Results.BadRequest(new
                    {
                        error = "Nivel no válido. Usa: Verbose, Debug, Information, Warning, Error o Fatal."
                    });
                }

                return Results.Ok(new { 
                    success = "Nivel de Logging camibiado con éxito",
                    new_level = newLevel.ToString() });
            });

            // Últimas N líneas del log
            app.MapGet("/api/logs", (int? lines) =>
            {
                var count = (lines is > 0 and <= 2000) ? lines.Value : 1000;
                var text = LogFileReader.ReadTail(count);
                return Results.Text(text, "text/plain");
            });

            // Estado de lectores
            app.MapGet("/api/readers", () => Results.Ok(ReaderManager.GetStatuses()));

            // Configuración de antenas por lector
            app.MapGet("/api/readers/{readerIp}/antennas", (string readerIp) =>
            {
                var antennas = ReaderManager.GetAntennaStates(readerIp);
                return antennas == null
                    ? Results.NotFound(new { error = $"No se encontró el lector {readerIp}." })
                    : Results.Ok(antennas);
            });

            // Actualizar configuración de una antena
            app.MapPost("/api/readers/{readerIp}/antennas/{portNumber:int}", (
                string readerIp,
                int portNumber,
                AntennaUpdateRequest request) =>
            {
                var result = ReaderManager.UpdateAntenna(readerIp, portNumber, request);
                return result.Success
                    ? Results.Ok(new
                    {
                        success = result.Message,
                        readerIp,
                        portNumber,
                        antennas = result.Antennas
                    })
                    : Results.BadRequest(new
                    {
                        error = result.Message,
                        readerIp,
                        portNumber,
                        antennas = result.Antennas
                    });
            });

            // Lecturas de tags (filtros opcionales)
            app.MapGet("/api/tags", (string? readerIp, string? from, string? to, int? limit) =>
            {
                DateTime? fromDate = null;
                DateTime? toDate = null;

                if (!string.IsNullOrWhiteSpace(from) && DateTime.TryParse(from, out var f))
                    fromDate = f;

                if (!string.IsNullOrWhiteSpace(to) && DateTime.TryParse(to, out var t))
                    toDate = t;

                var max = limit.HasValue && limit > 0 ? limit.Value : 100;

                var tags = TagRepository.GetTags(readerIp, fromDate, toDate, null, max);

                return Results.Ok(tags);
            });

            // Lecturas de un tag específico
            app.MapGet("/api/tags/{tag}", (string tag, string? readerIp, string? from, string? to, int? limit) =>
            {
                DateTime? fromDate = null;
                DateTime? toDate = null;

                if (!string.IsNullOrWhiteSpace(from) && DateTime.TryParse(from, out var f))
                    fromDate = f;

                if (!string.IsNullOrWhiteSpace(to) && DateTime.TryParse(to, out var t))
                    toDate = t;

                var max = limit.HasValue && limit > 0 ? limit.Value : 100;

                var tags = TagRepository.GetTags(readerIp, fromDate, toDate, tag, max);

                return Results.Ok(tags);
            });
        }
    }
}
