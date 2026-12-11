#nullable enable
using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;
using Vector2 = System.Numerics.Vector2;

namespace AetherSequence.Game;

/// <summary>
/// Финальный экран забега.
///
/// Показывается один раз - когда забег кончился победой или смертью.
/// Показывает не пустую таблицу, а то, что игрок сделал: глубину,
/// убийства, счёт, лучшую серию попаданий и время. Пустой экран
/// «вы умерли» ничего не говорит и не за что цепляться в следующий
/// забег.
///
/// Как и остальные экраны, это CanvasLayer с рисующим узлом внутри:
/// у CanvasLayer нет <c>_Draw</c>.
/// </summary>
internal sealed partial class EndScreen : CanvasLayer
{
    private Panel _panel = default!;
    private GameLogic _sim = default!;
    private bool _shown;

    /// <summary>Пункт, выбранный на экране: «ещё раз» или «в меню».</summary>
    private Action? _onRestart;

    private Action? _onMenu;

    public bool IsOpen { get; private set; }

    public override void _Ready()
    {
        _panel = new Panel { Name = "Panel" };
        AddChild(_panel);
    }

    public void Setup(GameLogic sim)
    {
     _sim = sim;
    }

    /// <summary>
    /// Появиться, если забег кончился.
 ///
    /// Проверка состояния внутри, а не снаружи: экран опрашивается
  /// каждый кадр, и держать эту проверку в <c>World</c> значило бы
    /// повторять её в трёх местах.
    /// </summary>
  public void Refresh()
    {
        if (_sim is null) return;

    bool over = _sim.State == GameState.GameOver || _sim.State == GameState.Victory;

        // Один раз: состояние остаётся конечным и после смерти, и
        // экран не должен перерисовываться и переигрывать звук.
   if (!over || _shown) return;

        _shown = true;
        IsOpen = true;
        _settleFrames = 1;
        _awaitKeyRelease = true;
        _held.Clear();
        foreach (Key key in new[] { Key.R, Key.Enter, Key.Space, Key.Escape })
        {
            if (Input.IsKeyPressed(key)) _held.Add(key);
            UiInput.Consume(key);
        }
        _pointerDown = -1;
        _panel.Visible = true;

        AudioSystem? audio = FindAudio();
        if (audio is not null)
     {
  if (_sim.State == GameState.Victory) audio.Play(Sfx.Victory);
       else audio.Play(Sfx.Death);
            audio.StopMusic();
   }
    }

    public void Close()
    {
        IsOpen = false;
        _pointerDown = -1;
        _panel.Visible = false;
    }

    /// <summary>
    /// Подписки на кнопки экрана.
 ///
 /// Задаются снаружи, потому что перезапуск забега и выход в меню -
    /// это дело <c>World</c>: он владеет симуляцией и сценой.
    /// </summary>
    public void Bind(Action onRestart, Action onMenu)
    {
  _onRestart = onRestart;
        _onMenu = onMenu;
    }

    public override void _Process(double delta)
    {
        if (!IsOpen) return;

  _panel.Show(Stats.Collect(_sim), _sim.State == GameState.Victory);
        // Input.ParseInputEvent and native input can reach UiInput after Refresh.
        // Drain the opening frame, then require release of any gameplay key.
        if (_settleFrames > 0 || _awaitKeyRelease)
        {
            if (_settleFrames > 0) _settleFrames--;
            else if (!ResultKeys.Any(k => Input.IsKeyPressed(k) || Input.IsPhysicalKeyPressed(k)))
            {
                _awaitKeyRelease = false;
                _held.Clear();
            }
            foreach (Key key in ResultKeys) UiInput.Consume(key);
            return;
        }

// Нажатия отслеживаются напрямую: встроенные ui_accept и ui_cancel на
   // этой машине срабатывали через раз, и экран выглядел сломанным.
        // Проверка именно на нажатие - при удержании клавиши ввод
     // срабатывал бы каждый кадр.
        if (Pressed(Key.Escape))
     {
  AudioSystem? audio = FindAudio();
       audio?.Ui(Sfx.UiBack);
        _onMenu?.Invoke();
            return;
        }

        if (Pressed(Key.R) || Pressed(Key.Enter) || Pressed(Key.Space))
     {
   AudioSystem? a = FindAudio();
         a?.Ui(Sfx.UiSelect);
      _onRestart?.Invoke();
        }
    }

    /// <summary>Клавиши, зажатые в прошлом кадре.</summary>
    private static readonly Key[] ResultKeys = { Key.R, Key.Enter, Key.Space, Key.Escape };
    private int _settleFrames;
    private bool _awaitKeyRelease;
    private int _pointerDown = -1;
    public override void _Input(InputEvent ev)
    {
        if (!IsOpen) return;
        GVector2 pos;
        if (ev is InputEventMouseMotion motion) pos = motion.Position / _panel.Scale;
        else if (ev is InputEventMouseButton mouse) pos = mouse.Position / _panel.Scale;
        else return;
        int hit = new Rect2(322,448,230,34).HasPoint(pos) ? 0 : new Rect2(566,448,230,34).HasPoint(pos) ? 1 : -1;
        if (ev is not InputEventMouseButton button || button.ButtonIndex != MouseButton.Left)
        { _panel.Pointer(hit, _pointerDown); return; }
        if (button.Pressed) { _pointerDown = hit; _panel.Pointer(hit, hit); return; }
        int down = _pointerDown; _pointerDown = -1; _panel.Pointer(hit, -1);
        if (hit < 0 || hit != down) return;
        GetViewport().SetInputAsHandled();
        if (hit == 0) _onRestart?.Invoke(); else _onMenu?.Invoke();
    }

    private readonly HashSet<Key> _held = new();

    /// <summary>
    /// Клавиша нажата именно сейчас.
    ///
 /// Состояние прошлого кадра запоминается здесь же: сравнивать не с
    /// чем, а без сравнения удержание превращало бы ввод в автоповтор.
    /// </summary>
private bool Pressed(Key key)
    {
        bool now = Input.IsKeyPressed(key);

   // Contains, а не Remove с последующим Add: ключ возвращался бы в
        // множество в том же кадре, и Remove на следующем всегда находил
     // его. Тогда before истинно постоянно, и нажатие не отличалось
        // от удержания - экран не реагировал на клавиши.
        bool before = _held.Contains(key);

        if (now) _held.Add(key);
    else _held.Remove(key);

        return UiInput.Consume(key) || (now && !before);
    }

    private AudioSystem? FindAudio()
    {
        Node? n = GetTree().CurrentScene;
        while (n is not null)
        {
   foreach (Node child in n.GetChildren())
      {
      if (child is AudioSystem a) return a;
    }

            n = n.GetParent();
        }

        return null;
    }

    /// <summary>
    /// Итоги забега.
    ///
    /// Собираются один раз при показе: пока экран открыт, значения уже
    /// не меняются, а читать их каждый кадр незачем.
    /// </summary>
    private sealed class Stats
    {
        public string Title = string.Empty;
     public string Subtitle = string.Empty;
        public readonly List<(string Label, string Value)> Rows = new();

        public static Stats Collect(GameLogic sim)
     {
   PlayerLogic p = sim.Player;
            bool won = sim.State == GameState.Victory;

    Stats s = new()
         {
 Title = won ? "ПОБЕДА" : "ПОГИБ",
        Subtitle = won
     ? $"ПЕЩЕРА ПРОЙДЕНА ДО КОНЦА, ГЛУБИНА {GameLogic.FinalDepth}"
                : $"ПАЛ НА ГЛУБИНЕ {sim.Depth} ИЗ {GameLogic.FinalDepth}",
   };

  s.Rows.Add(("КЛАСС", CharacterClasses.Name(p.Class)));
            s.Rows.Add(("УРОВЕНЬ", p.Level.ToString()));
   s.Rows.Add(("ГЛУБИНА", $"{sim.Depth} из {GameLogic.FinalDepth}"));
      s.Rows.Add(("УБИТО", sim.Kills.ToString()));
    s.Rows.Add(("ОЧКИ", sim.Score.ToString()));

            // Реальные данные забега: урон считается по убранному здоровью
            // врагов, карты - по фактическим взятиям. Ничего не собирается
            // отдельно ради экрана - счётчики идут в логике с первого кадра.
            s.Rows.Add(("УРОН", ((int)MathF.Round(sim.DamageDealt)).ToString()));
            s.Rows.Add(("КАРТ ВЗЯТО", sim.UpgradesTaken.ToString()));

    if (p.Class == PlayerClass.Archer && p.BestStreak > 0)
       {
                s.Rows.Add(("ЛУЧШАЯ СЕРИЯ", p.BestStreak.ToString()));
}

            // Лучшая техника - та, которой стреляли чаще всего. Строка
            // только для стрелка: у мага счётчик колчана пуст, и пустая
            // строка ничего бы не сообщила.
            string technique = BestTechnique(p);
            if (technique.Length > 0)
            {
                s.Rows.Add(("ЛУЧШАЯ ТЕХНИКА", technique));
            }

    s.Rows.Add(("ВРЕМЯ", FormatTime(sim.Elapsed)));

     return s;
}

        /// <summary>Техника с наибольшим числом выстрелов и её счёт, либо пустая строка.</summary>
        private static string BestTechnique(PlayerLogic p)
        {
            int bestIndex = -1;
            int bestCount = 0;

            foreach ((int index, int count) in p.TechniqueShots)
            {
                if (count <= bestCount) continue;
                bestCount = count;
                bestIndex = index;
            }

            if (bestIndex < 0 || bestCount <= 0) return string.Empty;

            return $"{TechniqueSet.Name(bestIndex)} ({bestCount})";
        }

        /// <summary>Время забега в виде чч:мм:сс.</summary>
    private static string FormatTime(float seconds)
    {
        int total = (int)seconds;
      return $"{(int)(total / 3600f)}:{(total / 60 % 60):00}:{total % 60:00}";
     }
    }

    private sealed partial class Panel : Node2D
    {
        private Font _font = default!;
        private Stats? _stats;
        private bool _won;
        private int _hover = -1, _pressed = -1;
        internal void Pointer(int hover, int pressed) { _hover = hover; _pressed = pressed; QueueRedraw(); }

        public override void _Ready()
        {
    _font = ThemeDB.FallbackFont;

   GVector2 window = GetViewport().GetVisibleRect().Size;
    float fit = GameMath.UniformUiScale(window.X, window.Y);
        Scale = new GVector2(fit, fit);
        }

        public void Show(Stats stats, bool won)
        {
 _stats = stats;
        _won = won;
            QueueRedraw();
        }

public override void _Draw()
     {
            if (_stats is null) return;
            GVector2 view = GetViewport().GetVisibleRect().Size;
            float fit = GameMath.UniformUiScale(view.X, view.Y);
            Scale = GVector2.One * fit;
            DrawRect(new Rect2(0,0,960,540), new Color(.02f,.025f,.035f,.98f));
            CursedUi.Image(this, new Rect2(0,0,960,540), "gates/background", new Color(.2f,.22f,.24f,.5f));
            CursedUi.Frame(this, new Rect2(142,36,676,462), edge:22);
            Color accent = _won ? CursedUi.Gold : new Color(.8f,.25f,.25f);
            float titleWidth = _font.GetStringSize(_stats.Title, fontSize:32).X;
            Text(_stats.Title,480-titleWidth/2,85,accent,32);
            float subWidth = _font.GetStringSize(_stats.Subtitle,fontSize:11).X;
            Text(_stats.Subtitle,480-subWidth/2,111,CursedUi.Muted,11);
            string cls = _stats.Rows[0].Value.ToUpperInvariant();
            string hero = cls.Contains("САМУРАЙ") ? "samurai" : cls.Contains("МАГ") ? "mage" : "archer";
            CursedUi.Image(this,new Rect2(158,180,190,190),"gates/"+hero+"_0",new Color(1,1,1,_won?1f:.7f));
            CursedUi.Image(this,new Rect2(207,132,72,72),"cursed/icon-"+(_won?"light":"dark"));
            DrawLine(new GVector2(358,137),new GVector2(358,423),new Color(.4f,.3f,.16f,.6f));
            float y=153;
            foreach ((string label,string value) in _stats.Rows)
            {
                DrawLine(new GVector2(383,y+8),new GVector2(783,y+8),new Color(.24f,.25f,.24f,.3f));
                Text(label,386,y,CursedUi.Muted,11);
                int size=13;
                while(size>9 && _font.GetStringSize(value,fontSize:size).X>220)size--;
                float width=_font.GetStringSize(value,fontSize:size).X;
                Text(value,782-width,y,CursedUi.Paper,size);
                y+=24;
            }
            CursedUi.Image(this,new Rect2(322,448 + (_pressed == 0 ? 1 : 0),230,34),"gates/button_" + (_pressed == 0 ? "pressed" : _hover == 0 ? "hover" : "normal"));
            CursedUi.Image(this,new Rect2(566,448 + (_pressed == 1 ? 1 : 0),230,34),"gates/button_" + (_pressed == 1 ? "pressed" : _hover == 1 ? "hover" : "normal"));
            Text("ЕЩЁ РАЗ  [R / ENTER]",347,469,CursedUi.Gold,11);
            Text("В МЕНЮ  [ESC]",616,469,CursedUi.Paper,11);
        }

        private void Text(string s, float x, float y, Color c, int size)
        {
            DrawString(_font, new GVector2(x, y), s, HorizontalAlignment.Left, -1, size, c);
    }
    }
}
