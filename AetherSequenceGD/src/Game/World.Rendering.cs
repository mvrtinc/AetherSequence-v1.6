using Godot;
using System;
using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;
using NVector2 = System.Numerics.Vector2;
using GVector2 = Godot.Vector2;
using Vector2 = System.Numerics.Vector2;

namespace AetherSequence.Game;

// Rendering: отдельная обязанность корневого узла.

public partial class World : Node2D
{


    /// <summary>
    /// Камера следует за игроком.
    ///
    /// Позиция берётся из логики, а не задаётся напрямую: там уже есть
    /// сглаживание, упреждение и прижимание к краям уровня. Тряска
    /// добавляется поверх - иначе она двигала бы и границы, и камера
    /// выталкивалась бы обратно на каждом кадре.
    ///
    /// Половина размера вида прибавляется потому, что логика и движок
    /// считают по-разному: <c>Camera.Follow</c> возвращает левый верхний
    /// угол кадра (так прижимать к краям удобнее), а <c>Camera2D</c>
    /// показывает своё смещение в центре экрана. Без этой поправки мир
    /// уезжал на пол-экрана вправо и вниз.
    /// </summary>
    private void SyncCamera()
    {
        GVector2 window = GetViewport().GetVisibleRect().Size;
        GVector2 view = new(window.X / Zoom, window.Y / Zoom);

        // Смещение обнуляется, когда тряска выключена: сама камера о флаге
        // не знает, и настройка повешена здесь.
        //
        // Деление на зум обязательно: Offset дан в мировых пикселях, а
        // экран показывает мир увеличенным Zoom раз. Без поправки к
        // зуму ShakeRefZoom тот же удар качнул бы картинку в 1.5 раза
        // сильнее, чем до увеличения масштаба.
        Vector2 offset = ShakeEnabled
            ? _sim.Camera.Offset * (ShakeRefZoom / Zoom)
            : Vector2.Zero;

        Vector2 pos = _sim.Camera.Position + offset
            + GameMath.FromGodot(view) * 0.5f;
        _camera.Position = GameMath.ToGodot(pos);
    }


    /// <summary>
    /// Настоящий уровень, собранный генератором из старой версии.
    ///
    /// Раньше здесь был ручной коридор: первый кадр должен был быть
    /// предсказуемым. Он и был предсказуемым, и на нём не видно было
    /// настоящей планировки - а именно она определяет, читается ли пещера.
    /// Генератор перенесён дословно и покрыт проверками в tools\Tests, так
    /// что подключать его безопасно.
    ///
    /// Сид задаётся флагом, чтобы падение генератора можно было
 /// воспроизвести: --seed=1234 даёт тот же уровень, что и в прошлый раз.
    /// </summary>
private void BuildLevel()
    {
        BuildLevelView();
        Console.WriteLine($"[gd] уровень сгенерирован: {_level.W}x{_level.H} тайлов, " +
     $"комнат={_level.Rooms.Count}, глубина={_level.Depth}, тема={_level.Theme}, " +
  $"босс={_level.IsBoss}");
    }

    /// <summary>
    /// Собрать картинку уровня: подложку, текстуру и тени.
    ///
    /// Уровень берётся у симуляции, а не генерируется заново. Раньше
    /// здесь стояло <c>Level.Generate(new Rng(_seed), _depth)</c> - свой
    /// независимый генератор с тем же сидом. На первой глубине это
    /// совпадало, а на любой следующей картинка и коллизии брались из
    /// разных пещер.
    /// </summary>
    private void BuildLevelView()
    {
        _level = _sim.Level;
        _drawnLevel = _level;

        // Подложка под миром. За краями уровня не должно быть видно
        // ничего: цвет очистки вьюпорта на чёрном фоне пещеры читается
        // как дыра в игре. Особенно на арене босса, которая уже кадра.
        //
        // Слой отрицательный: подложка всегда позади мира и не зависит
        // от камеры. В мировом слое прямоугольник пришлось бы двигать
        // вместе с камерой, и на краях карты он всё равно кончался бы.
        CanvasLayer voidLayer = new() { Name = "Void", Layer = -10 };
        AddChild(voidLayer);

        ColorRect voidFill = new()
        {
            Name = "VoidFill",
            Color = new Color(0.015f, 0.015f, 0.03f, 1f),
            MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        voidFill.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        voidLayer.AddChild(voidFill);

        _map = new Sprite2D
        {
            Name = "Map",
Texture = LevelTexture.Build(_level, 1),
            // Текстура уровня шире самого уровня на полосу затухания, и
            // в мировых координатах она начинается левее и выше нуля.
            // Сдвиг ровно на ширину полосы, иначе стена съехала бы внутрь
            // пещеры и уехала с противоположного края.
    Position = new GVector2(-Level.BorderPixels, -Level.BorderPixels),
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        AddChild(_map);

     BuildWallVeil();
        ApplyWallVeil();

        BuildOccluders();
    }

    /// <summary>
    /// Слой, где в темноте проступают одни стены.
    ///
    /// Для класса Самурая. Темнота сделана CanvasModulate и гасит весь
    /// холст целиком, поэтому поднять яркость одних стен нельзя - она
  /// поднимется вместе с полом и врагами. Здесь отдельный слой выше
  /// темноты с текстурой без пола: в кромешной тьме видно, где проход
    /// и где глухая стена, а всё живое остаётся невидимым.
    ///
    /// Для остальных классов слой выключен: у них есть свой свет.
    /// </summary>
    private void BuildWallVeil()
    {
     _wallVeilLayer = new CanvasLayer
        {
            Name = "WallVeil",
            Layer = 4,

   // Масштаб обязателен: слой не едет вместе с миром, поэтому
       // рисует он прямо в пикселях окна, а весь мир показан с
    // увеличением в три раза. Без этого уровень 1184x720 пикселей
            // умещался бы в левый верхний угол окна 1920x1080, и
    // стены стояли бы там, где нет прохода.
        Scale = new GVector2(Zoom, Zoom),
        };
        AddChild(_wallVeilLayer);

        _wallVeil = new Sprite2D
  {
Name = "WallVeilMap",
    Texture = LevelTexture.BuildWallsOnly(_level, 1),
 Position = new GVector2(0f, 0f),
        Centered = false,
      TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
        };
        _wallVeilLayer.AddChild(_wallVeil);

_playerVeil = new PlayerVeil { Name = "PlayerVeil" };
        _wallVeilLayer.AddChild(_playerVeil);

        // Эхо идёт последним: контуры должны лежать поверх силуэта
        // героя, иначе рывок в упор к врагу гасит половину сигнала.
        _echoVeil = new EchoVeil { Name = "EchoVeil", Sim = _sim, TextureFilter = CanvasItem.TextureFilterEnum.Nearest };
        _wallVeilLayer.AddChild(_echoVeil);
    }

    /// <summary>
    /// Силуэт героя в слое стен.
    ///
    /// Нужен потому, что темнота гасит и самого игрока тоже: без него
    /// слепой Самурай не видел бы, где находится, и играть было бы
    /// невозможно. Рисуется только герой - без света вокруг, без
    /// подсветки пола. Ровно «вижу себя и стены», как задумано классом.
 /// </summary>
    private partial class PlayerVeil : Node2D
    {
        public ImageTexture? Texture;

   /// <summary>Позиция в экранных координатах слоя стен.</summary>
        public GVector2 WorldPos;

        public bool Active;

        public bool Flip;
        public bool Cursed;

        public override void _Draw()
        {
if (!Active || Texture is null) return;

            // Спрайт героя тёмный, а фон под ним теперь абсолютно чёрный.
            // Без осветления силуэт не читается: тёмно-серый на чёрном.
      // Это не свет вокруг - пятна нет, - просто видимость самого героя.
   DrawSetTransform(WorldPos, 0f, new GVector2(Flip ? -1f : 1f, 1f));
   DrawTexture(Texture, Cursed ? CursedArt.Anchor(Texture) : new GVector2(-Texture.GetWidth() * .5f, -Texture.GetHeight() + 2f), SamLight);
   DrawSetTransform(GVector2.Zero);
        }
    }

    private PlayerVeil? _playerVeil;

    /// <summary>
    /// Эхо пустоты и контуры найденных врагов — в слое, который не гасит
    /// темнота.
    ///
    /// Эти контуры рисовались в мировом холсте, а темнота - это
    /// CanvasModulate на весь слой целиком. Для Самурая, у которого своего
    /// света нет, холст гасился почти в ноль, и контуры исчезали вместе
    /// с ним: эхо честно находило врага, помечало его в логике, и игрок
    /// ничего не видел. Комментарий в SimRenderer обещал «поверх
    /// темноты», но рисовал в ту же тьму.
    ///
    /// Поэтому эхо рисуется здесь - в слое стен, который темноту не
    /// наследует. Координаты мировые, камера вычитается так же, как у
    /// стен и силуэта.
    /// </summary>
    private sealed partial class EchoVeil : Node2D
    {
        public bool Active;

        public GameLogic Sim = default!;

        public Vector2 Camera;

        public override void _Draw()
        {
            if (!Active) return;

            Entities.Samurai.SamuraiLogic? s = Sim.Player.Samurai;
            if (s is null) return;

            float t = (float)Sim.Time;

            // Фронт волны: дуги, а не сплошной круг. Круг читался бы как
            // подсветка комнаты, а нужно ощущение импульса.
            if (s.EchoActive && s.EchoRadius > 1f)
            {
                GVector2 origin = new(s.EchoOrigin.X - Camera.X, s.EchoOrigin.Y - Camera.Y);
                float fade = s.EchoProgress;

                for (int i = 0; i < 3; i++)
                {
                    float arc = s.EchoRadius - i * 2.5f;
                    if (arc <= 1f) continue;

                    DrawArc(origin, arc, 0f, Mathf.Tau, 40,
                        GameMath.Fade(Entities.Samurai.SamuraiLogic.EchoColor,
                            0.75f * fade * (1f - i * 0.3f)), 2f);
                }
            }

            float pulse = 0.5f + 0.5f * MathF.Sin(t * 7f);

            for (int i = 0; i < Sim.Enemies.Count; i++)
            {
                Entities.EnemyLogic e = Sim.Enemies[i];
                if (e.Dead || e.EchoReveal <= 0f) continue;

                float a = GameMath.Clamp01(
                    e.EchoReveal / Entities.Samurai.SamuraiTuning.EchoRevealTime);

                Color c = GameMath.Fade(Entities.Samurai.SamuraiLogic.EchoColor,
                    0.45f + 0.5f * a * pulse);

                GVector2 p = new(e.Pos.X - Camera.X, e.Pos.Y - Camera.Y);
                ImageTexture? contour = CursedArt.EnemyFrame(e, Sim.Depth, Sim.Player.Pos, true, out bool contourFlip);
                if (contour is not null)
                {
                    DrawSetTransform(p, 0f, new GVector2(contourFlip ? -1f : 1f, 1f));
                    DrawTexture(contour, CursedArt.Anchor(contour), GameMath.Fade(Colors.White, a));
                    DrawSetTransform(GVector2.Zero);
                    continue;
                }
                float r = e.Radius + 4f;

                // Кольцо и четыре штриха по диагоналям: контур читается как
                // «здесь кто-то есть», а не как кружок миникарты.
                DrawArc(p, r, 0f, Mathf.Tau, 14, c, 2f);

                for (int k = 0; k < 4; k++)
                {
                    float ang = Mathf.Tau * k / 4f + 0.4f;
                    GVector2 dir = new(Mathf.Cos(ang), Mathf.Sin(ang));
                    DrawLine(p + dir * (r + 1f), p + dir * (r + 4f), c, 2f);
                }
            }
        }
    }

    private EchoVeil? _echoVeil;

    /// <summary>Осветление силуэта героя в темноте.</summary>
    private static readonly Color SamLight = new(1.9f, 1.9f, 1.95f, 1f);

    private CanvasLayer? _wallVeilLayer;

    private Sprite2D? _wallVeil;

    /// <summary>Видны ли стены в темноте. Только у Самурая.</summary>
    private void ApplyWallVeil()
    {
        if (_wallVeil is null) return;

_wallVeil.Visible = _playerClass == PlayerClass.Samurai;
        _wallVeil.Modulate = new Color(1f, 1f, 1f,
      Entities.Samurai.SamuraiTuning.WallVisibility);

if (_playerVeil is not null)
        {
  _playerVeil.Active = _wallVeil.Visible;
     _playerVeil.Texture = CharacterClasses
 .Body(_playerClass).Texture(CharacterClasses.BodyName(_playerClass));
        }

        // Эхо рисуется только Самураю. У остальных классов темноту
        // возвращают их собственные источники света, и контуры врагов
        // и так видны без всякой подсветки.
  if (_echoVeil is not null) _echoVeil.Active = _wallVeil.Visible;
    }

/// <summary>
    /// Держать слой стен и силуэт героя в одном пространстве с камерой.
    ///
    /// Слой не едет вместе с миром - он экранный, - поэтому смещение
    /// камеры вычитается вручную и у стен, и у героя. Иначе стены
    /// стояли бы в абсолютных координатах уровня, а герой - в
  /// координатах камеры, и они разошлись бы: в кадре это выглядит
    /// как «стены есть, а герой где-то не здесь».
    /// </summary>
    private void SyncWallVeil()
    {
        if (_wallVeil is null) return;

        Vector2 cam = _sim.Camera.Position;

        // Минус ширина полосы затухания - по той же причине, что и у
        // карты: текстура шире уровня и в мировых координатах начинается
        // со сдвигом на неё.
        float pad = Level.BorderPixels;
        _wallVeil.Position = new GVector2(-cam.X - pad, -cam.Y - pad);

        // Эхо обновляется даже когда силуэт выключен: у Самурая он
        // включается тем же флагом, но обновление не должно зависеть от
        // порядка проверок - иначе слой остался бы с прошлым кадром.
        if (_echoVeil is not null)
        {
            _echoVeil.Camera = cam;
        _echoVeil.QueueRedraw();
        }

        if (_playerVeil is null || !_playerVeil.Active) return;

        Vector2 world = _sim.Player.Pos;
        ImageTexture? drawn = CursedArt.HeroFrame(_sim.Player, 999f, out bool drawnFlip);
        _playerVeil.Cursed = drawn is not null;
        _playerVeil.Texture = drawn ?? CharacterClasses.Body(_sim.Player.Class).Texture(CharacterClasses.BodyName(_sim.Player.Class));
        _playerVeil.Flip = drawn is not null ? drawnFlip : MathF.Cos(_sim.Player.AimAngle) < 0f;
        _playerVeil.WorldPos = new GVector2(world.X - cam.X, world.Y - cam.Y);
   _playerVeil.QueueRedraw();
    }

    /// <summary>
    /// Пересобрать картинку, если симуляция перешла на новый уровень.
    ///
    /// Вызывается каждый кадр: сравнение ссылок стоит ничего, а событие
    /// «уровень сменился» пришлось бы протягивать через чистую логику,
    /// где Godot-типов быть не должно.
    /// </summary>
    private void EnsureLevelView()
    {
if (ReferenceEquals(_drawnLevel, _sim.Level)) return;

    _map?.QueueFree();
     _occluders?.QueueFree();
        _map = null;
        _occluders = null;

        // Слой стен пересоздаётся BuildLevelView, а EnsureLevelView про
        // него забывал: на каждом спуске оставался ещё один CanvasLayer
        // с текстурой прошлого этажа. Слои не едут вместе с миром, поэтому
        // старые стены замирали на экране и висели поверх новых - спуск
        // на глубину больше первого показывал сразу два этажа.
        //
        // RemoveChild, а не только QueueFree: освобождение отложено до конца
        // кадра, и без этого прошлый этаж мигнул бы на кадр перехода.
        if (_wallVeilLayer is not null)
        {
            RemoveChild(_wallVeilLayer);
            _wallVeilLayer.QueueFree();
        }
_wallVeilLayer = null;
        _wallVeil = null;
        _playerVeil = null;
        _echoVeil = null;

     BuildLevelView();

        // Состояние класса уже сброшено симуляцией при построении этажа.

  Console.WriteLine($"[gd] картинка перестроена на глубину {_sim.Depth}: " +
  $"{_level.W}x{_level.H} тайлов");
    }

    /// <summary>
    /// Затемняющие фигуры для стен и колонн.
    ///
 /// Godot считает тени сам по этим полигонам. Ставить occluder на
    /// каждый тайл нельзя: на пещере 80x46 это около трёх с половиной
 /// тысяч узлов, и каждый из них участвует в построении карты тен.
 /// Вместо этого соседние блоки по горизонтали склеиваются в один
  /// прямоугольник: на типичной стене это 80x46 -> меньше сотни узлов,
    /// а силуэт тени на прямом участке не меняется.
    ///
 /// Склейка только по горизонтали, не по прямоугольникам: вертикальная
    /// склейка съедала бы тень от угла, а именно углы читаются как
    /// объём помещения.
    /// </summary>
private int BuildOccluders()
    {
        Node2D root = new() { Name = "Occluders" };
        AddChild(root);
        _occluders = root;

        int ts = Level.TileSize;
        int count = 0;

for (int ty = 0; ty < _level.H; ty++)
        {
            int tx = 0;
      while (tx < _level.W)
            {
// Колонна держит свет, но не всякий: только костёр. Тень от факела
                // в руке или от следа от стрелы читалась чёрным прямоугольником
      // через полкомнаты. Разведено масками движка: у колонны своя
     // маска, и на неё откликаются только костры.
       if (_level.TileAt(tx, ty) == Tile.Pillar)
    {
            AddOccluder(root, tx * ts + PillarInsetX, ty * ts,
         ts - PillarInsetX * 2, ts, $"Occ_{tx}_{ty}",
        LightRig.LightMasks.Pillars);
count++;
       tx++;
            continue;
        }

         if (!_level.BlocksLight(tx, ty))
        {
        tx++;
  continue;
     }

                int runEnd = tx + 1;
    while (runEnd < _level.W && _level.BlocksLight(runEnd, ty)) runEnd++;

                int runW = (runEnd - tx) * ts;
                AddOccluder(root, tx * ts, ty * ts, runW, ts, $"Occ_{tx}_{ty}");
                count++;

    tx = runEnd;
            }
        }

 return count;
    }

private static void AddOccluder(Node2D root, float x, float y, float w, float h, string name, int lightMask = LightRig.LightMasks.Walls)
    {
        int pw = Math.Max(1, (int)MathF.Round(w));
        int ph = Math.Max(1, (int)MathF.Round(h));

        LightOccluder2D occluder = new()
        {
            Name = name,
// Фигура стоит НИЖЕ тайла, а не на нём.
            //
  // Источник света лежит в той же плоскости, что и пол. Если
     // occluder совпадает с нарисованной стеной, то ровно
 // сама стена оказывается в собственной тени и гаснет
   // до чёрного. Сдвига нет, и occluder совпадает с клеткой
     // целиком: стена уходит в тень там, где стоит.
            Position = new GVector2(x + w * 0.5f, y + h * 0.5f + OccluderShiftY),
            Occluder = MakeOccluderPolygon(new GVector2(w, h)),
            LightMask = lightMask,
    };
  root.AddChild(occluder);
    }

    /// <summary>
    /// Насколько occluder опускается относительно тайла.
    ///
    /// Ноль. Сдвиг в 5 пикселей пробовали ради «потолка» у стены в
    /// 2.5D, но измерением он не подтвердился: кадры при сдвиге 0, 3
    /// и 5 совпали пиксель в пиксель, и за стеной было темно во всех
 /// трёх. Щели сдвиг не создавал - occluder ниже по-прежнему
    /// перекрывал путь насквозь.
    ///
 /// Оставлено нулём как более точное совпадение с клеткой, а не
    /// потому, что сдвиг что-то чинил.
    /// </summary>
    private const float OccluderShiftY = 0f;

    /// <summary>Отступ колонны от края тайла. Тот же, что в LevelTexture.</summary>
    private const int PillarInsetX = 2;

    private static OccluderPolygon2D MakeOccluderPolygon(GVector2 size)
    {
    float hw = size.X * 0.5f;
        float hh = size.Y * 0.5f;

        OccluderPolygon2D poly = new();
        poly.Polygon = new GVector2[]
    {
            new(-hw, -hh),
  new(hw, -hh),
        new(hw, hh),
       new(-hw, hh),
        };
        // Closed не даёт свету просачиваться сквозь шов между
        // многоугольником и его первой вершиной.
        poly.Closed = true;
        return poly;
    }

    /// <summary>
    /// <summary>
    /// Игрок.
    ///
    /// Узел сам обновляет логику: логика вынесена в PlayerLogic, чтобы её
    /// можно было проверять headless, а узел оставился тонким. Раньше здесь
    /// был тестовый Node2D с прямой проверкой IsKeyPressed - как только
    /// появилась настоящая логика с рывком и уроном, опрашивать клавиши
 /// в World и дублировать Update было бы уже нельзя.
 /// </summary>
    private void BuildPlayer()
    {
        _sim.Player.Class = _playerClass;
        _sim.Player.ApplyClass();
        _sim.Player.Teleport(_level.Spawn);

        _player = new PlayerActor { Name = "Player" };
        AddChild(_player);

// Привязка к логике симуляции, а не создание своей: см. Attach.
        _player.Attach(_sim.Player);

        SubscribePlayerAudio();

        Console.WriteLine($"[gd] игрок: класс={CharacterClasses.Name(_playerClass)} " +
            $"hp={_sim.Player.MaxHp} рывок={_sim.Player.DashCooldown:F2}с " +
            $"мана={_sim.Player.ManaRegen:F0}/с " +
            $"спавн=<{_level.Spawn.X:F0} {_level.Spawn.Y:F0}>");
    }

    private void BuildCamera()
    {
        _camera = new Camera2D
        {
            Name = "Camera",
            Enabled = true,
            Zoom = new GVector2(Zoom, Zoom),
        };

        AddChild(_camera);

        // Видимый размер в мировых пикселях берётся из вьюпорта, а не из
        // project.godot: окно может оказаться меньше заявленного (рамка
        // съедает несколько пикселей), и тогда прижимка камеры уедет.
        GVector2 window = GetViewport().GetVisibleRect().Size;
        GVector2 view = new(window.X / Zoom, window.Y / Zoom);

        Console.WriteLine($"[gd] камера: мир {_level.W}x{_level.H} тайлов, " +
            $"вид {view.X:F0}x{view.Y:F0}, прижимку ведёт логика");
    }

    /// <summary>
    /// Темнота.
    ///
  private void BuildVignette()
    {
        CanvasLayer layer = new() { Name = "Overlay" };
        AddChild(layer);

ColorRect rect = new()
        {
         Name = "Vignette",
    Size = new GVector2(ViewW * Zoom, ViewH * Zoom),
        Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/vignette.gdshader") },
      MouseFilter = Control.MouseFilterEnum.Ignore,
        };
        layer.AddChild(rect);
 }

    /// <summary>
    /// Пыль в воздухе.
    ///
    /// Отдельный слой, а не часть света: пыль не светит, а ловит свет,
/// и на низком качестве её просто нет. Позиция игрока передаётся в
    /// шейдер каждый кадр, иначе освещённый круг уезжал бы вместе с
    /// камерой, а пыль оставалась бы в углу.
    /// </summary>
    private void BuildDust()
    {
        _dustLayer = new CanvasLayer { Name = "Dust" };
        _dustLayer.Layer = 1;
        AddChild(_dustLayer);

        _dustRect = new ColorRect
     {
        Name = "DustRect",
            Size = new GVector2(ViewW * Zoom, ViewH * Zoom),
    Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/dust.gdshader") },
       MouseFilter = Control.MouseFilterEnum.Ignore,
    };
        _dustLayer.AddChild(_dustRect);
  }

    private CanvasLayer? _dustLayer;

    private ColorRect? _dustRect;

    /// <summary>
    /// Держать освещённый круг пыли на игроке.
    ///
    /// Слой пыли лежит поверх мира и не знает о камере, поэтому позиция
 /// считается вручную: левый верхний угол видимого мира - это позиция
    /// камеры минус половина вида. Позиция камеры уже прижата логикой к
 /// границам уровня, поэтому на маленькой пещере круг уедет вместе с
    /// игроком, а не застрянет в центре экрана.
    /// </summary>
    private void UpdateDust()
    {
        if (_dustRect?.Material is not ShaderMaterial mat) return;
    if (_sim is null) return;

        GVector2 window = GetViewport().GetVisibleRect().Size;
        if (window.X <= 0f || window.Y <= 0f) return;

   Vector2 view = GameMath.FromGodot(window) / Zoom;
        Vector2 topLeft = _sim.Camera.Position - view * 0.5f;
        Vector2 delta = _sim.Player.Pos - topLeft;

        mat.SetShaderParameter("player_uv",
    new GVector2(delta.X / view.X, delta.Y / view.Y));
  }
}
