using AetherSequence.Core;
using AetherSequence.Entities;
using Godot;

namespace AetherSequence.Art;

/// <summary>Игровые клипы выбранного стиля. Опоры запечены импортёром одинаково для всех поз.</summary>
internal static class CursedArt
{
    private static readonly Dictionary<string, ImageTexture?[]> Clips = new(StringComparer.Ordinal);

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
            return 4 + (int)(p.AnimTime * 24f) % 4;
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
