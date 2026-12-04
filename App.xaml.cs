using PetAtlas.Pages;
using PetAtlas.Services;

namespace PetAtlas
{
    public partial class App : Application
    {
        public App()
        {
            InitializeComponent();
            ProfilePage.ApplySavedTheme();   // from Preferences, no network needed
            ApiClient.Unauthorized += OnUnauthorized;
            SyncService.OfflineLoginRejected += OnOfflineLoginRejected;
        }

        // Logged in: the tabs, filled from the local backup straight away, while the startup
        // sync (send the queue, download the snapshot) runs in the background.
        // Not logged in: the login page. Also after an offline login once the app restarted,
        // because the password needed to log in on the server is only kept in memory.
        protected override Window CreateWindow(IActivationState? activationState)
        {
            if (!SyncService.IsLoggedIn)
                return new Window(new LoginPage());
            if (SyncService.NeedsPassword)
                return new Window(new LoginPage("Enter your password to continue. This works without internet too."));

            var window = new Window(new AppShell());
            _ = SyncService.StartAsync();
            return window;
        }

        // To the background (home button, another app, screen off): send waiting changes now
        protected override void OnSleep()
        {
            base.OnSleep();
            SyncService.OnAppSleeping();
        }

        // Back from the background (e.g. after a phone call): send the queue and get what changed
        protected override void OnResume()
        {
            base.OnResume();
            SyncService.OnAppResumed();
        }

        public static void ShowMainApp()
        {
            SetPage(new AppShell());
            _ = SyncService.StartAsync();
        }

        public static void ShowLogin(string? notice = null) => SetPage(new LoginPage(notice));

        static void SetPage(Page page)
        {
            if (Current?.Windows.FirstOrDefault() is Window window)
                window.Page = page;
        }

        // The server refused the token: log in again. The backup and the queue are kept.
        static void OnUnauthorized() => MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (Current?.Windows.FirstOrDefault()?.Page is LoginPage)
                return;   // several requests can fail at once; one login page is enough

            await SyncService.SessionExpiredAsync();
            ShowLogin("Your login has expired. Log in again; changes that haven't synced yet are kept.");
        });

        // Logged in offline, but the server refused the password once it was reachable
        static void OnOfflineLoginRejected() => MainThread.BeginInvokeOnMainThread(async () =>
        {
            await SyncService.SessionExpiredAsync();
            ShowLogin("The server didn't accept your password. Maybe it was changed on another device. Log in again; changes that haven't synced yet are kept.");
        });
    }
}
