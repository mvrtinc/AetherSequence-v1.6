using AetherSequence.Core;
using AetherSequence.Entities;
using Godot;

namespace AetherSequence.Art;

/// <summary>Игровые клипы выбранного стиля. Опоры запечены импортёром одинаково для всех поз.</summary>
internal static class CursedArt
{
    private static readonly Dictionary<string, ImageTexture?[]> Clips = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, ImageTexture?[]> Directions = new(StringComparer.Ordinal);
    private static readonly Dictionary<string, ImageTexture?[]> FullDirections = new(StringComparer.Ordinal);

    public static ImageTexture? FacingFrame(string key, int index, bool echo = false)
    {
        if (Assets.ProceduralOnly) return null;
        string cacheKey = key + (echo ? "_echo" : "");
        if (!FullDirections.TryGetValue(cacheKey, out var frames))
        {
            frames = Enumerable.Range(0, 48).Select(i => Assets.TryLoad($"cursed16/facing/{key}_{i}{(echo ? "_echo" : "")}.png")).ToArray();
            if (frames.Any(f => f is null)) Array.Fill(frames, null);
            FullDirections[cacheKey] = frames;
        }
        return frames[Math.Clamp(index, 0, 47)];
    }

    public static ImageTexture? EnemyFrame(EnemyLogic e, int depth, System.Numerics.Vector2 target, bool echo, out bool flip)
    {
        int pose = EnemyPose(e, depth);
        float angle = e.Kind==EnemyKind.Sentinel && e.State==1 ? e.Angle
            : e.IsBoss && e.State != 0 ? e.TelegraphAngle
            : e.State != 0 && e.Kind is EnemyKind.Knight or EnemyKind.Shade ? e.TelegraphAngle
            : e.Vel.LengthSquared() > 4 ? MathF.Atan2(e.Vel.Y, e.Vel.X)
            : MathF.Atan2(target.Y - e.Pos.Y, target.X - e.Pos.X);
        int direction = VisualTimeline.Direction(angle);
        int index = e.IsBoss ? DirectionalFrames.Actor(direction, pose)
            : DirectionalFrames.Mob((depth - 1) / 5, direction, pose % 4);
        ImageTexture? frame = FacingFrame(EnemyKey(e), index, echo);
        flip = frame is null && e.Flip;
        return frame ?? Frame(EnemyKey(e), pose, echo);
    }

    public static ImageTexture? HeroFrame(PlayerLogic p, float shotElapsed, out bool flip)
    {
        int pose = HeroPose(p, shotElapsed);
        flip = MathF.Cos(p.AimAngle) < 0;
        bool action = pose >= 4;
        bool samuraiDash = p.Class == PlayerClass.Samurai && p.Samurai.State == AetherSequence.Entities.Samurai.SamuraiState.Dashing;
        float angle = samuraiDash ? MathF.Atan2(p.Samurai.DashFacing.Y, p.Samurai.DashFacing.X)
            : p.Dashing && p.Vel.LengthSquared() > 1 ? MathF.Atan2(p.Vel.Y, p.Vel.X)
            : !action && p.Vel.LengthSquared() > 1 ? MathF.Atan2(p.Vel.Y, p.Vel.X) : p.AimAngle;
        flip = MathF.Cos(angle) < 0;
        int direction = VisualTimeline.Direction(angle);
        ImageTexture? complete = FacingFrame(HeroKey(p.Class), DirectionalFrames.Actor(direction, pose));
        if (complete is not null) { flip = false; return complete; }
        // Existing dash/ultimate poses retain their timed, readable silhouettes.
        bool samuraiCut = p.Class == PlayerClass.Samurai && pose >= 8 && direction is 1 or 3;
        bool directional = pose < 4 || (pose < 8 && direction is 1 or 3) || samuraiCut;
        if (!Assets.ProceduralOnly && directional)
        {
            string key = HeroKey(p.Class);
            if (!Directions.TryGetValue(key, out var frames))
            {
                frames = Enumerable.Range(0, 24).Select(i => Assets.TryLoad($"cursed16/directions/{key}_{i}.png")).ToArray();
                if (frames.Any(f => f is null)) Array.Fill(frames, null);
                Directions[key] = frames;
            }
            int index = pose < 4 ? direction * 4 + pose : (direction == 1 ? 16 : 20) + pose - (samuraiCut ? 8 : 4);
            if (frames[index] is { } frame) { flip = false; return frame; }
        }
        return Frame(HeroKey(p.Class), pose);
    }

    public static ImageTexture? Frame(string key, int pose, bool echo = false)
    {
        if (Assets.ProceduralOnly) return null;
        string clip = key + (echo ? "_echo" : "");
        if (!Clips.TryGetValue(clip, out ImageTexture?[]? frames))
        {
            frames = new ImageTexture?[12];
            for (int i = 0; i < frames.Length; i++)
                frames[i] = Assets.TryLoad($"cursed16/{key}_{i}{(echo ? "_echo" : "")}.png");
            // Неполный набор не смешивается со старым силуэтом посреди атаки.
            if (frames.Any(f => f is null)) Array.Fill(frames, null);
            Clips[clip] = frames;
        }
        return frames[Math.Clamp(pose, 0, 11)];
    }

    public static string HeroKey(PlayerClass cls) => cls switch
    {
        PlayerClass.Mage => "mage", PlayerClass.Samurai => "samurai", _ => "archer",
    };

    public static int HeroPose(PlayerLogic p, float shotElapsed)
    {
        if (p.Class == PlayerClass.Samurai && p.Samurai.State == AetherSequence.Entities.Samurai.SamuraiState.Ultimate)
            return 4 + VisualTimeline.Loop(p.AnimTime, 4, 12);
        if (p.Class == PlayerClass.Samurai && p.Samurai.State == AetherSequence.Entities.Samurai.SamuraiState.Dashing)
            return 8 + Math.Clamp((int)(p.Samurai.DashProgress * 4f), 0, 3);
        if (p.Dashing) return 8 + Math.Clamp((int)((1f - p.DashTimer / MoveTuning.DashTime) * 4f), 0, 3);
        if (p.Class == PlayerClass.Mage && p.CastFlash > 0f)
            return p.CastFlash > .45f ? 6 : 7;
        if (p.Class == PlayerClass.Mage && p.Buffer is { RuneCount: > 0 })
            return p.Buffer.RuneCount > 1 ? 5 : 4;
        if (p.Class == PlayerClass.Archer && p.BowHeld > 0f) return p.BowHeld < .35f ? 4 : 5;
        if (p.Class == PlayerClass.Archer && shotElapsed >= 0f && shotElapsed < .18f)
            return shotElapsed < .09f ? 6 : 7;
        return p.Vel.LengthSquared() > 1f ? (int)(p.WalkPhase / (MathF.Tau * 2f) * 4f) % 4 : 0;
    }

    public static string EnemyKey(EnemyLogic e) => e.IsBoss ? e.Boss switch
    {
        BossKind.RotKing => "rotking", BossKind.AshGolem => "golem", _ => "warden",
    } : e.Kind switch
    {
        EnemyKind.Slime => "slime", EnemyKind.MiniSlime => "minislime", EnemyKind.Knight => "knight",
        EnemyKind.Shade => "shade", _ => "sentinel",
    };

    public static int EnemyPose(EnemyLogic e, int depth)
    {
        if (!e.IsBoss)
            return Math.Clamp((depth - 1) / 5, 0, 2) * 4
                + (e.State == 1 ? 2 : e.State == 2 ? 3 : e.Vel.LengthSquared() > 4f ? (int)(e.AnimTime * 8f) % 2 : 0);
        if (e.Stun > 0f) return e.Boss == BossKind.AshGolem ? 11 : 10;
        if (e.State == 0) return e.Vel.LengthSquared() > 4f ? (int)(e.AnimTime * 5f) % 4 : 0;
        float age = e.BossAttackAge;
        if (e.Boss == BossKind.AshGolem)
            return e.BossPattern switch
            {
                0 => age < .85f ? 4 : age < 1.2f ? 5 : age < 1.3f ? 6 : age < 1.65f ? 7 : age < 1.75f ? 8 : age < 2.2f ? 9 : 11,
                1 or 2 => age < .8f ? 8 : 9,
                _ => age < .8f ? 8 : age < 2f ? 10 : 11,
            };
        if (e.Boss == BossKind.RotKing)
            return e.BossPattern switch
            {
                1 => age < .8f ? 6 : age < 1.5f ? 7 : 11,
                3 => age < 1.7f ? 8 : age < 1.9f ? 9 : 10,
                _ => age < .8f ? 4 : age < 1.8f ? 5 : 11,
            };
        return e.BossPattern switch
        {
            1 or 2 => age < .8f ? 6 : age < 2.25f ? 7 : 11,
            0 => age < .8f ? 4 : age < 1.95f ? 5 : 11,
            _ => age < .8f ? 8 : age < 1.9f ? 9 : 11,
        };
    }

    public static Vector2 Anchor(Texture2D texture) => new(-texture.GetWidth() * .5f, -texture.GetHeight() * .75f);

    public static float EnemyHeight(EnemyLogic e) => EnemyKey(e) switch
    {
        "warden" => 82f, "rotking" => 86f, "golem" => 92f, "slime" => 26f,
        "minislime" => 17f, "knight" => 36f, "shade" => 38f, _ => 30f,
    };
}
