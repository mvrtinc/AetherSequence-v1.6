#nullable enable
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Core;
using AetherSequence.Entities;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;

namespace AetherSequence.Game;

/// <summary>
/// Экран экипировки колчана.
///
/// Открывается из настроек и из паузы. Три ячейки и список из 18
/// приёмов: выбираешь ячейку стрелками вверх-вниз, приём -
/// влево-вправо или Enter.
///
/// Раньше колчан был зашит на ПРОБОЙ, ЗАЛП и БЫСТРЫЙ, и изменить его
/// было нечем: 14 из 18 приёмов нельзя было получить в игру вообще.
///
/// Как и остальные экраны, это CanvasLayer с рисующим узлом внутри:
/// у CanvasLayer нет <c>_Draw</c>, а слой нужен, чтобы панель не ехала
/// с камерой.
/// </summary>
internal sealed partial class QuiverScreen : CanvasLayer
{
    private Panel _panel = default!;
    private PlayerLogic _player = default!;
    private SettingsStore _settings = default!;

    /// <summary>Редактируемая ячейка: 0, 1 или 2.</summary>
    private int _slot;

    /// <summary>Индекс приёма, выбранный для просмотра.</summary>
    private int _technique;

    /// <summary>Что делать при закрытии: сохранить состав.</summary>
    private Action? _onClose;

    public bool IsOpen { get; private set; }

    public override void _Ready()
    {
        _panel = new Panel { Name = "Panel" };
        AddChild(_panel);
    }

    public void Setup(PlayerLogic player, SettingsStore settings)
    {
        _player = player;
        _settings = settings;
    }

    /// <summary>
    /// Открыть экран.
    ///
    /// Просмотр начинается с приёма в активной ячейке, а не с первого:
    /// игрок открывает экран, чтобы поменять то, чем сейчас стреляет,
    /// и начинать с чужого приёма было бы лишним шагом.
    /// </summary>
    public void Open(Action onClose)
    {
        _held.Clear();
        foreach (Key key in new[] { Key.Enter, Key.Space, Key.Escape, Key.Up, Key.Down, Key.Left, Key.Right, Key.Backspace, Key.W, Key.A, Key.S, Key.D })
            if (Input.IsKeyPressed(key)) _held.Add(key);
        _slot = _player.QuiverSlot;
        _technique = _player.Quiver[_slot];
        _onClose = onClose;
        IsOpen = true;
        _panel.Visible = true;
    }

    public void Close()
    {
        IsOpen = false;
        _panel.Visible = false;
        Save();
        _onClose?.Invoke();
        _onClose = null;
    }

    /// <summary>
    /// Записать состав в настройки.
    ///
    /// Колчан переживает перезапуск, иначе каждый забег начинался бы
    /// с заводского набора, а выбранное игроком пропадало бы.
    /// </summary>
    public void Save()
    {
        for (int i = 0; i < 3; i++) _settings.Quiver[i] = _player.Quiver[i];
        _settings.Save();
    }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;

        _panel.Configure(this, _slot, _technique);
        ReadInput();
    }

    private void ReadInput()
    {
        if (Pressed(Key.Escape))
        {
            AudioHooks.UiBack?.Invoke();
            Close();
            return;
        }

        // Ячейка: вверх-вниз. Приём: влево-вправо. Так список приёмов
        // прокручивается, не выходя из экрана.
        if (Pressed(Key.Down) || Pressed(Key.S)) SelectSlot(_slot + 1);
        else if (Pressed(Key.Up) || Pressed(Key.W)) SelectSlot(_slot - 1);
        else if (Pressed(Key.Right) || Pressed(Key.D)) SelectTechnique(1);
        else if (Pressed(Key.Left) || Pressed(Key.A)) SelectTechnique(-1);
        else if (Pressed(Key.Enter) || Pressed(Key.Space)) Equip();
    }

    /// <summary>Сменить редактируемую ячейку и показать её приём.</summary>
    private void SelectSlot(int slot)
    {
        int s = ((slot % 3) + 3) % 3;
        if (s == _slot) return;

        _slot = s;
        _technique = _player.Quiver[s];
        AudioHooks.UiMove?.Invoke();
    }

    /// <summary>Сменить выбранный приём в списке.</summary>
    private void SelectTechnique(int direction)
    {
        int t = ((_technique + direction) % TechniqueSet.Count + TechniqueSet.Count) % TechniqueSet.Count;
        if (t == _technique) return;

        _technique = t;
        AudioHooks.UiMove?.Invoke();
    }

    /// <summary>Поставить выбранный приём в редактируемую ячейку.</summary>
    private void Equip()
    {
        _player.SetQuiverSlot(_slot, _technique);
        AudioHooks.UiSelect?.Invoke();
    }

    private readonly HashSet<Key> _held = new();

    /// <summary>
    /// Клавиша нажата именно сейчас.
 ///
    /// То же, что и в меню: нажатие отличается от удержания, иначе
    /// список прокручивался бы сам, пока клавиша зажата.
    /// </summary>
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
    /// Слева три ячейки колчана, справа список приёмов с описанием
    /// выбранного. Список прокручивается, если он не помещается: 18
    /// приёмов на один экран не влезают, и нижние были бы недоступны.
 /// </summary>
    private partial class Panel : Node2D
    {
        private const float RowH = 17f;

        private Font _font = default!;
        private QuiverScreen? _screen;
        private int _slot;
        private int _technique;

        public override void _Ready()
        {
            _font = ThemeDB.FallbackFont;
        }

        public void Configure(QuiverScreen screen, int slot, int technique)
        {
            _screen = screen;
            _slot = slot;
            _technique = technique;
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

// Заголовок ниже, чем кажется нужным: над ним полосы HUD
      // игрока, и текст налезал бы прямо на них.
            Centered("ЭФИРНЫЙ КОЛЧАН", 34f, Palette.Paper, 30);
     Centered("UP/DOWN - ЯЧЕЙКА    ВЛЕВО/ВПРАВО - ПРИЁМ    " +
       "ENTER - ВЗЯТЬ    ESC - НАЗАД", 56f, Palette.Muted, 10);

            DrawSlots();
            DrawTechniques();

            PlayerLogic p = _screen._player;
            TechniqueDef t = TechniqueSet.Get(_technique);
            Centered(t.Desc, 512f, Palette.Flow, 12);
        }

        /// <summary>Три ячейки колчана: текущая выбрана, остальные видны.</summary>
        private void DrawSlots()
        {
            PlayerLogic p = _screen!._player;

            for (int i = 0; i < 3; i++)
            {
float y = 104f + i * 92f;
    Rect2 box = new(60f, y, 220f, 78f);

                bool editing = i == _slot;
                Color edge = editing ? Palette.Flow : Palette.PanelEdge;

                DrawRect(box, GameMath.Argb(200, 14, 12, 24));
                DrawRect(box, edge, false, editing ? 2f : 1f);

                TechniqueDef t = TechniqueSet.Get(p.Quiver[i]);

                Text(t.Name, 74f, y + 26f, editing ? Palette.Paper : Palette.Muted, 14);
                Text($"ЯЧЕЙКА {i + 1}   (ZXC)", 74f, y + 44f, Palette.Muted, 9);

                // Стрелки показывают, что приём в этой ячейке можно
                // менять прямо сейчас.
                if (editing)
                {
                    DrawTriangle(262f, y + 39f, -1, Palette.Flow);
                    DrawTriangle(300f, y + 39f, 1, Palette.Flow);
                }
            }
        }

        /// <summary>Список приёмов с прокруткой.</summary>
        private void DrawTechniques()
        {
            Rect2 area = new(340f, 82f, 560f, 414f);
            DrawRect(area, GameMath.Argb(180, 10, 9, 18));
            DrawRect(area, Palette.PanelEdge, false, 1f);

            // Список центрируется на выбранном приёме: иначе
            // выбранный был бы внизу и не виден без прокрутки.
            int first = _technique - 6;
            first = Math.Clamp(first, 0, Math.Max(0, TechniqueSet.Count - 13));

            for (int i = 0; i < 13; i++)
            {
                int index = first + i;
                if (index >= TechniqueSet.Count) break;

                float y = area.Position.Y + 22f + i * RowH;
                TechniqueDef t = TechniqueSet.Get(index);
                bool active = index == _technique;

                if (active)
                {
                    DrawRect(new Rect2(area.Position.X + 6f, y - 11f, area.Size.X - 12f, RowH),
      GameMath.Argb(54, 150, 130, 255));
                }

                Text($"{index + 1,2}", area.Position.X + 16f, y,
                 active ? Palette.Flow : Palette.Muted, 11);
                Text(t.Name, area.Position.X + 46f, y,
              active ? Palette.Flow : Palette.Paper, 12);

                if (active) Text("ВЗЯТЬ", area.Position.X + area.Size.X - 58f, y, Palette.Flow, 10);
            }

            // Полоса прокрутки: показывает, что список не помещается.
            float barX = area.Position.X + area.Size.X - 6f;
            DrawRect(new Rect2(barX, area.Position.Y + 4f, 3f, area.Size.Y - 8f),
     GameMath.Argb(80, 96, 90, 120));

            float span = MathF.Max(1f, TechniqueSet.Count - 13);
            float pos = (first / span) * (area.Size.Y - 24f);
            DrawRect(new Rect2(barX, area.Position.Y + 4f + pos, 3f, 20f), Palette.PanelEdge);
        }

        private void DrawTriangle(float x, float y, int dir, Color c)
        {
            float[] p = dir < 0
                ? new[] { x + 4f, y - 5f, x + 4f, y + 5f, x - 4f, y }
                : new[] { x - 4f, y - 5f, x - 4f, y + 5f, x + 4f, y };

            DrawColoredPolygon(new GVector2[]
            {
                new(p[0], p[1]),
     new(p[2], p[3]),
   new(p[4], p[5]),
        }, c);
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