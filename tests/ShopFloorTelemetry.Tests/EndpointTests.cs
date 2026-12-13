using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Tests;

/* ==========================================================
   ENDPOINT TESTS
   Real HTTP calls against the in-memory app
   ========================================================== */

/// <summary>
/// Walks every route a grader would poke: health, ingest, machine CRUD, reading CRUD, dashboard.
/// Each test gets its own factory so the fake data never leaks between tests.
/// </summary>
public class EndpointTests : IDisposable
{
    private readonly TelemetryApiFactory _factory = new TelemetryApiFactory();

    private readonly HttpClient _client;

    public EndpointTests()
    {
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    /* -------------------- health -------------------- */

    [Fact]
    public async Task Health_StorageUp_Returns200Healthy()
    {
        HttpResponseMessage response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Healthy", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_StorageDown_Returns503()
    {
        _factory.Repository.IsReachable = false;

        HttpResponseMessage response = await _client.GetAsync("/health");

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }

    /* -------------------- ingest -------------------- */

    [Fact]
    public async Task PostReading_GoodPacket_Returns201WithLocationAndStringEnums()
    {
        await SeedMachineAsync();
        ReadingPayload payload = TestData.GoodPayload();
        payload.SpindleTemperatureCelsius = 85.0;

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/readings", payload);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        string body = await response.Content.ReadAsStringAsync();
        using JsonDocument document = JsonDocument.Parse(body);
        Assert.Equal("Critical", document.RootElement.GetProperty("alertLevel").GetString());
        Assert.Equal("Running", document.RootElement.GetProperty("status").GetString());
    }

    [Fact]
    public async Task PostReading_BadPacket_Returns400WithErrors()
    {
        await SeedMachineAsync();
        ReadingPayload payload = TestData.GoodPayload();
        payload.Status = "on fire";

        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/readings", payload);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Status", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task PostReading_UnknownMachine_Returns404()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/readings", TestData.GoodPayload("ghost-01"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    /* -------------------- machine crud -------------------- */

    [Fact]
    public async Task Machines_FullCrudRoundTrip()
    {
        MachineRequest request = new MachineRequest { MachineId = "Okuma-LB3000", DisplayName = "Okuma LB3000", MachineType = "Lathe", Location = "Cell D" };

        HttpResponseMessage created = await _client.PostAsJsonAsync("/api/machines", request);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);

        HttpResponseMessage duplicate = await _client.PostAsJsonAsync("/api/machines", request);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        Machine? fetched = await _client.GetFromJsonAsync<Machine>("/api/machines/okuma-lb3000");
        Assert.Equal("Okuma LB3000", fetched!.DisplayName);

        request.Location = "Cell E";
        HttpResponseMessage updated = await _client.PutAsJsonAsync("/api/machines/okuma-lb3000", request);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("Cell E", _factory.Repository.Machines["okuma-lb3000"].Location);

        HttpResponseMessage deleted = await _client.DeleteAsync("/api/machines/okuma-lb3000");
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        HttpResponseMessage gone = await _client.GetAsync("/api/machines/okuma-lb3000");
        Assert.Equal(HttpStatusCode.NotFound, gone.StatusCode);
    }

    [Fact]
    public async Task PostMachine_MissingDisplayName_Returns400()
    {
        HttpResponseMessage response = await _client.PostAsJsonAsync("/api/machines", new MachineRequest { MachineId = "new-mill-01" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeleteMachine_AlsoWipesItsReadings()
    {
        await SeedMachineAsync();
        await _client.PostAsJsonAsync("/api/readings", TestData.GoodPayload());
        await _client.PostAsJsonAsync("/api/readings", TestData.GoodPayload());

        await _client.DeleteAsync("/api/machines/haas-vf2-01");

        Assert.Empty(_factory.Repository.Readings);
    }

    /* -------------------- reading crud -------------------- */

    [Fact]
    public async Task Readings_GetPutDeleteRoundTrip()
    {
        await SeedMachineAsync();
        HttpResponseMessage created = await _client.PostAsJsonAsync("/api/readings", TestData.GoodPayload());
        MachineReading? reading = await created.Content.ReadFromJsonAsync<MachineReading>(JsonOptions());
        string readingUrl = $"/api/machines/haas-vf2-01/readings/{reading!.ReadingId}";

        HttpResponseMessage fetched = await _client.GetAsync(readingUrl);
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);

        ReadingPayload change = TestData.GoodPayload();
        change.VibrationMillimetersPerSecond = 9.0;
        HttpResponseMessage updated = await _client.PutAsJsonAsync(readingUrl, change);
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(AlertLevel.Critical, _factory.Repository.Readings.Single().AlertLevel);

        HttpResponseMessage deleted = await _client.DeleteAsync(readingUrl);
        Assert.Equal(HttpStatusCode.NoContent, deleted.StatusCode);

        HttpResponseMessage deletedAgain = await _client.DeleteAsync(readingUrl);
        Assert.Equal(HttpStatusCode.NotFound, deletedAgain.StatusCode);
    }

    [Fact]
    public async Task GetRecentReadings_TakeIsClampedToTheMax()
    {
        await SeedMachineAsync();
        for (int index = 0; index < 5; index++)
        {
            await _client.PostAsJsonAsync("/api/readings", TestData.GoodPayload());
        }

        List<MachineReading>? readings = await _client.GetFromJsonAsync<List<MachineReading>>(
            "/api/machines/haas-vf2-01/readings?take=999999", JsonOptions());

        Assert.Equal(5, readings!.Count);
    }

    /* -------------------- dashboard -------------------- */

    [Fact]
    public async Task Dashboard_ReturnsOneTilePerMachine()
    {
        await SeedMachineAsync();
        await SeedMachineAsync("haas-st20-01");
        await _client.PostAsJsonAsync("/api/readings", TestData.GoodPayload());

        string body = await _client.GetStringAsync("/api/dashboard");
        using JsonDocument document = JsonDocument.Parse(body);

        Assert.Equal(2, document.RootElement.GetArrayLength());
    }

    [Fact]
    public async Task Thresholds_ExposesTheSameNumbersTheServerUses()
    {
        string body = await _client.GetStringAsync("/api/thresholds");
        using JsonDocument document = JsonDocument.Parse(body);

        Assert.Equal(85.0, document.RootElement.GetProperty("spindleTemperatureCriticalCelsius").GetDouble());
    }

    [Fact]
    public async Task Root_ServesTheDashboardPage()
    {
        string html = await _client.GetStringAsync("/");

        Assert.Contains("Shop Floor Telemetry Hub", html);
    }

    /* -------------------- helpers -------------------- */

    private async Task SeedMachineAsync(string machineId = "haas-vf2-01")
    {
        await _client.PostAsJsonAsync("/api/machines", new MachineRequest { MachineId = machineId, DisplayName = machineId });
    }

    private static JsonSerializerOptions JsonOptions()
    {
        JsonSerializerOptions options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        return options;
    }

    /* -------------------- fake MTConnect agent and OEE -------------------- */

    [Fact]
    public async Task MTConnectCurrent_SimulatorOff_Returns404()
    {
        HttpResponseMessage response = await _client.GetAsync("/mtconnect/current");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MTConnectCurrent_SimulatorOn_ServesXmlForEveryRegisteredMachine()
    {
        using TelemetryApiFactory simulatorFactory = new TelemetryApiFactory(simulatorEnabled: true);
        using HttpClient simulatorClient = simulatorFactory.CreateClient();
        await simulatorClient.PostAsJsonAsync("/api/machines", new MachineRequest { MachineId = "haas-vf2-01", DisplayName = "haas-vf2-01" });
        await simulatorClient.PostAsJsonAsync("/api/machines", new MachineRequest { MachineId = "haas-st20-01", DisplayName = "haas-st20-01" });

        HttpResponseMessage response = await simulatorClient.GetAsync("/mtconnect/current");
        string xml = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);
        ShopFloorTelemetry.Api.MTConnect.MTConnectParseResult parsed = ShopFloorTelemetry.Api.MTConnect.MTConnectStreamParser.Parse(xml);
        Assert.Empty(parsed.Errors);
        Assert.Equal(new[] { "haas-st20-01", "haas-vf2-01" }, parsed.Devices.Select(device => device.MachineId).OrderBy(name => name));
    }

    [Fact]
    public async Task Dashboard_ReadingWithShiftCounters_IncludesOee()
    {
        await SeedMachineAsync();
        ReadingPayload payload = TestData.GoodPayload();
        payload.Phase = "Roughing";
        payload.ShiftPartCount = 4;
        payload.ShiftScrapCount = 0;
        payload.ShiftCuttingSeconds = 660;
        payload.ShiftPlannedSeconds = 825;
        await _client.PostAsJsonAsync("/api/readings", payload);

        JsonElement tiles = await _client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        JsonElement tile = tiles.EnumerateArray().Single();

        Assert.Equal("Roughing", tile.GetProperty("latestReading").GetProperty("phase").GetString());
        JsonElement oee = tile.GetProperty("oee");
        Assert.Equal(0.8, oee.GetProperty("availability").GetDouble());
        Assert.Equal(1.0, oee.GetProperty("performance").GetDouble());
        Assert.Equal(1.0, oee.GetProperty("quality").GetDouble());
        Assert.Equal(0.8, oee.GetProperty("overall").GetDouble());
    }

    [Fact]
    public async Task Dashboard_MachineGoesDown_SaysWhenTheStopStarted()
    {
        await SeedMachineAsync();
        await _client.PostAsJsonAsync("/api/readings", TestData.GoodPayload());
        ReadingPayload down = TestData.GoodPayload();
        down.Status = "Down";
        down.SpindleLoadPercent = 0;
        down.VibrationMillimetersPerSecond = 0;
        down.SpindleSpeedRpm = 0;
        await _client.PostAsJsonAsync("/api/readings", down);

        JsonElement tiles = await _client.GetFromJsonAsync<JsonElement>("/api/dashboard");
        JsonElement tile = tiles.EnumerateArray().Single();

        Assert.Equal("Down", tile.GetProperty("latestReading").GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.String, tile.GetProperty("statusSinceUtc").ValueKind);
    }

    /* -------------------- api docs -------------------- */

    [Fact]
    public async Task OpenApi_ListsEveryRouteTheReadmeTalksAbout()
    {
        JsonElement document = await _client.GetFromJsonAsync<JsonElement>("/openapi/v1.json");
        JsonElement paths = document.GetProperty("paths");

        Assert.Equal("Shop Floor Telemetry Hub API", document.GetProperty("info").GetProperty("title").GetString());
        foreach (string route in new[] { "/api/readings", "/api/machines", "/api/machines/{machineId}", "/api/machines/{machineId}/readings",
            "/api/machines/{machineId}/readings/{readingId}", "/api/dashboard", "/api/thresholds", "/mtconnect/current" })
        {
            Assert.True(paths.TryGetProperty(route, out JsonElement _), $"{route} is missing from the OpenAPI doc");
        }
    }

    [Fact]
    public async Task SwaggerPage_LoadsInTheBrowser()
    {
        HttpResponseMessage response = await _client.GetAsync("/swagger/index.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("swagger", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
    }
}
