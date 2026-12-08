using ShopFloorTelemetry.Api.Models;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   PAYLOAD PARSER CONTRACT
   ========================================================== */

/// <summary>
/// Turns a raw packet into a clean reading, or lists every reason it can't.
/// </summary>
public interface IPayloadParser
{
    ParseResult Parse(ReadingPayload? payload);
}
