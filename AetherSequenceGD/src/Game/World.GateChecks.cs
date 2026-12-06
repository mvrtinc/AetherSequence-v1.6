using AetherSequence.Art;
using AetherSequence.Entities;
using Godot;
using System.Threading.Tasks;

namespace AetherSequence.Game;

public partial class World
{
    private static int _gateCheckStage;

    private Vector2 GateScreenPoint(Vector2 design)
    {
        Vector2 size = GetViewport().GetVisibleRect().Size;
        return GateMenuLayout.Origin(size) + design * GateMenuLayout.Scale(size);
    }

    private async Task GateMouse(Vector2 design, bool down)
    {
        Vector2 position = GateScreenPoint(design);
        using var motion = new InputEventMouseMotion { Position = position, GlobalPosition = position };
        // Локальные координаты вьюпорта: headless-окно имеет другой физический размер.
        GetViewport().PushInput(motion, true);
        using var button = new InputEventMouseButton
        {
            ButtonIndex = MouseButton.Left, Pressed = down, Position = position, GlobalPosition = position,
        };
        GetViewport().PushInput(button, true);
        await UiFrames(3);
    }

    private async Task GatePortrait(int index)
    {
        Vector2 center = GateMenuLayout.Portrait(index).GetCenter();
        await GateMouse(center, true); await GateMouse(center, false);
        await UiFrames(24);
    }

    private async void RunGateChecks()
    {
        try
        {
            await UiFrames(6);
            if (_gateCheckStage > 0)
            {
                CheckUi("новый забег действительно стартует Самураем", _sim.Player.Class == PlayerClass.Samurai
                    && _settings.Class == PlayerClass.Samurai && !_menu.IsOpen);
                Console.WriteLine($"[gate-check] PASSED {_uiCheckCount}");
                RequestQuit(); return;
            }
            CheckUi("живое меню открыто и все слои загружены", _menu.IsOpen && _menu.GateView.Available && _menu.GateView.Visible);
            await GatePortrait(0);
            Console.WriteLine($"[gate-check] selection shown={_menu.ShownClass} settings={_settings.Class} sim={_sim.Player.Class} displayed={_menu.GateView.DisplayedClass}");
            CheckUi("мышь выбирает Мага в меню, настройках и симуляции", _menu.ShownClass == PlayerClass.Mage
                && _settings.Class == PlayerClass.Mage && _sim.Player.Class == PlayerClass.Mage
                && _menu.GateView.DisplayedClass == PlayerClass.Mage);
            await CaptureUi("01-gate-mage");
            float animation = _menu.GateView.AnimationTime;
            await UiFrames(6);
            CheckUi("живое меню анимируется при остановленном забеге", _sim.Time == 0f && _menu.GateView.AnimationTime > animation);

            Vector2 settings = GateMenuLayout.Button(1).GetCenter();
            await GateMouse(settings, true);
            CheckUi("кнопка показывает состояние нажатия до отпускания", _menu.GateView.PressedButton == 1 && _menu.CurrentMode == MenuScreen.Mode.Main);
            await CaptureUi("02-gate-button-pressed");
            await GateMouse(settings, false);
            CheckUi("отпускание открывает настоящие настройки", _menu.CurrentMode == MenuScreen.Mode.Settings && !_menu.GateView.Visible);
            await UiKey(Key.Escape);
            CheckUi("из настроек возвращается новое меню", _menu.CurrentMode == MenuScreen.Mode.Main && _menu.GateView.Visible);

            await GatePortrait(1);
            CheckUi("перед воротами появляется Стрелок", _menu.GateView.DisplayedClass == PlayerClass.Archer
                && _settings.Class == PlayerClass.Archer && _menu.GateView.SceneDimming < .01f);
            await CaptureUi("03-gate-archer");
            await GatePortrait(2);
            CheckUi("Самурай выбран и его сцена затемнена", _menu.GateView.DisplayedClass == PlayerClass.Samurai
                && _settings.Class == PlayerClass.Samurai && _menu.GateView.SceneDimming > .99f);
            await CaptureUi("04-gate-samurai-echo");
            float phase = _menu.GateView.EchoAge;
            await UiFrames(100);
            CheckUi("между волнами эха есть спокойная темнота", _menu.GateView.EchoAge > 1.5f);
            await CaptureUi("05-gate-samurai-quiet");
            await UiFrames(DisplayServer.GetName() == "headless" ? 200 : 197);
            CheckUi("волна эха повторяется через пять секунд", MathF.Abs(_menu.GateView.EchoAge - phase) < .07f);
            await CaptureUi("06-gate-samurai-next-echo");

            _menu.InputBlocked = true;
            await GatePortrait(0);
            CheckUi("заблокированное меню не меняет класс мышью", _menu.ShownClass == PlayerClass.Samurai);
            _menu.InputBlocked = false;
            await GateMouse(new Vector2(800, 120), true); await GateMouse(new Vector2(800, 120), false);
            CheckUi("клик по декорациям не запускает действие", _menu.IsOpen && _menu.ShownClass == PlayerClass.Samurai);

            Vector2I original = GetWindow().Size;
            GetWindow().Size = new Vector2I(1024, 768); await UiFrames(8);
            await GatePortrait(0);
            CheckUi("после изменения пропорций окна мышь попадает в портрет", _menu.ShownClass == PlayerClass.Mage);
            Rect2 bounds = _menu.GateView.LastDesignBounds;
            Vector2 viewport = GetViewport().GetVisibleRect().Size;
            CheckUi("новое меню помещается в нестандартное окно", bounds.Position.X >= -.1f && bounds.Position.Y >= -.1f
                && bounds.End.X <= viewport.X + .1f && bounds.End.Y <= viewport.Y + .1f);
            await CaptureUi("07-gate-letterbox");
            GetWindow().Size = original; await UiFrames(8);
            await GatePortrait(2);
            await UiKey(Key.Left);
            CheckUi("клавиатура тоже переключает героя", _menu.ShownClass == PlayerClass.Archer && _menu.GateView.DisplayedClass == PlayerClass.Archer);
            await UiKey(Key.Right);
            CheckUi("выбор клавиатурой сохраняется", _settings.Class == PlayerClass.Samurai);

            await GateMouse(GateMenuLayout.Button(0).GetCenter(), true);
            await CaptureUi("08-gate-start-pressed");
            _gateCheckStage = 1;
            // Перезапуск сцены продолжит проверку в ветке выше.
            Vector2 start = GateScreenPoint(GateMenuLayout.Button(0).GetCenter());
            using var release = new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = start, GlobalPosition = start };
            GetViewport().PushInput(release, true);
            // Первый забег открывается без пересоздания сцены; повторный может её пересоздать.
            await UiFrames(6);
            CheckUi("новый забег действительно стартует Самураем", _sim.Player.Class == PlayerClass.Samurai
                && _settings.Class == PlayerClass.Samurai && !_menu.IsOpen && !_paused);
            Console.WriteLine($"[gate-check] PASSED {_uiCheckCount}");
            RequestQuit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[gate-check] FAILED " + e);
            _exitCode = 1; RequestQuit();
        }
    }
}
