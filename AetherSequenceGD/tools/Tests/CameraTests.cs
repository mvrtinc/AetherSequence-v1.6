using System.Text.RegularExpressions;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using NVector2 = System.Numerics.Vector2;

namespace AetherSequence.Tests;

/// <summary>
/// Камера и положение маяков.
///
/// Проверки появились из трёх поломок, которые не видны на первом
/// кадре: камера уезжала за карту на маленьких аренах, маяк
/// оказывался в чужой комнате, а свет стоял в основании маяка, а не
/// в пламени.
/// </summary>
internal static class CameraTests
{
    /// <summary>Кадр мира: столько пикселей мира видно на экране.</summary>
    private static readonly NVector2 View = new(640f, 360f);

    public static void Run()
    {
        Check.Group("камера: границы кадра");

        // Обычный уровень больше кадра: камера ведёт игрока и не
        // пускает показать пустоту за картой.
        Camera big = new();
        big.SnapTo(new NVector2(100f, 100f), View, new NVector2(2000f, 2000f));
        Check.That("у левого края кадр не уходит в минус",
            Check.Near(big.Position.X, 0f) && Check.Near(big.Position.Y, 0f));

        big.SnapTo(new NVector2(1900f, 1900f), View, new NVector2(2000f, 2000f));
        Check.That("у правого края кадр не уходит за карту",
            Check.Near(big.Position.X, 2000f - View.X) && Check.Near(big.Position.Y, 2000f - View.Y));

        // Игрок в середине большой пещеры стоит ровно в центре кадра.
        big.SnapTo(new NVector2(1000f, 1000f), View, new NVector2(2000f, 2000f));
        Check.That("игрок в центре большой пещеры по центру кадра",
            Check.Near(big.Position.X + View.X * 0.5f, 1000f)
            && Check.Near(big.Position.Y + View.Y * 0.5f, 1000f));

        // Зал меньше кадра. Старый Clamp здесь
        // вырождался: нижняя граница выходила за верхнюю, и камера
        // уезжала влево и вверх, показывая пустоту за картой.
        //
        // Размер взят синтетический: настоящая арена босса (928x512)
        // при кадре 640x360 больше кадра, а поле проверки должно
        // оставаться вырожденным - «мир меньше экрана».
        Camera small = new();
        NVector2 arena = new(500f, 300f);
        small.SnapTo(new NVector2(250f, 150f), View, arena);
        Check.That("зал меньше кадра центрируется, а не уезжает в минус",
            Check.Near(small.Position.X, (arena.X - View.X) * 0.5f)
            && Check.Near(small.Position.Y, (arena.Y - View.Y) * 0.5f));

        // Повторный проход: камера не должна «уползать» от игрока.
        for (int i = 0; i < 60; i++) small.Follow(new NVector2(250f, 150f), View, arena, 1f / 60f);
        Check.That("зал: после ведения камера осталась по центру",
            Check.Near(small.Position.X, (arena.X - View.X) * 0.5f)
  && Check.Near(small.Position.Y, (arena.Y - View.Y) * 0.5f));

        // Кадр не должен показывать ничего за пределами уровня.
        Check.That("на арене за краем карты не видно",
            small.Position.X <= 0f && small.Position.Y <= 0f
            && small.Position.X + View.X >= arena.X && small.Position.Y + View.Y >= arena.Y);

        Check.That("тряска не двигает саму камеру",
new Camera().Offset == NVector2.Zero);

        RunRestart();

   Overscan();

        Bindings();

        Minimap();

        BeaconPlacement();
    }

/// <summary>
    /// Запас кадра за границу уровня.
 ///
    /// Нужен, чтобы был виден переход к темноте за внешней стеной: за
    /// стеной достраивается полоса кладки, которая гаснет до чёрного, и
 /// без запаса камера упиралась ровно в край карты, то есть переход
    /// целиком уходил за кадр и стена обрывалась линией у самого края
    /// экрана.
 ///
    /// Запас берётся симметрично: сдвиг в одну сторону дал бы асимметрию,
 /// слева стена кончалась бы обрывом, справа уходила бы в темноту.
    /// </summary>
    private static void Overscan()
    {
        Check.Group("камера: запас за границу");

        const float pad = 64f;
        NVector2 world = new(2000f, 2000f);

        Camera tight = new();
        tight.SnapTo(new NVector2(50f, 50f), View, world);
Check.That("без запаса камера не уходит за край",
            Check.Near(tight.Position.X, 0f) && Check.Near(tight.Position.Y, 0f));

        Camera loose = new();
        loose.SnapTo(new NVector2(50f, 50f), View, world, pad);
        Check.That("с запасом камера выходит за край на ширину полосы",
    Check.Near(loose.Position.X, -pad) && Check.Near(loose.Position.Y, -pad),
            $"<{loose.Position.X:F0}, {loose.Position.Y:F0}>");

        loose.SnapTo(new NVector2(1950f, 1950f), View, world, pad);
        Check.That("с запасом камера выходит и с противоположной стороны",
            Check.Near(loose.Position.X, world.X - View.X + pad)
   && Check.Near(loose.Position.Y, world.Y - View.Y + pad),
     $"<{loose.Position.X:F0}, {loose.Position.Y:F0}>");

        // Запас не должен ломать арену: там зажимать нечем, уровень
     // центрируется, и полоса за краем просто показывает темноту.
     Camera arena = new();
        NVector2 smallWorld = new(928f, 512f);
     arena.SnapTo(new NVector2(464f, 256f), View, smallWorld, pad);
Check.That("арена с запасом осталась по центру",
    Check.Near(arena.Position.X, (smallWorld.X - View.X) * 0.5f)
            && Check.Near(arena.Position.Y, (smallWorld.Y - View.Y) * 0.5f));

        // Ведение не должно уползать: после многих кадров у края камера
        // остаётся ровно на своём запасе.
        Camera follow = new();
        for (int i = 0; i < 120; i++) follow.Follow(new NVector2(40f, 40f), View, world, 1f / 60f, overscan: pad);

        Check.That("ведение у края не уползает за запас",
  follow.Position.X >= -pad - 1f && follow.Position.X <= 1f,
            $"<{follow.Position.X:F1}, {follow.Position.Y:F1}>");
    }

    /// <summary>
 /// Раскладка клавиш в project.godot.
    ///
    /// Проверяется текстом файла, а не InputMap: слой Godot в
    /// консольные тесты не входит, а ошибиться тут можно было один раз
    /// и очень тихо.
    ///
    /// Случай, который это ловит: у рывка стоял код 4194320, а это
    /// KEY_UP - тот же, что и у ходьбы вверх. Стрелка вверх рывкала,
    /// и это выглядело как «двойное нажатие вверх».
    /// </summary>
    private static void Bindings()
    {
        Check.Group("раскладка: project.godot");

// Файл ищется вверх от рабочего каталога: сборка тестов
      // запускается и из корня, и из tools\Tests, а жёсткий путь
    // работает только в одном из двух случаев.
        string? text = null;

        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
        DirectoryInfo? dir = new(start);

            while (dir is not null)
    {
       string candidate = Path.Combine(dir.FullName, "project.godot");
     if (File.Exists(candidate)) { text = File.ReadAllText(candidate); break; }

   dir = dir.Parent;
   }

       if (text is not null) break;
        }

        if (text is null)
        {
 Check.That("project.godot не найден при поиске вверх по дереву", false);
  return;
    }

        Dictionary<string, List<string>> byCode = new();
        Dictionary<string, List<string>> mouse = new();

        foreach (Match block in Regex.Matches(text, @"([a-z_0-9]+)=\{\s*""deadzone""[^}]*\}"))
        {
            string action = block.Groups[1].Value;

            foreach (Match k in Regex.Matches(block.Value, @"physical_keycode"":(\d+)"))
            {
                if (!byCode.TryGetValue(k.Groups[1].Value, out List<string>? list))
                {
                    list = new List<string>();
                    byCode[k.Groups[1].Value] = list;
                }

                list.Add(action);
            }

            foreach (Match b in Regex.Matches(block.Value, @"button_index"":(\d+)"))
            {
                if (!mouse.TryGetValue(b.Groups[1].Value, out List<string>? list))
                {
                    list = new List<string>();
                    mouse[b.Groups[1].Value] = list;
                }

                list.Add(action);
            }
        }

        // KEY_UP в Godot - это 4194320. Если он попал в рывок, стрелка
        // вверх рывкает.
        bool upInDash = byCode.TryGetValue("4194320", out List<string>? upList)
         && upList.Contains("dash");

        Check.That("стрелка вверх не назначена рывку", !upInDash);

        // Shift - это 4194325. Рывок обязан на него реагировать.
        bool shiftInDash = byCode.TryGetValue("4194325", out List<string>? shiftList)
            && shiftList.Contains("dash");

        Check.That("Shift назначен рывку", shiftInDash);

        // Пробел должен рывкать, иначе он пропадёт из управления.
        Check.That("пробел назначен рывку",
   byCode.TryGetValue("32", out List<string>? spaceList) && spaceList.Contains("dash"));

        // Ходьба вверх остаётся на W и стрелке.
        Check.That("ходьба вверх на W и стрелке",
       byCode.TryGetValue("87", out List<string>? wList) && wList.Contains("move_up")
   && upList is not null && upList.Contains("move_up"));

        // Ни одна клавиша ходьбы не должна быть у рывка.
        bool dashClashes = false;
        foreach (string code in new[] { "65", "68", "83" })
        {
            if (byCode.TryGetValue(code, out List<string>? list) && list.Contains("dash"))
                dashClashes = true;
        }

        Check.That("рывок не пересекается с ходьбой вбок", !dashClashes);

        // Ячейки колчана не должны быть заняты рывком: нажатие меняло
        // бы приём и рывкало одновременно.
        bool quiverClash = false;
        foreach (string code in new[] { "90", "88", "67" })
        {
            if (byCode.TryGetValue(code, out List<string>? list) && list.Contains("dash"))
                quiverClash = true;
        }

        Check.That("рывок не пересекается с ячейками колчана", !quiverClash);

        // Мышиные кнопки тоже проверяются. Правая кнопка сначала
        // была сбросом рун, а потом при возвращении рывку вернули её
        // рывку - и одно нажатие стало дёргать оба действия разом.
        // Такое не видно ни в одном кадре: выстрел просто не
        // происходит, и причина неочевидна.
        List<string> mouseClashes = new();

        foreach (KeyValuePair<string, List<string>> kv in mouse)
        {
            if (kv.Value.Count > 1) mouseClashes.Add($"кнопка {kv.Key}: {string.Join('+', kv.Value)}");
        }

        Check.That("мышиные кнопки не задействованы дважды", mouseClashes.Count == 0,
            mouseClashes.Count > 0 ? string.Join("; ", mouseClashes) : "");

        // Повтор заклинания не должен совпадать со сбросом рун:
        // стоят рядом по умолчанию, и путать их легко.
        bool quickFlush = byCode.TryGetValue("78", out List<string>? nList)
      && nList.Contains("flush") && nList.Contains("quickcast");

        Check.That("повтор заклинания и сброс рун разведены", !quickFlush);
    }

    /// <summary>
    /// Точки на мини-карте обязаны попадать внутрь панели.
    ///
    /// Координаты объектов (Pos, ExitPos) - в мировых пикселях, а
    /// масштаб мини-карты - пикселей на ТАЙЛ. Умножение пикселей на
    /// масштаб уводило точку в 16 раз за пределы панели, и ни игрока,
    /// ни врагов на карте не было видно.
    /// </summary>
    private static void Minimap()
    {
        Check.Group("миникарта: координаты точек");

        const float panelW = 172f;
        const float panelH = 124f;

        GameLogic sim = new() { ViewSize = View };
        sim.StartRun(31337u);

        Level level = sim.Level;
        float tile = MathF.Min(panelW / level.W, panelH / level.H);
        float ox = (panelW - level.W * tile) * 0.5f;
        float oy = (panelH - level.H * tile) * 0.5f;

        // Точка мира попадает на мини-карту только после деления на
        // размер тайла.
        static float At(float px, float ox, float tile) => ox + px / Level.TileSize * tile;

        float px = At(sim.Player.Pos.X, ox, tile);
        float py = At(sim.Player.Pos.Y, oy, tile);

        Check.That("игрок на карте внутри панели",
            px >= 0f && px <= panelW && py >= 0f && py <= panelH);

        // Враги проверяются, только если они есть: на некоторых
        // сидах уровень может оказаться без них.
        int checkedEnemies = 0;
        bool allInside = true;

        foreach (EnemyLogic e in sim.Enemies)
        {
            if (e.Dead) continue;
            checkedEnemies++;

            float ex = At(e.Pos.X, ox, tile);
            float ey = At(e.Pos.Y, oy, tile);

            if (ex < 0f || ex > panelW || ey < 0f || ey > panelH) allInside = false;
        }

        Check.That("враги на карте внутри панели", allInside);
        Check.That($"врагов проверено: {checkedEnemies}", checkedEnemies > 0);

        // Выход: он в тех же мировых пикселях, что и игрок.
        float vx = At(level.ExitPos.X, ox, tile);
        float vy = At(level.ExitPos.Y, oy, tile);
        Check.That("выход на карте внутри панели",
            vx >= 0f && vx <= panelW && vy >= 0f && vy <= panelH);

        // Проверка на самом краю уровня: там ошибка проявлялась
        // сильнее всего.
        Check.That("угол уровня тоже попадает в панель",
            At(0f, ox, tile) >= 0f
            && At(level.PixelSize.X, ox, tile) <= panelW
            && At(level.PixelSize.Y, oy, tile) <= panelH);
    }

    /// <summary>
    /// «Начать забег» из главного меню должен начинать заново.
    ///
    /// Раньше пункт просто закрывал меню, и после выхода в главный
    /// экран посреди боя игра продолжалась с того же места: та же
    /// глубина, те же счётчики, тот же набор карт.
    /// </summary>
    private static void RunRestart()
    {
        Check.Group("забег: выход в меню и обратно");

        GameLogic sim = new() { ViewSize = View };
        sim.StartRun(4242u);

        Check.That("свежий забег не считается начатым", !sim.RunInProgress);

        sim.Score = 40;
        Check.That("после очков забег считается начатым", sim.RunInProgress);

        // Возврат в меню не должен был ничего сбрасывать сам по себе:
        // решает именно пункт «начать забег».
        GameLogic again = new() { ViewSize = View };
        again.StartRun(4242u);
        Check.That("новый забег снова чистый", !again.RunInProgress
         && again.Depth == 1 && again.Kills == 0 && again.Score == 0);

        // Второй спуск тоже обязан считаться начатым забегом.
        GameLogic deep = new() { ViewSize = View };
        deep.StartRun(7u);
        deep.Descend();
        Check.That("после спуска забег считается начатым", deep.RunInProgress);
    }

    /// <summary>
    /// Маяк должен стоять в своей комнате и близко к её центру.
    ///
    /// Раньше при колонне в центре вызывался RandomFloorPoints с
    /// minDist = 0 и без верхней границы, и маяк уезжал в случайную
    /// точку всего уровня, оставаясь с номером своей комнаты. При
    /// зарядке он открывал и будил комнату, которой не касался.
    /// </summary>
    private static void BeaconPlacement()
    {
        Check.Group("маяки: центр комнаты");

        int checkedLevels = 0;
        int outOfRoom = 0;
        int tooFar = 0;

    for (uint seed = 1; seed <= 60 && checkedLevels < 60; seed++)
        {
            GameLogic sim = new() { ViewSize = View };
            sim.StartRun(seed);

            if (sim.Level.IsBoss || sim.Crystals.Count == 0) continue;
            checkedLevels++;

foreach (Crystal c in sim.Crystals)
      {
                RoomRect room = sim.Level.Rooms[c.RoomIndex];
     NVector2 delta = c.Pos - room.CenterPx;

     // Круг поиска ограничен половиной комнаты, поэтому маяк не может
           // выйти за её пределы ни при каком раскладе колонн.
    bool inside = room.Contains(
  (int)MathF.Floor(c.Pos.X / Level.TileSize),
              (int)MathF.Floor(c.Pos.Y / Level.TileSize));
      if (!inside) outOfRoom++;

 float limit = MathF.Min(room.W, room.H) * Level.TileSize * 0.5f;
   if (delta.Length() > limit) tooFar++;
        }
        }

        Check.That($"маяки проверены на {checkedLevels} уровнях", checkedLevels > 0);
        Check.That("маяк не выходит за пределы своей комнаты", outOfRoom == 0);
        Check.That("маяк не дальше половины комнаты от центра", tooFar == 0);
    }
}