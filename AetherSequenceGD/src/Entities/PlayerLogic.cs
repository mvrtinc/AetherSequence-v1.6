using System.Numerics;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Simulation;
using AetherSequence.Audio;
using AetherSequence.Core;
using AetherSequence.World;
using Color = Godot.Color;

// Nullable включается точечно: проект перенесён дословно и отключил его
// ради старого шума. Но крюки боя здесь действительно необязательные -
// World их пока не заполняет, - и без проверки компилятора легко решить,
// что они всегда есть.
//
// Предупреждение CS0649 отключено не здесь, а внутри класса Hooks:
// заполняются снаружи только его поля, и локальная директива не
// замалчивает настоящие неинициализированные поля в самой логике.
#nullable enable

namespace AetherSequence.Entities;

/// <summary>
/// Скорость разгона: за сколько секунд скорость выходит на максимум.
/// В старой версии это была константа внутри Player.Update, здесь она
/// стала полем, потому что на неё ссылаются и портрет персонажа в
/// интерфейсе, и проверки баланса.
/// </summary>
internal static class MoveTuning
{
    public const float Accel = 1500f;
  public const float DragMoving = 9f;
    public const float DragIdle = 13f;
    public const float MaxSpeed = 132f;
    public const float DashSpeed = 330f;
    public const float DashTime = 0.18f;
    public const float DashInvuln = 0.26f;
    public const float HitInvuln = 0.85f;
    public const float Knockback = 130f;
    public const float WalkSpeed = 11f;
}

/// <summary>
/// Игрок: движение, рывок, здоровье, мана.
///
/// Это чистая логика без Godot-узлов. Всё, что видно глазом, живёт
/// в <c>PlayerActor</c>, а всё, что можно посчитать, - здесь. Так
/// перемещение и урон проверяются headless-тестами, а узел движка
/// остаётся тонким.
///
/// В сравнении со старой версией здесь нет боя: заклинания, стрелы и
/// эффекты портируются отдельно и подключаются через слоты обратной
/// связи <see cref="Hooks"/>, чтобы перемещение можно было проверять
/// без них.
/// </summary>
internal sealed class PlayerLogic
{
    public Vector2 Pos;
    public Vector2 Vel;
    public float Radius = 5f;

    public float Hp = 120f;
    public float MaxHp = 120f;
    public float Mana = 100f;
    public float MaxMana = 100f;
    public float ManaRegen = 16f;
    public float ManaRegenDelay = 0.25f;

    public float DamageMul = 1f;
    public float XpMul = 1f;
    public float CostMul = 1f;
    public float DamageTakenMul = 1f;
    public float CritChance = 0.05f;
    public float Lifesteal;
  public float FusionDamageMul = 1f;
public float BurnAura;

    /// <summary>
    /// Накопитель времени для ауры горения.
 ///
    /// Раньше жил в GameLogic, откуда тик приходилось бы вызывать
    /// через игрока. Аура - свойство игрока, поэтому и таймер его.
    /// </summary>
    private float AuraTick;

    public float BurnAuraRadius = 34f;
    public float ManaOnKill = 1.2f;
    public float ManaOnDash = 3f;
    public int ExtraBolts;
    public float SpellCooldownMul = 1f;

    public float Flow;
    public float DashCooldown = 0.52f;
    public float DashTimer;
    public float DashCooldownTimer;
    public float DashCost = 4f;
    public float StarvationCd;
    public bool Dashing;
    public Vector2 DashDir;

    public int Level = 1;
    public float Xp;
    public float XpToNext = 14f;

    public float Invuln;
    public float HitFlash;
    public float CastFlash;
    public float DeathTimer;
    public float AimAngle;
    public float MoveAngle;
    public bool Alive = true;

    /// <summary>Замедление от «проклятия» Гнилого Короля.</summary>
    public float SlowFactor = 1f;
    public float SlowTimer;

    public float AnimTime;
    public float WalkPhase;
    public float TrailTimer;
    public float ElementTintTimer;
    public Element LastElement;
    public Color ElementTint = Godot.Colors.White;

/// <summary>Класс персонажа. Меняет вид, свет и числа, но не набор приёмов.</summary>
    public PlayerClass Class = PlayerClass.Mage;

    /// <summary>
 /// Боевой класс Самурая. Заполняется только для этого класса.
    ///
    /// Отдельное поле, а не набор флагов внутри игрока: у класса своя
 /// машина состояний, своё перемещение на рывке и свои таймеры, и всё
    /// это не имеет отношения к ходьбе, луку и рунам. Держится здесь по
    /// той же причине, что буфер рун и система следов.
    /// </summary>
    public readonly Samurai.SamuraiLogic Samurai = new();

    /// <summary>
    /// Забег сменился: у Самурая сбрасывается вся незавершённая механика.
    ///
    /// Вызывается из слоя узлов при спуске на новую глубину. Рывок
    /// через границу этажа и волна эха относятся к старому уровню.
    /// </summary>
    public void OnLevelChanged()
    {
        Samurai.OnLevelChanged();
    }

    /// <summary>
    /// Шесть рун по порядку <see cref="Runes.Order"/>. Маг открывает
    /// Землю и Свет по прогрессу, стрелку они доступны сразу.
    /// </summary>
    public readonly bool[] RuneUnlocked = { true, true, true, false, true, false };

    public int SelectedRune;

    /// <summary>
    /// Буфер рун мага: превращает нажатия стихий в заклинания.
    ///
    /// Пока опционален - World его ещё не создаёт, потому что боя нет.
    /// Обнуляется на спавне нового уровня, иначе в буфере осталась бы
    /// прошлая комбинация и игрок получил бы заклинание бесплатно.
    /// </summary>
    public SpellBuffer? Buffer;

    // --- Эфирный колчан (только стрелок).

/// <summary>
    /// Три экипированных приёма, индексы в <see cref="TechniqueSet"/>.
    ///
    /// Массив изменяемый, а не readonly: экран экипировки меняет состав
    /// колчана. Раньше поле было неизменяемым, и колчан был навсегда
 /// зашит на ПРОБОЙ, ЗАЛП и БЫСТРЫЙ.
    /// </summary>
    public readonly int[] Quiver = { 1, 3, 0 };

    /// <summary>
    /// Поставить приём в ячейку.
    ///
    /// Через метод, а не прямой записью в массив: при смене приёма
/// надо сбросить память ячейки, иначе она продолжит помнить руну
    /// от прошлого приёма и показывать в интерфейсе чужую.
    /// </summary>
    public void SetQuiverSlot(int slot, int technique)
    {
        if (slot < 0 || slot >= Quiver.Length) return;
        if (technique < 0 || technique >= TechniqueSet.Count) return;

        if (Quiver[slot] == technique) return;

        Quiver[slot] = technique;
        QuiverMemory[slot] = Element.Fire;
        QuiverMemoryLevel[slot] = 0;

        // Активной делается та ячейка, которую поменяли: иначе игрок
        // выбрал приём и продолжил стрелять старым.
        QuiverSlot = slot;
    }

    /// <summary>Активная ячейка колчана: 0, 1 или 2.</summary>
    public int QuiverSlot;

    /// <summary>
    /// Руна, последняя использованная в каждой ячейке. Это «память колчана»
    /// из спецификации: видно, чем стреляли, и можно понять, какая стрела
    /// заложит фьюзию следующей.
    /// </summary>
    public readonly Element[] QuiverMemory = { Element.Fire, Element.Fire, Element.Fire };

    /// <summary>Уровень последней руны в каждой ячейке, 0-3.</summary>
    public readonly int[] QuiverMemoryLevel = { 0, 0, 0 };

    /// <summary>
    /// Следы на земле. У каждого игрока своя система, чтобы в дуэли следы
    /// одного стрелка не подсвечивались другому и не попадали в сетевой
    /// снимок по два раза.
    /// </summary>
    public readonly MarkSystem Marks = new();

    /// <summary>
    /// Зоны на земле: ловушки и поля приёмов «ЛОВУШКА» и «РАЗЛОМ».
    ///
    /// Отдельная система от следов, потому что у зон есть владелец и ловушка
    /// не должна срабатывать на том, кто её поставил. Следы такого свойства
    /// не имеют и одинаково вредны всем.
    /// </summary>
    public readonly ArrowZoneSystem Zones = new();

    /// <summary>
    /// Все шесть рун открыты стрелку сразу.
    ///
    /// У мага Земля и Свет открываются прогрессией, потому что маг получает
    /// руны как награду. Стрелок берёт руну кнопкой, поэтому прятать её за
    /// прогрессом значило бы просто отнять у него приём.
    /// </summary>
    public readonly bool[] BowRuneUnlocked = { true, true, true, true, true, true };

    /// <summary>Буфер рун стрелка: сколько раз подряд нажата одна руна.</summary>
    public Element PendingRune;

    public int PendingRuneCount;

    /// <summary>Стихия последнего выстрела - по ней считается фьюзия.</summary>
    public Element LastArrowElement;

    public float FusionLeft;

    /// <summary>Сколько попаданий подряд без промаха.</summary>
    public int HitStreak;

    /// <summary>
    /// Лучшая серия за забег.
    ///
    /// HitStreak живёт текущим значением и обнуляется при промахе или
    /// уроне - к концу забега он почти всегда нулевой. Для итогов нужна
    /// именно лучшая, поэтому максимум запоминается отдельно и назад
    /// не опускается.
    /// </summary>
    public int BestStreak;

    /// <summary>
    /// Серия попаданий: +1 к текущей и запоминание рекорда.
    ///
    /// Оба инкремента (попадание стрелы и фьюзия) идут через эту
    /// процедуру - иначе рекорд обновлялся бы в одном месте, а серия
    /// росла в другом, и лучшая серия отставала бы от настоящей.
    /// </summary>
    public void StreakHit()
    {
        HitStreak++;
        if (HitStreak > BestStreak) BestStreak = HitStreak;
    }

    /// <summary>
    /// Сколько выстрелов сделано каждой техникой, по индексу колчана.
    ///
    /// Нужно для строки «ЛУЧШАЯ ТЕХНИКА» в итогах: лучшая - это та,
    /// которой игрок стрелял чаще всего, а не та, что сейчас в руке.
    /// Словарь, а не массив: техник в колчане три-четыре, и пустые
    /// ячейки таблицы из 18 приёмов не нужны никому.
    /// </summary>
    public readonly Dictionary<int, int> TechniqueShots = new();

    // --- Ресурсы стрелка. Мана у стрелка не тратится, но остаётся в HUD
    // заглушкой, чтобы компоновка не прыгала при смене класса.

    /// <summary>Натяжение лука, 0..100.</summary>
    public float Tension = 100f;

    /// <summary>Фокус стрелка, 0..100.</summary>
    public float Focus;
    public float BowShotCooldown;

    /// <summary>Зарядка лука: сколько секунд ЛКМ удерживается.</summary>
    public float BowHeld;

    /// <summary>Состояние натяжения: покой, натягивает, полный, авто-стрельба.</summary>
    public BowState Bow = BowState.Idle;

    /// <summary>Таймер авто-стрельбы.</summary>
    public float BowAutoTimer;

    /// <summary>
    /// Авто-стрельба включена ли вообще.
    ///
    /// Раньше авто-стрельба была всегда: лук, натянутый до конца, сам
    /// начинал пускать стрелы. Настройка даёт выключить её - иначе
 /// таймер, на который наводишься, нельзя удержать.
    /// </summary>
    public bool AutoFireEnabled = true;

    /// <summary>
    /// Пауза между авто-выстрелами.
    ///
 /// В старой версии была настройкой, здесь стояла константа. Меньше
    /// нуля ставить нельзя: при нуле лук стрелял бы каждый кадр и
    /// съедал всю ману.
    /// </summary>
    public float AutoFireInterval = ArcherCombat.AutoInterval;

    /// <summary>Полное натяжение достигнуто, ждём авто-стрельбы.</summary>
    public float FullHold;

    /// <summary>Тик замедления от проклятия и полосы натяжения: только стрелок.</summary>
    public float TensionRegenWait;

    // --- Карты стрелка. Все поля влияют на Resolve, ShootArrow или UpdateBow,
    // поэтому баланс стрелка правится только здесь.

    /// <summary>Потолок натяжения выше базовых 100.</summary>
    public float TensionMaxBonus;

    /// <summary>Множитель цены натяжения от карт и эффектов.</summary>
    public float TensionCostMul = 1f;

    /// <summary>Урон множится на этот коэффициент при идеальной стрельбе.</summary>
    public float ArrowDamageMul = 1f;

    /// <summary>Попадания стрел дают фокус сверх базового.</summary>
    public float FocusGainMul = 1f;
    public float FocusRegen;
    public float SamuraiBreathMul = 1f;
    public float SamuraiWidthMul = 1f;
    public float SamuraiEchoMul = 1f;
    public float SamuraiChainMul = 1f;

    /// <summary>Добавка к урону быстрого тапа: короткий выстрел обычно слабый.</summary>
    public float TapDamageBonus;

    /// <summary>Сколько ещё целей пробивает стрела.</summary>
    public int ArrowPierceAdd;

    /// <summary>Множитель времени жизни стрелы, а значит и её дальности.</summary>
    public float ArrowRangeMul = 1f;

    /// <summary>Добавка к бонусу урона за дальность.</summary>
    public float RangeBonusAdd;

    /// <summary>Сколько ещё целей перескакивает цепной приём.</summary>
    public int ChainAdd;

    /// <summary>Сила и долговечность следов от рун.</summary>
    public float MarkPowerMul = 1f;

    /// <summary>Идеальный выстрел всегда критует.</summary>
    public bool PerfectCritAlways;

    // --- Карты-модификаторы техник (ECHOES).

    /// <summary>
    /// «Раскалённый пробой»: ПРОБОЙ калит огненную дорожку на своём пути.
    ///
    /// Флаг относится к технике, а не к классу: карта меняет один
    /// конкретный приём колчана, а не весь урон стрелка.
    /// </summary>
    public bool PierceFireTrail;

    /// <summary>«Щедрый залп»: сколько лишних стрел получает ЗАЛП.</summary>
    public int VolleyCountAdd;

    /// <summary>
    /// «Щедрый залп»: во сколько раз дороже натяжение ЗАЛПА.
    ///
    /// Цена множится только по индексу приёма, поэтому у остальных
    /// техник множитель остаётся равен единице и не проверяется.
    /// </summary>
    public float VolleyCostMul = 1f;

    /// <summary>«Добивание»: БЫСТРЫЙ бьёт цели ниже 35% здоровья сильнее.</summary>
    public bool QuickFinish;

    /// <summary>Множитель расхода фокуса. Ноль - фокус не тратится вовсе.</summary>
    public float FocusCostMul = 1f;

    /// <summary>Потолок натяжения с учётом карт.</summary>
    public float TensionMax => ArcherCombat.TensionMax + TensionMaxBonus;

    /// <summary>
    /// Бонус к шансу крита: базовый класс плюс накопленный фокус.
    ///
    /// Считается здесь, а не в CombatUtil, потому что это единственное
    /// место, где известны и класс, и фокус.
    /// </summary>
    public float TotalCritChance => CritChance + ArcherCombat.FocusCritAdd(Focus);

    /// <summary>
    /// Переключить активную руну на соседнюю открытую.
    ///
    /// Цикл пропускает закрытые руны: у мага их две, и зацикливание
    /// только по открытым не даёт выбрать несуществующую.
    /// </summary>
    public void CycleRune(int direction)
    {
        for (int i = 0; i < 6; i++)
        {
            SelectedRune = (SelectedRune + direction + 6) % 6;
            if (RuneUnlocked[SelectedRune]) return;
        }
    }

    public void SelectRune(int slot)
    {
        if (slot >= 0 && slot < 6 && RuneUnlocked[slot]) SelectedRune = slot;
    }

    /// <summary>Сколько рун открыто у этого игрока.</summary>
    public int UnlockedCount
    {
        get
        {
            int n = 0;
            foreach (bool b in RuneUnlocked)
            {
                if (b) n++;
            }

            return n;
        }
    }

    /// <summary>
    /// Задать класс: числа класса плюс состояние лука.
    ///
    /// Маг не тратит натяжение, но ресурсы всё равно заполняются: HUD
    /// показывает оба, и без заполнения они скакали бы при смене класса.
    /// </summary>
public void ApplyClass()
    {
        MaxHp = CharacterClasses.MaxHp(Class);
        DashCooldown = CharacterClasses.DashCooldown(Class);
CritChance = CharacterClasses.CritChance(Class);
   ManaRegen = CharacterClasses.ManaRegen(Class);
        Hp = MaxHp;

     // Решимость Самурая начинается с нуля при каждой смене класса:
        // иначе переключение туда-обратно в меню оставляло бы полное
      // ультимейта наготове.
     if (Class == PlayerClass.Samurai) Samurai.Reset();

        Tension = TensionMax;
   Focus = 0f;
      Bow = BowState.Idle;
     BowHeld = 0f;
        FullHold = 0f;
        BowShotCooldown = 0f;

        // Следы и зоны живут между забегами, если их не почистить: иначе
        // возврат в меню и старт новой игры оставили бы на карте чужие пятна.
        Marks.Clear();
        Zones.Clear();
    }

    /// <summary>
    /// Шаг боевого класса Самурая: рывок, цепочка, Дыхание, ультимейт, эхо.
    ///
    /// Вызывается только для «самурая». У мага и стрелка этот путь не
    /// касается вообще - иначе их механика поехала бы вместе с нашей.
    /// Ввод флагами: узлы Godot не должны проникать в игровую логику.
    /// </summary>
  public void UpdateSamurai(GameLogic game, Samurai.SamuraiInput input, float dt)
        => Samurai.Update(game, input, dt);

    public float DamageMultiplier => DamageMul * (1f + Flow * 0.4f) * (1f + (Level - 1) * 0.05f);

    /// <summary>Опыт до следующего уровня. Читается из Level, а не хранится.</summary>
    public float XpToNextLevel => 14f + Level * 10f + Level * Level * 0.8f;

    public Element SelectedElement => Runes.Order[SelectedRune];

    /// <summary>
    /// Последнее заклинание — чтобы его можно было повторить.
    ///
    /// null до первого каста: повторять нечего, и повтор в пустоту
    /// молчал бы. Флаг слияния хранится рядом, потому что слияние
    /// стоит дороже и бьёт иначе: повторить обычный каст вместо
    /// слияния (или наоборот) было бы ложью для игрока.
 /// </summary>
    public SpellDef? LastCast { get; private set; }

    /// <summary>Был ли последний каст слиянием.</summary>
    public bool LastCastWasFusion { get; private set; }

    /// <summary>
    /// Запомнить каст. Вызывается после каждого удавшегося заклинания.
    ///
    /// Отдельная очистка на новый забег не нужна: <c>StartRun</c>
 /// собирает нового игрока целиком, и вместе с ним исчезает и
    /// память о касте. Свой сброс здесь означал бы лишний код и
    /// ещё одно место, где можно забыть его вызвать.
 /// </summary>
    public void RememberCast(SpellDef def, bool fusion)
    {
  LastCast = def;
  LastCastWasFusion = fusion;
    }

    /// <summary>
    /// Крюки для боя. В старой версии Update писал прямо в Game:
    /// Effects, Camera, AudioSystem, BreakCharge. Здесь этих классов
 /// нет, поэтому точки вызова объявлены как слоты, а World их
    /// заполняет. Пока слот пуст, вызов - no-op, и перемещение
    /// остаётся полностью рабочим.
    ///
    /// Делать это интерфейсом не стоило: реализов будет ровно одна
 /// (World), а интерфейс с девятью методами ради одной реализации -
   /// это лишний код, который придётся поддерживать.
 /// </summary>
    public sealed class Hooks
    {
    // Поля помечены CS0649: они заполняются извне, а компилятор не видит
        // подписчиков. Это ожидаемо для слотов обратной связи.
#pragma warning disable CS0649
        public Action<Vector2>? DashTrail;
        public Action<Vector2, float, bool>? Damaged;
        public Action<Vector2, float>? Healed;
        public Action<Vector2, float>? ManaGained;
        public Action<Vector2, Element>? DashFx;
        public Action? BreakCharge;
        public Action<Vector2>? Died;
    }

    public Hooks? Callbacks { get; set; }

    /// <summary>Поставить точку спавна и снять инерцию.</summary>
    public void Teleport(Vector2 spawn)
    {
        Pos = spawn;
   Vel = Vector2.Zero;
        Dashing = false;
        DashCooldownTimer = 0f;
        Invuln = MathF.Max(Invuln, 0.6f);
    }

    /// <summary>
    /// Основной шаг движения. <paramref name="wantDash"/> - рывок по
    /// нажатию, <paramref name="aimAngle"/> - угол прицела, он же
    /// направление рывка, если клавиши движения не нажаты.
    /// </summary>
public void Update(Level level, Vector2 move, float aimAngle, bool wantDash, float dt)
    {
 AnimTime += dt;
        Invuln = MathF.Max(0f, Invuln - dt);
HitFlash = MathF.Max(0f, HitFlash - dt * 5f);
        CastFlash = MathF.Max(0f, CastFlash - dt * 4f);
ElementTintTimer = MathF.Max(0f, ElementTintTimer - dt);
        DashCooldownTimer = MathF.Max(0f, DashCooldownTimer - dt);
    StarvationCd = MathF.Max(0f, StarvationCd - dt);

   AimAngle = aimAngle;

   // На рывке и внутри ультимейта скорость и позицию считает боевая
        // машина класса. Без этой проверки игрок получил бы две скорости
  // в одном шаге: свою и самурайскую, и летел вдвое дальше.
        bool external = Samurai.DrivesMovement;

        if (move.LengthSquared() > 0.01f)
        {
 MoveAngle = GameMath.AngleOf(move);
            WalkPhase += dt * MoveTuning.WalkSpeed;
      }
        else
        {
 WalkPhase = GameMath.Approach(WalkPhase, 0f, dt * 8f);
        }

        if (!external)
        {
     if (Dashing)
  {
     DashTimer -= dt;
    Vel = DashDir * MoveTuning.DashSpeed;
   TrailTimer -= dt;
        if (TrailTimer <= 0f)
   {
     TrailTimer = 0.025f;
      Callbacks?.DashTrail?.Invoke(Pos);
            AudioHooks.Dash?.Invoke();
            }
        if (DashTimer <= 0f) Dashing = false;
      }
      else
            {
      Vel += move * MoveTuning.Accel * dt;
         float drag = move.LengthSquared() > 0.01f ? MoveTuning.DragMoving : MoveTuning.DragIdle;
            Vel *= MathF.Max(0f, 1f - drag * dt);
   if (Vel.Length() > MoveTuning.MaxSpeed)
    Vel = GameMath.ClampLength(Vel, MoveTuning.MaxSpeed);
            }

   if (wantDash) TryDash(move);

            Pos = level.Move(Pos, Vel * dt * SlowFactor, Radius);
        }

        // «Проклятие» Короля истлевает: пока таймер жив, движение замедлено.
        if (SlowTimer > 0f)
        {
     SlowTimer -= dt;
       if (SlowTimer <= 0f) SlowFactor = 1f;
        }

        float manaRegenDt = MathF.Max(0f, dt - ManaRegenDelay);
        ManaRegenDelay = MathF.Max(0f, ManaRegenDelay - dt);
        if (manaRegenDt > 0f && Mana < MaxMana)
{
  Mana = MathF.Min(MaxMana, Mana + ManaRegen * manaRegenDt);
        }

     Flow = MathF.Max(0f, Flow - dt * 0.3f);
    }

    /// <summary>
    /// Логика лука стрелка: руны, колчан, натяжение и ресурсы.
    ///
    /// Вызывается из GameLogic.Step только для класса «стрелок». У мага этот путь
    /// не касается вообще, иначе его механика заклинаний поехала бы
    /// вместе с нашей.
    ///
    /// Ввод передаётся флагами, а не читается здесь: узлы Godot не должны
    /// проникать в игровую логику, иначе её нельзя будет проверить headless.
    /// </summary>
    public void UpdateBow(GameLogic game, BowInput input, float dt)
    {
        BowShotCooldown = MathF.Max(0f, BowShotCooldown - dt);
        // --- Руны: повтор одной руны поднимает уровень. Другая руна
        // начинает новую цепочку.
        for (int slot = 0; slot < 6; slot++)
        {
            // Проверка идёт по BowRuneUnlocked, а не по RuneUnlocked мага:
            // у стрелка все шесть рун открыты сразу.
            if (!input.RunePressed[slot] || !BowRuneUnlocked[slot]) continue;

            SelectRune(slot);
            PushBowRune(Runes.Order[slot]);
        }

        // --- Переключение ячейки колчана. Фильтр отменяет буфер рун:
        // руны относятся к ячейке, в которой их нажимали.
        for (int i = 0; i < 3; i++)
        {
            if (!input.QuiverPressed[i]) continue;

            if (QuiverSlot != i)
            {
                QuiverSlot = i;
                PendingRune = QuiverMemory[i];
                PendingRuneCount = QuiverMemoryLevel[i];
            }
        }

        // --- ЛКМ: три состояния натяжения.
        if (input.FireDown)
        {
            // Состояние обязано выставляться здесь, а не только когда лук
            // натянут: отпускание проверяет Bow != Idle, и без Drawing
            // быстрый тап не выстрелил бы вообще.
if (Bow == BowState.Idle) Bow = BowState.Drawing;
     BowHeld += dt;

      // Звук натяжения только в момент начала: держать его на всём
   // натяжении нельзя, игрок может тянуть лук долго, и звук станет
   // непрерывным воем.
    if (BowHeld < dt * 1.5f) AudioHooks.BowDraw?.Invoke();

            // Передержка дрожит прицел: зависнуть на луке всегда хуже,
            // чем отпустить вовремя.
            float jitter = ArcherCombat.OverdrawJitter(BowHeld);
            if (jitter > 0f)
            {
                AimAngle += game.Rng.Range(-jitter, jitter) * dt * 8f;
            }

            if (ArcherCombat.Draw01(BowHeld) >= 1f && Bow != BowState.Auto)
            {
                Bow = BowState.Full;
                FullHold += dt;
                if (FullHold >= ArcherCombat.AutoDelay) Bow = BowState.Auto;
            }
        }
        else
        {
            if (Bow != BowState.Idle)
            {
                ReleaseBow(game, BowHeld);
            }

            Bow = BowState.Idle;
            BowHeld = 0f;
            FullHold = 0f;
        }

        // --- Авто-стрельба: только когда лук уже полностью натянут.
        if (Bow == BowState.Auto && AutoFireEnabled)
        {
            BowAutoTimer -= dt;
    if (BowAutoTimer <= 0f)
            {
                BowAutoTimer = MathF.Max(0.05f, AutoFireInterval);

                // Авто-стрельба не набирает уровень руны: иначе она стала бы
                // лучшим способом выбить FFFF, и длинные комбо потеряли бы смысл.
                //
                // auto: выстрел автоматический - камера от него не трясётся
                // (см. CombatUtil.ShootArrow).
                FireArrow(game, BowHeld, perfect: false, allowLevel: false, auto: true);
            }
        }
  else
        {
      BowAutoTimer = MathF.Max(0.05f, AutoFireInterval);
        }

        // --- Натяжение: тратится на выстрел, возвращается попаданиями и
        // медленно, если стрелок не стреляет.
        TensionRegenWait -= dt;
        if (TensionRegenWait <= 0f && Tension < TensionMax)
        {
            Tension = MathF.Min(TensionMax, Tension + ArcherCombat.TensionRegen * dt);
        }

        // Фокус медленно остывает, чтобы ресурс нельзя было копить вечно.
        float focusRate = Vel.LengthSquared() > 25f ? -14f
            : Bow is BowState.Drawing or BowState.Full ? 6f : ArcherCombat.FocusIdle;
        Focus = Math.Clamp(Focus + (focusRate + FocusRegen) * dt, 0f, ArcherCombat.FocusMax);

        if (FusionLeft > 0f) FusionLeft = MathF.Max(0f, FusionLeft - dt);
    }

    /// <summary>
    /// Нажать руну: та же руна поднимает уровень, другая - начинает цепочку.
    /// </summary>
    private void PushBowRune(Element element)
    {
        if (PendingRuneCount == 0 || PendingRune != element)
        {
            PendingRune = element;
            PendingRuneCount = 1;
            return;
        }

        if (PendingRuneCount < RuneTiers.MaxLevel) PendingRuneCount++;
    }

    /// <summary>Опустить ЛКМ: выстрел с тем натяжением, которое было в момент отпускания.</summary>
private void ReleaseBow(GameLogic game, float held)
    {
        bool perfect = ArcherCombat.IsPerfect(held);

        // Идеальный выстрел звучит отдельным звуком: игрок обязан
        // услышать, что поймал окно, не глядя на полосу натяжения.
        AudioHooks.BowRelease?.Invoke(perfect);

        FireArrow(game, held, perfect, allowLevel: true);
    }

    /// <summary>
    /// Собрать выстрел и отдать его в CombatUtil. Здесь сходятся четыре оси:
    /// ячейка (форма), руна (свойство), натяжение (сила) и фокус (качество).
    ///
    /// auto - выстрел из авто-стрельбы: он не трясёт камеру, потому что
    /// идёт непрерывно, пока натянут лук.
    /// </summary>
    public void FireArrow(GameLogic game, float held, bool perfect, bool allowLevel,
        bool auto = false)
    {
        if (BowShotCooldown > 0f) return;
        int level = allowLevel ? PendingRuneCount - 1 : 0;
        Element element = allowLevel ? PendingRune : QuiverMemory[QuiverSlot];

        int techIndex = Quiver[QuiverSlot];
        TechniqueDef tech = TechniqueSet.Get(techIndex);

        // Выстрел засчитан своей технике: по этому счётчику итоги
        // находят приём, которым игрок стрелял чаще всего. Считается
        // здесь, а не в CombatUtil, потому что цена уже определена и
        // выстрел состоится в любом случае (пусть и ослабленный).

        bool perfectFocus = Focus >= ArcherCombat.FocusMax;

        // Perfect Focus тратится только на сильный выстрел: авто-стрельба
        // не должна съедать главный ресурс класса.
        bool spendFocus = !auto && perfectFocus && held > 0.2f;

        ArrowShot shot = ArcherCombat.Resolve(tech, element, level, held, Focus, spendFocus);

        // Карта «Короткая натяг»: дешёвый тап не должен оставаться
        // нарочито бесполезным.
        if (TapDamageBonus > 0f && held < ArcherCombat.TapSeconds)
        {
            shot.Damage *= 1f + TapDamageBonus;
        }

        shot.Damage *= ArrowDamageMul * DamageMultiplier;
        shot.RangeBonus += RangeBonusAdd;

        // «Щедрый залп»: лишняя стрела ЗАЛПА оплачивается дороже базовой
        // цены. Множитель стоит на цене, а не на уроне - иначе карта
        // была бы чистым приростом силы без решения. У других приёмов
        // множитель единица и в ветку не попадает.
        float cost = shot.TensionCost * TensionCostMul
            * (TechniqueSet.Is(tech, TechniqueSet.VolleyIndex) ? VolleyCostMul : 1f);
        if (Tension < cost)
        {
            return;
        }

        Tension -= cost;
        shot.PaidTension = cost;
        BowShotCooldown = held < ArcherCombat.TapSeconds ? .28f : .4f;
        TechniqueShots[techIndex] = TechniqueShots.GetValueOrDefault(techIndex) + 1;
        TensionRegenWait = ArcherCombat.TensionRegenDelay;

        // PERFECT FOCUS можно сделать бесплатным картой, но нельзя сделать
        // бесплатным и неощутимым: порог в 100 остаётся.
        if (spendFocus && FocusCostMul > 0f)
        {
            Focus = MathF.Max(0f, Focus - ArcherCombat.FocusMax * FocusCostMul);
        }
        else
        {
            Focus = MathF.Max(0f, Focus - 2f * FocusCostMul);
        }

        // Идеальный выстрел сам по себе даёт фокус, даже если не попал:
        // награда за тайминг не должна зависеть от результата.
        // Награда за точный выпуск приходит при попадании, не при стрельбе в пустоту.

        CombatUtil.ShootArrow(game, this, shot, element, perfect, spendFocus, auto);

        // Память колчана: ячейка запоминает, чем из неё стреляли.
        QuiverMemory[QuiverSlot] = element;
        QuiverMemoryLevel[QuiverSlot] = level;
        LastArrowElement = element;
        LastElement = element;
        ElementTint = shot.Color;
        ElementTintTimer = 0.45f;
    }

/// <summary>
    /// Аура горения: урон огнём вокруг игрока.
    ///
    /// У обоих классов, поэтому вне ветки. Тикает раз в 0.4 секунды,
    /// а не каждый кадр: поштучный урон слишком силён и превращался бы
    /// в бой с самим собой.
 ///
    /// Раньше этого метода не было вообще, и карта «Тёмная аура» молча
    /// ничего не делала: поле заводилось, но никто его не читал.
    ///
    /// Список врагов и время приходят снаружи: аура работает с миром,
    /// а сама мир не держит.
    /// </summary>
    public void UpdateBurnAura(GameLogic game, float dt)
    {
    if (BurnAura <= 0f) return;

        AuraTick += dt;
        if (AuraTick < 0.4f) return;
        AuraTick = 0f;

        for (int i = 0; i < game.Enemies.Count; i++)
     {
 EnemyLogic e = game.Enemies[i];
       if (e.Dead) continue;
  if (Vector2.Distance(e.Pos, Pos) > BurnAuraRadius) continue;

            e.Hurt(game, BurnAura, Pos, Element.Fire, 0f, 0f, 0f);
        }
    }

    private void TryDash(Vector2 move)
    {
        if (Dashing || DashCooldownTimer > 0f) return;
        Vector2 dir = move.LengthSquared() > 0.01f ? move : GameMath.FromAngle(AimAngle);
     Dashing = true;
   DashDir = dir;
        DashTimer = MoveTuning.DashTime;
        DashCooldownTimer = DashCooldown * SpellCooldownMul;
Mana = MathF.Max(0f, Mana - DashCost);
        Invuln = MathF.Max(Invuln, MoveTuning.DashInvuln);
        // Тряски от рывка нет: бывший Callbacks.CameraShake никуда не был
        // подключён, а рывок - частое движение, ему хватает DashFx.
        Callbacks?.DashFx?.Invoke(Pos - dir * 4f, LastElement);
        if (ManaOnDash > 0f) Mana = MathF.Min(MaxMana, Mana + ManaOnDash);
    }

    public bool CanPay(int cost) => Mana >= cost * CostMul;
    public bool CanCommitSpell(SpellDef def, bool fusion) => CanPay(CombatUtil.CastCost(def, fusion));

    /// <summary>
    /// Атомарно оплатить действие: при отказе ресурсы и здоровье не меняются.
    /// </summary>
    public bool Pay(int cost)
    {
        float c = cost * CostMul;
        if (Mana < c) return false;
        Mana -= c;
        ManaRegenDelay = 1.25f;
        return true;
    }

    /// <summary>
    /// Получить урон. Непробиваемым считается и неуязвимость, и сам
    /// рывок: в старой версии это была одна проверка в две строки.
    /// </summary>
    public void TakeDamage(float amount, Vector2 from, bool selfInflicted = false)
    {
    if (!Alive || amount <= 0f) return;
        if (!selfInflicted && (Invuln > 0f || Dashing)) return;

    float dmg = amount * DamageTakenMul;
        Hp -= dmg;
      HitFlash = 1f;
        Callbacks?.BreakCharge?.Invoke();
        Callbacks?.Damaged?.Invoke(Pos, dmg, selfInflicted);

        if (!selfInflicted)
        {
            Invuln = MoveTuning.HitInvuln;
            Vector2 push = GameMath.Normalized(Pos - from);
      Vel += push * MoveTuning.Knockback;
        }

   if (Hp <= 0f)
   {
         Hp = 0f;
            Alive = false;
DeathTimer = 0f;
            Callbacks?.Died?.Invoke(Pos);
        }
    }

    public void Heal(float amount)
    {
        if (Hp <= 0f) return;
        float before = Hp;
        Hp = MathF.Min(MaxHp, Hp + amount);
        if (Hp > before) Callbacks?.Healed?.Invoke(Pos, Hp - before);
    }

public void AddMana(float amount)
    {
        float before = Mana;
        Mana = MathF.Min(MaxMana, Mana + amount);
     if (Mana > before) Callbacks?.ManaGained?.Invoke(Pos, Mana - before);
    }
}
