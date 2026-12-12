namespace ShopFloorTelemetry.Api.Options;

/* ==========================================================
   SIMULATOR OPTIONS
   Knobs for the fake machines behind the fake MTConnect agent
   ========================================================== */

/// <summary>
/// Turns the fake machines (and their /mtconnect endpoint) on or off and sets how often they act up.
/// Tests flip Enabled off so nothing random sneaks into an assertion.
/// </summary>
public class SimulatorOptions
{
    public const string SectionName = "Simulator";

    public bool Enabled { get; set; } = true;

    // odds, checked once per finished part, that the machine breaks down or sits waiting on material
    public double BreakdownChancePerPart { get; set; } = 0.03;

    public double IdleChancePerPart { get; set; } = 0.05;
}
