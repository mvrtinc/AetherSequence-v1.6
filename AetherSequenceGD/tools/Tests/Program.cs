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
        if(args.Contains("--test-archer-economy")){ArcherEconomyTests.Run();return Check.Summary();}
        if(args.Contains("--test-resource-rhythm")){ResourceRhythmTests.Run();return Check.Summary();}
        if (args.Contains("--probe-run")) return RunProbe.Run(args);
        if (args.Contains("--talent-probe")) return TalentImpactProbe.Run(args);

     // Печать планировок - инструмент разработчика, а не проверка.
        // Досчётчик из неё не выйдет: либо напечатали и вышли, либо
        // упали, и тогда основные проверки даже не начнутся.
    if (LayoutDump.Run(args)) return 0;

        Console.WriteLine("=== AETHER SEQUENCE v1.6 - проверки перенесённой логики ===");
        Console.WriteLine($"мир: {Facts.ViewW}x{Facts.ViewH} (в старой версии было {Facts.OldViewW}x{Facts.OldViewH})");

        HudLayoutTests.Run();
        GateMenuTests.Run();
        StorageTests.Run();
        SimulationStepTests.Run();
        RunLifecycleTests.Run();
        DiagnosticPilotTests.Run();
        SamuraiSensesTests.Run();
        MageSpellSafetyTests.Run();
        AuditRegressionTests.Run();
        CoreTests.Run();
     CameraTests.Run();
        RngTests.Run();
        SpriteTests.Run();
        LevelTests.Run();
        LightTests.Run();
        RoomGraphTests.Run();
        SpecialRoomTests.Run();
        ArcherModTests.Run();
        MapStatsTests.Run();
        LevelThemeTests.Run();
        PlayerTests.Run();
        CombatTests.Run();
        BowTests.Run();
          CardTests.Run();
        MenuTests.Run();
        SamuraiTests.Run();
        ResourceRhythmTests.Run();
        ArcherEconomyTests.Run();
        EnemyPressureTests.Run();
        LateBalanceTests.Run();

        return Check.Summary();
    }
}
