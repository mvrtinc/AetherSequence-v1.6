using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class DiagnosticPilotTests
{
    public static void Run()
    {
        Check.Group("диагностический пилот мага: обычный ввод и ресурсы");
        var g = Arena();
        var pilot = new DiagnosticPilot();
        bool combo = false;
        for (int i = 0; i < 360; i++)
        {
            g.Step(1f / 60f, pilot.Read(g));
            combo |= g.Player.LastCast?.Combo.Length >= 3;
        }
        Check.That("маг набирает многорунное заклинание через Step", combo);

        var poor = Arena();
        poor.Player.Mana = 0f;
        int starvation = 0;
        poor.Player.Callbacks = new PlayerLogic.Hooks { Damaged = (_, _, self) => { if (self) starvation++; } };
        pilot = new DiagnosticPilot();
        for (int i = 0; i < 360; i++) poor.Step(1f / 60f, pilot.Read(poor));
        Check.That("пилот ждёт ману, вместо оплаты здоровьем", starvation == 0 && poor.Player.Alive);

        var read = Arena();
        float hp = read.Player.Hp, mana = read.Player.Mana, damage = read.Player.DamageMul;
        float maxHp = read.Player.MaxHp, enemyHp = read.Enemies[0].Hp;
        new DiagnosticPilot().Read(read);
        Check.That("Read не усиливает игрока и не повреждает врагов",
            read.Player.Hp == hp && read.Player.Mana == mana && read.Player.DamageMul == damage
            && read.Player.MaxHp == maxHp && read.Enemies[0].Hp == enemyHp);
    }

    private static GameLogic Arena()
    {
        var g = new GameLogic { Level = Level.Create(60, 40) };
        Array.Fill(g.Level.Tiles, Tile.Floor);
        g.Level.ExitPos = new Vector2(800, 500);
        g.Player.Class = PlayerClass.Mage;
        g.Player.ApplyClass();
        g.Player.Buffer = new SpellBuffer();
        g.Player.Teleport(new Vector2(240, 240));
        var enemy = EnemyLogic.Create(EnemyKind.MiniSlime, new Vector2(340, 240), 1, g.Rng);
        enemy.Hp = enemy.MaxHp = 10000f;
        enemy.Speed = enemy.ContactDamage = enemy.SpawnTimer = 0f;
        enemy.AttackCd = 100f;
        g.Enemies.Add(enemy);
        return g;
    }
}
