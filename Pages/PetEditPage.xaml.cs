using PetAtlas.Models;
using PetAtlas.Services;
using System.Globalization;

namespace PetAtlas.Pages;

public partial class PetEditPage : ContentPage, IQueryAttributable
{
    Pet pet = new();          // a copy; the saved pet only changes when you press Save
    bool isNew = true;

    string? pendingPhoto;     // photo picked on this page but not saved yet (file name in PetPhotos)
    bool removePhoto;         // "Remove photo" was chosen
    bool saved;

    public PetEditPage()
    {
        InitializeComponent();
        GenderPicker.ItemsSource = Pet.Genders;
        BirthdayPicker.MaximumDate = DateTime.Today;
        ShowPet();
    }

    // Shell passes a PetId when editing. Without one, this page adds a new pet.
    public async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("PetId", out var value) && value is string id)
        {
            Pet? existing;
            try
            {
                existing = await PetService.GetAsync(id);
            }
            catch (Exception ex)
            {
                await DisplayAlertAsync("Couldn't load the pet", ex.Message, "OK");
                await Shell.Current.GoToAsync("..");
                return;
            }

            if (existing is not null)
            {
                pet = existing;
                isNew = false;
            }
        }
        ShowPet();
    }

    // Fills the form with the pet's current values
    void ShowPet()
    {
        Title = isNew ? "Add pet" : $"Edit {pet.Name}";
        SaveButton.Text = isNew ? "Add pet" : "Save changes";

        NameEntry.Text = pet.Name;
        OwnerEntry.Text = pet.Owner;
        UnknownBirthdayCheck.IsChecked = !isNew && pet.Birthday is null;
        BirthdayPicker.Date = pet.Birthday ?? DateTime.Today;
        GenderPicker.SelectedItem = pet.Gender;
        WeightEntry.Text = pet.WeightKg?.ToString("0.##", CultureInfo.CurrentCulture) ?? "";

        UpdatePhoto();
    }

    // ---------- Photo ----------

    // Which photo is shown right now: the new one, the saved one, or none
    string? CurrentPhotoPath =>
        removePhoto ? null
        : pendingPhoto is not null ? Path.Combine(PetService.PhotoFolder, pendingPhoto)
        : pet.HasPhoto ? pet.PhotoPath
        : null;

    void UpdatePhoto()
    {
        var path = CurrentPhotoPath;

        PhotoCircle.IsVisible = path is not null;
        InitialCircle.IsVisible = path is null;
        if (path is not null)
            PhotoImage.Source = ImageSource.FromFile(path);

        PhotoLink.Text = path is null ? "Add photo" : "Change photo";
        UpdateInitial();
    }

    void UpdateInitial()
    {
        var name = NameEntry.Text?.Trim();
        InitialLabel.Text = string.IsNullOrEmpty(name) ? "?" : char.ToUpper(name[0]).ToString();
    }

    void OnNameChanged(object? sender, TextChangedEventArgs e) => UpdateInitial();

    async void OnPhotoTapped(object? sender, TappedEventArgs e)
    {
        var options = new List<string> { "Choose from gallery" };
        if (MediaPicker.Default.IsCaptureSupported)
            options.Add("Take photo");

        var choice = await DisplayActionSheetAsync("Pet photo", "Cancel",
            CurrentPhotoPath is not null ? "Remove photo" : null, options.ToArray());

        try
        {
            if (choice == "Remove photo")
            {
                DiscardPendingPhoto();
                removePhoto = true;
                UpdatePhoto();
                return;
            }

            FileResult? result = choice switch
            {
                // PickPhotoAsync is marked obsolete in .NET 10 (the new PickPhotosAsync picks several),
                // but it still works fine for picking one photo, so the warning is switched off here.
#pragma warning disable CS0618
                "Choose from gallery" => await MediaPicker.Default.PickPhotoAsync(),
#pragma warning restore CS0618
                "Take photo" => await MediaPicker.Default.CapturePhotoAsync(),
                _ => null
            };
            if (result is null)
                return;   // cancelled

            DiscardPendingPhoto();
            pendingPhoto = await PetService.SavePhotoAsync(result);
            removePhoto = false;
            UpdatePhoto();
        }
        catch (PermissionException)
        {
            await DisplayAlertAsync("Permission needed",
                "Allow the app to use the camera or photos in your phone's settings, then try again.", "OK");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't add the photo", ex.Message, "OK");
        }
    }

    void DiscardPendingPhoto()
    {
        PetService.DeletePhoto(pendingPhoto);
        pendingPhoto = null;
    }

    // ---------- Birthday ----------

    void OnUnknownBirthdayChanged(object? sender, CheckedChangedEventArgs e)
    {
        BirthdayPicker.IsEnabled = !e.Value;
        BirthdayPicker.Opacity = e.Value ? 0.4 : 1;
    }

    // ---------- Save ----------

    async void OnSaveClicked(object? sender, EventArgs e)
    {
        var name = NameEntry.Text?.Trim();
        if (string.IsNullOrEmpty(name))
        {
            await DisplayAlertAsync("Name needed", "Give your pet a name to save it.", "OK");
            NameEntry.Focus();
            return;
        }

        double? weight = null;
        var weightText = WeightEntry.Text?.Trim();
        if (!string.IsNullOrEmpty(weightText))
        {
            if (!TryParseWeight(weightText, out var kg) || kg <= 0 || kg > 1000)
            {
                await DisplayAlertAsync("Check the weight", "Enter the weight in kilograms, for example 4.5.", "OK");
                WeightEntry.Focus();
                return;
            }
            weight = kg;
        }

        pet.Name = name;
        pet.Owner = OwnerEntry.Text?.Trim() ?? "";
        pet.Birthday = UnknownBirthdayCheck.IsChecked ? null : BirthdayPicker.Date;
        pet.Gender = GenderPicker.SelectedItem as string ?? "Unknown";
        pet.WeightKg = weight;

        // Swap the photo: delete the old file and keep the new one
        if (pendingPhoto is not null)
        {
            PetService.DeletePhoto(pet.PhotoFileName);
            pet.PhotoFileName = pendingPhoto;
            pendingPhoto = null;
        }
        else if (removePhoto)
        {
            PetService.DeletePhoto(pet.PhotoFileName);
            pet.PhotoFileName = null;
        }

        try
        {
            await PetService.SaveAsync(pet);
            saved = true;
            await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't save", ex.Message, "OK");
        }
    }

    // Accepts both 4.5 and 4,5
    static bool TryParseWeight(string text, out double kg) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out kg);

    // Leaving without saving: throw away a photo that was picked but not saved
    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);
        if (!saved)
            DiscardPendingPhoto();
    }
}