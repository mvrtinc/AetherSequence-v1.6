using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Core;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;

namespace AetherSequence.Game;

/// <summary>
/// Диалог подтверждения выхода в главное меню.
///
/// Существует из-за одной простой вещи: пункт «В МЕНЮ» стоит прямо
/// в паузе, рядом с «ПРОДОЛЖИТЬ», и стоит он на первом месте рядом
/// со стрелками. Без подтверждения одно нажатие вверх и Enter
/// сбрасывало забег целиком — вместе с глубиной, убийствами и
/// картами в руках.
///
/// Отдельный экран, а не ещё один пункт меню, потому что диалог
/// перехватывает весь ввод: пока он открыт, пауза не реагирует ни на
/// стрелки, ни на Escape.
/// </summary>
internal sealed partial class ConfirmScreen : CanvasLayer
{
    /// <summary>Открыт ли диалог.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Выбранная строка: 0 - выйти, 1 - отмена.</summary>
    private int _row = 1;

    private Action? _onYes;
    private Action? _onNo;

    private PartialPanel _panel = null!;

    public ConfirmScreen()
    {
        Name = "ConfirmScreen";
        Layer = 45;
    }

    public override void _Ready()
    {
// Панель лежит в том же слое: диалог рисуется поверх меню
        // паузы, а не вместо него.
        _panel = new PartialPanel { Name = "Panel", ZIndex = 1 };
        AddChild(_panel);
    }

    /// <summary>
    /// Показать диалог.
    ///
    /// Курсор изначально на отмене. Подтверждение по умолчанию -
    /// самый дорогой способ потерять забег, и ставить его на первой
    /// строке значило бы подталкивать к промаху.
    /// </summary>
    public void Open(Action onYes, Action onNo)
    {
        _onYes = onYes;
        _onNo = onNo;
        _row = 1;
        _wasEnter = Input.IsKeyPressed(Key.Enter);
        _wasEscape = Input.IsKeyPressed(Key.Escape);
        IsOpen = true;
        _pointerDown = -1;
        Visible = true;

        AudioHooks.UiSelect?.Invoke();
    }

    public void Close()
    {
        IsOpen = false;
        Visible = false;
        _onYes = null;
        _onNo = null;
    }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;

        _panel?.Configure(this, _row);
        ReadInput();
    }

private void ReadInput()
    {
        // Стрелки вверх-вниз идут через действие move_up/move_down:
        // они уже настроены на обе раскладки, отдельно опрашивать W и S
        // незачем.
        if (Input.IsActionJustPressed("move_up"))
        {
      _row = 0;
    AudioHooks.UiMove?.Invoke();
            return;
        }

      if (Input.IsActionJustPressed("move_down"))
   {
     _row = 1;
       AudioHooks.UiMove?.Invoke();
            return;
  }

     // Enter подтверждает. Пробел намеренно не подтверждает: в
        // игре он рывок, и одно нажатие в диалоге не должно
        // отправлять игрока в забег из пункта паузы.
        if (Pressed(Key.Enter))
        {
    Accept();
            return;
        }

        // Escape отменяет. Фронт нажатия обязателен: без него
        // удержание ESC отменяло бы диалог каждый кадр.
   if (Pressed(Key.Escape))
        {
   Cancel();
        }
    }

    private int _pointerDown = -1;
    public override void _Input(InputEvent ev)
    {
        if (!IsOpen) return;
        Vector2 pos;
        float fit = GameMath.UniformUiScale(GetViewport().GetVisibleRect().Size.X, GetViewport().GetVisibleRect().Size.Y);
        if (ev is InputEventMouseMotion motion) pos = motion.Position / fit;
        else if (ev is InputEventMouseButton mouse) pos = mouse.Position / fit;
        else return;
        int hit = new Rect2(404,236,152,22).HasPoint(pos) ? 0 : new Rect2(404,258,152,22).HasPoint(pos) ? 1 : -1;
        if (hit >= 0) _row = hit;
        if (ev is not InputEventMouseButton button || button.ButtonIndex != MouseButton.Left) return;
        if (button.Pressed) { _pointerDown = hit; return; }
        int down = _pointerDown; _pointerDown = -1;
        if (hit < 0 || hit != down) return;
        GetViewport().SetInputAsHandled();
        if (hit == 0) Accept(); else Cancel();
    }

    private bool _wasEnter;
    private bool _wasEscape;

    private static bool Pressed(Key key, ref bool was)
    {
 bool now = Input.IsKeyPressed(key);
    bool before = was;
        was = now;

        return UiInput.Consume(key) || (now && !before);
    }

    private bool Pressed(Key key)
    {
        if (key == Key.Enter) return Pressed(key, ref _wasEnter);
        return Pressed(key, ref _wasEscape);
    }

    private void Accept()
    {
        Action? yes = _onYes;
        Close();
        yes?.Invoke();
    }

    private void Cancel()
    {
        Action? no = _onNo;
        Close();
        AudioHooks.UiBack?.Invoke();
        no?.Invoke();
    }

    /// <summary>Рисующая часть диалога.</summary>
    private partial class PartialPanel : Node2D
    {
  private ConfirmScreen _screen = null!;
        private Font _font = null!;

public void Configure(ConfirmScreen screen, int row)
        {
 _screen = screen;
  _row = row;

     if (_font is null)
  {
                _font = ThemeDB.FallbackFont;
      }

// Масштаб под окно. Без этого диалог рисовался в координатах
     // 960x540 один к одному и занимал четверть экрана: вёрстка
    // считается в игровом кадре, а окно вдвое шире.
      //
  // Одна величина на обе оси, иначе в окне не 16:9 диалог
  // растягивался бы. См. GameMath.UniformUiScale.
  Vector2 window = GetViewport().GetVisibleRect().Size;
        float fit = GameMath.UniformUiScale(window.X, window.Y, ViewW, ViewH);
        Scale = new GVector2(fit, fit);

  QueueRedraw();
    }

  private int _row;

        public override void _Draw()
        {
            if (_screen is null || _font is null) return;

  // Затемнение поверх меню: диалог читается как окно поверх окна,
    // а не как ещё один пункт списка.
        DrawRect(new Rect2(0f, 0f, ViewW, ViewH), GameMath.Argb(215, 6, 5, 10));

   Rect2 box = new(348f, 168f, 264f, 128f);
            CursedUi.Frame(this, box, edge: 14);

    Text("ВЫЙТИ В ГЛАВНОЕ МЕНЮ?", new GVector2(ViewW * 0.5f, 196f), Palette.Paper, 15);
         Text("ЗАБЕГ БУДЕТ ПОТЕРЯН", new GVector2(ViewW * 0.5f, 220f), Palette.Muted, 11);

            DrawChoice("ВЫЙТИ", 250f, _row == 0);
            DrawChoice("ОТМЕНА", 272f, _row == 1);
        }

        private void DrawChoice(string label, float y, bool selected)
    {
float x = ViewW * 0.5f;
   float width = _font!.GetStringSize(label, HorizontalAlignment.Left, -1, 14).X;

            CursedUi.Image(this, new Rect2(404, y-14, 152, 22), "gates/button_" + (selected ? "hover" : "normal"));

  Text(label, new GVector2(x, y), selected ? Palette.Flow : Palette.Paper, 14);
        }

        private void Text(string value, GVector2 at, Color color, int size)
      {
  float width = _font!.GetStringSize(value, HorizontalAlignment.Left, -1, size).X;
        at.X -= width * 0.5f;
       DrawString(_font, at + new GVector2(1f, 1f), value, HorizontalAlignment.Left, -1, size,
     GameMath.Argb(190, 0, 0, 0));
      DrawString(_font, at, value,
         HorizontalAlignment.Left, -1, size, color);
      }

  private const float ViewW = 960f;
    private const float ViewH = 540f;
    }
}
