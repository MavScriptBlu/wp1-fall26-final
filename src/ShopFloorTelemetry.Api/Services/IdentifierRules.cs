using System.Text.RegularExpressions;

namespace ShopFloorTelemetry.Api.Services;

/* ==========================================================
   IDENTIFIER RULES
   One place that decides what a legal machine id looks like
   ========================================================== */

/// <summary>
/// Machine ids become Table Storage keys, and keys can't have / \ # ? in them.
/// So we keep it boring: lowercase letters, numbers, and dashes, 3 to 40 long.
/// </summary>
public static partial class IdentifierRules
{
    public const int MinimumLength = 3;

    public const int MaximumLength = 40;

    [GeneratedRegex("^[a-z0-9][a-z0-9-]*[a-z0-9]$")]
    private static partial Regex MachineIdPattern();

    /// <summary>
    /// True when the id is safe to use as a PartitionKey and RowKey.
    /// </summary>
    public static bool IsValidMachineId(string? machineId)
    {
        if (string.IsNullOrWhiteSpace(machineId))
        {
            return false;
        }

        if (machineId.Length < MinimumLength || machineId.Length > MaximumLength)
        {
            return false;
        }

        return MachineIdPattern().IsMatch(machineId);
    }

    /// <summary>
    /// Cleans up what a person typed so "Haas-VF2-01 " still lands as "haas-vf2-01".
    /// </summary>
    public static string Normalize(string? machineId) => (machineId ?? string.Empty).Trim().ToLowerInvariant();
}
