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
        var optional = Arena();optional.Enemies[0].CountsForClear=false;optional.Enemies[0].Awakened=true;
        var defense=new DiagnosticPilot().Read(optional);
        Check.That("пилот защищается от активного необязательного врага",defense.MouseWorld==optional.Enemies[0].Pos);
        optional.Enemies[0].Awakened=false;optional.Enemies[0].State=0;
        var bypass=new DiagnosticPilot().Read(optional);
        Check.That("пилот не тянет спящих необязательных врагов в маршрут",bypass.MouseWorld==optional.Level.ExitPos);
        var pickup = Arena();pickup.Enemies.Clear();pickup.Pickups.Add(new Pickup{Pos=pickup.Player.Pos+new Vector2(0,-50)});
        var collector=new DiagnosticPilot();var first=collector.Read(pickup);
        Check.That("пилот сначала пробует подобрать близкий опыт",first.Move.Y<-.9f);
        GameInput resumed=default;for(int i=0;i<300;i++)resumed=collector.Read(pickup);
        Check.That("застрявший сборщик опыта возвращается к маршруту",Vector2.Dot(resumed.Move,Vector2.Normalize(pickup.Level.ExitPos-pickup.Player.Pos))>.99f);
        var blockedShots=Arena();blockedShots.Enemies[0].Pos=blockedShots.Player.Pos+new Vector2(55,0);
        var reposition=new DiagnosticPilot();var initial=reposition.Read(blockedShots);
        GameInput changed=default;for(int i=0;i<400;i++)changed=reposition.Read(blockedShots);
        Check.That("пилот меняет позицию после длительного безрезультатного обстрела",initial.Move.X<0 && changed.Move.X>.9f);
        blockedShots.Enemies[0].Awakened=true;reposition=new DiagnosticPilot();
        for(int i=0;i<400;i++)changed=reposition.Read(blockedShots);
        Check.That("против активного врага ожидание маны не отменяет дистанцию",changed.Move.X<0);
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
