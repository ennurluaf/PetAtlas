using PetAtlas.Models;
using PetAtlas.Services;

namespace PetAtlas.Pages;

// IQueryAttributable: Shell calls ApplyQueryAttributes with the document that was passed to GoToAsync
public partial class DocumentViewerPage : ContentPage, IQueryAttributable
{
    RecentDocument? document;
    bool isTextFile;
    string savedText = "";

    public DocumentViewerPage()
    {
        InitializeComponent();
    }

    bool HasUnsavedChanges => isTextFile && (TextEditor.Text ?? "") != savedText;

    // ---------- Loading ----------

    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue("Document", out var value) || value is not RecentDocument doc)
            return;

        document = doc;
        try
        {
            await LoadAsync(doc);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't open the file", ex.Message, "OK");
        }
    }

    async Task LoadAsync(RecentDocument doc)
    {
        if (!File.Exists(doc.FullPath))
        {
            await DisplayAlertAsync("Not on this phone yet",
                "This file hasn't been downloaded yet. Connect to the internet and pull down to refresh.", "OK");
            await Shell.Current.GoToAsync("..");
            return;
        }

        await DocumentService.MarkOpenedAsync(doc);
        ShowFileInfo(doc);

        // 1. Text: show it in the editor
        if (doc.IsText)
        {
            var text = await DocumentService.ReadTextAsync(doc);
            if (text is not null)
            {
                isTextFile = true;
                savedText = text;
                TextEditor.Text = text;
                TextContainer.IsVisible = true;
                PrimaryActionButton.Text = "Save";
                UpdateSaveButton();
                return;
            }
            // too big to show: falls through to "open in another app"
        }

        PrimaryActionButton.Text = "Open with";

        // 2. Image: show it
        if (doc.IsImage)
        {
            PreviewImage.Source = ImageSource.FromFile(doc.FullPath);
            ImageContainer.IsVisible = true;
            return;
        }

        // 3. Anything else
        UnsupportedHint.Text = doc.Extension == "PDF"
            ? "Tap Open with to read it in a PDF viewer on your phone."
            : $"Tap Open with to choose an app that can open {doc.Extension} files.";
        UnsupportedView.IsVisible = true;
    }

    void ShowFileInfo(RecentDocument doc)
    {
        Title = doc.DisplayName;
        NameLabel.Text = doc.FileName;
        InfoLabel.Text = $"{doc.ModifiedText}, {doc.SizeText}";
        BadgeLabel.Text = doc.Extension;
        BadgeLabel.TextColor = doc.BadgeColor;
        Badge.BackgroundColor = doc.BadgeSoft;
    }

    // ---------- Text editing ----------

    void OnTextChanged(object? sender, TextChangedEventArgs e) => UpdateSaveButton();

    void UpdateSaveButton()
    {
        if (!isTextFile)
            return;
        PrimaryActionButton.IsEnabled = HasUnsavedChanges;
        PrimaryActionButton.Opacity = HasUnsavedChanges ? 1 : 0.5;
    }

    async Task SaveAsync()
    {
        if (document is null || !HasUnsavedChanges)
            return;

        var text = TextEditor.Text ?? "";
        document = await DocumentService.SaveTextAsync(document, text);
        savedText = text;
        ShowFileInfo(document);
        UpdateSaveButton();
    }

    // Saves automatically when you go back, so changes are never lost
    protected override async void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        if (document is not null && File.Exists(document.FullPath))
        {
            try { await SaveAsync(); }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"Auto-save failed: {ex}"); }
        }
    }

    // ---------- Buttons ----------

    async void OnPrimaryActionClicked(object? sender, EventArgs e)
    {
        if (document is null)
            return;

        try
        {
            if (isTextFile)
                await SaveAsync();
            else
                await OpenInOtherAppAsync(document);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync(isTextFile ? "Couldn't save" : "Couldn't open the file", ex.Message, "OK");
        }
    }

    async Task OpenInOtherAppAsync(RecentDocument doc)
    {
        bool opened = await Launcher.Default.OpenAsync(
            new OpenFileRequest(doc.FileName, new ReadOnlyFile(doc.FullPath)));

        if (!opened)
            await DisplayAlertAsync("No app found", $"There's no app on this phone that can open {doc.Extension} files.", "OK");
    }

    async void OnShareClicked(object? sender, EventArgs e)
    {
        if (document is null)
            return;

        try
        {
            await SaveAsync();   // share the latest text, not the old version
            await DocumentActions.ShareAsync(document);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't share the file", ex.Message, "OK");
        }
    }

    async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (document is null)
            return;

        if (await DocumentActions.DeleteAsync(this, document))
        {
            document = null;   // stops the auto-save from writing the file again
            await Shell.Current.GoToAsync("..");
        }
    }
}
