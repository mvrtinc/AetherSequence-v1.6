using System.Security.Cryptography;
using System.Text;

namespace AetherSequence.Core;

/// <summary>Запись через соседний временный файл с резервной копией и проверкой целостности.</summary>
internal static class AtomicFile
{
    private const string Marker = "# aether-sha256=";

    private static string Digest(string text) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string? ReadValid(string path)
    {
        if (!File.Exists(path)) return null;
        string text = File.ReadAllText(path, Encoding.UTF8);
        if (!text.StartsWith(Marker, StringComparison.Ordinal))
            return text.Contains('=') ? text : null; // Старый формат без контрольной суммы.
        int end = text.IndexOf('\n');
        if (end < 0) return null;
        string body = text[(end + 1)..];
        return text[Marker.Length..end] == Digest(body) ? body : null;
    }

    public static string Read(string path, Action<string> warn)
    {
        foreach (string candidate in new[] { path, path + ".bak" })
        {
            try
            {
                string? text = ReadValid(candidate);
                if (text is not null)
                {
                    if (candidate != path) warn("Настройки восстановлены из резервной копии.");
                    return text;
                }
            }
            catch (IOException e) { warn(e.Message); }
            catch (UnauthorizedAccessException e) { warn(e.Message); }
        }
        return "";
    }

    public static void Write(string path, string text)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            byte[] data = Encoding.UTF8.GetBytes(Marker + Digest(text) + "\n" + text);
            using (var stream = new FileStream(temp, FileMode.CreateNew, System.IO.FileAccess.Write))
            {
                stream.Write(data);
                stream.Flush(true);
            }
            if (File.Exists(path))
            {
                // Повреждённый основной файл не должен затереть исправную копию.
                string? backup = ReadValid(path) is null ? null : path + ".bak";
                File.Replace(temp, path, backup);
            }
            else File.Move(temp, path);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
