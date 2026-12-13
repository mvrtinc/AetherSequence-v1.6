using System.Numerics;
using Color = Godot.Color;
using AetherSequence.Art;
using AetherSequence.Core;

namespace AetherSequence.World;

internal enum Tile : byte
{
    Floor,
    Wall,
    Pillar,
    Rubble,
}

/// <summary>
/// Прямоугольник комнаты в тайлах. Раньше список комнат жил локальной
/// переменной в GenerateRooms и умирал вместе с методом, поэтому по готовому
/// уровню было нельзя понять, где комната, а где коридор. Кристаллы и туман
/// войны ставятся по комнатам, поэтому координаты теперь сохраняются.
/// </summary>
internal enum RoomKind
{
    /// <summary>Обычная боевая комната: маяк есть.</summary>
    Normal,

    /// <summary>Откуда игрок входит на этаж.</summary>
    Start,

    /// <summary>Лестница вниз. Ставится в самой дальней по графу точке.</summary>
    Exit,

    /// <summary>
    /// Ниша: маленькая комната, заходящая вбок от основного хода.
    /// Маяка нет - в комнате 3 на 3 тайла он был бы шире её самой.
    /// </summary>
    Nook,

    /// <summary>
    /// Тупик с находкой. Природа тупика задаётся не размером, а
    /// степенью вершины в графе комнат: тупик - это вершина, у которой
    /// ровно один коридор.
    /// </summary>
    Cache,

    /// <summary>
    /// Крупная боевая комната без маяка: в темноте это драка, которую
    /// нельзя начать с безопасного расстояния.
    /// </summary>
    Arena,

    /// <summary>
    /// Зал кристалла - редкая комната с находкой.
    ///
    /// Визуально отличается от обычной только размером, но платит вдвое:
    /// активация зажигает свет, вскрывает комнату и выдаёт выбор карты.
    /// Обычный маяк даёт только свет, поэтому зал и выделен в роль - иначе
    /// игрок не понял бы, ради чего сюда заходили.
    /// </summary>
    CrystalShrine,

    /// <summary>
    /// Испытание - опциональная драка с усиленной группой.
    ///
    /// Волна поднимается по входу в комнату и не считается для зачистки
    /// этажа: от испытания можно отказаться, просто не заходя туда или
    /// уйдя посреди боя. Награда выдаётся только за зачистку волны -
    /// именно она делает комнату посещаемой.
    /// </summary>
    Trial,
}

/// <summary>
/// Прямоугольник комнаты в тайлах, её роль и правила, из роли следующие.
///
/// Раньше здесь были четыре числа и ничего больше, поэтому роль
/// комнаты приходилось угадывать по её номеру в списке: «стартовая» -
/// та, что попала в список первой, «дальняя» - та, что оказалась
/// дальше всех по евклидову расстоянию. При сетке 4x2 это работало, но
/// только потому, что сетка была жёсткой.
/// </summary>
internal readonly struct RoomRect
{
    public readonly int X;
    public readonly int Y;
    public readonly int W;
    public readonly int H;

    public readonly RoomKind Kind;

    public RoomRect(int x, int y, int w, int h, RoomKind kind = RoomKind.Normal)
    {
        X = x;
        Y = y;
        W = w;
        H = h;
        Kind = kind;
    }

    public int Right => X + W - 1;

    public int Bottom => Y + H - 1;

    /// <summary>Площадь в тайлах - по ней распределяются враги и находки.</summary>
    public int Area => W * H;

    /// <summary>
    /// Ставить ли маяк в этой комнате.
    ///
    /// Правило вынесено сюда, а не в спавн кристаллов, потому что
    /// инвариант «один маяк на комнату» проверяется тестами, и проверка
    /// должна читать то же самое, что и спавн. Если бы правило жило в
    /// одном месте, а проверка считала руками, они разъехались бы при
    /// первой же правке формата.
    /// </summary>
    //
    // Зал кристалла входит в список потому, что маяк там и есть награда,
    // а испытание - потому что драка в полной темноте была бы не честной:
    // игрок должен видеть, во что входит, решаясь на волну.
    public bool AllowBeacon => Kind is RoomKind.Normal or RoomKind.Start
        or RoomKind.Exit or RoomKind.Cache or RoomKind.CrystalShrine
        or RoomKind.Trial;

    /// <summary>Хорошо ли сюда класть находку: маленькая и не боевая комната.</summary>
    public bool AllowCache => Kind is RoomKind.Cache or RoomKind.Nook;

    /// <summary>
    /// Та же комната с другой ролью.
    ///
    /// Роль назначается после того, как известен граф, а прямоугольник
    /// лежит в списке по значению, поэтому менять поле на месте нельзя.
    /// Отдельный метод называет эту операцию честно: читатель видит,
    /// что стартовая комната - это не «другая» комната, а та же самая
    /// с другим именем роли.
    /// </summary>
    public RoomRect With(RoomKind kind) => new(X, Y, W, H, kind);

    /// <summary>Центр комнаты в пикселях мира.</summary>
    public Vector2 CenterPx => new((X + W * 0.5f) * Level.TileSize, (Y + H * 0.5f) * Level.TileSize);

    /// <summary>Комната содержит тайл? Тайлы по краям считаются частью комнаты.</summary>
    public bool Contains(int tx, int ty) => tx >= X && tx <= Right && ty >= Y && ty <= Bottom;
}

internal sealed class Level
{
public const int TileSize = 16;

    /// <summary>
    /// На сколько тайлов за границу уровня достраивается стена, уходящая
    /// в темноту.
    ///
    /// Живёт здесь, а не в запекателе текстур, потому что о ширине этой
    /// полосы должен знать и камера: ей нужен ровно такой же запас за
    /// край, иначе переход к темноте уходит за кадр и стена обрывается
    /// линией у самого края экрана. Запекатель в консольные проверки не
    /// входит - он требует настоящего движка, - а Level входит.
 ///
    /// Ширина подобрана на глаз по четырём тайлам: меньше двух переход
    /// не читается, больше шести стена выглядит заметно толще самой
    /// пещеры.
    /// </summary>
    public const int BorderTiles = 4;

    /// <summary>Полоса затухания в пикселях.</summary>
    public static int BorderPixels => BorderTiles * TileSize;

    public int W { get; private set; }

    public int H { get; private set; }

    public Tile[] Tiles { get; private set; } = Array.Empty<Tile>();

    public byte[] Decor { get; private set; } = Array.Empty<byte>();

    public Vector2 Spawn { get; set; }

    /// <summary>Вторая точка спавна - для дуэли.</summary>
    public Vector2 Spawn2 { get; set; }

    public Vector2 ExitPos { get; set; }

    public bool ExitOpen { get; set; }

    public bool IsBoss { get; set; }

    /// <summary>Тема пещеры - задаётся один раз при генерации, дальше только читается.</summary>
    public LevelTheme Theme { get; set; } = LevelTheme.Crystal;

    /// <summary>Палитра темы. Всегда соответствует Theme.</summary>
    public ThemeColors Colors => LevelThemes.Of(Theme);

    public int Depth { get; set; }

    public Vector2 PixelSize => new(W * TileSize, H * TileSize);

    /// <summary>
    /// Комнаты уровня в тайлах. Заполняется при генерации: у обычных уровней
    /// - по одной на комнату, у арен боссов - одна на весь зал, в дуэли - одна
    /// на всю пещеру. Пустой список означает, что уровень строился мимо
    /// генератора (тесты, отладка) - тогда кристаллов на нём не будет.
    /// </summary>
    public List<RoomRect> Rooms { get; } = new();

    /// <summary>
    /// Рёбра графа комнат: индексы в <see cref="Rooms"/>.
    ///
    /// Хранится именно граф, а не «факт наличия коридора»: по нему
    /// выбирается выход (комната с наибольшим числом переходов от
    /// старта), по нему же ставятся роли тупиков и проверяется связность
    /// в тестах. Раньше этого списка не было, и выход выбирался по
    /// евклидову расстоянию - при жёсткой сетке это работало, при
    /// свободной раскладке означало бы «противоположный угол», а не
    /// «дальний маршрут».
    /// </summary>
    public List<(int A, int B)> Links { get; } = new();

/// <summary>
    /// Рёбра, вырезанные по диагонали.
    ///
    /// Именно они обязаны оставаться видимыми для прямого луча:
    /// <c>LineClear</c> честен вдоль широкой лесенки и закономерно
    /// врёт вдоль Г-образного коридора, где прямая между центрами
    /// закономерно пересекает стену по локтю. Поэтому хранится именно
    /// подмножество диагональных, а не флаг у каждого ребра: проверять
    /// надо одно свойство одного подмножества, и держать ради этого
    /// второй параллельный список значило бы завести две структуры,
    /// которые разъедутся при первом же добавлении ребра.
    /// </summary>
    public List<(int A, int B)> DiagonalLinks { get; } = new();

    /// <summary>Сколько коридоров вырезано по диагонали.</summary>
    public int DiagonalCorridors => DiagonalLinks.Count;

    /// <summary>Соседи комнаты по графу. Пустой список на боссовых этажах.</summary>
    public List<int> Neighbours(int roomIndex)
    {
        List<int> result = new();
        if (roomIndex < 0 || roomIndex >= Rooms.Count) return result;

        foreach ((int a, int b) in Links)
        {
            if (a == roomIndex) result.Add(b);
            else if (b == roomIndex) result.Add(a);
        }

        return result;
    }

    /// <summary>Комната, в которой лежит точка. Ищется по тайлу.</summary>
    public int RoomAt(int tx, int ty)
    {
        for (int i = 0; i < Rooms.Count; i++)
        {
            if (Rooms[i].Contains(tx, ty)) return i;
        }

        return -1;
    }

    /// <summary>Комната по мировой точке.</summary>
    public int RoomAt(Vector2 pos) => RoomAt((int)MathF.Floor(pos.X / TileSize), (int)MathF.Floor(pos.Y / TileSize));

    /// <summary>
    /// Тайлы, в которые уже попадал свет игрока. Раньше такой карты не было:
    /// миникарта рисовала всю планировку с первого кадра, и игрок видел
    /// весь уровень ещё до того, что туда дошёл.
    /// </summary>
    public byte[] Explored { get; private set; } = Array.Empty<byte>();

    /// <summary>Комнаты, открытые кристаллом: они видны на миникарте целиком.</summary>
    public readonly HashSet<int> RevealedRooms = new();

    /// <summary>Размечает исследованные тайлы вокруг точки и её комнату.</summary>
    public void MarkExplored(Vector2 pos, float radius)
    {
     if (Explored.Length == 0) Explored = new byte[W * H];

int tx0 = GameMath.ClampI((int)MathF.Floor((pos.X - radius) / TileSize), 0, W - 1);
        int ty0 = GameMath.ClampI((int)MathF.Floor((pos.Y - radius) / TileSize), 0, H - 1);
        int tx1 = GameMath.ClampI((int)MathF.Floor((pos.X + radius) / TileSize), 0, W - 1);
        int ty1 = GameMath.ClampI((int)MathF.Floor((pos.Y + radius) / TileSize), 0, H - 1);

   float radiusSq = radius * radius;
        for (int ty = ty0; ty <= ty1; ty++)
    {
            float dy = (ty + 0.5f) * TileSize - pos.Y;
    for (int tx = tx0; tx <= tx1; tx++)
     {
    float dx = (tx + 0.5f) * TileSize - pos.X;
      if (dx * dx + dy * dy > radiusSq) continue;
       Explored[ty * W + tx] = 1;
   }
    }
    }

    /// <summary>Тайл был освещён хотя бы раз.</summary>
    public bool IsExplored(int tx, int ty)
    {
        if (tx < 0 || ty < 0 || tx >= W || ty >= H) return false;
        return Explored.Length != 0 && Explored[ty * W + tx] != 0;
    }

    /// <summary>Комната открыта кристаллом - её видно целиком.</summary>
    public bool IsRoomRevealed(int roomIndex) => RevealedRooms.Contains(roomIndex);

    /// <summary>
    /// Комнаты, в которые игрок входил ногами.
    ///
    /// Отличие от RevealedRooms принципиальное: кристалл открывает комнату
    /// на расстоянии («там что-то есть»), а посещение - это «я там был».
    /// Карта показывает оба состояния по-разному, и путать их нельзя:
    /// тогда исследование перестало бы отличаться от освещения.
    /// </summary>
    public readonly HashSet<int> VisitedRooms = new();

    /// <summary>Игрок был в комнате лично.</summary>
    public bool IsRoomVisited(int roomIndex) => VisitedRooms.Contains(roomIndex);

    /// <summary>
    /// Отметить комнату посещённой.
    ///
    /// Посещённая всегда и открытая: игрок её видел сам, и прятать её
    /// за туманом смысла нет. Повторные вызовы безопасны - набор
    /// просто подтверждает уже известный факт.
    /// </summary>
    public void VisitRoom(int roomIndex, bool reveal = true)
    {
        if (roomIndex < 0 || roomIndex >= Rooms.Count) return;

        VisitedRooms.Add(roomIndex);
        if (reveal) RevealRoom(roomIndex);
    }

    public void DiscoverTile(int x,int y)
    {
        if(x<0 || y<0 || x>=W || y>=H)return;
        if(Explored.Length==0)Explored=new byte[W*H];
        Explored[y*W+x]=1;
    }

    /// <summary>Открывает комнату целиком: все её тайлы становятся исследованными.</summary>
    public void RevealRoom(int roomIndex)
    {
  if (roomIndex < 0 || roomIndex >= Rooms.Count) return;
        RevealedRooms.Add(roomIndex);
        if (Explored.Length == 0) Explored = new byte[W * H];

   RoomRect r = Rooms[roomIndex];
        for (int ty = r.Y; ty <= r.Bottom; ty++)
      {
            if (ty < 0 || ty >= H) continue;
            for (int tx = r.X; tx <= r.Right; tx++)
       {
      if (tx < 0 || tx >= W) continue;
    Explored[ty * W + tx] = 1;
      }
        }
    }


    /// <summary>Цвет стены на миникарте.</summary>
    public Color MinimapWallColor => Colors.MinimapWall;

    /// <summary>Цвет пола на миникарте - заметно светлее стен, иначе планировка не читается.</summary>
    public Color MinimapFloorColor => Colors.MinimapFloor;

    /// <summary>Цвет колонны на миникарте.</summary>
    public Color MinimapPillarColor => Colors.MinimapPillar;

/// <summary>
/// Пустой уровень заданного размера, заполненный стенами.
///
/// Сделано публичным для тестовых сцен: первый кадр на Godot собирается
/// вручную, чтобы проверить рендер, а не генератор. Генератор уровней
/// подключается следующим шагом.
/// </summary>
public static Level Create(int w, int h)
    {
        Level level = new()
      {
            W = w,
            H = h,
    Tiles = new Tile[w * h],
      Decor = new byte[w * h],
            Explored = new byte[w * h],
        };
        for (int i = 0; i < level.Tiles.Length; i++) level.Tiles[i] = Tile.Wall;
        return level;
    }

    public Tile TileAt(int tx, int ty)
        => tx < 0 || ty < 0 || tx >= W || ty >= H ? Tile.Wall : Tiles[ty * W + tx];

    public bool Solid(int tx, int ty)
    {
        Tile t = TileAt(tx, ty);
        return t == Tile.Wall || t == Tile.Pillar;
    }

/// <summary>
    /// Тайл задерживает свет.
    ///
    /// Это НЕ то же самое, что <see cref="Solid"/>. Стену держит любой
    /// свет. Колонну - только костёр: от тонкого источника, от факела
    /// в руке или следа от стрелы, её тень читалась как чёрный
/// прямоугольник, уходящий через полкомнаты. Разделено масками
    /// движка, чтобы картинка и эти правила говорили одно и то же.
    /// </summary>
    public bool BlocksLight(int tx, int ty, bool blocksAtPillar = false)
    {
  Tile t = TileAt(tx, ty);
        return t == Tile.Wall || (t == Tile.Pillar && blocksAtPillar);
    }

    public bool BlocksLightAt(Vector2 p, bool blocksAtPillar = false)
        => BlocksLight((int)MathF.Floor(p.X / TileSize), (int)MathF.Floor(p.Y / TileSize), blocksAtPillar);

    public bool SolidAt(Vector2 p) => Solid((int)MathF.Floor(p.X / TileSize), (int)MathF.Floor(p.Y / TileSize));

    public bool OverlapsSolid(float x, float y, float r)
    {
        int minTx = (int)MathF.Floor((x - r) / TileSize);
        int maxTx = (int)MathF.Floor((x + r) / TileSize);
        int minTy = (int)MathF.Floor((y - r) / TileSize);
        int maxTy = (int)MathF.Floor((y + r) / TileSize);
        for (int ty = minTy; ty <= maxTy; ty++)
        {
            for (int tx = minTx; tx <= maxTx; tx++)
            {
                if (Solid(tx, ty)) return true;
            }
        }
        return false;
    }

/// <summary>
    /// Перемещение с раздельным движением по осям и обходом углов.
    ///
    /// Раздельное движение - простое и всегда верное: если не влезает по
    /// одной оси, эта ось просто не двигается. Но у него есть
    /// неприятное следствие в узких проходах: движение точно в стену по
    /// диагонали блокируется по обеим осям сразу, и существо встаёт
    /// точно у стены, вместо того чтобы обойти её. На больших комнатах
    /// это не заметно, а в коридоре шириной в тайл враг застревал на
    /// каждом повороте.
    ///
    /// Поэтому добавлен толчок вдоль стены - и только когда не сдвинулась
    /// ни одна из осей. То есть в обычном движении, когда хотя бы одна
    /// ось свободна, поведение не меняется совсем: игрок ощущения не
    /// почувствует, а углы перестают быть ловушками.
 /// </summary>
    public Vector2 Move(Vector2 pos, Vector2 delta, float radius)
    {
        float startX = pos.X;
        float startY = pos.Y;

     float nx = pos.X + delta.X;
        if (!OverlapsSolid(nx, pos.Y, radius)) pos.X = nx;

   float ny = pos.Y + delta.Y;
        if (!OverlapsSolid(pos.X, ny, radius)) pos.Y = ny;

     bool stuckX = pos.X == startX;
        bool stuckY = pos.Y == startY;
     if (!stuckX || !stuckY) return pos;

    float length = delta.Length();
        if (length <= 0f) return pos;

        // Толчок на половину шага вбок от ведущей оси. Полшага, а не
  // шаг: иначе существо перепрыгнуло бы проём шириной в два тайла
  // или протиснулось сквозь стену, потому что проверяется только
 // конечная точка.
        float side = length * 0.5f;
        bool ax = MathF.Abs(delta.X) >= MathF.Abs(delta.Y);
        Vector2 push = ax ? new Vector2(0f, side) : new Vector2(side, 0f);

        foreach (Vector2 step in new[] { push, -push })
    {
   float px = pos.X + step.X;
            float py = pos.Y + step.Y;

    if (OverlapsSolid(px, py, radius)) continue;

        pos.X = px;
            pos.Y = py;
            break;
        }

        return pos;
    }

public bool LineClear(Vector2 from, Vector2 to)
    {
        float dist = Vector2.Distance(from, to);
        int steps = Math.Max(1, (int)(dist / 6f));
        for (int i = 1; i <= steps; i++)
        {
            Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
      if (SolidAt(p)) return false;
    }
        return true;
    }

    /// <summary>
    /// Есть ли непрерывный свободный путь от точки до точки.
    ///
    /// В отличие от <see cref="LineClear"/> идёт по тайлам, а не делает
    /// выборку точек вдоль отрезка. Разница видна на углах: луч с
    /// шагом в шесть пикселей при определённом наклоне проходит между
/// двумя клетками, не задев ни одной, и стена между ними оказывается
    /// «прозрачной». Для света это означало бы узкую щель, сквозь
    /// которую он просачивается на пол-комнаты, а для эха слепого
 /// Самурая - видимость сквозь стену.
 ///
    /// Клетка, в которой стоит конец отрезка, на стену не
/// проверяется: её освещать можно и нужно. Иначе свет упирался бы в
 /// стену и не подсвечивал даже ту её грань, что обращена к источнику.
    /// </summary>
    public bool HasLineOfSight(Vector2 from, Vector2 to, bool blocksAtPillar = false)
    {
        int x = (int)MathF.Floor(from.X / TileSize);
        int y = (int)MathF.Floor(from.Y / TileSize);
        int x1 = (int)MathF.Floor(to.X / TileSize);
        int y1 = (int)MathF.Floor(to.Y / TileSize);

        if (x == x1 && y == y1) return true;

   int dx = x1 - x;
        int dy = y1 - y;
      int stepX = dx > 0 ? 1 : -1;
        int stepY = dy > 0 ? 1 : -1;

        // Расстояние до границы по каждой оси в долях отрезка.
        float tDeltaX = dx != 0 ? 1f / MathF.Abs(dx) : float.MaxValue;
        float tDeltaY = dy != 0 ? 1f / MathF.Abs(dy) : float.MaxValue;

      float toEdgeX = dx > 0 ? (x + 1) * TileSize - from.X : from.X - x * TileSize;
        float toEdgeY = dy > 0 ? (y + 1) * TileSize - from.Y : from.Y - y * TileSize;

        float tMaxX = dx != 0 ? toEdgeX / TileSize * tDeltaX : float.MaxValue;
        float tMaxY = dy != 0 ? toEdgeY / TileSize * tDeltaY : float.MaxValue;

while (true)
  {
    // Шаг через угол. Если обе границы проходятся почти в одну
   // секунду, отрезок режет угол клетки ровно. Проверяются обе
    // боковые клетки: иначе он протискивается между двумя стенами,
    // соприкасающимися углами, и в стыке остаётся щель в ноль
            // пикселей, через которую проходит свет. Обычный луч
  // со выборкой точек в этом месте пролетал между клетками и не
  // задевал ни одной.
   bool corner = MathF.Abs(tMaxX - tMaxY) < 1e-5f;

            if (corner && (BlocksLight(x + stepX, y, blocksAtPillar) || BlocksLight(x, y + stepY, blocksAtPillar))) return false;

  if (tMaxX < tMaxY)
            {
   x += stepX;
        tMaxX += tDeltaX;
      }
    else
     {
      y += stepY;
    tMaxY += tDeltaY;
            }

    if (x == x1 && y == y1) return true;

     // За пределами карты стоит периметральная стена.
     if (x < 0 || y < 0 || x >= W || y >= H) return false;

         if (BlocksLight(x, y, blocksAtPillar)) return false;
        }
    }

    public float RayLength(Vector2 from, Vector2 dir, float max)
    {
        for (float d = 2f; d <= max; d += 2f)
        {
            if (SolidAt(from + dir * d)) return d;
        }
        return max;
    }

/// <summary>
    /// Точки на полу, годные под расстановку.
 ///
    /// Когда задан near и nearRadius, сэмпл идёт по кругу вокруг этой
    /// точки вместо всей карты. Это оказалось нужно не для удобства, а
    /// по существу: раскладка по комнатам требовала, чтобы враг
 /// появился в своей комнате, а не где выпал случайный тайл на
    /// весь этаж. Заодно решается старая беда с маяком, который
    /// оказывался в другой части пещеры, чем та комната, которой он
    /// принадлежит.
    /// </summary>
    public List<Vector2> RandomFloorPoints(Rng rng, int count, Vector2 avoid, float minDist,
  float maxDist = float.MaxValue, Vector2? near = null, float nearRadius = 0f)
    {
        List<Vector2> result = new();
        int attempts = count * 60;
        for (int i = 0; i < attempts && result.Count < count; i++)
        {
            Vector2 p;

            if (near is not null && nearRadius > 0f)
            {
             p = near.Value + rng.InsideCircle(nearRadius);
            }
   else
            {
                float tx = rng.Range(1.5f, W - 1.5f);
       float ty = rng.Range(1.5f, H - 1.5f);
                p = new(tx * TileSize, ty * TileSize);
 }

            if (SolidAt(p)) continue;
   if (Vector2.Distance(p, avoid) < minDist) continue;
       if (maxDist != float.MaxValue && Vector2.Distance(p, avoid) > maxDist) continue;

        bool tooClose = false;
   foreach (Vector2 other in result)
       {
     if (Vector2.Distance(p, other) < 22f)
                {
                    tooClose = true;
                    break;
                }
            }
            if (tooClose) continue;
            result.Add(p);
        }
        return result;
    }

    public static Level Generate(Rng rng, int depth)
    {
        LevelTheme theme = LevelThemes.ForDepth(depth);
        bool boss = depth % 5 == 0;
        Level level = boss ? GenerateArena(rng, depth) : GenerateRooms(rng, depth);
        level.IsBoss = boss;
        level.Depth = depth;
        level.Theme = theme;
        return level;
    }

    private static void Carve(Level level, int x0, int y0, int x1, int y1, Tile tile)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (x < 1 || y < 1 || x >= level.W - 1 || y >= level.H - 1) continue;
                level.Tiles[y * level.W + x] = tile;
            }
        }
    }

    /// <summary>
    /// Пещера для дуэли: один большой зал 80x46 тайлов (1280x736 пикселей).
    /// Пол сплошной, укрытий минимум - только редкие одиночные колонны
    /// у дальних стен, чтобы не ломать линию огня. Две точки спавна по краям.
    /// </summary>
    public static Level GenerateDuelCave(Rng rng, int depth)
    {
        const int w = 80;
        const int h = 46;
        Level level = Create(w, h);
        Carve(level, 1, 1, w - 2, h - 2, Tile.Floor);

        int cx = w / 2;
        int cy = h / 2;

        // укрытия: 4 одиночные колонны, зеркально относительно центра,
        // только в боковых зонах - центральная зона остаётся открытой
        int[] offsetsX = { -22, 22, -14, 14 };
        int[] offsetsY = { -9, -9, 8, 8 };
        for (int i = 0; i < offsetsX.Length; i++)
        {
            int px = cx + offsetsX[i];
            int py = cy + offsetsY[i];
            if (px < 2 || py < 2 || px >= w - 2 || py >= h - 2) continue;
            if (level.TileAt(px, py) != Tile.Floor) continue;
            level.Tiles[py * w + px] = Tile.Pillar;
        }

        level.Spawn = new(6f * TileSize, cy * TileSize);
        level.Spawn2 = new((w - 7) * TileSize, cy * TileSize);
        level.ExitPos = level.Spawn;
        // Дуэльная пещера - тоже одна большая комната. В дуэли темноты нет
        // и кристаллов не будет, но список комнат держим полным.
        level.Rooms.Clear();
        level.Rooms.Add(new RoomRect(1, 1, w - 2, h - 2));
        level.ExitOpen = false;
        level.IsBoss = false;
        level.Depth = depth;

        ClearArea(level, level.Spawn);
        ClearArea(level, level.Spawn2);
        ScatterDecor(level, rng);
        return level;
    }

    /// <summary>
    /// Минимальная длина ноги, при которой коридор считается диагональным.
    /// Три тайла - меньше неё прямоугольный коридор выглядит
    /// прямее, чем лесенка, и городить из него поворот смысла нет.
    /// </summary>
    private const int DiagMinLeg = 3;

    /// <summary>
    /// Коридор между двумя точками мира.
    ///
    /// Формы три, а не одна, и выбор между ними - по пропорциям ног:
    ///
    /// 1. Настоящая диагональ, когда обе ноги длинные и сопоставимые.
    ///    Режется широкой лесенкой в два тайла. Ширина здесь не
    ///    украшение: <see cref="LineClear"/> - прямой луч с выборкой
    ///    точек, и по узкой лесенке он цепляет угол стены на каждой
    ///    ступеньке. Для стрелка это «враг за стеной», для Самурая -
    ///    «эхо видит сквозь стену», то есть поломка основной механики
    ///    слепого класса. Два тайла гарантируют, что луч по центру
    ///    прохода идёт целиком по вырезанному полу.
    ///
    /// 2. Иначе Г-образный коридор шириной в один или два тайла.
    ///    Порядок поворота выбирается случайно, поэтому соседние
    ///    коридоры не совпадают по линии и этаж не читается как
    ///    вертикальные полосы.
    /// </summary>
    private static bool CarveCorridor(Level level, Vector2 a, Vector2 b, int width, Rng rng)
    {
        int x0 = (int)(a.X / TileSize);
        int y0 = (int)(a.Y / TileSize);
        int x1 = (int)(b.X / TileSize);
        int y1 = (int)(b.Y / TileSize);

        int dx = Math.Abs(x1 - x0);
        int dy = Math.Abs(y1 - y0);

bool diagonal = dx >= DiagMinLeg && dy >= DiagMinLeg
    && Math.Min(dx, dy) > Math.Max(dx, dy) * 0.4f;

        if (diagonal)
     {
        CarveDiagonal(level, x0, y0, x1, y1, DiagonalWidth);
     return true;
    }

        bool horizontalFirst = rng.Chance(0.5f);
        if (horizontalFirst)
        {
            CarveRun(level, x0, y0, x1, y0, width, true);
            CarveRun(level, x1, y0, x1, y1, width, false);
        }
        else
        {
            CarveRun(level, x0, y0, x0, y1, width, false);
            CarveRun(level, x0, y1, x1, y1, width, true);
        }

        return false;
    }

    /// <summary>
    /// Прямой отрезок коридора заданной ширины.
    ///
    /// Полоса наращивается в плюс по обеим осям, а не симметрично:
    /// при чётной ширине симметричного центра не существует, а при
    /// нечётной он съехал бы на полтайла и ступеньки диагонали
    /// разъезжались бы с лучом.
    /// </summary>
private static void CarveRun(Level level, int x0, int y0, int x1, int y1, int width, bool horizontal)
    {
        // Перебирается та ось, вдоль которой идёт отрезок, а не всегда
        // первая. Раньше цикл всегда шёл от min(x0,x1) до max(x0,x1) и
        // рисовал в y значение этого i: у вертикального отрезка, где
   // x0 == x1, цикл делал ровно один проход и вырезал одну клетку.
        // Каждый Г-образный коридор получался обрывком, комнаты почти
        // не соединялись, и на 120 этажах 289 комнат висели отрезанными.
     // Проверки связности говорили "недостижимо" и не говорили почему.
        int from = horizontal ? Math.Min(x0, x1) : Math.Min(y0, y1);
        int to = horizontal ? Math.Max(x0, x1) : Math.Max(y0, y1);

        for (int i = from; i <= to; i++)
        {
         for (int k = 0; k < width; k++)
            {
        int x = horizontal ? i : x0 + k;
      int y = horizontal ? y0 + k : i;
       Carve(level, x, y, x, y, Tile.Floor);
            }
        }
    }

/// <summary>
    /// Диагональный коридор - широкая полоса вдоль прямой.
    ///
    /// Раньше коридор резался «лесенкой»: на каждом шаге вырезался
    /// квадрат width на width в сторону плюс по обеим осям. Вышло две
    /// беды. Первая - лесенка идёт не по той прямой, что соединяет
    /// комнаты: она прыгает на тайл в сторону и обратно. Вторая -
    /// квадраты всегда наращивались в плюс, поэтому для диагонали,
    /// идущей вверх-вправо, полоса оказывалась под прямой, и прямая
    /// шла ровно по её верхнему краю. Луч <see cref="LineClear"/>
    /// выбирает точки с шагом в шесть пикселей, то есть примерно
    /// треть тайла, и на краю полосы регулярно цеплял стену: на 120
    /// этажах луч проходил насквозь меньше чем по половине диагоналей.
    ///
    /// Здесь берётся расстояние от центра клетки до отрезка, и
 /// вырезается всё, что ближе половины ширины. Полоса тогда идёт
    /// точно по прямой между центрами, и прямая оказывается ровно в её
 /// середине, а не на краю.
    /// </summary>
    private static void CarveDiagonal(Level level, int x0, int y0, int x1, int y1, int width)
    {
        if (x0 == x1 && y0 == y1) return;

        float half = width * 0.5f + 0.35f;

        Vector2 a = new(x0 + 0.5f, y0 + 0.5f);
        Vector2 b = new(x1 + 0.5f, y1 + 0.5f);

        int minX = Math.Min(x0, x1) - width;
        int maxX = Math.Max(x0, x1) + width;
        int minY = Math.Min(y0, y1) - width;
        int maxY = Math.Max(y0, y1) + width;

        for (int ty = minY; ty <= maxY; ty++)
        {
            for (int tx = minX; tx <= maxX; tx++)
            {
                float d = DistanceToSegment(new Vector2(tx + 0.5f, ty + 0.5f), a, b);
                if (d > half) continue;

                Carve(level, tx, ty, tx, ty, Tile.Floor);
   }
        }
    }

    /// <summary>Расстояние от точки до отрезка. Нуль, если проекция вне отрезка.</summary>
    private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.X * ab.X + ab.Y * ab.Y;
  if (lenSq <= 0f) return Vector2.Distance(p, a);

      float t = ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y) / lenSq;
        t = GameMath.Clamp01(t);

        return Vector2.Distance(p, new Vector2(a.X + ab.X * t, a.Y + ab.Y * t));
    }

/// <summary>
    /// Обычный этаж: свободная раскладка комнат и граф коридоров.
    ///
    /// Раньше здесь была сетка 4x2. Восемь комнат, каждая вписана в свою
    /// ячейку, коридоры шли змейкой по номеру ячейки, выход выбирался как
    /// самый дальний по евклидову расстоянию. На карте это читалось ровно
    /// тем, чем было: коробкой с восемью одинаковыми клетками.
    ///
    /// Теперь комнаты ставятся свободно, размеры и роли у них разные, а
    /// связи задаются графом: сначала минимальное остовное дерево, поверх
    /// него - несколько лишних рёбер. Развилки и тупики получаются сами
    /// собой - вершина, у которой больше двух соседей, это и есть развилка.
    /// </summary>
    private static Level GenerateRooms(Rng rng, int depth)
    {
        // Число комнат растёт с глубиной. Оно же задаёт размер этажа, иначе
        // на глубине 14 комнаты пришлось бы втискивать в площадь первого
        // этажа, и они стали бы мелкими щелями.
        //
        // Коэффициенты выросли вместе с комнатами (см. RoomSize): прежняя
        // площадь при комнатах побольше давала бы отказы размещения, и
        // этаж терял бы комнаты одна за другой.
        int target = GameMath.ClampI(7 + depth / 2, 8, 16);

        int w = 46 + target * 5 + rng.Next(0, 9);
        int h = 22 + target * 3 + rng.Next(0, 7);

        Level level = Create(w, h);
        level.Rooms.Clear();
        level.Links.Clear();

        PlaceRooms(level, rng, target);
        if (level.Rooms.Count == 0) return level;

        BuildRoomGraph(level, rng);
        (int start, int exit) = AssignRoomRoles(level);

        for (int i = 0; i < level.Links.Count; i++)
        {
            (int a, int b) = level.Links[i];
if (CarveCorridor(level, level.Rooms[a].CenterPx, level.Rooms[b].CenterPx,
      CorridorWidth(rng, i), rng))
  {
                level.DiagonalLinks.Add((a, b));
     }
        }

// Точки входа и выхода. Берутся из назначения ролей выше, а не
        // считаются здесь заново: роль на комнате ставилась по своим
        // правилам, и второй независимый подсчёт разошёлся бы с ней, как
        // только правила перестанут совпадать. Три строки, две правки и
        // два часа на поиск, куда делся спавн.
        PlacePillars(level, rng);

        // Ремонт - после колонн, а не до них. Раньше проход шёл до их
        // расстановки, и колонна успевала встать в коридор уже после
 // того, как связность была объявлена исправной.
        RepairConnections(level);
   ClearDiagonalLines(level);

        level.Spawn = level.Rooms[start].CenterPx;

        // Выход ставится не в центре комнаты, а смещённым к правому
        // верху: маяк комнаты стоит ровно в центре, и портал
        // получался бы под ним - два объекта в одной точке, из которых
        // на глаз читался один. Сдвиг по обеим осям (пятая часть
        // габаритов) держит выход внутри комнаты и свободным от колонн
        // благодаря ClearArea ниже.
        RoomRect exitRoom = level.Rooms[exit];
        level.ExitPos = new Vector2(
            (exitRoom.X + exitRoom.W * 0.7f) * TileSize,
            (exitRoom.Y + exitRoom.H * 0.3f) * TileSize);

        ClearArea(level, level.Spawn);
        ClearArea(level, level.ExitPos);
        ScatterDecor(level, rng);
        return level;
    }

    /// <summary>
    /// Ширина коридора.
    ///
    /// Первые рёбра - это остов дерева, по ним идёт основной маршрут, и
    /// они шире: в узком стволе в зажатом коридоре враг встаёт колом,
    /// а игрок цепляет угол. Добавленные сверху кольцевые рёбра уже
    /// обходные, их можно делать уже.
    ///
    /// Оба значения подняты на тайл при увеличении масштаба игры:
    /// при кадре 640x360 однотайловый коридор - это щель в четверть
    /// кадра по высоте, в неё не входят ни бой, ни рывок.
    /// </summary>
private static int CorridorWidth(Rng rng, int linkIndex)
    {
     int wide = linkIndex < 4 ? 3 : 2;
        return rng.Chance(0.75f) ? wide : 2;
    }

    /// <summary>
    /// Ширина диагонального коридора всегда три тайла.
    ///
    /// Случайная ширина здесь недопустима: в один тайл лесенка
    /// превращается в цепочку клеток, соединённых углами, и луч
    /// <see cref="LineClear"/>, идущий вдоль неё, начинает цеплять стену.
    /// Для стрелка это «враг за стеной», для слепого Самурая - «эхо
    /// видит сквозь стену». Два тайла работали, но при увеличении
    /// масштаба диагональ стала главным «тесным» местом этажа, и её
    /// разогнали вместе с обычными коридорами.
    /// </summary>
    private const int DiagonalWidth = 3;

    // --- Раскладка комнат.

    /// <summary>Отступ между комнатами: минимум тайл стены, чтобы не сливались.</summary>
    private const int RoomMargin = 2;

    /// <summary>
    /// Ставит комнаты, пока их не станет сколько нужно или попытки кончатся.
    ///
    /// Крупные идут первыми. Если карта не вместила арену, она не должна
    /// из-за этого потерять и обычные комнаты, поэтому состав задан списком
    /// заранее и каждая позиция размещается независимо.
    /// </summary>
    private static void PlaceRooms(Level level, Rng rng, int target)
    {
        List<RoomKind> wanted = new() { RoomKind.Arena };

        // Особые комнаты идут сразу после арены, а не хвостом списка:
        // место под комнаты разбирается по порядку, и отложенные до конца
        // зал с испытанием почти всегда оставались бы без места. Число
        // добавленных комнат считается в special - бюджет этажа от них
        // расширяется, чтобы обычные комнаты не вытесняли роли.
        int special = 0;
        if (rng.Chance(0.7f))
        {
            wanted.Add(RoomKind.CrystalShrine);
            special++;
        }

        if (rng.Chance(0.55f))
        {
            wanted.Add(RoomKind.Trial);
            special++;
        }

        int normals = Math.Max(3, target - 3);
        for (int i = 0; i < normals; i++) wanted.Add(RoomKind.Normal);

        int caches = 1 + rng.Next(0, 3);
        for (int i = 0; i < caches; i++) wanted.Add(RoomKind.Cache);

        foreach (RoomKind kind in wanted)
        {
            if (level.Rooms.Count >= target + special) break;
            TryPlaceRoom(level, rng, kind);
        }

        // Ниши крепятся к уже поставленным комнатам сбоку, а не ставятся
        // наобум: у ниши по определению один вход, и гарантировать его
        // проще, пристроив её к стене соседа, чем надеждой на то, что
        // свободное место найдётся рядом.
        int nooks = 2 + rng.Next(0, 2);
        for (int i = 0; i < nooks; i++)
        {
            if (level.Rooms.Count >= target + 2) break;
            TryPlaceNook(level, rng);
        }
    }

    /// <summary>
    /// Габариты комнаты по её роли.
    ///
    /// Размеры подобраны под кадр 640x360 при зуме 3: обычная комната
    /// 8-15 тайлов в ширину - это 128-240 мировых пикселей, то есть
    /// от трети до половины кадра. Комната перестала быть коробкой из
    /// шести тайлов, где игрок волочит плечи по стенам.
    /// </summary>
    private static void RoomSize(RoomKind kind, Rng rng, out int w, out int h)
    {
        switch (kind)
        {
            case RoomKind.Arena:
                w = rng.Next(14, 21);
                h = rng.Next(10, 15);
                break;
            case RoomKind.Cache:
                w = rng.Next(5, 8);
                h = rng.Next(5, 8);
                break;
            case RoomKind.Nook:
                w = rng.Next(4, 7);
                h = rng.Next(4, 7);
                break;
            case RoomKind.CrystalShrine:
                // Зал шире обычной комнаты: свет от маяка должен заходить
                // за стены с запасом, иначе «зал» читается как просто
                // чуть больше каморка.
                w = rng.Next(11, 16);
                h = rng.Next(9, 12);
                break;
            case RoomKind.Trial:
                // Испытание - место драки на несколько целей, поэтому те же
                // габариты, что у арены: волна не должна вставать плечом
                // к плечу у стен.
                w = rng.Next(13, 18);
                h = rng.Next(9, 14);
                break;
            default:
                w = rng.Next(8, 15);
                h = rng.Next(7, 13);
                break;
        }
    }

    /// <summary>
    /// Попытка поставить комнату: отбор с отказом.
    ///
    /// Сорок попыток на комнату - не точность, а страховка от вырожденной
    /// пустоты: если случайно выпал размер, не влезающий в оставшееся
    /// место, он просто не ставится, и этаж остаётся чуть меньше.
    /// </summary>
    private static bool TryPlaceRoom(Level level, Rng rng, RoomKind kind)
    {
        RoomSize(kind, rng, out int w, out int h);
        if (!FitsIn(level, w, h)) return false;

        for (int attempt = 0; attempt < 40; attempt++)
        {
            int x = rng.Next(RoomMargin, level.W - RoomMargin - w);
            int y = rng.Next(RoomMargin, level.H - RoomMargin - h);

            if (RoomBlocked(level, x, y, w, h)) continue;

            level.Rooms.Add(new RoomRect(x, y, w, h, kind));
            Carve(level, x, y, x + w - 1, y + h - 1, Tile.Floor);
            return true;
        }

        return false;
    }

    /// <summary>
    /// Ниша: маленькая комната вплотную к стене крупной.
    ///
    /// Вплотную, а не через зазор: зазор съел бы ширину коридора, а ниша
    /// без коридора из неё вырастает в отдельный островок, до которого
    /// может не дойти ни один обход.
    /// </summary>
    private static bool TryPlaceNook(Level level, Rng rng)
    {
        if (level.Rooms.Count == 0) return false;

        RoomSize(RoomKind.Nook, rng, out int w, out int h);

for (int attempt = 0; attempt < 60; attempt++)
        {
        int host = rng.Next(0, level.Rooms.Count);
    RoomRect r = level.Rooms[host];
            if (r.Kind is RoomKind.Nook or RoomKind.Cache) continue;

            // Четыре стороны, каждая задана целиком: и положение ниши
   // вдоль стороны, и то, с какой стороны она свисает. Первая
 // версия считала это выражениями-выборками с последующей
  // перезаписью, и на левой стороне отступ по вертикали просто не
            // выставлялся: ниша уезжала по диагонали от хозяина и
    // не примыкала к нему вовсе.
            int x;
      int y;

  switch (rng.Next(0, 4))
{
       case 0:
            y = r.Y - h;
      x = r.X + rng.Next(0, Math.Max(1, r.W - w + 1));
     break;

      case 1:
      x = r.Right + 1;
            y = r.Y + rng.Next(0, Math.Max(1, r.H - h + 1));
      break;

         case 2:
        y = r.Bottom + 1;
    x = r.X + rng.Next(0, Math.Max(1, r.W - w + 1));
   break;

    default:
     x = r.X - w;
        y = r.Y + rng.Next(0, Math.Max(1, r.H - h + 1));
          break;
      }

      if (!FitsIn(level, w, h)) return false;
      if (!InBounds(level, x, y, w, h)) continue;
        if (RoomBlocked(level, x, y, w, h, host)) continue;

 level.Rooms.Add(new RoomRect(x, y, w, h, RoomKind.Nook));
     Carve(level, x, y, x + w - 1, y + h - 1, Tile.Floor);
  return true;
        }

        return false;
    }

    /// <summary>Помещается ли такая комната в карту вообще, при лучшем раскладе.</summary>
    private static bool FitsIn(Level level, int w, int h)
        => w <= level.W - 2 * RoomMargin && h <= level.H - 2 * RoomMargin;

    /// <summary>Лежит ли комната целиком внутри карты, с отступом от края.</summary>
    private static bool InBounds(Level level, int x, int y, int w, int h)
        => x >= RoomMargin && y >= RoomMargin
            && x + w <= level.W - RoomMargin && y + h <= level.H - RoomMargin;

    /// <summary>
    /// Задевает ли комната уже поставленные.
    ///
    /// Сравнение с запасом в RoomMargin: две комнаты, соприкасающиеся
    /// углами или ребром, сливаются в одно неправильное помещение, из
    /// которого RoomAt вернёт не ту комнату, а маяк из соседней встанет
    /// чужой.
    ///
    /// Параметр ignoreRoom обязателен не по вкусу, а по существу: ниша
    /// пристраивается вплотную к той комнате, к которой её нужно
    /// пристроить, и без исключения хозяина её отверг бы собственный же
    /// зазор. Первая версия метода так и делала, и ниш на этаже не было
    /// ни одной.
    /// </summary>
    private static bool RoomBlocked(Level level, int x, int y, int w, int h, int ignoreRoom = -1)
    {
        for (int i = 0; i < level.Rooms.Count; i++)
        {
            if (i == ignoreRoom) continue;

            RoomRect r = level.Rooms[i];
            bool overlapX = x - RoomMargin < r.Right + 1 && x + w + RoomMargin > r.X;
            bool overlapY = y - RoomMargin < r.Bottom + 1 && y + h + RoomMargin > r.Y;
            if (overlapX && overlapY) return true;
        }

        return false;
    }

    // --- Граф комнат.

    /// <summary>
    /// Строит граф: остовное дерево плюс несколько лишних рёбер.
    ///
    /// Остов даёт связность и не даёт циклов, но он же делает этаж
    /// похожим на дерево - с единственным маршрутом до каждой комнаты.
    /// Лишние рёбра превращают его в сеть: появляются обходные пути,
    /// тупики перестают быть ловушками и появляются развилки.
    /// </summary>
    private static void BuildRoomGraph(Level level, Rng rng)
    {
        int n = level.Rooms.Count;
        if (n < 2) return;

        float[,] dist = new float[n, n];
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                float d = Vector2.Distance(level.Rooms[a].CenterPx, level.Rooms[b].CenterPx);
                dist[a, b] = d;
                dist[b, a] = d;
            }
        }

        // Слишком длинные рёбра в кандидаты не идут: коридор через весь
        // этаж - это не связь, а транзитная дорога мимо всего.
        //
        // В пикселях. Первый вариант сравнивал это число с расстоянием
        // между центрами комнат в тайлах, а dist считается в пикселях:
        // порог в 41 пиксель не проходил ни одна пара, кольцевых рёбер
        // не добавлялось никогда, и граф оставался ровно деревом - без
        // единой развилки. Единицы измерения должны совпадать, а тут
        // они разошлись на шестнадцать.
        float maxLink = MathF.Min(level.W, level.H) * TileSize * 1.15f;

        bool[,] linked = new bool[n, n];

        void Link(int a, int b)
        {
            if (a == b) return;
            linked[a, b] = true;
            linked[b, a] = true;
            level.Links.Add((a, b));
        }

        // Остов по Приму. Кандидаты - все пары короче maxLink, но если
        // какая-то комната осталась без единого ребра, ей добавляется
        // ближайшая соседка любой длины. Иначе остов может не покрыть
        // граф, и часть этажа останется отрезанной.
        bool[] inTree = new bool[n];
        float[] cost = new float[n];
        int[] from = new int[n];
        for (int i = 0; i < n; i++) { cost[i] = float.MaxValue; from[i] = -1; }

        cost[0] = 0f;

        for (int iter = 0; iter < n; iter++)
        {
            int best = -1;
            for (int i = 0; i < n; i++)
            {
                if (inTree[i]) continue;
                if (best < 0 || cost[i] < cost[best]) best = i;
            }

            if (best < 0) break;

            inTree[best] = true;
            if (from[best] >= 0) Link(from[best], best);

            for (int i = 0; i < n; i++)
            {
                if (inTree[i]) continue;
                if (dist[best, i] < cost[i])
                {
                    cost[i] = dist[best, i];
                    from[i] = best;
                }
            }
        }

        // Дыры в графе: комната, до которой дерево не дотянулось.
        for (int i = 0; i < n; i++)
        {
            if (level.Neighbours(i).Count > 0) continue;

            int nearest = -1;
            float nearestD = float.MaxValue;
            for (int j = 0; j < n; j++)
            {
                if (j == i || level.Neighbours(j).Count == 0) continue;
                if (dist[i, j] < nearestD) { nearestD = dist[i, j]; nearest = j; }
            }

            if (nearest >= 0) Link(i, nearest);
        }

        // Кольцевые рёбра: короткие и не взятые в остов.
        List<(int a, int b, float d)> spare = new();
        for (int a = 0; a < n; a++)
        {
            for (int b = a + 1; b < n; b++)
            {
                if (linked[a, b] || dist[a, b] > maxLink) continue;
                spare.Add((a, b, dist[a, b]));
            }
        }

        spare.Sort((x, y) => x.d.CompareTo(y.d));

int budget = Math.Max(2, n / 2);
        for (int i = 0; i < spare.Count && budget > 0; i++)
{
        if (!rng.Chance(0.45f)) continue;
      Link(spare[i].a, spare[i].b);
  budget--;
    }
    }

    /// <summary>
    /// Ремонтный проход: дорезает коридор там, где связность не сошлась.
    ///
    /// После врезки коридор может перекрыться колонной или углубиться в
    /// стену, и две комнаты останутся формально соединёнными ребром
    /// графа, но физически разделёнными. Проверка идёт обходом по полу,
    /// а не лучом: луч не видит изгиб коридора и врёт.
    /// </summary>
    private static void RepairConnections(Level level)
    {
        for (int i = 0; i < level.Links.Count; i++)
        {
            (int a, int b) = level.Links[i];
            Vector2 from = level.Rooms[a].CenterPx;
            Vector2 to = level.Rooms[b].CenterPx;

            if (HasFloorPath(level, from, to)) continue;

            // Запасной вариант - прямой Г-образный коридор в два тайла.
            // Он некрасивый, зато проходимый, а на глаз разница видна
            // только на самой карте.
            int x0 = (int)(from.X / TileSize);
            int y0 = (int)(from.Y / TileSize);
            int x1 = (int)(to.X / TileSize);
            int y1 = (int)(to.Y / TileSize);

            CarveRun(level, x0, y0, x1, y0, 2, true);
            CarveRun(level, x1, y0, x1, y1, 2, false);
        }
    }

    /// <summary>
    /// Есть ли путь по полу между точками.
    ///
    /// Обход в ширину по четырём направлениям. Именно четыре, а не восемь:
    /// проход, по которому можно пройти лишь по диагонали, для ходящего
    /// персонажа не существует, и проверка не должна считать его
    /// проходимым.
    /// </summary>
    /// <summary>
    /// Снимает всё, что встало на прямую диагонального коридора.
    ///
    /// Полоса вырезается широкой, и колонна может встать на её внутренний
    /// тайл: все четыре соседа у него - пол, и проверка колонн такому
    /// тайлу не препятствует. Луч через такое место обрывается, и для
    /// слепого Самурая это ровно то «эхо видит сквозь стену», ради
    /// которого диагонали и резались широкими.
    ///
    /// Снимается только линия, а не вся полоса: коридор шире двух
    /// тайлов по краям может остаться с колоннами, колонна посреди
    /// прохода - это уже не колонна, это стена.
    /// </summary>
    private static void ClearDiagonalLines(Level level)
    {
        foreach ((int a, int b) in level.DiagonalLinks)
        {
            Vector2 from = level.Rooms[a].CenterPx;
            Vector2 to = level.Rooms[b].CenterPx;

            float dist = Vector2.Distance(from, to);
            int steps = Math.Max(1, (int)(dist / 6f));

            for (int i = 1; i <= steps; i++)
            {
                Vector2 p = Vector2.Lerp(from, to, i / (float)steps);
                int tx = (int)MathF.Floor(p.X / TileSize);
                int ty = (int)MathF.Floor(p.Y / TileSize);

                if (level.TileAt(tx, ty) == Tile.Pillar)
                {
                    level.Tiles[ty * level.W + tx] = Tile.Floor;
                }
            }
        }
    }

    private static bool HasFloorPath(Level level, Vector2 from, Vector2 to)
    {
        int w = level.W;
        int h = level.H;

        int fx = (int)(from.X / TileSize);
        int fy = (int)(from.Y / TileSize);
        int tx = (int)(to.X / TileSize);
        int ty = (int)(to.Y / TileSize);

        if (fx < 0 || fy < 0 || fx >= w || fy >= h) return false;
        if (tx < 0 || ty < 0 || tx >= w || ty >= h) return false;

        bool[] seen = new bool[w * h];
        Queue<int> queue = new();
        int start = fy * w + fx;
        seen[start] = true;
        queue.Enqueue(start);

        while (queue.Count > 0)
        {
            int idx = queue.Dequeue();
            if (idx % w == tx && idx / w == ty) return true;

            int cx = idx % w;
            int cy = idx / w;

            if (cx > 0) Visit(level, seen, queue, idx - 1);
            if (cx < w - 1) Visit(level, seen, queue, idx + 1);
            if (cy > 0) Visit(level, seen, queue, idx - w);
            if (cy < h - 1) Visit(level, seen, queue, idx + w);
        }

        return false;
    }

    private static void Visit(Level level, bool[] seen, Queue<int> queue, int idx)
    {
        if (seen[idx]) return;
        if (level.Solid(idx % level.W, idx / level.W)) return;

        seen[idx] = true;
        queue.Enqueue(idx);
    }

    // --- Роли комнат.

    /// <summary>
    /// Назначает старт, выход и тупики.
    ///
    /// Выход ищется по числу переходов от старта, а не по расстоянию.
    /// При сетке 4x2 обе величины совпадали, и выход всегда оказывался в
    /// противоположном углу; при свободной раскладке евклидово далёкая
    /// комната вполне может оказаться соседней по графу, и лестница
    /// встала бы у входа.
    /// </summary>
    private static (int Start, int Exit) AssignRoomRoles(Level level)
    {
        int n = level.Rooms.Count;
        if (n == 0) return (0, 0);

int start = RoleCandidate(level, true);
int exit = RoleCandidate(level, false, start);

        level.Rooms[start] = level.Rooms[start].With(RoomKind.Start);
        level.Rooms[exit] = level.Rooms[exit].With(RoomKind.Exit);

        // Тупик - это не «маленькая комната», а вершина с одним
        // соседом. Назначать по размеру значило бы выдавать за тупик
        // любую каморку, а настоящие тупики как раз крупные и удобные.
        for (int i = 0; i < n; i++)
        {
            if (i == start || i == exit) continue;
            if (level.Rooms[i].Kind is RoomKind.Arena or RoomKind.Nook
                or RoomKind.CrystalShrine or RoomKind.Trial) continue;
            if (level.Neighbours(i).Count != 1) continue;

            level.Rooms[i] = level.Rooms[i].With(RoomKind.Cache);
     }

        return (start, exit);
    }

/// <summary>
    /// Кто может стать стартом, а кто - выходом.
    ///
    /// Арена и ниша не подходят ни для одной из ролей. Арена -
    /// намеренно тёмная комната для драки: поставить в неё вход означало
    /// бы начать забег с толпы врагов в закрытом помещении. Ниша тем
    /// более не годится: из трёх тайлов нельзя выйти, не протискиваясь.
    ///
    /// Старт ищется ближе всего к углу, выход - дальше всех по числу
    /// переходов от старта.
    /// </summary>
    private static int RoleCandidate(Level level, bool wantStart, int start = -1)
    {
      bool[] usable = new bool[level.Rooms.Count];
        for (int i = 0; i < level.Rooms.Count; i++)
        {
            // Особые комнаты не годятся ни для одной из ролей. Старт в зале
            // кристалла обрывает находку на входе, а выход внутри
            // испытания заставляет волну вспыхивать у самой лестницы -
            // игрок не успевает решить, хочет ли он драться.
            usable[i] = level.Rooms[i].Kind is not (RoomKind.Arena or RoomKind.Nook
                or RoomKind.CrystalShrine or RoomKind.Trial);
        }

        if (!wantStart)
        {
            int best = -1;
            int bestHops = -1;
            float bestDist = -1f;
            Vector2 spawn = start >= 0 && start < level.Rooms.Count
                ? level.Rooms[start].CenterPx
                : level.Rooms[0].CenterPx;

            for (int i = 0; i < level.Rooms.Count; i++)
            {
                if (!usable[i] || i == start) continue;

                int hops = HopsTo(level, start, i);
                float d = Vector2.Distance(level.Rooms[i].CenterPx, spawn);

                if (hops < bestHops) continue;
                if (hops == bestHops && d <= bestDist) continue;

                bestHops = hops;
                bestDist = d;
                best = i;
            }

            if (best >= 0) return best;
        }
        else
        {
       int best = -1;
          float bestScore = float.MaxValue;

            for (int i = 0; i < level.Rooms.Count; i++)
  {
          if (!usable[i]) continue;

    Vector2 c = level.Rooms[i].CenterPx;
     float score = c.X + c.Y;
       if (score >= bestScore) continue;

         bestScore = score;
           best = i;
            }

   if (best >= 0) return best;
        }

        // Вырожденный случай: обычных комнат не осталось. Особые роли
        // всё равно не берутся - получить арену в старт лучше, чем зал с
        // наградой, который игрок минует по дороге к лестнице.
        for (int i = 0; i < level.Rooms.Count; i++)
        {
            if (level.Rooms[i].Kind is RoomKind.CrystalShrine or RoomKind.Trial) continue;
            if (wantStart) return i;
            if (i != start) return i;
        }

        // Совсем не осталось обычных: выбирать всё равно из чего-то,
        // иначе этаж остался бы без входа.
        for (int i = 0; i < level.Rooms.Count; i++)
        {
            if (wantStart) return i;
            if (i != start) return i;
        }

        return 0;
    }

    /// <summary>Число переходов от одной комнаты до другой по графу. -1, если пути нет.</summary>
    private static int HopsTo(Level level, int from, int to)
    {
        if (from < 0 || from == to) return from == to ? 0 : -1;

        int[] hops = new int[level.Rooms.Count];
        for (int i = 0; i < hops.Length; i++) hops[i] = -1;

        Queue<int> queue = new();
        hops[from] = 0;
        queue.Enqueue(from);

    while (queue.Count > 0)
   {
            int cur = queue.Dequeue();
   foreach (int next in level.Neighbours(cur))
            {
          if (hops[next] >= 0) continue;
     hops[next] = hops[cur] + 1;
  queue.Enqueue(next);
      }
     }

        return hops[to];
    }

    // --- Колонны.

    /// <summary>
    /// Колонны внутри комнат.
    ///
    /// Ставятся только там, где со всех сторон пол. Раньше проверялось
    /// лишь то, что клетка сама по себе пол, и колонна могла встать
    /// прямо на клетку коридора шириной в один тайл, разорвав проход
    /// на две несвязанные половины: и по виду этаж был целым, и по
    /// правилам связным, а пройти было нельзя.
    /// </summary>
    private static void PlacePillars(Level level, Rng rng)
    {
        foreach (RoomRect r in level.Rooms)
        {
            if (r.Kind is RoomKind.Nook or RoomKind.Cache) continue;

            int pillars = rng.Next(0, 4);
            for (int i = 0; i < pillars; i++)
            {
                int px = r.X + 1 + rng.Next(0, Math.Max(1, r.W - 2));
                int py = r.Y + 1 + rng.Next(0, Math.Max(1, r.H - 2));

if (level.TileAt(px, py) != Tile.Floor) continue;
          if (level.TileAt(px - 1, py) != Tile.Floor) continue;
      if (level.TileAt(px + 1, py) != Tile.Floor) continue;
       if (level.TileAt(px, py - 1) != Tile.Floor) continue;
      if (level.TileAt(px, py + 1) != Tile.Floor) continue;

        // Центр комнаты не занимаем. По центру стоит маяк, туда же
                // ставится спавн или выход, и игрок считает это место
  // опорным. Заливка достижимого стартует ровно из центра комнаты:
       // колонна там делала комнату недостижимой целиком, и на 120
                // этажах таких комнат набиралось 26.
         int cx = (int)(r.CenterPx.X / TileSize);
       int cy = (int)(r.CenterPx.Y / TileSize);
   if (Math.Abs(px - cx) <= 1 && Math.Abs(py - cy) <= 1) continue;

    level.Tiles[py * level.W + px] = Tile.Pillar;
            }
        }
    }

    private static Vector2 Center((int X, int Y, int W, int H) room)
        => new((room.X + room.W * 0.5f) * TileSize, (room.Y + room.H * 0.5f) * TileSize);

    private static void ClearArea(Level level, Vector2 point)
    {
        int tx = (int)MathF.Floor(point.X / TileSize);
        int ty = (int)MathF.Floor(point.Y / TileSize);
        for (int y = ty - 1; y <= ty + 1; y++)
        {
            for (int x = tx - 1; x <= tx + 1; x++)
            {
                if (x < 1 || y < 1 || x >= level.W - 1 || y >= level.H - 1) continue;
                if (level.TileAt(x, y) == Tile.Pillar) level.Tiles[y * level.W + x] = Tile.Floor;
            }
        }
    }

    private static Level GenerateArena(Rng rng, int depth)
    {
        // Арена растёт с глубиной и одевается в тему: на 15 глубине зал уже
        // заметно больше, чем на 5-й, и колонны ставятся по-разному.
        //
        // Стартовый зал тоже подрос при увеличении масштаба: 64x38 тайлов
        // (1024x608 пикселей) против прежних 58x32. Зал больше кадра
        // 640x360, поэтому прижим камеры работает и на арене.
        LevelTheme theme = LevelThemes.ForDepth(depth);
        int grow = (depth - 5) / 5;
        int w = 64 + grow * 6;
        int h = 38 + grow * 3;
        Level level = Create(w, h);
        Carve(level, 1, 1, w - 2, h - 2, Tile.Floor);

        int cx = w / 2;
        int spireCount = theme switch
        {
            LevelTheme.Toxic => 4,
            LevelTheme.Bone => 8,
            LevelTheme.Ash => 5,
            _ => 6,
        };
        int spireStep = Math.Max(4, (w - 16) / (spireCount + 1));

        for (int i = 0; i < spireCount; i++)
        {
            int ox = 4 + i * spireStep;
            int oy = 2 + (i % 2) * (h - 8);
            for (int y = oy; y < oy + 2 && y < h - 1; y++)
            {
                for (int x = 2; x < 2 + ox && x < w - 2 - ox; x++)
                {
                    if (level.TileAt(x, y) == Tile.Floor) level.Tiles[y * level.W + x] = Tile.Pillar;
                    int mx = w - 1 - x;
                    if (level.TileAt(mx, y) == Tile.Floor) level.Tiles[y * level.W + mx] = Tile.Pillar;
                }
            }
        }

        // в костяной теме по центру - частокол, в пепльной - редкие обломки
        int loose = theme switch
        {
            LevelTheme.Bone => 14,
            LevelTheme.Ash => 8,
            _ => 10,
        };
        for (int i = 0; i < loose; i++)
        {
            int px = 3 + rng.Next(0, w - 6);
            int py = 2 + rng.Next(0, h - 4);
            if (Math.Abs(px - cx) < 2) continue;
            if (level.TileAt(px, py) == Tile.Floor) level.Tiles[py * level.W + px] = Tile.Pillar;
        }

        level.Spawn = new(cx * TileSize, (h - 4) * TileSize);
   level.ExitPos = new(cx * TileSize, 3.5f * TileSize);
        // Арена - один большой зал без перегородок, поэтому и комната одна.
     // Кристаллов тут не будет: зал и так освещён целиком.
     level.Rooms.Clear();
        level.Rooms.Add(new RoomRect(1, 1, w - 2, h - 2));
   ClearArea(level, level.Spawn);
        ClearArea(level, level.ExitPos);
        ScatterDecor(level, rng);
        return level;
    }

    private static void ScatterDecor(Level level, Rng rng)
    {
        for (int y = 1; y < level.H - 1; y++)
        {
            for (int x = 1; x < level.W - 1; x++)
            {
                int idx = y * level.W + x;
                if (level.Tiles[idx] != Tile.Floor) continue;
                float roll = rng.NextFloat();
                level.Decor[idx] = roll < 0.05f ? (byte)1 : roll < 0.08f ? (byte)2 : roll < 0.1f ? (byte)3 : roll < 0.115f ? (byte)4 : (byte)0;
            }
        }
    }}
