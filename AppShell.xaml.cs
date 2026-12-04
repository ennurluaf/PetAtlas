namespace PetAtlas
{
    public partial class AppShell : Shell
    {
        public AppShell()
        {
            InitializeComponent();
            Routes.Register();
        }

        // Switching tabs (or opening/closing a page): get fresh data if the last sync is a while ago
        protected override void OnNavigated(ShellNavigatedEventArgs args)
        {
            base.OnNavigated(args);
            Services.SyncService.SyncIfStale($"opened {args.Current?.Location}");
        }
    }
}
