using PetAtlas.Models;
using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace PetAtlas.Services;

/// <summary>
/// The phone's copy of the user's data, in memory and in [app data]/backup/:
///
///   backup/pets.json, events.json, documents.json   the data
///   backup/meta.json                                whose data, and when it was last synced
///   backup/pending-changes.json                     changes the server hasn't received yet
///   backup/documents-last-opened.json               "recent documents" (only on this phone)
///   backup/files/documents/[id]/[file name]         the document files
///   backup/files/photos/[file name]                 the pet photos
///
/// The pages never wait for the network: they read and change this copy, and SyncService
/// keeps it in step with the server in the background.
///
/// A sync in the background and a save on a page could change the lists at the same moment.
/// So every access goes through ReadAsync or ChangeAsync, which let only one in at a time (a lock).
/// The Save... and EnqueueAsync methods must only be called inside ChangeAsync.
/// </summary>
public static class LocalBackup
{
    public static string Folder => Path.Combine(FileSystem.AppDataDirectory, "backup");
    public static string DocumentsFolder => Path.Combine(Folder, "files", "documents");
    public static string PhotosFolder => Path.Combine(Folder, "files", "photos");

    static string PetsFile => Path.Combine(Folder, "pets.json");
    static string EventsFile => Path.Combine(Folder, "events.json");
    static string DocumentsFile => Path.Combine(Folder, "documents.json");
    static string MetaFile => Path.Combine(Folder, "meta.json");
    static string PendingFile => Path.Combine(Folder, "pending-changes.json");
    static string LastOpenedFile => Path.Combine(Folder, "documents-last-opened.json");

    // ---------- The data in memory (only use inside ReadAsync / ChangeAsync) ----------

    public static List<Pet> Pets { get; set; } = new();
    public static List<DashboardEvent> Events { get; set; } = new();
    public static List<DocumentRecord> Documents { get; set; } = new();
    public static List<PendingChange> Pending { get; private set; } = new();
    public static Dictionary<string, DateTime> LastOpened { get; private set; } = new();   // document id -> time
    public static BackupMeta Meta { get; private set; } = new();

    // ---------- The lock ----------

    static readonly SemaphoreSlim gate = new(1, 1);   // 1 = only one at a time
    static bool loaded;

    /// <summary>Reads something from the backup, e.g. ReadAsync(() => Pets.Count).</summary>
    public static async Task<T> ReadAsync<T>(Func<T> read)
    {
        await gate.WaitAsync();
        try
        {
            await LoadIfNeededAsync();
            return read();
        }
        finally
        {
            gate.Release();   // in "finally", so the lock is released even after an error
        }
    }

    /// <summary>Changes the backup. Call the Save... methods inside, for the files you changed.</summary>
    public static async Task ChangeAsync(Func<Task> change)
    {
        await gate.WaitAsync();
        try
        {
            await LoadIfNeededAsync();
            await change();
        }
        finally
        {
            gate.Release();
        }
    }

    // ---------- Loading ----------

    static async Task LoadIfNeededAsync()
    {
        if (loaded)
            return;

        Pets = await ReadFileAsync(PetsFile, AppJsonContext.Default.ListPet) ?? new();
        Events = await ReadFileAsync(EventsFile, AppJsonContext.Default.ListDashboardEvent) ?? new();
        Documents = await ReadFileAsync(DocumentsFile, AppJsonContext.Default.ListDocumentRecord) ?? new();
        Pending = await ReadFileAsync(PendingFile, AppJsonContext.Default.ListPendingChange) ?? new();
        LastOpened = await ReadFileAsync(LastOpenedFile, AppJsonContext.Default.DictionaryStringDateTime) ?? new();
        Meta = await ReadFileAsync(MetaFile, AppJsonContext.Default.BackupMeta) ?? new();
        loaded = true;
    }

    static async Task<T?> ReadFileAsync<T>(string path, JsonTypeInfo<T> type) where T : class
    {
        try
        {
            if (!File.Exists(path))
                return null;
            await using var stream = File.OpenRead(path);
            return await JsonSerializer.DeserializeAsync(stream, type);
        }
        catch (Exception ex)
        {
            // A damaged file shouldn't stop the app; the next sync writes a good one
            Debug.WriteLine($"Backup file {path} could not be read: {ex.Message}");
            return null;
        }
    }

    // ---------- Saving (only inside ChangeAsync) ----------

    public static Task SavePetsAsync() => AtomicFile.WriteJsonAsync(PetsFile, Pets, AppJsonContext.Default.ListPet);
    public static Task SaveEventsAsync() => AtomicFile.WriteJsonAsync(EventsFile, Events, AppJsonContext.Default.ListDashboardEvent);
    public static Task SaveDocumentsAsync() => AtomicFile.WriteJsonAsync(DocumentsFile, Documents, AppJsonContext.Default.ListDocumentRecord);
    public static Task SavePendingAsync() => AtomicFile.WriteJsonAsync(PendingFile, Pending, AppJsonContext.Default.ListPendingChange);
    public static Task SaveLastOpenedAsync() => AtomicFile.WriteJsonAsync(LastOpenedFile, LastOpened, AppJsonContext.Default.DictionaryStringDateTime);
    public static Task SaveMetaAsync() => AtomicFile.WriteJsonAsync(MetaFile, Meta, AppJsonContext.Default.BackupMeta);

    // ---------- The queue of changes for the server (only inside ChangeAsync) ----------

    /// <summary>
    /// Adds a change to the end of the queue. If the same item already has a change waiting,
    /// only the newest one is kept: the server only needs the latest version.
    /// An update replaces the older update in its place in the line, so the order stays right
    /// (a pet is always sent before the photo or the appointment that belong to it).
    /// </summary>
    public static Task EnqueueAsync(string operation, string entity, string id, string? body)
    {
        var change = new PendingChange
        {
            Operation = operation,
            Entity = entity,
            Id = id,
            Body = body,
            CreatedAt = SyncService.UtcNow(),
        };

        int index = Pending.FindIndex(p => p.Entity == entity && p.Id == id);
        if (index >= 0 && operation == PendingChange.Upsert && Pending[index].Operation == PendingChange.Upsert)
        {
            Pending[index] = change;
        }
        else
        {
            Pending.RemoveAll(p => p.Entity == entity && p.Id == id);
            Pending.Add(change);
        }
        return SavePendingAsync();
    }

    /// <summary>Does this item have a change the server hasn't received yet? Then the local copy is the newest.</summary>
    public static bool HasPendingChange(string entity, string id) =>
        Pending.Any(p => p.Id == id && (p.Entity == entity ||
            (entity == PendingChange.PetEntity && p.Entity == PendingChange.PetPhotoEntity)));

    // ---------- Files ----------

    public static string DocumentPath(DocumentRecord document) =>
        Path.Combine(DocumentsFolder, SafeName(document.Id), SafeName(document.FileName));

    public static string PhotoPath(string fileName) => Path.Combine(PhotosFolder, SafeName(fileName));

    // Only the last part of a name: a file name like "../../x" from the server can't leave the folder
    static string SafeName(string name)
    {
        var safe = Path.GetFileName(name);
        return string.IsNullOrWhiteSpace(safe) ? "_" : safe;
    }

    // ---------- Logging out ----------

    /// <summary>Deletes the whole backup (data, files and queue), on disk and in memory.</summary>
    public static async Task ClearAsync()
    {
        await gate.WaitAsync();
        try
        {
            if (Directory.Exists(Folder))
                Directory.Delete(Folder, recursive: true);

            Pets = new();
            Events = new();
            Documents = new();
            Pending = new();
            LastOpened = new();
            Meta = new();
            loaded = true;   // nothing left to load
        }
        finally
        {
            gate.Release();
        }
    }
}
