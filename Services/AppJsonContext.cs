using PetAtlas.Models;
using System.Text.Json.Serialization;

namespace PetAtlas.Services;

/// <summary>
/// Tells System.Text.Json at build time how to read and write these types.
/// Without this, saving can fail in Release builds, because unused code gets trimmed away.
/// Each line below creates a property on AppJsonContext.Default, e.g. AppJsonContext.Default.ListPet.
///
/// Used for the server's JSON and for the backup files, so both look the same:
///   - camelCase names ("weightKg"), the usual style in JavaScript and JSON APIs;
///   - enums as text ("Vet" instead of 4), so the server and MySQL can read them.
/// </summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(Dictionary<string, DateTime>))]
[JsonSerializable(typeof(Pet))]
[JsonSerializable(typeof(List<Pet>))]
[JsonSerializable(typeof(DashboardEvent))]
[JsonSerializable(typeof(List<DashboardEvent>))]
[JsonSerializable(typeof(DocumentRecord))]
[JsonSerializable(typeof(List<DocumentRecord>))]
[JsonSerializable(typeof(List<PendingChange>))]
[JsonSerializable(typeof(BackupMeta))]
[JsonSerializable(typeof(LoginRequest))]
[JsonSerializable(typeof(LoginResponse))]
[JsonSerializable(typeof(SnapshotResponse))]
[JsonSerializable(typeof(ApiError))]
internal partial class AppJsonContext : JsonSerializerContext
{
}
