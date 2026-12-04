using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;

namespace PetAtlas.Services;

/// <summary>
/// Lets you log in without internet, with your own email and password.
///
/// After every successful login on the server, we keep a *hash* of the password on this phone
/// (never the password itself), encrypted in SecureStorage. Logging in offline means: hash what
/// was typed the same way and compare. Only the account last used on this phone can log in offline,
/// because that is the only account whose data is in the local backup.
///
/// PBKDF2 = run SHA-256 many times with a random "salt", so guessing passwords is slow
/// and two people with the same password still get different hashes.
/// </summary>
public static class OfflineLogin
{
    const string Key = "offline_login";
    const int Iterations = 100_000;
    const int SaltBytes = 16;
    const int HashBytes = 32;

    /// <summary>Remembers this account for offline login. Call after the server accepted the password.</summary>
    public static async Task SaveAsync(int userId, string email, string password)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltBytes);
        var hash = await Task.Run(() => Hash(password, salt));

        // Stored as one line: version|userId|email|salt|hash (email, salt and hash in Base64)
        var value = string.Join('|', "v1", userId.ToString(),
            Convert.ToBase64String(Encoding.UTF8.GetBytes(Normalize(email))),
            Convert.ToBase64String(salt), Convert.ToBase64String(hash));
        try
        {
            await SecureStorage.Default.SetAsync(Key, value);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Offline login could not be saved: {ex.Message}");   // online login still works
        }
    }

    /// <summary>Is there an offline login for this email on this phone?</summary>
    public static async Task<bool> HasAccountAsync(string email) =>
        await ReadAsync() is { } saved && saved.Email == Normalize(email);

    /// <summary>The user id when email and password match the saved login, otherwise null.</summary>
    public static async Task<int?> VerifyAsync(string email, string password)
    {
        if (await ReadAsync() is not { } saved || saved.Email != Normalize(email))
            return null;

        var hash = await Task.Run(() => Hash(password, saved.Salt));
        // FixedTimeEquals takes equally long however many bytes match, so timing reveals nothing
        return CryptographicOperations.FixedTimeEquals(hash, saved.Hash) ? saved.UserId : null;
    }

    public static void Clear() => SecureStorage.Default.Remove(Key);

    // ---------- Helpers ----------

    static byte[] Hash(string password, byte[] salt) =>
        Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);

    static string Normalize(string email) => email.Trim().ToLowerInvariant();

    record Saved(int UserId, string Email, byte[] Salt, byte[] Hash);

    static async Task<Saved?> ReadAsync()
    {
        try
        {
            var parts = (await SecureStorage.Default.GetAsync(Key))?.Split('|');
            if (parts is not ["v1", var id, var email, var salt, var hash])
                return null;

            return new Saved(int.Parse(id), Encoding.UTF8.GetString(Convert.FromBase64String(email)),
                Convert.FromBase64String(salt), Convert.FromBase64String(hash));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Offline login could not be read: {ex.Message}");
            return null;
        }
    }
}
