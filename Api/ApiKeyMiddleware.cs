using ImpinjMiddleware.Config;
using System.Text.Json;

namespace ImpinjMiddleware.Api
{
    public static class ApiKeyMiddleware
    {
        public static void ApiKeyProtection(this WebApplication app, string apiKey)
        {
            app.Use(async (context, next) =>
            {
                var path = context.Request.Path.ToString();

                // EndPoints publicos
                var publicPaths = new[] { "/api/health", "/api/info", "/api/config" };

                if (publicPaths.Any(p => path.StartsWith(p, System.StringComparison.OrdinalIgnoreCase)))
                {
                    await next();
                    return;
                }

                // Valida si la Api Key es correcta en X-API-KEY
                if (!context.Request.Headers.TryGetValue("X-API-KEY", out var extractedApiKey) 
                || extractedApiKey != AppSettings.ApiKey)
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized; //Unauthorized
                    context.Response.ContentType = "application/json";

                    var response = new
                    {
                        statusCode = 401,
                        message = "Unauthorized"
                    };

                    await context.Response.WriteAsync(JsonSerializer.Serialize(response));
                    return;
                }

                await next();
            });
        }
    }
}
