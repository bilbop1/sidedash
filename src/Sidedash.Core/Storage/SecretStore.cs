using System.Security.Cryptography;
using System.Text;

namespace Sidedash.Core.Storage;

/// <summary>DPAPI (CurrentUser) secrets, one file per secret: <c>&lt;dataDir&gt;\secrets\&lt;name&gt;.bin</c>.</summary>
public sealed class SecretStore(string dataDir)
{
    private string FolderPath => Path.Combine(dataDir, "secrets");

    private string FilePath(string name)
    {
        if (name.Length == 0 || !name.All(char.IsAsciiLetterOrDigit))
            throw new ArgumentException("Secret names are letters and digits only.", nameof(name));
        return Path.Combine(FolderPath, name + ".bin");
    }

    private static byte[] Entropy(string name) => Encoding.UTF8.GetBytes("Sidedash.v1." + name);

    public bool Has(string name) => File.Exists(FilePath(name));

    /// <summary>The secret, or null when it is missing or can't be decrypted by this user.</summary>
    public string? Get(string name)
    {
        var path = FilePath(name);
        if (!File.Exists(path)) return null;
        try
        {
            var plain = ProtectedData.Unprotect(File.ReadAllBytes(path), Entropy(name), DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public void Set(string name, string value)
    {
        var path = FilePath(name);
        Directory.CreateDirectory(FolderPath);
        var cipher = ProtectedData.Protect(Encoding.UTF8.GetBytes(value), Entropy(name), DataProtectionScope.CurrentUser);
        AtomicFile.WriteAllBytes(path, cipher);
    }
}