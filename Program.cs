using ImpinjMiddleware.Api;
using ImpinjMiddleware.Config;
using ImpinjMiddleware.Database;
using ImpinjMiddleware.ReaderService;
using ImpinjMiddleware.Utils;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Serilog;


AppSettings.Load();
Logger.Init();
DatabaseInitializer.EnsureDatabaseAndTables();

try
{
    Log.Information("Iniciando Middleware OrionID");

    // Arrancar lectores en segundo plano
    _ = System.Threading.Tasks.Task.Run(() => ReaderManager.StartAllReaders());

    var builder = WebApplication.CreateBuilder(args);

    // Reemplazar el logging por Serilog
    builder.Host.UseSerilog();

    // Obtenemos la API KEY desde el archivo appsetting.json para proteger el metodo post//contraseñaMagnaSabinas"Magna2025@"
    var apiKey = builder.Configuration["ApiSettings:Key"] ?? "LasPiedras2026@";

    // Esta línea hace que se comporte como Windows Service cuando lo corre el Service Control Manager
    builder.Host.UseWindowsService();

    var app = builder.Build();

    app.UseDefaultFiles(); // busca index.html automáticamente
    app.UseStaticFiles();  // permite servir /index.html, etc.

    // Middleware global para proteger la API
    app.ApiKeyProtection(apiKey);

    // Endpoints de la API
    app.MapImpinjApi();

    // Levantar en la URL definida en appsettings.json (ej: http://0.0.0.0:5000)
    app.Run(AppSettings.ApiUrl);
}
catch (Exception ex)
{
    Log.Fatal(ex, "Middleware OrionID falló al iniciar");
}
finally
{
    ReaderManager.DisconnectAll();
    Logger.Stop();
}
