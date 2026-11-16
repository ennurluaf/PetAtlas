using PetAtlas.Models;
using System.Diagnostics;
using System.Text.Json;

namespace PetAtlas.Services;

/// <summary>
/// Documents: the details are in the local backup (backup/documents.json), the files in
///     [app data folder]/backup/files/documents/[document id]/[file name]
/// Each document has its own folder, so two documents can never overwrite each other's file,
/// and the file keeps its real name (needed for "Open with" and "Share").
///
/// Every change is also queued for the server, which keeps the master copy of each file.
/// The files are downloaded at startup, so they can be opened without internet.
/// </summary>
public static class DocumentService
{
    // Text files bigger than this are not shown in the in-app viewer
    const long MaxTextPreviewBytes = 512 * 1024;

    public static string Folder => LocalBackup.DocumentsFolder;

    // ---------- Setup ----------

    /// <summary>Loads the backup, if that hasn't happened yet.</summary>
    public static Task InitializeAsync() => LocalBackup.ReadAsync(() => true);

    /// <summary>
    /// Before the server existed, documents were kept in [app data]/Documents. The first time
    /// someone logs in on this phone, those files are added to their account (and so uploaded).
    /// The old folder is then renamed to "Documents.imported", so this happens only once.
    /// </summary>
    public static async Task ImportOldDocumentsAsync()
    {
        var oldFolder = Path.Combine(FileSystem.AppDataDirectory, "Documents");
        if (!Directory.Exists(oldFolder))
            return;

        foreach (var file in Directory.GetFiles(oldFolder))
        {
            try
            {
                await AddFileAsync(Path.GetFileName(file), async target =>
                {
                    await using var source = File.OpenRead(file);
                    await AtomicFile.CopyAsync(source, target);
                });
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Could not import {file}: {ex.Message}");
            }
        }

        try
        {
            var done = oldFolder + ".imported";
            if (Directory.Exists(done))
                Directory.Delete(done, recursive: true);
            Directory.Move(oldFolder, done);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not rename {oldFolder}: {ex.Message}");
        }
    }

    // ---------- Reading the list ----------

    /// <summary>All documents, most recently opened first.</summary>
    public static Task<List<RecentDocument>> GetAllAsync() =>
        LocalBackup.ReadAsync(() => LocalBackup.Documents
            .Select(ToDocument)
            .OrderByDescending(d => d.LastOpened)
            .ToList());

    public static async Task<List<RecentDocument>> GetRecentAsync(int count) =>
        (await GetAllAsync()).Take(count).ToList();

    public static Task<int> CountAsync() => LocalBackup.ReadAsync(() => LocalBackup.Documents.Count);

    // ---------- Single files ----------

    /// <summary>Remembers that the file was opened now (used for "Recent documents", only on this phone).</summary>
    public static Task MarkOpenedAsync(RecentDocument doc) =>
        LocalBackup.ChangeAsync(() =>
        {
            LocalBackup.LastOpened[doc.Id] = DateTime.Now;
            return LocalBackup.SaveLastOpenedAsync();
        });

    /// <summary>The file's text, or null if it is too big to show in the app.</summary>
    public static async Task<string?> ReadTextAsync(RecentDocument doc)
    {
        if (new FileInfo(doc.FullPath).Length > MaxTextPreviewBytes)
            return null;
        return await File.ReadAllTextAsync(doc.FullPath);
    }

    /// <summary>Overwrites a text file and returns it with updated size and dates.</summary>
    public static async Task<RecentDocument> SaveTextAsync(RecentDocument doc, string text)
    {
        RecentDocument? result = null;

        await LocalBackup.ChangeAsync(async () =>
        {
            var record = LocalBackup.Documents.FirstOrDefault(d => d.Id == doc.Id)
                         ?? throw new InvalidOperationException("This document was deleted on another device.");

            // The record's path, not doc.FullPath: a sync may have renamed the file meanwhile
            var path = LocalBackup.DocumentPath(record);
            await AtomicFile.WriteTextAsync(path, text);

            record.SizeBytes = new FileInfo(path).Length;
            record.ChangedAt = SyncService.UtcNow();
            await LocalBackup.SaveDocumentsAsync();
            await EnqueueUpsertAsync(record);

            result = ToDocument(record);
        });

        SyncService.ChangesWaiting();
        return result!;
    }

    /// <summary>Creates a new text note. "Shopping" becomes "Shopping.txt" (or "Shopping (2).txt" if taken).</summary>
    public static Task<RecentDocument> CreateNoteAsync(string name, string content = "")
    {
        var fileName = CleanFileName(name);
        if (!fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) &&
            !fileName.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
            fileName += ".txt";

        return AddFileAsync(fileName, path => AtomicFile.WriteTextAsync(path, content));
    }

    /// <summary>Lets the user pick any file on the phone and adds a copy of it.
    /// Returns null if they cancel.</summary>
    public static async Task<RecentDocument?> ImportAsync()
    {
        var picked = await FilePicker.Default.PickAsync(new PickOptions { PickerTitle = "Choose a file to add" });
        if (picked is null)
            return null;

        return await AddFileAsync(CleanFileName(picked.FileName), async path =>
        {
            await using var source = await picked.OpenReadAsync();
            await AtomicFile.CopyAsync(source, path);
        });
    }

    /// <summary>Deletes the document, here and (through the queue) on the server.</summary>
    public static async Task DeleteAsync(RecentDocument doc)
    {
        await LocalBackup.ChangeAsync(async () =>
        {
            var record = LocalBackup.Documents.FirstOrDefault(d => d.Id == doc.Id);
            if (record is not null)
            {
                LocalBackup.Documents.Remove(record);
                var folder = Path.GetDirectoryName(LocalBackup.DocumentPath(record))!;
                if (Directory.Exists(folder))
                    Directory.Delete(folder, recursive: true);
            }
            LocalBackup.LastOpened.Remove(doc.Id);

            await LocalBackup.SaveDocumentsAsync();
            await LocalBackup.SaveLastOpenedAsync();
            await LocalBackup.EnqueueAsync(PendingChange.Delete, PendingChange.DocumentEntity, doc.Id, null);
        });

        SyncService.ChangesWaiting();
    }

    // ---------- Helpers ----------

    /// <summary>Adds a new document: writeFile puts the content at the path it is given.</summary>
    static async Task<RecentDocument> AddFileAsync(string fileName, Func<string, Task> writeFile)
    {
        RecentDocument? result = null;

        await LocalBackup.ChangeAsync(async () =>
        {
            var record = new DocumentRecord
            {
                FileName = UniqueName(fileName),
                MimeType = ApiClient.MimeTypeFor(fileName),
                ChangedAt = SyncService.UtcNow(),
            };

            var path = LocalBackup.DocumentPath(record);
            await writeFile(path);
            record.SizeBytes = new FileInfo(path).Length;

            LocalBackup.Documents.Add(record);
            LocalBackup.LastOpened[record.Id] = DateTime.Now;
            await LocalBackup.SaveDocumentsAsync();
            await LocalBackup.SaveLastOpenedAsync();
            await EnqueueUpsertAsync(record);

            result = ToDocument(record);
        });

        SyncService.ChangesWaiting();
        return result!;
    }

    static Task EnqueueUpsertAsync(DocumentRecord record) =>
        LocalBackup.EnqueueAsync(PendingChange.Upsert, PendingChange.DocumentEntity, record.Id,
            JsonSerializer.Serialize(record, AppJsonContext.Default.DocumentRecord));

    static RecentDocument ToDocument(DocumentRecord record)
    {
        var changed = record.ChangedAt.ToLocalTime();
        var opened = LocalBackup.LastOpened.TryGetValue(record.Id, out var time) ? time : changed;
        return new RecentDocument(LocalBackup.DocumentPath(record), record.SizeBytes, changed, opened)
        {
            Id = record.Id
        };
    }

    // Removes characters that aren't allowed in file names
    static string CleanFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars().Concat(new[] { '\\', '/', ':', '*', '?', '"', '<', '>', '|' }).ToHashSet();
        var cleaned = new string(name.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim('.', ' ');
        return cleaned.Length == 0 ? "Untitled" : cleaned;
    }

    // "Notes.txt" -> "Notes (2).txt" if this user already has a Notes.txt (call inside ChangeAsync)
    static string UniqueName(string fileName)
    {
        bool Taken(string candidate) => LocalBackup.Documents.Any(d =>
            string.Equals(d.FileName, candidate, StringComparison.OrdinalIgnoreCase));

        var name = Path.GetFileNameWithoutExtension(fileName);
        var extension = Path.GetExtension(fileName);
        var result = fileName;
        for (int i = 2; Taken(result); i++)
            result = $"{name} ({i}){extension}";
        return result;
    }
}
