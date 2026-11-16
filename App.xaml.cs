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
        }

        // Logged in: the tabs, filled from the local backup straight away, while the startup
        // sync (send the queue, download the snapshot) runs in the background.
        // Not logged in: the login page.
        protected override Window CreateWindow(IActivationState? activationState)
        {
            if (!SyncService.IsLoggedIn)
                return new Window(new LoginPage());

            var window = new Window(new AppShell());
            _ = SyncService.StartAsync();
            return window;
        }

        // Back from the background (e.g. after a phone call): send the queue and get what changed
        protected override void OnResume()
        {
            base.OnResume();
            if (SyncService.IsLoggedIn)
                _ = SyncService.SyncNowAsync();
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
    }
}
