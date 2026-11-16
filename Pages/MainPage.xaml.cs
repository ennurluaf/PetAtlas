using PetAtlas.Models;
using PetAtlas.Services;
using System.Collections.ObjectModel;

namespace PetAtlas.Pages;

public partial class MainPage : ContentPage
{
    const int MaxEvents = 4;     // "Next up" + up to 3 more
    const int MaxDocuments = 4;

    DashboardEvent? nextEvent;

    public MainPage()
    {
        InitializeComponent();
        BindingContext = this;   // the XAML binds to the properties below
    }

    // ---------- Properties the XAML binds to ----------

    public string Greeting => DateTime.Now.Hour switch
    {
        < 12 => "Good morning",
        < 18 => "Good afternoon",
        _ => "Good evening"
    };

    public string TodayText => DateTime.Now.ToString("dddd d MMMM");

    public DashboardEvent? NextEvent
    {
        get => nextEvent;
        private set
        {
            nextEvent = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasEvents));
            OnPropertyChanged(nameof(HasNoEvents));
        }
    }

    public bool HasEvents => NextEvent is not null;
    public bool HasNoEvents => NextEvent is null;

    public ObservableCollection<DashboardEvent> LaterEvents { get; } = new();
    public bool HasLaterEvents => LaterEvents.Count > 0;

    public ObservableCollection<RecentDocument> RecentDocuments { get; } = new();

    // ---------- Loading ----------

    // Runs every time the Dashboard becomes visible, also when you come back from the document viewer,
    // so new, edited and deleted files show up right away.
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        SyncService.DataChanged += OnDataChanged;   // new data from the server while this page is open
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        SyncService.DataChanged -= OnDataChanged;
    }

    async void OnDataChanged() => await LoadAsync();

    // Pull down: send waiting changes and get the newest data, then show it
    async void OnRefreshing(object? sender, EventArgs e)
    {
        await SyncService.SyncNowAsync();
        await LoadAsync();
        Refresher.IsRefreshing = false;
    }

    async Task LoadAsync()
    {
        await LoadEventsAsync();
        await LoadDocumentsAsync();
    }

    async Task LoadEventsAsync()
    {
        var now = DateTime.Now;

        List<DashboardEvent> upcoming;
        try
        {
            upcoming = (await CalendarEventService.GetAllAsync())
                .Where(e => e.Start >= now)
                .OrderBy(e => e.Start)
                .Take(MaxEvents)
                .ToList();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't load appointments", ex.Message, "OK");
            upcoming = new List<DashboardEvent>();
        }

        NextEvent = upcoming.FirstOrDefault();

        LaterEvents.Clear();
        foreach (var e in upcoming.Skip(1))
            LaterEvents.Add(e);
        OnPropertyChanged(nameof(HasLaterEvents));

        OnPropertyChanged(nameof(Greeting));
        OnPropertyChanged(nameof(TodayText));
    }

    async Task LoadDocumentsAsync()
    {
        try
        {
            var docs = await DocumentService.GetRecentAsync(MaxDocuments);

            RecentDocuments.Clear();
            for (int i = 0; i < docs.Count; i++)
            {
                docs[i].ShowDivider = i < docs.Count - 1;   // no line under the last row
                RecentDocuments.Add(docs[i]);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Loading documents failed: {ex}");
        }
    }

    // ---------- Taps ----------

    async void OnDocumentTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is RecentDocument doc)
            await DocumentActions.OpenAsync(doc);
    }

    async void OnAddDocumentTapped(object? sender, TappedEventArgs e) => await DocumentActions.CreateAsync(this);

    async void OnOpenCalendarTapped(object? sender, TappedEventArgs e) => await GoToTab("//Calendar");

    async void OnOpenDocumentsTapped(object? sender, TappedEventArgs e) => await GoToTab("//Documents");

    async Task GoToTab(string route)
    {
        try
        {
            await Shell.Current.GoToAsync(route);
        }
        catch (Exception)
        {
            // Happens when no tab in AppShell.xaml has this Route
            await DisplayAlertAsync("Tab not found",
                $"Add Route=\"{route.TrimStart('/')}\" to that tab's ShellContent in AppShell.xaml.", "OK");
        }
    }
}
