#nullable enable
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Core;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;

namespace AetherSequence.Game;

/// <summary>
/// Переназначение клавиш.
///
/// Список действий из InputMap: выбираешь строку, жмёшь любую клавишу,
/// и она становится новой привязкой. Правки пишутся прямо в InputMap
/// Godot и сохраняются в настройки, поэтому переживают перезапуск.
///
/// Отдельный экран, а не список в настройках: здесь нажатие клавиши
/// означает «записать», и в общем списке та же клавиша означала бы
/// «выбрать пункт». Совмещать нельзя.
/// </summary>
internal sealed partial class KeyBindScreen : CanvasLayer
{
    /// <summary>
    /// Действия, которые можно переназначить.
    ///
    /// Порядок совпадает с экраном, и имена совпадают с действиями в
    /// InputMap: строка в файле читается как название, а не как
    /// «действие №4».
    /// </summary>
    /// Действия, которые разрешено переназначать, вместе с их штатными
    /// привязками.
    ///
    /// Привязки лежат в той же строке, а не в отдельной таблице:
    /// раньше таблицы были две, и сдвиг в одной тихо ломал сброс для
 /// соседнего действия - «сброс по умолчанию» на строке рядом
    /// возвращал чужую клавишу, и это выглядело как мистика.
 ///
    /// В списке именно все штатные события: у ходьбы буква и стрелка,
/// у рывка Пробел, Shift и ПКМ, у сброса рун Backspace и N. Мышь
/// попадает сюда же, хотя этот экран её не назначает: откатить её
/// больше нечем.
    /// </summary>
    private static readonly (string Action, string Label, Key[] Keys, MouseButton[] Mouse)[] Bindable =
    {
      ("move_up", "ВВЕРХ",
            new[] { Key.W, Key.Up }, System.Array.Empty<MouseButton>()),
        ("move_down", "ВНИЗ",
            new[] { Key.S, Key.Down }, System.Array.Empty<MouseButton>()),
      ("move_left", "ВЛЕВО",
    new[] { Key.A, Key.Left }, System.Array.Empty<MouseButton>()),
        ("move_right", "ВПРАВО",
            new[] { Key.D, Key.Right }, System.Array.Empty<MouseButton>()),
        ("dash", "РЫВОК",
            new[] { Key.Space, Key.Shift }, new[] { MouseButton.Right }),
        ("charge", "ЗАЖЕЧЬ МАЯК",
            new[] { Key.F }, System.Array.Empty<MouseButton>()),
        ("rune1", "РУНА 1",
    new[] { Key.Key1 }, System.Array.Empty<MouseButton>()),
    ("rune2", "РУНА 2",
         new[] { Key.Key2 }, System.Array.Empty<MouseButton>()),
      ("rune3", "РУНА 3",
            new[] { Key.Key3 }, System.Array.Empty<MouseButton>()),
        ("rune4", "РУНА 4",
            new[] { Key.Key4 }, System.Array.Empty<MouseButton>()),
        ("rune5", "РУНА 5",
            new[] { Key.Key5 }, System.Array.Empty<MouseButton>()),
   ("rune6", "РУНА 6",
            new[] { Key.Key6 }, System.Array.Empty<MouseButton>()),
        ("quiver1", "ЯЧЕЙКА 1",
    new[] { Key.Z }, System.Array.Empty<MouseButton>()),
        ("quiver2", "ЯЧЕЙКА 2",
            new[] { Key.X }, System.Array.Empty<MouseButton>()),
        ("quiver3", "ЯЧЕЙКА 3",
  new[] { Key.C }, System.Array.Empty<MouseButton>()),
   ("flush", "СБРОС РУН",
            new[] { Key.Backspace, Key.N }, System.Array.Empty<MouseButton>()),
        ("quickcast", "ПОВТОР ЗАКЛИНАНИЯ",
            new[] { Key.E }, new[] { MouseButton.Middle }),
    };


    private Panel _panel = default!;
    private SettingsStore _settings = default!;
    private Action? _onClose;

    /// <summary>
    /// Вернуть строку к штатным привязкам.
    ///
    /// Отдельный публичный метод нужен проверке сброса изнутри игры:
    /// нажать BACKSPACE на нужной строке без окна в фокусе нельзя,
 /// а ошибка тут стоила тихой потери ПКМ и стрелок у ходьбы.
    /// </summary>
    public void ResetRowAt(int row) => ResetRow(row);

    /// <summary>
    /// Список действий: имя в InputMap, подпись и штатные привязки.
    ///
    /// Отдаётся наружу для той же проверки сброса.
    /// </summary>
    public static (string Action, string Label)[] Actions()
    {
        var result = new (string, string)[Bindable.Length];
        for (int i = 0; i < Bindable.Length; i++) result[i] = (Bindable[i].Action, Bindable[i].Label);
        return result;
    }

    /// <summary>Строка, выбранная для переназначения.</summary>
    private int _row;

    /// <summary>
    /// Идёт ожидание нажатия.
    ///
    /// В этом состоянии любой ключ записывается, поэтому Escape тоже
    /// был бы записан - его приходится трактовать отдельно.
  /// </summary>
    private bool _listening;

    public bool IsOpen { get; private set; }

    public override void _Ready()
    {
        _panel = new Panel { Name = "Panel" };
        AddChild(_panel);
    }

    public void Setup(SettingsStore settings)
    {
        _settings = settings;
    }

    public void Open(Action onClose)
    {
        _held.Clear();
        foreach (Key key in new[] { Key.Enter, Key.Space, Key.Escape, Key.Up, Key.Down, Key.Left, Key.Right, Key.Backspace, Key.W, Key.A, Key.S, Key.D })
            if (Input.IsKeyPressed(key)) _held.Add(key);
        _row = 0;
        _listening = false;
        _onClose = onClose;
        IsOpen = true;
        _panel.Visible = true;
    }

    public void Close()
    {
        IsOpen = false;
        _panel.Visible = false;
        _listening = false;
        SaveBindings();
        _onClose?.Invoke();
        _onClose = null;
    }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;

        _panel.Configure(this, _row, _listening);
        ReadInput();
    }

    private void ReadInput()
    {
        // Пока идёт ожидание нажатия, клавиши не обрабатываются здесь:
        // их ловит _Input, потому что новая клавиша ещё нигде не
  // назначена и по назначениям не видна.
        if (_listening) return;

        if (Pressed(Key.Escape))
      {
            AudioHooks.UiBack?.Invoke();
 Close();
    return;
        }

        if (Pressed(Key.Down) || Pressed(Key.S)) SelectRow(_row + 1);
     else if (Pressed(Key.Up) || Pressed(Key.W)) SelectRow(_row - 1);
        else if (Pressed(Key.Enter) || Pressed(Key.Space)) BeginListening();
        else if (Pressed(Key.Backspace) || Pressed(Key.Delete)) ResetRow();
    }

    /// <summary>Сдвинуть выбранную строку по списку действий.</summary>
    private void SelectRow(int row)
    {
        int r = ((row % Bindable.Length) + Bindable.Length) % Bindable.Length;
        if (r == _row) return;

        _row = r;
        _listening = false;
        AudioHooks.UiMove?.Invoke();
    }

    /// <summary>
    /// Клавиша, нажатая в этом кадре.
    ///
    /// Ловится здесь, в <c>_Input</c>, а не через <c>IsKeyPressed</c>:
 /// новая клавиша ещё нигде не назначена, и по назначениям её не
    /// видно. Это единственный способ узнать, что нажато, когда оно
    /// раньше не использовалось.
 /// </summary>
    public override void _Input(InputEvent ev)
    {
        if (!IsOpen || !_listening) return;

        if (ev is not InputEventKey k || !k.Pressed) return;

        // Escape и пробел не записываются: экраном ими же
        // управляют.
        Key code = k.PhysicalKeycode != 0 ? k.PhysicalKeycode : k.Keycode;
        if (code is Key.Escape or Key.Space or Key.Enter or Key.KpEnter || k.Keycode is Key.Escape or Key.Space or Key.Enter or Key.KpEnter) return;

        _listening = false;
        Bind(_row, code);
    }

/// <summary>Начать ожидание новой клавиши для выбранной строки.</summary>
    private void BeginListening()
    {
        _listening = true;
        AudioHooks.UiSelect?.Invoke();
    }

    /// <summary>Назначить клавишу действию в строке.</summary>
private void Bind(int row, Key key)
    {
        if (row < 0 || row >= Bindable.Length) return;

        _listening = false;

        // Старые привязки заменяются, а не добавляются поверх. Иначе
        // у действия набиралось бы по клавише за каждое переназначение,
        // и через пять раз «рывок» откликался бы на пять разных
     // клавиш - случайно нажатая перехватывала бы действие.
   List<MouseButton> mouseButtons = MouseButtonsOf(Bindable[row].Action);

    InputMap.ActionEraseEvents(Bindable[row].Action);

  // Мышиные привязки возвращаются как были, клавиша добавляется
   // сверху. Так переназначение сброса рун на клавишу не стирает
      // правую кнопку, и действие работает по обоим.
      foreach (MouseButton mb in mouseButtons)
        {
        InputMap.ActionAddEvent(Bindable[row].Action, new InputEventMouseButton
         {
         ButtonIndex = mb,
            });
        }

        InputMap.ActionAddEvent(Bindable[row].Action, new InputEventKey
        {
            PhysicalKeycode = key,
  });

        AudioHooks.UiSelect?.Invoke();
    }

    /// <summary>
    /// Мышиные кнопки, назначенные действию.
    ///
    /// Собираются заранее: события переназначения стираются целиком,
 /// и без этого списка кнопка потерялась бы навсегда.
 /// </summary>
    private static List<MouseButton> MouseButtonsOf(string action)
    {
   List<MouseButton> result = new();

     foreach (InputEvent ev in InputMap.ActionGetEvents(action))
   {
      if (ev is InputEventMouseButton m) result.Add(m.ButtonIndex);
        }

        return result;
    }

    /// <summary>
    /// Вернуть действию клавиши по умолчанию.
    ///
    /// Возвращается не одна клавиша, а весь штатный набор: у ходьбы
 /// это буква и стрелка, у рывка - Пробел, Shift и ПКМ, у сброса
    /// рун - Backspace и N. Раньше здесь ставилась одна клавиша из
  /// таблицы, поэтому сброс ходьбы оставлял только «W» и убивал
 /// стрелки, а сброс рывка оставлял один Shift без ПКМ и Пробела -
/// действие продолжало существовать, но работало совсем не так, как
    /// до переназначения, и игрок не понимал, что сломалось.
    ///
/// Мышь в список тоже входит: этот экран ловит только клавиши, и
 /// откатить мышиную кнопку было нечем.
  /// </summary>
    private void ResetRow() => ResetRow(_row);

    private void ResetRow(int row)
    {
        if (row < 0 || row >= Bindable.Length) return;

        string action = Bindable[row].Action;

        // Стираются все привязки и возвращается исходное. Без этого
        // откатить неудачное переназначение можно было бы только
        // правкой файла руками.
        InputMap.ActionEraseEvents(action);

   foreach (MouseButton mb in Bindable[row].Mouse)
        {
     InputMap.ActionAddEvent(action, new InputEventMouseButton
  {
       ButtonIndex = mb,
            });
        }

        foreach (Key k in Bindable[row].Keys)
        {
      InputMap.ActionAddEvent(action, new InputEventKey
      {
   PhysicalKeycode = k,
            });
        }

        AudioHooks.UiBack?.Invoke();
    }



/// <summary>Записать привязки в настройки.</summary>
    private void SaveBindings()
    {
        for (int i = 0; i < Bindable.Length; i++)
        {
      string action = Bindable[i].Action;
      List<string> keys = new();

     foreach (InputEvent ev in InputMap.ActionGetEvents(action))
      {
     // Мышиные кнопки пишутся со смещением, иначе их коды не
         // отличить от кодов клавиш при чтении. У рывка есть и ПКМ,
    // и клавиши, и без этого ПКМ бы терялся при перезапуске.
        if (ev is InputEventMouseButton m) keys.Add(BindingCode.EncodeMouse(m.ButtonIndex).ToString());
       else if (ev is InputEventKey k)
              {
     keys.Add(((int)(k.PhysicalKeycode != 0 ? k.PhysicalKeycode : k.Keycode)).ToString());
   }
   }

   // Пустая строка означала бы «стереть события при загрузке», и
            // действие без клавиш (сброс рун - только ПКМ) после
            // перезапуска осталось бы вовсе без привязки.
       _settings.Bindings[action] = keys.Count > 0 ? string.Join(',', keys) : "-";
        }

        _settings.Save();
    }

    /// <summary>
    /// С какого кода начинается запись мышиной кнопки. То же
    /// смещение, что и при чтении в World.
 /// </summary>


    private readonly HashSet<Key> _held = new();

    /// <summary>Клавиша нажата именно сейчас, а не удерживается.</summary>
    private bool Pressed(Key key)
    {
        bool now = Input.IsKeyPressed(key);
        bool before = _held.Contains(key);

        if (now) _held.Add(key);
        else _held.Remove(key);

        return UiInput.Consume(key) || (now && !before);
    }

    /// <summary>
    /// Рисующий узел.
    ///
    /// Показываются две колонки: название действия и текущие клавиши.
    /// При ожидании нажатия строка целиком меняет вид - иначе не видно,
    /// что игра сейчас ждёт клавишу и любое нажатие будет записано.
 /// </summary>
    private partial class Panel : Node2D
    {
   private Font _font = default!;
        private KeyBindScreen? _screen;
        private int _row;
    private bool _listening;

        public override void _Ready()
        {
   _font = ThemeDB.FallbackFont;
        }

        public void Configure(KeyBindScreen screen, int row, bool listening)
        {
  _screen = screen;
            _row = row;
       _listening = listening;
            QueueRedraw();

     Vector2 window = GetViewport().GetVisibleRect().Size;
            float fit = GameMath.UniformUiScale(window.X, window.Y);
        Scale = new GVector2(fit, fit);
        }

        public override void _Process(double delta) => QueueRedraw();

        public override void _Draw()
        {
            if (_screen is null) return;

            DrawRect(new Rect2(0f, 0f, 960f, 540f), GameMath.Argb(238, 8, 7, 14));
            CursedUi.Frame(this, new Rect2(24, 10, 912, 516), edge: 18);

Centered("КЛАВИШИ", 40f, Palette.Paper, 30);
      Centered("UP/DOWN - СТРОКА    ENTER - НАЗНАТЬ ПРИВЯЗКУ    " +
       "BACKSPACE - СБРОС    ESC - НАЗАД", 64f, Palette.Muted, 10);

      DrawRows();

     if (_listening)
   {
       Centered("НАЖМИ КЛАВИШУ...    ESC - ОТМЕНА", 508f, Palette.Flow, 14);
        }
        }

   private void DrawRows()
        {
    var all = KeyBindScreen.Bindable;
       const float rowH = 24f;
            float y = 96f;

     for (int i = 0; i < all.Length; i++)
      {
             bool active = i == _row;
       bool listening = active && _listening;

     if (active)
       {
  DrawRect(new Rect2(300f, y - 13f, 360f, rowH - 3f),
     listening ? GameMath.Argb(70, 226, 74, 92) : GameMath.Argb(54, 150, 130, 255));
        }

       Color color = listening ? Palette.Health : active ? Palette.Flow : Palette.Paper;

      Text(all[i].Label, 316f, y, color, 13);

      // Клавиши показываются справа: без них не видно, что стоит на
    // действии сейчас.
     Text(CurrentKeys(all[i].Action), 566f, y,
    listening ? Palette.Health : Palette.Muted, 11);

         y += rowH;
    }
        }

/// <summary>
        /// Привязки действия через запятую.
        ///
        /// Помимо клавиш показываются и кнопки мыши: сброс рун стоит на
        /// правой кнопке, и прочерк смотрелся бы как «не назначено».
        /// </summary>
        private static string CurrentKeys(string action)
   {
   List<string> names = new();

            foreach (InputEvent ev in InputMap.ActionGetEvents(action))
   {
       switch (ev)
    {
            case InputEventKey k:
           names.Add(KeyName(k.PhysicalKeycode != 0 ? k.PhysicalKeycode : k.Keycode));
     break;

                case InputEventMouseButton m:
     names.Add(MouseName(m.ButtonIndex));
    break;
        }
   }

    return names.Count == 0 ? "-" : string.Join(", ", names);
        }

  /// <summary>Понятное имя кнопки мыши.</summary>
        private static string MouseName(MouseButton b) => b switch
        {
       MouseButton.Left => "ЛКМ",
            MouseButton.Right => "ПКМ",
            MouseButton.Middle => "СКМ",
     _ => b.ToString(),
        };

        /// <summary>
        /// Понятное имя клавиши.
        ///
        /// Без этого в настройках было бы «Key 90» вместо «Z».
        /// </summary>
        private static string KeyName(Key key)
        {
            string n = key.ToString();
            return n.StartsWith("Key", StringComparison.Ordinal) ? n[3..] : n;
        }

        private void Centered(string s, float y, Color c, int size)
  {
     float w = _font.GetStringSize(s, HorizontalAlignment.Left, -1, size).X;
            DrawString(_font, new GVector2(480f - w * 0.5f, y), s,
    HorizontalAlignment.Left, -1, size, c);
        }

        private void Text(string s, float x, float y, Color c, int size)
   {
       DrawString(_font, new GVector2(x, y), s, HorizontalAlignment.Left, -1, size, c);
        }
    }
}
