using PetAtlas.Models;
using PetAtlas.Services;

namespace PetAtlas.Pages;

public partial class PetDetailPage : ContentPage, IQueryAttributable
{
    string? petId;
    Pet? currentPet;

    public PetDetailPage()
    {
        InitializeComponent();
        BindingContext = this;
    }

    // The XAML binds to CurrentPet.Name, CurrentPet.AgeText, ...
    public Pet? CurrentPet
    {
        get => currentPet;
        private set
        {
            currentPet = value;
            OnPropertyChanged();
        }
    }

    // Shell passes the PetId given to GoToAsync on the Profile page
    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("PetId", out var value) && value is string id)
            petId = id;
    }

    // Loads here (not in ApplyQueryAttributes) so the page also refreshes after you come back from Edit
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (petId is null)
            return;

        try
        {
            CurrentPet = await PetService.GetAsync(petId);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't load the pet", ex.Message, "OK");
            await Shell.Current.GoToAsync("..");
            return;
        }

        if (CurrentPet is null)
        {
            await Shell.Current.GoToAsync("..");   // deleted in the meantime
            return;
        }
        Title = CurrentPet.Name;
    }

    async void OnEditClicked(object? sender, EventArgs e)
    {
        if (CurrentPet is not null)
            await Shell.Current.GoToAsync(Routes.PetEdit, new Dictionary<string, object> { ["PetId"] = CurrentPet.Id });
    }

    async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (CurrentPet is null)
            return;

        bool confirm = await DisplayAlertAsync($"Delete {CurrentPet.Name}?",
            "Their details and photo are removed from the app. This can't be undone.", "Delete", "Cancel");
        if (!confirm)
            return;

        try
        {
            await PetService.DeleteAsync(CurrentPet);
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't delete", ex.Message, "OK");
            return;
        }
        await Shell.Current.GoToAsync("..");
    }
}
