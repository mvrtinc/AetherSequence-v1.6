using System.Numerics;
using AetherSequence.Core;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Печать планировок этажей в консоль.
///
/// Запуск:
///   dotnet run --project tools/Tests -- --dump [сколько] [глубина]
///   dotnet run --project tools/Tests -- --dump-broken [глубина]
///
/// Зачем это проверке: судить о раскладке по числам нельзя. Восемь
/// комнат в сетке и десять комнат, разложенных произвольно, дают
/// близкие числа комнат и связей - разница видна только глазами. А
/// сломанный этаж тем более не отличить от целого, не попробовав по
/// нему пройти.
///
/// Печать идёт в консоль, а не в файл и не в игру: это инструмент
/// разработчика, в забег он не попадает и ничего не стоит, когда его
/// не зовут.
/// </summary>
internal static class LayoutDump
{
    public static bool Run(string[] args)
    {
        if (args.Length == 0) return false;

        int depth = args.Length > 2 ? int.Parse(args[2]) : 1;

        if (args[0] == "--dump-broken")
        {
            FindBroken(args.Length > 1 ? int.Parse(args[1]) : 1);
            return true;
        }

        if (args[0] != "--dump") return false;

        int count = args.Length > 1 ? int.Parse(args[1]) : 4;

        for (int i = 0; i < count; i++)
        {
            uint seed = (uint)(1000 + i * 7919);
            Print(Level.Generate(new Rng(seed), depth), seed, depth);
            Console.WriteLine();
        }

        return true;
    }

    /// <summary>Ищет первый этаж с недостижимой комнатой и печатает его.</summary>
    private static void FindBroken(int depth)
    {
        for (uint s = 0; s < 4000; s++)
        {
            uint seed = 20260101u + s;
            Level lvl = Level.Generate(new Rng(seed), depth);
            if (lvl.IsBoss || lvl.Rooms.Count == 0) continue;

            bool[] seen = Flood(lvl, lvl.Spawn);
            List<int> lost = new();

            for (int i = 0; i < lvl.Rooms.Count; i++)
            {
                if (!Reachable(lvl, seen, lvl.Rooms[i].CenterPx)) lost.Add(i);
            }

if (lost.Count == 0) continue;

     Console.WriteLine($"!!! сид {seed}, глубина {depth}: " +
      $"недостижимы комнаты {string.Join(", ", lost)}");

     // По каждому ребру: соединило ли оно комнаты на самом деле. Без
            // этого видно только «где-то порвалось», а не где именно.
            foreach ((int a, int b) in lvl.Links)
            {
         bool joined = Reachable(lvl, seen, lvl.Rooms[a].CenterPx)
                  && Reachable(lvl, seen, lvl.Rooms[b].CenterPx);

    Console.WriteLine($"    ребро {a,2}-{b,-2} " +
  $"({lvl.Rooms[a].Kind} -> {lvl.Rooms[b].Kind}) " +
       (joined ? "соединено" : "РАЗРВАНО"));
            }

  Print(lvl, seed, depth, lost);
 return;
        }

        Console.WriteLine("сломанных этажей не нашлось");
    }

    private static void Print(Level lvl, uint seed, int depth, List<int>? lost = null)
    {
        int forks = 0;
        int leaves = 0;

        for (int i = 0; i < lvl.Rooms.Count; i++)
        {
            int deg = lvl.Neighbours(i).Count;
            if (deg >= 3) forks++;
            if (deg == 1) leaves++;
        }

        Console.WriteLine($"=== глубина {depth}, сид {seed}, " +
            $"{lvl.W}x{lvl.H} тайлов, комнат {lvl.Rooms.Count} ===");
        Console.WriteLine($"коридоров {lvl.Links.Count} " +
            $"(диагональных {lvl.DiagonalCorridors}), " +
            $"развилок {forks}, тупиков {leaves}");
        Console.WriteLine("  комнаты: " + string.Join("  ", Kinds(lvl)));
        Console.WriteLine();

        // Рисуем в две колонки: ширина карты доходит до 120 тайлов, а в
        // одну колонку каждая строка переносилась бы вдвое.
        int half = lvl.W / 2 + 1;

        for (int y = 0; y < lvl.H; y++)
        {
            string left = Row(lvl, y, 0, half, lost);
            string right = Row(lvl, y, half, lvl.W, lost);
            Console.WriteLine(left + "  " + right);
        }
    }

    private static string Row(Level lvl, int y, int x0, int x1, List<int>? lost)
    {
        System.Text.StringBuilder sb = new();
        for (int x = x0; x < x1; x++) sb.Append(Cell(lvl, x, y, lost));
        return sb.ToString();
    }

    private static string[] Kinds(Level lvl)
    {
        string[] names =
        {
            "обычн", "старт", "выход", "ниша", "клад", "арена", "зал", "испыт",
        };
        int[] counts = new int[names.Length];

        foreach (RoomRect r in lvl.Rooms) counts[(int)r.Kind]++;

        List<string> parts = new();
        for (int i = 0; i < names.Length; i++)
        {
            if (counts[i] > 0) parts.Add($"{names[i]}={counts[i]}");
        }

        return parts.ToArray();
    }

    private static char Cell(Level lvl, int x, int y, List<int>? lost)
    {
        Tile t = lvl.TileAt(x, y);
        if (t == Tile.Wall) return ' ';
        if (t == Tile.Pillar) return 'O';
        if (t == Tile.Rubble) return ':';

        int room = lvl.RoomAt(x, y);
        if (room < 0) return '-';

        if (lost is not null && lost.Contains(room)) return 'X';

        return lvl.Rooms[room].Kind switch
        {
            RoomKind.Start => 'S',
            RoomKind.Exit => 'E',
            RoomKind.Nook => 'n',
            RoomKind.Cache => 'c',
            RoomKind.Arena => 'A',
            RoomKind.CrystalShrine => 'K',
            RoomKind.Trial => 'T',
            _ => '.',
        };
    }

    private static bool Reachable(Level lvl, bool[] seen, Vector2 at)
    {
        int cx = (int)(at.X / Level.TileSize);
        int cy = (int)(at.Y / Level.TileSize);

        if (cx < 0 || cy < 0 || cx >= lvl.W || cy >= lvl.H) return false;

        return seen[cy * lvl.W + cx];
    }

    private static bool[] Flood(Level lvl, Vector2 from)
    {
        bool[] seen = new bool[lvl.W * lvl.H];
        int sx = (int)(from.X / Level.TileSize);
        int sy = (int)(from.Y / Level.TileSize);

        if (sx < 0 || sy < 0 || sx >= lvl.W || sy >= lvl.H) return seen;

        Queue<int> queue = new();
        int start = sy * lvl.W + sx;
        seen[start] = true;
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            int idx = queue.Dequeue();
            int cx = idx % lvl.W;
            int cy = idx / lvl.W;

            if (cx > 0) Visit(lvl, seen, queue, idx - 1);
            if (cx < lvl.W - 1) Visit(lvl, seen, queue, idx + 1);
            if (cy > 0) Visit(lvl, seen, queue, idx - lvl.W);
            if (cy < lvl.H - 1) Visit(lvl, seen, queue, idx + lvl.W);
        }

        return seen;
    }

    private static void Visit(Level lvl, bool[] seen, Queue<int> queue, int idx)
    {
        if (seen[idx]) return;
        if (lvl.Solid(idx % lvl.W, idx / lvl.W)) return;

        seen[idx] = true;
        queue.Enqueue(idx);
    }
}