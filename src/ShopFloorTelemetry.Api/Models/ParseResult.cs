namespace ShopFloorTelemetry.Api.Models;

/* ==========================================================
   PARSE RESULT
   Either a clean reading or a list of what's busted. Never both
   ========================================================== */

/// <summary>
/// What the payload parser hands back. Check IsValid first, then grab Reading or Errors.
/// </summary>
public class ParseResult
{
    public bool IsValid => Errors.Count == 0 && Reading != null;
    public MachineReading? Reading { get; init; }
    public List<string> Errors { get; init; } = new List<string>();

    public static ParseResult Success(MachineReading reading) => new ParseResult { Reading = reading };

    public static ParseResult Failure(List<string> errors) => new ParseResult { Errors = errors };
}
