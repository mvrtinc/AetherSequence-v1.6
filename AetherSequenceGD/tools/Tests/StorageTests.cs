using AetherSequence.Core;

namespace AetherSequence.Tests;

internal static class StorageTests
{
    public static void Run()
    {
        Check.Group("сохранения: целостность и восстановление");
        string dir = Path.Combine(Path.GetTempPath(), "aether-tests-" + Guid.NewGuid());
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "settings.cfg");
        var warnings = new List<string>();
        try
        {
            AtomicFile.Write(path, "class=1\nrec_archer_score=100\n");
            Check.That("первая запись читается", AtomicFile.Read(path, warnings.Add).Contains("score=100"));
            AtomicFile.Write(path, "class=2\nrec_archer_score=200\n");
            Check.That("обновление читается", AtomicFile.Read(path, warnings.Add).Contains("score=200"));
            File.WriteAllText(path, "# aether-sha256=broken\nclass=2");
            Check.That("повреждённый файл восстанавливается", AtomicFile.Read(path, warnings.Add).Contains("score=100"));
            Check.That("восстановление диагностируется", warnings.Count > 0);
            AtomicFile.Write(path, "class=0\n");
            File.Delete(path);
            Check.That("восстановление не затирает копию", AtomicFile.Read(path, warnings.Add).Contains("score=100"));
            File.WriteAllText(path, "class=2\n");
            Check.That("старый формат читается", AtomicFile.Read(path, warnings.Add) == "class=2\n");
            // Ошибка замены копии должна оставить основной файл целым.
            File.Delete(path + ".bak");
            Directory.CreateDirectory(path + ".bak");
            bool failed = false;
            try { AtomicFile.Write(path, "class=0\n"); }
            catch (IOException) { failed = true; }
            catch (UnauthorizedAccessException) { failed = true; }
            Check.That("ошибка записи сохраняет прежние данные", failed && File.ReadAllText(path) == "class=2\n");
            Check.That("временные файлы удалены", Directory.GetFiles(dir, "*.tmp").Length == 0);
        }
        finally { Directory.Delete(dir, true); }
    }
}
