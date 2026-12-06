using System.Numerics;
using AetherSequence.Combat;
using AetherSequence.Audio;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class MageSpellSafetyTests
{
    public static void Run()
    {
        Check.Group("маг: принадлежность дождя и явная цена заклинания");
        var rain = Arena();
        CombatUtil.Cast(rain, rain.Player, SpellDB.Find("FFFF")!, false);
        Check.That("настоящий дождь создаёт дружественные телеграфы",
            rain.Effects.Telegraphs.Count == 7 && rain.Effects.Telegraphs.All(t => !t.Hostile));
        var t = rain.Effects.Telegraphs[0];
        t.Pos = rain.Player.Pos;
        rain.Effects.Telegraphs.Clear();
        rain.Effects.Telegraphs.Add(t);
        rain.Enemies[0].Pos = rain.Player.Pos;
        float hp = rain.Player.Hp, foeHp = rain.Enemies[0].Hp;
        rain.Player.Invuln = 0f;
        rain.Effects.Update(2f, rain);
        Check.That("свой дождь не ранит и не отталкивает игрока",
            rain.Player.Hp == hp && rain.Player.Vel == Vector2.Zero);
        Check.That("дружественный дождь продолжает повреждать врага", rain.Enemies[0].Hp < foeHp);

        foreach (bool line in new[] { false, true })
        {
            var boss = Arena();
            boss.Player.Invuln = 0;
            hp = boss.Player.Hp;
            if (line) boss.Effects.LineTelegraph(boss.Player.Pos - Vector2.UnitX * 40,
                Vector2.UnitX, 80, 20, .01f, Godot.Colors.Red, 12);
            else boss.Effects.Telegraph(boss.Player.Pos, 30, .01f, Godot.Colors.Red, 12);
            boss.Effects.Update(.02f, boss);
            Check.That($"атака босса по-прежнему опасна: полоса={line}", boss.Player.Hp < hp);
        }

        var sacrifice = Arena();
        hp = sacrifice.Player.Hp;
        sacrifice.Player.Invuln = 10f;
        var eclipse = SpellDB.FindFusion(Element.Dark, Element.Light)!;
        CombatUtil.Cast(sacrifice, sacrifice.Player, eclipse, true);
        Check.That("явная цена Затмения списывается даже при неуязвимости",
            Check.Near(sacrifice.Player.Hp, hp - eclipse.SelfDamage));

        int alerts = 0;
        var oldAlert = AudioHooks.Telegraph;
        try
        {
            AudioHooks.Telegraph = () => alerts++;
            var g = Arena();
            g.Effects.Telegraph(g.Player.Pos, 30, 1, Godot.Colors.Red, 1, hostile: false);
            g.Effects.Telegraph(g.Player.Pos, 30, 1, Godot.Colors.Red, 1);
            g.Effects.LineTelegraph(g.Player.Pos, Vector2.UnitX, 80, 20, 1, Godot.Colors.Red, 1);
            Check.That("сигнал опасности дают вражеские круг и полоса, но не свой дождь", alerts == 2);
        }
        finally { AudioHooks.Telegraph = oldAlert; }
    }

    private static GameLogic Arena()
    {
        var g = new GameLogic { Level = Level.Create(60, 40) };
        Array.Fill(g.Level.Tiles, Tile.Floor);
        g.Player.Class = PlayerClass.Mage;
        g.Player.ApplyClass();
        g.Player.Teleport(new Vector2(240, 240));
        var enemy = EnemyLogic.Create(EnemyKind.MiniSlime, new Vector2(340, 240), 1, g.Rng);
        enemy.Hp = enemy.MaxHp = 10000;
        enemy.SpawnTimer = 0;
        g.Enemies.Add(enemy);
        return g;
    }
}
