using Microsoft.Extensions.Logging;

namespace PetAtlas
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
    System.Diagnostics.Debug.WriteLine($"CRASH: {e.ExceptionObject}");

#if ANDROID
            Android.Runtime.AndroidEnvironment.UnhandledExceptionRaiser += (s, e) =>
                System.Diagnostics.Debug.WriteLine($"ANDROID CRASH: {e.Exception}");
#endif

            UiTweaks.Apply();

#if DEBUG
            builder.Logging.AddDebug();
#endif

            return builder.Build();
        }
    }
}
