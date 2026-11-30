namespace PetAtlas.Services;

/// <summary>
/// Where the server is. Debug builds talk to the Node server on your PC,
/// Release builds to the HTTPS address of your real server.
/// The login page can override the address (saved in Preferences), handy when your PC's IP changes.
/// </summary>
public static class AppConfig
{
    // Production: nginx with HTTPS in front of Node (see server/README.md)
    const string ProductionUrl = "https://petatlas.example.com/";      // <-- your domain

    // Development: Node runs on your PC on port 3080
    const string EmulatorUrl = "http://10.0.2.2:3080/";                // the emulator's name for your PC
    const string PhoneUrl = "http://192.168.131.90:3080/";            // <-- your PC's IP on the Wi-Fi (ipconfig); it can change!
    const string DesktopUrl = "http://127.0.0.1:3080/";                // Windows version of the app

    const string OverrideKey = "api_base_url";

    public static string DefaultApiBaseUrl
    {
        get
        {
#if DEBUG
            if (DeviceInfo.Platform == DevicePlatform.Android)
                return DeviceInfo.DeviceType == DeviceType.Virtual ? EmulatorUrl : PhoneUrl;
            return DesktopUrl;
#else
            return ProductionUrl;
#endif
        }
    }

    /// <summary>The address in use, always ending with "/". Set to "" to go back to the default.</summary>
    public static string ApiBaseUrl
    {
        get => Preferences.Get(OverrideKey, DefaultApiBaseUrl);
        set
        {
            var normalized = Normalize(value);
            if (normalized is null || normalized == DefaultApiBaseUrl)
                Preferences.Remove(OverrideKey);
            else
                Preferences.Set(OverrideKey, normalized);
        }
    }

    /// <summary>"192.168.1.20:3080" -> "http://192.168.1.20:3080/". Null if it isn't a usable address.</summary>
    public static string? Normalize(string? url)
    {
        url = url?.Trim();
        if (string.IsNullOrEmpty(url))
            return null;
        if (!url.Contains("://"))
            url = "http://" + url;
        if (!url.EndsWith('/'))
            url += "/";
        return Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https")
            ? uri.ToString()
            : null;
    }
}
