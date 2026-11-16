using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace PetAtlas.Services;

/// <summary>
/// "Write-then-rename": the new content goes to [file].tmp first, and only when that is
/// completely written is it renamed to [file]. Renaming is a single step for the file system,
/// so [file] always holds either the complete old version or the complete new one, never half
/// of each, even if the app crashes or the battery dies in the middle.
/// </summary>
public static class AtomicFile
{
    public static Task WriteJsonAsync<T>(string path, T value, JsonTypeInfo<T> type) =>
        WriteAsync(path, stream => JsonSerializer.SerializeAsync(stream, value, type));

    public static Task WriteTextAsync(string path, string text) =>
        WriteAsync(path, async stream =>
        {
            await using var writer = new StreamWriter(stream, new UTF8Encoding(false), leaveOpen: true);
            await writer.WriteAsync(text);
        });

    public static Task CopyAsync(Stream source, string path) =>
        WriteAsync(path, stream => source.CopyToAsync(stream));

    public static async Task WriteAsync(string path, Func<Stream, Task> write)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        try
        {
            await using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await write(stream);
                await stream.FlushAsync();
                stream.Flush(flushToDisk: true);   // really on the storage chip, not only in memory
            }
            File.Move(temp, path, overwrite: true);
        }
        catch
        {
            TryDelete(temp);
            throw;
        }
    }

    public static void TryDelete(string? path)
    {
        try
        {
            if (path is not null && File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Could not delete {path}: {ex.Message}");
        }
    }
}
