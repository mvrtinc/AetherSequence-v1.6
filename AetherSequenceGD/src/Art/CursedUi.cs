using Godot;

namespace AetherSequence.Art;

/// <summary>Shared bronze/slate skin. Cached resources; all text and values stay live.</summary>
internal static class CursedUi
{
    private static readonly Dictionary<string, ImageTexture?> Textures = new(StringComparer.Ordinal);
    public static readonly Color Gold = new(.85f, .66f, .34f);
    public static readonly Color Paper = new(.91f, .88f, .77f);
    public static readonly Color Muted = new(.53f, .57f, .57f);

    public static ImageTexture? Texture(string name)
    {
        if (!Textures.TryGetValue(name, out var texture))
            Textures[name] = texture = Assets.TryLoadUi(name + ".png");
        return texture;
    }

    public static bool Image(CanvasItem item, Rect2 rect, string name, Color? tint = null)
    {
        var tex = Texture(name);
        if (tex is null || rect.Size.X <= 0 || rect.Size.Y <= 0) return false;
        item.DrawTextureRect(tex, rect, false, tint ?? Colors.White);
        return true;
    }

    public static void Frame(CanvasItem item, Rect2 rect, string name = "panel", float edge = 9)
    {
        if (rect.Size.X <= 0 || rect.Size.Y <= 0) return;
        var tex = Texture("cursed/" + name);
        if (tex is null)
        {
            item.DrawRect(rect, new Color(.04f, .05f, .065f, .96f));
            item.DrawRect(rect, Gold, false, 1);
            return;
        }
        float source = MathF.Min(tex.GetWidth(), tex.GetHeight()) * .23f;
        float corner = MathF.Min(edge, MathF.Min(rect.Size.X, rect.Size.Y) * .5f);
        for (int y = 0; y < 3; y++)
        for (int x = 0; x < 3; x++)
        {
            float dx = x == 0 ? 0 : x == 1 ? corner : rect.Size.X - corner;
            float dy = y == 0 ? 0 : y == 1 ? corner : rect.Size.Y - corner;
            float dw = x == 1 ? rect.Size.X - corner * 2 : corner;
            float dh = y == 1 ? rect.Size.Y - corner * 2 : corner;
            if (dw <= 0 || dh <= 0) continue;
            float sx = x == 0 ? 0 : x == 1 ? source : tex.GetWidth() - source;
            float sy = y == 0 ? 0 : y == 1 ? source : tex.GetHeight() - source;
            float sw = x == 1 ? tex.GetWidth() - source * 2 : source;
            float sh = y == 1 ? tex.GetHeight() - source * 2 : source;
            item.DrawTextureRectRegion(tex, new Rect2(rect.Position + new Vector2(dx, dy), new Vector2(dw, dh)), new Rect2(sx, sy, sw, sh));
        }
    }

    public static void Bar(CanvasItem item, Rect2 rect, float ratio, string name)
    {
        var tex = Texture("cursed/" + name);
        Frame(item, rect.Grow(2), "slot", 4);
        if (tex is null) return;
        ratio = Math.Clamp(ratio, 0, 1);
        if (ratio <= 0) return;
        Rect2 channel = rect.Grow(-2);
        if (channel.Size.X <= 0 || channel.Size.Y <= 0) channel = rect;
        item.DrawTextureRectRegion(tex, new Rect2(channel.Position, new Vector2(channel.Size.X * ratio, channel.Size.Y)),
            new Rect2(tex.GetWidth() * .26f, tex.GetHeight() * .39f, tex.GetWidth() * .42f * ratio, tex.GetHeight() * .22f));
    }
}
