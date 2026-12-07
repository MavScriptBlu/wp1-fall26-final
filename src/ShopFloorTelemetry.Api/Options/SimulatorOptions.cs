namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   SIMULATOR OPTIONS
   Knobs for the fake machines that keep the dashboard moving
   ========================================================== */

/// <summary>
/// Turns the mock data feed on or off and sets how often it fires.
/// Tests flip Enabled off so nothing random sneaks into an assertion.
/// </summary>
public class SimulatorOptions
{
    public const string SectionName = "Simulator";

    public bool Enabled { get; set; } = true;
    public int IntervalSeconds { get; set; } = 10;

    // odds (0 to 1) that a machine throws a spike on any given tick, so the alerts actually show up
    public double SpikeChance { get; set; } = 0.08;
}
