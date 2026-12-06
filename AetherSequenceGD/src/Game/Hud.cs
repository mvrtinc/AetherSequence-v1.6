using AetherSequence.Art;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;
using NVector2 = System.Numerics.Vector2;

// Точечное включение, см. PlayerLogic: здесь null - это «интерфейс ещё не готов».
#nullable enable

namespace AetherSequence.Game;

/// <summary>
/// Игровой интерфейс: здоровье, мана, опыт, полоса рун, глубина, счётчик
/// врагов и мини-карта.
///
/// Узел намеренно без камеры: World кладёт его в отдельный CanvasLayer,
/// поэтому интерфейс не едет вместе с миром. Раньше он был частью мира и
/// полосы уезжали за край экрана вместе с игроком.
///
/// Всё рисуется одним узлом через <c>_Draw</c>, без Control-узлов и шрифтов.
/// Причина практическая: в старой версии интерфейс был нарисован примитивами,
/// и переносить его на Label с системным шрифтом значило бы получить другой
/// вид и другие метрики. А главное - весь HUD держится на одном слое и не
/// раздувает дерево сцены панелями.
///
/// Системный шрифт использовать нельзя: кириллица в нём может отсутствовать,
/// и надписи вроде «ЗАЧИЩЕНО» превратились бы в квадраты.
/// </summary>
internal sealed partial class Hud : Node2D
{
/// <summary>Размер мира, в координатах которого считается раскладка HUD.</summary>
    private float ViewW => _layoutSize.X;
    private GVector2 _layoutSize = new(960f, 540f);
    internal GVector2 LayoutSize => _layoutSize;
    internal Rect2 LeftPanelScreenBounds => new(
        GVector2.Zero,
        new GVector2(48f + MathF.Max(HudLayout.VitalsWidth(ViewW), _sim.Player.Class == PlayerClass.Archer ? 272f : 0f),
            _sim.Player.Class == PlayerClass.Mage ? 88f : 280f) * Scale);


    /// <summary>
    /// Верх блока Дыхания и эха у Самурая. Ставится в <c>DrawVitals</c>
    /// вместе с полосой опыта, от которой он отсчитывается.
    /// </summary>
    private float _samPanelY = 78f;

    private float ViewH => _layoutSize.Y;

    private GameLogic _sim = default!;

    private Font _font = default!;

    public void Setup(GameLogic sim)
    {
        _sim = sim;
        _font = ThemeDB.FallbackFont;
    }

    public override void _Ready()
    {
        TopLevel = true;
        UpdateLayout();
    }

    private void UpdateLayout()
    {
        GVector2 viewport = GetViewport().GetVisibleRect().Size;
        var layout = HudLayout.Compute(viewport.X, viewport.Y, UiScale, NativeUi);
        Scale = new GVector2(layout.Scale, layout.Scale);
        _layoutSize = new GVector2(layout.Width, layout.Height);
    }

    /// <summary>
    /// Перерисовка каждый кадр.
    ///
    /// Именно каждый, а не по событию: полосы, руны и мини-карта меняются
    /// постоянно, и отслеживать эти изменения вручную значило бы забыть
    /// про одну из них.
    /// </summary>
    /// <summary>
    /// Масштаб интерфейса поверх раскладки под окно.
    ///
    /// Меняется из настроек в диапазоне 0.8..1.4. Размер виртуального
    /// холста меняется вместе с масштабом, сохраняя панели у краёв.
    /// </summary>
    public float UiScale = 1f;

    /// <summary>
    /// Интерфейс тянется вместе с окном.
    ///
    /// Выключается настройкой «ИНТЕРФЕЙС В ОКНЕ». При выключенной
  /// настройке узел рисуется без дробного масштаба, и мышь
    /// переводится в координаты раскладки тем же множителем.
 /// </summary>
    public bool NativeUi = true;

    /// <summary>Показывать счётчик кадров.</summary>
    public bool ShowFps;

    /// <summary>
    /// Показывать миникарту.
    ///
    /// Её можно убрать: на невысоком окне панель занимает заметную
    /// часть экрана, а на маленьком - почти всю правую треть.
 /// </summary>
    public bool ShowMinimap = true;

    /// <summary>
    /// Обводить цель мягкого захвата.
    ///
    /// Без обводки не видно, по кому бьёт: прицел стоит на курсоре,
    /// а уход стрелы может быть в другую точку.
    /// </summary>
    public bool ShowTargetLock = true;

    /// <summary>
    /// Рисовать свой прицел.
    ///
    /// Системный курсор на чёрной пещере почти не виден, а играть
    /// приходится именно в темноте. Пока включено, системный курсор
 /// прячется, иначе на экране окажутся сразу два.
    /// </summary>
    public bool OwnCrosshair;

    /// <summary>
    /// Счётчик кадров.
    ///
    /// Обновляется раз в полсекунды: пересчитывать каждый кадр - значит
    /// печатать в консоль 60 раз в секунду и самому замедлять игру.
 /// </summary>
    private float _fpsTime;

    private int _fpsFrames;

    private float _fpsValue;

    public override void _Process(double delta)
  {
        UpdateLayout();
    if (ShowFps)
     {
      _fpsTime += (float)delta;
   _fpsFrames++;
       if (_fpsTime >= 0.5f)
  {
         _fpsValue = _fpsFrames / _fpsTime;
   _fpsTime = 0f;
     _fpsFrames = 0;
        }
        }

        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawCanvas();
    }

    /// <summary>
    /// Всё рисование вынесено сюда, а не оставлено в <c>_Draw</c>.
    ///
    /// <c>TopLevel</c> сбрасывает трансформацию камеры, но Godot всё равно
    /// считает координаты рисования от текущей позиции узла. Нулевая
    /// позиция здесь принципиальна: она делает координаты HUD экранными.
    /// </summary>
private void DrawCanvas()
    {
        PlayerLogic p = _sim.Player;

        // Экранная вспышка поверх мира, под интерфейсом. Данные для неё
        // всегда были в симуляции (FlashColor/FlashAmount), но рисовать
        // их было некому: красной вспышки урона игрока не существовало.
        if (_sim.FlashAmount > 0.01f)
        {
            DrawRect(new Rect2(0f, 0f, ViewW, ViewH),
                GameMath.Fade(_sim.FlashColor, _sim.FlashAmount * 0.55f));
        }

        DrawTargetLock();
   DrawVitals(p);
        DrawQuiver(p);
    DrawSamurai(p);

   // Полоса стихий нужна магу и стрелку. У Самурая нет ни рун, ни
        // лука: шесть крупных кнопок внизу экрана были для него
    // пустым шумом, занимали пол-экрана и ничего не нажималось.
if (p.Class != PlayerClass.Samurai) DrawRuneBar(p);

    DrawTopBar();
      DrawBanner();
     DrawSpellName();
    DrawAnnouncement();

    // Миникарта по настройке: на маленьком окне она занимает
        // заметную часть экрана, и кто-то предпочитает её убрать.
     if (ShowMinimap) DrawMinimap();

        // Свой прицел рисуется последним: он должен лежать поверх
        // всего, иначе тонкие линии интерфейса прорезали бы его.
   if (OwnCrosshair) DrawCrosshair();
    }

    /// <summary>
    /// Метка захваченной цели.
    ///
    /// Мягкий захват выбирает цель сам, и без метки игрок не видел
    /// бы, по кому бьёт: прицел стоит на курсоре, а урон уходит в
    /// другую точку. Обводка рисуется вокруг цели, а не на курсоре.
 /// </summary>
private void DrawTargetLock()
    {
        EnemyLogic? target = _sim.LockedTarget;

        if (!ShowTargetLock || target is null || target.Dead) return;

        // Цель живёт в мировых координатах и смотрит через камеру,
        // а HUD рисуется в экранных. Перевод - тот же, что у миникарты.
        Vector2 screen = ToScreen(target.Pos);
        float size = 11f;

        Color c = Palette.Flow;

        DrawArc(screen, size, 0f, Mathf.Tau, 16, GameMath.Fade(c, 0.9f), 1.5f);
    DrawArc(screen, size * 0.45f, 0f, Mathf.Tau, 12, GameMath.Fade(c, 0.6f), 1f);
    }

    /// <summary>
    /// Свой прицел вместо системного.
    ///
    /// Системный курсор на чёрной пещере почти не виден, а играть
    /// приходится именно в темноте. При включённом своём прицеле
    /// системный прячется, иначе на экране оказались бы сразу два.
    /// </summary>
private void DrawCrosshair()
    {
   // Курсор приходит в пикселях окна, а рисуем мы в координатах
        // 960x540. Делим на масштаб самого узла, а не на отношение
        // окна к кадру: узел увеличен ещё и настроенным UiScale, и при
    // ненулевом масштабе прицел уезжал бы от курсора.
        GVector2 mouse = GetViewport().GetMousePosition();
        float x = mouse.X / Scale.X;
        float y = mouse.Y / Scale.Y;

   // Прицел в полоске рун бесполезен и только мешает: там и так
    // шесть крупных кнопок.
        if (_sim.Player.Class != PlayerClass.Samurai && MathF.Abs(x - ViewW * 0.5f) < 180f && y > ViewH - 90f) return;

        Color c = GameMath.Argb(210, 255, 240, 190);

   DrawRect(new Rect2(x - 7f, y - 1f, 5f, 2f), c);
  DrawRect(new Rect2(x + 3f, y - 1f, 5f, 2f), c);
        DrawRect(new Rect2(x - 1f, y - 7f, 2f, 5f), c);
        DrawRect(new Rect2(x - 1f, y + 3f, 2f, 5f), c);
  }

    /// <summary>
    /// Мировая точка в координатах HUD.
    ///
    /// HUD живёт в отдельном слое и не делит трансформацию с камерой,
    /// поэтому мировая точка пересчитывается вручную.
    /// </summary>
private Vector2 ToScreen(NVector2 world)
    {
        // Координаты камеры включают зум, сдвиг и тряску. После этого
        // переводим точку из пикселей viewport в текущую раскладку HUD.
        GVector2 viewportPoint = GetViewport().GetCanvasTransform() * GameMath.ToGodot(world);
        return viewportPoint / Scale;
    }

    // --- Здоровье, мана, опыт.

private void DrawVitals(PlayerLogic p)
    {
     const float x = 48f;
        const float y = 24f;
    float w = HudLayout.VitalsWidth(ViewW);
        const float bar = 18f;

        // У Самурая маны нет: ни заклинаний, ни лука. Постоянно полная
  // полоса была бы враньём в интерфейсе, поэтому она просто не рисуется.
  bool hasMana = p.Class != PlayerClass.Samurai;

        Bar(new Rect2(x, y, w, bar), p.Hp / Math.Max(1f, p.MaxHp), Palette.Health);

        float under = y + bar + 5f;
        if (hasMana)
        {
  Bar(new Rect2(x, under, w, bar - 6f), p.Mana / Math.Max(1f, p.MaxMana), Palette.Mana);
  }

// Опыт: полоса под основными. Показывается всегда, даже при нуле -
        // игрок должен видеть, до какого уровня ещё далеко.
        //
        // У Самурая маны нет, поэтому полоса опыта поднимается под само
        // здоровье. Раньше она стояла на месте маны (y=70), и между HP и
        // опытом зияла пустая полоса в 28 пикселей: интерфейс выглядел
        // так, будто из него выпала одна строка.
        float xpY = hasMana ? y + bar * 2f + 10f : y + bar + 5f;
        _samPanelY = xpY + 13f;

        Bar(new Rect2(x, xpY, w, 6f), p.Xp / Math.Max(1f, p.XpToNextLevel), Palette.Xp);

        Text(new GVector2(x + 8f, y + 13f), $"HP {MathF.Ceiling(p.Hp):F0}/{p.MaxHp:F0}", Palette.Paper);
if (hasMana) Text(new GVector2(x + 8f, y + bar + 14f), $"МАНА {MathF.Ceiling(p.Mana):F0}", Palette.Paper);

   // Уровень: число в кружке слева от полос, чтобы взгляд сразу видел
        // число, а не искал его.
        float cx = x - 22f;
    float cy = y + bar;
    DrawCircle(new GVector2(cx, cy), 17f, GameMath.Argb(210, 20, 17, 30));
    DrawArc(new GVector2(cx, cy), 17f, 0f, Mathf.Tau, 24, Palette.PanelEdge, 1.5f);
        CenteredText(new GVector2(cx, cy + 6f), p.Level.ToString(), Palette.Flow, 16);
    }

    private void Bar(Rect2 rect, float ratio, Color color)
    {
        ratio = GameMath.Clamp01(ratio);

        DrawRect(rect, GameMath.Argb(190, 12, 10, 20));

        Rect2 fill = new(rect.Position, new GVector2(rect.Size.X * ratio, rect.Size.Y));
        DrawRect(fill, color);

        // Блик по верхней кромке. Без него полоса выглядит плоским
        // прямоугольником и не читается как «уровень», а как «плашка».
        DrawRect(new Rect2(rect.Position, new GVector2(rect.Size.X * ratio, 2f)),
            GameMath.Fade(Colors.White, 0.22f));

        DrawRect(rect, GameMath.Argb(150, 0, 0, 0), false, 1f);
    }

    // --- Панель Самурая.

    /// <summary>
    /// Панель Самурая: Дыхание, готовность ультимейта с отсчётом,
    /// перезарядка эха, окно цепочки и обратная связь по последнему
    /// рывку.
    ///
    /// Живёт в том же HUD и на том же месте, где у стрелка стоит колчан:
 /// это не отдельный интерфейс, а ещё одна ветка существующего.
    ///
    /// Всё значение берётся из <see cref="SamuraiLogic"/> в тот же кадр,
    /// что и рисуется. Ничего не вычисляется здесь заново: интерфейс не
 /// пересчитывает правила, он их показывает.
    /// </summary>
    private void DrawSamurai(PlayerLogic p)
    {
        if (p.Class != PlayerClass.Samurai) return;

        Entities.Samurai.SamuraiLogic s = p.Samurai;

const float x = 48f;
        float w = HudLayout.VitalsWidth(ViewW);

// Панель стоит сразу под полосой опыта. Координата не своя:
        // её выставляет DrawVitals, который и рисует опыт. Раньше здесь
        // стояло жёсткое 78, и полосы разъезжались - опыт уехал на 70,
        // а панель осталась на 78, между ними зияла дыра.
        float y = _samPanelY;

        // --- Дыхание.
        bool ready = s.UltReady;
        Color breathColor = ready ? Palette.Gold : Entities.Samurai.SamuraiLogic.SamuraiColor;

Bar(new Rect2(x, y, w, 16f), s.Breath / Entities.Samurai.SamuraiTuning.BreathMax, breathColor);

        // Цвет подписи - по контрасту с заливкой. Раньше стоял
        // светлый, и на полном Дыхании надпись «ДЫХАНИЕ 100» тонула в
// белом пятне ровно тогда, когда ресурс стоило потратить.
        bool brightBar = ready
            || s.Breath / Entities.Samurai.SamuraiTuning.BreathMax > 0.45f;

        Text(new GVector2(x + 8f, y + 12f), $"ДЫХАНИЕ {MathF.Ceiling(s.Breath):F0}",
            brightBar ? Palette.Void : Palette.Paper);
      y += 24f;

// --- Готовность ультимейта.
      if (ready)
        {
   // Полоса окна: видно, сколько осталось нажать. Без неё окно в 3.5
            // секунды ощущалось бы как «ничего не произошло».
 float window = Entities.Samurai.SamuraiTuning.UltReadyWindow;
            Bar(new Rect2(x, y, w, 8f), GameMath.Clamp01(s.UltReadyLeft / window), Palette.Gold);
Text(new GVector2(x + 8f, y + 20f), $"УЛЬТИМЕЙТ ГОТОВ  V - {s.UltReadyLeft:F1}с", Palette.Gold);
    y += 28f;
        }
        else if (s.UltLostFlash > 0f)
        {
Text(new GVector2(x + 8f, y + 12f), "УЛЬТИМЕЙТ УПУЩЕН", Palette.Danger);
            y += 18f;
   }
        else
        {
    Text(new GVector2(x + 8f, y + 12f), "УЛЬТИМЕЙТ  V", Palette.Muted);
  y += 18f;
        }

// --- Перезарядка эха.
        //
        // Подпись ставится НИЖЕ полосы, а не поверх неё: строка идёт
        // во всю ширину блока, и при базовой линии в +9 буквы
 // ложились прямо на заполненную часть полосы.
        float echoCd = Entities.Samurai.SamuraiTuning.EchoCooldown;
        float echoReady = GameMath.Clamp01(s.EchoCooldownLeft / echoCd);
 Bar(new Rect2(x, y, w * (1f - echoReady), 6f), 1f,
     GameMath.Fade(Entities.Samurai.SamuraiLogic.EchoColor, 0.75f));
        Text(new GVector2(x + 8f, y + 17f),
    s.EchoCooldownLeft > 0f
         ? $"ЭХО  R - {s.EchoCooldownLeft:F1}с"
       : "ЭХО ПУСТОТЫ ГОТОВО  R", Palette.Muted);
        y += 26f;

        // --- Окно цепочки. Это главная обратная связь: без неё игрок
        // не понимает, что следующий рывок доступен именно сейчас.
        if (s.ChainOpen)
    {
 float window = Entities.Samurai.SamuraiTuning.ChainWindow;
Bar(new Rect2(x, y, w, 8f), GameMath.Clamp01(s.ChainWindowLeft / window), Palette.Health);
      // Подпись ниже полосы, а не на ней. Полоса красная, надпись тоже
        // красная, и при базовой линии в +9 буквы ложились прямо на
    // заливку - строка читалась как каша из двух наездов.
   Text(new GVector2(x + 8f, y + 21f), $"ЦЕПОЧКА {s.ChainCount} - НАЖМИ АТАКУ", Palette.Health);
       y += 30f;
        }
        else if (s.HitFlash > 0.05f)
        {
            Text(new GVector2(x + 8f, y + 12f), "ПОПАДАНИЕ", Entities.Samurai.SamuraiLogic.SamuraiColor);
        }
else if (s.MissFlash > 0.05f)
     {
// Промах стоит цепочки и Дыхания: оба следствия названы, потому
        // что игрок в темноте промахивается часто и должен видеть цену
      // сразу, а не догадываться по следующему кадру.
        Text(new GVector2(x + 8f, y + 12f),
      $"ПРОМАХ - ЦЕПОЧКА ОБОРВАНА, ДЫХАНИЕ -{Entities.Samurai.SamuraiTuning.BreathOnMiss:F0}",
      Palette.Danger);
     }
  else if (s.State == Entities.Samurai.SamuraiState.Dashing)
  {
  Text(new GVector2(x + 8f, y + 12f), "РАССЕЧЕНИЕ", Entities.Samurai.SamuraiLogic.SamuraiColor);
}
      else if (s.State == Entities.Samurai.SamuraiState.Ultimate
              || s.State == Entities.Samurai.SamuraiState.UltimateEnd)
        {
         Text(new GVector2(x + 8f, y + 9f),
    $"ТЫСЯЧА РАССЕЧЕНИЙ  {s.UltHitsDone}", Palette.Gold);
        }
    }

    // --- Полоса рун.

    /// <summary>
    /// Колчан стрелка: три ячейки, натяжение, фокус и полоса зарядки.
    ///
    /// Рисуется только стрелку. У мага ресурсов стрелка нет, и пустые
    /// ячейки в его интерфейсе были бы шумом: компоновка и так прыгает
    /// при смене класса, а лишние пустые рамки выглядели бы как ошибка.
    /// </summary>
    private void DrawQuiver(PlayerLogic p)
    {
        if (p.Class != PlayerClass.Archer) return;

const float cellW = 84f;
        const float cellH = 62f;
        const float gap = 10f;

        // Колчан растёт от левого края экрана, а не центрируется: он
        // принадлежит панели состояния слева, где уже висят полосы.
        const float x = 48f;
        const float y = 96f;

        for (int slot = 0; slot < 3; slot++)
        {
            Rect2 cell = new(x + slot * (cellW + gap), y, cellW, cellH);
            bool active = p.QuiverSlot == slot;

            DrawRect(cell, GameMath.Argb(200, 12, 10, 20));
            DrawRect(cell, active ? Palette.Flow : Palette.PanelEdge, false, active ? 2f : 1f);

            // Имя приёма крупно, руна под ним: по этой ячейке видно, чем
            // стрелок сейчас стреляет, не читая мелкий текст.
            TechniqueDef tech = TechniqueSet.Get(p.Quiver[slot]);
            CenteredText(new GVector2(cell.Position.X + cellW * 0.5f, cell.Position.Y + 22f),
                tech.Name, active ? Palette.Paper : Palette.Muted, 12);

Element remembered = p.QuiverMemory[slot];
            int lvl = p.QuiverMemoryLevel[slot];
            CenteredText(new GVector2(cell.Position.X + cellW * 0.5f, cell.Position.Y + 44f),
                Elements.Glyph(remembered) + (lvl > 0 ? $" {lvl + 1}" : string.Empty),
                Elements.Color(remembered), 13);

            /// Номер ячейки: переключение идёт клавишами Z X C, и без подписи
            // игрок не свяжет нажатие с рамкой.
            Text(new GVector2(cell.Position.X + 4f, cell.Position.Y + 12f),
                (slot + 1).ToString(), active ? Palette.Flow : Palette.PanelEdge, 11);

     Text(new GVector2(cell.Position.X + 4f, cell.Position.Y + cellH - 6f),
        "ZXC"[slot].ToString(), active ? Palette.Flow : Palette.Muted, 10);
        }

        // Натяжение: главный ресурс стрелка. Полоса узкая, потому что
        // вертикали уровня нужно место под карту.
        float barY = y + cellH + 16f;
        Bar(new Rect2(x, barY, 190f, 14f), p.Tension / Math.Max(1f, p.TensionMax), Palette.Gold);
        Text(new GVector2(x + 6f, barY + 11f), "НАТЯЖЕНИЕ", p.Tension / Math.Max(1f, p.TensionMax) > 0.45f ? Palette.Void : Palette.Paper, 9);

        // Фокус: копится от попаданий и тратится на PERFECT FOCUS.
        Bar(new Rect2(x, barY + 19f, 190f, 10f), p.Focus / ArcherCombat.FocusMax,
            GameMath.Rgb(150, 110, 255));
        Text(new GVector2(x + 6f, barY + 28f), "ФОКУС", p.Focus / ArcherCombat.FocusMax > 0.45f ? Palette.Void : Palette.Paper, 9);

        // Зарядка лука идёт только пока ЛКМ нажата, и её легко пропустить,
        // поэтому окно идеала показано яркой отметкой на полосе.
        if (p.BowHeld > 0f)
        {
            float charge = ArcherCombat.Draw01(p.BowHeld);
            const float barW = 190f;
            float cy = barY + 44f;
            Bar(new Rect2(x, cy, barW, 10f), charge, Palette.Flow);

            float perfectFrom = x + barW * ArcherCombat.PerfectLow;
            float perfectTo = x + barW * ArcherCombat.PerfectHigh;
            DrawRect(new Rect2(perfectFrom, cy - 2f, perfectTo - perfectFrom, 14f),
                GameMath.Argb(120, 255, 255, 130));

            if (ArcherCombat.IsPerfect(p.BowHeld))
            {
                CenteredText(new GVector2(x + barW * 0.5f, cy + 26f), "ИДЕАЛЬНО", Palette.Flow, 12);
            }
        }

        // Серия попаданий: единственное место, где она видна, и по ней
        // видно, работает ли бонус за серию.
        if (p.HitStreak >= ArcherCombat.StreakBonusFrom)
        {
            Text(new GVector2(x, barY + 72f), $"СЕРИЯ {p.HitStreak}", Palette.Flow, 11);
        }
    }

    /// <summary>Шкала прогресса с подписью. Общая для натяжения и фокуса.</summary>

    /// <summary>
    /// Шесть рун снизу по центру.
    ///
    /// Под каждой - буква и рамка. Закрытые руны тусклые: у мага Земля и
    /// Свет открываются по прогрессу, и без этого было бы непонятно, почему
    /// нажатие не срабатывает. Подсвечивается выбранная и та, что сейчас
    /// лежит в буфере.
    /// </summary>
/// <summary>
    /// Полоса рун мага.
    ///
    /// Рисуется только магу: у стрелка цифры 1-6 держат лук, и показывать
    /// ему рунный буфер значило бы рисовать чужую механику.
    /// </summary>
private void DrawRuneBar(PlayerLogic p)
    {
        if (p.Class != PlayerClass.Mage)
        {
     DrawBowRuneBar(p);
 return;
  }

        SpellBuffer? buffer = p.Buffer;
        const float size = 44f;
        const float gap = 10f;
        float total = 6 * size + 5 * gap;
        float x = (ViewW - total) * 0.5f;
        float y = ViewH - size - 26f;

        Element[] pending = buffer is null ? Array.Empty<Element>() : buffer.Sequence.ToArray();

        for (int slot = 0; slot < 6; slot++)
        {
            Rect2 cell = new(x + slot * (size + gap), y, size, size);
            Element e = Runes.Order[slot];
            bool unlocked = p.RuneUnlocked[slot];
            bool queued = Array.IndexOf(pending, e) >= 0;
            bool selected = p.SelectedRune == slot;

            Color baseColor = unlocked ? Elements.Color(e) : GameMath.Rgb(46, 42, 62);
            float fill = queued ? 0.55f : selected ? 0.32f : 0.16f;

            DrawRect(cell, GameMath.Argb(200, 12, 10, 20));
            DrawRect(cell, GameMath.Fade(baseColor, fill));

            DrawRect(cell, selected
                ? Palette.Flow
                : queued ? GameMath.Fade(baseColor, 0.9f) : Palette.PanelEdge, false, selected ? 2f : 1f);

            Color textColor = unlocked ? Palette.Paper : GameMath.Rgb(96, 90, 120);
            CenteredText(new GVector2(cell.Position.X + size * 0.5f, cell.Position.Y + size * 0.62f),
                unlocked ? Elements.Glyph(e) : "?", unlocked ? textColor : GameMath.Fade(textColor, 0.9f), 20);

            // Имя стихии под ячейкой: буквы мало, а на ранних уровнях игрок
            // ещё не помнит раскладку.
Text(new GVector2(cell.Position.X + 3f, cell.Position.Y + size + 13f),
  unlocked ? Elements.Name(e) : "ЗАКРЫТА",
         unlocked ? Palette.Paper : GameMath.Rgb(96, 90, 120), 9);
        }

        // Набранная комбинация над полосой. Это главная подсказка при вводе:
        // без неё не видно, из чего собирается заклинание.
if (buffer is null || buffer.RuneCount == 0) return;
     CenteredText(new GVector2(ViewW * 0.5f, y - 14f), buffer.ComboText, Palette.Paper, 18);
    }

    /// <summary>
    /// Полоса рун лука для стрелка.
    ///
 /// Раньше полоса рун рисовалась только магу, и у стрелка на том же месте
    /// было пусто: руны лука набираются теми же клавишами 1-6, но их
    /// уровень негде было увидеть. Игрок не понимал, во сколько раз
    /// сильнее выстрел после третьего нажатия той же руны.
    ///
    /// Повтор руны поднимает уровень до 4, поэтому в ячейке видно и
    /// стихию, и ступень.
 /// </summary>
    private void DrawBowRuneBar(PlayerLogic p)
    {
  const float size = 44f;
      const float gap = 10f;
        float total = 6 * size + 5 * gap;
        float x = (ViewW - total) * 0.5f;
        float y = ViewH - size - 26f;

      Element current = p.PendingRuneCount > 0 ? p.PendingRune : p.QuiverMemory[p.QuiverSlot];
        int level = p.PendingRuneCount > 0 ? p.PendingRuneCount : p.QuiverMemoryLevel[p.QuiverSlot];

        for (int slot = 0; slot < 6; slot++)
        {
            Rect2 cell = new(x + slot * (size + gap), y, size, size);
    Element e = Runes.Order[slot];
            bool unlocked = p.BowRuneUnlocked[slot];
    bool active = current == e;

            Color runeColor = Elements.Color(e);
    float fill = active ? 0.45f : 0.14f;

DrawRect(cell, GameMath.Argb(200, 12, 10, 20));
      DrawRect(cell, GameMath.Fade(runeColor, fill));
     DrawRect(cell, active ? Palette.Flow : Palette.PanelEdge, false, active ? 2f : 1f);

      // Рисунок руны с диска, если он есть. Ячейка 44x44, картинка
    // 16x16: увеличение втрое с фильтром Nearest, поэтому пиксели
      // остаются квадратными, а не превращаются в мыло.
      ImageTexture? runeArt = Assets.TryLoadUi($"rune_{Elements.FileTag(e)}.png");

      if (runeArt is not null)
    {
     float inset = 6f;
     float side = size - inset * 2f;
     Color tint = unlocked ? Colors.White : GameMath.Rgb(96, 90, 120);

      DrawTextureRect(runeArt, new Rect2(
      cell.Position.X + inset, cell.Position.Y + inset, side, side), false, tint);
      }
else
      {
    CenteredText(new GVector2(cell.Position.X + size * 0.5f, cell.Position.Y + size * 0.58f),
        unlocked ? Elements.Glyph(e) : "?",
unlocked ? Palette.Paper : GameMath.Rgb(96, 90, 120), 20);
      }

    // Ступень руны: цифра в углу. Без неё уровень не виден, а он и
      // есть то, ради чего руну нажимают повторно.
            if (active && level > 1)
            {
       Text(new GVector2(cell.Position.X + size - 12f, cell.Position.Y + 13f),
        level.ToString(), Palette.Flow, 12);
            }

Text(new GVector2(cell.Position.X + 3f, cell.Position.Y + size + 13f),
     unlocked ? Elements.Name(e) : "ЗАКРЫТА",
     unlocked ? Palette.Paper : GameMath.Rgb(96, 90, 120), 9);
        }

        // Подсказка над полосой: руны набираются повтором той же клавиши,
     // и без неё это неочевидно.
        CenteredText(new GVector2(ViewW * 0.5f, y - 14f),
    level > 1 ? $"{Elements.Name(current)} {level}" : Elements.Name(current),
      Palette.Paper, 18);
    }

    // --- Верхняя полоса.

    private void DrawTopBar()
    {
        Text(new GVector2(ViewW * 0.5f - 4f, 34f), $"ГЛУБИНА {_sim.Depth}", Palette.Paper, 18, Center: true);
        Text(new GVector2(ViewW * 0.5f - 4f, 52f), $"УБИТО {_sim.Kills}   ОЧКИ {_sim.Score}", Palette.Muted, 12, Center: true);

        if (!_sim.Level.IsBoss)
        {
            Text(new GVector2(ViewW * 0.5f - 4f, 70f), $"ОСТАЛОСЬ {_sim.EnemiesLeft}", Palette.Muted, 12, Center: true);
        }

        // Подсказка по классу: пока игра не началась как следует, полезно
        // видеть, что именно за персонаж.
        Text(new GVector2(ViewW - 24f, 34f), CharacterClasses.Name(_sim.Player.Class), Palette.Muted, 14, Right: true);

   // Счётчик кадров в углу: на слабой машине без него не понять, что
    // игра идёт плавно или встала.
     if (ShowFps)
        {
  Text(new GVector2(ViewW - 24f, 16f), $"{_fpsValue:F0} FPS", Palette.Muted, 10, Right: true);
   }
    }

    // --- Всплывающие надписи.

    private void DrawBanner()
    {
        if (_sim.BannerTimer <= 0f || _sim.Banner.Length == 0) return;
        CenteredText(new GVector2(ViewW * 0.5f, 150f), _sim.Banner, Palette.Paper, 30);
    }

    private void DrawSpellName()
    {
        if (_sim.SpellTimer <= 0f || _sim.SpellAnnouncement.Length == 0) return;

        // Имя только что брошенного заклинания. Цвет заклинания, а не
        // белый: так видно, какая стихия сработала, не читая текст.
        float fade = GameMath.Clamp01(_sim.SpellTimer / 1.1f);
        CenteredText(new GVector2(ViewW * 0.5f, ViewH * 0.32f), _sim.SpellAnnouncement,
            GameMath.Fade(_sim.SpellColor, fade), 22);

        if (!_sim.SpellFusion) return;
        CenteredText(new GVector2(ViewW * 0.5f, ViewH * 0.32f + 26f), "СЛИЯНИЕ", Palette.Flow, 13);
    }

    /// <summary>
    /// Отметка об игроке, которому надо выбрать карту. Пока карт нет, она
    /// показывает, сколько выборов накопилось - иначе счётчик в логике
    /// растёт незаметно.
    /// </summary>
    private void DrawAnnouncement()
    {
        if (_sim.PendingLevelUps <= 0) return;
        CenteredText(new GVector2(ViewW * 0.5f, ViewH * 0.5f),
            $"КАРТА  +{_sim.PendingLevelUps}", Palette.Flow, 22);
    }

    // --- Мини-карта.

    /// <summary>
    /// Схема уровня: комнаты, игрок и вид exit.
    ///
    /// Рисуется не по текстуре, а по сетке тайлов - так карта остаётся
    /// чёткой на любом зуме. Открытые комнаты светлее: это тот же туман
    /// войны, что и в старой версии, только дешевле.
    /// </summary>
    private void DrawMinimap()
    {
        Level level = _sim.Level;
        const float w = 172f;
        const float h = 124f;
        float x = ViewW - w - 24f;
        float y = 66f;

        DrawRect(new Rect2(x - 5f, y - 5f, w + 10f, h + 10f), GameMath.Argb(190, 12, 10, 20));
        DrawRect(new Rect2(x - 5f, y - 5f, w + 10f, h + 10f), Palette.PanelEdge, false, 1f);

float sx = w / Math.Max(1, level.W);
        float sy = h / Math.Max(1, level.H);
        float tile = Math.Min(sx, sy);
        float ox = x + (w - level.W * tile) * 0.5f;
        float oy = y + (h - level.H * tile) * 0.5f;

  // Мировая точка в координатах мини-карты.
    //
        // Координаты объектов (Pos, ExitPos) - в МИРОВЫХ ПИКСЕЛЯХ, а
  // tile - это пикселей на ТАЙЛ. Умножать одно на другое
        // нельзя: точка уезжала в 16 раз дальше панели и её не было
   // видно вообще. Сначала делим на размер тайла - получаем
        // номер клетки, и только потом умножаем на tile.
        float At(float px) => ox + px / Level.TileSize * tile;
        float Bt(float py) => oy + py / Level.TileSize * tile;

        // Стены. Комнаты прорисовываются отдельно, поверх.
        for (int ty = 0; ty < level.H; ty++)
        {
            for (int tx = 0; tx < level.W; tx++)
            {
                if (!level.Solid(tx, ty)) continue;
                DrawRect(new Rect2(ox + tx * tile, oy + ty * tile, tile, tile),
                    GameMath.Argb(150, 40, 36, 60));
            }
        }

        for (int i = 0; i < level.Rooms.Count; i++)
        {
            RoomRect room = level.Rooms[i];

            // Три состояния вместо двух. Посещённая - ярче всех: игрок
            // там был. Обнаруженная - свет дотянулся до середины или
            // комнату открыл кристалл: «там что-то есть, но я не был».
            // Неизвестная остаётся тёмной, но видимой - это и есть
            // туман войны, который в игре был с самого начала.
            bool visited = level.IsRoomVisited(i);
            bool known = visited || level.IsRoomRevealed(i)
                || level.IsExplored((int)room.CenterPx.X / Level.TileSize,
                                    (int)room.CenterPx.Y / Level.TileSize);

            Color fill = visited ? GameMath.Argb(155, 140, 175, 225)
                : known ? GameMath.Argb(105, 96, 124, 176)
                : GameMath.Argb(70, 52, 58, 82);

            DrawRect(new Rect2(ox + room.X * tile, oy + room.Y * tile, room.W * tile, room.H * tile),
                fill, known);
        }

        // Иконки особых комнат: зал кристалла и испытание. Без них роли
        // на карте неотличимы - комната такая же, как соседние, и
        // находка теряется в общей сетке.
        for (int i = 0; i < level.Rooms.Count; i++)
        {
            RoomKind kind = level.Rooms[i].Kind;
            if (kind is not (RoomKind.CrystalShrine or RoomKind.Trial)) continue;
            if (!level.IsRoomRevealed(i) && !level.IsRoomVisited(i)) continue;

            RoomRect room = level.Rooms[i];
            GVector2 c = new(
                ox + (room.X + room.W * 0.5f) * tile,
                oy + (room.Y + room.H * 0.5f) * tile);

            if (kind == RoomKind.CrystalShrine)
            {
                // Ромб - кристалл, тем же холодным цветом, что и маяк.
                DrawColoredPolygon(new GVector2[]
                {
                    c + new GVector2(0f, -4f),
                    c + new GVector2(4f, 0f),
                    c + new GVector2(0f, 4f),
                    c + new GVector2(-4f, 0f),
                }, GameMath.Rgb(120, 230, 250));
            }
            else
            {
                // Треугольник - испытание, драка. Цвет опасности, как у
                // телеграфов и колец элит: значок читается как предупреждение.
                DrawColoredPolygon(new GVector2[]
                {
                    c + new GVector2(0f, -4.5f),
                    c + new GVector2(4.5f, 4f),
                    c + new GVector2(-4.5f, 4f),
                }, Palette.Danger);
            }
        }

// Выход: голубой, когда открыт, тусклый - пока нет.
        //
        // Маркер появляется только после того, как комната лестницы
        // найдена, и отличает открытый выход от закрытого: зелёная
        // точка - иди, серый квадрат - ещё не сейчас. Раньше закрытый
        // выход на карте не рисовался вовсе, и найденный выход нельзя
        // было отличить от ненайденного.
        int exitRoom = level.RoomAt(level.ExitPos);
        bool exitFound = exitRoom >= 0
            && (level.IsRoomVisited(exitRoom) || level.IsRoomRevealed(exitRoom));

        if (exitFound)
        {
            NVector2 exit = level.ExitPos;
            GVector2 exitAt = new(At(exit.X), Bt(exit.Y));

            if (level.ExitOpen)
            {
                DrawCircle(exitAt, 3f, Palette.ExitOpen);
            }
            else
            {
                DrawRect(new Rect2(exitAt.X - 2f, exitAt.Y - 2f, 4f, 4f),
                    GameMath.Argb(210, 130, 130, 150));
            }
        }

        // Враги. Раньше на карте их не было вовсе, и в тёмной пещере
   // нельзя было понять, откуда прилетит следующий удар.
        //
        // Показаны все живые, без проверки открытой комнаты: точка
        // врага - предупреждение, и прятать предупреждение за туманом
        // значит возвращать удары со спины.
    foreach (EnemyLogic enemy in _sim.Enemies)
        {
            if (enemy.Dead) continue;

     DrawCircle(new GVector2(At(enemy.Pos.X), Bt(enemy.Pos.Y)),
    2f, EnemyMapColor(enemy));
        }

    // Игрок: кольцо, чтобы его не спутать с врагом. Раньше была
        // одна точка того же размера, что и у врагов.
      NVector2 p = _sim.Player.Pos;
  GVector2 at = new(At(p.X), Bt(p.Y));
        DrawCircle(at, 3.5f, GameMath.Argb(120, 0, 0, 0));
        DrawCircle(at, 2.5f, Palette.Flow);
    }

    /// <summary>
    /// Цвет врага на карте.
    ///
    /// Обычные красные, босс и страж выделяются: их видно сразу, и
    /// иначе такой же точечный круг терялся среди обычных.
 /// </summary>
private static Color EnemyMapColor(EnemyLogic enemy)
  => enemy.Kind switch
        {
     EnemyKind.Boss => GameMath.Rgb(255, 120, 255),
  EnemyKind.Sentinel => GameMath.Rgb(255, 170, 60),
        _ => GameMath.Rgb(226, 78, 78),
        };

    // --- Текст.

    /// <summary>
    /// Текст с тенью.
    ///
    /// Тень обязательна: надписи лежат поверх пещеры, а там местами
    /// такой же тёмный фон, и без неё текст просто исчезал бы.
    /// </summary>
    private void Text(GVector2 pos, string value, Color color, int size = 14, bool Center = false, bool Right = false)
    {
        if (_font is null) return;

        Vector2 at = pos;
        if (Center) at.X -= _font.GetStringSize(value, HorizontalAlignment.Left, -1, size).X * 0.5f;
        else if (Right) at.X -= _font.GetStringSize(value, HorizontalAlignment.Left, -1, size).X;

        DrawString(_font, at + new GVector2(1f, 1f), value, HorizontalAlignment.Left, -1, size,
            GameMath.Argb(190, 0, 0, 0));
        DrawString(_font, at, value, HorizontalAlignment.Left, -1, size, color);
    }

    private void CenteredText(GVector2 center, string value, Color color, int size)
    {
        if (_font is null) return;
        float width = _font.GetStringSize(value, HorizontalAlignment.Left, -1, size).X;
        Text(new GVector2(center.X - width * 0.5f, center.Y), value, color, size);
    }
}
