using Microsoft.Maui.Controls.Shapes;
using PetAtlas.Models;
using PetAtlas.Services;
using System.Collections.ObjectModel;
using System.Globalization;

namespace PetAtlas.Pages;

public partial class CalendarPage : ContentPage
{
    List<DashboardEvent> allEvents = new();
    DateTime displayedMonth;   // always the 1st of the month being shown
    DateTime selectedDate;

    // Monday or Sunday, depending on the phone's region settings
    static DayOfWeek FirstDayOfWeek => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;

    public CalendarPage()
    {
        InitializeComponent();
        BindingContext = this;

        selectedDate = DateTime.Today;
        displayedMonth = FirstOfMonth(DateTime.Today);
        BuildWeekdayHeader();
    }

    // ---------- Properties the XAML binds to ----------

    public string MonthTitle => displayedMonth.ToString("MMMM");
    public string YearText => displayedMonth.Year.ToString();

    public string SelectedDayTitle => selectedDate == DateTime.Today
        ? "Today"
        : selectedDate.ToString("dddd d MMMM");

    public string SelectedDaySummary => SelectedDayEvents.Count switch
    {
        0 => "No events",
        1 => "1 event",
        var n => $"{n} events"
    };

    // The "Today" button only shows when you've moved away from today
    public bool IsAwayFromToday =>
        displayedMonth != FirstOfMonth(DateTime.Today) || selectedDate != DateTime.Today;

    public ObservableCollection<DashboardEvent> SelectedDayEvents { get; } = new();

    // ---------- Loading ----------

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        SyncService.DataChanged += OnDataChanged;
        await LoadAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        SyncService.DataChanged -= OnDataChanged;
    }

    async void OnDataChanged() => await LoadAsync();

    async void OnRefreshing(object? sender, EventArgs e)
    {
        await SyncService.SyncNowAsync();
        await LoadAsync();
        Refresher.IsRefreshing = false;
    }

    async Task LoadAsync()
    {
        try
        {
            allEvents = (await CalendarEventService.GetAllAsync()).OrderBy(e => e.Start).ToList();
            Refresh();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't load calendar", ex.Message, "OK");
        }
    }

    void Refresh()
    {
        BuildMonthGrid();

        SelectedDayEvents.Clear();
        foreach (var e in allEvents.Where(e => e.Start.Date == selectedDate))
            SelectedDayEvents.Add(e);

        OnPropertyChanged(nameof(MonthTitle));
        OnPropertyChanged(nameof(YearText));
        OnPropertyChanged(nameof(SelectedDayTitle));
        OnPropertyChanged(nameof(SelectedDaySummary));
        OnPropertyChanged(nameof(IsAwayFromToday));
    }

    // ---------- Building the grid ----------

    void BuildWeekdayHeader()
    {
        var names = CultureInfo.CurrentCulture.DateTimeFormat.AbbreviatedDayNames; // index 0 = Sunday

        for (int column = 0; column < 7; column++)
        {
            int dayIndex = ((int)FirstDayOfWeek + column) % 7;
            var label = new Label
            {
                Text = names[dayIndex],
                FontFamily = "OpenSansRegular",
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center
            };
            SetThemeColor(label, Label.TextColorProperty, "TextSecondaryLight", "TextSecondaryDark");
            WeekdayHeader.Add(label, column, 0);
        }
    }

    void BuildMonthGrid()
    {
        MonthGrid.Children.Clear();
        MonthGrid.RowDefinitions.Clear();

        // How many days of the previous month fill the first row
        int offset = ((int)displayedMonth.DayOfWeek - (int)FirstDayOfWeek + 7) % 7;
        var firstCellDate = displayedMonth.AddDays(-offset);

        // Always 6 rows, so the page doesn't jump in height between months
        for (int row = 0; row < 6; row++)
            MonthGrid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));

        for (int i = 0; i < 42; i++)
        {
            var date = firstCellDate.AddDays(i);
            MonthGrid.Add(CreateDayCell(date), i % 7, i / 7);
        }
    }

    View CreateDayCell(DateTime date)
    {
        bool inMonth = date.Month == displayedMonth.Month;
        bool isToday = date == DateTime.Today;
        bool isSelected = date == selectedDate;
        var dayEvents = allEvents.Where(e => e.Start.Date == date).ToList();

        // Day number
        var number = new Label
        {
            Text = date.Day.ToString(),
            FontSize = 15,
            FontFamily = isSelected || isToday ? "OpenSansSemibold" : "OpenSansRegular",
            HorizontalOptions = LayoutOptions.Center,
            VerticalOptions = LayoutOptions.Center
        };

        // Circle behind the number
        var circle = new Border
        {
            WidthRequest = 36,
            HeightRequest = 36,
            HorizontalOptions = LayoutOptions.Center,
            StrokeShape = new RoundRectangle { CornerRadius = 18 },
            StrokeThickness = 0,
            BackgroundColor = Colors.Transparent,
            Content = number
        };

        if (isSelected)
        {
            // Filled brand circle
            SetThemeColor(circle, VisualElement.BackgroundColorProperty, "Primary", "PrimaryDark");
            SetThemeColor(number, Label.TextColorProperty, "White", "PrimaryDarkText");
        }
        else
        {
            if (isToday)
            {
                // Outlined circle for today
                circle.StrokeThickness = 1.5;
                SetThemeColor(circle, Border.StrokeProperty, "Primary", "PrimaryDark");
            }

            // Days of the previous/next month are dimmed
            SetThemeColor(number, Label.TextColorProperty,
                inMonth ? "TextPrimaryLight" : "TextSecondaryLight",
                inMonth ? "TextPrimaryDark" : "TextSecondaryDark");
            if (!inMonth)
                number.Opacity = 0.6;
        }

        // Up to 3 colored dots = events that day (same colors as the dashboard)
        var dots = new HorizontalStackLayout
        {
            Spacing = 3,
            HeightRequest = 6,
            HorizontalOptions = LayoutOptions.Center
        };
        foreach (var ev in dayEvents.Take(3))
            dots.Add(new BoxView { WidthRequest = 5, HeightRequest = 5, CornerRadius = 2.5, Color = ev.Accent });

        var cell = new VerticalStackLayout
        {
            Spacing = 3,
            Padding = new Thickness(0, 2),
            BackgroundColor = Colors.Transparent   // makes the whole cell tappable
        };
        cell.Add(circle);
        cell.Add(dots);

        // Screen readers: "Sunday 4 October, 1 event"
        SemanticProperties.SetDescription(cell,
            $"{date:dddd d MMMM}, {(dayEvents.Count == 0 ? "no events" : dayEvents.Count == 1 ? "1 event" : $"{dayEvents.Count} events")}");

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => SelectDate(date);
        cell.GestureRecognizers.Add(tap);

        return cell;
    }

    // ---------- Interaction ----------

    void SelectDate(DateTime date)
    {
        selectedDate = date.Date;
        displayedMonth = FirstOfMonth(date);   // tapping a dimmed day jumps to its month
        Refresh();
    }

    void OnPreviousMonthClicked(object? sender, EventArgs e) => ShowMonth(displayedMonth.AddMonths(-1));

    void OnNextMonthClicked(object? sender, EventArgs e) => ShowMonth(displayedMonth.AddMonths(1));

    void OnTodayClicked(object? sender, EventArgs e) => SelectDate(DateTime.Today);

    async void OnAddEventClicked(object? sender, EventArgs e)
    {
        await Shell.Current.GoToAsync(
            $"{Routes.CalendarEvent}?Date={selectedDate:yyyy-MM-dd}");
    }

    async void OnEditEventClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: DashboardEvent calendarEvent })
            return;

        await Shell.Current.GoToAsync(
            $"{Routes.CalendarEvent}?EventId={Uri.EscapeDataString(calendarEvent.Id)}");
    }

    async void OnDeleteEventClicked(object? sender, EventArgs e)
    {
        if (sender is not Button { BindingContext: DashboardEvent calendarEvent })
            return;

        bool confirmed = await DisplayAlertAsync(
            "Delete appointment?",
            $"Delete {calendarEvent.Title}?",
            "Delete",
            "Cancel");
        if (!confirmed)
            return;

        try
        {
            await CalendarEventService.DeleteAsync(calendarEvent.Id);
            allEvents.RemoveAll(item => item.Id == calendarEvent.Id);
            Refresh();
        }
        catch (Exception ex)
        {
            await DisplayAlertAsync("Couldn't delete appointment", ex.Message, "OK");
        }
    }

    void ShowMonth(DateTime month)
    {
        displayedMonth = FirstOfMonth(month);
        // Select today if it's in this month, otherwise the 1st
        selectedDate = displayedMonth == FirstOfMonth(DateTime.Today) ? DateTime.Today : displayedMonth;
        Refresh();
    }

    // ---------- Helpers ----------

    static DateTime FirstOfMonth(DateTime date) => new(date.Year, date.Month, 1);

    // Code version of {AppThemeBinding Light=..., Dark=...} using keys from Colors.xaml
    static void SetThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey) =>
        target.SetAppThemeColor(property, Palette.Get(lightKey, Colors.Black), Palette.Get(darkKey, Colors.White));
}