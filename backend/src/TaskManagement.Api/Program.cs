using System.Globalization;
using Serilog;
using TaskManagement.Api.Extensions;

// Bootstrap logger: only used for errors that happen before the host is built.
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console(formatProvider: CultureInfo.InvariantCulture)
    .CreateLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.AddApiLogging();
    builder.ConfigureKestrelLimits();
    builder.Services.AddApiServices(builder.Configuration);

    var app = builder.Build();

    app.UseApiPipeline();
    app.MapApiEndpoints();

    await app.RunAsync();
}
catch (Exception exception) when (exception is not HostAbortedException)
{
    // Log startup/shutdown failures (e.g. invalid configuration), then fail the process.
    Log.Fatal(exception, "Application terminated unexpectedly");
    throw;
}
finally
{
    await Log.CloseAndFlushAsync();
}
