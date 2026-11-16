using PetAtlas.Models;
using System.Text.Json;

namespace PetAtlas.Services;

/// <summary>
/// Calendar events, read from and saved to the local backup, and queued for the server.
/// The pet's name isn't stored with the event; it is looked up from the pets,
/// so renaming a pet updates its events too.
/// </summary>
public static class CalendarEventService
{
    public static Task<List<DashboardEvent>> GetAllAsync() =>
        LocalBackup.ReadAsync(() =>
        {
            var petNames = new Dictionary<string, string>();
            foreach (var pet in LocalBackup.Pets)
                petNames[pet.Id] = pet.Name;

            return LocalBackup.Events
                .OrderBy(e => e.Start)
                .Select(e =>
                {
                    var copy = e.Clone();
                    copy.PetName = copy.PetId is not null && petNames.TryGetValue(copy.PetId, out var name) ? name : null;
                    return copy;
                })
                .ToList();
        });

    /// <summary>Adds the event, or replaces the saved one with the same Id.</summary>
    public static async Task SaveAsync(DashboardEvent calendarEvent)
    {
        await LocalBackup.ChangeAsync(async () =>
        {
            var saved = calendarEvent.Clone();
            saved.ChangedAt = SyncService.UtcNow();
            saved.DeletedAt = null;
            if (saved.PetId is not null && !LocalBackup.Pets.Any(p => p.Id == saved.PetId))
                saved.PetId = null;   // a pet that no longer exists becomes "no pet"

            int index = LocalBackup.Events.FindIndex(e => e.Id == saved.Id);
            if (index >= 0)
                LocalBackup.Events[index] = saved;
            else
                LocalBackup.Events.Add(saved);
            await LocalBackup.SaveEventsAsync();

            var json = JsonSerializer.Serialize(saved, AppJsonContext.Default.DashboardEvent);
            await LocalBackup.EnqueueAsync(PendingChange.Upsert, PendingChange.EventEntity, saved.Id, json);
        });

        SyncService.ChangesWaiting();
    }

    public static async Task DeleteAsync(string id)
    {
        await LocalBackup.ChangeAsync(async () =>
        {
            LocalBackup.Events.RemoveAll(e => e.Id == id);
            await LocalBackup.SaveEventsAsync();
            await LocalBackup.EnqueueAsync(PendingChange.Delete, PendingChange.EventEntity, id, null);
        });

        SyncService.ChangesWaiting();
    }
}
