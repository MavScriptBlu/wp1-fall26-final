using ShopFloorTelemetry.Api.Data;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Services;

namespace ShopFloorTelemetry.Api.Endpoints;

/* ==========================================================
   MACHINE ENDPOINTS
   Full CRUD for the machines on the floor: /api/machines
   ========================================================== */

/// <summary>
/// Register, list, edit, and retire machines. Deleting a machine also clears out its readings.
/// </summary>
public static class MachineEndpoints
{
    /// <summary>
    /// Machine CRUD under /api/machines. Deleting a machine takes its readings with it.
    /// </summary>
    public static RouteGroupBuilder MapMachineEndpoints(this IEndpointRouteBuilder routes)
    {
        RouteGroupBuilder group = routes.MapGroup("/api/machines").WithTags("Machines");

        group.MapGet("/", GetAllAsync).WithSummary("List every machine");
        group.MapGet("/{machineId}", GetOneAsync).WithSummary("One machine");
        group.MapPost("/", CreateAsync).WithSummary("Register a machine");
        group.MapPut("/{machineId}", UpdateAsync).WithSummary("Edit a machine");
        group.MapDelete("/{machineId}", DeleteAsync).WithSummary("Delete a machine and all its readings");

        return group;
    }

    private static async Task<IResult> GetAllAsync(ITelemetryRepository repository, CancellationToken cancellationToken)
    {
        List<Machine> machines = await repository.GetMachinesAsync(cancellationToken);
        return Results.Ok(machines);
    }

    private static async Task<IResult> GetOneAsync(string machineId, ITelemetryRepository repository, CancellationToken cancellationToken)
    {
        string normalizedId = IdentifierRules.Normalize(machineId);
        Machine? machine = await repository.GetMachineAsync(normalizedId, cancellationToken);
        return machine == null ? Results.NotFound() : Results.Ok(machine);
    }

    /// <summary>
    /// POST a new machine. 201 when it lands, 409 if the id is taken, 400 if the body is junk.
    /// </summary>
    private static async Task<IResult> CreateAsync(MachineRequest? request, ITelemetryRepository repository, ILogger<Machine> logger, CancellationToken cancellationToken)
    {
        List<string> errors = MachineRequestValidator.Validate(request, requireId: true);
        if (errors.Count > 0)
        {
            logger.LogWarning("Rejected new machine {MachineId}: {Errors}", request?.MachineId ?? "(none)", string.Join("; ", errors));
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["machine"] = errors.ToArray() });
        }

        Machine machine = MachineRequestValidator.ToMachine(IdentifierRules.Normalize(request!.MachineId), request);
        bool added = await repository.AddMachineAsync(machine, cancellationToken);
        if (!added)
        {
            return Results.Conflict(new { message = $"Machine '{machine.MachineId}' already exists." });
        }

        logger.LogInformation("Registered machine {MachineId} ({DisplayName}) in {Location}", machine.MachineId, machine.DisplayName, machine.Location);
        return Results.Created($"/api/machines/{machine.MachineId}", machine);
    }

    private static async Task<IResult> UpdateAsync(string machineId, MachineRequest? request, ITelemetryRepository repository, ILogger<Machine> logger, CancellationToken cancellationToken)
    {
        string normalizedId = IdentifierRules.Normalize(machineId);
        List<string> errors = MachineRequestValidator.Validate(request, requireId: false);
        if (errors.Count > 0)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["machine"] = errors.ToArray() });
        }

        Machine machine = MachineRequestValidator.ToMachine(normalizedId, request!);
        bool updated = await repository.UpdateMachineAsync(machine, cancellationToken);
        if (!updated)
        {
            return Results.NotFound();
        }

        logger.LogInformation("Updated machine {MachineId}", normalizedId);
        return Results.Ok(machine);
    }

    /// <summary>
    /// Retires a machine and wipes its readings so nothing is left orphaned in the table.
    /// </summary>
    private static async Task<IResult> DeleteAsync(string machineId, ITelemetryRepository repository, ILogger<Machine> logger, CancellationToken cancellationToken)
    {
        string normalizedId = IdentifierRules.Normalize(machineId);
        bool deleted = await repository.DeleteMachineAsync(normalizedId, cancellationToken);
        if (!deleted)
        {
            return Results.NotFound();
        }

        int readingsRemoved = await repository.DeleteAllReadingsAsync(normalizedId, cancellationToken);
        logger.LogInformation("Deleted machine {MachineId} and {ReadingCount} reading(s)", normalizedId, readingsRemoved);
        return Results.NoContent();
    }
}

/* ==========================================================
   MACHINE REQUEST VALIDATOR
   Shared by POST and PUT so the rules only live in one spot
   ========================================================== */

/// <summary>
/// Checks a machine request and turns it into a Machine. Pure functions, easy to test.
/// </summary>
public static class MachineRequestValidator
{
    public const int MaximumTextLength = 80;

    /// <summary>
    /// Collects every problem with a machine request at once, so whoever's posting can fix it all in one go.
    /// </summary>
    public static List<string> Validate(MachineRequest? request, bool requireId)
    {
        List<string> errors = new List<string>();
        if (request == null)
        {
            errors.Add("Request body is missing.");
            return errors;
        }

        if (requireId && !IdentifierRules.IsValidMachineId(IdentifierRules.Normalize(request.MachineId)))
        {
            errors.Add("MachineId can only use lowercase letters, numbers, and dashes (3 to 40 characters).");
        }

        if (string.IsNullOrWhiteSpace(request.DisplayName))
        {
            errors.Add("DisplayName is required.");
        }

        CheckLength(request.DisplayName, "DisplayName", errors);
        CheckLength(request.MachineType, "MachineType", errors);
        CheckLength(request.Location, "Location", errors);
        return errors;
    }

    /// <summary>
    /// Builds the stored machine from a request, with the id already cleaned up.
    /// </summary>
    public static Machine ToMachine(string machineId, MachineRequest request) => new Machine
    {
        MachineId = machineId,
        DisplayName = request.DisplayName?.Trim() ?? string.Empty,
        MachineType = request.MachineType?.Trim() ?? string.Empty,
        Location = request.Location?.Trim() ?? string.Empty
    };

    private static void CheckLength(string? value, string fieldName, List<string> errors)
    {
        if (value != null && value.Length > MaximumTextLength)
        {
            errors.Add($"{fieldName} can be {MaximumTextLength} characters max.");
        }
    }
}
