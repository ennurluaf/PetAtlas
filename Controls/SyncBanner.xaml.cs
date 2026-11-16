using PetAtlas.Services;

namespace PetAtlas.Controls;

public partial class SyncBanner : ContentView
{
    public SyncBanner()
    {
        InitializeComponent();

        // Listen only while on screen; otherwise a closed page would be kept alive by the event
        Loaded += (_, _) => { SyncService.StatusChanged += OnStatusChanged; Update(); };
        Unloaded += (_, _) => SyncService.StatusChanged -= OnStatusChanged;
    }

    void OnStatusChanged() => MainThread.BeginInvokeOnMainThread(Update);

    void Update()
    {
        var parts = new List<string>();

        if (SyncService.IsOffline)
        {
            parts.Add(SyncService.LastSyncUtc is DateTime synced
                ? $"Offline – showing data from {synced.ToLocalTime():d MMM, HH:mm}"
                : "Offline – nothing downloaded yet");
        }

        int waiting = SyncService.PendingCount;
        if (waiting > 0)
            parts.Add(waiting == 1 ? "1 change waiting to sync" : $"{waiting} changes waiting to sync");

        MessageLabel.Text = string.Join("\n", parts);
        IsVisible = parts.Count > 0;
    }
}
