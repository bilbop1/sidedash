namespace Sidedash.Core.Storage;

public static class AtomicFile
{
    /// <summary>Writes to <c>path + ".tmp"</c> then replaces <paramref name="path"/>, so readers never see a partial file.</summary>
    public static void WriteAllText(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }

    public static void WriteAllBytes(string path, byte[] bytes)
    {
        var tmp = path + ".tmp";
        File.WriteAllBytes(tmp, bytes);
        File.Move(tmp, path, overwrite: true);
    }
}