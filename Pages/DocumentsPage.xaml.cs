using PetAtlas.Models;
using PetAtlas.Services;
using System.Collections.ObjectModel;

namespace PetAtlas.Pages;

public partial class DocumentsPage : ContentPage
{
    static readonly string[] Filters = { "All", "PDF", "Text", "Spreadsheets", "Images" };

    readonly Dictionary<string, Button> filterButtons = new();
    List<RecentDocument> allDocuments = new();
    string activeFilter = "All";
    string searchText = "";

    public DocumentsPage()
    {
        InitializeComponent();
        BindingContext = this;
        BuildFilterBar();
    }

    // ---------- Properties the XAML binds to ----------

    public ObservableCollection<DocumentGroup> Groups { get; } = new();

    public string SummaryText { get; private set; } = "";

    // ---------- Loading ----------

    // Also runs when you come back from the viewer, so changes show up right away
    protected override async void OnAppearing()
    {
        base.OnAppearing();
        SyncService.DataChanged += OnDataChanged;
        await ReloadAsync();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        SyncService.DataChanged -= OnDataChanged;
    }

    async void OnDataChanged() => await ReloadAsync();

    async void OnRefreshing(object? sender, EventArgs e)
    {
        await SyncService.SyncNowAsync();
        await ReloadAsync();
        Refresher.IsRefreshing = false;
    }

    async Task ReloadAsync()
    {
        try
        {
            allDocuments = await DocumentService.GetAllAsync();
        }
        catch (Exception ex)
        {
            allDocuments = new();
            await DisplayAlertAsync("Couldn't load documents", ex.Message, "OK");
        }
        ShowDocuments();
    }

    // Applies the search and filter, then groups the result
    void ShowDocuments()
    {
        var matches = allDocuments
            .Where(d => MatchesFilter(d, activeFilter))
            .Where(d => searchText.Length == 0 ||
                        d.FileName.Contains(searchText, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(d => d.LastOpened)
            .ToList();

        // Sorted newest first, so the groups come out in order: Today, Yesterday, Last 7 days, Older
        Groups.Clear();
        foreach (var group in matches.GroupBy(d => GroupName(d.LastOpened)))
            Groups.Add(new DocumentGroup(group.Key, group));

        SummaryText = matches.Count switch
        {
            0 => "No documents",
            1 => "1 document",
            var n => $"{n} documents"
        };
        OnPropertyChanged(nameof(SummaryText));
    }

    static string GroupName(DateTime opened) => (DateTime.Today - opened.Date).Days switch
    {
        <= 0 => "Today",
        1 => "Yesterday",
        < 7 => "Last 7 days",
        _ => "Older"
    };

    static bool MatchesFilter(RecentDocument doc, string filter) => filter switch
    {
        "PDF" => doc.Extension == "PDF",
        "Text" => doc.Extension is "TXT" or "MD" or "DOC" or "DOCX",
        "Spreadsheets" => doc.Extension is "CSV" or "XLS" or "XLSX",
        "Images" => doc.IsImage,
        _ => true
    };

    // ---------- Filter chips ----------

    void BuildFilterBar()
    {
        foreach (var name in Filters)
        {
            var chip = new Button
            {
                Text = name,
                HeightRequest = 38,
                MinimumHeightRequest = 38,   // Styles.xaml sets 44 for all buttons
                Padding = new Thickness(16, 0),
                CornerRadius = 19,
                BorderWidth = 1,
                FontFamily = "OpenSansSemibold",
                FontSize = 13
            };
            chip.Clicked += (_, _) =>
            {
                activeFilter = name;
                UpdateFilterStyles();
                ShowDocuments();
            };

            filterButtons[name] = chip;
            FilterBar.Add(chip);
        }
        UpdateFilterStyles();
    }

    void UpdateFilterStyles()
    {
        foreach (var (name, chip) in filterButtons)
        {
            if (name == activeFilter)
            {
                SetThemeColor(chip, BackgroundColorProperty, "Primary", "PrimaryDark");
                SetThemeColor(chip, Button.BorderColorProperty, "Primary", "PrimaryDark");
                SetThemeColor(chip, Button.TextColorProperty, "White", "PrimaryDarkText");
            }
            else
            {
                SetThemeColor(chip, BackgroundColorProperty, "SurfaceLight", "SurfaceDark");
                SetThemeColor(chip, Button.BorderColorProperty, "OutlineLight", "OutlineDark");
                SetThemeColor(chip, Button.TextColorProperty, "TextPrimaryLight", "TextPrimaryDark");
            }
        }
    }

    // ---------- Interaction ----------

    void OnSearchTextChanged(object? sender, TextChangedEventArgs e)
    {
        searchText = e.NewTextValue?.Trim() ?? "";
        ShowDocuments();
    }

    async void OnAddClicked(object? sender, EventArgs e) => await DocumentActions.CreateAsync(this);

    async void OnDocumentTapped(object? sender, TappedEventArgs e)
    {
        if (e.Parameter is RecentDocument doc)
            await DocumentActions.OpenAsync(doc);
    }

    async void OnSwipeDeleteInvoked(object? sender, EventArgs e)
    {
        if (sender is SwipeItemView { CommandParameter: RecentDocument doc } &&
            await DocumentActions.DeleteAsync(this, doc))
        {
            await ReloadAsync();
        }
    }

    // ---------- Helpers ----------

    // Code version of {AppThemeBinding Light=..., Dark=...} using keys from Colors.xaml
    static void SetThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey) =>
        target.SetAppThemeColor(property, Palette.Get(lightKey, Colors.Black), Palette.Get(darkKey, Colors.White));
}
