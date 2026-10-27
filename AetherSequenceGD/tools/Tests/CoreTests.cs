using System.Linq;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using Color = Godot.Color;

namespace AetherSequence.Tests;

/// <summary>
/// Ядро: математика и цвета.
///
/// Эти функции перенесены дословно и обязаны вести себя так же, иначе
/// разъедутся все расчёты урона, света и движения.
/// </summary>
internal static class CoreTests
{
    public static void Run()
    {
     ClassTagTests();

        Check.Group("core: математика");

        Check.That("Clamp держит нижнюю границу", GameMath.Clamp(-5f, 0f, 1f) == 0f);
        Check.That("Clamp держит верхнюю границу", GameMath.Clamp(5f, 0f, 1f) == 1f);
        Check.That("Clamp пропускает середину", Check.Near(GameMath.Clamp(0.5f, 0f, 1f), 0.5f));
        Check.That("Clamp01", GameMath.Clamp01(2f) == 1f && GameMath.Clamp01(-1f) == 0f);
        Check.That("ClampI", GameMath.ClampI(99, 0, 10) == 10);

        Check.That("Lerp", Check.Near(GameMath.Lerp(2f, 4f, 0.5f), 3f));
        Check.That("Approach вверх не перелетает", Check.Near(GameMath.Approach(1f, 5f, 10f), 5f));
        Check.That("Approach вниз", Check.Near(GameMath.Approach(9f, 5f, 1f), 8f));

        Check.That("Normalized не делит на ноль",
            GameMath.Normalized(new System.Numerics.Vector2(0f, 0f)) == System.Numerics.Vector2.Zero);
        Check.That("Normalized даёт единицу",
      Check.Near(GameMath.Normalized(new System.Numerics.Vector2(3f, 4f)).Length(), 1f));

        Check.That("FromAngle(0) смотрит вправо",
        Check.Near(GameMath.FromAngle(0f).X, 1f) && Check.Near(GameMath.FromAngle(0f).Y, 0f));
        Check.That("FromAngle(Tau/4) смотрит вниз",
            Check.Near(GameMath.FromAngle(GameMath.Tau * 0.25f).Y, 1f));

        Check.That("CircleRect ловит пересечение",
        GameMath.CircleRect(new System.Numerics.Vector2(5f, 5f), 2f, 0f, 0f, 10f, 10f));
        Check.That("CircleRect не ловит промах",
            !GameMath.CircleRect(new System.Numerics.Vector2(20f, 20f), 2f, 0f, 0f, 10f, 10f));

        Check.Group("core: цвет");

Color a = GameMath.Rgb(0, 100, 200);
        Color b = GameMath.Rgb(200, 100, 0);
      Check.That("Rgb непрозрачный", a.A == 1f);

   // Ожидание считается, а не пишется константой: среднее между 0 и
        // 200/255 - это 100/255, а не 0.5. Раньше здесь стояло 0.5, и
  // проверка падала на правильном коде.
        float midR = (a.R + b.R) * 0.5f;
        Check.That("Mix даёт середину",
        Check.Near(GameMath.Mix(a, b, 0.5f).R, midR, 0.001f),
$"ожидалось {midR:F4}, получено {GameMath.Mix(a, b, 0.5f).R:F4}");

        Check.That("Mix обрезает t", Check.Near(GameMath.Mix(a, b, 5f).R, b.R, 0.001f));
    Check.That("Mix обрезает t вниз", Check.Near(GameMath.Mix(a, b, -5f).R, a.R, 0.001f));
        Check.That("Shade затемняет вдвое", Check.Near(GameMath.Shade(a, 0.5f).G, a.G * 0.5f, 0.01f));
        Check.That("Fade не поднимает альфу", Check.Near(GameMath.Fade(a, 5f).A, 1f, 0.01f));

        // Argb - замена System.Drawing.Color.FromArgb. Порядок аргументов
        // там был (a, r, g, b), и в переносе он сохранён: перепутать
        // alpha с red - ошибка, которая тихо съедает прозрачность.
        Color argb = GameMath.Argb(128, 10, 20, 30);
Check.That("Argb(128,10,20,30) -> alpha=128", Check.Near(argb.A, 128f / 255f, 0.005f),
            $"A={argb.A:F3}");
      Check.That("Argb(128,10,20,30) -> r=10", Check.Near(argb.R, 10f / 255f, 0.005f),
   $"R={argb.R:F3}");

        Color plain = GameMath.Argb(255, 40, 50, 60);
        Check.That("Argb без альфы непрозрачный",
    plain.A == 1f && Check.Near(plain.R, 40f / 255f, 0.005f));

Check.Group("core: граница с движком");

    var num = new System.Numerics.Vector2(12.5f, -3f);
        Godot.Vector2 gd = GameMath.ToGodot(num);
 var back = GameMath.FromGodot(gd);
Check.That("вектор переживает конвертацию туда-обратно",
      Check.Near(back.X, num.X) && Check.Near(back.Y, num.Y), $"{back}");

        UiScale();

   ElementsPalette();
    }

    /// <summary>
    /// Равномерный масштаб интерфейса.
    ///
    /// Раньше в семи экранах масштаб считался поосям:
    /// <c>window / (960, 540)</c>. При 16:9 обе оси совпадают, и
    /// расхождения не видно, поэтому баг прожил незамеченным. В окне
    /// 800x750 выходило 0,833 и 1,389 - интерфейс тянулся по вертикали
    /// в 1,7 раза.
    ///
    /// Проверяется главное: при обычном окне поведение не изменилось
    /// ни на пиксель, а при нестандартном обе оси дают одно число.
    /// </summary>
    private static void UiScale()
    {
Check.Group("core: масштаб интерфейса");

      float wide = GameMath.UniformUiScale(1920f, 1080f);
    Check.That("в окне 1920x1080 масштаб ровно вдвое",
       Check.Near(wide, 2f), $"{wide}");

        float small = GameMath.UniformUiScale(800f, 600f);
        Check.That("в окне 800x600 масштаб по ширине",
    Check.Near(small, 800f / 960f), $"{small}");

    // Узкое окно: по высоте выходит больше, и берётся меньшая ось,
        // чтобы интерфейс вписался с полями, а не растянулся.
        float narrow = GameMath.UniformUiScale(800f, 750f);
        Check.That("в окне 800x750 берётся меньшая ось",
      Check.Near(narrow, 800f / 960f), $"{narrow}");

    Check.That("узкое окно раньше тянулось бы по вертикали",
      !Check.Near(800f / 960f, 750f / 540f, 0.001f),
      $"{800f / 960f} против {750f / 540f}");

// В квадратном окне обе оси дают разное: 1000/960 и 1000/540.
    // Берётся меньшая, то есть по ширине. Приравнивать результат к
   // обеим сразу было бы ошибкой - так он и был написан сначала.
        float square = GameMath.UniformUiScale(1000f, 1000f);
        Check.That("в квадратном окне берётся ось по ширине",
Check.Near(square, 1000f / 960f), $"{square}");
        Check.That("и это меньше, чем по высоте",
        square < 1000f / 540f, $"{square} против {1000f / 540f}");

  // Мусор на входе не должен ломать раскладку.
        Check.That("вырожденный проектный размер не делит на ноль",
   Check.Near(GameMath.UniformUiScale(1920f, 1080f, 0f, 0f), 1f));
    }

    /// <summary>
    /// Палитра стихий - одна на весь проект.
    ///
    /// Цвета стихий были продублированы в четырёх таблицах: в
    /// <c>Elements</c>, в цветах следов рун, в оттенках приёмов лука и
 /// в интерфейсе. Правка одной строки разъезжалась с тремя
 /// другими, и ни один компилятор об этом не говорил: расхождение
    /// видно только глазами в игре.
    ///
    /// Проверка ловит самое частое - случайно возвращённую копию
 /// таблицы вместо обращения к общей.
 /// </summary>
    private static void ElementsPalette()
    {
        Check.Group("core: палитра стихий");

Element[] all = Enum.GetValues<Element>();

   // Рун ровно шесть - это и есть проверка. Само перечисление Element
    // шире: в нём появилась Neutral для клинка Самурая, и стихией её
        // назвать нельзя. Раньше проверка сравнивала длину перечисления
        // с числом рун, и добавление любой не-руны ломало её.
        Check.That("рун ровно шесть", Runes.Order.Length == 6,
            $"рун найдено {Runes.Order.Length}");
        Check.That("руны не повторяются", Runes.Order.Distinct().Count() == Runes.Order.Length);
        Check.That("руны не выходят за перечисление",
            Runes.Order.All(e => all.Contains(e)));
        Check.That("сталь не руна", !Runes.Order.Contains(Element.Neutral));

        // А вот для перечисления проверка строгая: у каждого значения,
     // включая сталь, обязано быть имя и тег файла. Без тега загрузчик
        // картинки упал бы на выходе за границу массива.
        Check.That("у каждого значения есть имя", all.All(e => !string.IsNullOrEmpty(Elements.Name(e))));
    Check.That("у каждого значения есть тег файла", all.All(e => !string.IsNullOrEmpty(Elements.FileTag(e))));
        Check.That("теги файлов не повторяются",
            all.Select(Elements.FileTag).Distinct().Count() == all.Length);

    // Имя и тег обязаны идти в одном порядке: по имени ставится
        // подпись, по тегу грузится картинка. Расхождение порядка
        // означало бы, что руна ОГОНЬ подписана «ЗЕМЛЯ» и показывает
        // картинку земли.
        bool aligned = true;
        for (int i = 0; i < all.Length; i++)
  {
       Color byElement = Elements.Color(all[i]);
       Color byIndex = Elements.Colors[i];

     if (byElement.ToRgba32() != byIndex.ToRgba32()) aligned = false;
        }

        Check.That("Color(e) и Colors[(int)e] совпадают", aligned);

     // Цвета должны быть непрозрачными и различимыми: полупрозрачная
   // стихия в палитре означала бы, что интерфейс и снаряд рисуются
      // разной яркостью.
        Check.That("цвета стихий непрозрачны", all.All(e => Elements.Color(e).A >= 1f));

bool distinct = all.Select(e => Elements.Color(e).ToRgba32()).Distinct().Count() == all.Length;
        Check.That("цвета стихий различимы между собой", distinct);

        PaletteNotCopied();
    }

    /// <summary>
    /// Числа цветов стихий не должны повторяться где-либо ещё.
    ///
 /// Проверка по таблице бессильна: она видит, что сам
    /// <c>Elements.Colors</c> в порядке, и не видит, что кто-то рядом
 /// завёл свою копию. А расхождение выглядит так: правят палитру,
    /// копия остаётся старой, и стихия в интерфейсе и на снаряде
    /// получает разный оттенок - без ошибок компиляции и без
 /// падения тестов.
    ///
    /// Поэтому читаются сами файлы: единственное допустимое место
    /// для этих чисел - <c>src\Combat\Elements.cs</c>.
 /// </summary>
    private static void PaletteNotCopied()
    {
    string? root = ProjectRoot();

        if (root is null)
        {
   Check.That("исходники найдены для проверки палитры", false);
        return;
     }

      (string Label, int R, int G, int B)[] values =
   {
      ("огня", 255, 122, 48),
       ("ветра", 150, 240, 220),
            ("воды", 72, 150, 255),
          ("земли", 196, 150, 70),
            ("тьмы", 168, 92, 255),
          ("света", 255, 226, 130),
        };

        string[] roots = { Path.Combine(root, "src"), Path.Combine(root, "tools") };
     List<string> offenders = new();

        foreach (string dir in roots)
        {
            if (!Directory.Exists(dir)) continue;

foreach (string file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
   string name = Path.GetFileName(file);

   // Сам список значений в этой проверке - не копия палитры, а
  // эталон, с которым сверяются остальные файлы.
  if (name.Equals("Elements.cs", StringComparison.OrdinalIgnoreCase)
    || name.Equals("CoreTests.cs", StringComparison.OrdinalIgnoreCase))
    continue;

          string text = File.ReadAllText(file);

    foreach ((string label, int r, int g, int b) in values)
         {
       string pattern = System.Text.RegularExpressions.Regex.Escape($"{r}, {g}, {b}")
            .Replace(", ", @",\s*");

        if (System.Text.RegularExpressions.Regex.IsMatch(text, pattern))
      offenders.Add($"{Path.GetFileName(file)}: {label}");
     }
 }
        }

        Check.That("цвета стихий не скопированы в другие файлы", offenders.Count == 0,
        string.Join("; ", offenders));
    }

    /// <summary>Теги классов: разбор не должен молчать.</summary>
    ///
    /// Тег приходит из командной строки и из файла настроек, то есть
    /// набирается руками. Сравнение было регистрозависимым, и
    /// <c>--class=MAGE</c> молча запускал игру за стрелка: снимок кадра
    /// выглядел исправным, я снял дважды "мага" и получил стрелка дважды.
    /// Проверка закрывает и регистр, и сам факт молчаливого отката.
    /// </summary>
    private static void ClassTagTests()
    {
        Check.Group("Теги классов");

        PlayerClass[] all = Enum.GetValues<PlayerClass>();
        Check.That("у каждого класса есть тег файла",
            all.All(c => !string.IsNullOrEmpty(CharacterClasses.FileTag(c))));
        Check.That("теги классов не повторяются",
            all.Select(CharacterClasses.FileTag).Distinct().Count() == all.Length);

        foreach (PlayerClass c in all)
        {
            string tag = CharacterClasses.FileTag(c);

            Check.That($"тег '{tag}' разбирается обратно в свой класс",
                CharacterClasses.FromFileTag(tag) == c);

            Check.That($"тег '{tag.ToUpperInvariant()}' в верхнем регистре разбирается так же",
                CharacterClasses.FromFileTag(tag.ToUpperInvariant()) == c);

            Check.That($"тег '{tag.ToUpperInvariant()}' НЕ разбирается как стрелок, если это не он",
                tag.ToUpperInvariant() == "ARCHER" || CharacterClasses.FromFileTag(tag.ToUpperInvariant()) != PlayerClass.Archer);
        }

        // Неизвестная строка обязана откатываться на стрелка, но не молча:
        // разбор печатает предупреждение. Само значение проверить нечем -
        // в тестах нет перехвата вывода, - зато видно, что метод не бросает.
        Check.That("неизвестный тег не бросает исключение",
            CharacterClasses.FromFileTag("такого класса нет") == PlayerClass.Archer);
    }

    /// <summary>Корень проекта: ищем снизу вверх по дереву каталогов.</summary>
    private static string? ProjectRoot()
    {
        foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
       DirectoryInfo? dir = new(start);

          while (dir is not null)
   {
  if (File.Exists(Path.Combine(dir.FullName, "project.godot"))) return dir.FullName;

     dir = dir.Parent;
    }
        }

        return null;
    }
}