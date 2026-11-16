using PetAtlas.Models;
using System.Text.Json;

namespace PetAtlas.Services;

/// <summary>
/// Pets, read from and saved to the local backup (LocalBackup). Every change is also queued
/// for the server; SyncService sends it as soon as there is a connection.
/// Photos are files in backup/files/photos/ (the Image control needs a file).
/// Pages always get copies (Clone), so nothing changes until SaveAsync is called.
/// </summary>
public static class PetService
{
    public static string PhotoFolder => LocalBackup.PhotosFolder;

    // ---------- Reading ----------

    /// <summary>All pets, sorted by name.</summary>
    public static Task<List<Pet>> GetAllAsync() =>
        LocalBackup.ReadAsync(() => LocalBackup.Pets
            .Select(p => p.Clone())
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList());

    public static Task<Pet?> GetAsync(string id) =>
        LocalBackup.ReadAsync(() => LocalBackup.Pets.FirstOrDefault(p => p.Id == id)?.Clone());

    // ---------- Changing ----------

    /// <summary>Adds the pet, or replaces the saved one with the same Id (photo included).</summary>
    public static async Task SaveAsync(Pet pet)
    {
        await LocalBackup.ChangeAsync(async () =>
        {
            var saved = pet.Clone();
            saved.ChangedAt = SyncService.UtcNow();   // decides who wins if another phone changes it too
            saved.DeletedAt = null;

            int index = LocalBackup.Pets.FindIndex(p => p.Id == pet.Id);
            var oldPhoto = index >= 0 ? LocalBackup.Pets[index].PhotoFileName : null;
            if (index >= 0)
                LocalBackup.Pets[index] = saved;
            else
                LocalBackup.Pets.Add(saved);
            await LocalBackup.SavePetsAsync();

            // Queue it for the server: first the pet, then (if it changed) its photo
            var json = JsonSerializer.Serialize(saved, AppJsonContext.Default.Pet);
            await LocalBackup.EnqueueAsync(PendingChange.Upsert, PendingChange.PetEntity, saved.Id, json);

            if (saved.PhotoFileName != oldPhoto)
            {
                var operation = saved.PhotoFileName is null ? PendingChange.Delete : PendingChange.Upsert;
                await LocalBackup.EnqueueAsync(operation, PendingChange.PetPhotoEntity, saved.Id, json);
            }
        });

        SyncService.ChangesWaiting();
    }

    /// <summary>Removes the pet and its photo. Their events and documents stay, without a pet.</summary>
    public static async Task DeleteAsync(Pet pet)
    {
        string? photo = pet.PhotoFileName;

        await LocalBackup.ChangeAsync(async () =>
        {
            int index = LocalBackup.Pets.FindIndex(p => p.Id == pet.Id);
            if (index >= 0)
            {
                photo = LocalBackup.Pets[index].PhotoFileName;
                LocalBackup.Pets.RemoveAt(index);
            }

            // What ON DELETE SET NULL does in MySQL (the server does the same)
            foreach (var e in LocalBackup.Events.Where(e => e.PetId == pet.Id))
                e.PetId = null;
            foreach (var d in LocalBackup.Documents.Where(d => d.PetId == pet.Id))
                d.PetId = null;

            await LocalBackup.SavePetsAsync();
            await LocalBackup.SaveEventsAsync();
            await LocalBackup.SaveDocumentsAsync();

            LocalBackup.Pending.RemoveAll(p => p.Entity == PendingChange.PetPhotoEntity && p.Id == pet.Id);
            await LocalBackup.EnqueueAsync(PendingChange.Delete, PendingChange.PetEntity, pet.Id, null);
        });

        DeletePhoto(photo);
        SyncService.ChangesWaiting();
    }

    // ---------- Photos (local files) ----------

    /// <summary>Copies a picked or taken photo into the photo folder and returns its new file name.
    /// It is uploaded to the server when the pet is saved.</summary>
    public static async Task<string> SavePhotoAsync(FileResult photo)
    {
        var extension = Path.GetExtension(photo.FileName);
        if (string.IsNullOrEmpty(extension))
            extension = ".jpg";

        // A new random name each time, so the app never shows an old cached image
        var fileName = $"{Guid.NewGuid():N}{extension}";

        await using var source = await photo.OpenReadAsync();
        await AtomicFile.CopyAsync(source, LocalBackup.PhotoPath(fileName));
        return fileName;
    }

    /// <summary>Deletes the local copy of a photo.</summary>
    public static void DeletePhoto(string? fileName)
    {
        if (!string.IsNullOrEmpty(fileName))
            AtomicFile.TryDelete(LocalBackup.PhotoPath(fileName));
    }
}
