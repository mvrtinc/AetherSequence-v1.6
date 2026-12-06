using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;
using NVector2 = System.Numerics.Vector2;

#nullable enable

namespace AetherSequence.Game;

/// <summary>
/// Всё освещение мира как настоящий GPU-свет.
///
/// Узлы <see cref="PointLight2D"/> дают то, что видно глазом: ореол
/// вокруг игрока, горящий маяк, следы от стрел. А <see cref="LightField"/>
/// считает ту же освещённость для логики - чтобы враги действительно
/// спали в темноте и просыпались на свет.
///
/// Обе части берут один и тот же список источников. Если считать их
/// раздельно, получится ровно то, что уже было: враги засыпали на глазах
/// у зажжённого маяка, потому что <c>LightProbe</c> возвращал константу
/// и "сон в темноте" был нарисован, но не работал.
///
/// Темнота - это <see cref="CanvasModulate"/> с маленьким значением, а не
/// чёрный экран: при нуле игрок не видел бы стен у себя под ногами.
/// </summary>
internal sealed partial class LightRig : Node2D
{
    /// <summary>
    /// Подложка для мировых подписей.
    ///
    /// CanvasModulate затемняет весь слой, включая текст, поэтому подсказку
 /// «УДЕРЖИВАЙ F» нельзя рисовать в этом же узле: в тёмной пещере
    /// она стала бы нечитаемой ровно там, где нужнее всего.
    /// </summary>
    private partial class HintCanvas : Node2D
    {
        public LightRig? Rig;

        public override void _Draw()
     {
    Rig?.DrawBeaconHints(this);
        }
    }

    private HintCanvas? _hints;
    internal Rect2 HintAvoidance { get; set; }
/// <summary>
    /// Насколько темно в неосвещённой части пещеры.
    ///
    /// Должно быть почти ноль: иначе сквозь темноту читается сетка всех
    /// комнат уровня, и игрок видит планировку целиком - ровно то, чего
    /// не должно быть. Планировку показывает не фон, а собственный
    /// ореол игрока: он и есть единственный источник света по умолчанию.
    /// </summary>
    private const float Ambient = 0.015f;

    /// <summary>Сколько маяков одновременно может гореть.</summary>
    private const int MaxBeacons = 24;

    /// <summary>Сколько следов от стрел одновременно светят.</summary>
    private const int MaxMarks = 48;

    private GameLogic _sim = default!;
    private readonly List<PointLight2D> _beacons = new();
    private readonly List<PointLight2D> _marks = new();
    private readonly List<(NVector2 Pos, float Radius, Color Color, float Intensity)> _markLights = new();
    private readonly LightField _field = new();
    private PointLight2D? _glow;
    private PointLight2D? _bossCore;

    /// <summary>Свет открытого портала на следующий уровень. Создаётся в BuildBeacons.</summary>
    private PointLight2D? _portal;

    /// <summary>Фоновая темнота. Диагностика печатает её вместе с затуханием.</summary>
    public float AmbientLevel => Ambient;

    /// <summary>Позиция игрока. Нужна диагностике, чтобы мерить свет от игрока.</summary>
    public NVector2 PlayerPos => _sim?.Player?.Pos ?? NVector2.Zero;

    /// <summary>
    /// Освещённость произвольной точки, 0..1.
    ///
    /// Открыт наружу ради диагностики: по ней видно, что темнота на самом
    /// деле тёмная, а не просто нарисована красивым градиентом.
    /// </summary>
    public float ProbeAt(NVector2 pos) => _field.At(pos);

public void Setup(GameLogic sim)
    {
     _sim = sim;

   // Проба отдаёт миру ту же освещённость, что видит глаз, и по тем же
        // правилам, включая стены между источником и точкой.
        EnemyLogic.LightProbe = _field.At;
      _field.Level = sim.Level;

        BuildDarkness();
        BuildBeacons();

        // Подсказка живёт в СВОЕМ слое поверх мира: она должна
        // читаться в темноте, а темнота съедает текст вместе с миром.
        //
        // Раньше это был обычный Node2D внутри LightRig, и не помогало:
        // CanvasModulate в Godot 4 действует на весь слой целиком, а не
        // на поддерево, поэтому текст умножался на 0.015 и пропадал.
        // Отдельный CanvasLayer темноту не наследует. Слой следует за
        // камерой, так что мировые координаты остаются годными.
        CanvasLayer hintLayer = new() { Name = "HintLayer", Layer = 5, FollowViewportEnabled = true };
        AddChild(hintLayer);

        _hints = new HintCanvas { Name = "Hints", Rig = this, ZIndex = 200 };
        hintLayer.AddChild(_hints);
    }

    /// <summary>
    /// Темнота пещеры.
    ///
    /// CanvasModulate умножает цвет всего слоя на заданный, а PointLight2D
    /// поверх возвращает свет. Так темнота стоит ноль: её считает видеокарта.
    /// В старой версии это была маска 160x90, наложение которой съедало
    /// 2.4 мс на кадр.
    /// </summary>
private void BuildDarkness()
    {
    _darkness = new CanvasModulate
     {
       Name = "Darkness",
    Color = new Color(Ambient, Ambient * 0.94f, Ambient * 1.7f, 1f),
   };

     AddChild(_darkness);
    }

    /// <summary>Затемнение всего слоя. Меняется флагом --no-dark.</summary>
    private CanvasModulate? _darkness;

    /// <summary>
    /// Убрать темноту или вернуть её.
    ///
    /// Флаг --no-dark разбирался, но ни на что не влиял: темнота
    /// собиралась как CanvasModulate и больше никем не трогалась.
    /// Нужен он для проверки карт и тайлов без света - иначе
  /// пещера проверяется только в почти чёрном.
    /// </summary>
    public void SetDarkness(bool on)
    {
        if (_darkness is null) return;

        _darkness.Color = on
            ? new Color(Ambient, Ambient * 0.94f, Ambient * 1.7f, 1f)
          : Colors.White;
    }

    /// <summary>
    /// Узлы света для маяков и следов создаются заранее.
    ///
    /// Кристаллы зажигаются часто, и создавать узел в момент активации
    /// означало бы аллокации в конце уровня, когда кадр и так тяжелее
    /// всего. Здесь узлы просто включаются и выключаются.
    /// </summary>
    private void BuildBeacons()
    {
        for (int i = 0; i < MaxBeacons; i++)
        {
PointLight2D light = new()
       {
       Name = $"Beacon{i}",
      Visible = false,
  Texture = LightTexture.Create(),
ShadowEnabled = true,
  BlendMode = Light2D.BlendModeEnum.Add,
     // Костёр видит и стены, и колонны.
            //
            // Именно ShadowItemCullMask, а не LightMask: у источника их
            // два, и они отвечают за разное. LightMask - какие предметы
            // света освещаются, а вот какие окклюдеры источник задевает -
            // это ShadowItemCullMask. С проверенной на кадре разницей в
   // 24 тысячи пикселей: с LightMask колонны не виделись ни одному
            // свету вообще, потому что у них маска 2, а у света 1.
            ShadowItemCullMask = LightMasks.Beacons,
    };
    ApplySoftShadows(light);
        _beacons.Add(light);
         AddChild(light);
    }

    for (int i = 0; i < MaxMarks; i++)
        {
PointLight2D light = new()
    {
   Name = $"Mark{i}",
         Visible = false,
                Texture = LightTexture.Create(),
       // У следов тоже тени. След лежит на полу рядом со стеной, и
      // без них он освещал пол за этой стеной.
    ShadowEnabled = true,
        BlendMode = Light2D.BlendModeEnum.Add,
        };
    ApplySoftShadows(light);
      _marks.Add(light);
        AddChild(light);
        }

    // Портал на следующий уровень. Узел один и постоянный: уровень
    // меняется на каждом спуске, а свет просто переставляется на новый
    // ExitPos и включается только вместе с ExitOpen (см. SyncPortal).
    _portal = new PointLight2D
        {
            Name = "ExitPortal",
            Visible = false,
            Texture = LightTexture.Create(),
            ShadowEnabled = true,
            BlendMode = Light2D.BlendModeEnum.Add,
            // Портал светит по стенам и колоннам - как маяк.
            ShadowItemCullMask = LightMasks.Beacons,
        };
    ApplySoftShadows(_portal);
        AddChild(_portal);
}

    public override void _Process(double delta)
    {
        float t = (float)_sim.Time;

        // Уровень пересоздаётся на каждом спуске, и проба обязана смотреть
        // в новый: со ссылкой, взятой один раз при Setup, стены искались бы
        // на прошлом этаже, и свет проходил бы сквозь то, чего на нём уже
        // нет. Присваивание указателя ничего не стоит.
        _field.Level = _sim.Level;

   _field.Begin();
        SyncBeacons(t);
        SyncPortal(t);
SyncMarks();
        SyncBossCore();
     SyncPlayerGlow();

  // Подсказка перерисовывается каждый кадр: игрок ходит, и цель
        // подсказки меняется вместе с ним.
   _hints?.QueueRedraw();
    }

    /// <summary>Призма/проклятие/жар читаются на боссе даже вне фонаря игрока.</summary>
    private void SyncBossCore()
    {
        EnemyLogic? boss = _sim.Player.Class == PlayerClass.Samurai ? null
            : _sim.Enemies.FirstOrDefault(e => e.IsBoss && !e.Dead);
        if (boss is null)
        {
            if (_bossCore is not null) _bossCore.Visible = false;
            return;
        }
        if (_bossCore is null)
        {
            _bossCore = new PointLight2D
            {
                Name = "BossCore", Texture = LightTexture.Create(),
                BlendMode = Light2D.BlendModeEnum.Add, ShadowItemCullMask = LightMasks.Beacons,
            };
            ApplySoftShadows(_bossCore);
            AddChild(_bossCore);
        }
        _bossCore.Visible = true;
        NVector2 core = boss.Pos + new NVector2(0f, -40f);
        if (!LightVisibility.Reaches(_sim.Level, boss.Pos, core, 50f, true)) core = boss.Pos;
        _bossCore.Position = GameMath.ToGodot(core);
        _bossCore.Color = boss.Boss switch
        {
            BossKind.RotKing => new Color(.65f, .85f, .55f),
            BossKind.AshGolem => new Color(1f, .58f, .25f),
            _ => new Color(1f, .84f, .57f),
        };
        _bossCore.Energy = 1.65f;
        _bossCore.TextureScale = 180f / 128f;
        _bossCore.ShadowEnabled = _shadows;
        // Тот же источник участвует в пробе; сквозь стену он не будит врагов.
        _field.Add(core, 180f, 1f, blocksAtPillar: true);
    }

    /// <summary>
 /// Маяки: кристалл у мага, костёр у стрелка.
    ///
/// Поведение у них одно, различаются вид и характер горения, поэтому
    /// здесь только цвет и мерцание.
    /// </summary>
    private void SyncBeacons(float t)
    {
PlayerClass cls = _sim.Player.Class;
     Color color = CharacterClasses.BeaconColor(cls);
 float flickerAmp = CharacterClasses.BeaconFlicker(cls);

        int used = 0;
        foreach (Crystal c in _sim.Crystals)
  {
  if (!c.GivingLight) continue;
         if (used >= _beacons.Count) break;

            // Заряжающийся маяк светит слабее горящего и разгорается по
      // мере зарядки: видно, сколько ещё стоять на месте.
            float charge = c.Activated ? 1f : GameMath.Clamp01(c.ChargeRatio) * 0.5f;
   float grow = 0.65f + charge * 0.35f;

            // Костёр дышит, кристалл горит ровно. Разница видна глазом
  // и не стоит ни одной строки логики.
            float wob = 1f
                + flickerAmp * MathF.Sin(t * 7.3f + c.Wave)
      + flickerAmp * 0.6f * MathF.Sin(t * 13.1f + c.Wave);

PointLight2D light = _beacons[used++];
            light.Visible = true;
            light.Color = color;
            // Источник ставится в центр пламени, а не в основание.
            // Спрайт рисуется низом на Pos.Y+5, так что при высоте 36
            // (кристалл) или 26 (костёр) сам огонь находился на 15-31
            // пиксель выше источника: пятно света уезжало из-под
    // маяка, и тот стоял в тёмном пятне.
   light.Position = GameMath.ToGodot(c.Pos);
 light.Energy = BeaconEnergy * wob * charge;
    light.TextureScale = BeaconScale * grow * wob;
      // Тени переключаются настройкой, а не жёстко: строка ниже
            // затирала флаг --no-shadow на следующем же кадре.
            light.ShadowEnabled = _shadows;

   // Костёр держит колонну.
  _field.Add(c.Pos, BeaconRadius * grow, charge, blocksAtPillar: true);
        }

        for (int i = used; i < _beacons.Count; i++)
        {
   _beacons[i].Visible = false;
}
    }

    /// <summary>
    /// Свет портала на следующий уровень.
    ///
    /// Светит только открытый портал: закрытый - метка на полу, её и
    /// так видно в свете игрока, а постоянный источник в темноте сделал
    /// бы дальнюю комнату ещё одним маяком и обесценил зачистку этажа.
    ///
    /// Пульс не ровный: так проход читается как живой, а не как
    /// выключенная лампа, и по силе света видно, что путь открыт.
    /// </summary>
    private void SyncPortal(float t)
    {
        if (_portal is null) return;

        Level level = _sim.Level;

        if (!level.ExitOpen)
        {
            _portal.Visible = false;
            return;
        }

        float pulse = 1f + 0.14f * MathF.Sin(t * 4.1f) + 0.06f * MathF.Sin(t * 9.3f);

        _portal.Visible = true;
        _portal.Color = Palette.ExitOpen;
        _portal.Position = GameMath.ToGodot(level.ExitPos);
        _portal.Energy = PortalEnergy * pulse;
        _portal.TextureScale = PortalScale * pulse;
        // Тени переключаются настройкой, как у маяков: строка в
        // SetShadows иначе затиралась бы здесь на следующем же кадре.
        _portal.ShadowEnabled = _shadows;

        // Логика видит тот же свет, что и глаз: иначе враг у открытого
        // портала спал бы на освещённом полу.
        _field.Add(level.ExitPos, PortalRadius * pulse, PortalField, blocksAtPillar: true);
    }

    /// <summary>
    /// Энергия света открытого портала.
    ///
    /// Намеренно меньше, чем у маяка (2.6): свет портала - фон для
    /// самого портала, а не комната, которую надо залить. На большой
    /// энергии голубой цвет выжигался в белый, и портал переставал
    /// отличаться от вспышек боя.
    /// </summary>
    private const float PortalEnergy = 1.3f;

    /// <summary>Радиус пятна портала в мировых пикселях: полтора-два тайла.</summary>
    private const float PortalRadius = 150f;

    /// <summary>Масштаб текстуры света. Текстура построена на 256 пикселях, радиус = 128 * масштаб.</summary>
    private const float PortalScale = 1.2f;

    /// <summary>Сила портала в пробе освещённости, 0..1.</summary>
    private const float PortalField = 0.9f;

    /// <summary>
    /// Следы от стрел как источники света.
    ///
    /// Свет даёт только световая руна: остальные следы не должны
    /// превращать каждый свой горящий след на уровне в фонарь.
    /// </summary>
    private void SyncMarks()
    {
        _markLights.Clear();
        _sim.Player.Marks.CollectLights(_markLights);

        int used = 0;
        foreach ((NVector2 pos, float radius, Color color, float intensity) in _markLights)
  {
  if (used >= _marks.Count) break;

   PointLight2D light = _marks[used++];
            light.Visible = true;
            light.Color = color;
            light.Position = GameMath.ToGodot(pos);
     light.Energy = intensity * MarkEnergy;
            // TextureScale умножает размер текстуры (256 пикселей), а радиус пятна
            // равен половине от неё. Значит для радиуса R нужен масштаб R/128.
            light.TextureScale = radius / 128f;

            _field.Add(pos, radius, intensity);
    }

        for (int i = used; i < _marks.Count; i++)
        {
_marks[i].Visible = false;
   }
    }

    /// <summary>
    /// Ореол вокруг игрока.
    ///
    /// Это самый яркий постоянный источник в пещере: игрок должен видеть
    /// своё окружение всегда, иначе в темноте нечем целиться. Энергия
 /// больше единицы намеренно - при 1.0 ореол едва отличался от фона.
    /// </summary>
private void SyncPlayerGlow()
    {
 PlayerLogic p = _sim.Player;
        if (p is null) return;

        PlayerClass cls = p.Class;

     // У Самурая своего света нет вовсе: класс слепой и в темноте
        // видит только стены, а врагов - лишь по эху. Ореол не
        // гасится в ноль, а узел выключается целиком: источник света
  // нулевой энергии всё равно остаётся в сцене и светит пятном.
    if (CharacterClasses.AuraRadius(cls) <= 0f)
     {
  if (_glow is not null) _glow.Visible = false;
         _field.Clear();
            return;
        }

        if (_glow is not null) _glow.Visible = true;

        // Точка света совпадает с узлом факела в PlayerActor, иначе ореол
  // и тело разъедутся: одно рисуется в узле, другое считается в логике.
        // Пламя — декорация над полом. Источник теней остаётся в свободной
        // позиции тела и совпадает с логической пробой, даже возле стены.
        NVector2 hand = p.Pos;

        float amp = CharacterClasses.AuraFlicker(cls);
        float wob = 1f
            + amp * MathF.Sin(p.AnimTime * 9f) * 0.6f
            + amp * MathF.Sin(p.AnimTime * 14.7f + 1.3f) * 0.4f;

if (_glow is null)
        {
 _glow = new PointLight2D
            {
         Name = "PlayerGlow",
    Texture = LightTexture.Create(),
           // Флаг теней применяется сразу: узел создаётся лениво, уже
      // после Setup, и раньше он оставался с тенями даже при
        // --no-shadow. По умолчанию тени у ореола выключены.
 ShadowEnabled = _shadows && _glowShadows,
        BlendMode = Light2D.BlendModeEnum.Add,
        };
      ApplySoftShadows(_glow);
    AddChild(_glow);
        }

        _glow.Color = CharacterClasses.AuraColor(cls);
        _glow.Position = GameMath.ToGodot(hand);
        _glow.Energy = GlowEnergy * wob;
        _glow.TextureScale = GlowScale * wob;

    _field.Add(p.Pos, GlowRadius, 1f);
    }

/// <summary>
    /// Энергия ореола игрока.
    ///
    /// Держится высокой, хотя пятно стало маленьким: площадь упала
    /// вчетверо, и при прежней энергии ореол потускнел бы вместе с ней.
    /// Маленькое яркое пятно в руке читается как огонь, большое тусклое -
    /// как рассеянный туман.
  /// </summary>
    private const float GlowEnergy = 1.35f;

    /// <summary>
    /// Радиус ореола в мировых пикселях: полтора тайла.
    ///
    /// Уменьшен вдвое от 190. Прежний ореол покрывал почти всю комнату
    /// и съедал её очертания: игрок видел не свою комнату с факелом в
    /// руке, а равномерно освещённое помещение.
 /// </summary>
    private const float GlowRadius = 95f;

    /// <summary>Масштаб ореола. Текстура света построена на 256 пикселях.</summary>
    private const float GlowScale = 0.75f;

/// <summary>
    /// Энергия маяка. Это главный свет на уровне: зажжённая комната
    /// должна стать полностью видимой, иначе награда за маяк не читается.
    /// </summary>
  private const float BeaconEnergy = 1.15f;

    /// <summary>
    /// Радиус маяка: больше ореола игрока, но намеренно не намного.
    ///
    /// При радиусе в 210 мировых пикселей маяк заливал полкомнаты и
    /// подсвечивал соседние через стену. Свет должен открывать ту
    /// комнату, где стоит маяк, а не весь уровень.
    /// </summary>
    private const float BeaconRadius = 165f;

    /// <summary>Масштаб маяка. Текстура света построена на 256 пикселях.</summary>
    private const float BeaconScale = 1.3f;

/// <summary>
    /// На сколько поднимается источник света над точкой маяка.
    ///
    /// Точка маяка - это его основание. Пламя нарисовано выше: у
    /// кристалла спрайт 31x36, у костра 25x26, и оба стоят низом
    /// на Pos.Y+5. Средняя высота пламени - около 25 пикселей, и на
    /// эту величину и поднят источник, чтобы пятно приходилось на
    /// огонь, а не в пол под ним.
 ///
  /// Заодно это убирает тень через всю комнату. Источник в плоскости
 /// пола затеняет всё, что стоит рядом: колонна в двух тайлах от
    /// костра давала чёрный луч через полкомнаты, хотя комната с
    /// маяком должна быть освещена целиком. Поднятый источник
    /// отбрасывает тень коротко, под самой колонной.
    /// </summary>

/// <summary>Энергия следа. Слабее ореола, иначе тёмная пещера светлеет.</summary>
    private const float MarkEnergy = 1.1f;

/// <summary>
    /// Подсказка рядом с маяком: какую клавишу держать.
    ///
    /// Раньше подсказка не существовала нигде, кроме текста в документе:
    /// игрок подходил к кристаллу и не понимал, что с ним делать. Стена
    /// тьмы вокруг маяка тёмная, поэтому подсказка рисуется поверх
    /// всего и не зависит от освещённости.
    /// </summary>
public void DrawBeaconHints(Node2D canvas)
    {
      if (_sim is null) return;

      PlayerLogic p = _sim.Player;
        if (p is null || !p.Alive || _sim.State != GameState.Playing) return;

        // У Самурая маяков нет, поэтому подсказка «УДЕРЖИВАЙ F» ему
    // ничего не сообщала бы: зажигать нечего. Раньше она
  // появлялась рядом с кристаллом, оставшимся от прежнего класса.
        if (p.Class == PlayerClass.Samurai) return;

        // Подсказка одна: ближайший маяк в пределах досягаемости.
        Crystal? near = null;
        float best = Crystal.Reach * 2.6f;
        foreach (Crystal c in _sim.Crystals)
        {
            if (c.Activated) continue;
            float d = NVector2.Distance(c.Pos, p.Pos);
            if (d >= best) continue;
            best = d;
            near = c;
        }

        if (near is null) return;

        // Подсказка тем ярче, чем ближе игрок. Формула вычитает
        // расстояние из единицы, а не наоборот: иначе она гасла бы
        // именно тогда, когда нужнее всего, и вспыхивала издалека.
        float a = 1f - GameMath.Clamp01((best - 30f) / 80f);
        if (a <= 0.01f) return;

        Color hint = CharacterClasses.BeaconColor(p.Class);
        string beacon = CharacterClasses.BeaconName(p.Class);

        // Полоса прогресса зарядки рисуется только когда игрок уже держит
        // клавишу: до этого хватает подсказки.
        if (_sim.Charging is Crystal charging)
        {
canvas.DrawArc(GameMath.ToGodot(charging.Pos), 15f, 0f, Mathf.Tau, 28,
            GameMath.Fade(Palette.Panel, a * 0.7f), 3f, true);

            float k = charging.ChargeRatio;
            canvas.DrawArc(GameMath.ToGodot(charging.Pos), 15f, -Mathf.Pi * 0.5f,
                -Mathf.Pi * 0.5f + Mathf.Tau * k, 28, GameMath.Fade(hint, a), 3f, true);
        }

// Подсказка стоит выше маяка, а не поверх него: на позиции самого
  // кристалла текст ложился на спрайт игрока и на сам маяк.
        GVector2 at = GameMath.ToGodot(near.Pos) + new GVector2(0f, -34f);
        // Подсказка остаётся читаемой у края карты даже под крупным HUD.
        Transform2D transform = canvas.GetGlobalTransformWithCanvas();
        GVector2 screen = transform * at;
        float zoom = transform.X.Length();
        Font font = ThemeDB.FallbackFont;
        float halfWidth = MathF.Max(font.GetStringSize("УДЕРЖИВАЙ F", fontSize: 10).X,
            font.GetStringSize(beacon, fontSize: 10).X) * zoom * 0.5f;
        Rect2 textRect = new(screen - new GVector2(halfWidth, 12f * zoom),
            new GVector2(halfWidth * 2f, 27f * zoom));
        if (HintAvoidance.Intersects(textRect))
        {
            screen.Y = HintAvoidance.End.Y + 14f * zoom;
            at = transform.AffineInverse() * screen;
        }
        CenteredOnCanvas(canvas, at, "УДЕРЖИВАЙ F", 10, GameMath.Fade(Palette.Paper, a));
        CenteredOnCanvas(canvas, at + new GVector2(0f, 13f), beacon, 9,
          GameMath.Fade(hint, a));
    }

    private Font Font => ThemeDB.FallbackFont;

    /// <summary>
    /// Текст по центру точки.
    ///
    /// Ширина считается заранее: иначе подпись «УДЕРЖИВАЙ F» начиналась
 /// в точке маяка и уезжала вправо, наезжая на игрока.
    /// </summary>
    private static void CenteredOnCanvas(Node2D canvas, GVector2 center, string text,
 int size, Color color)
    {
        Font font = ThemeDB.FallbackFont;
    float w = font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        canvas.DrawString(font, center - new GVector2(w * 0.5f, 0f), text,
            HorizontalAlignment.Left, -1, size, color);
    }

/// <summary>Отключить тени у источников. Диагностический флаг --no-shadow.</summary>
    public void SetShadows(bool on)
{
        _shadows = on;

   if (_glow is not null) _glow.ShadowEnabled = on && _glowShadows;

        foreach (PointLight2D b in _beacons) b.ShadowEnabled = on;

        if (_portal is not null) _portal.ShadowEnabled = on;

        // Следы от стрел тоже. Раньше они оставались светящимися даже
        // при выключенных тенях, и след на полу в соседней комнате
        // светился сквозь стену.
        foreach (PointLight2D m in _marks) m.ShadowEnabled = on;
    }

/// <summary>Тени у источников. Читается при ленивом создании ореола.</summary>
    private bool _shadows = true;

    /// <summary>
    /// Тени у ореола игрока по отдельности от маяков.
    ///
    /// Нужно, чтобы отличить тень игрока от тени маяка: обе тёмные, но
    /// падают в разные стороны, и по кадру не видно, чья это тень.
    /// </summary>
    public void SetGlowShadow(bool on)
    {
        _glowShadows = on;

        // Узел ореола создаётся лениво, уже после Setup. Поэтому флаг
        // запоминается в поле, а не только выставляется на узел: раньше
        // команда приходила в пустоту, тени оставались, и отключить их
        // было нечем.
        if (_glow is not null) _glow.ShadowEnabled = on;
    }

/// <summary>
    /// Тень ореола игрока.
    ///
    /// Раньше выключалась: ореол считали «свечением, а не прожектором»,
/// и маленький источник в руке отбрасывал от колонн длинные чёрные лучи
/// через всю комнату. Это было верно для круглого пятна, но не для
    /// пещеры: игрок уходил за угол, свет шёл с ним и освещал то, что
    /// за стеной. Теперь ореол отбрасывает тень, как и всё остальное.
    ///
    /// Смягчить можно флагом --glow-shadow в другую сторону: он
    /// выключает именно эту тень и оставляет маяки.
    /// </summary>
    private bool _glowShadows = true;

    /// <summary>
 /// Мягкие тени для источника света.
 ///
    /// По умолчанию Godot фильтрует тени одним проходом, и край тени
    /// получается резким, как обрезок ножницами: на пещерных стенах это
    /// читалось не как тень, а как чёрная полоса поверх пола.
 ///
 /// Здесь берётся самый широкий фильтр из трёх доступных и добавляется
    /// размытие по краю. Цена - несколько выборок текстуры теней на
    /// источник, но источников в кадре единицы, а не сотни.
 /// </summary>
private static void ApplySoftShadows(Light2D light)
    {
        light.ShadowFilter = Light2D.ShadowFilterEnum.Pcf13;

// Сглаживание края тени. Движок даёт только три фильтра, и PCF13 -
     // самый широкий из них, поэтому мягкость задаётся здесь.
      //
        // Важно: в Godot 4.6 это значение НЕ только смягчает край, оно
      // ещё и подрезает сам свет. Свет считается по карте теней, у
        // которой конечная область, и чем дальше разлетаются выборки
    // PCF, тем ближе к краю они вылетают из этой области и тем раньше
  // свет обрывается. Замер на проходе шириной в клетку, по числу
        // освещённых пикселей:
      //
        //     0 -> 42965        2 -> 41946  (-2,4%)
   //     1 -> 42078        4 -> 40942  (-4,7%)
      //     8 -> 39534  (-8,0%)     24 -> 35143 (-18%)
        //   120 -> 30724  (-28,5%)
        //
        // Значение 24 стояло здесь по ошибке: его подобрали на глаз по
   // мягкости края, не заметив, что свет от этого теряет пятую
  // часть, а на больших значениях обрезается по прямому углу. Отсюда
        // были и жалобы: свет в проходе не идёт по проходу, а остаётся
        // квадратом вокруг игрока.
        //
        // Два - точка, где край уже мягкий, а потеря света в пределах
   // шумов. Дальше идти некуда: либо резать свет, либо делать углы
        // снова острыми.
        light.ShadowFilterSmooth = 2.0f;
    }

/// <summary>
    /// Маски окклюдеров, разделяющие источники по тому, какие преграды
    /// их задевают.
    ///
    /// Работает через ShadowItemCullMask источника: окклюдер влияет на
 /// свет, если маски пересекаются. Стены стоят в <see cref="Walls"/> и
    /// видны всем, колонны - в <see cref="Pillars"/> и видны только
 /// кострам. Факел и следы остаются на <see cref="Walls"/>.
 /// </summary>
    public static class LightMasks
    {
   public const int Walls = 1;
        public const int Pillars = 2;
        public const int Beacons = Walls | Pillars;
    }

    /// <summary>
  /// Освещённость точки по списку источников.
    ///
    /// Отдельный маленький класс, а не поле в узле: логика спрашивает
    /// пробу через статический делегат и не должна знать про узлы Godot.
    /// </summary>
    private sealed class LightField
    {
private struct Source
        {
            public NVector2 Pos;
        public float Radius;
    public float Strength;

      /// <summary>
            /// Держит ли этот источник колонну.
            ///
    /// Костёр - большой огонь на полу, и колонна от него отбрасывает
/// тень. Факел в руке и след от стрелы - нет: от тонкого источника
   /// тень колонны читалась как чёрный прямоугольник через полкомнаты.
/// Разделено масками движка (см. World.BuildOccluders), и здесь
            /// то же самое для правил видимости, чтобы глаз и логика не
 /// разошлись.
            /// </summary>
            public bool BlocksAtPillar;
        }

    private readonly List<Source> _sources = new();

        /// <summary>Забыть все источники.</summary>
        public void Clear() => _sources.Clear();

/// <summary>
    /// Считает освещённость точки, 0..1.
    ///
    /// Затухание и радиус считает <see cref="LightVisibility"/>, тем же
    /// правилом, что идёт в пробу. Источник, между которым и точкой
    /// стоит стена, не считается вовсе: раньше он считался по
    /// расстоянию, и враг в соседней комнате просыпался от маяка за
    /// стеной.
    /// </summary>
        public float At(NVector2 pos)
    {
      float sum = 0f;
        if (Level is null) return 0f;
foreach (Source s in _sources)
       {
            if (!LightVisibility.Reaches(Level, s.Pos, pos, s.Radius, s.BlocksAtPillar)) continue;

   sum += s.Strength * LightVisibility.Falloff(
              NVector2.Distance(s.Pos, pos), s.Radius);
          }

            return Math.Min(1f, sum);
        }

  /// <summary>Уровень, по которому ищутся стены. Задаётся один раз.</summary>
        public Level? Level;

        public void Begin() => _sources.Clear();

public void Add(NVector2 pos, float radius, float strength, bool blocksAtPillar = false)
        {
if (radius <= 0f || strength <= 0f) return;
            _sources.Add(new Source { Pos = pos, Radius = radius, Strength = strength, BlocksAtPillar = blocksAtPillar });
  }
    }
}
