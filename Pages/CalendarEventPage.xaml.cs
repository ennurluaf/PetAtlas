using PetAtlas.Models;
using PetAtlas.Services;
using System.Globalization;

namespace PetAtlas.Pages;

public partial class CalendarEventPage : ContentPage, IQueryAttributable
{
    static readonly (string Name, EventCategory Category)[] Categories =
    {
        ("Vet appointment", EventCategory.Vet),
        ("Grooming / haircut", EventCategory.Grooming),
        ("Medication", EventCategory.Medication),
        ("Other", EventCategory.Other)
    };

    string? eventId;
    DateTime selectedDate = DateTime.Today;
    bool loaded;

    public CalendarEventPage()
    {
        InitializeComponent();
        CategoryPicker.ItemsSource = Categories.Select(item => item.Name).ToArray();
        CategoryPicker.SelectedIndex = 0;
        EventTimePicker.Time = new TimeSpan(9, 0, 0);
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("EventId", out var id))
            eventId = id as string;

        if (query.TryGetValue("Date", out var dateValue) &&
            DateTime.TryParseExact(dateValue?.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date))
            selectedDate = date;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (loaded)
            return;

        loaded = true;
        try
        {
            PetPicker.ItemsSource = await PetService.GetAllAsync();
            EventDatePicker.Date = selectedDate;

            if (eventId is not null)
            {
                var existing = (await CalendarEventService.GetAllAsync()).FirstOrDefault(item => item.Id == eventId);
                if (existing is null)
                {
                    await DisplayAlertAsync("Appointment not found", "It may have been deleted.", "OK");
                    await Shell.Current.GoToAsync("..");
                    return;
                }

                Title = "Edit appointment";
                SaveButton.Text = "Save changes";
                TitleEntry.Text = existing.Title;
                CategoryPicker.SelectedIndex = Array.FindIndex(Categories,
                    item => item.Category == existing.Category);
                if (CategoryPicker.SelectedIndex < 0)
                    CategoryPicker.SelectedIndex = Categories.Length - 1;
                PetPicker.SelectedItem = ((IEnumerable<Pet>)PetPicker.ItemsSource)
                    .FirstOrDefault(pet => pet.Id == existing.PetId);
                EventDatePicker.Date = existing.Start.Date;
                EventTimePicker.Time = existing.Start.TimeOfDay;
                LocationEntry.Text = existing.Location;
                NotesEditor.Text = existing.Notes;
            }
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't load appointment", ex.Message, "OK");
            await Shell.Current.GoToAsync("..");
        }
    }

    async void OnSaveClicked(object? sender, EventArgs e)
    {
        var title = TitleEntry.Text?.Trim();
        if (string.IsNullOrWhiteSpace(title))
        {
            await DisplayAlertAsync("Name needed", "Enter a name for this appointment.", "OK");
            TitleEntry.Focus();
            return;
        }

        var pet = PetPicker.SelectedItem as Pet;
        var appointment = new DashboardEvent
        {
            Id = eventId ?? Guid.NewGuid().ToString(),   // "3f2b8c1e-5d0a-...": the server's id format
            Title = title,
            Start = (EventDatePicker.Date ?? selectedDate).Date + (EventTimePicker.Time ?? TimeSpan.Zero),
            Location = LocationEntry.Text?.Trim() ?? "",
            Category = Categories[Math.Max(0, CategoryPicker.SelectedIndex)].Category,
            PetId = pet?.Id,
            PetName = pet?.Name,
            Notes = NotesEditor.Text?.Trim() ?? ""
        };

        try
        {
            await CalendarEventService.SaveAsync(appointment);
            await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't save appointment", ex.Message, "OK");
        }
    }
}
