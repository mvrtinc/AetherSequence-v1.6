using Godot;
using AetherSequence.World;

namespace AetherSequence.Art;

/// <summary>Static terrain bake; cosmetic hashes never consume simulation RNG.</summary>
internal static class RegionalTerrain
{
    public static string RegionId(LevelTheme theme) => theme switch
    {
        LevelTheme.Crystal => "seal", LevelTheme.Bone => "crypt", LevelTheme.Ash => "forge", _ => "",
    };

    public static ImageTexture? Build(Level level, int scale)
    {
        if (Assets.ProceduralOnly || RegionId(level.Theme) is not { Length: > 0 } region) return null;
        var images = new List<Image>();
        Image? Load(string path)
        {
            Image? image = Assets.TryLoadTile("cursed16/regions/" + path + ".png")?.GetImage();
            if (image is not null) images.Add(image);
            return image;
        }
        try
        {
            Image?[] floors = Enumerable.Range(0, 4).Select(i => Load(region + "/floor_" + i)).ToArray();
            Image? face = Load(region + "/wall_face"), top = Load(region + "/wall_top"), pillar = Load(region + "/pillar");
            DepthVisualProfile profile = DepthVisualProfiles.ForDepth(level.Depth);
            Image? landmark = Load("landmarks/" + profile.Id);
            if (floors.Any(f => f is null || f.GetSize() != new Vector2I(32, 32))
                || face?.GetSize() != new Vector2I(32, 16) || top?.GetSize() != new Vector2I(32, 32)
                || pillar?.GetSize() != new Vector2I(16, 16) || landmark?.GetSize() != new Vector2I(64, 64)) return null;

            int ts = Level.TileSize, pad = Level.BorderPixels;
            using Image image = Image.CreateEmpty(level.W * ts + pad * 2, level.H * ts + pad * 2, false, Image.Format.Rgba8);
            Color deep = level.Theme switch
            {
                LevelTheme.Bone => new Color(.035f, .025f, .04f),
                LevelTheme.Ash => new Color(.035f, .03f, .028f),
                _ => new Color(.025f, .03f, .04f),
            };
            image.Fill(deep);
            for (int y = 0; y < level.H; y++)
            for (int x = 0; x < level.W; x++)
            {
                int px = pad + x * ts, py = pad + y * ts;
                uint hash = Hash(x / 2, y / 2, profile.Depth);
                int variant = hash % (uint)profile.DetailStride == 0 ? profile.FloorVariant : (int)(hash & 1);
                var cell = new Rect2I((x & 1) * ts, (y & 1) * ts, ts, ts);
                Tile tile = level.TileAt(x, y);
                if (tile == Tile.Wall)
                {
                    bool interior = level.Solid(x - 1, y) && level.Solid(x + 1, y)
                        && level.Solid(x, y - 1) && level.Solid(x, y + 1);
                    if (interior) { image.FillRect(new Rect2I(px, py, ts, ts), deep); continue; }
                    bool southFace = !level.Solid(x, y + 1);
                    image.BlitRect(southFace ? face! : top!, southFace ? new Rect2I((x & 1) * ts, 0, ts, ts) : cell, new Vector2I(px, py));
                }
                else
                {
                    int baseVariant = (int)(hash & 1);
                    image.BlitRect(floors[baseVariant]!, cell, new Vector2I(px, py));
                    if (variant != baseVariant)
                    {
                        for (int iy = 0; iy < ts; iy++)
                        for (int ix = 0; ix < ts; ix++)
                            image.SetPixel(px + ix, py + iy, image.GetPixel(px + ix, py + iy)
                                .Lerp(floors[variant]!.GetPixel(cell.Position.X + ix, cell.Position.Y + iy), profile.DetailOpacity));
                    }
                    if (tile == Tile.Pillar) image.BlendRect(pillar!, new Rect2I(0, 0, ts, ts), new Vector2I(px, py));
                }
            }
            // Flat motifs mark a room, never imply an obstacle or a damage zone.
            foreach (RoomRect room in level.Rooms)
            {
                if (room.W < 5 || room.H < 5) continue;
                int size = level.IsBoss ? 128 : 64;
                int cx = (room.X * 2 + room.W) * ts / 2, cy = (room.Y * 2 + room.H) * ts / 2;
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int wx = cx - size / 2 + x, wy = cy - size / 2 + y;
                    // Walls, pillars, fog and lighting keep their existing meaning.
                    if (level.TileAt(wx / ts, wy / ts) != Tile.Floor) continue;
                    int edge = Math.Min(Math.Min(x, y), Math.Min(size - 1 - x, size - 1 - y));
                    float alpha = Math.Clamp(edge / (size * .12f), 0f, 1f) * (level.IsBoss ? .82f : .76f);
                    Color c = landmark!.GetPixel(x * 64 / size, y * 64 / size);
                    int dx = wx + pad, dy = wy + pad;
                    image.SetPixel(dx, dy, image.GetPixel(dx, dy).Lerp(c, alpha));
                }
            }
            if (scale != 1) image.Resize(image.GetWidth() * scale, image.GetHeight() * scale, Image.Interpolation.Nearest);
            return ImageTexture.CreateFromImage(image);
        }
        finally { foreach (Image image in images) image.Dispose(); }
    }

    private static uint Hash(int x, int y, int depth)
    {
        unchecked
        {
            uint value = (uint)x * 374761393u + (uint)y * 668265263u + (uint)depth * 2246822519u;
            value = (value ^ (value >> 13)) * 1274126177u;
            return value ^ (value >> 16);
        }
    }
}
