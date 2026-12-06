using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Entities;
using Godot;

namespace AetherSequence.Game;

/// <summary>Живые «Врата Печати». Сцена и герой отделены от неизменно читаемого интерфейса.</summary>
internal sealed partial class GateMenuView : Node2D
{
    private MenuScreen _screen = default!;
    private TextureRect _scene = default!;
    private Sprite2D _hero = default!;
    private ColorRect _matte = default!;
    private ShaderMaterial _sceneMaterial = default!;
    private ShaderMaterial _heroMaterial = default!;
    private Font _font = default!;
    private ImageTexture? _logo;
    private readonly ImageTexture?[] _buttons = new ImageTexture?[3];
    private readonly ImageTexture?[] _cards = new ImageTexture?[3];
    private readonly ImageTexture?[] _portraits = new ImageTexture?[3];
    private readonly ImageTexture?[,] _heroes = new ImageTexture?[3, 4];
    private readonly float[] _focus = new float[3];
    private readonly float[] _cardFocus = new float[3];
    private readonly float[] _cardPulse = new float[3];
    private Vector2 _pointer = new(-1000, -1000);
    private int _heldButton = -1;
    private int _heldCard = -1;
    private PlayerClass _lastClass = (PlayerClass)(-1);
    private float _time;
    private float _echoClock;
    private float _samurai;

    private static readonly Color Ivory = new("e8dec6");
    private static readonly Color Amber = new("e2b875");
    private static readonly int[] IdleSequence = { 0, 1, 2, 3, 2, 1 };
    private static readonly Vector2[] Flames =
    {
        new(395, 348), new(407, 334), new(419, 349),
        new(835, 262), new(849, 245), new(861, 261),
        new(898, 420), new(914, 400), new(929, 421),
    };

    public bool Available { get; private set; }
    public PlayerClass DisplayedClass { get; private set; }
    public float EchoAge => _echoClock % 5f;
    public float SceneDimming => _samurai;
    public float AnimationTime => _time;
    public int PressedButton => _heldButton;
    public int HoveredButton => GateMenuLayout.HitButton(_pointer);
    public Rect2 LastDesignBounds => new(Position, GateMenuLayout.DesignSize * Scale);

    public void Setup(MenuScreen screen)
    {
        _screen = screen;
        TextureFilter = TextureFilterEnum.Nearest;
        _font = new SystemFont
        {
            FontNames = new[] { "Georgia", "Times New Roman", "DejaVu Serif" },
            FontWeight = 700,
            Antialiasing = TextServer.FontAntialiasing.None,
        };
        ImageTexture? background = Load("background");
        _logo = Load("logo");
        string[] states = { "normal", "hover", "pressed" };
        string[] heroes = { "mage", "archer", "samurai" };
        for (int i = 0; i < 3; i++)
        {
            _buttons[i] = Load("button_" + states[i]);
            _cards[i] = Load("portrait_" + states[i]);
            _portraits[i] = Load(heroes[i] + "_portrait");
            for (int frame = 0; frame < 4; frame++) _heroes[i, frame] = Load($"{heroes[i]}_{frame}");
        }
        Available = background is not null && _logo is not null && _buttons.All(t => t is not null)
            && _cards.All(t => t is not null) && _portraits.All(t => t is not null)
            && _heroes.Cast<ImageTexture?>().All(t => t is not null);
        if (!Available) return;
        _sceneMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/gate_scene.gdshader") };
        _heroMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/gate_hero.gdshader") };
        _matte = new ColorRect { Color = Colors.Black, ShowBehindParent = true, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_matte);
        _scene = new TextureRect
        {
            Name = "GateScene", Texture = background,
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            StretchMode = TextureRect.StretchModeEnum.Scale,
            Size = GateMenuLayout.DesignSize,
            Material = _sceneMaterial, MouseFilter = Control.MouseFilterEnum.Ignore, ShowBehindParent = true,
        };
        AddChild(_scene);
        _hero = new Sprite2D
        {
            Name = "GateHero", Position = GateMenuLayout.HeroFoot, Centered = false,
            Offset = new Vector2(-160, -280), Material = _heroMaterial, ShowBehindParent = true,
        };
        AddChild(_hero);
        SyncLayout();
    }

    private static ImageTexture? Load(string name) => Assets.TryLoadUi($"gates/{name}.png");

    private void SyncLayout()
    {
        Vector2 viewport = GetViewport().GetVisibleRect().Size;
        if (viewport.X <= 0 || viewport.Y <= 0) return;
        Scale = Vector2.One * GateMenuLayout.Scale(viewport);
        Position = GateMenuLayout.Origin(viewport);
        if (_matte is not null)
        {
            _matte.Position = -Position / Scale;
            _matte.Size = viewport / Scale;
        }
    }

    public override void _Process(double delta)
    {
        if (!Visible || !Available) return;
        SyncLayout();
        float dt = (float)delta;
        _time += dt;
        DisplayedClass = _screen.ShownClass;
        if (_lastClass != DisplayedClass)
        {
            _lastClass = DisplayedClass;
            _echoClock = 0;
            _cardPulse[(int)DisplayedClass] = 1f;
        }
        _echoClock += dt;
        _samurai = Mathf.MoveToward(_samurai, DisplayedClass == PlayerClass.Samurai ? 1f : 0f, dt * 3.5f);
        _sceneMaterial.SetShaderParameter("samurai", _samurai);
        _sceneMaterial.SetShaderParameter("echo_age", EchoAge);
        _heroMaterial.SetShaderParameter("menu_time", _time);
        // Нарисованные позы дополняются слабым дыханием/движением ткани в шейдере.
        int pose = IdleSequence[(int)(_time / .8f) % IdleSequence.Length];
        _hero.Texture = _heroes[(int)DisplayedClass, pose];
        for (int i = 0; i < 3; i++)
        {
            bool selected = SourceIndex(i) == _screen.CurrentCursor;
            bool hover = !_screen.InputBlocked && GateMenuLayout.HitButton(_pointer) == i;
            _focus[i] = Mathf.MoveToward(_focus[i], selected || hover ? 1f : 0f, dt * 7f);
            bool cardHover = !_screen.InputBlocked && GateMenuLayout.HitPortrait(_pointer) == i;
            _cardFocus[i] = Mathf.MoveToward(_cardFocus[i], i == (int)DisplayedClass ? 1f : cardHover ? .35f : 0f, dt * 7f);
            _cardPulse[i] = Mathf.MoveToward(_cardPulse[i], 0f, dt * 3f);
        }
        if (_screen.InputBlocked) { _heldButton = _heldCard = -1; }
        QueueRedraw();
    }

    public void ResetPointer()
    {
        _heldButton = _heldCard = -1;
        _pointer = new Vector2(-1000, -1000);
    }

    public bool Pointer(InputEvent ev)
    {
        Vector2 pos;
        if (ev is InputEventMouseMotion motion) pos = motion.Position;
        else if (ev is InputEventMouseButton click && click.ButtonIndex == MouseButton.Left) pos = click.Position;
        else return false;
        _pointer = GateMenuLayout.ToDesign(pos, GetViewport().GetVisibleRect().Size);
        int button = GateMenuLayout.HitButton(_pointer);
        int card = GateMenuLayout.HitPortrait(_pointer);
        if (ev is InputEventMouseMotion && button >= 0)
            _screen.FocusFromPointer(SourceIndex(button));
        if (ev is InputEventMouseButton mouse)
        {
            if (mouse.Pressed) { _heldButton = button; _heldCard = card; }
            else
            {
                int pressed = _heldButton, pressedCard = _heldCard;
                _heldButton = _heldCard = -1;
                if (pressed >= 0 && pressed == button) _screen.ActivateFromPointer(SourceIndex(button));
                else if (pressedCard >= 0 && pressedCard == card)
                {
                    _cardPulse[card] = 1f;
                    _screen.SelectFromPointer((PlayerClass)card);
                }
            }
            QueueRedraw();
        }
        return button >= 0 || card >= 0;
    }

    // Скрытая неработающая «Дуэль» сохраняет старые индексы команд, но не занимает место на новом экране.
    private int SourceIndex(int visible)
    {
        int seen = 0;
        for (int i = 0; i < _screen.Items.Count; i++)
            if (_screen.Items[i].Enabled && seen++ == visible) return i;
        return -1;
    }

    public override void _Draw()
    {
        if (!Available) return;
        DrawAtmosphere();
        if (_logo is not null) DrawFit(_logo, GateMenuLayout.Title, Colors.White);
        for (int i = 0; i < 3; i++)
        {
            int source = SourceIndex(i);
            if (source < 0) continue;
            Rect2 rect = GateMenuLayout.Button(i);
            float scale = _heldButton == i ? .98f : 1f + _focus[i] * .012f;
            rect = new Rect2(rect.GetCenter() - rect.Size * scale * .5f + new Vector2(0, -_focus[i]), rect.Size * scale);
            DrawTextureRect(_buttons[0]!, rect, false);
            DrawTextureRect(_buttons[_heldButton == i ? 2 : 1]!, rect, false, new Color(1, 1, 1, _heldButton == i ? 1f : _focus[i]));
            DrawTextCentered(_screen.Items[source].Label, rect, _focus[i] > .5f ? Amber : Ivory, 19);
        }
        for (int i = 0; i < 3; i++)
        {
            Rect2 rect = GateMenuLayout.Portrait(i);
            DrawTextureRect(_cards[0]!, rect, false);
            DrawTextureRect(_cards[1]!, rect, false, new Color(1, 1, 1, _cardFocus[i]));
            if (_heldCard == i) DrawTextureRect(_cards[2]!, rect, false);
            if (_portraits[i] is ImageTexture portrait)
                DrawTextureRect(portrait, new Rect2(rect.Position + new Vector2(7, 7), new Vector2(94, 88)), false,
                    new Color(1, 1, 1, .7f + .3f * _cardFocus[i]));
            DrawTextCentered(CharacterClasses.Name((PlayerClass)i).ToUpperInvariant(), new Rect2(rect.Position + new Vector2(3, 99), new Vector2(102, 20)),
                i == (int)DisplayedClass ? Amber : Ivory, 13);
            if (_cardPulse[i] > 0) DrawRect(rect.Grow(2), new Color(Amber, _cardPulse[i] * .65f), false, 1f);
        }
        DrawRecords();
        DrawString(_font, new Vector2(30, 530), "↑↓ МЕНЮ   ←→ КЛАСС   ENTER / ЛКМ ВЫБРАТЬ", fontSize: 8, modulate: new Color("aaa38f"));
    }

    private void DrawRecords()
    {
        if (_screen.ReadRecords is null) return;
        var cls = _screen.ShownClass;
        int runs = _screen.ReadRecords(cls, 'r');
        if (runs <= 0) return;
        string text = $"ЗАБЕГИ {runs}   ГЛУБИНА {_screen.ReadRecords(cls, 'd')}   УБИЙСТВА {_screen.ReadRecords(cls, 'k')}   ОЧКИ {_screen.ReadRecords(cls, 's')}";
        DrawString(_font, new Vector2(30, 513), text, fontSize: 8, modulate: Ivory);
    }

    private void DrawAtmosphere()
    {
        float visible = 1f - _samurai * .8f;
        for (int i = 0; i < Flames.Length; i++)
        {
            Vector2 at = Flames[i];
            float pulse = .65f + .2f * Mathf.Sin(_time * 9f + i * 2.1f) + .1f * Mathf.Sin(_time * 17f + i);
            // Несколько маленьких пиксельных слоёв вместо большого слепящего ореола.
            DrawCircle(at + new Vector2(0, 1), 8f + pulse * 2f, new Color(1f, .52f, .16f, .025f * visible));
            float bend = Mathf.Round(Mathf.Sin(_time * 8f + i) * 1.2f);
            DrawColoredPolygon(new[] { at + new Vector2(-2, 3), at + new Vector2(-2, -2), at + new Vector2(bend, -7 - pulse * 3), at + new Vector2(3, -1), at + new Vector2(2, 3) },
                new Color(1f, .57f, .19f, .8f * visible));
            DrawRect(new Rect2(at.X, at.Y - 3, 1, 5), new Color(1f, .89f, .53f, visible));
        }
        for (int i = 0; i < 22; i++)
        {
            float life = (_time * (.04f + i % 4 * .008f) + i * .38197f) % 1f;
            float x = 380f + (i * 83 % 540) + Mathf.Sin(_time * .45f + i) * 4f;
            float y = 494f - life * (100f + i % 5 * 30f);
            float alpha = Mathf.Sin(life * Mathf.Pi) * .32f * visible;
            DrawRect(new Rect2(Mathf.Round(x), Mathf.Round(y), 1f, i % 3 == 0 ? 2f : 1f), new Color(Amber, alpha));
        }
    }

    private void DrawTextCentered(string text, Rect2 box, Color color, int size)
    {
        while (_font.GetStringSize(text, fontSize: size).X > box.Size.X - 20 && size > 9) size--;
        float width = _font.GetStringSize(text, fontSize: size).X;
        Vector2 at = new(box.GetCenter().X - width * .5f, box.GetCenter().Y + _font.GetAscent(size) * .34f);
        DrawStringOutline(_font, at + new Vector2(0, 1), text, fontSize: size, size: 2, modulate: new Color("171411"));
        DrawString(_font, at, text, fontSize: size, modulate: color);
    }

    private void DrawFit(Texture2D texture, Rect2 target, Color tint)
    {
        float ratio = Math.Min(target.Size.X / texture.GetWidth(), target.Size.Y / texture.GetHeight());
        Vector2 size = texture.GetSize() * ratio;
        DrawTextureRect(texture, new Rect2(target.GetCenter() - size * .5f, size), false, tint);
    }
}
