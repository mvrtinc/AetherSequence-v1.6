using AetherSequence.Art;
using AetherSequence.Core;
using AetherSequence.Progression;
using AetherSequence.Simulation;
using Godot;
using Color = Godot.Color;
using GVector2 = Godot.Vector2;

namespace AetherSequence.Game;

/// <summary>
/// Экран выбора карты.
///
/// Появляется, когда игрок набирает уровень, и снимает паузу: мир стоит,
/// пока выбор не сделан. Это вынужденно - карта меняет числа игрока
/// на ходу, и продолжать бой в тот же кадр означало бы применить её
/// к уже просчитанному урону.
///
/// Это CanvasLayer, а рисующий узел внутри - <see cref="Panel"/>. Так
/// сделано потому, что у CanvasLayer нет <c>_Draw</c>: рисование есть
/// только у Node2D, а слой нужен, чтобы панель не ехала с камерой.
/// </summary>
internal sealed partial class CardScreen : CanvasLayer
{
    private Panel _panel = default!;
    private GameLogic _sim = default!;

    public bool IsOpen => _sim is not null && _sim.State == GameState.LevelUp && _sim.Choices.Count > 0;

    public override void _Ready()
    {
        _panel = new Panel { Name = "Panel" };
        AddChild(_panel);
    }

    public void Setup(GameLogic sim)
    {
        _sim = sim;
        _panel.Setup(sim);
    }

    /// <summary>
    /// Читает ввод выбора. Цифры 1-3 берут карту напрямую: мышь для
    /// этого слишком мелкая цель, а три карты в ряд помещаются под
    /// тремя клавишами естественно.
    /// </summary>
    public void ReadInput()
    {
        if (!IsOpen) return;

        for (int i = 0; i < _sim.Choices.Count && i < 3; i++)
        {
            if (!UiInput.Consume(Key.Key1 + i)) continue;
            Choose(i);
            return;
        }

        if (_panel.Hover >= 0 && UiInput.Consume(MouseButton.Left))
        {
            Choose(_panel.Hover);
        }
    }

    /// <summary>
    /// Взять карту по индексу. Возвращает false, если выбор не открыт:
    /// тогда ввод игнорируется, а не применяется к устаревшему списку.
    /// </summary>
    public bool Choose(int index)
    {
        if (!IsOpen) return false;
        if (!_sim.TakeCard(index)) return false;

        // Пока выборы не кончились, предлагаем следующую тройку сразу:
        // накопленные уровни разбираются без лишнего ожидания.
        if (_sim.PendingLevelUps > 0) _sim.OfferCards();
        else _sim.State = GameState.Playing;

        return true;
    }

    /// <summary>
    /// Рисующий узел панели.
    ///
    /// Отдельный класс по той же причине, что и <see cref="Hud"/>: у
    /// CanvasLayer нет <c>_Draw</c>, а рисовать надо в экранных координатах
    /// и без влияния камеры.
    /// </summary>
    private sealed partial class Panel : Node2D
    {
        private readonly float[] _lift = new float[3];
        private const float CardW = 218f;
   private const float CardH = 302f;
     private const float Gap = 18f;

        private GameLogic _sim = default!;
      private Font _font = default!;

        /// <summary>Индекс карты под курсором, -1 когда курсор вне панели.</summary>
        public int Hover { get; private set; } = -1;

        public void Setup(GameLogic sim)
        {
      _sim = sim;
     _font = ThemeDB.FallbackFont;
        }

        /// <summary>
/// Масштаб под окно. Панель считается в координатах мира 960x540,
    /// а окно шире: без этого она уезжала бы в угол.
    ///
    /// Одна величина на обе оси, иначе в окне не 16:9 панель
    /// растягивалась бы. См. GameMath.UniformUiScale.
    /// </summary>
        private static GVector2 WindowScale(Node2D owner)
        {
            Vector2 window = owner.GetViewport().GetVisibleRect().Size;
            float fit = GameMath.UniformUiScale(window.X, window.Y);
            return new GVector2(fit, fit);
        }

        public override void _Process(double delta)
   {
   Scale = WindowScale(this);

   Hover = -1;
         if (_sim.State == GameState.LevelUp && _sim.Choices.Count > 0)
            {
          // Курсор приводится к мировым координатам: узел масштабирован,
   // а позиция мыши приходит в экранных.
      Vector2 mouse = GetViewport().GetMousePosition() / Scale;
   for (int i = 0; i < _sim.Choices.Count; i++)
       {
            if (!CardRect(i).HasPoint(mouse)) continue;
    Hover = i;
      break;
         }
        }

            for (int i = 0; i < 3; i++) _lift[i] = Mathf.MoveToward(_lift[i], i == Hover ? 6 : 0, (float)delta * 38);
            QueueRedraw();
        }

        private Rect2 CardRect(int index)
        {
            int n = _sim.Choices.Count;
            float total = n * CardW + (n - 1) * Gap;
    float x = 480f - total * 0.5f + index * (CardW + Gap);
     return new Rect2(x, 152f, CardW, CardH);
        }

        public override void _Draw()
     {
            bool open = _sim.State == GameState.LevelUp && _sim.Choices.Count > 0;
            if (!open) return;

       // Затемнение мира: карта выбирается в тишине, и без него
            // игрок не понимает, что бой остановлен, а не завис.
            DrawRect(new Rect2(0f, 0f, 960f, 540f), GameMath.Argb(215, 6, 5, 11));

  CenteredText(new GVector2(480f, 74f), "НОВАЯ ПЕЧАТЬ СИЛЫ", Palette.Flow, 30);
            CenteredText(new GVector2(480f, 110f),
         _sim.PendingLevelUps > 1 ? $"ОСТАЛОСЬ ВЫБОРОВ: {_sim.PendingLevelUps}" : "ВЫБЕРИ ТАЛАНТ  ·  1 / 2 / 3 ИЛИ МЫШЬ",
        Palette.Muted, 14);

for (int i = 0; i < _sim.Choices.Count; i++)
      {
       DrawCard(_sim.Choices[i], CardRect(i), i == Hover);
   }
        }

        private void DrawCard(CardDef card, Rect2 rect, bool hover)
  {
            int index = _sim.Choices.IndexOf(card);
            float lift = index < 3 ? _lift[index] : 0;
            Rect2 box = new(rect.Position - new GVector2(0, lift), rect.Size);
            CursedUi.Frame(this, box, hover ? "slot-active" : "panel", 15);
            DrawLine(box.Position + new GVector2(18, 9), box.Position + new GVector2(box.Size.X - 18, 9), card.Color, 2);
            string key = TalentArt(card);
            CursedUi.Image(this, new Rect2(box.Position + new GVector2(box.Size.X / 2 - 39, 24), new GVector2(78, 78)), "cursed/talent-" + key);
            WrappedText(box.Position + new GVector2(19, 124), box.Size.X - 38, card.Name, CursedUi.Paper, 14);
            DrawLine(box.Position + new GVector2(20, 144), box.Position + new GVector2(box.Size.X - 20, 144), new Color(.45f,.34f,.18f,.6f));
            int descriptionSize = 11;
            while (descriptionSize > 9 && Wrap(card.Desc, box.Size.X - 38, descriptionSize).Count * (descriptionSize + 4) > 100) descriptionSize--;
            WrappedText(box.Position + new GVector2(19, 165), box.Size.X - 38, card.Desc, CursedUi.Paper, descriptionSize);
            CenteredText(box.Position + new GVector2(box.Size.X * .5f, box.Size.Y - 19), card.RarityName, card.Color, 11);
            Text(box.Position + new GVector2(14, 26), (index + 1).ToString("00"), CursedUi.Gold, 13);
        }

        /// <summary>
        /// Текст с переносом по словам.
        ///
  /// Описания карт длинные, а карточка узкая: без переноса половина
        /// описания уезжала бы за край и обрезалась.
        /// </summary>
        private static string TalentArt(CardDef card)
        {
            string name = card.Name.ToLowerInvariant();
            if (name.Contains("кров") || name.Contains("голод") || name.Contains("жажд")) return "blood";
            if (name.Contains("целит") || name.Contains("сердц") || name.Contains("живуч")) return "vitality";
            if (name.Contains("барьер") || name.Contains("панцир") || name.Contains("защит")) return "armor";
            if (name.Contains("крит") || name.Contains("золот")) return "critical";
            if (name.Contains("скор") || name.Contains("рывок") || name.Contains("шаг")) return "agility";
            if (card.Only == AetherSequence.Entities.PlayerClass.Archer) return "archery";
            if (card.Only == AetherSequence.Entities.PlayerClass.Samurai) return "precision";
            if (name.Contains("резон") || name.Contains("катализ") || name.Contains("руна")) return "resonance";
            return card.Only == AetherSequence.Entities.PlayerClass.Mage ? "arcane" : "critical";
        }

        private void WrappedText(GVector2 at, float width, string value, Color color, int size)
   {
   if (_font is null) return;

            float y = at.Y;
            foreach (string line in Wrap(value, width, size))
            {
         Text(new GVector2(at.X, y), line, color, size);
                y += size + 4f;
   }
        }

private List<string> Wrap(string value, float width, int size)
        {
            List<string> lines = new();
            if (_font is null || value.Length == 0) return lines;

            string[] words = value.Split(' ');
            System.Text.StringBuilder line = new();

            foreach (string word in words)
            {
        // Ширина строки меряется готовым текстом, а не суммой ширин слов:
      // пробелы между словами тоже занимают место, и без их учёта
                // перенос срабатывал бы на строку позже, чем нужно.
    int chars = line.Length == 0 ? word.Length : line.Length + 1 + word.Length;
          string probe = line.Length == 0 ? word : line + " " + word;

                if (chars <= probe.Length
   && _font.GetStringSize(probe, HorizontalAlignment.Left, -1, size).X > width
             && line.Length > 0)
           {
   lines.Add(line.ToString());
line.Clear();
       }

          if (line.Length > 0) line.Append(' ');
        line.Append(word);
       }

            if (line.Length > 0) lines.Add(line.ToString());
            return lines;
        }

        private void Text(GVector2 at, string value, Color color, int size)
        {
     if (_font is null) return;

  // Тень обязательна: панель тёмная, и без неё текст сливается.
            DrawString(_font, at + new GVector2(1f, 1f), value, HorizontalAlignment.Left, -1, size,
  GameMath.Argb(200, 0, 0, 0));
    DrawString(_font, at, value, HorizontalAlignment.Left, -1, size, color);
    }

        private void CenteredText(GVector2 center, string value, Color color, int size)
    {
            if (_font is null) return;
            float w = _font.GetStringSize(value, HorizontalAlignment.Left, -1, size).X;
   Text(new GVector2(center.X - w * 0.5f, center.Y), value, color, size);
        }
    }
}