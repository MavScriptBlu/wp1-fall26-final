using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   PAYLOAD PARSER CONTRACT
   ========================================================== */

/// <summary>
/// Turns a raw packet into a clean reading, or tells you every reason it can't.
/// </summary>
public interface IPayloadParser
{
    ParseResult Parse(ReadingPayload? payload);
}
