using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Combat;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;

namespace AetherSequence.Entities;

/// <summary>Атаки боссов: предупреждение, фиксация цели, серия во времени, передышка.</summary>
internal sealed partial class EnemyLogic
{
    private readonly List<(float At, Action<GameLogic> Fire)> _bossActions = new();
    private float _bossClock;
    private float _bossChargeLeft;
    private float _bossRecoveryBonus;
    private Vector2 _bossChargeVelocity;
    private int _lastBossPattern = -1;
    public int SummonerId;
    public int BossPattern { get; private set; }
    public int BossAttackCount { get; private set; }
    /// <summary>Время текущей атаки для позы замаха/выпуска; рисование не меняет таймер.</summary>
    public float BossAttackAge => _bossClock;

    private void UpdateBoss(GameLogic game, float dt, float dist, Vector2 toPlayer)
    {
        float hp01 = GameMath.Clamp01(Hp / MaxHp);
        float phase = hp01 > .66f ? 0f : hp01 > .33f ? 1f : 2f;
        if (phase > Phase)
        {
            Phase = phase;
            // Смена фазы не прерывает уже показанные предупреждения.
            game.Effects.Ring(Pos, 55f, Palette.Danger, .65f, 3f);
        }
        Angle = GameMath.ApproachAngle(Angle, GameMath.AngleOf(toPlayer), dt * 1.8f);
        if (_bossChargeLeft > 0f)
        {
            _bossChargeLeft -= dt;
            Vel = _bossChargeVelocity;
            if (_bossChargeLeft <= 0f) Vel = Vector2.Zero;
        }
        else Vel *= MathF.Max(0f, 1f - 8f * dt);

        if (State is 1 or 2)
        {
            _bossClock += dt;
            for (int i = 0; i < _bossActions.Count;)
            {
                if (_bossActions[i].At > _bossClock) { i++; continue; }
                var action = _bossActions[i].Fire;
                _bossActions.RemoveAt(i);
                action(game);
            }
            if (State == 1 && _bossClock >= .8f) State = 2;
            StateTimer -= dt;
            if (StateTimer <= 0f && _bossActions.Count == 0 && _bossChargeLeft <= 0f)
            {
                State = 0;
                AttackCd = (Boss == BossKind.AshGolem ? 1.15f : .85f) - Phase * .1f + _bossRecoveryBonus;
                _bossRecoveryBonus = 0f;
            }
            return;
        }

        // Между атаками босс занимает дистанцию, но не преследует во время замаха.
        if (dist > (Boss == BossKind.AshGolem ? 90f : 145f))
            Vel = GameMath.Normalized(toPlayer) * (Speed + Phase * 7f);
        if (AttackCd > 0f) return;
        State = 1;
        _bossClock = 0f;
        _bossActions.Clear();
        BossAttackCount++;
        int pick = game.Rng.Next(0, 4);
        if (pick == _lastBossPattern) pick = (pick + 1 + game.Rng.Next(0, 3)) % 4;
        if (Boss == BossKind.AshGolem && dist > 190f - Phase * 25f && _lastBossPattern != 3) pick = 3;
        if (Boss == BossKind.RotKing && pick == 1 && game.Enemies.Count(e => !e.Dead && e.SummonerId == Id) >= 3)
            pick = _lastBossPattern == 0 ? 2 : 0;
        BossPattern = _lastBossPattern = pick;
        PatternIndex++;
        StateTimer = 2.8f;
        Vel = Vector2.Zero;
        TelegraphAngle = GameMath.AngleOf(toPlayer);
        game.Effects.Ring(Pos, Radius + 18f, Tint, .8f, 2f);
        switch (Boss)
        {
            case BossKind.RotKing: PlanRotKing(game, pick); break;
            case BossKind.AshGolem: PlanAshGolem(game, pick); break;
            default: PlanWarden(game, pick); break;
        }
    }

    private void Later(float delay, Action<GameLogic> fire) => _bossActions.Add((delay, fire));

    private void OpenBossWindow()
    {
        if (State == 0) AttackCd = MathF.Max(AttackCd, 1.4f);
        else _bossRecoveryBonus = 1.2f;
    }

    private void Fan(GameLogic game, float angle, int count, float spread, float speed, float damage, Color color)
    {
        for (int i = 0; i < count; i++)
        {
            float a = angle + (i / (float)Math.Max(1, count - 1) - .5f) * spread;
            SpawnBolt(game, GameMath.FromAngle(a) * speed, damage, color);
        }
    }

    private void PlanWarden(GameLogic game, int pattern)
    {
        Color light = Elements.Color(Element.Light);
        Vector2 origin = Pos;
        float aim = TelegraphAngle;
        switch (pattern)
        {
            case 0: // Последовательные веера. Направление зафиксировано перед первым выстрелом.
                for (int wave = 0; wave < 2 + (int)Phase; wave++)
                {
                    float a = aim + (wave % 2 == 0 ? -.14f : .14f);
                    Later(.8f + wave * .34f, g => Fan(g, a, 5, .95f, 120f + Phase * 12f, 12f, light));
                }
                break;
            case 1: // Луч проходит по секторам, игрок может перейти за уже прошедший.
                for (int sweep = 0; sweep < 3 + (int)Phase; sweep++)
                    game.Effects.LineTelegraph(origin, GameMath.FromAngle(aim - .65f + sweep * .32f),
                        300f, 16f, .8f + sweep * .3f, light, 18f, 140f);
                StateTimer = 3.2f;
                break;
            case 2: // Крест смещается относительно цели; все полосы видны заранее.
                Vector2 target = game.Player.Pos;
                for (int i = 0; i < (Phase >= 2f ? 3 : 2); i++)
                {
                    Vector2 dir = GameMath.FromAngle(aim + i * MathF.PI * .5f);
                    game.Effects.LineTelegraph(target - dir * 155f, dir, 310f, 18f,
                        .9f + i * .45f, light, 16f, 120f);
                }
                break;
            default: // Кольцо с явным проходом в направлении, перпендикулярном прицелу.
                float gap = aim + MathF.PI * .5f;
                for (int wave = 0; wave < 2; wave++)
                {
                    float offset = wave * .1f;
                    Later(.85f + wave * .55f, g =>
                    {
                        for (int i = 0; i < 18; i++)
                        {
                            float a = gap + offset + i * MathF.Tau / 18f;
                            if (MathF.Abs(MathF.Atan2(MathF.Sin(a - gap), MathF.Cos(a - gap))) < .42f) continue;
                            SpawnBolt(g, GameMath.FromAngle(a) * 105f, 12f, light);
                        }
                    });
                }
                break;
        }
    }

    private void PlanRotKing(GameLogic game, int pattern)
    {
        Color bone = GameMath.Rgb(214, 208, 182), rot = GameMath.Rgb(150, 200, 130);
        Vector2 target = game.Player.Pos;
        switch (pattern)
        {
            case 0: // Волны шипов расходятся от босса, с промежутками между лучами.
                float angle = TelegraphAngle;
                for (int spoke = -1; spoke <= 1; spoke++)
                for (int step = 0; step < 4; step++)
                {
                    Vector2 at = Pos + GameMath.FromAngle(angle + spoke * .65f) * (40f + step * 30f);
                    game.Effects.Telegraph(at, 13f, .8f + step * .2f, bone, 14f, 70f);
                }
                break;
            case 1: // Ограниченная стража: убийство освобождает арену, новый призыв не бесконечен.
                int alive = game.Enemies.Count(e => !e.Dead && e.SummonerId == Id);
                int count = Math.Min(3 - alive, 2 + (int)Phase);
                foreach (Vector2 spot in game.Level.RandomFloorPoints(game.Rng, Math.Max(0, count), Pos, 64f))
                {
                    if (Vector2.Distance(spot, target) < 60f) continue;
                    game.Effects.Ring(spot, 20f, rot, 1f, 2f);
                    Later(.95f, g =>
                    {
                        EnemyLogic add = Create(EnemyKind.Knight, spot, g.Depth, g.Rng);
                        add.SummonerId = Id;
                        add.Tint = rot;
                        add.SpawnTimer = .45f;
                        add.MaxHp = add.Hp *= .65f;
                        g.Enemies.Add(add);
                    });
                }
                StateTimer = 3.5f; // Призыв оставляет длинное окно для атаки Короля.
                break;
            case 2: // Серия ловит направление отхода, но не читает новый ввод.
                for (int wave = 0; wave < 3; wave++)
                {
                    float a = TelegraphAngle + (wave - 1) * .3f;
                    Later(.85f + wave * .4f, g => Fan(g, a, 5, .7f, 120f, 12f, bone));
                }
                StateTimer = 3.2f;
                break;
            default:
                int zones = Phase >= 2f ? 4 : 3;
                for (int zone = 0; zone < zones; zone++)
                {
                    // Сначала предупреждение, затем замедление только при попадании.
                    Vector2 at = target + GameMath.FromAngle(TelegraphAngle + MathF.PI * .5f) * ((zone - (zones - 1) * .5f) * 43f);
                    game.Effects.Telegraph(at, 25f, .9f + zone * .3f, rot, 14f, 70f,
                        slow: .45f, slowDuration: 1.6f);
                }
                if (Phase > 0f)
                {
                    Vector2 destination = game.Level.RandomFloorPoints(game.Rng, 6, target, 95f)
                        .FirstOrDefault(p => !game.Level.OverlapsSolid(p.X, p.Y, Radius));
                    if (destination != Vector2.Zero)
                    {
                        game.Effects.Ring(destination, 30f, rot, 1.9f, 3f);
                        Later(1.85f, _ => { Pos = destination; Vel = Vector2.Zero; });
                        StateTimer = 3.3f;
                    }
                }
                break;
        }
    }

    private void PlanAshGolem(GameLogic game, int pattern)
    {
        Color lava = GameMath.Rgb(255, 140, 60);
        Vector2 origin = Pos, dir = GameMath.FromAngle(TelegraphAngle);
        switch (pattern)
        {
            case 0: // Два узких удара и тяжёлый завершающий. Все направления зафиксированы.
                int hits = Phase >= 2f ? 4 : 3;
                for (int hit = 0; hit < hits; hit++)
                    game.Effects.LineTelegraph(origin, GameMath.Rotate(dir, hit == 0 ? -.22f : hit == 1 ? .22f : 0f),
                        hit >= 2 ? 210f : 155f, hit >= 2 ? 40f : 22f,
                        .85f + hit * .45f, lava, hit == 2 ? 25f : 17f, 180f);
                StateTimer = Phase >= 2f ? 4.1f : 3.8f;
                break;
            case 1: // Лава появляется после предупреждения и не перекрывает всю арену.
                Vector2 target = game.Player.Pos;
                Vector2 side = new(-dir.Y, dir.X);
                for (int pool = -1; pool <= 1; pool++)
                {
                    Vector2 at = target + side * (pool * 58f);
                    if (game.Level.SolidAt(at)) continue;
                    game.Effects.Telegraph(at, 23f, 1f + Math.Abs(pool) * .15f, lava, 12f,
                        fieldDuration: 3.4f, fieldDps: 16f);
                }
                StateTimer = 3f;
                break;
            case 2: // Фронт трещин с проходом по обе стороны, вместо мгновенного урона рядом.
                for (int step = 0; step < 5; step++)
                {
                    Vector2 at = origin + dir * (45f + step * 37f);
                    game.Effects.Telegraph(at, 27f, .85f + step * .18f, lava, 20f, 150f);
                }
                StateTimer = 3.6f;
                break;
            default: // Рывок можно заманить в стену: удар оглушает самого Голема.
                game.Effects.LineTelegraph(origin, dir, 260f, Radius * 2f, .95f, lava, 0f);
                Later(.95f, _ => { _bossChargeLeft = .8f; _bossChargeVelocity = dir * 285f; Vel = _bossChargeVelocity; });
                StateTimer = 3.6f;
                break;
        }
    }
}
