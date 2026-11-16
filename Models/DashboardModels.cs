using System.Text.Json.Serialization;

namespace PetAtlas.Models;

public enum EventCategory { Health, Personal, Work, Social, Vet, Grooming, Medication, Other }

/// <summary>An appointment or event shown on the dashboard.</summary>
public class DashboardEvent
{
    public DashboardEvent()
    {
    }

    public DashboardEvent(string title, DateTime start, string location, EventCategory category)
    {
        Title = title;
        Start = start;
        Location = location;
        Category = category;
    }

    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Title { get; set; } = "";
    public DateTime Start { get; set; } = DateTime.Now;     // wall-clock time, no time zone
    public string Location { get; set; } = "";
    public EventCategory Category { get; set; }
    public string? PetId { get; set; }
    public string Notes { get; set; } = "";

    public DateTime ChangedAt { get; set; }      // when it was last changed on a phone (UTC); the newest change wins
    public DateTime? DeletedAt { get; set; }     // only set in /api/sync results: deleted on another device

    // Looked up from the pets when the events are loaded, so it isn't saved
    [JsonIgnore]
    public string? PetName { get; set; }

    public DashboardEvent Clone() => (DashboardEvent)MemberwiseClone();

    // Ready-to-display text, so the XAML stays simple
    [JsonIgnore]
    public string Weekday => Start.ToString("ddd");        // "Wed"
    [JsonIgnore]
    public string Day => Start.Day.ToString();              // "30"
    [JsonIgnore]
    public string TimeText => Start.ToString("HH:mm");      // "14:00"

    [JsonIgnore]
    public string WhenText                                  // "Tomorrow at 09:30"
    {
        get
        {
            var day = (Start.Date - DateTime.Today).Days switch
            {
                0 => "Today",
                1 => "Tomorrow",
                _ => Start.ToString("dddd d MMMM")
            };
            return $"{day} at {Start:HH:mm}";
        }
    }

    [JsonIgnore]
    public string Countdown                                 // "in 2 days"
    {
        get
        {
            var diff = Start - DateTime.Now;
            if (diff.TotalMinutes < 60) return $"in {Math.Max(1, (int)diff.TotalMinutes)} min";
            if (diff.TotalHours < 24) return $"in {(int)diff.TotalHours} h";
            var days = (Start.Date - DateTime.Today).Days;
            return days == 1 ? "in 1 day" : $"in {days} days";
        }
    }
    [JsonIgnore]
    public string CategoryText => Category switch
    {
        EventCategory.Vet => "Vet appointment",
        EventCategory.Grooming => "Grooming",
        EventCategory.Medication => "Medication",
        EventCategory.Health => "Health",
        EventCategory.Personal => "Personal",
        EventCategory.Work => "Work",
        EventCategory.Social => "Social",
        _ => "Other"
    };
    [JsonIgnore]
    public string PetText => string.IsNullOrWhiteSpace(PetName) ? "" : $"For {PetName}";

    // Looks up category colors in Colors.xaml.
    [JsonIgnore]
    public Color Accent => Category switch
    {
        EventCategory.Vet or EventCategory.Health => Palette.Get("CategoryHealth", Colors.IndianRed),
        EventCategory.Grooming or EventCategory.Personal => Palette.Get("CategoryPersonal", Colors.RoyalBlue),
        EventCategory.Medication => Palette.Get("CategoryHealth", Colors.IndianRed),
        EventCategory.Work => Palette.Get("CategoryWork", Colors.SeaGreen),
        EventCategory.Social => Palette.Get("CategorySocial", Colors.DarkGoldenrod),
        _ => Palette.Get("CategoryOther", Colors.Gray)
    };
}

/// <summary>A document file in the local backup (see Services/DocumentService.cs).</summary>
public class RecentDocument
{
    public string Id { get; init; } = "";   // the document's id on the server

    public RecentDocument(string fullPath, long sizeBytes, DateTime modified, DateTime lastOpened)
    {
        FullPath = fullPath;
        SizeBytes = sizeBytes;
        Modified = modified;
        LastOpened = lastOpened;
    }

    public string FullPath { get; }      // where the file is on the phone
    public long SizeBytes { get; }
    public DateTime Modified { get; }    // last time the file's content changed
    public DateTime LastOpened { get; }  // last time it was opened in the app

    public bool ShowDivider { get; set; } = true;

    public string FileName => Path.GetFileName(FullPath);
    public string DisplayName => Path.GetFileNameWithoutExtension(FullPath);
    public string Extension => Path.GetExtension(FullPath).TrimStart('.').ToUpperInvariant();

    // What the viewer can show inside the app
    public bool IsText => Extension is "TXT" or "MD" or "CSV" or "JSON" or "XML" or "LOG";
    public bool IsImage => Extension is "JPG" or "JPEG" or "PNG" or "GIF" or "WEBP" or "BMP";

    public string OpenedText => FormatAgo(LastOpened);                 // "2 h ago"

    public string ModifiedText                                         // "Changed yesterday"
    {
        get
        {
            var ago = FormatAgo(Modified);
            return "Changed " + char.ToLower(ago[0]) + ago[1..];
        }
    }

    public string SizeText => SizeBytes switch
    {
        < 1024 => $"{SizeBytes} B",
        < 1024 * 1024 => $"{SizeBytes / 1024.0:0} KB",
        _ => $"{SizeBytes / (1024.0 * 1024.0):0.0} MB"
    };

    public Color BadgeColor => Extension switch
    {
        "PDF" => Palette.Get("DocPdf", Colors.IndianRed),
        "DOC" or "DOCX" or "TXT" or "MD" => Palette.Get("DocText", Colors.RoyalBlue),
        "XLS" or "XLSX" or "CSV" => Palette.Get("DocSheet", Colors.SeaGreen),
        "JPG" or "JPEG" or "PNG" or "GIF" or "WEBP" or "BMP" => Palette.Get("DocImage", Colors.DarkGoldenrod),
        _ => Palette.Get("DocOther", Colors.Gray)
    };

    public Color BadgeSoft => BadgeColor.WithAlpha(0.15f);

    static string FormatAgo(DateTime time)
    {
        var diff = DateTime.Now - time;
        if (diff.TotalMinutes < 1) return "Just now";
        if (diff.TotalMinutes < 60) return $"{(int)diff.TotalMinutes} min ago";
        if (time.Date == DateTime.Today) return $"{(int)diff.TotalHours} h ago";
        if (time.Date == DateTime.Today.AddDays(-1)) return "Yesterday";
        return time.ToString("d MMM");
    }
}

/// <summary>Reads a color from Colors.xaml, so all colors stay in one place.</summary>
public static class Palette
{
    public static Color Get(string key, Color fallback)
    {
        var app = Application.Current;
        if (app is not null && app.Resources.TryGetValue(key, out var value) && value is Color color)
            return color;
        return fallback;
    }
}
