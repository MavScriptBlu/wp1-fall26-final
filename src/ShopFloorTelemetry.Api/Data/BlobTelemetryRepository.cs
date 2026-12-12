using System.Text.Json;
using System.Text.Json.Serialization;
using Azure;
using Azure.Storage.Blobs;
using Azure.Storage.Blobs.Models;
using Microsoft.Extensions.Options;
using ShopFloorTelemetry.Api.Models;
using ShopFloorTelemetry.Api.Options;

namespace ShopFloorTelemetry.Api.Data;

/* ==========================================================
   BLOB TELEMETRY REPOSITORY
   Same contract as the Table version, but every row is a little JSON file
   ========================================================== */

/// <summary>
/// Blob Storage version of the repository, built for the class subscription where the app's identity
/// only has access to one blob container. Layout:
///   telemetry/machines/{machineId}.json
///   telemetry/readings/{machineId}/{readingId}.json
/// Blob listings come back sorted by name, and readingId is the inverted-time key, so newest comes first.
/// </summary>
public class BlobTelemetryRepository : ITelemetryRepository
{
    private static readonly JsonSerializerOptions JsonOptions = CreateJsonOptions();

    private readonly BlobContainerClient _container;

    private readonly string _machinesFolder;

    private readonly string _readingsFolder;

    private readonly ILogger<BlobTelemetryRepository> _logger;

    public BlobTelemetryRepository(BlobServiceClient blobServiceClient, IOptions<BlobStorageOptions> options, ILogger<BlobTelemetryRepository> logger)
    {
        _container = blobServiceClient.GetBlobContainerClient(options.Value.ContainerName);
        string prefix = options.Value.Prefix.Trim('/');
        _machinesFolder = $"{prefix}/machines/";
        _readingsFolder = $"{prefix}/readings/";
        _logger = logger;
    }

    /* -------------------- setup and health -------------------- */

    /// <summary>
    /// Makes the container when it's missing (Azurite). In the class subscription the container already exists
    /// and the identity isn't allowed to create containers, so a 403 here just means "already set up for us".
    /// </summary>
    public async Task EnsureStorageReadyAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
            _logger.LogInformation("Blob Storage ready: container {ContainerName}", _container.Name);
        }
        catch (RequestFailedException exception) when (exception.Status == 403)
        {
            _logger.LogInformation("Container {ContainerName} is managed outside the app, skipping create", _container.Name);
        }
    }

    /// <summary>
    /// "Are you there" check for /health. Lists at most one machine file.
    /// </summary>
    public async Task<bool> PingAsync(CancellationToken cancellationToken)
    {
        try
        {
            await foreach (Page<BlobItem> page in _container.GetBlobsAsync(BlobTraits.None, BlobStates.None, _machinesFolder, cancellationToken: cancellationToken)
                .AsPages(pageSizeHint: 1).WithCancellation(cancellationToken))
            {
                break;
            }

            return true;
        }
        catch (RequestFailedException exception)
        {
            _logger.LogError(exception, "Health ping to Blob Storage failed with status {StatusCode}", exception.Status);
            return false;
        }
    }

    /* -------------------- machines -------------------- */

    /// <summary>
    /// Every machine file in the folder, sorted by id so the dashboard order never jumps around.
    /// </summary>
    public async Task<List<Machine>> GetMachinesAsync(CancellationToken cancellationToken)
    {
        List<Machine> machines = new List<Machine>();
        await foreach (BlobItem blob in _container.GetBlobsAsync(BlobTraits.None, BlobStates.None, _machinesFolder, cancellationToken: cancellationToken))
        {
            Machine? machine = await DownloadAsync<Machine>(blob.Name, cancellationToken);
            if (machine != null)
            {
                machines.Add(machine);
            }
        }

        return machines.OrderBy(machine => machine.MachineId).ToList();
    }

    /// <summary>
    /// One machine by id, or null if its file isn't there.
    /// </summary>
    public Task<Machine?> GetMachineAsync(string machineId, CancellationToken cancellationToken) =>
        DownloadAsync<Machine>(MachinePath(machineId), cancellationToken);

    /// <summary>
    /// New machine file. False means that id is already taken.
    /// </summary>
    public Task<bool> AddMachineAsync(Machine machine, CancellationToken cancellationToken) =>
        UploadNewAsync(MachinePath(machine.MachineId), machine, cancellationToken);

    /// <summary>
    /// Overwrites a machine that already exists. False means there was nothing to update.
    /// </summary>
    public Task<bool> UpdateMachineAsync(Machine machine, CancellationToken cancellationToken) =>
        ReplaceExistingAsync(MachinePath(machine.MachineId), machine, cancellationToken);

    /// <summary>
    /// Only deletes the machine's file. The delete endpoint clears its readings folder right after, so nothing gets left behind.
    /// </summary>
    public async Task<bool> DeleteMachineAsync(string machineId, CancellationToken cancellationToken)
    {
        Response<bool> response = await _container.GetBlobClient(MachinePath(machineId)).DeleteIfExistsAsync(cancellationToken: cancellationToken);
        return response.Value;
    }

    /* -------------------- readings -------------------- */

    /// <summary>
    /// Uploads with If-None-Match, so a reading can never overwrite one that's already there.
    /// A 409 here means the id was already taken.
    /// </summary>
    public async Task AddReadingAsync(MachineReading reading, CancellationToken cancellationToken)
    {
        bool added = await UploadNewAsync(ReadingPath(reading.MachineId, reading.ReadingId), reading, cancellationToken);
        if (!added)
        {
            throw new RequestFailedException(409, $"Reading {reading.ReadingId} already exists");
        }
    }

    /// <summary>
    /// Newest readings for one machine. The listing is already newest first, so stop at take and only download those.
    /// </summary>
    public async Task<List<MachineReading>> GetRecentReadingsAsync(string machineId, int take, CancellationToken cancellationToken)
    {
        List<string> newestNames = new List<string>();
        await foreach (BlobItem blob in _container.GetBlobsAsync(BlobTraits.None, BlobStates.None, ReadingFolder(machineId), cancellationToken: cancellationToken))
        {
            newestNames.Add(blob.Name);
            if (newestNames.Count >= take)
            {
                break;
            }
        }

        List<MachineReading> readings = new List<MachineReading>();
        foreach (string blobName in newestNames)
        {
            MachineReading? reading = await DownloadAsync<MachineReading>(blobName, cancellationToken);
            if (reading != null)
            {
                readings.Add(reading);
            }
        }

        return readings;
    }

    /// <summary>
    /// One reading by machine and reading id, or null.
    /// </summary>
    public Task<MachineReading?> GetReadingAsync(string machineId, string readingId, CancellationToken cancellationToken) =>
        DownloadAsync<MachineReading>(ReadingPath(machineId, readingId), cancellationToken);

    /// <summary>
    /// Replaces a reading in place. It can't create one by accident.
    /// </summary>
    public Task<bool> UpdateReadingAsync(MachineReading reading, CancellationToken cancellationToken) =>
        ReplaceExistingAsync(ReadingPath(reading.MachineId, reading.ReadingId), reading, cancellationToken);

    /// <summary>
    /// Deletes one reading file. False means it was already gone.
    /// </summary>
    public async Task<bool> DeleteReadingAsync(string machineId, string readingId, CancellationToken cancellationToken)
    {
        Response<bool> response = await _container.GetBlobClient(ReadingPath(machineId, readingId)).DeleteIfExistsAsync(cancellationToken: cancellationToken);
        return response.Value;
    }

    /// <summary>
    /// Clears every reading file for one machine when that machine gets deleted.
    /// </summary>
    public async Task<int> DeleteAllReadingsAsync(string machineId, CancellationToken cancellationToken)
    {
        int deletedCount = 0;
        await foreach (BlobItem blob in _container.GetBlobsAsync(BlobTraits.None, BlobStates.None, ReadingFolder(machineId), cancellationToken: cancellationToken))
        {
            Response<bool> response = await _container.GetBlobClient(blob.Name).DeleteIfExistsAsync(cancellationToken: cancellationToken);
            if (response.Value)
            {
                deletedCount++;
            }
        }

        return deletedCount;
    }

    /* -------------------- file helpers -------------------- */

    private string MachinePath(string machineId) => $"{_machinesFolder}{machineId}.json";

    private string ReadingFolder(string machineId) => $"{_readingsFolder}{machineId}/";

    private string ReadingPath(string machineId, string readingId) => $"{ReadingFolder(machineId)}{readingId}.json";

    /// <summary>
    /// Reads one JSON file. A missing file comes back as null instead of an exception.
    /// </summary>
    private async Task<TItem?> DownloadAsync<TItem>(string blobName, CancellationToken cancellationToken) where TItem : class
    {
        try
        {
            Response<BlobDownloadResult> response = await _container.GetBlobClient(blobName).DownloadContentAsync(cancellationToken);
            return response.Value.Content.ToObjectFromJson<TItem>(JsonOptions);
        }
        catch (RequestFailedException exception) when (exception.Status == 404)
        {
            return null;
        }
    }

    /// <summary>
    /// Writes a file only if nothing's there yet (If-None-Match: *). False means the name was taken.
    /// </summary>
    private async Task<bool> UploadNewAsync<TItem>(string blobName, TItem item, CancellationToken cancellationToken)
    {
        BlobUploadOptions uploadOptions = new BlobUploadOptions
        {
            Conditions = new BlobRequestConditions { IfNoneMatch = ETag.All },
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" }
        };

        try
        {
            await _container.GetBlobClient(blobName).UploadAsync(BinaryData.FromObjectAsJson(item, JsonOptions), uploadOptions, cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 409 || exception.Status == 412)
        {
            _logger.LogWarning("Blob {BlobName} already exists, write skipped", blobName);
            return false;
        }
    }

    /// <summary>
    /// Overwrites a file only if it already exists (If-Match: *). False means there was nothing to update.
    /// </summary>
    private async Task<bool> ReplaceExistingAsync<TItem>(string blobName, TItem item, CancellationToken cancellationToken)
    {
        BlobUploadOptions uploadOptions = new BlobUploadOptions
        {
            Conditions = new BlobRequestConditions { IfMatch = ETag.All },
            HttpHeaders = new BlobHttpHeaders { ContentType = "application/json" }
        };

        try
        {
            await _container.GetBlobClient(blobName).UploadAsync(BinaryData.FromObjectAsJson(item, JsonOptions), uploadOptions, cancellationToken);
            return true;
        }
        catch (RequestFailedException exception) when (exception.Status == 404 || exception.Status == 412)
        {
            return false;
        }
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        JsonSerializerOptions options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
