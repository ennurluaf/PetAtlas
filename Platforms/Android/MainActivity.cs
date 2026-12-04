using Android.App;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.View;

namespace PetAtlas
{
    [Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop, ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
    public class MainActivity : MauiAppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            UpdateSystemBars();

            // The theme can change while the app runs (Profile > Theme, or the phone's dark mode)
            if (Microsoft.Maui.Controls.Application.Current is { } app)
                app.RequestedThemeChanged += (_, _) => UpdateSystemBars();
        }

        /// <summary>
        /// Light theme: light status bar with dark icons. Dark theme: dark bar with light icons.
        /// Without this, Android keeps white icons on our light background, so they're invisible.
        /// </summary>
        void UpdateSystemBars()
        {
            if (Window is not { } window)
                return;

            bool dark = Microsoft.Maui.Controls.Application.Current?.RequestedTheme == AppTheme.Dark;

            // Same colors as BackgroundLight / BackgroundDark (Resources/Styles/Colors.xaml).
            // From Android 15 the bar is always transparent and shows the page behind it.
            if (!OperatingSystem.IsAndroidVersionAtLeast(35))
            {
                var color = Android.Graphics.Color.ParseColor(dark ? "#0E1A1C" : "#EEF4F3");
                window.SetStatusBarColor(color);
                window.SetNavigationBarColor(color);
            }

            if (WindowCompat.GetInsetsController(window, window.DecorView) is not { } bars)
                return;
            bars.AppearanceLightStatusBars = !dark;       // true = dark icons
            bars.AppearanceLightNavigationBars = !dark;
        }
    }
}
