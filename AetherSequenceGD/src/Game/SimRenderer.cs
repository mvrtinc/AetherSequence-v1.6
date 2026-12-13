using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Godot;
using GVector2 = Godot.Vector2;
using NVector2 = System.Numerics.Vector2;

// Точечное включение, см. PlayerLogic: здесь null означает «рисовать нечего»,
// и без проверки это легко спутать с «спрайт есть».
#nullable enable

namespace AetherSequence.Game;

/// <summary>
/// Всё, что движется и выглядит: враги, снаряды, частицы, кольца, поля,
/// кристаллы и подборы.
///
/// Логика живёт в GameLogic, здесь только чтение состояния. Узлы берутся
/// из пула и переиспользуются: в свалке боя снарядов бывает под сотню и
/// частиц до полутора тысяч, и создавать узел заново каждый кадр было бы
/// заметно дороже, чем двигать готовый.
///
/// Частицы рисуются одним узлом через _Draw, а не узлом на частицу:
/// прямоугольник в Godot батчится движком, и полторы тысячи квадратов
/// стоят куда дешевле, чем полторы тысячи узлов в дереве сцены.
/// </summary>
internal sealed partial class SimRenderer : Node2D
{
    private GameLogic _game = default!;

    /// <summary>
    /// Шрифт для всплывающих чисел урона. Системный брать нельзя:
    /// кириллица в нём может отсутствовать. Цифры рисуются тем же
    /// fallback-шрифтом, что и HUD - он гарантированно есть.
    /// </summary>
    private Font _font = default!;

    private readonly List<Sprite2D> _enemyPool = new();

    private readonly List<Sprite2D> _projectilePool = new();

    private ParticleLayer _particles = default!;

    // Предупреждения живут в отдельном canvas: темнота не должна скрывать
    // уже начатую опасную атаку. При этом стены и враги остаются в темноте.
    private partial class WarningCanvas : Node2D
    {
        public SimRenderer Renderer = default!;
        public override void _Process(double delta) => QueueRedraw();
        public override void _Draw()
        {
            Renderer.DrawTelegraphs(this);
            foreach (MagicField field in Renderer._game.Effects.Fields)
            {
                if (!field.Hostile) continue;
                GVector2 pos = GameMath.ToGodot(field.Pos);
                DrawCircle(pos, field.Radius, GameMath.Fade(field.Color, .15f));
                DrawArc(pos, field.Radius, 0f, Mathf.Tau, 40, GameMath.Fade(field.Color, .8f), 1f);
            }
        }
    }

    /// <summary>
    /// Спрайты врагов запекаются один раз и делятся между узлами пула.
    /// Запекание на каждого врага на каждом кадре уронило бы кадр втрое.
    /// </summary>
    private static readonly Dictionary<EnemyKind, ImageTexture> Textures = new();

    private static readonly Dictionary<BossKind, ImageTexture> BossTextures = new();

    private static ImageTexture? _crystal;
    private static ImageTexture? _campfire;
    private static ImageTexture? _bolt;

    /// <summary>
    /// Спрайты стрел, загруженные с диска. Ключ - вид из
    /// <see cref="AetherSequence.Entities.Bow.ArrowArt"/>. Пустой ключ
    /// означает «файла нет», и тогда рисуется прежний квадрат.
    /// </summary>
    private static readonly Dictionary<string, ImageTexture?> ArrowTextures = new();

    private static ImageTexture? ArrowTexture(string art)
    {
        if (art.Length == 0) return null;

        if (ArrowTextures.TryGetValue(art, out ImageTexture? cached)) return cached;

        // Через TryLoadSolidFx, а не TryLoadFx: стрела читается по
     // силуэту за доли секунды, и выгрузка с общей прозрачностью
        // делала её невидимой на тёмном фоне.
        ImageTexture? texture = Assets.TryLoadSolidFx($"arrow_{art}.png");
        ArrowTextures[art] = texture;

        return texture;
    }

    /// <summary>
    /// Имя файла босса.
    ///
    /// Из трёх боссов нарисованного файла может не быть ни одного,
    /// поэтому проверка идёт по факту наличия: сначала пробуется
    /// точное имя, потом общий boss.png на все три вида. Иначе пришлось
 /// бы запрещать босса целиком из-за одной недостающей картинки.
 /// </summary>
    private static string BossFileTag(BossKind kind) => kind switch
    {
        BossKind.RotKing => "rotking",
        BossKind.AshGolem => "ashgolem",
        _ => "warden",
    };

    public void Setup(GameLogic game)
    {
        _game = game;
        SetupMagicArt();
        SetupArrowArt();
        _font = ThemeDB.FallbackFont;

        _particles = new ParticleLayer { Name = "Particles", ZIndex = 40 };
        AddChild(_particles);
        _particles.Attach(game);

        var warningLayer = new CanvasLayer { Name = "CombatWarnings", Layer = 4, FollowViewportEnabled = true };
        AddChild(warningLayer);
        warningLayer.AddChild(new WarningCanvas { Renderer = this });

        BakeTextures();
    }

private static void BakeTextures()
    {
   if (Textures.Count > 0) return;

        // Порядок важен только для отладки: реально каждый спрайт
        // ищется как файл assets\sprites\имя.png, а при отсутствии
     // файла рисуется прежний ASCII-вариант.
   Textures[EnemyKind.Slime] = Sprites.Slime.Texture("Slime");
   Textures[EnemyKind.MiniSlime] = Sprites.SlimeMini.Texture("SlimeMini");
        Textures[EnemyKind.Knight] = Sprites.Knight.Texture("Knight");
        Textures[EnemyKind.Shade] = Sprites.Shade.Texture("Shade");
        Textures[EnemyKind.Sentinel] = Sprites.Sentinel.Texture("Sentinel");
        _crystal = Sprites.Crystal.Texture("Crystal");
        _campfire = Sprites.Campfire.Texture("Campfire");
        _bolt = Solid(8, Godot.Colors.White);

        // Сводка по ассетам здесь не печатается: симуляция собирается
        // раньше игрока, и файл archer_body.png к этому моменту ещё
        // не запрошен. Печать делает World, когда все узлы готовы.
    }

    /// <summary>Одноцветный квадрат: общий спрайт для всех снарядов.</summary>
    private static ImageTexture Solid(int size, Color color)
    {
        Image img = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);
        img.Fill(color);
        return ImageTexture.CreateFromImage(img);
    }

    /// <summary>
    /// Босс собирается из кусков атласа в одну текстуру.
    ///
    /// Куски - это прямоугольники с буквой-ключом, а буква выбирает цвет из
    /// палитры босса. В старой версии они рисовались по одному каждый кадр;
    /// здесь текстура склеивается один раз и дальше просто показывается.
    /// Боссов на экране одновременно один, так что экономия небольшая,
    /// но зато рисуется ровно один спрайт вместо трёх десятков квадратов.
    /// </summary>
private static ImageTexture? BossTexture(EnemyLogic e)
    {
        // Готовый босс с диска, если нарисован. Сборка из кусков
        // остаётся запасным путём: файл один, и раздельная
        // анимация частей вместе с ним пропадает.
     ImageTexture? whole = Assets.TryLoad($"boss_{BossFileTag(e.Boss)}");

        if (whole is not null)
      {
      if (!BossTextures.ContainsKey(e.Boss)) BossTextures[e.Boss] = whole;
      return BossTextures[e.Boss];
     }

      BossPart[] parts = e.Boss switch
        {
            BossKind.RotKing => Sprites.RotKingParts,
            BossKind.AshGolem => Sprites.AshGolemParts,
            _ => Sprites.BossParts,
        };

        Color[] palette = e.Boss switch
        {
            BossKind.RotKing => Sprites.RotKingColors,
            BossKind.AshGolem => Sprites.AshGolemColors,
            _ => Sprites.BossColors,
        };

        if (parts.Length == 0) return null;

        if (BossTextures.TryGetValue(e.Boss, out ImageTexture? cached)) return cached;

        int w = 1;
        int h = 1;
        foreach (BossPart p in parts)
        {
            w = Math.Max(w, (int)(p.Rect.Position.X + p.Rect.Size.X));
            h = Math.Max(h, (int)(p.Rect.Position.Y + p.Rect.Size.Y));
        }

        Image img = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        img.Fill(new Color(0f, 0f, 0f, 0f));

        foreach (BossPart p in parts)
        {
            int index = ColorSlot(p.Key);
            Color c = index >= 0 && index < palette.Length ? palette[index] : Godot.Colors.Magenta;
            for (int y = 0; y < (int)p.Rect.Size.Y; y++)
            {
                for (int x = 0; x < (int)p.Rect.Size.X; x++)
                {
                    img.SetPixel(
                        (int)p.Rect.Position.X + x,
                        (int)p.Rect.Position.Y + y,
                        new Color(c.R, c.G, c.B, 1f));
                }
            }
        }

        ImageTexture tex = ImageTexture.CreateFromImage(img);
        BossTextures[e.Boss] = tex;
        return tex;
    }

    /// <summary>
    /// Буква куска - это индекс в палитре босса минус один.
    /// Сопоставление как в старом рисовании: 'A' - первый цвет и так далее.
    /// </summary>
    private static int ColorSlot(char key)
    {
        int index = key - 'A';
        return index < 0 ? 0 : index;
    }

    public override void _Process(double delta)
    {
        SyncEnemies();
        SyncProjectiles();
        QueueRedraw();
    }

    private void SyncEnemies()
    {
        int used = 0;
        foreach (EnemyLogic e in _game.Enemies)
        {
            if (e.Dead && e.DeathTimer <= 0f) continue;

            bool echoOnly = _game.Player.Class == PlayerClass.Samurai;
            if (echoOnly && (e.Dead || e.EchoReveal <= 0f)) continue;
            ImageTexture? drawn = CursedArt.EnemyFrame(e, _game.Depth, _game.Player.Pos, echoOnly, out bool drawnFlip);
            // У Самурая контур рисует EchoVeil над темнотой; тело не раскрывается даже у чужого света.
            if (echoOnly && drawn is not null) continue;
            ImageTexture? tex = drawn ?? (e.IsBoss ? BossTexture(e) : EnemyTexture(e));
            if (tex is null) continue;

            Sprite2D node = RentEnemy(ref used);
            node.Visible = true;
            node.Texture = tex;
            node.Position = GameMath.ToGodot(e.Pos);
            node.Offset = drawn is not null ? CursedArt.Anchor(tex) : new GVector2(-tex.GetWidth() * 0.5f, -tex.GetHeight() * 0.5f);
            node.FlipH = drawn is not null ? drawnFlip : e.Flip;
            node.Scale = drawn is not null ? GVector2.One : new GVector2(e.Scale, e.Scale);

            // Появление из тьмы и смерть: пока идёт спавн, враг
            // полупрозрачный, при уроне вспыхивает белым.
            float alpha = e.Dead ? e.DeathAlpha : e.SpawnProgress;
            node.Modulate = echoOnly ? GameMath.Fade(Godot.Colors.White, GameMath.Clamp01(e.EchoReveal / 2f)) : GameMath.Mix(
                GameMath.Fade(drawn is not null ? GameMath.Mix(Godot.Colors.White, e.Tint, .08f) : e.Tint, alpha),
                Godot.Colors.White,
                GameMath.Clamp01(e.Flash));
        }

        for (int i = used; i < _enemyPool.Count; i++)
        {
            _enemyPool[i].Visible = false;
        }
    }

    private static ImageTexture? EnemyTexture(EnemyLogic e)
        => Textures.TryGetValue(e.Kind, out ImageTexture? t) ? t : null;

    private Sprite2D RentEnemy(ref int used)
    {
        while (_enemyPool.Count <= used)
        {
            Sprite2D node = new()
            {
                Name = "Enemy",
                Visible = false,
                TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                ZIndex = 20,
                Centered = false,
            };
            _enemyPool.Add(node);
            AddChild(node);
        }

        used++;
        return _enemyPool[used - 1];
    }

    private void SyncProjectiles()
    {
        int used = 0;
        foreach (Projectile pr in _game.Projectiles)
        {
            while (_projectilePool.Count <= used)
            {
                Sprite2D node = new()
                {
                    Name = "Bolt",
                    Visible = false,
                    Texture = _bolt,
                    TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
                    ZIndex = 30,
                    Centered = false,
                };
                _projectilePool.Add(node);
                AddChild(node);
            }

Sprite2D bolt = _projectilePool[used++];
            ImageTexture? arrowFrame = pr.IsArrow ? ArrowSheets.Frame(pr.Element, "flight", VisualTimeline.Loop(pr.Age, 4, 12)) : null;
            if (arrowFrame is not null)
            {
                bolt.Visible = true; bolt.Texture = arrowFrame;
                bolt.Material = pr.Hostile ? null : _magicMaterial;
                bolt.Position = GameMath.ToGodot(pr.Pos);
                bolt.Offset = new GVector2(-40, -12);
                bolt.Scale = ArrowSheets.Shape(pr.ArrowForm);
                bolt.Modulate = new Color(1, 1, 1, pr.ArrowForm == ArrowForm.Phantom ? .8f : 1);
                bolt.Rotation = pr.Vel.LengthSquared() > .001f ? GameMath.AngleOf(pr.Vel) : 0;
                continue;
            }

            var magic = pr.VisualKey.Length > 0 ? SpellSheets.Frame(pr.VisualKey, .25f + .25f * ((int)(pr.Age * 10) % 2)) : null;
            bolt.Material = magic is not null ? _magicMaterial : null;
            if (magic is not null && !pr.IsArrow)
            {
                bolt.Visible = true; bolt.Texture = magic;
                bolt.Position = GameMath.ToGodot(pr.Pos);
                bolt.Modulate = Colors.White;
                bolt.Offset = new GVector2(-104, -64);
                bolt.Scale = GVector2.One * (pr.VisualSize / 128);
                bolt.Rotation = GameMath.AngleOf(pr.Vel);
                continue;
            }
    bolt.Visible = true;
        bolt.Position = GameMath.ToGodot(pr.Pos);
            bolt.Modulate = GameMath.Fade(pr.CoreColor, 0.95f);

// Стрела рисуется как вытянутый четырёхугольник по вектору
         // скорости, а магический снаряд - квадратом. Разница читается
        // безошибочно, а значит стрелок в бою видит свои выстрелы.
      //
    // Длина делится пополам: узел масштабируется, и полный Length
   // давал бы стрелу вдвое длиннее задуманной - она перекрывала
   // бы половину экрана.
if (pr.IsArrow)
      {
    // Спрайт стрелы с диска, если он нарисован. Все стрелы
  // прежде были одним белым квадратом, и вид приёма читался
      // только по подписи в интерфейсе.
       ImageTexture? art = ArrowTexture(pr.ArrowArt);

   if (art is not null)
    {
      bolt.Texture = art;
      bolt.Offset = GVector2.Zero;

     // Узел центрируется по позиции: у стрелы остриё справа,
      // поэтому центр смещён к хвосту, иначе наконечник уезжал бы
          // за точку попадания.
        bolt.Offset = new GVector2(-art.GetWidth() * 0.35f, -art.GetHeight() * 0.5f);
                bolt.Rotation = pr.Vel.LengthSquared() > 1f ? GameMath.AngleOf(pr.Vel) : 0f;

   // Размер из файла и есть размер стрелы: увеличивать её нельзя,
    // иначе 16 пикселей превратятся в 32 и она станет вдвое
   // крупнее всех остальных снарядов.
      bolt.Scale = GVector2.One;
      }
       else
  {
            bolt.Texture = _bolt;
       bolt.Offset = new GVector2(-pr.Size * 0.5f, -pr.Size * 0.5f);
          bolt.Rotation = pr.Vel.LengthSquared() > 1f ? GameMath.AngleOf(pr.Vel) : 0f;
         bolt.Scale = new GVector2(Math.Max(2f, pr.Length * 0.5f), 1f);
        }
    }
        else
 {
          bolt.Texture = _bolt;
         bolt.Offset = new GVector2(-pr.Size * 0.5f, -pr.Size * 0.5f);

    // Быстрые магические снаряды вытянуты: иначе летящая искра
        // читается как неподвижная точка, и попадать по ней невозможно.
         if (pr.Stretch && pr.Vel.LengthSquared() > 1f)
    {
    bolt.Rotation = GameMath.AngleOf(pr.Vel);
                bolt.Scale = new GVector2(pr.Length / Math.Max(1f, pr.Size), 1f);
       }
    else
                {
   bolt.Rotation = 0f;
         bolt.Scale = new GVector2(1f, 1f);
            }
 }
        }

        for (int i = used; i < _projectilePool.Count; i++)
        {
            _projectilePool[i].Visible = false;
        }
    }

    // --- Плоская отрисовка: поля, кольца, телеграфы, подборы, маяки, лучи.

public override void _Draw()
    {
        float t = (float)_game.Time;

        DrawFields(t);
  DrawArrowMarks(t);

        // Растровые анимации каста. Логика их создаёт, но не рисует:
        // это слой отрисовки, и раньше они просто исчезали между
        // вызовом и результатом.
        DrawCastSprites();

     // Слой врага: тень, кольцо появления, телеграф замаха.
        // Идёт после полей, чтобы лежать поверх них, и до снарядов -
      // стрела должна пролетать над подсветкой, а не под ней.
     DrawEnemyGround(t);

    DrawRings();
  DrawPickups(t);
        DrawCrystals(t);
        DrawPortal(t);
   DrawBeams();

// Полоски здоровья - последними: это мелкая информация поверх
        // всего, и перекрывать её не должен никто.
        DrawEnemyBars(t);

        // Всплывающие числа урона - поверх полосок и спрайтов. Раньше
        // логика их создавала, а рисовать было некому: числа урона
        // существовали только в памяти.
        DrawFloatingTexts();

        // Эхо Самурая - поверх всего. Контуры найденных врагов должны
        // читаться поверх темноты, и поверх собственных полосок:
        // иначе волна показывала бы там, где ничего не нашла.
        DrawEcho(t);
    }

    /// <summary>
    /// Эхо пустоты: фронт волны и контуры найденных врагов.
    ///
    /// Отдельной картой света не служит и глобальную освещённость не
    /// трогает: контур рисуется поверх, а не подсвечивает комнату.
    /// Враг без <c>EchoReveal</c> здесь не рисуется ничего - значит
    /// волна не раскрыла ровно тех, до кого не дошла.
    /// </summary>
    private void DrawEcho(float t)
    {
        AetherSequence.Entities.Samurai.SamuraiLogic? sam =
            _game.Player.Samurai;

        if (sam is not null && sam.EchoActive)
        {
            GVector2 origin = GameMath.ToGodot(sam.EchoOrigin);
            float radius = sam.EchoRadius;
            Color wave = AetherSequence.Entities.Samurai.SamuraiLogic.EchoColor;

  // Фронт волны рисуется дугами, а не сплошным кругом: сплошной
  // круг выглядел бы как подсветка комнаты, а не как импульс.
    float fade = sam.EchoProgress;
      for (int i = 0; i < 3; i++)
        {
    float arc = radius - i * 2.5f;
        if (arc <= 1f) continue;

  DrawArc(origin, arc, 0f, Mathf.Tau, 40,
      GameMath.Fade(wave, 0.5f * fade * (1f - i * 0.3f)), 1.5f);
      }
        }

        float pulse = 0.5f + 0.5f * MathF.Sin(t * 7f);

        for (int i = 0; i < _game.Enemies.Count; i++)
        {
            EnemyLogic e = _game.Enemies[i];
            if (e.Dead || e.EchoReveal <= 0f) continue;

            float a = GameMath.Clamp01(e.EchoReveal / 2f);
            Color c = GameMath.Fade(AetherSequence.Entities.Samurai.SamuraiLogic.EchoColor,
          0.35f + 0.5f * a * pulse);
       GVector2 p = GameMath.ToGodot(e.Pos);
            float r = e.Radius + 4f;

  // Кольцо и четыре штриха по диагоналям: так контур читается как
       // «здесь кто-то есть», а не как миникарта кружка.
      DrawArc(p, r, 0f, Mathf.Tau, 14, c, 1.5f);
            for (int k = 0; k < 4; k++)
        {
        float ang = Mathf.Tau * k / 4f + 0.4f;
       GVector2 d = new(Mathf.Cos(ang), Mathf.Sin(ang));
          DrawLine(p + d * (r + 1f), p + d * (r + 4f), c, 1.5f);
            }
        }
    }

    /// <summary>
    /// То, что рисуется под телом врага: тень на полу, кольцо
    /// появления и подсветка замаха рыцаря.
 ///
 /// Всё это заведено в логике (ShadowAlpha, OnlySpawnRing,
    /// TelegraphProgress и прочие), но при переходе на спрайты
    /// к отрисовке не подключилось: узел рисует только текстуру.
 /// Спрайт без тени висит в воздухе, а появление выглядит как
 /// протухание картинки.
    /// </summary>
    private void DrawEnemyGround(float t)
    {
     foreach (EnemyLogic e in _game.Enemies)
     {
    if (e.Dead && e.DeathTimer <= 0f) continue;

            NVector2 pos = e.Pos;

// Тень на полу. Без неё враг выглядит наклеенным на фон:
  // спрайт стоит в воздухе, и глубины пещеры не читается.
     if (!e.OnlySpawnRing && e.ShadowAlpha > 0.01f)
     {
   GVector2 at = GameMath.ToGodot(pos + e.ShadowOffset);
     DrawCircle(at, e.ShadowRadius, GameMath.Fade(Palette.Void, e.ShadowAlpha));
        }

                     // Кольцо элиты испытания. Держится весь бой, а не только при
            // появлении: игрок должен отличать усиленного врага от
            // обычного того же вида с первого взгляда, не считая урон.
            if (e.TrialElite && !e.Dead)
            {
                GVector2 ring = GameMath.ToGodot(pos);
                DrawArc(ring, e.Radius + 5f, 0f, Mathf.Tau, 20,
                    GameMath.Fade(Palette.Danger, 0.85f), 1.2f);
            }

          // Появление: пока враг проявляется, видно только кольцо на
    // полу. Именно так игрок понимает, откуда придёт враг.
      if (e.OnlySpawnRing)
        {
   GVector2 at = GameMath.ToGodot(pos);
        DrawArc(at, e.SpawnRingRadius, 0f, Mathf.Tau, 24,
        GameMath.Fade(e.Tint, 0.8f * e.SpawnProgress), 1.5f);
    }

            // Замахи и рывки. У каждого опасного движения своя
            // индикация, и форма передаёт тип опасности: клин - рывок
            // в одну линию, веер - залп по конусу, дуга - прыжок.
            // Без этого уклонение от Тени и Рыцаря выглядело одинаково,
            // а Тень рвалась вообще без предупреждения.
            if (e.ShowChargeTelegraph)
            {
                GVector2 at = GameMath.ToGodot(pos);
                float k = e.TelegraphProgress;

                DrawArc(at, e.Radius * 1.7f, 0f, Mathf.Tau, 32,
                    GameMath.Fade(Palette.Danger, 0.25f + 0.45f * k), 1.5f);

                // Заполняющаяся дуга: показывает, сколько осталось до удара.
                DrawArc(at, e.Radius * 1.7f, -Mathf.Pi * 0.5f,
                    -Mathf.Pi * 0.5f + Mathf.Tau * k, 32,
                    GameMath.Fade(Palette.Danger, e.TelegraphPulse(t)), 2.5f);

                // Клин рывка: куда именно понёсся рыцарь.
                DrawWedge(pos, e.TelegraphAngle, ChargeWedge(e), e.Radius * 1.1f,
                    GameMath.Fade(Palette.Danger, 0.12f + 0.2f * k));
            }

            if (e.ShowShadeTelegraph)
            {
                float k = e.TelegraphProgress;

                // Тень рвётся по одной линии: узкий длинный клин её цвета.
                // Форма клина отличает рывок от круглого замаха Рыцаря,
                // цвет - от всего прочего на экране.
                DrawWedge(pos, e.TelegraphAngle, ShadeWedge(e), e.Radius * 0.55f,
                    GameMath.Fade(ShadeDashColor, 0.1f + 0.28f * k));

                // Пульсирующее основание клина у ног врага.
                GVector2 at = GameMath.ToGodot(pos);
                DrawArc(at, e.Radius * 1.3f, 0f, Mathf.Tau, 20,
                    GameMath.Fade(ShadeDashColor, e.TelegraphPulse(t) * 0.7f), 1.5f);
            }

            if (e.ShowSentinelAim)
            {
                float k = e.TelegraphProgress;

                // Веер прицела: три линии будущих болтов. Тонкие и
                // полупрозрачные - это предупреждение, а не стена.
                for (int i = -1; i <= 1; i++)
                {
                    float a = e.Angle + i * SentinelFanStep;
                    NVector2 dir = GameMath.FromAngle(a);
                    NVector2 side = new NVector2(-dir.Y, dir.X) * 1.2f;
                    NVector2 tip = pos + dir * SentinelWedge(e);

                    DrawColoredPolygon(new[]
                    {
                        GameMath.ToGodot(pos),
                        GameMath.ToGodot(tip - side),
                        GameMath.ToGodot(tip + side),
                    }, GameMath.Fade(SentinelAimColor, 0.1f + 0.3f * k));
                }
            }

            if (e.ShowJumpTelegraph)
            {
                // Слизень поджимается перед прыжком: маленькая дуга над
                // головой. Раньше прыжок был главным источником
                // внезапного урона в толпе - сигнала не было вовсе.
                float k = 1f - e.StateTimer / EnemyLogic.SlimeWindup;
                GVector2 head = GameMath.ToGodot(pos - new NVector2(0f, e.Radius + 5f));
                DrawArc(head, 3f, -Mathf.Pi * 0.85f, -Mathf.Pi * 0.15f, 10,
                    GameMath.Fade(Palette.Danger, 0.3f + 0.55f * k), 1.6f);
            }
        }
    }

    /// <summary>Цвет клина рывка Тени - её собственный, фиолетовый.</summary>
    private static Color ShadeDashColor => Palette.Rgb(200, 170, 255);

    /// <summary>Цвет веера прицела Сентинела - холодный бирюзовый.</summary>
    private static Color SentinelAimColor => Palette.Rgb(102, 255, 224);

    /// <summary>Разброс линий веера прицела: как у трёх болтов Сентинела.</summary>
    private const float SentinelFanStep = 0.18f;

    /// <summary>Длина клина рывка: дальше враг не долетает.</summary>
    private static float ChargeWedge(EnemyLogic e) => e.Radius + 96f;

    private static float ShadeWedge(EnemyLogic e) => e.Radius + 120f;

    private static float SentinelWedge(EnemyLogic e) => e.Radius + 70f;

    /// <summary>
    /// Клин опасности: вытянутый треугольник от врага в направлении
    /// рывка. Чистая индикация: урона не наносит и выстрелы не блокирует.
    /// </summary>
    private void DrawWedge(NVector2 pos, float angle, float length, float halfWidth, Color color)
    {
        NVector2 dir = GameMath.FromAngle(angle);
        NVector2 side = new NVector2(-dir.Y, dir.X) * halfWidth;

        DrawColoredPolygon(new[]
        {
            GameMath.ToGodot(pos + side * 0.25f),
            GameMath.ToGodot(pos + dir * length - side),
            GameMath.ToGodot(pos + dir * length + side),
        }, color);
    }

    /// <summary>
    /// Полоска здоровья над раненым врагом.
    ///
    /// Показывается только у раненых и никогда у босса: у того своя
    /// полоса на экране, а вторая над головой сбивала бы масштаб.
 /// У здорового врага полосы нет намеренно - иначе в тёмной пещере
    /// весь экран в серых прямоугольниках.
    /// </summary>
 private void DrawEnemyBars(float t)
    {
     _ = t;

 foreach (EnemyLogic e in _game.Enemies)
        {
    if (e.Dead && e.DeathTimer <= 0f) continue;
   if (!e.ShowHpBar) continue;
   if (_game.Player.Class == PlayerClass.Samurai && e.EchoReveal <= 0f) continue;

  NVector2 origin = e.HpBarOrigin;
  if (CursedArt.Frame(CursedArt.EnemyKey(e), 0) is not null)
      origin.Y = e.Pos.Y - CursedArt.EnemyHeight(e) - 6f;
  float w = e.HpBarWidth;
const float h = 1.6f;

     GVector2 at = GameMath.ToGodot(origin);

  // Подложка: без неё полоска пропадала бы на тёмном враге.
        DrawRect(new Rect2(at.X - 1f, at.Y - 1f, w + 2f, h + 2f),
     GameMath.Argb(190, 0, 0, 0));

     float fill = e.Hp01;
     Color color = fill > 0.5f
        ? Palette.Rgb(120, 220, 140)
        : fill > 0.25f
      ? Palette.Rgb(230, 190, 90)
   : Palette.Rgb(230, 90, 90);

      DrawRect(new Rect2(at.X, at.Y, w * fill, h), color);
        }
    }

    /// <summary>
    /// Всплывающие числа урона.
    ///
    /// Логика (<c>EnemyLogic.Hurt</c>) создавала их с самого начала, но
    /// рисовать было некому - числа жили только в списке эффектов. Игрок
    /// без цифр не видит разницы между скользящим ударом и критом и не
    /// понимает, работает ли выбранная цель.
    ///
    /// Числа тонкие и гаснут к концу жизни: плотный залп не должен
    /// превращать экран в счетную доску.
    /// </summary>
    private void DrawFloatingTexts()
    {
        List<FloatingText> texts = _game.Effects.Texts;

        if (texts.Count == 0) return;

        foreach (FloatingText ft in texts)
        {
            float k = ft.MaxLife <= 0f ? 1f : GameMath.Clamp01(ft.Life / ft.MaxLife);

            // Последняя треть жизни - только затухание, без сдвига размера.
            float alpha = k > 0.65f ? 1f : k / 0.65f;
            int size = ft.Big ? 9 : 7;

            GVector2 at = GameMath.ToGodot(ft.Pos);

            // Тёмный ореол под цифрой: белое число на светящейся цели
            // иначе сливается с ней.
            Color shadow = GameMath.Fade(GameMath.Rgb(8, 7, 14), alpha * 0.85f);
            Color body = GameMath.Fade(ft.Color, alpha);

            DrawString(_font, at + new GVector2(1f, 1f), ft.Value,
                HorizontalAlignment.Left, -1, size, shadow);
            DrawString(_font, at, ft.Value,
                HorizontalAlignment.Left, -1, size, body);
        }
    }

/// <summary>
    /// Анимации каста из растровых листов.
 ///
    /// Кадр выбирается по прогрессу жизни, а сам кадр слегка
 /// разрастается: эффект должен читаться как удар, а не как
    /// появившаяся и исчезнувшая картинка. Размер кадра масштабируется
    /// под эффект с сохранением пропорций - иначе широкий кадр
    /// comet-rain растягивался бы в квадрат.
 /// </summary>
private void DrawCastSprites()
    {
        List<CastSprite> list = _game.Effects.CastSprites;

        if (list.Count == 0) return;

        foreach (CastSprite c in list)
        {
            if (c.Sheet.StartsWith("c16-", StringComparison.Ordinal)) continue;
            ImageTexture? frame = SpellSheets.Frame(c.Sheet, c.T01);

            if (frame is null) continue;

            GVector2 center = GameMath.ToGodot(c.Pos);
            GVector2 cell = SpellSheets.CellSize(c.Sheet);

            float grow = 0.82f + 0.18f * MathF.Sqrt(c.T01);
            float w = c.Size * grow;
            float h = w * cell.Y / MathF.Max(1f, cell.X);

            DrawTextureRect(frame,
                new Rect2(center.X - w * 0.5f, center.Y - h * 0.5f, w, h),
                false, GameMath.Fade(Colors.White, 1f - c.T01 * 0.35f));
        }
    }

private void DrawFields(float t)
    {
 foreach (MagicField f in _game.Effects.Fields)
        {
            if (!f.Hostile && f.Sheet.StartsWith("c16-", StringComparison.Ordinal)) continue;
      Color c = GameMath.Fade(f.Color, 0.18f * f.Life01);
    DrawCircle(GameMath.ToGodot(f.Pos), f.Radius, c);

   // Внутри поля вращается тройка искр: без неё пятно выглядит
      // как статичный диск, а не как действующая магия.
      Color edge = GameMath.Fade(f.Color, 0.5f * f.Life01);
  for (int i = 0; i < 3; i++)
       {
float a = f.Angle + i * GameMath.Tau / 3f;
         NVector2 p = f.Pos + GameMath.FromAngle(a) * f.Radius * 0.6f;
                DrawCircle(GameMath.ToGodot(p), 3f, edge);
       }

      DrawArc(GameMath.ToGodot(f.Pos), f.Radius, 0f, Mathf.Tau, 28,
        GameMath.Fade(f.Color, 0.75f * f.Life01), 1.5f);
        }

        DrawArrowZones(t);
    }

    /// <summary>
    /// Зоны стрелка: «РАЗЛОМ» тянет, «ЛОВУШКА» взводится и ждёт.
    ///
    /// Ловушка до взвода рисуется тускло и пунктиром. Иначе игрок не
    /// отличит поставленную ловушку от взорвавшейся, а разница между
    /// ними ровно в том, что вторая уже не сработает.
 /// </summary>
    private void DrawArrowZones(float t)
    {
        foreach (ArrowZone z in _game.Player.Zones.Zones)
        {
            float fade = GameMath.Clamp01(z.Life / Math.Max(0.001f, z.MaxLife));
            GVector2 p = GameMath.ToGodot(z.Pos);

            bool trap = z.Form == ArrowForm.Trap;
            Color tint = GameMath.Fade(z.Tint, fade * (trap && !z.Armed ? 0.35f : 0.8f));

            if (ArrowSheets.Frame(z.Element, "impact", 0) is null) DrawCircle(p, z.Radius, GameMath.Fade(z.Tint, fade * 0.14f));
    DrawArc(p, z.Radius, 0f, Mathf.Tau, 28, tint, trap ? 1f : 2f);

      if (trap)
            {
   if (!z.Armed)
       {
    // Дуга показывает, сколько осталось до взвода.
        float k = 1f - GameMath.Clamp01(z.ArmDelay / 0.35f);
  DrawArc(p, z.Radius * 0.6f, 0f, Mathf.Tau * k, 16, tint, 1.5f);
         continue;
       }

      // Взведённая ловушка мигает: она сработает в любой момент.
  float blink = 0.5f + 0.5f * MathF.Sin(t * 12f + z.Wave);
       DrawArc(p, z.Radius * 0.85f, 0f, Mathf.Tau, 24, GameMath.Fade(z.Tint, blink * fade), 1.5f);
  continue;
   }

  // Поле «РАЗЛОМ»: воронка закручивается вокруг центра.
            for (int i = 0; i < 3; i++)
       {
    float a = z.Age * 2.2f + i * GameMath.Tau / 3f + z.Wave;
       float r = z.Radius * (0.75f - i * 0.18f);
          NVector2 q = z.Pos + GameMath.FromAngle(a) * r;
                DrawCircle(GameMath.ToGodot(q), 2.5f, GameMath.Fade(z.Tint, fade * 0.7f));
            }
        }
    }

    /// <summary>
    /// Следы от стрел на земле.
    ///
    /// Рисуются одним слоем слоем прозрачности: у следа есть возраст,
    /// и по нему видно, догорает пятно или ещё горит. Отдельно
  /// показывается световая руна - её след это маяк, а не лужа.
    /// </summary>
    private void DrawArrowMarks(float t)
    {
        foreach (ArrowMark m in _game.Player.Marks.Marks)
        {
            if (ArrowSheets.Frame(m.Owner, "impact", 0) is not null) continue;
            float life = m.Life01;
            GVector2 p = GameMath.ToGodot(m.Pos);

bool beacon = m.Kind == MarkKind.Light;
    Color tint = GameMath.Fade(m.Tint, life * (beacon ? 0.22f : 0.34f));

    // Рисунок маяка с диска. Только для приёма «МАЯК»: остальные
        // следы остаются кругами, у них своих картинок нет.
        if (beacon)
      {
        ImageTexture? beaconArt = Assets.TryLoadFx("fx_arrow_beacon.png");

        if (beaconArt is not null)
      {
    float side = m.Radius * 2f;
            DrawTextureRect(beaconArt,
      new Rect2(p.X - m.Radius, p.Y - m.Radius, side, side),
         false, GameMath.Fade(m.Tint, life * 0.7f));
       continue;
     }
        }

   // Лёгкое покачивание: соседние следы не пульсируют в унисон,
    // иначе по земле идёт волна, которой нет в самой механике.
  float wobble = 1f + 0.08f * MathF.Sin(t * 2.4f + m.Wave);
    DrawCircle(p, m.Radius * wobble, tint);

            DrawArc(p, m.Radius * wobble, 0f, Mathf.Tau, 20,
    GameMath.Fade(m.Tint, life * 0.7f), beacon ? 2f : 1f);

   // Лужи и горящие земли тикают уроном: по краю бежит ободок,
       // чтобы игрок видел, где вредно стоять.
            if (m.Dps > 0f)
         {
      float angle = t * 2.6f + m.Wave;
                DrawArc(p, m.Radius * 0.82f, angle, angle + 1.2f, 8,
        GameMath.Fade(m.Tint, life * 0.9f), 1.5f);
         }
        }
    }

private void DrawRings()
    {
      foreach (MagicRing r in _game.Effects.Rings)
    {
            float a = GameMath.Clamp01(r.Life / r.MaxLife);
            GVector2 p = GameMath.ToGodot(r.Pos);

// Готовый рисунок удара вместо простого круга, если он
        // назначен кольцу. Показывается в начале жизни: он и есть
        // сам момент попадания, а кольцо потом только дорастает.
        ImageTexture? blast = EffectTexture(r);

        if (blast is not null)
        {
            DrawTextureRect(blast,
         new Rect2(p.X - r.Radius, p.Y - r.Radius, r.Radius * 2f, r.Radius * 2f),
       false, GameMath.Fade(r.Color, a));
  continue;
        }

  if (r.Filled) DrawCircle(p, r.Radius, GameMath.Fade(r.Color, a * 0.2f));
    DrawArc(p, r.Radius, 0f, Mathf.Tau, 32,
        GameMath.Fade(r.Color, a * 0.9f), Math.Max(0.6f, r.Thickness));
    }
   }

/// <summary>
    /// Картинка взрыва, если для этого кольца она назначена.
    ///
 /// Признак приходит из самого кольца, а не угадывается по цвету:
    /// цвет меняется от вспышки, и два разных эффекта одного оттенка
    /// неразличимы. Пустое поле - рисуется обычное кольцо.
 /// </summary>
    private static ImageTexture? EffectTexture(MagicRing r)
        => r.Art.Length == 0 ? null : Assets.TryLoadFx($"{r.Art}.png");

    /// <summary>
    /// Телеграфы: игрок обязан видеть, где прилетит, и сколько осталось.
    /// Поэтому зона наполняется к моменту удара, а по краю идёт дуга,
    /// которая растёт по кругу - это и есть обратный отсчёт.
    /// </summary>
    private void DrawTelegraphs(Node2D canvas)
    {
        foreach (Telegraph g in _game.Effects.Telegraphs)
        {
            if (!g.Hostile && g.Sheet?.StartsWith("c16-", StringComparison.Ordinal) == true) continue;
            float k = g.MaxTimer <= 0f ? 1f : GameMath.Clamp01(1f - g.Timer / g.MaxTimer);
            Color fill = GameMath.Fade(g.Color, 0.14f + k * 0.24f);
            Color edge = GameMath.Fade(g.Color, 0.55f + k * 0.45f);

            if (!g.Line)
            {
                canvas.DrawCircle(GameMath.ToGodot(g.Pos), g.Radius, fill);
                canvas.DrawArc(GameMath.ToGodot(g.Pos), g.Radius, -Mathf.Pi * 0.5f,
                    -Mathf.Pi * 0.5f + k * Mathf.Tau, 32, edge, 2f);
                continue;
            }

            NVector2 end = g.Pos + g.Dir * g.Length;
            NVector2 side = new NVector2(-g.Dir.Y, g.Dir.X) * (g.Width * 0.5f);
            GVector2[] quad =
            {
                GameMath.ToGodot(g.Pos - side),
                GameMath.ToGodot(end - side),
                GameMath.ToGodot(end + side),
                GameMath.ToGodot(g.Pos + side),
            };
            canvas.DrawColoredPolygon(quad, fill);
            canvas.DrawPolyline(new[] { quad[0], quad[1], quad[2], quad[3], quad[0] }, edge, 1.5f);
        }
    }

    private void DrawPickups(float t)
    {
        foreach (Pickup pk in _game.Pickups)
        {
            float pulse = 1f + 0.18f * MathF.Sin(t * 5f + pk.Wave);
            float alpha = pk.Life < 3f ? (MathF.Sin(pk.Life * 18f) > 0f ? 0.35f : 1f) : 1f;
            Color c = GameMath.Fade(Pickup.KindColor(pk.Kind), alpha);
            GVector2 p = GameMath.ToGodot(pk.Pos);
            float s = 2f * pulse;
            DrawRect(new Rect2(p - new GVector2(s * 0.5f, s * 0.5f), new GVector2(s, s)), c);
            DrawRect(new Rect2(p - new GVector2(0.5f, 0.5f), new GVector2(1f, 1f)),
                GameMath.Fade(Godot.Colors.White, alpha));
        }
    }

    /// <summary>
    /// Глубокий оттенок <see cref="Palette.ExitOpen"/> для рисунка портала
    /// прямо в мире.
    ///
    /// Свет в этой игре аддитивный: он накладывается поверх уже
    /// нарисованного. Бледный ExitOpen (150,220,255) в свете костра
    /// получал +118 по красному и полностью выжигался в (255,255,255) -
    /// портал читался белым. Глубокий синий того же тона переживает
    /// наложение тёплого света и остаётся голубым. На миникарте и у
    /// кольца открытия остаётся исходный ExitOpen: там нет света.
    /// </summary>
    private static readonly Color PortalWorld = GameMath.Argb(255, 46, 146, 255);

    /// <summary>
    /// Портал на следующий уровень.
    ///
    /// Закрытый портал - тусклая метка на полу: её видно в свете игрока,
    /// но она не спорит с боем. Открытый - пульсирующая воронка: ядро,
    /// вихрь из дуг и яркое кольцо. Цвет тот же, что на миникарте и у
    /// кольца открытия (<see cref="Palette.ExitOpen"/>), только взятый
    /// глубже для мира (см. <see cref="PortalWorld"/>), - игрок запоминает
    /// одну «подпись» выхода, а не три.
    ///
    /// Свой свет у портала появляется отдельно в LightRig: без него
    /// в темноте открытый портал всё равно был бы чёрной дырой.
    /// </summary>
    private void DrawPortal(float t)
    {
        GVector2 p = GameMath.ToGodot(_game.Level.ExitPos);

        if (!_game.Level.ExitOpen)
        {
            // Закрытый: каменное кольцо. Края - светлый Muted, чтобы
            // метка читалась и в тёплом свете костра, а не сливалась
            // с полом; холодный ExitClosed остаётся внутри. Ярче
            // делать нельзя - иначе открытый портал, который должен
            // бросаться в глаза, перестанет отличаться.
            DrawArc(p, 15f, 0f, Mathf.Tau, 32,
                GameMath.Fade(Palette.Muted, 0.55f), 2f);
            DrawArc(p, 10f, 0f, Mathf.Tau, 24,
                GameMath.Fade(Palette.ExitClosed, 1f), 2.5f);

            // Четыре засечки по сторонам: закрытый портал читается как
            // люк, а не как просто круг.
            for (int i = 0; i < 4; i++)
            {
                float a = i * (Mathf.Tau / 4f) + 0.785f;
                GVector2 dir = new(MathF.Cos(a), MathF.Sin(a));
                DrawLine(p + dir * 11f, p + dir * 14f,
                    GameMath.Fade(Palette.Muted, 0.45f), 1.5f);
            }

            return;
        }

        float pulse = 1f + 0.12f * MathF.Sin(t * 4.1f);

        // Подсветка пола и ядро: глубокое синее кольцо вокруг
        // белёсого центра. Ядро маленькое - горячая точка внутри
        // холодного вихря, а не источник цвета.
        DrawCircle(p, 18f * pulse, GameMath.Fade(PortalWorld, 0.35f));
        DrawCircle(p, 4f, GameMath.Fade(Godot.Colors.White,
            0.30f + 0.12f * MathF.Sin(t * 4.1f)));

        // Вихрь: три дуги, вращающиеся вокруг центра.
        for (int i = 0; i < 3; i++)
        {
            float a = t * 1.7f + i * (Mathf.Tau / 3f);
            DrawArc(p, 11.5f, a, a + 1.1f, 8,
                GameMath.Fade(PortalWorld, 0.95f), 1.8f);
        }

        // Кольца: внешнее пульсирует, внутреннее держит форму.
        DrawArc(p, 16f * pulse, 0f, Mathf.Tau, 40,
            GameMath.Fade(PortalWorld, 1f), 2.2f);
        DrawArc(p, 8f, 0f, Mathf.Tau, 24,
            GameMath.Fade(PortalWorld, 0.9f), 1.4f);
    }

    /// <summary>
    /// Маяки. Вид выбирается классом игрока: кристалл у мага, костёр у
    /// стрелка. Механика при этом одна, поэтому здесь только вид и цвет.
    /// </summary>
    private void DrawCrystals(float t)
    {
        bool fire = CharacterClasses.Beacon(_game.Player.Class) == BeaconKind.Campfire;
        ImageTexture? tex = fire ? _campfire : _crystal;
        if (tex is null) return;

        float w = tex.GetWidth();
        float h = tex.GetHeight();
        Color beacon = CharacterClasses.BeaconColor(_game.Player.Class);

        foreach (Crystal c in _game.Crystals)
        {
            float charge = c.ChargeRatio;

            // Костёр стоит на полу, кристалл чуть парит.
            float bob = fire ? 0f : MathF.Sin(t * 1.6f + c.Wave) * 0.9f;
            GVector2 p = GameMath.ToGodot(new NVector2(c.Pos.X - w * 0.5f, c.Pos.Y - h + 5f + bob));

            // Неактивный маяк виден только силуэтом, иначе игрок не поймёт,
            // куда идти. Зарядка проявляет его снизу вверх.
            Color tint = c.Activated
                ? beacon
                : GameMath.Mix(GameMath.Rgb(10, 14, 30), beacon, charge);
            float alpha = c.Activated ? 1f : 0.45f + charge * 0.55f;
            DrawTextureRect(tex, new Rect2(p, new GVector2(w, h)), false,
                GameMath.Fade(tint, alpha));

            // Свет зажигается по мере зарядки.
            if (!c.Activated && charge > 0.02f)
            {
                DrawArc(GameMath.ToGodot(c.Pos + new NVector2(0f, 3f)), 10f + charge * 5f,
                    0f, Mathf.Tau, 24, GameMath.Fade(beacon, 0.9f), 1.5f);
            }
        }
    }

    private void DrawBeams()
    {
        foreach (BeamFx b in _game.Effects.Beams)
        {
            if (b.Sheet?.StartsWith("c16-", StringComparison.Ordinal) == true) continue;
            float a = GameMath.Clamp01(b.Life / b.MaxLife);
            NVector2 half = b.Perpendicular * 1.5f;
            GVector2[] quad =
            {
                GameMath.ToGodot(b.Start - half),
                GameMath.ToGodot(b.End - half),
                GameMath.ToGodot(b.End + half),
                GameMath.ToGodot(b.Start + half),
            };
            DrawColoredPolygon(quad, GameMath.Fade(b.Color, a * 0.8f));
        }
    }
}

/// <summary>
/// Отдельный узел для частиц.
///
/// Вынесен из <see cref="SimRenderer"/>, потому что частиц много и они
/// обновляются каждый кадр: отдельный узел позволяет движку сортировать
/// их одним проходом и не перерисовывать вместе со всем миром.
/// </summary>
internal sealed partial class ParticleLayer : Node2D
{
    private GameLogic _game = default!;

    public void Attach(GameLogic game) => _game = game;

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        foreach (Particle p in _game.Effects.Particles)
        {
            // След гаснет к концу жизни, иначе вспышка оставляла бы
            // серый прямоугольник на весь следующий кадр.
            float a = p.MaxLife <= 0f ? 1f : GameMath.Clamp01(p.Life / p.MaxLife);
            Color c = GameMath.Fade(p.Color, a * (p.Additive ? 0.8f : 1f));
            GVector2 pos = GameMath.ToGodot(p.Pos);
            float s = p.Size * (0.4f + a * 0.6f);
            DrawRect(new Rect2(pos - new GVector2(s * 0.5f, s * 0.5f), new GVector2(s, s)), c);
        }
    }
}
