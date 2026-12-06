using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using Godot;
using GVector2 = Godot.Vector2;
using NVector2 = System.Numerics.Vector2;

// Точечное включение, см. PlayerLogic: здесь null означает «узел не привязан».
#nullable enable

namespace AetherSequence.Game;

/// <summary>
/// Узел игрока: тело, плащ, факел и источник света.
///
/// Узел ничего не решает. Логика лежит в <see cref="Logic"/>, а её
/// двигает <see cref="AetherSequence.Simulation.GameLogic"/>; здесь только
/// отображение состояния. Разделение вынужденное: если бы узел считал
/// движение сам, пришлось бы либо запускать движок для проверки логики,
/// либо получать два разных игрока - один на экране, другой в бою. Такое
/// и случилось при первой попытке: узел создавал собственную PlayerLogic,
/// и картинка с миром разошлись.
///
/// Класс можно сменить на лету: тело, плащ и форма маяка разные, поэтому
/// при смене класса текстуры и кэш кадров пересобираются в тех же узлах
/// (см. <see cref="EnsureClassChanged"/>), новые узлы не создаются.
/// </summary>
internal sealed partial class PlayerActor : Node2D
{
    private PlayerLogic _logic = default!;
    private Sprite2D _body = default!;
    private Sprite2D _cape = default!;
    private Sprite2D _torch = default!;

    private bool _flip;

    /// <summary>Логика, которую рисует узел. Задаётся через <see cref="Attach"/>.</summary>
    public PlayerLogic Logic => _logic;

/// <summary>
    /// Привязать узел к логике симуляции и собрать спрайты под класс.
/// Вызывается один раз, до первого кадра.
/// </summary>
    public void Attach(PlayerLogic logic)
    {
        _logic = logic;
        BuildSprites();
        SyncTransform(0f);
    }

private void BuildSprites()
    {
        _spriteClass = _logic.Class;

        _body = new Sprite2D
        {
            Name = "Body",
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = 10,
        };
        AddChild(_body);

        // Плащ рисуется только если для него есть файл.
        //
        // Иначе срабатывала ASCII-заглушка, и она была чужеродной:
        // тело пришло из файла и оказалось фигурой в плаще с
        // нарисованной одеждой, а под ним проступал силуэт старого
        // ASCII-плаща. Плащ из кода имел смысл, когда тело тоже было
        // из кода; теперь он ничего не добавляет, только мешает.
        _cape = new Sprite2D
        {
            Name = "Cape",
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = 9,
        };
        AddChild(_cape);

        _torch = new Sprite2D
        {
            Name = "Torch",
            Centered = false,
            TextureFilter = CanvasItem.TextureFilterEnum.Nearest,
            ZIndex = 11,
        };
        AddChild(_torch);

        RefreshClassTextures();

        // Света здесь нет намеренно. Он живёт в LightRig вместе с маяками
        // и следами от стрел: три источника в трёх разных узлах давали
        // три разные по яркости пятна в одной пещере.
    }

    /// <summary>Класс, под который сейчас собраны текстуры узлов.</summary>
    private PlayerClass _spriteClass;

    /// <summary>
    /// Поставить текстуры текущего класса в уже существующие узлы.
    ///
    /// Узлы создаются один раз в <see cref="BuildSprites"/>: повторное
    /// AddChild давало бы второе тело поверх первого.
    /// </summary>
    private void RefreshClassTextures()
    {
        ImageTexture? drawn = CursedArt.Frame(CursedArt.HeroKey(_logic.Class), 0);
        _body.Texture = drawn ?? CharacterClasses.Body(_logic.Class).Texture(CharacterClasses.BodyName(_logic.Class));
        _cape.Texture = drawn is null ? Assets.TryLoad(CharacterClasses.CapeName(_logic.Class)) : null;
        _torch.Texture = Sprites.Torch.Texture("Torch");
    }

    /// <summary>
    /// Смена класса на лету: те же узлы, новые текстуры и новый кэш кадров.
    ///
    /// Кадры анимации собраны под тег класса, поэтому без сброса маг
    /// продолжал бы показывать стрелковые серии. Узлы при этом не
    /// пересоздаются - только перекрашиваются.
    /// </summary>
    private void EnsureClassChanged()
    {
        if (_spriteClass == _logic.Class) return;

        _spriteClass = _logic.Class;

        _framesChecked = false;
        _idle = null;
        _walk = null;
        _shot = null;
        _dash = null;
        _appliedFrame = -1;
        _lastShotAt = -99f;
        _lastBowHeld = 0f;

        RefreshClassTextures();
    }

    /// <summary>
    /// Перенести состояние логики в узлы.
    ///
    /// Узел не обновляет логику - только показывает её. Позиция берётся
    /// каждый кадр заново, потому что единственный источник истины -
    /// симуляция, а она двигает игрока даже когда ввода нет (рывок,
    /// отбрасывание, замедление).
    /// </summary>
public void SyncVisual(float dt)
    {
    if (_logic is null) return;

        EnsureClassChanged();

        if (CursedArt.Frame(CursedArt.HeroKey(_logic.Class), 0) is null) LoadFrames();

   TrackShot();
  SyncTransform(dt);
    SyncLook();
    }

    /// <summary>
    /// Отметка времени последнего выстрела.
    ///
    /// Стоит в узле, а не в логике: анимация - дело рисования, и
    /// заводить для неё поле в боевой логике незачем. Ловится по
    /// фазе лука: когда тетива пошла, кадры выстрела идут.
    /// </summary>
    private float _lastBowHeld = 1f;

    private void TrackShot()
    {
        // Тезис отпускания: натяжение пая�� и�� 0.
        if (_logic.BowHeld < _lastBowHeld && _lastBowHeld > 0.01f) _lastShotAt = _logic.AnimTime;

        _lastBowHeld = _logic.BowHeld;
    }

    private void SyncTransform(float dt)
    {
        Position = GameMath.ToGodot(_logic.Pos);

        // Факел смещён в сторону прицела: так ореол идёт от руки, а не
        // из центра тела. Ручка короткая, иначе свет уезжал бы на два
        // тайла от персонажа.
        NVector2 hand = GameMath.FromAngle(_logic.AimAngle) * HandReach;
        _torch.Position = GameMath.ToGodot(hand);
    }

private void SyncLook()
    {
        PlayerClass cls = _logic.Class;
        ImageTexture? drawn = CursedArt.Frame(CursedArt.HeroKey(cls), CursedArt.HeroPose(_logic, _logic.AnimTime - _lastShotAt));
        if (drawn is not null)
        {
            _body.Texture = drawn;
            _body.Offset = CursedArt.Anchor(drawn);
            _body.FlipH = MathF.Cos(_logic.AimAngle) < 0f;
            _body.Modulate = GameMath.Mix(Colors.White, _logic.ElementTint, .08f);
            if (_logic.Invuln > 0f && MathF.Sin(_logic.AnimTime * 26f) < 0f)
                _body.Modulate = new Color(_body.Modulate, .5f);
            _cape.Visible = false;
            // Оружие уже нарисовано в позе; отдельный факел создавал вторую руку.
            _torch.Visible = false;
            return;
        }
        _cape.Visible = _cape.Texture is not null;
        _torch.Visible = cls != PlayerClass.Samurai;

        // Кадр анимации. Сначала рывок, потом выстрел: рывок длится
        // 0,18 секунды и виден как одно резкое движение, а выстрел -
        // короткий отпускание тетивы. Приоритет у рывка, потому что
        // во время рывка стрелять нельзя и кадры не должны смешиваться.
        int frame = DashFrame();

        if (frame < 0)
        {
            frame = ShotFrame();

            if (frame < 0) frame = WalkFrame();
            if (frame < 0) frame = IdleFrame();
        }

        ApplyFrame(frame);

        // Спрайт разворачивается в сторону прицела. Порог сравнивается с
        // нулём, а не с углом в 90 градусов: иначе при переходе через
        // верх и низ спрайт переворачивался бы на долю кадра.
        bool flip = MathF.Cos(_logic.AimAngle) < 0f;
        if (flip != _flip)
        {
            _flip = flip;
            _body.FlipH = flip;
            _cape.FlipH = flip;
            _torch.FlipH = flip;
        }

// Мерцания света здесь больше нет: ореол дышит в LightRig, где
  // он считается вместе с маяками и следами.
        //
   // Тело окрашено в оттенок последней стихии, а при уроне вспыхивает
        // белым. Оттенок живёт в логике: он же красит следы от стрел.
        float flash = GameMath.Clamp01(_logic.HitFlash);
        Color tint = GameMath.Mix(GameMath.Mix(Colors.White, _logic.ElementTint, .18f), Colors.White, flash);

        // Неуязвимость видна миганием - иначе игрок не понимает, почему его
        // не бьют, и решает, что урон сломался.
        if (_logic.Invuln > 0f)
        {
            tint = GameMath.Mix(tint, Colors.White, 0.35f * MathF.Abs(MathF.Sin(_logic.AnimTime * 26f)));
        }

        _body.Modulate = tint;
        _cape.Modulate = GameMath.Mix(Colors.White, _logic.ElementTint, .12f * (1f - flash));

// Тело чуть покачивается при ходьбе - без этого персонаж выглядит
        // скользящим, а не идущим. Покачивание идёт только в покое: в
        // кадрах замаха и рывка тело должно стоять ровно, иначе
        // персонаж дёргается поверх нарисованного движения.
        //
        // Амплитуда берётся от высоты тела: у 16x20 это был один пиксель,
  // а у крупного тела один пиксель не виден вовсе.
      float bob = MathF.Round(MathF.Max(1f, _body.Texture?.GetHeight() ?? 20) / 20f);
     float walk = MathF.Sin(_logic.WalkPhase) * bob;
   bool idle = frame < IdleFrames;

     ApplyBodyAnchor(idle ? walk : 0f);
    }

    /// <summary>
    /// Кадры анимации тела, загруженные с диска.
    ///
    /// Пусто - значит файлов нет и рисуется один спрайт, как раньше.
    /// Проверка идёт один раз: иначе каждый кадр лез бы на диск.
    /// </summary>
    private ImageTexture[]? _idle;
  private ImageTexture[]? _walk;
    private ImageTexture[]? _shot;
    private ImageTexture[]? _dash;

    private const int IdleFrames = BodyAnimator.IdleFrames;

    /// <summary>Кадров рывка.</summary>
    private const int DashFrames = BodyAnimator.DashFrames;

    /// <summary>Кадров ходьбы.</summary>
  private const int WalkFrames = BodyAnimator.WalkFrames;

    /// <summary>Кадров замаха.</summary>
    private const int CastFrames = BodyAnimator.CastFrames;
    private const int ShotFrames = 4;

    /// <summary>Время кадра анимации, секунды.</summary>
    private const float ShotFrameTime = 0.06f;
    private const float IdleFrameTime = 0.16f;

    private bool _framesChecked;

/// <summary>
    /// Кадры анимации тела.
    ///
    /// Раньше здесь стояло `if (_logic.Class != PlayerClass.Archer)
    /// return;`, и имя серии было зашито строкой "archer_body": анимация
    /// была только у стрелка, хотя механизм давно был общий. Рядом с
    /// этой строкой лежал посчитанный и неиспользованный тег класса -
    /// обобщение было начато и не закончено.
    ///
    /// Теперь серии называются по тегу класса, поэтому маг и самурай
    /// получают ту же анимацию. Порядок выбора такой:
    ///
    /// 1. Нарисованные вручную кадры, если они лежат на диске.
    /// 2. Кадры, выведенные из одного рисунка тела (BodyAnimator).
    /// 3. Один спрайт без анимации - как было в самом начале.
 ///
    /// Второй пункт и есть ответ на «добавь анимаций»: рисунок тела
    /// один, а покачивание, наклон, смаз и замах получаются из него
 /// сами.
    /// </summary>
    private void LoadFrames()
  {
        if (_framesChecked) return;
        _framesChecked = true;

        string tag = CharacterClasses.FileTag(_logic.Class);
        ImageTexture body = CharacterClasses.Body(_logic.Class).Texture(CharacterClasses.BodyName(_logic.Class));

        // Ручные кадры важнее выведенных: нарисованный от руки рывок
        // не должен теряться из-за того, что рядом лежит файл тела.
        _idle = LoadSeries($"{tag}_body", IdleFrames, true)
            ?? BodyAnimator.IdleFramesOf(tag, body);

        _walk = LoadSeries($"{tag}_walk", WalkFrames, false)
      ?? BodyAnimator.WalkFramesOf(tag, body);

        _shot = LoadSeries($"{tag}_shot", CastFrames, false)
        ?? BodyAnimator.CastFramesOf(tag, body);

        _dash = LoadSeries($"{tag}_dash", DashFrames, false)
            ?? BodyAnimator.DashFramesOf(tag, body);
    }

    /// <summary>
    /// Кадры вида file_0, file_1, file_2...
    ///
    /// Серия считается пригодной только если нашлись все кадры:
    /// иначе анимация дёргалась бы на переходе между имеющимися и
    /// отсутствующими. У покоя последний кадр необязателен - можно
    /// вернуться на нулевой.
    /// </summary>
    private static ImageTexture[]? LoadSeries(string file, int count, bool loopLast)
    {
        List<ImageTexture> frames = new();

        for (int i = 0; i < count; i++)
        {
            ImageTexture? texture = Assets.TryLoad($"{file}_{i}.png");

            if (texture is null)
            {
                if (i == 0) return null;
                if (!loopLast) return null;
                break;
            }

            frames.Add(texture);
        }

        // Покой: при трёх файлах archer_body, archer_body_1 и
        // archer_body_2 нужен ещё кадр для замыкания цикла. Тот же
        // первый кадр и ставится последним.
        if (loopLast && frames.Count > 0)
        {
            ImageTexture? last = Assets.TryLoad($"{file}_{frames.Count}.png");
            frames.Add(last ?? frames[0]);
        }

        return frames.Count > 1 ? frames.ToArray() : null;
    }

/// <summary>
    /// Раскладка кадров по номерам: сначала покой, потом ходьба, потом
    /// рывок, потом замах.
    ///
    /// Номера считаются от этих границ, а не задаются числами в
    /// разных местах: раньше индекс замаха был `IdleFrames + IdleFrames
 /// + кадр`, что работало только пока серий было ровно две и обе
    /// начинались с трёх. С появлением ходьбы такое вычисление
    /// разъехалось бы при первой же правке.
    /// </summary>
    private int WalkBase => IdleFrames;

    private int DashBase => IdleFrames + WalkFrames;

    private int CastBase => IdleFrames + WalkFrames + DashFrames;

    /// <summary>Кадр рывка или -1, если кадров нет либо рывка не видно.</summary>
    private int DashFrame()
    {
        if (_dash is null || !_logic.Dashing) return -1;

        float k = 1f - _logic.DashTimer / MoveTuning.DashTime;
        int frame = Math.Clamp((int)(k * _dash.Length), 0, _dash.Length - 1);
        return DashBase + frame;
    }

    /// <summary>Кадр ходьбы или -1, если персонаж стоит на месте.</summary>
    private int WalkFrame()
    {
        if (_walk is null) return -1;
        if (_logic.Vel.Length() < 1f) return -1;

        float t = _logic.WalkPhase / (MathF.Tau * 2f);
        int frame = (int)(t * _walk.Length) % _walk.Length;
        return WalkBase + frame;
    }

       /// <summary>
    /// Кадр замаха или -1.
    ///
    /// Окно строго ограничено длительностью серии: раньше верхняя граница
    /// считалась от CastFrames, а шаг - от неё же, из-за чего кадр выстрела
    /// либо не доходил до последних кадров, либо зависал и после выстрела.
    /// </summary>
    private int ShotFrame()
    {
        if (_shot is null) return -1;

        float elapsed = _logic.AnimTime - _lastShotAt;
        if (elapsed < 0f || elapsed >= _shot.Length * ShotFrameTime) return -1;

        int frame = (int)(elapsed / ShotFrameTime);
        if (frame < 0 || frame >= _shot.Length) return -1;

        return CastBase + frame;
    }

    /// <summary>
    /// Кадр покоя: медленное качание между тремя кадрами тела.
    ///
    /// Фаза идёт от времени жизни анимации, а не от шага ходьбы:
    /// стоящий на месте герой всё равно должен дышать, а качание от
    /// шага дёргалось бы при смене ритма.
    /// </summary>
    private int IdleFrame()
    {
        if (_idle is null) return -1;

        float t = _logic.AnimTime / IdleFrameTime;
        int frame = (int)(t % _idle.Length);
        return frame < _idle.Length ? frame : 0;
    }

    private int _appliedFrame = -1;

    private void ApplyFrame(int frame)
    {
        if (frame == _appliedFrame) return;
        _appliedFrame = frame;

        if (frame < 0)
        {
            _body.Texture = CharacterClasses.Body(_logic.Class).Texture(CharacterClasses.BodyName(_logic.Class));
            return;
        }

        ImageTexture? texture = FrameAt(frame);
        if (texture is not null) _body.Texture = texture;
    }

private ImageTexture? FrameAt(int frame)
    {
        if (frame < IdleFrames)
    return _idle is not null && frame < _idle.Length ? _idle[frame] : null;

   if (frame < DashBase)
        {
   int walk = frame - WalkBase;
            return _walk is not null && walk < _walk.Length ? _walk[walk] : null;
        }

        if (frame < CastBase)
        {
    int dash = frame - DashBase;
         return _dash is not null && dash < _dash.Length ? _dash[dash] : null;
        }

        int cast = frame - CastBase;
        return _shot is not null && cast < _shot.Length ? _shot[cast] : null;
    }

    /// <summary>Момент последнего выстрела, для кадров анимации.</summary>
    private float _lastShotAt = -99f;

    /// <summary>Насколько факел вытянут от центра тела, мировых пикселей.</summary>
    private const float HandReach = 7f;

/// <summary>
    /// Привязка тела к позиции игрока.
    ///
    /// Смещение стояло константами 8 и 18 - это в точности половина
    /// ширины и высота минус два для тела 16x20, то есть «по центру
    /// ширины, ногами на два пикселя ниже узла». Тела стали крупнее,
  /// и константы перестали соответствовать картинке: спрайт уезжал
    /// от игрока и висел выше своей тени.
 ///
    /// Теперь берётся от настоящего размера текстуры, поэтому работает
    /// и для 16x20, и для 34x40, и для любой следующей переделки.
    /// </summary>
    private void ApplyBodyAnchor(float walkBob)
    {
        Texture2D? texture = _body.Texture;
        if (texture is null) return;

      float w = texture.GetWidth();
        float h = texture.GetHeight();

        _body.Offset = new GVector2(-w * 0.5f, -(h - 2f) + walkBob);
    }
}
