using System.Security.Cryptography;
using System.Text;

namespace ErpMcp.Domain;

/// <summary>
/// Generates and verifies demo API keys. Keys are shown once, at seed time, and only a salted
/// PBKDF2 hash is stored, so a dump of the database does not hand anyone a working key.
/// </summary>
public static class ApiKey
{
    public const string Prefix = "erpk_";
    private const int KeyBytes = 24;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private const int Iterations = 210_000;

    /// <summary>Number of leading characters stored in clear so a key maps to one user row.</summary>
    public const int LookupPrefixLength = 12;

    /// <summary>Creates a new random API key, for example <c>erpk_8Fh2...</c>.</summary>
    public static string Generate()
    {
        Span<byte> bytes = stackalloc byte[KeyBytes];
        RandomNumberGenerator.Fill(bytes);
        return Prefix + Base64Url(bytes);
    }

    /// <summary>Hashes <paramref name="key"/> with a fresh random salt.</summary>
    public static (string Hash, string Salt, string LookupPrefix) Hash(string key)
    {
        Span<byte> salt = stackalloc byte[SaltBytes];
        RandomNumberGenerator.Fill(salt);
        var hash = Derive(key, salt);
        return (Convert.ToBase64String(hash), Convert.ToBase64String(salt), LookupPrefixOf(key));
    }

    /// <summary>Constant-time check of <paramref name="key"/> against a stored hash and salt.</summary>
    public static bool Verify(string key, string storedHashBase64, string storedSaltBase64)
    {
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(storedHashBase64) || string.IsNullOrEmpty(storedSaltBase64))
        {
            return false;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(storedSaltBase64);
            expected = Convert.FromBase64String(storedHashBase64);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Derive(key, salt);
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }

    /// <summary>The clear-text lookup prefix of a key, used to find the candidate user row.</summary>
    public static string LookupPrefixOf(string key) =>
        key.Length <= LookupPrefixLength ? key : key[..LookupPrefixLength];

    private static byte[] Derive(string key, ReadOnlySpan<byte> salt) =>
        Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(key), salt, Iterations, HashAlgorithmName.SHA256, HashBytes);

    private static string Base64Url(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');
}
