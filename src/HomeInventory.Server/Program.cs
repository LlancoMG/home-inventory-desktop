using HomeInventory.Infrastructure.Cloud;
using HomeInventory.Server;

// Servidor de la nube (T-15.03): sin interfaz ni puertos abiertos. Corre el
// asistente de Telegram, los avisos y la sincronización de Ajustes contra
// PostgreSQL, las 24 horas, dentro de Docker.
var options = CloudServerOptions.Load(Environment.GetEnvironmentVariable, CloudServerOptions.ReadFileOrNull);
if (options.IsFailure)
{
    Console.Error.WriteLine($"Configuración inválida: {options.Error!.Message}");
    return 2;
}

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSingleton(options.Value!);
builder.Services.AddHostedService<CloudServerWorker>();
await builder.Build().RunAsync();
return 0;
