using System.Text.Json.Serialization;
using Azure.Data.Tables;
using Azure.Identity;
using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Endpoints;
using ShopFloorTelemetry.Api.Health;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

/* ==========================================================
   SHOP FLOOR TELEMETRY HUB
   Program.cs: wire it all together and open the doors
   ========================================================== */

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

/* -------------------- logging -------------------- */
// simple console, one line per log, so it reads clean in Azure Log Stream
builder.Logging.ClearProviders();
builder.Logging.AddSimpleConsole(options =>
{
    options.SingleLine = true;
    options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
    options.IncludeScopes = false;
});

/* -------------------- json -------------------- */
// send enums as words ("Critical") instead of numbers (2) so the API reads like English
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

/* -------------------- settings -------------------- */
builder.Services.Configure<AlertThresholdOptions>(builder.Configuration.GetSection(AlertThresholdOptions.SectionName));
builder.Services.Configure<SimulatorOptions>(builder.Configuration.GetSection(SimulatorOptions.SectionName));
builder.Services.Configure<TableStorageOptions>(builder.Configuration.GetSection(TableStorageOptions.SectionName));

/* -------------------- azure table storage -------------------- */
// ONE TableServiceClient for the whole app. The SDK is built to be shared, a new one per request wastes connections
builder.Services.AddSingleton<TableServiceClient>(serviceProvider =>
{
    TableStorageOptions storageOptions = serviceProvider.GetRequiredService<IOptions<TableStorageOptions>>().Value;

    if (!string.IsNullOrWhiteSpace(storageOptions.ServiceUri))
    {
        // managed identity path, no secret anywhere
        return new TableServiceClient(new Uri(storageOptions.ServiceUri), new DefaultAzureCredential());
    }

    if (!string.IsNullOrWhiteSpace(storageOptions.ConnectionString))
    {
        return new TableServiceClient(storageOptions.ConnectionString);
    }

    throw new InvalidOperationException(
        "No storage configured. Set TableStorage__ConnectionString (or TableStorage__ServiceUri) in App Settings.");
});

/* -------------------- app services -------------------- */
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ITelemetryRepository, TableTelemetryRepository>();
builder.Services.AddScoped<IPayloadParser, PayloadParser>();
builder.Services.AddScoped<IAlertEvaluator, AlertEvaluator>();
builder.Services.AddScoped<ITelemetryService, TelemetryService>();

builder.Services.AddHostedService<StorageInitializer>();
builder.Services.AddHostedService<MockTelemetrySimulator>();

builder.Services.AddHealthChecks().AddCheck<TableStorageHealthCheck>("table-storage");
builder.Services.AddProblemDetails();

WebApplication app = builder.Build();

/* -------------------- pipeline -------------------- */
app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

app.MapHealthChecks("/health");
app.MapMachineEndpoints();
app.MapReadingEndpoints();
app.MapDashboardEndpoints();

app.Logger.LogInformation("Shop Floor Telemetry Hub starting in {Environment}", app.Environment.EnvironmentName);

app.Run();

/// <summary>
/// Lets the test project spin the whole app up in memory with WebApplicationFactory.
/// </summary>
public partial class Program
{
}
