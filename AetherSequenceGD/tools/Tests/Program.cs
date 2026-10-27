using AetherSequence.Tests;

namespace AetherSequence.Tests;

/// <summary>
/// Точка входа консольных проверок.
///
/// Запуск: dotnet run --project tools/Tests
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;

     // Печать планировок - инструмент разработчика, а не проверка.
        // Досчётчик из неё не выйдет: либо напечатали и вышли, либо
        // упали, и тогда основные проверки даже не начнутся.
    if (LayoutDump.Run(args)) return 0;

        Console.WriteLine("=== AETHER SEQUENCE v1.6 - проверки перенесённой логики ===");
        Console.WriteLine($"мир: {Facts.ViewW}x{Facts.ViewH} (в старой версии было {Facts.OldViewW}x{Facts.OldViewH})");

        CoreTests.Run();
     CameraTests.Run();
        RngTests.Run();
        SpriteTests.Run();
        LevelTests.Run();
        LightTests.Run();
        RoomGraphTests.Run();
        LevelThemeTests.Run();
        PlayerTests.Run();
        CombatTests.Run();
        BowTests.Run();
          CardTests.Run();
        MenuTests.Run();
        SamuraiTests.Run();

        return Check.Summary();
    }
}
