namespace PetAtlas.Services;

/// <summary>
/// Profile settings (name, theme, reminders), stored on this phone with Preferences.
///
/// They used to be in MySQL, but the app no longer talks to the database directly, and these
/// are personal choices for this phone (a dark theme on the phone, light on the tablet).
/// The name is filled in from the account when you log in.
/// The methods still return a Task, so the pages didn't need to change.
/// </summary>
public static class SettingsService
{
    const string NameKey = "profile_name";
    const string ThemeKey = "app_theme";
    const string RemindersKey = "event_reminders";
    const string ReminderTimeKey = "reminder_time";

    public const string DefaultName = "Joey";
    const int DefaultReminderTime = 1;   // "1 hour before"

    // ---------- Reading ----------

    public static string UserName => Preferences.Get(NameKey, DefaultName);
    public static AppTheme Theme => (AppTheme)Preferences.Get(ThemeKey, (int)AppTheme.Unspecified);
    public static bool RemindersEnabled => Preferences.Get(RemindersKey, true);
    public static int ReminderTime => Preferences.Get(ReminderTimeKey, DefaultReminderTime);

    /// <summary>Nothing to load: the settings are only on this phone.</summary>
    public static Task RefreshAsync() => Task.CompletedTask;

    // ---------- Changing ----------

    public static Task SetUserNameAsync(string name)
    {
        Preferences.Set(NameKey, name);
        return Task.CompletedTask;
    }

    public static Task SetThemeAsync(AppTheme theme)
    {
        Preferences.Set(ThemeKey, (int)theme);
        return Task.CompletedTask;
    }

    public static Task SetRemindersEnabledAsync(bool enabled)
    {
        Preferences.Set(RemindersKey, enabled);
        return Task.CompletedTask;
    }

    public static Task SetReminderTimeAsync(int index)
    {
        Preferences.Set(ReminderTimeKey, index);
        return Task.CompletedTask;
    }

    /// <summary>Back to the defaults.</summary>
    public static Task ResetAsync()
    {
        Preferences.Remove(NameKey);
        Preferences.Remove(ThemeKey);
        Preferences.Remove(RemindersKey);
        Preferences.Remove(ReminderTimeKey);
        return Task.CompletedTask;
    }
}
