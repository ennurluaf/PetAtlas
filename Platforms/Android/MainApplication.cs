using Android.App;
using Android.Runtime;

namespace PetAtlas
{
    // Android blocks plain http:// (only https:// is allowed) since Android 9.
    // Debug builds talk to the Node server on your PC, which has no certificate, and your PC's IP
    // changes whenever the router hands out a new one. So Debug builds may use plain HTTP to any
    // address. Release builds keep Android's rule: HTTPS only (nginx + certbot on the real server).
#if DEBUG
    [Application(UsesCleartextTraffic = true)]
#else
    [Application(UsesCleartextTraffic = false)]
#endif
    public class MainApplication : MauiApplication
    {
        public MainApplication(IntPtr handle, JniHandleOwnership ownership)
            : base(handle, ownership)
        {
        }

        protected override MauiApp CreateMauiApp() => MauiProgram.CreateMauiApp();
    }
}
