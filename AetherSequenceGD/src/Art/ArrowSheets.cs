using AetherSequence.Combat;
using Godot;

namespace AetherSequence.Art;

internal static class ArrowSheets
{
    private static readonly Dictionary<string, ImageTexture?[]> Clips = new(StringComparer.Ordinal);

    public static ImageTexture? Frame(Element element, string kind, int frame)
    {
        if (Assets.ProceduralOnly || element == Element.Neutral) return null;
        string key = kind + "-" + Elements.FileTag(element);
        if (!Clips.TryGetValue(key, out var frames))
        {
            frames = Enumerable.Range(0, 4).Select(i => Assets.TryLoadFx($"cursed16/arrows/{key}-{i}.png")).ToArray();
            if (frames.Any(f => f is null)) Array.Fill(frames, null);
            Clips[key] = frames;
        }
        return frames[Math.Clamp(frame, 0, 3)];
    }

    public static Vector2 Shape(ArrowForm form) => form switch
    {
        ArrowForm.Pierce => new(1.25f, .8f), ArrowForm.Sniper => new(1.4f, .65f),
        ArrowForm.Volley or ArrowForm.Fan => new(.8f, .8f), ArrowForm.Chain => new(1, 1.15f),
        ArrowForm.Bounce => new(.85f, 1.3f), ArrowForm.Phantom => new(1.15f, .8f), _ => Vector2.One,
    };
}
