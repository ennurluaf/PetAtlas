using PetAtlas.Models;
using PetAtlas.Services;
using System.Collections.ObjectModel;

namespace PetAtlas.Pages;

public partial class ProfilePage : ContentPage
{
    // Settings are saved on this phone through SettingsService; pets come from the local backup

    static readonly string[] ReminderOptions = { "15 minutes before", "1 hour before", "1 day before" };

    bool isLoading;   // stops the Toggled/SelectedIndexChanged handlers from saving while we fill in values

    public ProfilePage()
    {
        InitializeComponent();
        BindingContext = this;
        ReminderPicker.ItemsSource = ReminderOptions;
    }

    // ---------- Properties the XAML binds to ----------

    public string UserName => SettingsService.UserName;

    public string Initials
    {
        get
        {
            var parts = UserName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var letters = string.Concat(parts.Take(2).Select(p => char.ToUpper(p[0])));
            return letters.Length > 0 ? letters : "?";
        }
    }

    public int UpcomingCount { get; private set; }
    public int DocumentCount { get; private set; }
    public int PetCount => Pets.Count;

    public ObservableCollection<Pet> Pets { get; } = new();

    public string VersionText => AppInfo.Current.VersionString;

    public string AccountText => SyncService.UserEmail;

    public string ServerText => AppConfig.ApiBaseUrl;

    /// <summary>"Synced 14:32", "3 changes waiting", "Offline": shown in the Sync row.</summary>
    public string SyncText
    {
        get
        {
            int waiting = SyncService.PendingCount;
            if (waiting > 0)
                return waiting == 1 ? "1 change waiting" : $"{waiting} changes waiting";
            if (SyncService.IsOffline)
                return "Offline";
            return SyncService.LastSyncUtc is DateTime synced ? $"Synced {synced.ToLocalTime():d MMM, HH:mm}" : "Not synced yet";
        }
    }

    // ---------- Theme (call ApplySavedTheme from App.xaml.cs) ----------

    /// <summary>Applies the theme the user picked last time. Call this once at startup.</summary>
    public static void ApplySavedTheme()
    {
        if (Application.Current is not null)
            Application.Current.UserAppTheme = SettingsService.Theme;
    }

    // ---------- Loading ----------

    // Also runs when you come back from a pet page, so added/edited/deleted pets show up
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        SyncService.DataChanged += OnDataChanged;
        SyncService.StatusChanged += OnStatusChanged;
        OnPropertyChanged(nameof(SyncText));
        LoadSettings();
        await LoadDataAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        SyncService.DataChanged -= OnDataChanged;
        SyncService.StatusChanged -= OnStatusChanged;
    }

    async void OnDataChanged() => await LoadDataAsync();

    void OnStatusChanged() => MainThread.BeginInvokeOnMainThread(() => OnPropertyChanged(nameof(SyncText)));

    // The "Sync" row: sync right now and say how it went
    async void OnSyncTapped(object? sender, TappedEventArgs e)
    {
        bool reached = await SyncService.SyncNowAsync(reason: "Sync now (Profile)");
        if (!reached)
            await DisplayAlertAsync("Couldn't sync",
                $"The server at {AppConfig.ApiBaseUrl} can't be reached. Your changes are safe on this phone and are sent automatically once it can.",
                "OK");
        await LoadDataAsync();
    }

    async void OnRefreshing(object? sender, EventArgs e)
    {
        await SyncService.SyncNowAsync();
        await LoadDataAsync();
        Refresher.IsRefreshing = false;
    }

    void LoadSettings()
    {
        isLoading = true;

        RemindersSwitch.IsToggled = SettingsService.RemindersEnabled;
        ReminderPicker.SelectedIndex = SettingsService.ReminderTime;   // default: "1 hour before"
        ReminderPicker.IsEnabled = RemindersSwitch.IsToggled;
        ReminderPicker.Opacity = RemindersSwitch.IsToggled ? 1 : 0.4;

        UpdateThemeButtons();

        OnPropertyChanged(nameof(UserName));
        OnPropertyChanged(nameof(Initials));

        isLoading = false;
    }

    async Task LoadDataAsync()
    {
        try
        {
            UpcomingCount = (await CalendarEventService.GetAllAsync()).Count(e => e.Start >= DateTime.Now);
            DocumentCount = await DocumentService.CountAsync();

            var pets = await PetService.GetAllAsync();
            Pets.Clear();
            foreach (var pet in pets)
                Pets.Add(pet);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Loading profile data failed: {ex}");
        }

        OnPropertyChanged(nameof(UpcomingCount));
        OnPropertyChanged(nameof(DocumentCount));
        OnPropertyChanged(nameof(PetCount));
    }

    // ---------- Pets ----------

    async void OnPetTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is Pet pet)
            await Shell.Current.GoToAsync(Routes.Pet, new Dictionary<string, object> { ["PetId"] = pet.Id });
    }

    // No PetId = a new pet
    async void OnAddPetTapped(object? sender, TappedEventArgs e) => await Shell.Current.GoToAsync(Routes.PetEdit);

    // ---------- Name ----------

    async void OnEditNameTapped(object? sender, TappedEventArgs e)
    {
        var name = await DisplayPromptAsync("Your name", "This is shown on your profile.",
            accept: "Save", cancel: "Cancel", maxLength: 40, initialValue: UserName);

        // null = Cancel was pressed
        if (string.IsNullOrWhiteSpace(name))
            return;

        var save = SettingsService.SetUserNameAsync(name.Trim());
        OnPropertyChanged(nameof(UserName));
        OnPropertyChanged(nameof(Initials));
        await SaveSettingAsync(save);
    }

    // ---------- Appearance ----------

    async void OnThemeClicked(object? sender, EventArgs e)
    {
        if (sender is not Button button || Application.Current is null)
            return;

        var theme = Enum.Parse<AppTheme>(button.ClassId);   // "Unspecified", "Light" or "Dark"
        Application.Current.UserAppTheme = theme;           // the whole app switches right away
        UpdateThemeButtons();
        await SaveSettingAsync(SettingsService.SetThemeAsync(theme));
    }

    void UpdateThemeButtons()
    {
        var current = Application.Current?.UserAppTheme ?? AppTheme.Unspecified;

        foreach (var button in new[] { ThemeSystemButton, ThemeLightButton, ThemeDarkButton })
        {
            if (button.ClassId == current.ToString())
            {
                SetThemeColor(button, BackgroundColorProperty, "Primary", "PrimaryDark");
                SetThemeColor(button, Button.TextColorProperty, "White", "PrimaryDarkText");
            }
            else
            {
                button.BackgroundColor = Colors.Transparent;
                SetThemeColor(button, Button.TextColorProperty, "TextSecondaryLight", "TextSecondaryDark");
            }
        }
    }

    // ---------- Notifications ----------
    // These only save the choice. Actually sending notifications needs a package
    // such as Plugin.LocalNotification.

    async void OnRemindersToggled(object? sender, ToggledEventArgs e)
    {
        ReminderPicker.IsEnabled = e.Value;
        ReminderPicker.Opacity = e.Value ? 1 : 0.4;

        if (!isLoading)
            await SaveSettingAsync(SettingsService.SetRemindersEnabledAsync(e.Value));
    }

    async void OnReminderTimeChanged(object? sender, EventArgs e)
    {
        if (!isLoading && ReminderPicker.SelectedIndex >= 0)
            await SaveSettingAsync(SettingsService.SetReminderTimeAsync(ReminderPicker.SelectedIndex));
    }

    // ---------- Reset ----------

    async void OnResetTapped(object? sender, TappedEventArgs e)
    {
        bool confirm = await DisplayAlertAsync("Reset settings?",
            "Your name, theme and reminder settings go back to their defaults. Pets and documents are kept.",
            "Reset", "Cancel");
        if (!confirm)
            return;

        var reset = SettingsService.ResetAsync();

        if (Application.Current is not null)
            Application.Current.UserAppTheme = AppTheme.Unspecified;

        LoadSettings();
        await SaveSettingAsync(reset);
    }

    // ---------- Server address ----------

    // When your PC gets a new IP, the app can't reach the server any more.
    // Change the address here; the waiting changes are sent right away.
    async void OnServerTapped(object? sender, TappedEventArgs e)
    {
        var typed = await DisplayPromptAsync("Server address",
            $"For example http://192.168.1.20:3080 (your PC's IP, see ipconfig).\nLeave empty for the default: {AppConfig.DefaultApiBaseUrl}",
            accept: "Save", cancel: "Cancel", initialValue: AppConfig.ApiBaseUrl, keyboard: Keyboard.Url);

        if (typed is null)
            return;   // Cancel

        if (typed.Trim().Length > 0 && AppConfig.Normalize(typed) is null)
        {
            await DisplayAlertAsync("Not a valid address", "Use something like http://192.168.1.20:3080", "OK");
            return;
        }

        AppConfig.ApiBaseUrl = typed;   // empty = back to the default
        OnPropertyChanged(nameof(ServerText));

        bool reached = await SyncService.SyncNowAsync(reason: "server address changed");
        if (!reached)
            await DisplayAlertAsync("Still can't reach the server",
                $"Nothing answers at {AppConfig.ApiBaseUrl}. Check that the server is running and that your phone and PC are on the same Wi-Fi.",
                "OK");
        await LoadDataAsync();
    }

    // ---------- Log out ----------

    async void OnLogoutTapped(object? sender, TappedEventArgs e)
    {
        const string keep = "Log out";
        const string remove = "Log out and remove data from this phone";

        // Try to send waiting changes first, so nothing is left behind if the server can be reached
        if (SyncService.PendingCount > 0)
            await SyncService.SyncNowAsync(reason: "before logging out");

        int waiting = SyncService.PendingCount;
        var title = waiting == 0
            ? "Log out?"
            : $"Log out? {(waiting == 1 ? "1 change hasn't" : $"{waiting} changes haven't")} synced yet.";

        // "Log out" keeps the offline copy, so you can log in again later even without internet
        // (waiting changes are sent then). The other choice leaves nothing of yours on the phone.
        var choice = await DisplayActionSheetAsync(title, "Cancel", null, keep, remove);
        if (choice != keep && choice != remove)
            return;

        if (choice == remove && waiting > 0 &&
            !await DisplayAlertAsync("Remove unsynced changes?",
                $"{(waiting == 1 ? "1 change" : $"{waiting} changes")} will be lost. Connect to the internet and pull down to sync first to keep them.",
                "Remove", "Cancel"))
            return;

        await SyncService.LogoutAsync(removeData: choice == remove);
        App.ShowLogin();
    }
    // ---------- Helpers ----------

    async Task SaveSettingAsync(Task save)
    {
        try
        {
            await save;
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't save the setting", ex.Message, "OK");
        }
    }

    // Code version of {AppThemeBinding Light=..., Dark=...} using keys from Colors.xaml
    static void SetThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey) =>
        target.SetAppThemeColor(property, Palette.Get(lightKey, Colors.Black), Palette.Get(darkKey, Colors.White));
}
