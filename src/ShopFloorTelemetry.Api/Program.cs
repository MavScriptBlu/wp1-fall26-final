using System.Text.Json.Serialization;
using Azure.Data.Tables;
using Azure.Identity;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Endpoints;
using ShopFloorTelemetry.Api.Health;
using ShopFloorTelemetry.Api.MTConnect;
using ShopFloorTelemetry.Api.Options;
using ShopFloorTelemetry.Api.Services;

/* ==========================================================
   SHOP FLOOR TELEMETRY HUB
   Program.cs: wire it all together and open the doors
   ========================================================== */

WebApplicationBuilder builder = WebApplication.CreateBuilder(args);

/* -------------------- logging -------------------- */
// Azure gets JSON lines with scopes (TraceId, MachineId) so Log Analytics can filter on them.
// Locally it's one readable line per log, scopes included.
builder.Logging.ClearProviders();
if (builder.Environment.IsProduction())
{
    builder.Logging.AddJsonConsole(options =>
    {
        options.IncludeScopes = true;
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        options.UseUtcTimestamp = true;
    });
}
else
{
    builder.Logging.AddSimpleConsole(options =>
    {
        options.SingleLine = true;
        options.TimestampFormat = "yyyy-MM-dd HH:mm:ss ";
        options.IncludeScopes = true;
    });
}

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
builder.Services.Configure<BlobStorageOptions>(builder.Configuration.GetSection(BlobStorageOptions.SectionName));
builder.Services.Configure<OeeOptions>(builder.Configuration.GetSection(OeeOptions.SectionName));
builder.Services.Configure<ShiftOptions>(builder.Configuration.GetSection(ShiftOptions.SectionName));
builder.Services.Configure<MTConnectOptions>(builder.Configuration.GetSection(MTConnectOptions.SectionName));

/* -------------------- storage -------------------- */
// Storage__Provider picks the repository: Table (my own Azure, Azurite) or Blob (the class subscription)
StorageOptions storageChoice = builder.Configuration.GetSection(StorageOptions.SectionName).Get<StorageOptions>() ?? new StorageOptions();

if (storageChoice.UsesBlob)
{
    // ONE BlobServiceClient for the whole app, same reason as the table client below
    builder.Services.AddSingleton<BlobServiceClient>(serviceProvider =>
    {
        BlobStorageOptions blobOptions = serviceProvider.GetRequiredService<IOptions<BlobStorageOptions>>().Value;

        if (!string.IsNullOrWhiteSpace(blobOptions.ServiceUri))
        {
            // managed identity path, no secret anywhere. AZURE_CLIENT_ID picks the user-assigned identity
            return new BlobServiceClient(new Uri(blobOptions.ServiceUri), new DefaultAzureCredential());
        }

        if (!string.IsNullOrWhiteSpace(blobOptions.ConnectionString))
        {
            return new BlobServiceClient(blobOptions.ConnectionString);
        }

        throw new InvalidOperationException("Blob storage picked but BlobStorage__ServiceUri / BlobStorage__ConnectionString isn't set.");
    });
    builder.Services.AddScoped<ITelemetryRepository, BlobTelemetryRepository>();
}
else
{
    // ONE TableServiceClient for the whole app. The SDK is built to be shared, a new one per request wastes connections
    builder.Services.AddSingleton<TableServiceClient>(serviceProvider =>
    {
        TableStorageOptions tableOptions = serviceProvider.GetRequiredService<IOptions<TableStorageOptions>>().Value;

        if (!string.IsNullOrWhiteSpace(tableOptions.ServiceUri))
        {
            return new TableServiceClient(new Uri(tableOptions.ServiceUri), new DefaultAzureCredential());
        }

        if (!string.IsNullOrWhiteSpace(tableOptions.ConnectionString))
        {
            return new TableServiceClient(tableOptions.ConnectionString);
        }

        throw new InvalidOperationException("Table storage picked but TableStorage__ConnectionString / TableStorage__ServiceUri isn't set.");
    });
    builder.Services.AddScoped<ITelemetryRepository, TableTelemetryRepository>();
}

/* -------------------- app services -------------------- */
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IPayloadParser, PayloadParser>();
builder.Services.AddScoped<IAlertEvaluator, AlertEvaluator>();
builder.Services.AddScoped<ITelemetryService, TelemetryService>();

builder.Services.AddHostedService<StorageInitializer>();
builder.Services.AddSingleton<StorageRetryPolicy>();

/* -------------------- fake shop floor + MTConnect adapter -------------------- */
// the simulator plays the machines, /mtconnect/current plays the agent, the adapter reads it like a real one
builder.Services.AddSingleton<ShopFloorSimulator>();
builder.Services.AddSingleton<ShiftCalendar>();
builder.Services.AddSingleton<ShiftCounterTracker>();
builder.Services.AddSingleton<StatusChangeTracker>();
builder.Services.AddHttpClient<MTConnectAgentClient>(client => client.Timeout = TimeSpan.FromSeconds(5));
builder.Services.AddHostedService<MTConnectAdapterService>();

builder.Services.AddHealthChecks().AddCheck<StorageHealthCheck>("storage");
builder.Services.AddProblemDetails();

/* -------------------- api docs -------------------- */
// the dashboard only reads, so /swagger is where anyone (my instructor included) can try every route from the browser
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Info.Title = "Shop Floor Telemetry Hub API";
        document.Info.Description = "Machines, readings, the dashboard feed and the fake MTConnect agent.";
        return Task.CompletedTask;
    });
});

WebApplication app = builder.Build();

/* -------------------- pipeline -------------------- */
app.UseExceptionHandler();
app.UseDefaultFiles();
app.UseStaticFiles();

// on in every environment on purpose: there's no auth (scope guardrail) and this is a class demo
app.MapOpenApi();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/openapi/v1.json", "Shop Floor Telemetry Hub API");
    options.RoutePrefix = "swagger";
    options.DocumentTitle = "Shop Floor Telemetry Hub API";
});

app.MapHealthChecks("/health").WithTags("Health");
app.MapMachineEndpoints();
app.MapReadingEndpoints();
app.MapDashboardEndpoints();
app.MapMTConnectEndpoints();

app.Logger.LogInformation("Shop Floor Telemetry Hub starting in {Environment} on {StorageProvider} storage", app.Environment.EnvironmentName, storageChoice.Provider);

app.Run();

/// <summary>
/// Lets the test project spin the whole app up in memory with WebApplicationFactory.
/// </summary>
public partial class Program
{
}
