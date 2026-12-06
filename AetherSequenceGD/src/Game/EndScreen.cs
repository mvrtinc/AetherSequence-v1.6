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

  // Затемнение чуть слабее, чем у меню: за ним видно пещеру, и это
            // часть ощущения финала - забег только что закончился.
            DrawRect(new Rect2(0f, 0f, 960f, 540f), GameMath.Argb(200, 8, 7, 14));

        const float x = 330f;

        // Панель подстраивается под длину таблицы. Новые строки итогов
        // (урон, карты, рекорд, техника) удлинили её, и при неизменном
        // шаге подсказки внизу уезжали на слоты колчана. Старт не
        // двигается - заголовок тогда налезает на тёмный HUD сверху,
        // и меняется только шаг, который реально не помещался.
        bool longTable = _stats.Rows.Count > 8;
   float y = 96f;
        float rowStep = longTable ? 21f : 24f;
        float hintGap = longTable ? 26f : 30f;

      Color title = _won ? Palette.Gold : Palette.Health;
        Text(_stats.Title, x, y, title, 34);
   y += 30f;

   Text(_stats.Subtitle, x, y, Palette.Muted, 13);
      y += 48f;

   // Две колонки: метка слева, значение справа. Таблица читается
// взглядом сверху вниз, а не по строкам вперемешку.
    const float labelX = x;
        const float valueRight = x + 300f;

        foreach ((string label, string value) in _stats.Rows)
     {
            Text(label, labelX, y, Palette.Muted, 13);

    float w = _font.GetStringSize(value, HorizontalAlignment.Left, -1, 15).X;
     Text(value, valueRight - w, y, Palette.Paper, 15);

    y += rowStep;
      }

    y += hintGap;
        Text("R или ВВОД - ЕЩЁ РАЗ", x, y, Palette.Flow, 13);
      y += 22f;
   Text("ESC - В МЕНЮ", x, y, Palette.Muted, 13);
        }

        private void Text(string s, float x, float y, Color c, int size)
        {
            DrawString(_font, new GVector2(x, y), s, HorizontalAlignment.Left, -1, size, c);
    }
    }
}