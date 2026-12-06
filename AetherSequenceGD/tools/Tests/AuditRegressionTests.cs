using System.Numerics;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Combat;
using AetherSequence.Progression;
using AetherSequence.Simulation;
using AetherSequence.World;

namespace AetherSequence.Tests;

internal static class AuditRegressionTests
{
    public static void Run()
    {
        Check.Group("аудит: камера, цели урона, реальные таланты, навигация и боссы");
        foreach (int fps in new[] { 30, 60, 144 })
        {
            Camera c = new(); Vector2 target = new(800, 600), view = new(640, 360), world = new(2000, 1500);
            c.SnapTo(target, view, world); c.Position += Vector2.UnitX;
            for (int i = 0; i < fps * 5; i++) c.Follow(target, view, world, 1f / fps);
            Vector2 stable = c.Position;
            for (int i = 0; i < fps; i++) c.Follow(target, view, world, 1f / fps);
            Check.That($"камера успокаивается при {fps} FPS без Shake", Vector2.Distance(stable, c.Position) < .001f);
        }
        var oldProbe = EnemyLogic.LightProbe;
        try
        {
            EnemyLogic.LightProbe = null;
            var g = Arena();
            var knight = EnemyLogic.Create(EnemyKind.Knight, new(400, 460), 1, g.Rng);
            knight.State = 2; knight.StateTimer = .5f; knight.SpawnTimer = 0;
            knight.Vel = GameMath.FromAngle(-MathF.PI / 2f) * 340f;
            knight.Update(g, 1f / 60f);
            Check.That("вертикальный рывок на полу не вызывает удар о стену", knight.Stun == 0 && g.Camera.Shake == 0);
            knight.Pos = new(400, 330); knight.Vel = new(0, -340); knight.State = 2;
            for (int x = 20; x < 30; x++) g.Level.Tiles[19 * g.Level.W + x] = Tile.Wall;
            for (int i = 0; i < 10 && knight.Stun == 0; i++) knight.Update(g, 1f / 60f);
            Check.That("настоящая вертикальная стена оглушает рыцаря", knight.Stun > 0);
            FieldsAndCurse();
            Talents();
            CriticalAndSamuraiCards();
            Navigation();
            Bosses();
        }
        finally { EnemyLogic.LightProbe = oldProbe; }
    }

    private static void FieldsAndCurse()
    {
        foreach (bool hostile in new[] { false, true })
        {
            var g = Arena(); var e = EnemyLogic.Create(EnemyKind.Boss, g.Player.Pos, 15, g.Rng);
            e.SpawnTimer = 0; g.Enemies.Add(e);
            float hp = g.Player.Hp, boss = e.Hp;
            var f = g.Effects.Field(g.Player.Pos, new SpellDef { Element = Element.Fire }, 30, 3, 12, 0, 0, 0, 0, hostile);
            CombatUtil.FieldTick(g, f);
            Check.That($"поле различает цели: hostile={hostile}", hostile
                ? g.Player.Hp < hp && e.Hp == boss : g.Player.Hp == hp && e.Hp < boss);
            g.Player.Invuln = 0;
            hp = g.Player.Hp; boss = e.Hp;
            var t = new Telegraph { Hostile = hostile, Pos = g.Player.Pos, Radius = 30, Damage = 10 };
            CombatUtil.ResolveTelegraph(g, t);
            Check.That($"телеграф различает цели: hostile={hostile}", hostile
                ? g.Player.Hp < hp && e.Hp == boss : g.Player.Hp == hp && e.Hp < boss);
        }
        var curse = Arena();
        curse.Effects.Telegraph(curse.Player.Pos, 30, .9f, Godot.Colors.Green, 10, slow: .45f, slowDuration: 1.6f);
        curse.Effects.Update(.3f, curse);
        Check.That("проклятие не замедляет до удара", curse.Player.SlowTimer == 0);
        curse.Effects.Update(.7f, curse);
        Check.That("проклятие замедляет при попадании", curse.Player.SlowTimer > 0);
    }

    private static void Talents()
    {
        float Arrow(string? card)
        {
            var g = Arena(); g.Player.Class = PlayerClass.Archer; g.Player.ApplyClass();
            if (card != null) Cards.All.Single(c => c.Name == card).Apply(g.Player);
            g.Player.FireArrow(g, .45f, false, true);
            return g.Projectiles[0].Damage;
        }
        float baseline = Arrow(null);
        Check.That("Огненное сердце усиливает настоящий снаряд на 25%", Check.Near(Arrow("Огненное сердце") / baseline, 1.25f));
        Check.That("Точная рука усиливает настоящий снаряд на 18%", Check.Near(Arrow("Точная рука") / baseline, 1.18f));
        var focus = Arena(); focus.Player.Class = PlayerClass.Archer; focus.Player.ApplyClass(); focus.Player.Focus = 50;
        Cards.All.Single(c => c.Name == "Бесконечная нить").Apply(focus.Player);
        for (int i = 0; i < 120; i++) focus.Player.UpdateBow(focus, AetherSequence.Bow.BowInput.Empty(), 1f / 60f);
        Check.That("Бесконечная нить восстанавливает фокус в покое", focus.Player.Focus > 59.9f);
        var g2 = Arena();
        foreach (PlayerClass cls in Enum.GetValues<PlayerClass>())
        {
            g2.Player.Class = cls; g2.Player.ApplyClass();
            g2.OfferCards(100);
            Check.That($"выбор класса {cls} содержит свои карты", g2.Choices.Any(c => c.Only == cls));
            if (cls != PlayerClass.Mage)
                Check.That($"класс {cls} не получает магические руны/ману", g2.Choices.All(c => !c.Name.StartsWith("Руна ") && c.Name != "Глубокий колодец"));
        }
        g2.Player.Class = PlayerClass.Mage; g2.Player.ApplyClass(); g2.OfferCards(100);
        int rune = g2.Choices.FindIndex(c => c.Name == "Руна Земли");
        g2.TakeCard(rune); g2.OfferCards(100);
        Check.That("изученная руна не предлагается повторно", g2.Choices.All(c => c.Name != "Руна Земли"));
        g2.CardStacks["Огненное сердце"] = 3; g2.OfferCards(100);
        Check.That("предел накопления карт соблюдён", g2.Choices.All(c => c.Name != "Огненное сердце"));
        g2.StartRun(42);
        Check.That("новый забег сбрасывает накопления", g2.CardStacks.Count == 0);
    }

    private static void CriticalAndSamuraiCards()
    {
        foreach (bool delayed in new[] { false, true })
        {
            var g = Arena(); g.Player.CritChance = 1f;
            var enemy = EnemyLogic.Create(EnemyKind.MiniSlime, g.Player.Pos + new Vector2(40,0), 1, g.Rng);
            enemy.SpawnTimer = 0; enemy.Hp = enemy.MaxHp = 1000; g.Enemies.Add(enemy);
            var projectile = new Projectile { Pos = enemy.Pos, Vel = Vector2.UnitX, Life = 1,
                Damage = 10, Radius = 2, Shooter = g.Player, PhantomDelay = delayed ? .1f : 0f };
            CombatUtil.UpdateProjectile(g, projectile, .01f);
            if (delayed) g.Update(.2f);
            Check.That($"крит снаряда считается один раз: отложен={delayed}", Check.Near(1000 - enemy.Hp, 20f));
        }
        var overkill = Arena(); overkill.Player.Hp = 10; overkill.Player.Lifesteal = .5f; overkill.Player.CritChance = 0;
        var weak = EnemyLogic.Create(EnemyKind.MiniSlime, overkill.Player.Pos, 1, overkill.Rng);
        weak.SpawnTimer = 0; weak.Hp = weak.MaxHp = 2;
        CombatUtil.Hit(overkill, weak, 1000, overkill.Player.Pos, 0, 0, 0, Element.Fire);
        Check.That("вампиризм лечит от потерянного здоровья, без переплаты за добивание", Check.Near(overkill.Player.Hp, 11));
        var zero = Arena(); float hp = zero.Player.Hp;
        zero.Player.TakeDamage(0, zero.Player.Pos);
        Check.That("нулевой урон не даёт неуязвимость и отбрасывание", zero.Player.Invuln == 0 && zero.Player.Hp == hp && zero.Player.Vel == Vector2.Zero);
        float Slash(bool upgrade)
        {
            var g = Arena(); g.Player.Class = PlayerClass.Samurai; g.Player.ApplyClass(); g.Player.CritChance = 0;
            var e = EnemyLogic.Create(EnemyKind.MiniSlime, g.Player.Pos + new Vector2(45,0), 1, g.Rng);
            e.SpawnTimer = 0; e.Hp = e.MaxHp = 1000; g.Enemies.Add(e);
            if (upgrade) Cards.All.Single(c => c.Name == "Острый клинок").Apply(g.Player);
            g.Player.UpdateSamurai(g, new AetherSequence.Entities.Samurai.SamuraiInput { Move = Vector2.UnitX, AttackPressed = true }, 1f/60f);
            for (int i=0;i<20;i++) g.Player.UpdateSamurai(g, new AetherSequence.Entities.Samurai.SamuraiInput { Move = Vector2.UnitX }, 1f/60f);
            return 1000-e.Hp;
        }
        Check.That("Острый клинок усиливает настоящее рассечение на 30%", Check.Near(Slash(true)/Slash(false),1.3f));
        var fresh = Arena(); fresh.StartRun(42, PlayerClass.Samurai);
        Check.That("класс задан до генерации окружения", fresh.Player.Class == PlayerClass.Samurai && fresh.Crystals.Count == 0);
        float Fusion(bool upgrade)
        {
            var g = Arena(); g.Player.Class = PlayerClass.Archer; g.Player.CritChance = 0;
            if (upgrade) Cards.All.Single(c => c.Name == "Пепел и угли").Apply(g.Player);
            var e = EnemyLogic.Create(EnemyKind.MiniSlime, g.Player.Pos, 1, g.Rng);
            e.SpawnTimer = 0; e.Hp = e.MaxHp = 1000; g.Enemies.Add(e);
            g.Player.Marks.Add(e.Pos, MarkKind.Fire, Element.Fire, 24, 5, 5, 0, 0, 0, 0, 0, Godot.Colors.Orange, 255, g.Player);
            ArrowFusions.TryPlace(g, g.Player, e.Pos - Vector2.UnitX * 30, e.Pos + Vector2.UnitX * 30, Element.Water);
            return 1000-e.Hp;
        }
        Check.That("Пепел и угли усиливает настоящую фьюзию на 70%", Check.Near(Fusion(true)/Fusion(false),1.7f));
    }

    private static void Navigation()
    {
        foreach (EnemyKind kind in new[] { EnemyKind.MiniSlime, EnemyKind.Knight, EnemyKind.Shade, EnemyKind.Sentinel })
        {
            var g = Arena();
            for (int y = 10; y <= 20; y++) g.Level.Tiles[y * g.Level.W + 20] = Tile.Wall;
            g.Player.Pos = new(28.5f * 16, 15.5f * 16); g.Player.Invuln = 999;
            var e = EnemyLogic.Create(kind, new(12.5f * 16, 15.5f * 16), 1, g.Rng);
            e.SpawnTimer = 0; e.ContactDamage = 0; g.Enemies.Add(e);
            for (int i = 0; i < 3600 && e.Pos.X < 350; i++)
            { g.Time += 1f / 60f; e.Update(g, 1f / 60f); }
            Check.That($"{kind} обходит стену через проход", e.Pos.X > 350, e.Pos.ToString());
        }
    }

    private static void Bosses()
    {
        foreach (int depth in new[] { 5, 10, 15 })
        {
            var g = Arena(); g.Player.Invuln = 999;
            var b = EnemyLogic.Create(EnemyKind.Boss, new(300, 300), depth, g.Rng);
            b.SpawnTimer = 0; b.AttackCd = 0; g.Enemies.Add(b);
            b.Update(g, .01f);
            Check.That($"босс {depth}: предупреждение до снарядов", g.Projectiles.Count == 0);
            int previous = b.BossPattern, count = b.BossAttackCount;
            bool repeated = false, progressed = false;
            for (int i = 0; i < 3600; i++)
            {
                g.Time += 1f / 60f; b.Update(g, 1f / 60f); g.Effects.Update(1f / 60f, g);
                if (b.BossAttackCount != count)
                { repeated |= b.BossPattern == previous; progressed = true; previous = b.BossPattern; count = b.BossAttackCount; }
            }
            Check.That($"босс {depth}: выбирает разные атаки без повтора подряд", progressed && !repeated);
            Check.That($"босс {depth}: не наносит себе урон", b.Hp == b.MaxHp);
            if (depth == 10) Check.That("Король ограничивает численность стражи", g.Enemies.Count(e => e.SummonerId == b.Id) <= 3);
        }
    }

    private static GameLogic Arena()
    {
        var g = new GameLogic { Level = Level.Create(60, 40), Rng = new Rng(42) };
        Array.Fill(g.Level.Tiles, Tile.Floor);
        g.Player.Teleport(new(400, 300)); g.Player.Invuln = 0;
        return g;
    }
}
