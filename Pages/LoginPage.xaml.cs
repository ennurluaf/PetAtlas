using PetAtlas.Services;

namespace PetAtlas.Pages;

public partial class LoginPage : ContentPage
{
    bool registering;   // false = "Log in", true = "Create account"

    public LoginPage() : this(null)
    {
    }

    public LoginPage(string? notice)
    {
        InitializeComponent();
        ServerEntry.Text = AppConfig.ApiBaseUrl;
        EmailEntry.Text = SyncService.UserEmail;   // filled in again after "login expired"

        if (!string.IsNullOrEmpty(notice))
        {
            NoticeLabel.Text = notice;
            NoticeLabel.IsVisible = true;
        }
    }

    void OnSwitchModeTapped(object? sender, TappedEventArgs e)
    {
        registering = !registering;
        TitleLabel.Text = registering ? "Create your account" : "Welcome back";
        SubmitButton.Text = registering ? "Create account" : "Log in";
        SwitchModeLabel.Text = registering ? "Already have an account? Log in" : "No account yet? Create one";
        NameField.IsVisible = registering;
        ShowError(null);
    }

    // Switches the password between dots and readable text.
    void OnShowPasswordClicked(object? sender, EventArgs e)
    {
        PasswordEntry.IsPassword = !PasswordEntry.IsPassword;
        var hidden = PasswordEntry.IsPassword;
        ShowPasswordButton.Text = hidden ? "Show" : "Hide";
        SemanticProperties.SetDescription(ShowPasswordButton, hidden ? "Show password" : "Hide password");
    }

    async void OnSubmitClicked(object? sender, EventArgs e)
    {
        var email = EmailEntry.Text?.Trim() ?? "";
        var password = PasswordEntry.Text ?? "";

        if (email.Length == 0 || !email.Contains('@'))
        {
            ShowError("Enter your email address.");
            return;
        }
        if (password.Length < 8)
        {
            ShowError("The password must be at least 8 characters.");
            return;
        }

        var server = AppConfig.Normalize(ServerEntry.Text);
        if (server is null)
        {
            ShowError("The server address isn't valid, e.g. http://10.0.2.2:3080");
            return;
        }
        AppConfig.ApiBaseUrl = server;

        SetBusy(true);
        try
        {
            var login = registering
                ? await ApiClient.RegisterAsync(email, password, NameEntry.Text?.Trim() ?? "")
                : await ApiClient.LoginAsync(email, password);

            await SyncService.OnLoggedInAsync(login, password);
            App.ShowMainApp();   // the tabs appear; the first sync runs in the background
        }
        catch (ApiException ex) when (ex.StatusCode < 500)
        {
            ShowError(ex.Message);   // "Wrong email or password", "There is already an account with this email", ...
        }
        catch (Exception ex) when (ApiClient.IsNetworkError(ex) || ex is ApiException { StatusCode: >= 500 })
        {
            // No internet, or the server (or its database) is down: try logging in on this phone
            await LogInOfflineAsync(email, password);
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            SetBusy(false);
        }
    }

    async Task LogInOfflineAsync(string email, string password)
    {
        var cantReach = $"Can't reach the server at {AppConfig.ApiBaseUrl}.";

        if (registering)
        {
            ShowError($"{cantReach} Creating an account needs a connection to the server.");
            return;
        }

        switch (await SyncService.LogInOfflineAsync(email, password))
        {
            case SyncService.OfflineResult.LoggedIn:
                App.ShowMainApp();   // your data from this phone; it syncs once the server is reachable
                break;
            case SyncService.OfflineResult.WrongPassword:
                ShowError("Wrong email or password.");
                break;
            default:
                ShowError($"{cantReach} To log in without internet, you need to have logged in " +
                          "with this account on this phone before. Check your connection and the server address.");
                break;
        }
    }

    void ShowError(string? message)
    {
        ErrorLabel.Text = message;
        ErrorLabel.IsVisible = message is not null;
    }

    void SetBusy(bool busy)
    {
        SubmitButton.IsEnabled = !busy;
        BusyIndicator.IsRunning = busy;
        BusyIndicator.IsVisible = busy;
        if (busy)
            ShowError(null);
    }
}
