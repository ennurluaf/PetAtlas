using PetAtlas.Services;
using System.Text.Json.Serialization;

namespace PetAtlas.Models;

/// <summary>
/// A pet. The settable properties are sent to the server and saved in backup/pets.json;
/// everything marked [JsonIgnore] is display text worked out from them.
/// </summary>
public class Pet
{
    public static readonly string[] Genders = { "Male", "Female", "Unknown" };

    // ---------- Saved ----------

    // Made by the app, so a pet can be created offline. "D" format ("3f2b8c1e-5d0a-...") is what the server expects.
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string Name { get; set; } = "";
    public string Owner { get; set; } = "";
    public DateTime? Birthday { get; set; }      // null = unknown
    public string Gender { get; set; } = "Unknown";
    public double? WeightKg { get; set; }        // null = not set
    public string? PhotoFileName { get; set; }   // file inside the photo folder

    // ---------- Sync ----------

    public DateTime ChangedAt { get; set; }      // when it was last changed on a phone (UTC); the newest change wins
    public DateTime? DeletedAt { get; set; }     // only set in /api/sync results: deleted on another device

    // ---------- Photo ----------

    [JsonIgnore]
    public string? PhotoPath => string.IsNullOrEmpty(PhotoFileName)
        ? null
        : Path.Combine(PetService.PhotoFolder, PhotoFileName);

    [JsonIgnore] public bool HasPhoto => PhotoPath is not null && File.Exists(PhotoPath);
    [JsonIgnore] public bool HasNoPhoto => !HasPhoto;
    [JsonIgnore] public ImageSource? Photo => HasPhoto ? ImageSource.FromFile(PhotoPath!) : null;

    [JsonIgnore]
    public string Initial => string.IsNullOrWhiteSpace(Name) ? "?" : char.ToUpper(Name.Trim()[0]).ToString();

    // ---------- Display text ----------

    [JsonIgnore] public bool HasBirthday => Birthday is not null;
    [JsonIgnore] public string OwnerText => string.IsNullOrWhiteSpace(Owner) ? "Not set" : Owner;
    [JsonIgnore] public string OwnerLine => string.IsNullOrWhiteSpace(Owner) ? "No owner set" : $"Owner: {Owner}";
    [JsonIgnore] public string BirthdayText => Birthday is DateTime b ? b.ToString("d MMMM yyyy") : "Unknown";
    [JsonIgnore] public string WeightText => WeightKg is double w ? $"{w:0.##} kg" : "Not set";

    [JsonIgnore]
    public string AgeText                                    // "3 years", "1 year and 4 months", "7 months"
    {
        get
        {
            if (Birthday is not DateTime birthday)
                return "Unknown";

            var born = birthday.Date;
            var today = DateTime.Today;
            if (born > today)
                return "Not born yet";

            int months = (today.Year - born.Year) * 12 + today.Month - born.Month;
            if (today.Day < born.Day)
                months--;

            int years = months / 12;
            int rest = months % 12;

            if (years >= 2) return $"{years} years";
            if (years == 1) return rest == 0 ? "1 year" : $"1 year and {Plural(rest, "month")}";
            if (months >= 1) return Plural(months, "month");
            return "Under 1 month";
        }
    }

    [JsonIgnore]
    public string NextBirthdayText                           // "Next birthday in 23 days"
    {
        get
        {
            if (Birthday is not DateTime birthday)
                return "";

            var born = birthday.Date;
            var today = DateTime.Today;
            var next = born.AddYears(Math.Max(0, today.Year - born.Year));   // AddYears turns 29 Feb into 28 Feb when needed
            if (next < today)
                next = next.AddYears(1);

            int days = (next - today).Days;
            int turns = next.Year - born.Year;

            return days switch
            {
                0 when turns > 0 => $"Birthday today, turns {turns}",
                0 => "Born today",
                1 => $"Birthday tomorrow, turns {turns}",
                _ => $"Next birthday in {days} days, turns {turns}"
            };
        }
    }

    // Short line for the list: "Female, 3 years, 4.2 kg"
    [JsonIgnore]
    public string Summary
    {
        get
        {
            var parts = new List<string>();
            if (Gender != "Unknown") parts.Add(Gender);
            if (Birthday is not null) parts.Add(AgeText);
            if (WeightKg is not null) parts.Add(WeightText);
            return parts.Count == 0 ? "No details yet" : string.Join(", ", parts);
        }
    }

    /// <summary>A copy, so edits on the edit page don't change the saved pet until you press Save.</summary>
    public Pet Clone() => (Pet)MemberwiseClone();

    static string Plural(int count, string word) => count == 1 ? $"1 {word}" : $"{count} {word}s";
}
