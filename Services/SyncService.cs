using PetAtlas.Models;
using System.Diagnostics;
using System.Text.Json;

namespace PetAtlas.Services;

/// <summary>
/// Keeps the local backup (LocalBackup) and the server in step.
///
/// App start (StartAsync):
///   1. The pages show the backup right away; nothing waits for the network.
///   2. Send the queue of changes made offline (pending-changes.json), oldest first.
///   3. GET /api/snapshot, download new or changed files to temporary names, then put
///      everything in place and save the backup files (meta.json last).
///   If the server can't be reached at any step, the existing backup simply stays.
///
/// While the app runs:
///   - Every change is saved in the backup and queued first, then sent (ChangesWaiting).
///     Queueing first means a change is never lost, even if the app is closed mid-send.
///   - The queue is sent again when the internet comes back, on pull-to-refresh and when the app resumes.
///   - Conflicts: the server keeps the change with the newest changedAt ("last write wins")
///     and always answers with its version, which then replaces ours.
/// </summary>
public static class SyncService
{
    const string UserIdKey = "logged_in_user_id";
    const string UserEmailKey = "logged_in_email";

    // Only one sync at a time. (LocalBackup has its own lock for the data.)
    static readonly SemaphoreSlim syncGate = new(1, 1);
    static bool started;

    // ---------- State for the pages and the banner ----------

    public static bool IsLoggedIn => Preferences.ContainsKey(UserIdKey);
    public static string UserEmail => Preferences.Get(UserEmailKey, "");

    /// <summary>True when the last attempt to reach the server failed.</summary>
    public static bool IsOffline { get; private set; }
    public static int PendingCount { get; private set; }
    public static DateTime? LastSyncUtc { get; private set; }

    /// <summary>IsOffline, PendingCount or LastSyncUtc changed (the banner listens to this).</summary>
    public static event Action? StatusChanged;

    /// <summary>Data from the server replaced some local data: pages should load again.</summary>
    public static event Action? DataChanged;

    /// <summary>
    /// The current time in UTC, rounded to whole milliseconds: MySQL's DATETIME(3) stores
    /// milliseconds, so a time that went to the server and back stays exactly equal.
    /// </summary>
    public static DateTime UtcNow()
    {
        var now = DateTime.UtcNow;
        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
    }

    static string Iso(DateTime utc) => utc.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'");

    // ---------- Logging in and out ----------

    public static async Task OnLoggedInAsync(LoginResponse login)
    {
        // The backup on this phone belongs to someone else: remove it first
        var previousUser = await LocalBackup.ReadAsync(() => LocalBackup.Meta.UserId);
        if (previousUser is int id && id != login.User.Id)
            await LocalBackup.ClearAsync();

        await ApiClient.SetTokenAsync(login.Token);
        Preferences.Set(UserIdKey, login.User.Id);
        Preferences.Set(UserEmailKey, login.User.Email);
        if (!string.IsNullOrWhiteSpace(login.User.Name))
            await SettingsService.SetUserNameAsync(login.User.Name);

        await LocalBackup.ChangeAsync(() =>
        {
            LocalBackup.Meta.UserId = login.User.Id;
            return LocalBackup.SaveMetaAsync();
        });
    }

    /// <summary>Logs out and deletes the backup and the queue (as asked: nothing stays on the phone).</summary>
    public static async Task LogoutAsync()
    {
        Stop();
        await syncGate.WaitAsync();   // let a running sync finish first
        try
        {
            await ApiClient.SetTokenAsync(null);
            Preferences.Remove(UserIdKey);
            Preferences.Remove(UserEmailKey);
            await LocalBackup.ClearAsync();
            IsOffline = false;
        }
        finally
        {
            syncGate.Release();
        }
        await RefreshStatusAsync();
    }

    /// <summary>
    /// The server refused the token (expired). The user has to log in again, but the backup
    /// and the queue stay: after logging in as the same user, the waiting changes are sent.
    /// </summary>
    public static async Task SessionExpiredAsync()
    {
        Stop();
        await ApiClient.SetTokenAsync(null);
        Preferences.Remove(UserIdKey);
    }

    // ---------- Starting ----------

    /// <summary>Called once when the main app is shown. Returns when the startup sync is done.</summary>
    public static async Task StartAsync()
    {
        if (started)
            return;
        started = true;

        Connectivity.Current.ConnectivityChanged += OnConnectivityChanged;

        await RefreshStatusAsync();   // the banner can show "3 changes waiting" from the backup straight away
        if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
            SetOffline(true);

        await DocumentService.ImportOldDocumentsAsync();
        await SyncNowAsync(full: true);
    }

    static void Stop()
    {
        if (!started)
            return;
        started = false;
        Connectivity.Current.ConnectivityChanged -= OnConnectivityChanged;
    }

    // Android reports network changes on a background thread; the work is done on the main thread,
    // like everything else in the app, so the lists are never used by two threads at once.
    static void OnConnectivityChanged(object? sender, ConnectivityChangedEventArgs e)
    {
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (e.NetworkAccess == NetworkAccess.None)
                SetOffline(true);
            else
                await SyncNowAsync();   // Internet, or only the local network (enough for a server on your PC)
        });
    }

    /// <summary>Call after changing the backup: updates the banner and sends the queue in the background.</summary>
    public static void ChangesWaiting() => _ = SendInBackgroundAsync();

    static async Task SendInBackgroundAsync()
    {
        await RefreshStatusAsync();
        if (!IsLoggedIn)
            return;

        await syncGate.WaitAsync();
        try
        {
            await SendPendingChangesAsync();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Sending changes failed: {ex}");
        }
        finally
        {
            syncGate.Release();
        }
        await RefreshStatusAsync();
    }

    // ---------- Syncing ----------

    /// <summary>
    /// Sends the queue, then gets the server's data: everything (full, at startup) or only
    /// what changed since the last sync. Returns true when the server was reached.
    /// </summary>
    public static async Task<bool> SyncNowAsync(bool full = false)
    {
        if (!IsLoggedIn)
            return false;

        await syncGate.WaitAsync();
        try
        {
            if (!await SendPendingChangesAsync())
                return false;

            var since = await LocalBackup.ReadAsync(() => LocalBackup.Meta.ServerTime);
            bool snapshot = full || since is null;
            var path = snapshot ? "api/snapshot" : $"api/sync?since={Uri.EscapeDataString(Iso(since!.Value))}";

            var data = await ApiClient.GetAsync(path, AppJsonContext.Default.SnapshotResponse);
            var downloads = await DownloadFilesAsync(data);
            await ApplyAsync(data, snapshot, downloads);

            await SendPendingChangesAsync();   // changes made while we were downloading
            SetOffline(false);
            DataChanged?.Invoke();
            return true;
        }
        catch (Exception ex) when (ApiClient.IsNetworkError(ex))
        {
            SetOffline(true);   // keep the existing backup; the app works from it
            return false;
        }
        catch (ApiException ex) when (ex.StatusCode == 401)
        {
            return false;       // App.xaml.cs shows the login page
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Sync failed: {ex}");
            return false;
        }
        finally
        {
            syncGate.Release();
            await RefreshStatusAsync();
        }
    }

    // ---------- 1. Sending the queue ----------

    /// <summary>Sends the waiting changes, oldest first. False when the server couldn't be reached.</summary>
    static async Task<bool> SendPendingChangesAsync()
    {
        if (Connectivity.Current.NetworkAccess == NetworkAccess.None)
        {
            SetOffline(true);
            return false;
        }

        bool anythingReplaced = false;
        while (true)
        {
            var change = await LocalBackup.ReadAsync(() => LocalBackup.Pending.FirstOrDefault());
            if (change is null)
                break;

            object? serverVersion = null;
            try
            {
                serverVersion = await SendChangeAsync(change);
            }
            catch (Exception ex) when (ApiClient.IsNetworkError(ex))
            {
                SetOffline(true);
                return false;   // stays in the queue, tried again later
            }
            catch (ApiException ex) when (ex.StatusCode == 401)
            {
                return false;
            }
            catch (Exception ex)
            {
                // The server refused it (400 bad data, 404 someone else's id, 413 too big, ...).
                // It will never be accepted, and keeping it would block every change behind it.
                Debug.WriteLine($"Dropped {change.Operation} {change.Entity} {change.Id}: {ex.Message}");
            }

            await LocalBackup.ChangeAsync(async () =>
            {
                // Removes this exact object: if the item was changed again while sending,
                // the newer change replaced it in the list and stays to be sent next.
                LocalBackup.Pending.Remove(change);
                await LocalBackup.SavePendingAsync();

                if (serverVersion is not null && ApplyServerItem(serverVersion))
                {
                    anythingReplaced = true;
                    await SaveAllDataAsync();
                }
            });

            SetOffline(false);
            await RefreshStatusAsync();
        }

        if (anythingReplaced)
            DataChanged?.Invoke();   // e.g. the server had a newer version (another phone changed it later)
        return true;
    }

    /// <summary>Sends one change. Returns the server's version of the item, if it sends one back.</summary>
    static async Task<object?> SendChangeAsync(PendingChange change)
    {
        var at = Uri.EscapeDataString(Iso(change.CreatedAt));

        switch (change.Entity, change.Operation)
        {
            case (PendingChange.PetEntity, PendingChange.Upsert):
                return await ApiClient.SendJsonAsync(HttpMethod.Put, $"api/pets/{change.Id}",
                    change.Body!, AppJsonContext.Default.Pet);

            case (PendingChange.PetEntity, PendingChange.Delete):
                await ApiClient.DeleteAsync($"api/pets/{change.Id}?changedAt={at}");
                return null;

            case (PendingChange.PetPhotoEntity, PendingChange.Upsert):
            {
                var pet = JsonSerializer.Deserialize(change.Body!, AppJsonContext.Default.Pet);
                var photo = pet?.PhotoFileName;
                if (photo is null || !File.Exists(LocalBackup.PhotoPath(photo)))
                    return null;   // replaced or removed since; that change is in the queue too

                return await ApiClient.UploadFileAsync(HttpMethod.Put, $"api/pets/{change.Id}/photo",
                    new Dictionary<string, string?> { ["fileName"] = photo },
                    "photo", LocalBackup.PhotoPath(photo), photo, AppJsonContext.Default.Pet);
            }

            case (PendingChange.PetPhotoEntity, PendingChange.Delete):
                await ApiClient.DeleteAsync($"api/pets/{change.Id}/photo");
                return null;

            case (PendingChange.EventEntity, PendingChange.Upsert):
                return await ApiClient.SendJsonAsync(HttpMethod.Put, $"api/events/{change.Id}",
                    change.Body!, AppJsonContext.Default.DashboardEvent);

            case (PendingChange.EventEntity, PendingChange.Delete):
                await ApiClient.DeleteAsync($"api/events/{change.Id}?changedAt={at}");
                return null;

            case (PendingChange.DocumentEntity, PendingChange.Upsert):
            {
                // The file is read from the backup now, so the newest text is sent
                var document = await LocalBackup.ReadAsync(() =>
                    LocalBackup.Documents.FirstOrDefault(d => d.Id == change.Id)?.Clone());
                if (document is null || !File.Exists(LocalBackup.DocumentPath(document)))
                    return null;   // deleted since; that delete is in the queue

                return await ApiClient.UploadFileAsync(HttpMethod.Put, $"api/documents/{change.Id}",
                    new Dictionary<string, string?>
                    {
                        ["fileName"] = document.FileName,
                        ["petId"] = document.PetId,
                        ["changedAt"] = Iso(document.ChangedAt),
                    },
                    "file", LocalBackup.DocumentPath(document), document.FileName,
                    AppJsonContext.Default.DocumentRecord);
            }

            case (PendingChange.DocumentEntity, PendingChange.Delete):
                await ApiClient.DeleteAsync($"api/documents/{change.Id}?changedAt={at}");
                return null;

            default:
                throw new InvalidOperationException($"Unknown change: {change.Operation} {change.Entity}");
        }
    }

    // ---------- 2. Downloading files ----------

    /// <summary>
    /// Downloads the document files and pet photos that are new or changed, each to [name].download.
    /// Nothing is replaced yet: if one download fails, all of them are thrown away and the old backup stays.
    /// </summary>
    static async Task<List<(string Temp, string Final)>> DownloadFilesAsync(SnapshotResponse data)
    {
        // Decide what is missing (inside the lock), download (outside it, so the app stays responsive)
        var needed = await LocalBackup.ReadAsync(() =>
        {
            var list = new List<(string Url, string Final)>();

            foreach (var document in data.Documents.Where(d => d.DeletedAt is null))
            {
                if (LocalBackup.HasPendingChange(PendingChange.DocumentEntity, document.Id))
                    continue;   // ours is newer

                var local = LocalBackup.Documents.FirstOrDefault(d => d.Id == document.Id);
                bool upToDate = local is not null
                    && local.ChangedAt == document.ChangedAt
                    && local.SizeBytes == document.SizeBytes
                    && File.Exists(LocalBackup.DocumentPath(local));

                if (!upToDate)
                    list.Add(($"api/files/{document.Id}", LocalBackup.DocumentPath(document)));
            }

            foreach (var pet in data.Pets.Where(p => p.DeletedAt is null && !string.IsNullOrEmpty(p.PhotoFileName)))
            {
                // Photo names are random, so a name we already have is the same picture
                var final = LocalBackup.PhotoPath(pet.PhotoFileName!);
                if (!LocalBackup.HasPendingChange(PendingChange.PetEntity, pet.Id) && !File.Exists(final))
                    list.Add(($"api/files/{pet.Id}", final));
            }
            return list;
        });

        var downloaded = new List<(string Temp, string Final)>();
        try
        {
            foreach (var (url, final) in needed)
            {
                var temp = final + ".download";
                try
                {
                    await ApiClient.DownloadFileAsync(url, temp);
                    downloaded.Add((temp, final));
                }
                catch (ApiException ex) when (ex.StatusCode == 404)
                {
                    Debug.WriteLine($"{url} is gone (deleted just now?); skipped");
                }
            }
            return downloaded;
        }
        catch
        {
            foreach (var (temp, _) in downloaded)
                AtomicFile.TryDelete(temp);
            throw;
        }
    }

    // ---------- 3. Putting the new data in place ----------

    static Task ApplyAsync(SnapshotResponse data, bool snapshot, List<(string Temp, string Final)> downloads) =>
        LocalBackup.ChangeAsync(async () =>
        {
            // The downloads all worked: now replace the files (renames are instant)
            foreach (var (temp, final) in downloads)
                File.Move(temp, final, overwrite: true);

            if (snapshot)
            {
                ReplaceEverything(data);
            }
            else
            {
                foreach (var pet in data.Pets) ApplyServerItem(pet);
                foreach (var calendarEvent in data.Events) ApplyServerItem(calendarEvent);
                foreach (var document in data.Documents) ApplyServerItem(document);
            }

            // The data files first, meta.json last: meta.json only says "synced" when the rest is saved
            await SaveAllDataAsync();
            LocalBackup.Meta.ServerTime = data.ServerTime;
            LocalBackup.Meta.LastSyncUtc = DateTime.UtcNow;
            await LocalBackup.SaveMetaAsync();

            if (snapshot)
                RemoveUnusedFiles();
        });

    static async Task SaveAllDataAsync()
    {
        await LocalBackup.SavePetsAsync();
        await LocalBackup.SaveEventsAsync();
        await LocalBackup.SaveDocumentsAsync();
    }

    /// <summary>
    /// A snapshot replaces the lists, except for items with changes still in the queue:
    /// for those, the local copy is newer than what the server has.
    /// </summary>
    static void ReplaceEverything(SnapshotResponse data)
    {
        LocalBackup.Pets = KeepPendingLocal(data.Pets, LocalBackup.Pets, p => p.Id, PendingChange.PetEntity);
        LocalBackup.Events = KeepPendingLocal(data.Events, LocalBackup.Events, e => e.Id, PendingChange.EventEntity);

        var documents = KeepPendingLocal(data.Documents, LocalBackup.Documents, d => d.Id, PendingChange.DocumentEntity);
        foreach (var document in documents)
        {
            var old = LocalBackup.Documents.FirstOrDefault(d => d.Id == document.Id);
            if (old is not null)
                MoveIfRenamed(old, document);
        }
        LocalBackup.Documents = documents;
    }

    static List<T> KeepPendingLocal<T>(List<T> fromServer, List<T> local, Func<T, string> id, string entity)
    {
        var result = fromServer.Where(item => !LocalBackup.HasPendingChange(entity, id(item))).ToList();
        result.AddRange(local.Where(item => LocalBackup.HasPendingChange(entity, id(item))));
        return result;
    }

    /// <summary>
    /// Puts one item from the server into the backup (a sync row, or the answer to one of our changes).
    /// Returns true if something changed. Call inside LocalBackup.ChangeAsync.
    /// </summary>
    static bool ApplyServerItem(object item)
    {
        switch (item)
        {
            case Pet pet:
                return Apply(LocalBackup.Pets, pet, pet.Id, pet.DeletedAt, pet.ChangedAt, PendingChange.PetEntity,
                    p => p.ChangedAt, removed =>
                    {
                        PetService.DeletePhoto(removed.PhotoFileName);
                        foreach (var e in LocalBackup.Events.Where(e => e.PetId == removed.Id)) e.PetId = null;
                        foreach (var d in LocalBackup.Documents.Where(d => d.PetId == removed.Id)) d.PetId = null;
                    });

            case DashboardEvent calendarEvent:
                return Apply(LocalBackup.Events, calendarEvent, calendarEvent.Id, calendarEvent.DeletedAt,
                    calendarEvent.ChangedAt, PendingChange.EventEntity, e => e.ChangedAt, _ => { });

            case DocumentRecord document:
            {
                if (LocalBackup.HasPendingChange(PendingChange.DocumentEntity, document.Id))
                    return false;   // keep our newer copy, file name included

                var old = LocalBackup.Documents.FirstOrDefault(d => d.Id == document.Id);
                bool changed = Apply(LocalBackup.Documents, document, document.Id, document.DeletedAt,
                    document.ChangedAt, PendingChange.DocumentEntity, d => d.ChangedAt,
                    removed => DeleteFolder(Path.GetDirectoryName(LocalBackup.DocumentPath(removed))));

                // The server renamed it ("Notes (2).txt" because another phone also made a "Notes.txt")
                if (old is not null && document.DeletedAt is null && old.FileName != document.FileName)
                {
                    MoveIfRenamed(old, document);
                    changed = true;
                }
                return changed;
            }

            default:
                return false;
        }
    }

    static bool Apply<T>(List<T> list, T fromServer, string id, DateTime? deletedAt, DateTime changedAt,
        string entity, Func<T, DateTime> getChangedAt, Action<T> onRemoved)
    {
        if (LocalBackup.HasPendingChange(entity, id))
            return false;   // our change is newer and still on its way to the server

        int index = list.FindIndex(item => IdOf(item) == id);

        if (deletedAt is not null)
        {
            if (index < 0)
                return false;
            onRemoved(list[index]);
            list.RemoveAt(index);
            return true;
        }

        if (index < 0)
        {
            list.Add(fromServer);
            return true;
        }

        bool changed = getChangedAt(list[index]) != changedAt;
        list[index] = fromServer;
        return changed;
    }

    static string IdOf<T>(T item) => item switch
    {
        Pet p => p.Id,
        DashboardEvent e => e.Id,
        DocumentRecord d => d.Id,
        _ => ""
    };

    // ---------- Files in the backup ----------

    static void MoveIfRenamed(DocumentRecord old, DocumentRecord renamed)
    {
        var oldPath = LocalBackup.DocumentPath(old);
        var newPath = LocalBackup.DocumentPath(renamed);
        if (oldPath == newPath)
            return;

        try
        {
            if (File.Exists(newPath))
                AtomicFile.TryDelete(oldPath);       // the new version was just downloaded
            else if (File.Exists(oldPath))
                File.Move(oldPath, newPath);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not rename {oldPath}: {ex.Message}");
        }
    }

    /// <summary>After a snapshot: deletes files of documents and photos that no longer exist.</summary>
    static void RemoveUnusedFiles()
    {
        try
        {
            if (Directory.Exists(LocalBackup.DocumentsFolder))
            {
                foreach (var folder in Directory.GetDirectories(LocalBackup.DocumentsFolder))
                {
                    var document = LocalBackup.Documents.FirstOrDefault(d => d.Id == Path.GetFileName(folder));
                    if (document is null)
                    {
                        DeleteFolder(folder);
                        continue;
                    }
                    foreach (var file in Directory.GetFiles(folder))
                    {
                        if (file != LocalBackup.DocumentPath(document))
                            AtomicFile.TryDelete(file);
                    }
                }
            }

            if (Directory.Exists(LocalBackup.PhotosFolder))
            {
                var used = LocalBackup.Pets
                    .Where(p => !string.IsNullOrEmpty(p.PhotoFileName))
                    .Select(p => LocalBackup.PhotoPath(p.PhotoFileName!))
                    .ToHashSet();

                // A photo picked on the edit page isn't used by a pet until it's saved,
                // so only photos older than an hour are removed.
                foreach (var file in Directory.GetFiles(LocalBackup.PhotosFolder))
                {
                    if (!used.Contains(file) && File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddHours(-1))
                        AtomicFile.TryDelete(file);
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Cleaning up backup files failed: {ex.Message}");
        }
    }

    static void DeleteFolder(string? folder)
    {
        try
        {
            if (folder is not null && Directory.Exists(folder))
                Directory.Delete(folder, recursive: true);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not delete {folder}: {ex.Message}");
        }
    }

    // ---------- Status ----------

    static void SetOffline(bool offline)
    {
        if (IsOffline == offline)
            return;
        IsOffline = offline;
        StatusChanged?.Invoke();
    }

    static async Task RefreshStatusAsync()
    {
        (PendingCount, LastSyncUtc) = await LocalBackup.ReadAsync(() =>
            (LocalBackup.Pending.Count, LocalBackup.Meta.LastSyncUtc));
        StatusChanged?.Invoke();
    }
}
