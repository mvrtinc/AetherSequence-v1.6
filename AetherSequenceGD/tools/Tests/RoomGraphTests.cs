using System.Numerics;
using AetherSequence.Core;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Свойства свободной раскладки комнат.
///
/// Генератор переписан со жёсткой сетки 4x2 на свободную раскладку с
/// графом. Число комнат и связей выросло, но главное - исчезла сама
/// сетка, и вот это уже не видно ни по каким счётчикам. Поэтому
/// половина проверок здесь не про "не сломалось", а про "этаж
/// действительно перестал быть коробкой".
/// </summary>
internal static class RoomGraphTests
{
    /// <summary>Сидов на прогон. Меньше - проще, больше - надёжнее.</summary>
    private const int Seeds = 120;

    private const uint SeedBase = 20260101u;

    public static void Run()
    {
        Connectivity();
  Roles();
  Geometry();
   NotABox();
        GraphShape();
        DiagonalVisibility();
        DepthGrowth();
CornerWalk();
        Population();
    }

    // --- Заселение.

    /// <summary>
    /// Враги живут в комнатах, тупики пусты, в кладах лежит находка.
    ///
    /// Раньше враги сэмплились по всему полу и появлялись прямо в
    /// коридоре шириной в тайл: их было видно с двух сторон, и обойти в
    /// проходе было нечем. Плюс ниша и клад тогда не существовали как
    /// роли, и к ним нельзя было и предъявить требований.
    /// </summary>
    private static void Population()
    {
        Check.Group("комнаты: заселение");

        int levels = 0;
        int inCorridor = 0;
        int inDeadRoom = 0;
        int cachesWithoutLoot = 0;
        int lootInWrongRoom = 0;
        int nooks = 0;
        int nooksWithEnemies = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            AetherSequence.Simulation.GameLogic sim = new();
            sim.StartRun(SeedBase + s);

            if (sim.Level.IsBoss || sim.Level.Rooms.Count == 0) continue;
            levels++;

            foreach (AetherSequence.Entities.EnemyLogic e in sim.Enemies)
            {
                int room = sim.Level.RoomAt(e.Pos);

                // В коридоре - это минус один: RoomAt вернёт -1, и враг
                // стоит в проходе, где его негде обойти.
                if (room < 0) inCorridor++;

                if (room >= 0)
                {
                    RoomRect r = sim.Level.Rooms[room];
                    if (r.Kind is RoomKind.Nook) { nooks++; nooksWithEnemies++; }
                    if (r.Kind is RoomKind.Cache) inDeadRoom++;
                }
            }

            int caches = 0;
            foreach (RoomRect r in sim.Level.Rooms)
            {
                if (r.Kind == RoomKind.Cache) caches++;
            }

            int loot = 0;
            foreach (AetherSequence.Entities.Pickup pk in sim.Pickups)
            {
      int room = sim.Level.RoomAt(pk.Pos);
                if (room < 0 || sim.Level.Rooms[room].Kind != RoomKind.Cache) lootInWrongRoom++;
                else loot++;
                if (!pk.Permanent) lootInWrongRoom++;
            }

            if (loot < caches) cachesWithoutLoot += caches - loot;
        }

        Check.That($"этажей проверено {levels}", levels > 0);
        Check.That("враги не появляются в коридорах", inCorridor == 0, $"{inCorridor} в проходах");
        Check.That("в нишах и кладах врагов нет", nooksWithEnemies == 0 && inDeadRoom == 0,
     $"{nooksWithEnemies} в нишах, {inDeadRoom} в кладах");
        Check.That("в каждом кладе есть находка", cachesWithoutLoot == 0,
            $"{cachesWithoutLoot} пустых");
        Check.That("находка только в кладах и не исчезает", lootInWrongRoom == 0,
 $"{lootInWrongRoom} лишних");
    }

    // --- Связность.

    /// <summary>
    /// С каждого этажа можно дойти до каждой комнаты.
    ///
    /// Это единственная проверка, без которой этаж непроходим, и
    /// заметить это в игре можно единственным способом - упереться в
    /// стену в глубине карты. Раньше связность была гарантирована
    /// устройством сетки, теперь её приходится проверять.
    /// </summary>
    private static void Connectivity()
    {
        Check.Group("комнаты: связность");

        int checkedLevels = 0;
        int unreachable = 0;
        int missingExit = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), 1);
            if (lvl.IsBoss || lvl.Rooms.Count == 0) continue;
            checkedLevels++;

            bool[] seen = FloodFrom(lvl, lvl.Spawn);
            for (int i = 0; i < lvl.Rooms.Count; i++)
            {
                int cx = (int)(lvl.Rooms[i].CenterPx.X / Level.TileSize);
                int cy = (int)(lvl.Rooms[i].CenterPx.Y / Level.TileSize);

                if (cx < 0 || cy < 0 || cx >= lvl.W || cy >= lvl.H) { unreachable++; continue; }
                if (!seen[cy * lvl.W + cx]) unreachable++;
            }

            if (!lvl.LineClear(lvl.Spawn, lvl.ExitPos)
                && !HasFloorPath(lvl, lvl.Spawn, lvl.ExitPos))
            {
                missingExit++;
            }
        }

        Check.That($"этажей проверено {checkedLevels}", checkedLevels > 0);
        Check.That("каждая комната достижима из спавна", unreachable == 0, $"{unreachable} недостижимых");
        Check.That("до выхода всегда есть путь", missingExit == 0, $"{missingExit} этажей без пути");
    }

    // --- Роли.

    private static void Roles()
    {
        Check.Group("комнаты: роли");

        int badStarts = 0;
        int badExits = 0;
        int startIsExit = 0;
        int beaconRooms = 0;
        int badBeaconRooms = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), 3);
            if (lvl.IsBoss || lvl.Rooms.Count == 0) continue;

            int starts = 0;
            int exits = 0;
            int startRoom = -1;
            int exitRoom = -1;

            for (int i = 0; i < lvl.Rooms.Count; i++)
            {
                if (lvl.Rooms[i].Kind == RoomKind.Start) { starts++; startRoom = i; }
                if (lvl.Rooms[i].Kind == RoomKind.Exit) { exits++; exitRoom = i; }
            }

            if (starts != 1) badStarts++;
            if (exits != 1) badExits++;
            if (startRoom >= 0 && startRoom == exitRoom) startIsExit++;

            // Правило маяка и спавн должны читать одно и то же.
            beaconRooms += lvl.Rooms.Count(r => r.AllowBeacon);
            badBeaconRooms += lvl.Rooms.Count(r => r.AllowBeacon
                && r.Kind is RoomKind.Nook or RoomKind.Arena);
        }

        Check.That("на этаже ровно один старт", badStarts == 0, $"{badStarts} этажей");
        Check.That("на этаже ровно один выход", badExits == 0, $"{badExits} этажей");
        Check.That("старт и выход не одна комната", startIsExit == 0);
        Check.That("маяки не ставятся в ниши и арены", badBeaconRooms == 0);
        Check.That("комнаты под маяки посчитались", beaconRooms > 0, $"{beaconRooms}");
    }

    // --- Геометрия.

    /// <summary>
    /// Комнаты не наезжают друг на друга и проходимы в центре.
    ///
    /// Проверка на пересечение прямоугольников, а не «между ними стена»:
    /// коридор вправе проходить рядом и сквозь промежутки, а вот
    /// налезание прямоугольников ломает RoomAt - и маяк из одной комнаты
    /// начинает открывать соседнюю.
    /// </summary>
    private static void Geometry()
    {
        Check.Group("комнаты: геометрия");

        int overlaps = 0;
        int solidCenters = 0;
        int outside = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), 2);
            if (lvl.IsBoss || lvl.Rooms.Count == 0) continue;

            for (int a = 0; a < lvl.Rooms.Count; a++)
            {
                RoomRect ra = lvl.Rooms[a];
                if (lvl.SolidAt(ra.CenterPx)) solidCenters++;

                if (ra.X < 1 || ra.Y < 1 || ra.Right > lvl.W - 2 || ra.Bottom > lvl.H - 2)
                {
                    outside++;
                }

                for (int b = a + 1; b < lvl.Rooms.Count; b++)
                {
                    RoomRect rb = lvl.Rooms[b];

                    bool ox = ra.X < rb.Right + 1 && ra.Right + 1 > rb.X;
                    bool oy = ra.Y < rb.Bottom + 1 && ra.Bottom + 1 > rb.Y;
                    if (ox && oy) overlaps++;
                }
            }
        }

        Check.That("комнаты не пересекаются", overlaps == 0, $"{overlaps} пар");
        Check.That("центр каждой комнаты проходим", solidCenters == 0, $"{solidCenters} занято");
        Check.That("комнаты внутри карты", outside == 0, $"{outside} вылезло");
    }

    // --- Не коробка.

    /// <summary>
    /// Этаж не выровнен по общей сетке.
    ///
    /// Главный регресс-сторож на возврат к коробке. Проверка грубая и
    /// намеренно такая: сетка была не 4x2, а произвольная по числу
    /// ячеек, поэтому ловится не точная решётка, а общий её признак -
    /// почти все комнаты стоят на нескольких общих вертикалях и
    /// горизонталях.
    /// </summary>
    private static void NotABox()
    {
        Check.Group("комнаты: не коробка");

        int boxed = 0;
        int checkedLevels = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), 4);
            if (lvl.IsBoss || lvl.Rooms.Count < 6) continue;
            checkedLevels++;

            // Сколько разных значений левого края и верха у комнат.
            HashSet<int> lefts = new();
            HashSet<int> tops = new();
            foreach (RoomRect r in lvl.Rooms) { lefts.Add(r.X); tops.Add(r.Y); }

            // При свободной раскладке почти у каждой комнаты своя
            // координата. При сетке уникальных значений не больше, чем
            // ячеек по каждой оси.
            if (lefts.Count <= 4 && tops.Count <= 2) boxed++;
        }

        Check.That($"этажей проверено {checkedLevels}", checkedLevels > 0);
        Check.That("комнаты не стоят в общей сетке", boxed == 0,
            $"{boxed} этажей выглядят как сетка");
    }

    // --- Форма графа.

    /// <summary>
    /// На этаже есть развилки и тупики, а не одна дорожка.
    ///
    /// Развилка - вершина с тремя и более соседями. Её появление не
    /// планировалось: остовное дерево гарантирует связность, но не
    /// ветвление, и ветвление появляется само только если поверх
    /// дерева добавлены кольцевые рёбра.
    /// </summary>
    private static void GraphShape()
    {
        Check.Group("комнаты: форма графа");

        int withFork = 0;
        int withDeadEnd = 0;
        int loops = 0;
        int checkedLevels = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), 4);
            if (lvl.IsBoss || lvl.Rooms.Count == 0) continue;
            checkedLevels++;

            int forks = 0;
            int leaves = 0;
            for (int i = 0; i < lvl.Rooms.Count; i++)
            {
                int deg = lvl.Neighbours(i).Count;
                if (deg >= 3) forks++;
                if (deg == 1) leaves++;
            }

            if (forks >= 1) withFork++;
            if (leaves >= 1) withDeadEnd++;

            // Настоящий цикл в графе: ребро не из остовного дерева.
            // Дерево на n вершинах всегда n-1 рёбер, всё сверх - кольцо.
            if (lvl.Links.Count > lvl.Rooms.Count - 1) loops++;
        }

        Check.That($"этажей проверено {checkedLevels}", checkedLevels > 0);
        Check.That("развилки есть почти на каждом этаже", withFork > checkedLevels * 9 / 10,
            $"{withFork} из {checkedLevels}");
        Check.That("тупики есть", withDeadEnd > checkedLevels / 4, $"{withDeadEnd} из {checkedLevels}");
        Check.That("кольцевые рёбра добавляются", loops > checkedLevels / 4,
            $"{loops} из {checkedLevels}");
    }

    // --- Честность луча.

    /// <summary>
    /// Вдоль диагонального коридора луч проходит насквозь.
    ///
    /// Это проверка на главный риск всей переработки. Луч
    /// <c>LineClear</c> - выборка точек по прямой, и диагональный
    /// коридор шириной в один тайл он проходит по стыку ступенек. Для
    /// стрелка это «враг за стеной», для слепого Самурая - «эхо видит
    /// сквозь стену», то есть поломка основной механики класса. Поэтому
    /// диагонали режутся в два тайла, и здесь мы это проверяем на
    /// настоящих этажах.
    ///
    /// Только диагонали: вдоль Г-образного коридора луч обязан врать,
    /// он пересекает стену по локтю, и это не ошибка.
    /// </summary>
    private static void DiagonalVisibility()
    {
        Check.Group("комнаты: видимость по диагоналям");

        int diagonals = 0;
        int blocked = 0;
        List<string> offenders = new();

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), 1);
            if (lvl.IsBoss) continue;

            foreach ((int a, int b) in lvl.DiagonalLinks)
            {
                diagonals++;
                if (lvl.LineClear(lvl.Rooms[a].CenterPx, lvl.Rooms[b].CenterPx)) continue;

                blocked++;
                if (offenders.Count < 5)
                {
                    offenders.Add($"сид {SeedBase + s}: комнаты {a} и {b}");
                }
            }
        }

        Check.That($"диагоналей проверено {diagonals}", diagonals > Seeds);
        Check.That("вдоль диагонали луч проходит насквозь", blocked == 0,
            $"{blocked} из {diagonals}. {string.Join("; ", offenders)}");
    }

    // --- Рост с глубиной.

    private static void DepthGrowth()
    {
        Check.Group("комнаты: рост с глубиной");

        double shallow = AverageRooms(1);
        double deep = AverageRooms(14);

        Check.That($"на первой глубине в среднем {shallow:F1} комнат", shallow > 0);
        Check.That($"на глубине 14 в среднем {deep:F1} комнат", deep > shallow,
            $"{shallow:F1} -> {deep:F1}");

        // Размер карты тоже обязан расти, иначе на глубине комнаты
        // пришлось бы втискивать в площадь первого этажа.
        int wShallow = AverageWidth(1);
        int wDeep = AverageWidth(14);

        Check.That($"этаж глубже шире {wShallow} -> {wDeep}", wDeep > wShallow);
    }

    private static double AverageRooms(int depth)
    {
        int total = 0;
        int count = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), depth);
            if (lvl.IsBoss) continue;
            total += lvl.Rooms.Count;
            count++;
        }

        return count == 0 ? 0 : (double)total / count;
    }

    private static int AverageWidth(int depth)
    {
        int total = 0;
        int count = 0;

        for (uint s = 0; s < Seeds; s++)
        {
            Level lvl = Level.Generate(new Rng(SeedBase + s), depth);
            if (lvl.IsBoss) continue;
            total += lvl.W;
            count++;
        }

        return count == 0 ? 0 : total / count;
    }

    // --- Движение.

    /// <summary>
    /// Тело проходит Г-образный поворот, а не встаёт в него.
    ///
    /// Движение разделяет оси, и без толчка вдоль стены существо,
    /// идущее по диагонали в угол, блокируется по обеим осям сразу и
    /// застревает. На новых коридорах с поворотами это происходило на
    /// каждом локте, и враг стоял столбом там, где должен был обойти.
    /// </summary>
    private static void CornerWalk()
    {
        Check.Group("комнаты: проход поворота");

        const int w = 40;
        const int h = 40;
        Level lvl = Level.Create(w, h);

        // Г-коридор: вниз по левой колонке, потом направо по нижней.
        for (int y = 6; y <= 30; y++)
        {
            for (int x = 8; x <= 10; x++) SetFloor(lvl, x, y);
        }

        for (int x = 8; x <= 30; x++)
        {
            for (int y = 29; y <= 31; y++) SetFloor(lvl, x, y);
        }

        Vector2 from = new(9f * Level.TileSize + 8f, 7f * Level.TileSize + 8f);
        Vector2 to = new(28f * Level.TileSize + 8f, 30f * Level.TileSize + 8f);

        // Шагаем всё время по направлению на цель: сначала строго вниз,
    // потом строго направо, и в каждый момент строго по диагонали к
        // цели - именно этот вектор и загоняет существо в угол.
        Vector2 pos = from;
        for (int step = 0; step < 400; step++)
        {
            Vector2 dir = pos.Y < 30f * Level.TileSize
                ? new Vector2(0f, 1f)
    : Vector2.Normalize(to - pos);

      pos = lvl.Move(pos, dir * 4f, 5f);
            if (Vector2.Distance(pos, to) < 6f) break;
   }

        Check.That("прошёл поворот", Vector2.Distance(pos, to) < 12f,
            $"до цели осталось {Vector2.Distance(pos, to):F1}, встал в <{pos.X:F0}, {pos.Y:F0}>");

  Check.That("не в стене на повороте", !lvl.OverlapsSolid(pos.X, pos.Y, 5f));

// И стены по-прежнему держат: толчок не должен стать лазейкой.
        // Проверяется именно "не оказался в стене", а не "сдвинулся":
        // толчок вдоль стены - это и есть его назначение, и тело,
        // упёршееся в стену, обязано по ней сползти, а не стоять.
        Vector2 pushed = lvl.Move(from, new Vector2(-40f, 0f), 5f);
        Check.That("толчок не пускает сквозь стену",
            !lvl.OverlapsSolid(pushed.X, pushed.Y, 5f),
            $"ушёл в <{pushed.X:F0}, {pushed.Y:F0}>");

        // А в пустоту по-прежнему пропускает: если бы толчок срабатывал
        // всегда, тело не двигалось бы вовсе.
        Vector2 open = lvl.Move(to, new Vector2(-40f, 0f), 5f);
    Check.That("толчок не мешает движению в свободную сторону",
            Vector2.Distance(open, to) > 1f,
            $"сдвиг {Vector2.Distance(open, to):F1}");
    }

    private static void SetFloor(Level lvl, int x, int y)
    {
      if (x < 1 || y < 1 || x >= lvl.W - 1 || y >= lvl.H - 1) return;
        lvl.Tiles[y * lvl.W + x] = Tile.Floor;
    }

    // --- Обход по полу.

    /// <summary>
    /// Заливка достижимого от точки. Ровно тот обход, которым пользуется
    /// сам генератор в ремонтном проходе, но на выборке игрока.
    /// </summary>
    private static bool[] FloodFrom(Level lvl, Vector2 from)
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

            if (cx > 0) Step(lvl, seen, queue, idx - 1);
            if (cx < lvl.W - 1) Step(lvl, seen, queue, idx + 1);
            if (cy > 0) Step(lvl, seen, queue, idx - lvl.W);
            if (cy < lvl.H - 1) Step(lvl, seen, queue, idx + lvl.W);
        }

        return seen;
    }

    private static void Step(Level lvl, bool[] seen, Queue<int> queue, int idx)
    {
        if (seen[idx]) return;
        if (lvl.Solid(idx % lvl.W, idx / lvl.W)) return;

        seen[idx] = true;
        queue.Enqueue(idx);
    }

    private static bool HasFloorPath(Level lvl, Vector2 from, Vector2 to)
    {
        bool[] seen = FloodFrom(lvl, from);

        int tx = (int)(to.X / Level.TileSize);
        int ty = (int)(to.Y / Level.TileSize);

        if (tx < 0 || ty < 0 || tx >= lvl.W || ty >= lvl.H) return false;

        return seen[ty * lvl.W + tx];
    }
}
