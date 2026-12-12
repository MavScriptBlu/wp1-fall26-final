using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Services;
using ShopFloorTelemetry.Tests.Fakes;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   TELEMETRY API FACTORY
   Boots the real app in memory, but with the fake repository plugged in
   ========================================================== */

/// <summary>
/// Real routing, real JSON, real DI, real status codes. Only storage is swapped,
/// and the simulator is off so it can't drop random readings into a test.
/// </summary>
public class TelemetryApiFactory : WebApplicationFactory<Program>
{
    private readonly bool _simulatorEnabled;

    /// <param name="simulatorEnabled">On = the fake /mtconnect/current agent answers. The background adapter always stays off in tests.</param>
    public TelemetryApiFactory(bool simulatorEnabled = false)
    {
        _simulatorEnabled = simulatorEnabled;
    }

    public InMemoryTelemetryRepository Repository { get; } = new InMemoryTelemetryRepository();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("Simulator:Enabled", _simulatorEnabled ? "true" : "false");
        builder.UseSetting("MTConnect:AdapterEnabled", "false");

        // the client gets built but never called, the fake repo below takes every request
        builder.UseSetting("TableStorage:ConnectionString", "UseDevelopmentStorage=true");

        builder.ConfigureServices(services =>
        {
            // no starter machines either, each test sets up exactly the machines it needs
            ServiceDescriptor? initializer = services.FirstOrDefault(descriptor => descriptor.ImplementationType == typeof(StorageInitializer));
            if (initializer != null)
            {
                services.Remove(initializer);
            }

            services.RemoveAll<ITelemetryRepository>();
            services.AddSingleton<ITelemetryRepository>(Repository);
        });
    }
}
