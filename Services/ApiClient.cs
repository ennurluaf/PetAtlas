using PetAtlas.Models;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace PetAtlas.Services;

/// <summary>
/// The only class that talks to the server. Every request:
///   - goes to AppConfig.ApiBaseUrl + a path like "api/pets",
///   - carries the login token:  Authorization: Bearer [token],
///   - reads and writes JSON with AppJsonContext (works in trimmed Release builds),
///   - throws ApiException when the server answers with an error (4xx/5xx),
///     or HttpRequestException / TaskCanceledException when it can't be reached.
/// </summary>
public static class ApiClient
{
    // "About 5 seconds": long enough for a slow phone network, short enough that the app
    // doesn't hang when the server is down. Files get more time.
    public static readonly TimeSpan JsonTimeout = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan FileTimeout = TimeSpan.FromMinutes(2);

    // One HttpClient for the whole app. Creating one per request wastes connections.
    // Its own Timeout is switched off: every call sets one with a CancellationTokenSource,
    // which also covers reading the answer, not only waiting for it.
    static readonly HttpClient http = new() { Timeout = Timeout.InfiniteTimeSpan };

    /// <summary>Raised when the server says the login token is no longer valid (401).</summary>
    public static event Action? Unauthorized;

    // ---------- Login token (kept encrypted in SecureStorage) ----------

    const string TokenKey = "api_token";
    static string? token;
    static bool tokenLoaded;

    public static async Task<string?> GetTokenAsync()
    {
        if (!tokenLoaded)
        {
            try
            {
                token = await SecureStorage.Default.GetAsync(TokenKey);
            }
            catch (Exception ex)
            {
                // Happens on Android when the app's data was restored to a new phone:
                // the encryption key stays behind, so the old values can't be read any more.
                Debug.WriteLine($"SecureStorage could not be read: {ex.Message}");
                SecureStorage.Default.RemoveAll();
                token = null;
            }
            tokenLoaded = true;
        }
        return token;
    }

    public static async Task SetTokenAsync(string? value)
    {
        token = value;
        tokenLoaded = true;
        if (value is null)
            SecureStorage.Default.Remove(TokenKey);
        else
            await SecureStorage.Default.SetAsync(TokenKey, value);
    }

    // ---------- Account ----------

    public static Task<LoginResponse> LoginAsync(string email, string password) =>
        PostAccountAsync("api/login", new LoginRequest { Email = email, Password = password });

    public static Task<LoginResponse> RegisterAsync(string email, string password, string name) =>
        PostAccountAsync("api/register", new LoginRequest { Email = email, Password = password, Name = name });

    static Task<LoginResponse> PostAccountAsync(string path, LoginRequest body) =>
        SendJsonAsync(HttpMethod.Post, path,
            JsonSerializer.Serialize(body, AppJsonContext.Default.LoginRequest),
            AppJsonContext.Default.LoginResponse,
            TimeSpan.FromSeconds(15));   // bcrypt makes logging in take a moment on purpose

    // ---------- JSON requests ----------

    public static async Task<T> GetAsync<T>(string path, JsonTypeInfo<T> resultType)
    {
        using var timeout = new CancellationTokenSource(JsonTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(path));
        using var response = await SendAsync(request, timeout.Token);
        return await ReadJsonAsync(response, resultType, timeout.Token);
    }

    /// <summary>Sends a JSON body (already serialized: the queue stores bodies as text) and reads the JSON answer.</summary>
    public static async Task<T> SendJsonAsync<T>(HttpMethod method, string path, string json, JsonTypeInfo<T> resultType,
        TimeSpan? timeLimit = null)
    {
        using var timeout = new CancellationTokenSource(timeLimit ?? JsonTimeout);
        using var request = new HttpRequestMessage(method, Url(path))
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        using var response = await SendAsync(request, timeout.Token);
        return await ReadJsonAsync(response, resultType, timeout.Token);
    }

    public static async Task DeleteAsync(string path)
    {
        using var timeout = new CancellationTokenSource(JsonTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Delete, Url(path));
        using var response = await SendAsync(request, timeout.Token);
    }

    // ---------- Files ----------

    /// <summary>
    /// Uploads a file as multipart/form-data (what an HTML form with a file input sends),
    /// together with some text fields. This is what multer on the server reads.
    /// </summary>
    public static async Task<T> UploadFileAsync<T>(HttpMethod method, string path,
        IReadOnlyDictionary<string, string?> fields, string fileField, string filePath, string fileName,
        JsonTypeInfo<T> resultType)
    {
        using var timeout = new CancellationTokenSource(FileTimeout);
        using var form = new MultipartFormDataContent();

        foreach (var (name, value) in fields)
        {
            if (value is not null)
                form.Add(new StringContent(value), name);
        }

        await using var stream = File.OpenRead(filePath);
        var file = new StreamContent(stream);
        file.Headers.ContentType = new MediaTypeHeaderValue(MimeTypeFor(fileName));
        form.Add(file, fileField, fileName);

        using var request = new HttpRequestMessage(method, Url(path)) { Content = form };
        using var response = await SendAsync(request, timeout.Token);
        return await ReadJsonAsync(response, resultType, timeout.Token);
    }

    /// <summary>
    /// Downloads GET [path] into targetPath. The caller passes a temporary name and renames it
    /// when everything worked, so a broken download never replaces a good file.
    /// </summary>
    public static async Task DownloadFileAsync(string path, string targetPath)
    {
        using var timeout = new CancellationTokenSource(FileTimeout);
        using var request = new HttpRequestMessage(HttpMethod.Get, Url(path));
        using var response = await SendAsync(request, timeout.Token, HttpCompletionOption.ResponseHeadersRead);

        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        try
        {
            await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using var target = File.Create(targetPath);
            await source.CopyToAsync(target, timeout.Token);
        }
        catch
        {
            try { File.Delete(targetPath); } catch { /* nothing more to do */ }
            throw;
        }
    }

    // ---------- Errors ----------

    /// <summary>
    /// True when the error means "the server can't be reached right now" (no internet, timeout,
    /// server down or restarting). Those changes stay in the queue and are tried again later.
    /// </summary>
    public static bool IsNetworkError(Exception ex) => ex switch
    {
        HttpRequestException => true,                     // no connection, DNS failed, connection refused
        OperationCanceledException => true,               // our timeout (TaskCanceledException)
        ApiException api => api.StatusCode >= 500,        // the server (or nginx in front of it) has a problem
        FileNotFoundException or DirectoryNotFoundException => false,
        IOException => true,                              // connection dropped while reading the answer
#if ANDROID
        Java.IO.IOException => true,
#endif
        _ => false
    };

    // ---------- Helpers ----------

    static Uri Url(string path) => new(new Uri(AppConfig.ApiBaseUrl), path);

    static async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel,
        HttpCompletionOption completion = HttpCompletionOption.ResponseContentRead)
    {
        var currentToken = await GetTokenAsync();
        if (currentToken is not null)
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", currentToken);

        var response = await http.SendAsync(request, completion, cancel);
        if (response.IsSuccessStatusCode)
            return response;

        int status = (int)response.StatusCode;
        string message = await ReadErrorAsync(response);
        response.Dispose();

        // Only an expired token, not "wrong password" on the login page (which sends no token)
        if (status == 401 && currentToken is not null)
            Unauthorized?.Invoke();

        throw new ApiException(status, message);
    }

    static async Task<T> ReadJsonAsync<T>(HttpResponseMessage response, JsonTypeInfo<T> type, CancellationToken cancel)
    {
        await using var stream = await response.Content.ReadAsStreamAsync(cancel);
        return await JsonSerializer.DeserializeAsync(stream, type, cancel)
               ?? throw new ApiException((int)response.StatusCode, "The server sent an empty answer.");
    }

    static async Task<string> ReadErrorAsync(HttpResponseMessage response)
    {
        try
        {
            var text = await response.Content.ReadAsStringAsync();
            var error = JsonSerializer.Deserialize(text, AppJsonContext.Default.ApiError);
            if (!string.IsNullOrWhiteSpace(error?.Error))
                return error.Error;
        }
        catch
        {
            // Not JSON (for example an nginx error page): use the status code below
        }
        return $"The server answered {(int)response.StatusCode} {response.ReasonPhrase}.";
    }

    /// <summary>The MIME type for a file name, e.g. "Notes.txt" -> "text/plain".</summary>
    public static string MimeTypeFor(string fileName) => Path.GetExtension(fileName).ToLowerInvariant() switch
    {
        ".txt" or ".log" => "text/plain",
        ".md" => "text/markdown",
        ".csv" => "text/csv",
        ".json" => "application/json",
        ".xml" => "application/xml",
        ".pdf" => "application/pdf",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".bmp" => "image/bmp",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" => "application/vnd.ms-excel",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        _ => "application/octet-stream"
    };
}

/// <summary>The server answered with an error status; Message is the server's explanation.</summary>
public class ApiException : Exception
{
    public ApiException(int statusCode, string message) : base(message) => StatusCode = statusCode;

    public int StatusCode { get; }
}
