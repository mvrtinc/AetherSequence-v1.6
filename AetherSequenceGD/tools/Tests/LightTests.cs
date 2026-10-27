using System.Numerics;
using AetherSequence.Core;
using AetherSequence.World;

namespace AetherSequence.Tests;

/// <summary>
/// Свет не проходит сквозь стены.
///
/// Проверяются все случаи, которые важны по смыслу: стена, внутренний
/// угол, узкий проём, граница комнаты и соседняя комната. Последние
/// два - главные: проверяется именно наличие свободного пути, а не
/// принадлежность клетки к какой-то комнате.
///
/// Построение ручное, а не из генератора: правило должно быть верно на
/// любой геометрии, и случайная комната может оказаться сравнительно
/// простой именно там, где проверка нужнее всего.
/// </summary>
internal static class LightTests
{
    public static void Run()
    {
        Occlusion();
        Corners();
        Doorways();
        RoomBounds();
        NeighbourThroughDoor();
        Falloff();
        NoSamplingGaps();
        PillarLetsLightThrough();
    }

    /// <summary>Пол из прямоугольной области, со стеной по периметру.</summary>
    private static Level Room(int w, int h, int x0, int y0, int x1, int y1)
    {
        Level lvl = Level.Create(w, h);
        Fill(lvl, x0, y0, x1, y1, Tile.Floor);
        return lvl;
    }

    private static void Fill(Level lvl, int x0, int y0, int x1, int y1, Tile t)
    {
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                if (x < 1 || y < 1 || x >= lvl.W - 1 || y >= lvl.H - 1) continue;
                lvl.Tiles[y * lvl.W + x] = t;
            }
        }
    }

    /// <summary>Центр клетки в пикселях - так свет и точки стоят в игре.</summary>
    private static Vector2 At(int tx, int ty)
        => new((tx + 0.5f) * Level.TileSize, (ty + 0.5f) * Level.TileSize);

    private static bool Reaches(Level lvl, Vector2 from, Vector2 to, float radius = 400f)
        => LightVisibility.Reaches(lvl, from, to, radius);

    // --- Стены.

    /// <summary>Стена не пропускает свет, и освещает ту сторону, что к источнику.</summary>
    private static void Occlusion()
    {
        Check.Group("свет: стена");

        // Комната 3..11 x 3..11, простенок по x=7 внутри.
        Level lvl = Room(24, 24, 3, 3, 11, 11);
        Fill(lvl, 7, 3, 7, 11, Tile.Wall);

        Vector2 light = At(5, 7);
        Vector2 behind = At(9, 7);

        Check.That("свет не проходит сквозь стену",
            !Reaches(lvl, light, behind), "точка за стеной освещена");

        Check.That("до стены свет доходит",
            Reaches(lvl, light, At(6, 7)));

        // Грань стены, обращённая к источнику, освещается: клетка 7 не
        // проходится, а стоящая перед ней 6 - да.
        Check.That("освещённая сторона стены видна",
            Reaches(lvl, light, At(6, 7)) && !Reaches(lvl, light, At(8, 7)));

        // Собственная клетка стены не считается освещённой: свет в неё
        // не падает, и «светящаяся стена изнутри» противоречила бы
        // самому правилу.
        Check.That("внутри стены света нет", !Reaches(lvl, light, At(7, 7)));

        // Диагональ за угол стены - тоже закрыта.
        Check.That("за углом стены темно", !Reaches(lvl, light, At(9, 9)));
    }

    // --- Углы.

    /// <summary>Внутренний угол: свет не идёт диагонально через стык стен.</summary>
    private static void Corners()
    {
        Check.Group("свет: углы");

        // Г-образная стена: вертикаль x=8 и горизонталь y=8, образуют
        // внутренний угол, закрывающий правый нижний квадрант.
        Level lvl = Room(24, 24, 3, 3, 16, 16);
        Fill(lvl, 8, 8, 16, 8, Tile.Wall);
        Fill(lvl, 8, 8, 8, 16, Tile.Wall);

        Vector2 light = At(5, 5);

        Check.That("свет идёт вдоль открытого угла",
            Reaches(lvl, light, At(5, 7)) && Reaches(lvl, light, At(7, 5)));

        Check.That("диагональю через стык стен не проходит",
            !Reaches(lvl, light, At(10, 10)));

        // Угол снаружи: две стены, сходящиеся в сторону источника.
        Level outer = Room(24, 24, 3, 3, 16, 16);
        Fill(outer, 8, 3, 8, 8, Tile.Wall);
        Fill(outer, 8, 8, 12, 8, Tile.Wall);

        Vector2 light2 = At(5, 10);
        Check.That("свет не заворачивает за внешний угол",
            !Reaches(outer, light2, At(10, 5)));
    }

    // --- Проёмы.

    /// <summary>Через узкий проём свет проходит, если путь непрерывен.</summary>
    private static void Doorways()
    {
        Check.Group("свет: проёмы");

        // Ближняя комната 3..9, стена x=10 с проёмом в одну клетку на
        // y=7, дальняя комната 11..20, разделённая своей стеной x=15 с
        // таким же проёмом.
        //
        // Второй проём нужен, чтобы было видно разницу между «свет
        // дошёл» и «свет хлынул по всей комнате»: по одному проёму
        // свет одинаково правомерно доходит и до дальнего угла, и до
        // противоположного, и проверить тут нечего.
        Level lvl = Room(24, 24, 3, 3, 9, 12);
        Fill(lvl, 10, 3, 10, 12, Tile.Wall);
        Fill(lvl, 10, 7, 10, 7, Tile.Floor);
        Fill(lvl, 11, 3, 20, 12, Tile.Floor);
        Fill(lvl, 15, 3, 15, 12, Tile.Wall);
        Fill(lvl, 15, 7, 15, 7, Tile.Floor);

        Vector2 light = At(6, 7);

        Check.That("в проём свет проходит", Reaches(lvl, light, At(10, 7)));

        Check.That("через проём свет доходит до дальней комнаты",
            Reaches(lvl, light, At(13, 7)), "дальняя комната темна");

        Check.That("через второй проём - тоже", Reaches(lvl, light, At(18, 7)));

        // А вот дальний угол за внутренней стеной свет не берёт: прямой
        // путь туда не проходит ни через один проём.
        Check.That("за внутренней стеной без проёма темно",
            !Reaches(lvl, light, At(18, 3)), "свет завернул за угол");

        // Проём шириной в клетку - предельный случай: путь ровно один.
        Level pinhole = Room(24, 24, 3, 3, 9, 12);
        Fill(pinhole, 10, 3, 10, 12, Tile.Wall);
        Fill(pinhole, 10, 7, 10, 7, Tile.Floor);
        Fill(pinhole, 11, 3, 20, 12, Tile.Floor);

        Check.That("свет проходит и через проём в одну клетку",
            Reaches(pinhole, At(6, 7), At(13, 7)));

// Закрытый проём - просто стена.
        Level blocked = Room(24, 24, 3, 3, 9, 12);
        Fill(blocked, 10, 3, 10, 12, Tile.Wall);
   Fill(blocked, 11, 3, 20, 12, Tile.Floor);

        Check.That("без проёма стена непроходима",
  !Reaches(blocked, At(6, 7), At(13, 7)));
    }

    // --- Границы комнат.

    /// <summary>
    /// Сплошная стена по периметру блокирует свет, даже если радиус
    /// источника больше размера комнаты.
    ///
    /// И важно другое: правило не смотрит на принадлежность к
    /// комнатам. Соседняя комната, соединённая проёмом, освещается
    /// честно - и за это специально отдельная проверка ниже.
    /// </summary>
    private static void RoomBounds()
    {
        Check.Group("свет: границы комнат");

        // Комната 6..9 - клеток четыре, а источник светит на 400
        // пикселей, то есть намного дальше её стен.
        Level lvl = Room(40, 40, 6, 6, 9, 9);

        Vector2 light = At(7, 7);
        float huge = 400f;

        Check.That("свет не выходит за сплошную стену комнаты",
            !LightVisibility.Reaches(lvl, light, At(20, 7), huge),
            "свет пробил стену при радиусе больше комнаты");

        Check.That("внутри своей комнаты свет есть",
            LightVisibility.Reaches(lvl, light, At(8, 8), huge));

        // Клетка снаружи периметра, но внутри карты: тоже темно.
        Check.That("за периметром уровня света нет",
            !LightVisibility.Reaches(lvl, light, At(20, 20), huge));
    }

    /// <summary>
    /// Правило не должно быть запретом на любую соседнюю комнату.
    ///
    /// Если сделать «свет не выходит за пределы своей комнаты», то
    /// маяк в соседней комнате окажется бесполезен, а свет сквозь
    /// открытый проём пропадёт. Проверка требует, чтобы через проём
    /// свет доходил.
 /// </summary>
    private static void NeighbourThroughDoor()
    {
        Check.Group("свет: соседняя комната");

Level lvl = Level.Create(40, 40);
        Fill(lvl, 4, 4, 12, 10, Tile.Floor);
        Fill(lvl, 13, 4, 13, 10, Tile.Wall);
    Fill(lvl, 13, 7, 13, 7, Tile.Floor);
        Fill(lvl, 14, 4, 20, 10, Tile.Floor);

        Vector2 light = At(7, 7);

        Check.That("через проём соседняя комната освещается",
            LightVisibility.Reaches(lvl, light, At(16, 7), 400f));

        Check.That("а её дальний угол - нет, его закрывает стена проёма",
            !LightVisibility.Reaches(lvl, light, At(18, 4), 400f));
    }

    // --- Затухание.

    private static void Falloff()
    {
        Check.Group("свет: затухание");

        Check.That("в центре полный свет",
            Check.Near(LightVisibility.Falloff(0f, 100f), 1f));

        Check.That("на краю света нет", LightVisibility.Falloff(100f, 100f) <= 0f);
        Check.That("за краем света нет", LightVisibility.Falloff(140f, 100f) <= 0f);

        Check.That("нулевой радиус даёт ноль", LightVisibility.Falloff(0f, 0f) <= 0f);

        // Окклюзия не должна двигать радиус: затухание зависит только
        // от расстояния, и стена между источником и точкой его не
        // меняет - она просто отвечает «не достигает».
        float near = LightVisibility.Falloff(30f, 100f);
        float far = LightVisibility.Falloff(70f, 100f);
        Check.That("дальше - темнее", near > far, $"{near:F3} и {far:F3}");
    }

    /// <summary>
    /// Углы не пропускаются.
    ///
    /// Раньше видимость считалась выборкой точек вдоль отрезка с шагом
 /// в шесть пикселей. При определённом наклоне луч проходил между
    /// двумя клетками, не задев ни одной, и стена между ними оказывалась
    /// прозрачной: в узкой щели между стенами тень не появлялась вовсе.
    /// Обход идёт по клеткам и такое не пропускает.
 /// </summary>
    private static void NoSamplingGaps()
    {
        Check.Group("свет: углы без щелей");

Level lvl = Level.Create(24, 24);
        Fill(lvl, 4, 4, 14, 14, Tile.Floor);

        // Две стены, сходящиеся углами: между ними остаётся зазор
      // шириной ровно в ноль клеток. Отрезок из (6,6) в (10,10)
        // режет угол клетки (9,9) точно, и обе боковые клетки -
   // стены.
        Fill(lvl, 9, 8, 9, 8, Tile.Wall);
        Fill(lvl, 8, 9, 8, 9, Tile.Wall);

     Vector2 light = At(6, 6);
        Vector2 far = At(10, 10);

        Check.That("в стык двух стен свет не проходит",
            !lvl.HasLineOfSight(light, far));

Check.That("вдоль открытого поля свет идёт",
            lvl.HasLineOfSight(light, At(6, 9)));
    }

    /// <summary>
/// Колонна держит свет, но не всякий.

    /// Тонкая фигура посреди комнаты отбрасывала тень, которая в плоской
    /// картинке читалась чёрным прямоугольником, уходящим от неё через
    /// полкомнаты. От факела и следа от стрелы тень убрана, от костра
    /// оставлена: костёр - большой огонь, и его тень от колонны читается.
    /// Разведено масками движка, и здесь то же самое для правил видимости.
    /// При этом колонна остаётся непроходимой: это про стены и ходьбу.
    /// </summary>
    private static void PillarLetsLightThrough()
    {
        Check.Group("свет: колонна");

        Level lvl = Level.Create(24, 24);
    Fill(lvl, 4, 4, 18, 12, Tile.Floor);
        Fill(lvl, 11, 4, 11, 12, Tile.Pillar);

        Vector2 light = At(7, 8);
        Vector2 far = At(14, 8);

Check.That("колонна не задерживает свет",
   lvl.HasLineOfSight(light, far) && Reaches(lvl, light, far, 400f));

    // Тот же луч, но от костра: колонна его держит.
        Check.That("от костра колонна держит свет",
       !lvl.HasLineOfSight(light, far, blocksAtPillar: true)
            && !LightVisibility.Reaches(lvl, light, far, 400f, blocksAtPillar: true));

   // Стену держит и факел, и костёр - это не должно было сломаться.
        Level walled = Room(24, 24, 4, 4, 18, 12);
        Fill(walled, 11, 4, 11, 12, Tile.Wall);

        Check.That("стена на том же месте задерживает",
!walled.HasLineOfSight(light, far) && !Reaches(walled, light, far, 400f));

        Check.That("стена задерживает и костёр",
     !walled.HasLineOfSight(light, far, blocksAtPillar: true)
       && !LightVisibility.Reaches(walled, light, far, 400f, blocksAtPillar: true));

        Check.That("колонна по-прежнему непроходима",
            lvl.Solid(11, 8));
    }
}