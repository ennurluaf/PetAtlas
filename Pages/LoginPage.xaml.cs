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

            await SyncService.OnLoggedInAsync(login);
            App.ShowMainApp();   // the tabs appear; the first sync runs in the background
        }
        catch (ApiException ex) when (ex.StatusCode < 500)
        {
            ShowError(ex.Message);   // "Wrong email or password", "There is already an account with this email", ...
        }
        catch (Exception ex) when (ApiClient.IsNetworkError(ex))
        {
            ShowError($"Can't reach the server at {AppConfig.ApiBaseUrl}. Check your internet connection and the server address.");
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
