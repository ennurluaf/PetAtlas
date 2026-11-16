namespace PetAtlas.Models;

/// <summary>
/// A document's details (not the file itself), as the server sends them
/// and as backup/documents.json stores them. The file is in backup/files/documents/[Id]/[FileName].
/// </summary>
public class DocumentRecord
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string FileName { get; set; } = "";
    public string? PetId { get; set; }
    public string MimeType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }
    public DateTime ChangedAt { get; set; }      // when it was last changed on a phone (UTC)
    public DateTime? DeletedAt { get; set; }     // only set in /api/sync results: deleted on another device

    public DocumentRecord Clone() => (DocumentRecord)MemberwiseClone();
}

/// <summary>
/// One change that still has to reach the server. They wait, in order, in backup/pending-changes.json.
/// </summary>
public class PendingChange
{
    // Operation
    public const string Upsert = "upsert";       // create or update ("update or insert")
    public const string Delete = "delete";

    // Entity: what was changed
    public const string PetEntity = "pet";
    public const string PetPhotoEntity = "petPhoto";
    public const string EventEntity = "event";
    public const string DocumentEntity = "document";

    public string Operation { get; set; } = Upsert;
    public string Entity { get; set; } = "";
    public string Id { get; set; } = "";         // the pet's, event's or document's id
    public string? Body { get; set; }            // the item as JSON, at the moment of the change (null for deletes)
    public DateTime CreatedAt { get; set; }      // when the change was made (UTC)
}

/// <summary>backup/meta.json: about the backup itself.</summary>
public class BackupMeta
{
    public int? UserId { get; set; }             // whose data this is
    public DateTime? LastSyncUtc { get; set; }   // phone time of the last successful sync (shown in the offline banner)
    public DateTime? ServerTime { get; set; }    // server time of that sync: the next /api/sync?since=...
}

// ---------- What the API sends and receives ----------

public class LoginRequest
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
    public string? Name { get; set; }            // only used when registering
}

public class LoginResponse
{
    public string Token { get; set; } = "";
    public ApiUser User { get; set; } = new();
}

public class ApiUser
{
    public int Id { get; set; }
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
}

/// <summary>The answer of GET /api/snapshot (everything) and GET /api/sync (only what changed).</summary>
public class SnapshotResponse
{
    public DateTime ServerTime { get; set; }
    public List<Pet> Pets { get; set; } = new();
    public List<DashboardEvent> Events { get; set; } = new();
    public List<DocumentRecord> Documents { get; set; } = new();
}

/// <summary>Every error from the server looks like { "error": "..." }.</summary>
public class ApiError
{
    public string? Error { get; set; }
}
