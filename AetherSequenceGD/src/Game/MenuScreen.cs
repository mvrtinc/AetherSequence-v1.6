#nullable enable
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;

namespace AetherSequence.Game;

/// <summary>
/// Экран меню: главное, пауза и настройки.
///
/// Вёрстка повторяет старую версию: крупный заголовок, колонки рун по
/// краям, панель с управлением, список пунктов по центру и карточка
/// класса справа с портретом и стрелками. Класс меняется прямо здесь,
/// стрелками у карточки - раньше для этого был отдельный пункт в
/// списке, и портрета не было вовсе.
///
/// Один узел на все три экрана, потому что список пунктов, курсор и
/// отрисовка у них одинаковые. Различаются только заголовок, набор
/// пунктов и то, что происходит по нажатию.
///
/// Как и экран карт, это CanvasLayer с рисующим узлом внутри: у
/// CanvasLayer нет <c>_Draw</c>, а слой нужен, чтобы панель не ехала
/// с камерой и не темнела вместе с миром.
/// </summary>
internal sealed partial class MenuScreen : CanvasLayer
{
    /// <summary>Что меню делает по нажатию на свои пункты.</summary>
    public enum Mode
    {
        /// <summary>Главное меню.</summary>
        Main,

        /// <summary>Пауза: продолжить, настройки, выйти в меню.</summary>
        Pause,

        /// <summary>Настройки из главного меню.</summary>
        Settings,
    }

    private Panel _panel = default!;
    private GateMenuView _gate = default!;
    internal GateMenuView GateView => _gate;
    internal int CurrentCursor => _cursor;
    internal IReadOnlyList<MenuItem> Items => _items;
    private readonly List<MenuItem> _items = new();
    private int _cursor;
    private Mode _mode;
    private string _title = string.Empty;
    private string _hint = string.Empty;

    public bool IsOpen { get; private set; }
    public Mode CurrentMode => _mode;

    /// <summary>
    /// Класс, показанный в карточке.
    ///
    /// Отдельное поле, а не чтение из симуляции: пункт класса в меню
    /// меняет настройку, но мир при этом не перестраивается, и портрет
    /// обязан показать именно того, кого игрок выбрал.
    /// </summary>
    public PlayerClass ShownClass { get; set; } = PlayerClass.Archer;

    /// <summary>
 /// Что делать при смене класса стрелками.
    ///
    /// Делегат, а не прямая правка симуляции: экран не должен знать,
    /// где живёт игрок, - иначе его пришлось бы пересобирать при
    /// каждом изменении мира.
 /// </summary>
    private Action<PlayerClass>? _onClassChange;

/// <summary>Подписаться на смену класса стрелками у карточки.</summary>
    public void BindClassChange(Action<PlayerClass> handler) => _onClassChange = handler;

    /// <summary>
    /// Чтение рекорда класса по букве: r - забеги, d - глубина,
    /// k - убийства, s - очки.
    ///
    /// Буквы, а не именованные методы, потому что экран рисует все
    /// четыре числа в одну строку, и четыре подписки на каждое число
    /// выглядели бы тяжелее, чем одно чтение.
    /// </summary>
    public Func<PlayerClass, char, int>? ReadRecords { get; set; }

    public override void _Ready()
    {
        _panel = new Panel { Name = "Panel" };
        AddChild(_panel);
        _gate = new GateMenuView { Name = "GateMenu", Visible = false };
        AddChild(_gate);
        _gate.Setup(this);
    }

    /// <summary>
    /// Открыть меню в заданном режиме.
    ///
 /// Курсор всегда встаёт на первый пункт: открытие паузы после
  /// боя с курсором внизу списка приводило бы к тому, что игрок
    /// нажимает не то.
    /// </summary>
    public void Open(Mode mode, string title, string hint, IReadOnlyList<MenuItem> items)
    {
        _mode = mode;
        _title = title;
        _hint = hint;
        _items.Clear();
        _items.AddRange(items);
        _cursor = 0;
        IsOpen = true;
        _gate.Visible = mode == Mode.Main && _gate.Available;
        _panel.Visible = !_gate.Visible;
        _gate.ResetPointer();
    }

    public void Close()
    {
        IsOpen = false;
        _panel.Visible = false;
        _gate.Visible = false;
    }

    public override void _Input(InputEvent ev)
    {
        if (!IsOpen || InputBlocked) return;
        bool handled = _mode == Mode.Main && _gate.Available ? _gate.Pointer(ev) : _panel.Pointer(ev);
        if (handled) GetViewport().SetInputAsHandled();
    }

    internal void FocusFromPointer(int index)
    {
        if (index < 0 || index >= _items.Count || !_items[index].Enabled || _cursor == index) return;
        _cursor = index;
        AudioHooks.UiMove?.Invoke();
    }

    internal void ActivateFromPointer(int index)
    {
        if (InputBlocked || !IsOpen || index < 0 || index >= _items.Count || !_items[index].Enabled) return;
        _cursor = index;
        Activate();
    }

    internal void SelectFromPointer(PlayerClass cls)
    {
        if (InputBlocked || !IsOpen || _onClassChange is null || ShownClass == cls) return;
        ShownClass = cls;
        _onClassChange(cls);
        AudioHooks.UiMove?.Invoke();
    }

public override void _Process(double delta)
    {
        // Панель настраивается и рисуется только когда меню открыто.
        // Без этой проверки узел рисовал затемнение с подвалом поверх
        // живой игры: список пунктов пуст, а значит заголовок и пункты
        // не выводились, и меню выглядело как тёмный кадр без ничего.
        if (!IsOpen) return;

        // Диалог подтверждения перехватывает весь ввод. Пока он
     // открыт, меню под ним не должно реагировать на стрелки:
        // иначе курсор диалога убегал бы вслед за курсором меню.
     if (InputBlocked) return;

      _panel.Configure(this, _mode, _title, _hint, _items, _cursor);
        ReadInput();
    }

    /// <summary>
    /// Ввод меню отключён, пока поверх открыт другой экран.
    ///
    /// Меню остаётся видимым - это фон диалога, - но перестаёт
    /// принимать нажатия.
  /// </summary>
    public bool InputBlocked { get; set; }

/// <summary>
    /// Ввод меню.
    ///
    /// Нажатия отслеживаются сами, а не через <c>ui_accept</c> и подобные
    /// действия. Встроенные действия Godot на этой машине срабатывали
    /// через раз: Enter не подтверждал пункт, и меню выглядело сломанным.
    /// Своё отслеживание ещё и снимает зависание: при удержании клавиши
    /// <c>IsKeyPressed</c> истинно каждый кадр, и раньше меню бесконечно
    /// закрывалось и открывалось заново, а мир стоял.
    /// </summary>
    private void ReadInput()
    {
        if (_items.Count == 0) return;

        // Тестовый захват курсора: сбрасывается после первого кадра,
   // чтобы дальше ввод шёл обычным порядком.
        if (ForcedCursor >= 0 && ForcedCursor < _items.Count)
        {
 _cursor = ForcedCursor;
  ForcedCursor = -1;
 _forcedDown = false;
 _forcedAccept = false;
            Activate();
  return;
        }

// Проверка ввода изнутри: события подкладываются напрямую, без
  // клавиатуры. Нужна потому, что окно игры не всегда во фокусе, а
        // нажатия извне доходят не до каждого окна - и проверить ввод
        // было нечем.
        //
  // В конце, а не в начале: событие, подложенное в этом кадре,
        // читается только в следующем. Если гасить клавишу до чтения,
        // нажатие пропадало и проверка врала.
        if (Pressed(Key.Down) || Pressed(Key.S) || _forcedDown) MoveCursor(1);
        else if (Pressed(Key.Up) || Pressed(Key.W)) MoveCursor(-1);
else if (Pressed(Key.Enter) || Pressed(Key.Space) || Pressed(Key.KpEnter) || _forcedAccept)
        {
         Activate();
        }
        else if (Pressed(Key.Right) || Pressed(Key.D)) Right();
        else if (Pressed(Key.Left) || Pressed(Key.A)) Left();
else if (Pressed(Key.Escape))
     {
     // Escape в меню НЕ закрывает его.
     //
    // Раньше закрытие было здесь, и то же нажатие ловил World. За
  // один кадр срабатывали оба: World открывал паузу, а меню тут
     // же её закрывало. Пауза появлялась и исчезала мгновенно, и
  // нажать Escape было невозможно - игра выглядела «мёртвой».
    //
  // Escape разбирает только World, где и решается, что он значит.
  }

   // Проверка ввода изнутри: события подкладываются напрямую, без
  // клавиатуры. Нужна потому, что окно игры не всегда во фокусе, и
        // нажатия извне доходят не до каждого окна - проверить ввод
     // было нечем.
    //
        // Именно в конце: событие, подложенное в этом кадре, читается
        // только в следующем. Если гасить клавишу до чтения, нажатие
  // пропадало и проверка врала.
        if (SelfTest) RunSelfTest();
    }

    /// <summary>Вправо: на главном экране - смена класса, иначе значение.</summary>
    private void Right()
    {
     if (_mode == Mode.Main && ChangeClass(1)) return;
        ChangeValue(1);
    }

/// <summary>Влево: на главном экране - смена класса, иначе значение.</summary>
    private void Left()
    {
        if (_mode == Mode.Main && ChangeClass(-1)) return;
   ChangeValue(-1);
    }

    /// <summary>
    /// Клавиша нажата именно сейчас, а не удерживается.
 ///
    /// Состояние прошлого кадра запоминается здесь же: состояние в узле
    /// живёт один кадр, и сравнивать не с чем. Клавиши, зажатые до
    /// открытия меню, сразу считаются отпущенными - иначе первое же
 /// движение «залипало» бы на курсоре.
    /// </summary>
private bool Pressed(Key key)
    {
        bool now = Input.IsKeyPressed(key);

        // Состояние прошлого кадра читается через Contains, а ключ
        // добавляется в множество ТОЛЬКО когда нажат.
        //
        // Раньше здесь стояло Remove, и сразу после него Add. Из-за
        // этого ключ возвращался в множество в том же кадре, и на
        // следующем Remove всегда находил его - то есть before было
        // истинно всегда, и нажатие не отличалось от удержания.
        // Меню перестало реагировать на клавиши полностью.
        bool before = _held.Contains(key);

   if (now) _held.Add(key);
   else _held.Remove(key);

      return UiInput.Consume(key) || (now && !before);
    }

    /// <summary>Клавиши, зажатые в прошлом кадре.</summary>
    private readonly HashSet<Key> _held = new();


/// <summary>Тест просит сдвинуть курсор на пункт.</summary>
    public int ForcedCursor = -1;

    /// <summary>Прогнать ввод внутри игры и напечатать отчёт.</summary>
    public bool SelfTest;

    /// <summary>Номер шага самопроверки.</summary>
    private int _selfStep;

    /// <summary>
    /// Проверка ввода без клавиатуры.
    ///
 /// Клавиши подкладываются через <c>ParseInputEvent</c> - это проходит
    /// ровно тем же путём, что и настоящее нажатие, но не зависит от
    /// фокуса окна. Раньше проверка шла снаружи, окно Godot не держало
    /// фокус, и нажатия уходили в консоль: игра выглядела полностью
  /// «мёртвой», хотя код был исправен.
    ///
 /// Проверяется ровно то, что ломалось: отличает ли нажатие от
    /// удержания, и доходит ли оно до пункта меню.
 /// </summary>
private void RunSelfTest()
{
        // Обход классов идёт отдельной фазой и занимает несколько
 // кадров, поэтому проверяется до общего переключателя шагов.
        if (_roundMode)
        {
    RunClassRound();
            return;
        }

  _selfStep++;

        // Клавиша гасится через кадр после проверки. Раньше она
  // снималась в том же кадре, когда проверялась, и нажатие
        // пропадало: тест врал сам с собой.
        if (_injectKey != null && _injectFrames > 0)
        {
       _injectFrames--;
   if (_injectFrames == 0) Inject(_injectKey.Value, false);
        }

   switch (_selfStep)
     {
       case 1:
  // Нажатие вниз: курсор должен уйти с первого пункта.
            _beforeCursor = _cursor;
    Press(Key.Down);
            break;

        case 2:
            Report("нажатие вниз", _cursor != _beforeCursor);
            break;

  case 3:
         // Удержание: пока не отпустили, курсор двигаться не должен.
          _beforeCursor = _cursor;
            break;

        case 4:
      Report("удержание не двигает курсор", _cursor == _beforeCursor);
        break;

case 5:
          // Правая стрелка меняет класс на главном экране.
   _beforeClass = ShownClass;
            _seenClasses.Clear();
            _seenClasses.Add(ShownClass);
   Press(Key.Right);
        break;

      case 6:
            Report("стрелка вправо меняет класс", ShownClass != _beforeClass);
      _seenClasses.Add(ShownClass);
     break;

// Обход по кругу живёт отдельной фазой, а не кейсом: switch
   // выполняет один кейс за кадр, а обходу нужно жать столько раз,
        // сколько классов, и ждать, пока каждое нажатие применится.
        //
        // Раньше здесь стояла одна проверка «класс изменился», и она
  // проходила даже при жёстко зашитой паре «стрелок-маг»:
    // Самурай из меню был недостижим, и это никого не оповещало.
        case 7:
    _seenClasses.Add(ShownClass);
            _roundStep = 0;
    _roundMode = true;
      break;

        case 8:
Report("пробел подтверждает пункт", !IsOpen);
     SelfTest = false;
  Console.WriteLine("[ввод-тест] проверка завершена");
  break;
        }
    }

    /// <summary>
    /// Фаза обхода классов стрелкой вправо.
    ///
    /// Идёт отдельным шагом, а не кейсом общего переключателя, и
 /// заканчивается, когда класс вернулся к исходному: значит, круг
    /// пройден целиком и встречены все классы реестра.
 /// </summary>
    private void RunClassRound()
    {
        _roundStep++;

  if (ShownClass != _beforeClass) _seenClasses.Add(ShownClass);

      if (ShownClass == _beforeClass || _roundStep > CharacterClasses.Count + 1)
     {
        _roundMode = false;

      Console.WriteLine($"[ввод-тест] обойдено классов: " +
  $"{_seenClasses.Count} из {CharacterClasses.Count}");

        Report("все классы достижимы стрелками",
   _seenClasses.Count == CharacterClasses.Count);

     // Курсор после обхода может стоять на выключенном пункте
    // «ДУЭЛЬ», и Enter там по замыслу ничего не делает. Поэтому
    // перед подтверждением он ставится на первый пункт.
        _cursor = 0;
   Press(Key.Space);
    return;
        }

        Press(Key.Right);
    }

    /// <summary>Идёт обход классов.</summary>
    private bool _roundMode;

    /// <summary>Классы, встреченные при обходе стрелкой вправо.</summary>
    private readonly HashSet<PlayerClass> _seenClasses = new();

    /// <summary>Сколько нажатий сделано при обходе.</summary>
    private int _roundStep;

    private int _beforeCursor;
    private PlayerClass _beforeClass;
    private Key? _injectKey;
    private int _injectFrames;

    /// <summary>Зажать клавишу на два кадра, потом отпустить.</summary>
    private void Press(Key key)
    {
        _injectKey = key;
        _injectFrames = 2;
        Inject(key, true);
    }

    /// <summary>Подложить событие клавиши в очередь ввода.</summary>
    private static void Inject(Key key, bool pressed)
    {
        Input.ParseInputEvent(new InputEventKey
        {
            Keycode = key,
   PhysicalKeycode = key,
       Pressed = pressed,
        });
    }

    private static void Report(string what, bool ok)
     {
        Console.WriteLine($"[ввод-тест] {(ok ? "ОК  " : "СБОЙ")} {what}");
    }

    private bool _forcedDown;

    private bool _forcedAccept;

    /// <summary>
    /// Поставить курсор на пункт и нажать его.
 ///
    /// Только для снимков кадра: без живого ввода меню приходилось бы
    /// проверять на глаз, а подтвердить пункт по-настоящему из снимка
    /// нельзя.
    /// </summary>
    public void Force(int index)
    {
        ForcedCursor = index;
  _forcedDown = true;
        _forcedAccept = true;
    }

    /// <summary>
    /// Сменить класс стрелками у карточки.
    ///
    /// Возвращает true, если класс сменился: тогда обычная обработка
    /// значения пункта выполняться не должна, иначе стрелка вправо
    /// меняла бы ещё и громкость.
    /// </summary>
private bool ChangeClass(int direction)
    {
      if (_onClassChange is null) return false;

        // Перебор идёт через реестр, а не перечислением пары классов.
      // Раньше здесь стояло «стрелок или маг» жёстко, и третий класс
        // был недостижим из меню в принципе: сколько ни жми стрелки,
        // на Самурая не перейти. Классов станет четыре - и снова
        // сломается, поэтому список классов живёт только в реестре.
    PlayerClass next = CharacterClasses.Next(ShownClass, direction);

        ShownClass = next;
        _onClassChange(next);
        AudioHooks.UiMove?.Invoke();
        return true;
    }

    /// <summary>Нажать пункт под курсором.</summary>
  private void Activate()
    {
        MenuItem item = _items[_cursor];

    // У переключателя и ползунка Enter меняет значение, а не выполняет
   // действие: отдельного действия у них нет, и без этого пункт
     // выглядел бы сломанным - курсор стоит, Enter нажимается,
    // ничего не происходит.
        if (item.IsValue)
  {
            ChangeValue(1);
 return;
    }

        if (item.Activate()) AudioHooks.UiSelect?.Invoke();
    }

    /// <summary>
    /// Сменить значение пункта под курсором.
    ///
    /// Отдельно от <see cref="Activate"/>, потому что вызывается и
    /// стрелками влево-вправо, где подтверждение не требуется.
 /// </summary>
    private void ChangeValue(int direction)
    {
  if (!_items[_cursor].IsValue) return;

        _items[_cursor].Shift(direction);
    AudioHooks.UiMove?.Invoke();
    }

    /// <summary>
    /// Двинуть курсор с перескоком через выключенные пункты.
 ///
    /// Перескок нужен потому, что иначе курсор встаёт на пункт, по
    /// которому нельзя нажать, и игрок не понимает почему.
    /// </summary>
    private void MoveCursor(int direction)
    {
        if (_items.Count == 0) return;

        int index = _cursor;
    for (int step = 0; step < _items.Count; step++)
        {
    index = (index + direction + _items.Count) % _items.Count;
            if (_items[index].Enabled)
    {
                _cursor = index;
     AudioHooks.UiMove?.Invoke();
         return;
}
        }
    }

    /// <summary>
    /// Рисующий узел.
    ///
 /// Отдельный класс по той же причине, что и у экрана карт: у
    /// CanvasLayer нет <c>_Draw</c>.
 /// </summary>
    private partial class Panel : Node2D
    {
        private const float RowH = 24f;

   private Font _font = default!;
        private MenuScreen? _screen;
        private Mode _mode;
        private string _title = string.Empty;
      private string _hint = string.Empty;
        private IReadOnlyList<MenuItem>? _items;
   private int _cursor;

        public override void _Ready()
        {
      _font = ThemeDB.FallbackFont;
        }

        /// <summary>
   /// Снимок состояния меню на текущий кадр.
    ///
        /// Данные копируются из экрана целиком, а не читаются из него по
        /// ссылке во время отрисовки: список пунктов может смениться между
        /// кадрами, и тогда рисовалось бы по старому, а ввод шёл по
        /// новому.
        /// </summary>
      public void Configure(MenuScreen screen, Mode mode, string title, string hint,
            IReadOnlyList<MenuItem> items, int cursor)
        {
  _screen = screen;
            _mode = mode;
            _title = title;
        _hint = hint;
            _items = items;
    _cursor = cursor;

   // Перерисовка заказывается здесь, а не только в _Process: узлы
      // обходятся в порядке "родитель, потом дети", поэтому вызов из
    // _Process панели случается ДО того, как родитель передал ей
     // новые данные, и рисовался бы прошлый кадр.
            QueueRedraw();

  // Масштаб под окно: вёрстка считается в координатах 960x540,
      // а окно шире, и без этого панель уезжала бы в угол.
    Vector2 window = GetViewport().GetVisibleRect().Size;
            float fit = GameMath.UniformUiScale(window.X, window.Y);
        Scale = new GVector2(fit, fit);
        }

    public override void _Process(double delta) { _skinTime += (float)delta; QueueRedraw(); }

public override void _Draw()
        {
            if (_mode != Mode.Main) { DrawCursedPanel(); return; }
    // Фон экрана. За подложкой стоит застывшая карта игры, и
  // полупрозрачная заливка оставляла её видеть: меню выглядело
      // как кадр уровня, а не как отдельный экран. Теперь на всех
        // трёх экранах фон сплошной - в паузе это ещё и возвращает
        // темноту пещеры, которая на освещённом кадре пропадала.
      DrawRect(new Rect2(0f, 0f, 960f, 540f), GameMath.Rgb(14, 10, 28));

  if (_items is null) return;

DrawRuneColumns();
            Centered(_title, 62f, Palette.Paper, _mode == Mode.Settings ? 34 : 46);

   // Подзаголовок на главном экране собирается здесь, а не хранится
        // в _hint. Иначе он оставался бы от старта меню и называл
     // прежний класс после смены стрелками у карточки.
        string hint = _mode == Mode.Main
          ? "ЭФИРНЫЙ ЗАБЕГ " + CharacterClasses.Name(_screen?.ShownClass ?? PlayerClass.Archer).ToUpperInvariant()
            : _hint;
        Centered(hint, 100f, Palette.Muted, 13);

DrawHelpBox();
      DrawItems();
       DrawClassCard();
   DrawRecords();

         // Подвал с подсказкой по управлению: без него меню приходилось
            // бы пробовать, а проба стоит перезапуска.
            //
  // На настройках строки короче: полная подпись в 520 налезала бы
            // на девятый пункт правой колонки.
    if (_mode == Mode.Settings)
            {
     Centered("UP/DOWN - ПУНКТ      ВЛЕВО/ВПРАВО - ЗНАЧЕНИЕ      ENTER - ВКЛ      ESC - НАЗАД",
 524f, Palette.Muted, 9);
      return;
            }

        Centered("UP/DOWN - ВЫБОР      ВЛЕВО/ВПРАВО - ЗНАЧЕНИЕ      " +
       "ENTER - ПОДТВЕРДИТЬ      ESC - " + (_mode == Mode.Main ? "НАЗАД" : "ПРОДОЛЖИТЬ"),
       524f, Palette.Muted, 10);
        }

        /// <summary>
        /// Колонки рун по краям экрана.
 ///
   /// Декорация из старой версии. Смысла в ней нет, но без неё меню
      /// выглядит пустым по краям, а с ней - тем же самым, что игрок
/// помнил.
    /// </summary>
      private void DrawRuneColumns()
        {
          Element[] order = Runes.Order;

         for (int i = 0; i < order.Length; i++)
   {
       DrawRune(26f, 66f + i * 30f, order[i]);
       DrawRune(934f, 66f + i * 30f, order[i]);
    }
        }

        private void DrawRune(float x, float y, Element e)
  {
     DrawRect(new Rect2(x - 11f, y - 11f, 22f, 22f), GameMath.Argb(160, 18, 15, 28));
    DrawRect(new Rect2(x - 11f, y - 11f, 22f, 22f),
      GameMath.Fade(Elements.Color(e), 0.55f), false, 1f);

    CenteredAt(Elements.Glyph(e), x, y + 5f, Elements.Color(e), 12);
        }

 /// <summary>
  /// Панель с управлением.
     ///
        /// Подсказки зависят от класса: у мага и стрелка клавиши разные,
        /// и одна таблица на оба вводила бы в заблуждение.
        /// </summary>
    private void DrawHelpBox()
  {
  bool settings = _mode == Mode.Settings;

      if (settings)
  {
            Rect2 sbox = new(250f, 122f, 460f, 70f);
    DrawRect(sbox, GameMath.Argb(190, 14, 12, 24));
       DrawRect(sbox, Palette.PanelEdge, false, 1f);
       Centered("ЗНАЧЕНИЯ МЕНЯЮТСЯ СТРЕЛКАМИ ВЛЕВО И ВПРАВО", 148f, Palette.Flow, 12);
      Centered("ПУНКТЫ ИДУТ СТОЛБЦАМИ - ВНИЗ И ДО КОНЦА СТОЛБЦА", 170f, Palette.Paper, 11);
   Centered("ESC - НАЗАД", 190f, Palette.Muted, 12);
     return;
       }

  Rect2 box = new(148f, 122f, 664f, 120f);
        DrawRect(box, GameMath.Argb(190, 14, 12, 24));
        DrawRect(box, Palette.PanelEdge, false, 1f);

PlayerClass cls = _screen?.ShownClass ?? PlayerClass.Archer;

        // У Самурая своя панель: рывок-рассечение вместо выстрела,
        // эхо вместо розжига костра, ни лука, ни рун. Раньше здесь было
        // «маг или всё остальное», и Самурай получал таблицу стрелка
  // с ЛКМ, колчаном и рунами, которых у него нет.
      if (cls == PlayerClass.Samurai)
        {
        Centered("WASD - ХОДЬБА · ПКМ / ПРОБЕЛ - РАССЕЧЕНИЕ", 146f, Palette.Paper, 12);
     Centered("R - ЭХО ПУСТОТЫ      V - УЛЬТИМЕЙТ «ТЫСЯЧА РАССЕЧЕНИЙ»", 168f, Palette.Paper, 12);
            Centered("Дыхание: 2–3 рывка, затем отход и восстановление", 190f, Palette.Flow, 11);
            Centered("Попадания копят Решимость для ультимейта, промахи отнимают", 214f, Palette.Flow, 11);
        return;
    }

        if (cls == PlayerClass.Mage)
  {
     Centered("WASD - ХОДЬБА · МЫШЬ - ПРИЦЕЛ · ПРОБЕЛ / ПКМ - РЫВОК", 146f, Palette.Paper, 12);
       Centered("1-6 - РУНЫ СТИХИЙ        F (ДЕРЖАТЬ) - ЗАЖЕЧЬ КРИСТАЛЛ", 168f, Palette.Paper, 12);
     Centered("Порядок рун задаёт заклинание · N / BACKSPACE - ВЫПУСК · E - ПОВТОР", 200f, Palette.Flow, 10);
        }
    else
    {
     Centered("WASD - ХОДЬБА        МЫШЬ - ПРИЦЕЛ        ЛКМ (ДЕРЖАТЬ) - ВЫСТРЕЛ", 146f, Palette.Paper, 12);
     Centered("ПКМ - РЫВОК        1-6 - РУНЫ СТИХИЙ        Z,X,C - ЯЧЕЙКИ КОЛЧАНА", 168f, Palette.Paper, 12);
            Centered("F (ДЕРЖАТЬ) - ЗАЖЕЧЬ КОСТЁР", 190f, Palette.Flow, 12);
       Centered("Отпустите в золотом окне - идеальный выстрел", 214f, Palette.Flow, 11);
}
    }

   /// <summary>
        /// Список пунктов по центру.
        ///
        /// Активный пункт подсвечен плашкой и стрелкой слева, как в старой
        /// версии: одного изменения цвета мало, чтобы заметить, где
        /// курсор.
        /// </summary>
        private void DrawItems()
        {
  if (_items is null) return;

  // Настройки - единственный экран, где пунктов больше, чем влезает в
   // одну колонку: их восемнадцать, а при шаге в 24 пикселя последний
            // стоял на 714, то есть за нижним краем кадра в 540. Пункты
    // не обрезались, а просто не рисовались - игрок терял нижние
      // настройки вместе с «НАЗАД». Лечится двумя колонками.
            if (_mode == Mode.Settings)
            {
     DrawItemsInColumns();
    return;
            }

        float y = 306f;
            for (int i = 0; i < _items.Count; i++)
      {
       DrawItemAt(_items[i], i == _cursor, 480f, 706f, y);
       y += RowH;
       }
  }

        /// <summary>
        /// Список настроек в несколько колонок.
 ///
        /// Порядок пунктов и работа курсора остаются прежними: индекс
        /// считается по списку, а на экран попадает как колонка, так и
/// строка. Вниз по колонке доходит до её конца и переходит наверх
        /// следующей - так же, как раньше шёл единый список.
    ///
 /// Число колонок считается, а не задано: пунктов со временем стало
   /// больше, и при фиксированных десяти на третью колонку уезжали
        /// последние два пункта. Они рисовались поверх первых строк
        /// второй колонки, и «ПРИЦЕЛ» печатался поверх «ИНТЕРФЕЙС
        /// В ОКНЕ» - обе строки выглядели бы как испорченный шрифт.
        /// </summary>
        private void DrawItemsInColumns()
        {
        if (_items is null) return;

      const float top = 214f;
            const float left = 120f;
            const float span = 800f;

       // Сколько строк помещается между подсказкой и подвалом.
     const int maxRows = 11;

int count = _items.Count;
            int columns = Math.Max(1, (count + maxRows - 1) / maxRows);
        int perColumn = (count + columns - 1) / columns;
         float columnWidth = span / columns;

  for (int i = 0; i < count; i++)
            {
                int column = i / perColumn;
    int row = i % perColumn;

     // Значение стоит у внешнего края колонки: так длинные подписи
        // вроде «ИНТЕРВАЛ АВТО-ВЫСТРЕЛА» не наезжают на него.
    float x = left + column * columnWidth;
      float labelX = x + columnWidth * 0.33f;
    float valueX = x + columnWidth * 0.85f;

   DrawItemAt(_items[i], i == _cursor, labelX, valueX, top + row * RowH);
            }
        }

        /// <summary>
        /// Один пункт списка: плашка активного, стрелка, подпись и
        /// значение.
        ///
 /// Вынесено отдельно, потому что список теперь рисуется в двух
        /// колонках, а сам пункт в них одинаков - различаются только
        /// координаты подписи и значения.
     /// </summary>
        private void DrawItemAt(MenuItem item, bool active, float labelX, float valueX, float y)
        {
            if (active && item.Enabled)
  {
             Rect2 plate = new(labelX - 94f, y - 12f, 188f, 21f);
      DrawRect(plate, GameMath.Argb(210, 34, 30, 54));
      DrawRect(plate, Palette.PanelEdge, false, 1f);
            }

            Color color = !item.Enabled ? GameMath.Rgb(88, 82, 110)
        : active ? Palette.Flow : Palette.Paper;

 if (active && item.Enabled) CenteredAt("-", labelX - 106f, y, Palette.Flow, 13);

     CenteredAt(item.Label, labelX, y, color, 14);

     // Значение справа от подписи: громкость в процентах и текущий
            // вариант переключателя читаются в одну строку с названием.
            if (!string.IsNullOrEmpty(item.ValueText))
        {
    CenteredAt(item.ValueText, valueX, y, Palette.Flow, 11);
            }
        }

        /// <summary>
        /// Карточка класса: портрет, стрелки выбора и подпись.
 ///
        /// Раньше класс менялся только пунктом в списке, и портрета
        /// не было вовсе: игрок не видел, кого он выбирает, пока не
  /// начинал забег.
   /// </summary>
        private void DrawClassCard()
        {
            // Карточка класса нужна только там, где класс выбирают: на
  // главном экране стрелками у неё. На настройках её рисовать
    // незачем, а вред от неё прямой - она стоит поверх правой колонки
   // значений и закрывает «ВКЛ» у переключателей.
    if (_mode == Mode.Settings) return;

            PlayerClass cls = _screen?.ShownClass ?? PlayerClass.Archer;

  Rect2 card = new(690f, 356f, 212f, 146f);
      DrawRect(card, GameMath.Argb(180, 18, 15, 28));
     DrawRect(card, Palette.PanelEdge, false, 1f);

// Портрет. Если нарисован отдельный файл portrait_*.png - он,
   // иначе по старой схеме берётся тело игрока и растягивается
        // вчетверо.
        ImageTexture? portrait = Assets.TryLoadUi($"portrait_{CharacterClasses.FileTag(cls)}.png");

      if (portrait is not null)
        {
   float scale = 2f;
    float w = portrait.GetWidth() * scale;
     float h = portrait.GetHeight() * scale;
       DrawTextureRect(portrait, new Rect2(
            card.Position.X + card.Size.X * 0.5f - w * 0.5f,
       card.Position.Y + 20f, w, h), false);
        }
        else
        {
            ImageTexture body = CharacterClasses.Body(cls).Texture(CharacterClasses.BodyName(cls));

     float scale = 4f;
       float w = body.GetWidth() * scale;
    float h = body.GetHeight() * scale;
            DrawTextureRect(body, new Rect2(
        card.Position.X + card.Size.X * 0.5f - w * 0.5f,
           card.Position.Y + 12f, w, h), false);
        }

            // Стрелки: единственный способ поменять класс прямо в меню.
            DrawArrow(724f, 424f, -1, Palette.Flow);
    DrawArrow(868f, 424f, 1, Palette.Flow);

   Centered(CharacterClasses.Name(cls), 476f, Palette.Paper, 13);

// Подпись под портретом идёт из реестра классов, а не из
  // «маг или остальные»: у Самурая своя и длиннее двух других,
        // и старая ветка подписывала его «ОГОНЬ И ЛУК».
        Centered(CharacterClasses.Summary(cls), 492f, Palette.Flow, 10);
        }

        /// <summary>
    /// Рекорды выбранного класса под карточкой.
    ///
    /// Показываются на главном экране и только когда забегов уже
 /// было: пустые нули занимают место и ничего не сообщают.
    /// Рекорды меняются только между забегами, поэтому передаются
  /// делегатом, а не тянутся из панели: экран не должен знать,
 /// где лежат настройки.
    /// </summary>
    private void DrawRecords()
    {
        if (_mode != Mode.Main) return;
      if (_screen?.ReadRecords is null) return;

        PlayerClass cls = _screen.ShownClass;
        int runs = _screen.ReadRecords(cls, 'r');
        if (runs <= 0) return;

        int depth = _screen.ReadRecords(cls, 'd');
        int kills = _screen.ReadRecords(cls, 'k');
        int score = _screen.ReadRecords(cls, 's');

// Одна строка, а не две: подвал с подсказками стоит на 524,
        // и вторая строка рекордов налезала бы прямо на него.
        Centered($"ЗАБЕГОВ {runs}   РЕКОРД: ГЛУБИНА {depth}   УБИЙСТВ {kills}   ОЧКИ {score}",
       508f, Palette.Muted, 9);
    }

private void DrawArrow(float x, float y, int dir, Color c)
     {
            float[] pts = dir < 0
       ? new[] { x + 5f, y - 6f, x + 5f, y + 6f, x - 4f, y }
      : new[] { x - 5f, y - 6f, x - 5f, y + 6f, x + 4f, y };

      DrawColoredPolygon(new GVector2[]
     {
       new(pts[0], pts[1]),
     new(pts[2], pts[3]),
       new(pts[4], pts[5]),
        }, c);
        }

        /// <summary>Текст по центру экрана.</summary>
        private void Centered(string s, float y, Color c, int size)
        {
        float w = _font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
            DrawString(_font, new GVector2(480f - w * 0.5f, y), s,
        HorizontalAlignment.Left, -1, size, c);
  }

        /// <summary>Текст по центру произвольной точки.</summary>
        private void CenteredAt(string s, float x, float y, Color c, int size)
        {
float w = _font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
      DrawString(_font, new GVector2(x - w * 0.5f, y), s,
   HorizontalAlignment.Left, -1, size, c);
        }
    }
}
