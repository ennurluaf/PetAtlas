# PetAtlas

A personal organiser app for Android, built with **.NET MAUI** and **C# / XAML**.
It shows upcoming appointments, a month calendar, your documents and your pets, in one teal-themed app with full light and dark mode support.

<p align="center">
  <img src="docs/screenshots/dashboard-dark.jpg" alt="Dashboard in dark mode" width="300" />
</p>

---

## Contents

1. [Features at a glance](#features-at-a-glance)
2. [Requirements and running the app](#requirements-and-running-the-app)
3. [Project structure](#project-structure)
4. [How the app is built](#how-the-app-is-built)
   - [How the app starts](#how-the-app-starts)
   - [XAML and code-behind](#xaml-and-code-behind)
   - [Navigation with Shell](#navigation-with-shell)
   - [Data binding](#data-binding)
   - [Colors, styles and dark mode](#colors-styles-and-dark-mode)
5. [Features in detail](#features-in-detail)
   - [Dashboard](#1-dashboard)
   - [Calendar](#2-calendar)
   - [Documents](#3-documents)
   - [Document viewer](#4-document-viewer)
   - [My Profile](#5-my-profile)
   - [Pets](#6-pets)
6. [Data and storage](#data-and-storage)
7. [Database schema](#database-schema)
8. [FAQ](#faq)
9. [Troubleshooting](#troubleshooting)
10. [Known limitations and next steps](#known-limitations-and-next-steps)

---

## Features at a glance

| Tab | What you can do |
|---|---|
| **Dashboard** | See a greeting, your next appointment with a countdown, the following events, and your most recently opened documents. |
| **Calendar** | Browse months, see which days have events (colored dots), tap a day to see its agenda. |
| **Documents** | Search, filter and browse real files; add notes or import files; swipe to delete. |
| **My Profile** | Edit your name, see counts, manage your pets, switch light/dark theme, set reminder preferences. |

Pages opened on top of the tabs:

| Page | Opened from | Purpose |
|---|---|---|
| **Document viewer** | Dashboard or Documents | Read and edit text files, view images, open PDFs in another app, share or delete. |
| **Pet details** | My Profile | Everything about one pet: photo, owner, birthday, age, gender, weight. |
| **Add / edit pet** | My Profile or Pet details | Form to create or change a pet, including a photo from the gallery or camera. |

---

## Requirements and running the app

**You need**

- Visual Studio 2022 (17.12+) or newer with the **.NET Multi-platform App UI development** workload
- .NET 10 SDK (installed with the workload)
- An Android emulator (API 21 or newer) or an Android phone with USB debugging enabled

**Run it**

1. Open `PetAtlas.sln` in Visual Studio.
2. Set the framework dropdown to **net10.0-android**.
3. Pick a device in the run dropdown:
   - Emulator: **Tools → Android → Android Device Manager → + New**, then start it.
   - Phone: enable *Developer options → USB debugging*, connect it with USB and accept the prompt.
4. Press **F5** (debug, with XAML Hot Reload) or **Ctrl+F5** (run without debugger).

> The first deployment is slow because the .NET runtime is copied to the device. Later runs are much faster.

---

## Project structure

```
PetAtlas/
├── App.xaml / App.xaml.cs            Application object, global resources, first window
├── AppShell.xaml / AppShell.xaml.cs  Tab bar and navigation routes
├── MauiProgram.cs                    App setup: fonts, toolkit, UI tweaks
├── Routes.cs                         Names of pages opened on top of tabs
├── UiTweaks.cs                       Removes Android's underline from text fields
│
├── Pages/
│   ├── MainPage.xaml(.cs)            Dashboard tab
│   ├── CalendarPage.xaml(.cs)        Calendar tab
│   ├── DocumentsPage.xaml(.cs)       Documents tab
│   ├── DocumentViewerPage.xaml(.cs)  Opens one document
│   ├── ProfilePage.xaml(.cs)         My Profile tab
│   ├── PetDetailPage.xaml(.cs)       One pet, read-only
│   └── PetEditPage.xaml(.cs)         Add or edit a pet
│
├── Models/
│   ├── DashboardModels.cs            DashboardEvent, RecentDocument, Palette, SampleData
│   ├── DocumentGroup.cs              A titled group of documents ("Today", ...)
│   └── Pet.cs                        A pet and its display text
│
├── Services/
│   ├── DocumentService.cs            Reads, creates, saves and deletes document files
│   ├── DocumentActions.cs            Shared "open / add / delete / share" actions
│   ├── Database.cs                   MySQL connection settings + one-time import of old JSON data
│   ├── PetService.cs                 Pets and photos in MySQL (photos cached in PetPhotos/)
│   ├── CalendarEventService.cs       Calendar events in MySQL
│   ├── SettingsService.cs            Profile settings in MySQL (copy kept in Preferences)
│   └── AppJsonContext.cs             JSON source generator (safe in Release builds)
│
├── Resources/
│   ├── Styles/
│   │   ├── Colors.xaml               Every color in the app (light + dark pairs)
│   │   ├── Styles.xaml               Default look of every control (implicit styles)
│   │   └── AppStyles.xaml            Named styles the pages pick from (Heading, Card, ...)
│   ├── Raw/Documents/                Starter documents copied to the phone on first launch
│   ├── Fonts/                        OpenSans Regular + Semibold
│   ├── AppIcon/, Splash/, Images/
│
├── Platforms/Android/                MainActivity, MainApplication, AndroidManifest.xml
│
└── docs/
    ├── schema/                       MySQL script (petatlas_mysql.sql)
    └── screenshots/
```

---

## How the app is built

### How the app starts

```mermaid
flowchart TD
    A[Android starts the app] --> B[MainApplication.cs<br/>Platforms/Android]
    B --> C[MauiProgram.CreateMauiApp<br/>fonts, toolkit, UiTweaks.Apply]
    C --> D[App.xaml.cs<br/>loads Colors, Styles, AppStyles<br/>applies the saved theme]
    D --> E[AppShell<br/>builds the tab bar<br/>Routes.Register]
    E --> F[MainPage<br/>Dashboard is shown]
```

Three lines in the startup files matter for the features below:

```csharp
// MauiProgram.cs: before builder.Build()
UiTweaks.Apply();               // clean text fields on Android

// App.xaml.cs: in the constructor, after InitializeComponent()
ProfilePage.ApplySavedTheme();  // light / dark / system, remembered between launches

// AppShell.xaml.cs: in the constructor, after InitializeComponent()
Routes.Register();              // document viewer + pet pages can be opened by name
```

### XAML and code-behind

Every page is **one C# class split over two files**:

| File | Role | Example |
|---|---|---|
| `CalendarPage.xaml` | **What it looks like**: layouts, labels, buttons, bindings | `<Button Text="›" Clicked="OnNextMonthClicked" />` |
| `CalendarPage.xaml.cs` | **How it behaves**: loading data, reacting to taps | `void OnNextMonthClicked(...) => ShowMonth(displayedMonth.AddMonths(1));` |

They are joined by three things that must match:

```xml
<!-- CalendarPage.xaml -->
<ContentPage ... x:Class="PetAtlas.Pages.CalendarPage">
```
```csharp
// CalendarPage.xaml.cs
namespace PetAtlas.Pages;
public partial class CalendarPage : ContentPage     // partial + same base type
{
    public CalendarPage()
    {
        InitializeComponent();   // builds the controls written in the XAML
    }
}
```

`x:Name="MonthGrid"` in XAML creates a field `MonthGrid` you can use in C#, and `Clicked="OnNextMonthClicked"` calls that method in the code-behind.

### Navigation with Shell

`AppShell.xaml` defines the four tabs. Each `ShellContent` is one tab with a `Route` (its name):

```xml
<TabBar>
    <ShellContent Title="Dashboard"  Route="MainPage"  ContentTemplate="{DataTemplate pages:MainPage}" />
    <ShellContent Title="Calendar"   Route="Calendar"  ContentTemplate="{DataTemplate pages:CalendarPage}" />
    <ShellContent Title="Documents"  Route="Documents" ContentTemplate="{DataTemplate pages:DocumentsPage}" />
    <ShellContent Title="My Profile" Route="Profile"   ContentTemplate="{DataTemplate pages:ProfilePage}" />
</TabBar>
```

Pages that open **on top of** a tab are registered in `Routes.cs`:

```csharp
public static void Register()
{
    Routing.RegisterRoute(Document, typeof(DocumentViewerPage));   // "document"
    Routing.RegisterRoute(Pet, typeof(PetDetailPage));             // "pet"
    Routing.RegisterRoute(PetEdit, typeof(PetEditPage));           // "petedit"
}
```

```mermaid
flowchart LR
    Shell[AppShell tab bar] --> D[Dashboard]
    Shell --> C[Calendar]
    Shell --> Doc[Documents]
    Shell --> P[My Profile]
    D -- tap document --> V[Document viewer]
    Doc -- tap document --> V
    D -- Open calendar --> C
    D -- See all --> Doc
    P -- tap pet --> PD[Pet details]
    P -- Add pet --> PE[Add / edit pet]
    PD -- Edit --> PE
```

| Navigation | Code |
|---|---|
| Switch to a tab | `await Shell.Current.GoToAsync("//Documents");` |
| Open a page with data | `await Shell.Current.GoToAsync(Routes.Pet, new Dictionary<string, object> { ["PetId"] = pet.Id });` |
| Go back | `await Shell.Current.GoToAsync("..");` |

The receiving page implements `IQueryAttributable` to get the data:

```csharp
public void ApplyQueryAttributes(IDictionary<string, object> query)
{
    if (query.TryGetValue("PetId", out var value) && value is string id)
        petId = id;
}
```

### Data binding

The pages use a simple pattern instead of separate ViewModels: **the page is its own `BindingContext`**.

```csharp
public MainPage()
{
    InitializeComponent();
    BindingContext = this;   // XAML {Binding ...} reads properties of this page
}

public string Greeting => DateTime.Now.Hour switch { < 12 => "Good morning", < 18 => "Good afternoon", _ => "Good evening" };
```
```xml
<Label Text="{Binding Greeting}" Style="{StaticResource PageTitle}" />
```

- **Single values** call `OnPropertyChanged(nameof(Property))` after they change, so the UI updates.
- **Lists** use `ObservableCollection<T>`. Adding or removing items updates the UI automatically.
- **`x:DataType`** on pages and templates turns on *compiled bindings*: a typo in `{Binding ...}` becomes a build error instead of silently showing nothing.
- **Small lists** (dashboard, profile) use `BindableLayout` on a `VerticalStackLayout`. **Long, scrolling lists** (documents) use `CollectionView`, which only creates the rows on screen.
- **Refreshing:** every tab reloads its data in `OnAppearing()`, which runs each time the page becomes visible. That's why a document deleted in the viewer is gone when you come back.

### Colors, styles and dark mode

Three files in `Resources/Styles`, merged in `App.xaml` in this order:

| File | Contains | Applied how |
|---|---|---|
| `Colors.xaml` | Every color, as **light/dark pairs**: `TextPrimaryLight` + `TextPrimaryDark` | Referenced by the other two |
| `Styles.xaml` | Styles **without** `x:Key`, the default look of every `Label`, `Button`, `Entry`, ..., plus the Shell (top bar, tab bar) | Automatically, to every control |
| `AppStyles.xaml` | Styles **with** `x:Key`: `Heading`, `Body`, `Muted`, `Link`, `Card`, `Field`, `PrimaryButton`, ... | Only where a page writes `Style="{StaticResource Card}"` |

`Styles.xaml` and `AppStyles.xaml` each load `Colors.xaml` themselves (`ResourceDictionary.MergedDictionaries`), so they always find the colors, regardless of order.

**The palette**

| Role | Light | Dark |
|---|---|---|
| Brand | `#0B6E69` deep teal | `#4FD1C1` lagoon teal |
| Page background | `#EEF4F3` | `#0E1A1C` |
| Cards, tab bar | `#FFFFFF` | `#152527` |
| Main text | `#102322` | `#E3EEEC` |
| Secondary text | `#56696A` | `#8FA5A5` |
| Event categories | Health `#D64550`, Personal `#C27C0E`, Work `#2F6FD6`, Social `#2E9A5C` (mid-tones, readable in both themes) |

**Picking light or dark** happens in XAML with `AppThemeBinding`:

```xml
<Label TextColor="{AppThemeBinding Light={StaticResource TextPrimaryLight}, Dark={StaticResource TextPrimaryDark}}" />
```

and in C# (for controls built in code, like calendar cells) with `SetAppThemeColor`:

```csharp
static void SetThemeColor(BindableObject target, BindableProperty property, string lightKey, string darkKey) =>
    target.SetAppThemeColor(property, Palette.Get(lightKey, Colors.Black), Palette.Get(darkKey, Colors.White));
```

`Palette.Get("CategoryHealth", ...)` reads a color from `Colors.xaml` by its key, so **colors are only ever defined in one place**.

The Android **status bar** is colored to match the page background with CommunityToolkit.Maui's `StatusBarBehavior` in `AppShell.xaml`.

---

## Features in detail

### 1. Dashboard

`Pages/MainPage.xaml` · `Pages/MainPage.xaml.cs`

#### UI / UX

From top to bottom:

1. **Greeting**: "Good morning / afternoon / evening" plus today's date. The page has no top bar (`Shell.NavBarIsVisible="False"`), so the greeting is the heading.
2. **Next up card**: a large teal card for the soonest event, with a white countdown pill ("in 1 day", "in 3 h"), title, "Tomorrow at 09:30" and location. It's the most important thing on the screen, so it gets the strongest color and the largest text.
3. **Coming up**: the next 1–3 events (2–4 in total with "Next up"). Each row has a **colored bar for the category**, the weekday and day number, title, location and time. "Open calendar" jumps to the Calendar tab.
4. **Recent documents**: the 4 most recently opened files in one card, each with a colored file-type badge (PDF red, text blue, spreadsheet green, image amber), size and "2 h ago". "Add" creates a document, "See all" opens the Documents tab.

**Empty states:** no events shows "Nothing planned yet...", and no documents shows "No documents yet. Tap Add...". The page never shows an empty box.

#### Code

**Events** come from `SampleData.GetEvents()`, filtered to the future, sorted and split into "next" and "later":

```csharp
var upcoming = SampleData.GetEvents(now)
    .Where(e => e.Start >= now)
    .OrderBy(e => e.Start)
    .Take(MaxEvents)            // 4
    .ToList();

NextEvent = upcoming.FirstOrDefault();          // the big card
foreach (var e in upcoming.Skip(1))             // the list below
    LaterEvents.Add(e);
```

The "Next up" card binds to properties of `NextEvent`. `HasEvents` / `HasNoEvents` switch between the card and the empty message:

```xml
<Border IsVisible="{Binding HasEvents}" StrokeShape="RoundRectangle 24" ...>
    <Label Text="{Binding NextEvent.Countdown}" />
    <Label Text="{Binding NextEvent.Title}" FontSize="24" />
    <Label Text="{Binding NextEvent.WhenText}" />
```

All display text is prepared in the model (`DashboardEvent`), so the XAML stays simple:

```csharp
public string Countdown
{
    get
    {
        var diff = Start - DateTime.Now;
        if (diff.TotalMinutes < 60) return $"in {Math.Max(1, (int)diff.TotalMinutes)} min";
        if (diff.TotalHours < 24)   return $"in {(int)diff.TotalHours} h";
        var days = (Start.Date - DateTime.Today).Days;
        return days == 1 ? "in 1 day" : $"in {days} days";
    }
}
```

**Recent documents** come from `DocumentService.GetRecentAsync(4)`. The last row hides its divider line (`ShowDivider = false`). Tapping a row passes the document itself as `CommandParameter`:

```xml
<TapGestureRecognizer Tapped="OnDocumentTapped" CommandParameter="{Binding .}" />
```
```csharp
async void OnDocumentTapped(object? sender, TappedEventArgs e)
{
    if (e.Parameter is RecentDocument doc)
        await DocumentActions.OpenAsync(doc);
}
```

---

### 2. Calendar

`Pages/CalendarPage.xaml` · `Pages/CalendarPage.xaml.cs`

#### UI / UX

- **Header:** month name in large text with the year below, a **Today** pill (only visible when you've moved away from today), and round **‹ ›** buttons for the previous and next month.
- **Month grid** in a white/dark card:
  - Weekday names on top, starting on **Monday or Sunday depending on the phone's region**.
  - **Always 6 rows**, so the page never jumps in height when changing months.
  - **Today** has an outlined teal circle.
  - The **selected day** has a filled teal circle.
  - Days from the **previous/next month** are dimmed. Tapping one jumps to that month.
  - Up to **3 colored dots** under a day show its events, in the same category colors as the dashboard.
- **Agenda:** below the grid, the selected day's title ("Today" or "Friday 16 October"), the number of events, and one card per event (time, title, location, category bar). Empty days show a short hint.
- **Accessibility:** each day cell has a screen-reader description such as "Sunday 4 October, 1 event", and the arrow buttons are described as "Previous month" / "Next month".

#### Code

The XAML only contains **empty grids**. The 42 day cells are created in C#, because writing 42 cells by hand in XAML is impractical:

```xml
<Grid x:Name="WeekdayHeader" ColumnDefinitions="*,*,*,*,*,*,*" />
<Grid x:Name="MonthGrid"     ColumnDefinitions="*,*,*,*,*,*,*" RowSpacing="4" />
```

The page keeps three pieces of state:

```csharp
List<DashboardEvent> allEvents;   // all events (from SampleData)
DateTime displayedMonth;          // always the 1st of the month being shown
DateTime selectedDate;            // the tapped day
```

Every change (tap, arrow, Today) ends in `Refresh()`, which rebuilds the grid and the agenda and notifies the bindings.

See the [FAQ: How does the calendar work?](#how-does-the-calendar-work) for a step-by-step explanation of the grid.

---

### 3. Documents

`Pages/DocumentsPage.xaml` · `Pages/DocumentsPage.xaml.cs` · `Services/DocumentService.cs` · `Services/DocumentActions.cs`

#### UI / UX

- **Header:** "Documents", a count ("4 documents") and an **Add** button.
- **Search box:** filters by file name as you type, with a clear (×) button.
- **Filter chips:** All, PDF, Text, Spreadsheets, Images. The active chip is filled teal; the others are outlined. The chip row scrolls sideways on small screens.
- **Grouped list:** documents are grouped by when they were last opened (**Today**, **Yesterday**, **Last 7 days**, **Older**), each as a card with a file badge, name, size and "opened" time.
- **Swipe left** on a card to reveal a red **Delete** button. A confirmation dialog prevents accidents.
- **Tap** a card to open it in the viewer.
- **Add** offers **New note** (asks for a name, creates a `.txt` and opens it) or **Import a file** (Android's file picker; the file is copied into the app).
- **Empty state:** "No documents here. Tap Add to write a note or import a file, or try a different search."

#### Code

The page is a `Grid` with the list in the last row, **not** a `ScrollView`. A `CollectionView` scrolls by itself, and putting it inside a `ScrollView` breaks its scrolling and virtualization.

```xml
<Grid RowDefinitions="Auto,Auto,Auto,*">
    ...
    <CollectionView Grid.Row="3" ItemsSource="{Binding Groups}" IsGrouped="True" SelectionMode="None">
        <CollectionView.GroupHeaderTemplate> ... "Today" ... </CollectionView.GroupHeaderTemplate>
        <CollectionView.ItemTemplate> ... one card ... </CollectionView.ItemTemplate>
```

`IsGrouped="True"` needs a list of lists. `DocumentGroup` is a `List<RecentDocument>` with a `Name`:

```csharp
public class DocumentGroup : List<RecentDocument>
{
    public DocumentGroup(string name, IEnumerable<RecentDocument> docs) : base(docs) => Name = name;
    public string Name { get; }
}
```

**Search + filter + group** is one LINQ pipeline in `ShowDocuments()`:

```csharp
var matches = allDocuments
    .Where(d => MatchesFilter(d, activeFilter))
    .Where(d => searchText.Length == 0 ||
                d.FileName.Contains(searchText, StringComparison.OrdinalIgnoreCase))
    .OrderByDescending(d => d.LastOpened)
    .ToList();

Groups.Clear();
foreach (var group in matches.GroupBy(d => GroupName(d.LastOpened)))
    Groups.Add(new DocumentGroup(group.Key, group));
```

The **filter chips** are buttons created in C# (one per filter name). `UpdateFilterStyles()` recolors them with `SetAppThemeColor`, so they also follow dark mode.

**Swipe to delete** uses `SwipeView` with a custom `SwipeItemView`:

```xml
<SwipeView>
    <SwipeView.RightItems>
        <SwipeItems>
            <SwipeItemView Invoked="OnSwipeDeleteInvoked" CommandParameter="{Binding .}">
                <Border BackgroundColor="{StaticResource CategoryHealth}"> <Label Text="Delete" /> </Border>
            </SwipeItemView>
        </SwipeItems>
    </SwipeView.RightItems>
    <Border Style="{StaticResource Card}"> ... </Border>
</SwipeView>
```

**`DocumentActions`** holds the actions used by both the Dashboard and Documents, so they behave identically everywhere: `OpenAsync`, `CreateAsync` (the "New note / Import" menu), `DeleteAsync` (with confirmation) and `ShareAsync`.

---

### 4. Document viewer

`Pages/DocumentViewerPage.xaml` · `Pages/DocumentViewerPage.xaml.cs`

#### UI / UX

- The top bar shows the file name and a back arrow.
- A header with the file badge, full name, "Changed 2 h ago, 180 KB".
- The content depends on the file type:

| Type | Shown as |
|---|---|
| TXT, MD, CSV, JSON, XML, LOG (≤ 512 KB) | **Editable text**: type, then **Save**. It also saves automatically when you go back. |
| JPG, PNG, GIF, WEBP, BMP | **Image** preview |
| PDF and everything else | A message and **Open with**, which opens it in another app (e.g. a PDF reader) |

- Bottom row: **Save** (text) or **Open with** (others), **Share** (Android share sheet) and **Delete** (red outline, with confirmation).
- The Save button is dimmed until you actually change something.

#### Code

The page receives the document from Shell through `IQueryAttributable`, then shows **one of three containers** in the same grid row:

```xml
<Border x:Name="TextContainer"  Grid.Row="1" IsVisible="False"> <Editor x:Name="TextEditor" TextChanged="OnTextChanged" /> </Border>
<Border x:Name="ImageContainer" Grid.Row="1" IsVisible="False"> <Image x:Name="PreviewImage" Aspect="AspectFit" /> </Border>
<VerticalStackLayout x:Name="UnsupportedView" Grid.Row="1" IsVisible="False"> ... </VerticalStackLayout>
```

```csharp
if (doc.IsText)  { TextEditor.Text = text; TextContainer.IsVisible = true; PrimaryActionButton.Text = "Save"; }
else if (doc.IsImage) { PreviewImage.Source = ImageSource.FromFile(doc.FullPath); ImageContainer.IsVisible = true; }
else             { UnsupportedView.IsVisible = true; PrimaryActionButton.Text = "Open with"; }
```

- **Unsaved changes** are detected by comparing the editor text with the last saved text: `HasUnsavedChanges => (TextEditor.Text ?? "") != savedText`.
- **Auto-save** happens in `OnNavigatedFrom`, which runs when you leave the page.
- **Open with** uses MAUI's launcher: `Launcher.Default.OpenAsync(new OpenFileRequest(name, new ReadOnlyFile(path)))`.
- Opening a document also calls `DocumentService.MarkOpenedAsync`, which is what moves it to the top of "Recent documents".

---

### 5. My Profile

`Pages/ProfilePage.xaml` · `Pages/ProfilePage.xaml.cs`

#### UI / UX

- **Avatar** with your initials and your name. **Edit name** opens a text prompt.
- **Overview tiles:** number of upcoming events, documents and pets.
- **My pets:** a card per pet (see [Pets](#6-pets)).
- **Appearance:** a 3-way segmented control: **System / Light / Dark**. The whole app switches instantly, and the choice is remembered.
- **Notifications:** an "Event reminders" switch and a "Remind me" picker (15 minutes / 1 hour / 1 day before). The picker is dimmed while reminders are off.
- **About:** the app version, and **Reset settings** (red, with confirmation). Reset clears name, theme and reminder settings, but keeps pets and documents.

#### Code

Settings are stored with **`Preferences`** (MAUI's key/value storage, which survives restarts):

```csharp
public string UserName => Preferences.Get(NameKey, DefaultName);

Preferences.Set(NameKey, name.Trim());
```

**Theme switching**: each segment button stores its theme in `ClassId` (`"Unspecified"`, `"Light"`, `"Dark"`):

```csharp
var theme = Enum.Parse<AppTheme>(button.ClassId);
Application.Current.UserAppTheme = theme;      // every AppThemeBinding updates immediately
Preferences.Set(ThemeKey, (int)theme);
```

At startup, `ProfilePage.ApplySavedTheme()` (called from `App.xaml.cs`) restores the choice.

An `isLoading` flag prevents a feedback loop: when the page fills in the switch and picker, their `Toggled` / `SelectedIndexChanged` events fire, and without the flag they would immediately save those values back.

---

### 6. Pets

`Models/Pet.cs` · `Services/PetService.cs` · `Pages/ProfilePage.xaml` · `Pages/PetDetailPage.xaml(.cs)` · `Pages/PetEditPage.xaml(.cs)`

Each pet has: **picture, name, owner, birthday, gender and weight**.

On first launch, the app adds a sample pet named Luna. It is saved with the other pets, so deleting it won't cause it to be added again.

#### UI / UX

**List (on My Profile)**
- One card per pet: round photo (or the first letter of the name on a teal circle), name, a summary like "Female, 3 years, 4.2 kg", and "Owner: Joey". The **›** shows the card can be tapped.
- No pets yet: an empty card says "Tap here to add a pet...", and the whole card is tappable.

**Pet details**
- A large photo (or a big initial), the name, and "Next birthday in 23 days, turns 4".
- A details card with **Owner, Birthday, Age, Gender, Weight**. Missing values show "Unknown" or "Not set" instead of blanks.
- **Edit** and **Delete** buttons (delete asks for confirmation and also removes the photo).

**Add / edit pet**
- A round photo at the top: tap it for **Choose from gallery**, **Take photo** (if the phone has a camera) or **Remove photo**. The initial updates live as you type the name.
- Fields in rounded boxes: **Name** (required), **Owner**, **Birthday** (date picker, with an **Unknown** checkbox), **Gender** (Male / Female / Unknown), **Weight** in kg (accepts both `4.5` and `4,5`).
- The tab bar is hidden on this page so the form has full focus (`Shell.TabBarIsVisible="False"`).
- Clear error messages: "Give your pet a name to save it.", "Enter the weight in kilograms, for example 4.5."

#### Code

**The model** stores the raw values and computes all display text. Computed properties are marked `[JsonIgnore]`, so only the raw values are saved:

```csharp
public string Name { get; set; } = "";
public DateTime? Birthday { get; set; }   // null = unknown
public double? WeightKg { get; set; }     // null = not set
public string? PhotoFileName { get; set; }

[JsonIgnore] public string WeightText => WeightKg is double w ? $"{w:0.##} kg" : "Not set";
[JsonIgnore] public string Summary => ... // "Female, 3 years, 4.2 kg"
```

**Age** is counted in whole months, then shown as years and months:

```csharp
int months = (today.Year - born.Year) * 12 + today.Month - born.Month;
if (today.Day < born.Day) months--;          // this month's birthday day hasn't come yet
// 30 months -> "2 years", 15 months -> "1 year and 3 months", 7 -> "7 months"
```

**Next birthday** uses `AddYears`, which turns 29 February into 28 February in non-leap years.

**Editing safely:** `PetService` always hands out **copies** (`pet.Clone()`), so changes on the edit page don't touch the saved pet until **Save** is pressed.

**Photos:** a picked photo is copied into `PetPhotos/` immediately with a random name (`Guid.NewGuid()`), so a new photo never shows an old cached image. If you leave the edit page without saving, `OnNavigatedFrom` deletes that unused photo. On save, the old photo file is deleted and replaced.

**Photo in the UI:** two `Border`s sit on top of each other in a `Grid`. One shows the initial, the other the image, and `HasPhoto` / `HasNoPhoto` decide which is visible:

```xml
<Grid WidthRequest="56" HeightRequest="56">
    <Border StrokeShape="RoundRectangle 28" IsVisible="{Binding HasNoPhoto}"> <Label Text="{Binding Initial}" /> </Border>
    <Border StrokeShape="RoundRectangle 28" IsVisible="{Binding HasPhoto}">   <Image Source="{Binding Photo}" Aspect="AspectFill" /> </Border>
</Grid>
```

`RoundRectangle 28` on a 56×56 box makes a perfect circle, and the `Border` clips the image to it.

---

## Data and storage

**Pets, photos, events and settings** are stored in the MySQL database (see [Database schema](#database-schema)).

**Documents** stay in the app's **private folder** on the phone (`FileSystem.AppDataDirectory`, on Android `/data/user/0/com.companyname.petatlas/files/`):

```
files/
├── Documents/                      the actual document files
├── documents-last-opened.json      { "Welcome.txt": "2026-10-13T08:00:00", ... }
└── PetPhotos/                      local cache of the pet photos stored in the database
```

`Preferences` keeps a local copy of the settings (name, theme, reminders).

> The `pets.json` example below is the format used before the database; it is still read once to import old data.

**Example `pets.json`**

On first launch, the sample pet is saved in this format:

```json
[
  {
    "Id": "sample-luna",
    "Name": "Luna",
    "Owner": "Joey",
    "Birthday": "2021-04-18T00:00:00",
    "Gender": "Female",
    "WeightKg": 4.2,
    "PhotoFileName": "3f9a...c1.jpg"
  }
]
```

**Starter documents.** Files in `Resources/Raw/Documents/` are packed **read-only** into the app. On first launch, `DocumentService.InitializeAsync()` copies them into the private `Documents/` folder; from then on, only that copy is used. A `Preferences` flag makes sure this happens only once, so deleted starter files don't come back.

```
Project: Resources/Raw/Documents/  ──copy once, on first launch──▶  Phone: files/Documents/
                                    ◀──── nothing comes back ────
```

**JSON and Release builds.** `AppJsonContext` uses the System.Text.Json **source generator**. Release builds trim unused code, and reflection-based JSON can then fail. The generated context avoids that:

```csharp
[JsonSerializable(typeof(Dictionary<string, DateTime>))]
[JsonSerializable(typeof(List<Pet>))]
internal partial class AppJsonContext : JsonSerializerContext { }

JsonSerializer.Serialize(list, AppJsonContext.Default.ListPet);
```

**Looking at the data from a PC** (debug builds only), from **Tools → Android → Android Adb Command Prompt**:

```bash
adb shell run-as com.companyname.petatlas ls -R files
adb shell run-as com.companyname.petatlas cat files/pets.json
adb exec-out run-as com.companyname.petatlas cat files/pets.json > pets.json
```

Uninstalling the app deletes all of this. Redeploying or updating keeps it.

---

## Database schema

Pets, pet photos, calendar events and profile settings are stored in a **MySQL 8** database named `petatlas`.
**Documents are not**: they stay as files on the phone (see [Data and storage](#data-and-storage)).

The script is `docs/schema/petatlas_mysql.sql` (safe to run again; it only creates what's missing):

| Table | Contents |
|---|---|
| `pets` | id, name, owner, birthday, gender, weight_kg, photo_file_name |
| `pet_photos` | the photo bytes (`LONGBLOB`), one per pet; deleted with the pet (`ON DELETE CASCADE`) |
| `events` | id, title, start_at, location, category, pet_id (→ `pets`, `ON DELETE SET NULL`), notes |
| `user_settings` | one row: user_name, theme, reminders_enabled, reminder_time |

**Connecting.** `Services/Database.cs` holds the connection settings and uses the
[MySqlConnector](https://mysqlconnector.net/) package. The app logs in as the `petatlas` user, which can
only read and write rows (`SELECT, INSERT, UPDATE, DELETE` on `petatlas.*`).

| Running on | Server address used |
|---|---|
| Android emulator | `10.0.2.2` (the emulator's name for the PC) |
| Windows | `127.0.0.1` |
| A real Android phone | the PC's network IP: change it in `Database.cs`, set `bind-address` in `my.ini` to listen on the network, and allow port 3306 in the Windows firewall |

**Services.** The pages still call the same methods as before:

| Service | Table(s) |
|---|---|
| `PetService` | `pets`, `pet_photos`. Photos are also cached as files in `PetPhotos/` (the `Image` control needs a file); a missing file is downloaded again. |
| `CalendarEventService` | `events`. The pet name is joined from `pets`, so renaming a pet updates its events. |
| `SettingsService` | `user_settings`. A copy is kept in `Preferences`, so the theme can be applied at startup without a network; the Profile page refreshes it from the database. |

**Moving old data.** The first time the app reaches the database, `Database.cs` imports `pets.json`,
`calendar-events.json`, their photos and the saved settings, then renames the JSON files to `*.imported`.

**Local server (development PC).** MySQL 8.4 is installed without admin rights in `%USERPROFILE%\mysql`
(config in `my.ini`, listening on `127.0.0.1:3306`). It isn't a Windows service, so start it after a reboot with
`%USERPROFILE%\mysql\start-mysql.cmd`. Passwords are in `%USERPROFILE%\mysql\credentials.txt`.

---

## FAQ

### How does the calendar work?

The calendar draws a 7 × 6 grid of days, starting on the right weekday, and redraws it whenever something changes.

**1. Which day does the week start on?** It's read from the phone's region settings, so a phone set to Luxembourg starts on Monday and a US phone on Sunday:

```csharp
static DayOfWeek FirstDayOfWeek => CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
```

**2. Where does the grid start?** The first row usually starts in the previous month. The number of days to go back is:

```csharp
int offset = ((int)displayedMonth.DayOfWeek - (int)FirstDayOfWeek + 7) % 7;
var firstCellDate = displayedMonth.AddDays(-offset);
```

Example: October 2026 starts on a **Thursday**. With weeks starting on **Monday**: Thursday (4) − Monday (1) = 3, so the grid starts 3 days earlier, on **Monday 28 September**. The `+ 7` and `% 7` keep the result between 0 and 6 when the subtraction would go negative (e.g. a month starting on Sunday).

**3. Building the cells.** 42 cells (6 weeks), so every month fits and the height never changes:

```csharp
for (int i = 0; i < 42; i++)
{
    var date = firstCellDate.AddDays(i);
    MonthGrid.Add(CreateDayCell(date), i % 7, i / 7);   // column, row
}
```

**4. What each cell looks like.** `CreateDayCell(date)` decides:

| Condition | Look |
|---|---|
| `date == selectedDate` | Filled teal circle, contrasting text |
| `date == DateTime.Today` | Teal outline circle, semibold number |
| `date.Month != displayedMonth.Month` | Dimmed number (60% opacity) |
| Has events | Up to 3 dots in the events' category colors |

**5. Tapping.** Each cell gets a `TapGestureRecognizer` that calls `SelectDate(date)`. That sets `selectedDate`, moves `displayedMonth` to that date's month (so tapping a dimmed day changes the month), and calls `Refresh()`.

**6. Arrows and Today.**
- **‹ ›** call `ShowMonth(displayedMonth.AddMonths(±1))`, which selects today if it's in that month, otherwise the 1st.
- **Today** calls `SelectDate(DateTime.Today)`. It's only visible when `IsAwayFromToday` is true.

**7. The agenda** is an `ObservableCollection<DashboardEvent>` filled with `allEvents.Where(e => e.Start.Date == selectedDate)`, shown with a `BindableLayout` and an `EmptyView`.

**8. Dark mode.** Cells are built in C#, so `AppThemeBinding` can't be written in XAML. They use `SetAppThemeColor(...)` instead, which does the same thing in code.

### Where do the events come from? Can I add one?

From `SampleData.GetEvents()` in `Models/DashboardModels.cs`. The dates are **relative to today** (`today.AddDays(1).AddHours(9).AddMinutes(30)`), so there are always upcoming events to show. Adding events isn't built yet; see [Known limitations](#known-limitations-and-next-steps). The Dashboard, Calendar and Profile all read the same method, so they always agree.

### How are the category colors chosen?

`DashboardEvent.Accent` looks up `Category{Name}` in `Colors.xaml`: `Palette.Get($"Category{Category}", Colors.Teal)`. To change the Health color, change `CategoryHealth` in `Colors.xaml`, and the dashboard bars, calendar dots and agenda all update.

### Why are there two style files?

`Styles.xaml` sets the **default** look of every control automatically. `AppStyles.xaml` holds **named** styles that pages choose explicitly (`Style="{StaticResource Card}"`). Keeping them apart makes it easy to find either kind. They could be merged into one file without changing any page.

### How do I add a starter document?

1. Put the file in `Resources/Raw/Documents/`, using lowercase without spaces, e.g. `vet-notes.txt`.
2. Add a line to `StarterFiles` in `Services/DocumentService.cs`: `("vet-notes.txt", "Vet notes.txt"),`
3. **Uninstall the app** from the phone (the copy only happens on first launch) and deploy again.

Android can't list the files bundled inside an app, which is why each one has to be listed in code.

### Why can't the app edit or delete files in `Resources` directly?

Everything in `Resources/Raw` is packed **read-only** inside the APK. The app can read those files but never change them. That's why they're copied to the private folder first.

### How do I add a new page or tab?

1. Right-click the **Pages** folder → **Add → New Item → .NET MAUI ContentPage (XAML)**. Both files are created with the right namespace.
2. **As a tab:** add a `<ShellContent>` to the `<TabBar>` in `AppShell.xaml`.
   **As a page opened on top:** add a route in `Routes.cs`, then `await Shell.Current.GoToAsync("yourroute");`.

### How does the app remove the underline from text fields?

`UiTweaks.Apply()` adds a step to the handler mappers of `Entry`, `Editor`, `Picker` and `DatePicker`, which runs whenever MAUI creates the native Android control:

```csharp
static void NoUnderline<TView, THandler>(IPropertyMapper<TView, THandler> mapper)
    where TView : IElement where THandler : IElementHandler =>
    mapper.AppendToMapping("NoUnderline", (handler, _) =>
    {
        if (handler.PlatformView is Android.Views.View view)
            view.BackgroundTintList = NoTint;    // transparent
    });
```

### How do I reset all app data?

Uninstall the app from the phone (or **Settings → Apps → PetAtlas → Storage → Clear data**). On the next launch, the starter documents are copied again and the sample pet is added again. Settings return to their defaults.

---

## Troubleshooting

| Problem | Cause and fix |
|---|---|
| `unable to figure out route for: document` (crash when tapping a document or pet) | `Routes.Register();` is missing from the `AppShell` constructor. |
| `StaticResource not found for key ...` at startup | A color is missing from `Colors.xaml`, or a style file can't see it. Make sure `Styles.xaml` and `AppStyles.xaml` merge `Colors.xaml` at the top. |
| `Name cannot begin with the ' ' character` in a `.xaml` file | A space right after `<` (e.g. `< ResourceDictionary`), usually from pasting. |
| `... is not a valid resource path` in `App.xaml` | The referenced file has an XAML error, or its Build Action isn't `MauiXaml`. |
| `InitializeComponent does not exist` | `x:Class` in the XAML doesn't match the namespace + class in the `.cs`, or the class isn't `partial`. |
| `XLS0414: The type 'System.Object' was not found` | XAML editor confusion after a failed build. Fix the real errors, then rebuild. If it stays: close VS, delete `bin`, `obj` and `.vs`. |
| Custom font not applied | `FontFamily` must use the **alias** from `MauiProgram.cs` (`OpenSansSemibold`), not the file name. |
| Image doesn't show | File names in `Resources/Images` must be lowercase letters, digits and `_`. SVGs are referenced as `.png`. |
| Icon or splash didn't change | Android caches them. Uninstall the app, clean, deploy again. |
| Run button says **Unknown** | No device selected. Start an emulator or connect a phone. |
| `Exited with code 0` while debugging | Not a crash: the app was closed (back button, swipe away). Real crashes show an exception in the Output window. |

---

## Known limitations and next steps

- **Events are sample data.** There's no way to add, edit or delete events yet, and they aren't saved. Next step: an event form plus storage (JSON like pets, or the planned SQLite database).
- **Reminders aren't sent.** The settings are saved, but sending notifications needs a package such as `Plugin.LocalNotification`.
- **PDFs open in another app.** Android's WebView can't render PDFs inside the app.
- **Server + offline backup.** The app talks to a Node.js API (see [`server/README.md`](server/README.md)), never to MySQL directly. All data is kept in a local backup (`backup/` in the app data folder) and changes made offline are queued and sent later, so the app works without internet. The sections above about `Database.cs` describe the older direct-MySQL version.
- **Android first.** The project also targets iOS/Windows by default, but only Android has been tested. `UiTweaks` and the status bar are Android-specific.