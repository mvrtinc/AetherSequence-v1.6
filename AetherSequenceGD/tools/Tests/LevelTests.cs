using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.World;
using Vector2 = System.Numerics.Vector2;

namespace AetherSequence.Tests;

/// <summary>
/// Генератор уровней и коллизии.
///
/// Генератор перенесён дословно, поэтому проверяется не "работает ли",
/// а "тот ли самый результат": размеры, связность комнат, отсутствие
/// выхода за края и то, что по уровню можно ходить. Именно эти свойства
/// ломаются первыми, когда в порт заезжает правка.
/// </summary>
internal static class LevelTests
{
    public static void Run()
    {
        Check.Group("level: пустой уровень");

        Level empty = Level.Create(10, 8);
        Check.That("создаётся с заданным размером", empty.W == 10 && empty.H == 8);
      Check.That("изначально всё - стены",
            empty.Tiles.All(t => t == Tile.Wall));

   Check.Group("level: обычная глубина");

        Level lvl = Level.Generate(new Rng(777u), 1);
        Check.That("глубина проставлена", lvl.Depth == 1);
        Check.That("тема выбрана по глубине", lvl.Theme == LevelTheme.Crystal);
        Check.That("это не боссовый этаж", !lvl.IsBoss);
        Check.That("разумный размер", lvl.W >= 40 && lvl.H >= 24, $"{lvl.W}x{lvl.H}");
      Check.That("есть комнаты", lvl.Rooms.Count > 0, $"{lvl.Rooms.Count}");

        Check.That("выход внутри уровня",
        lvl.ExitPos.X > 0 && lvl.ExitPos.Y > 0
  && lvl.ExitPos.X < lvl.PixelSize.X && lvl.ExitPos.Y < lvl.PixelSize.Y,
    $"{lvl.ExitPos}");

        Check.That("точка спавна не в стене", !lvl.SolidAt(lvl.Spawn));

        Check.Group("level: связность");

        // Спавн и выход должны быть достижимы друг из друга: иначе
        // уровень непроходим и это видно только в игре.
    bool reachable = lvl.LineClear(lvl.Spawn, lvl.ExitPos) || HasFloorPath(lvl, lvl.Spawn, lvl.ExitPos);
        Check.That("от спавна до выхода есть путь", reachable);

        int floorCount = lvl.Tiles.Count(t => t == Tile.Floor);
        Check.That("есть пол", floorCount > 0, $"{floorCount} тайлов");

        Check.Group("level: границы");

        bool inside = true;
        for (int ty = 0; ty < lvl.H; ty++)
        {
   for (int tx = 0; tx < lvl.W; tx++)
  {
            Tile t = lvl.Tiles[ty * lvl.W + tx];
    if (t != Tile.Wall && t != Tile.Floor && t != Tile.Pillar && t != Tile.Rubble) inside = false;
            }
        }

Check.That("внутри нет неизвестных тайлов", inside);

        bool borderSolid = true;
        for (int x = 0; x < lvl.W; x++)
        {
            if (lvl.Tiles[x] != Tile.Wall) borderSolid = false;
    if (lvl.Tiles[(lvl.H - 1) * lvl.W + x] != Tile.Wall) borderSolid = false;
    }

        for (int y = 0; y < lvl.H; y++)
{
if (lvl.Tiles[y * lvl.W] != Tile.Wall) borderSolid = false;
            if (lvl.Tiles[y * lvl.W + lvl.W - 1] != Tile.Wall) borderSolid = false;
   }

        Check.That("по периметру сплошная стена", borderSolid);

    Check.Group("level: коллизия");

        Check.That("за стеной - твёрдо", lvl.SolidAt(new Vector2(0f, 0f)));
    Check.That("в центре комнаты - проходимо",
    !lvl.SolidAt(lvl.Rooms.Count > 0 ? lvl.Rooms[0].CenterPx : lvl.Spawn));

        // Move не должен уводить игрока в стену.
        Vector2 from = lvl.Rooms.Count > 0 ? lvl.Rooms[0].CenterPx : lvl.Spawn;
        Vector2 pushed = lvl.Move(from, new Vector2(1000f, 0f), 6f);
     Check.That("Move не пускает в стену", !lvl.OverlapsSolid(pushed.X, pushed.Y, 6f),
   $"{from} -> {pushed}");

    Check.That("TileAt за пределами сетки считается стеной",
     lvl.TileAt(-1, -1) == Tile.Wall && lvl.TileAt(9999, 9999) == Tile.Wall);

  Check.Group("level: повторяемость");

        Level again = Level.Generate(new Rng(777u), 1);
        bool identical = again.W == lvl.W && again.H == lvl.H && again.Spawn == lvl.Spawn;
     if (identical)
    {
for (int i = 0; i < lvl.Tiles.Length; i++)
   {
    if (again.Tiles[i] != lvl.Tiles[i])
       {
            identical = false;
            break;
   }
    }
        }

        Check.That("одинаковый сид даёт одинаковый уровень", identical);

        Check.Group("level: боссовый этаж");

        Level boss = Level.Generate(new Rng(999u), 5);
        Check.That("пятая глубина - арена", boss.IsBoss);
   Check.That("Страж остаётся в первом регионе на пятой глубине", boss.Theme == LevelTheme.Crystal);
      Check.That("на арене есть точка спавна", !boss.SolidAt(boss.Spawn));

        Check.Group("level: пещера для дуэли");

        Level duel = Level.GenerateDuelCave(new Rng(4242u), 1);
        Check.That("размер пещеры 80x46", duel.W == 80 && duel.H == 46, $"{duel.W}x{duel.H}");
        Check.That("две точки спавна разведены",
       Vector2.Distance(duel.Spawn, duel.Spawn2) > 600f,
            $"{Vector2.Distance(duel.Spawn, duel.Spawn2):F0}px");
        Check.That("обе точки спавна проходимы",
    !duel.SolidAt(duel.Spawn) && !duel.SolidAt(duel.Spawn2));
  }

    /// <summary>
    /// Грубый обход в ширину по полу. LineClear видит только прямой луч,
    /// а коридор между комнатами почти всегда изогнут - поэтому для
    /// проверки достижимости нужен обход, а не луч.
    /// </summary>
    private static bool HasFloorPath(Level lvl, Vector2 from, Vector2 to)
    {
        int w = lvl.W;
        int h = lvl.H;

        int fx = (int)(from.X / Level.TileSize);
        int fy = (int)(from.Y / Level.TileSize);
        int tx = (int)(to.X / Level.TileSize);
        int ty = (int)(to.Y / Level.TileSize);

        bool[] seen = new bool[w * h];
Queue<(int x, int y)> queue = new();
        queue.Enqueue((fx, fy));
        seen[fy * w + fx] = true;

        while (queue.Count > 0)
        {
     (int x, int y) = queue.Dequeue();
            if (x == tx && y == ty) return true;

     foreach ((int dx, int dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
    {
        int nx = x + dx;
        int ny = y + dy;
     if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
       int idx = ny * w + nx;
       if (seen[idx]) continue;
        if (lvl.Tiles[idx] == Tile.Wall || lvl.Tiles[idx] == Tile.Pillar) continue;
          seen[idx] = true;
        queue.Enqueue((nx, ny));
    }
        }

  return false;
    }
}
