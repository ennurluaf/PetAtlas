using PetAtlas.Models;

namespace PetAtlas.Services;

/// <summary>
/// The document actions that both the Dashboard and the Documents page use,
/// so they behave exactly the same everywhere.
/// </summary>
public static class DocumentActions
{
    /// <summary>Opens the document in the viewer page.</summary>
    public static Task OpenAsync(RecentDocument doc) =>
        Shell.Current.GoToAsync(Routes.Document, new Dictionary<string, object> { ["Document"] = doc });

    /// <summary>Asks "New note" or "Import a file", creates it and opens it.</summary>
    public static async Task CreateAsync(Page page)
    {
        var choice = await page.DisplayActionSheetAsync("Add a document", "Cancel", null, "New note", "Import a file");

        try
        {
            RecentDocument? created = null;

            if (choice == "New note")
            {
                var name = await page.DisplayPromptAsync("New note", "Give your note a name.",
                    accept: "Create", cancel: "Cancel", placeholder: "e.g. Questions for the vet", maxLength: 60);

                if (string.IsNullOrWhiteSpace(name))   // null = Cancel
                    return;

                created = await DocumentService.CreateNoteAsync(name);
            }
            else if (choice == "Import a file")
            {
                created = await DocumentService.ImportAsync();
            }

            if (created is not null)
                await OpenAsync(created);
        }
        catch (Exception ex)
        {
            await page.DisplayAlertAsync("Couldn't add the document", ex.Message, "OK");
        }
    }

    /// <summary>Asks for confirmation, then deletes. Returns true if the file was deleted.</summary>
    public static async Task<bool> DeleteAsync(Page page, RecentDocument doc)
    {
        bool confirm = await page.DisplayAlertAsync($"Delete {doc.FileName}?",
            "The file is deleted from your account, on all your devices. This can't be undone.", "Delete", "Cancel");
        if (!confirm)
            return false;

        try
        {
            await DocumentService.DeleteAsync(doc);
            return true;
        }
        catch (Exception ex)
        {
            await page.DisplayAlertAsync("Couldn't delete the file", ex.Message, "OK");
            return false;
        }
    }

    /// <summary>Opens Android's share sheet with the file attached.</summary>
    public static Task ShareAsync(RecentDocument doc) =>
        Share.Default.RequestAsync(new ShareFileRequest
        {
            Title = doc.FileName,
            File = new ShareFile(doc.FullPath)
        });
}
