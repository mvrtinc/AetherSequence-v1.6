using Godot;
using AetherSequence.Combat;
using AetherSequence.Entities;
using AetherSequence.Simulation;

namespace AetherSequence.Game;

public partial class World : Node2D
{
    private async void RunMageInputChecks()
    {
        int checks = 0;
        void Verify(string label, bool condition)
        {
            if (!condition) throw new InvalidOperationException(label);
            checks++;
            Console.WriteLine("[mage-input-check] OK " + label);
        }
        try
        {
            if (_runPilot is not null || _effectStress) throw new InvalidOperationException("Не совмещать проверки ввода с пилотом или нагрузкой");
            await UiFrames();
            Verify("запущен Маг", _sim.Player.Class == PlayerClass.Mage);
            _sim.Enemies.Clear();
            var dummy = EnemyLogic.Create(EnemyKind.MiniSlime,
                _sim.Player.Pos + new System.Numerics.Vector2(100, 0), 1, _sim.Rng);
            dummy.Hp = dummy.MaxHp = 10000f;
            dummy.Speed = dummy.ContactDamage = dummy.SpawnTimer = 0f;
            _sim.Enemies.Add(dummy);
            ResumeRun();
            await UiKey(Key.Key1);
            await UiKey(Key.Key3);
            await UiKey(Key.Key5);
            Verify("клавиши 1/3/5 проходят через InputMap и дают FAD",
                _sim.Player.LastCast?.Combo == "FAD" && _sim.Player.Mana < _sim.Player.MaxMana);
            _settings.QuickCast = true; // Локальная настройка тестового профиля, без записи.
            float mana = _sim.Player.Mana;
            int score = _sim.Score;
            await UiKey(Key.E);
            Verify("клавиша E повторяет заклинание с оплатой маны", _sim.Score > score && _sim.Player.Mana < mana);
            var buffer = _sim.Player.Buffer ?? throw new InvalidOperationException("Нет буфера мага");
            buffer.Clear();
            score = _sim.Score;
            await UiKey(Key.Key4);
            await UiKey(Key.Key6);
            Verify("закрытые Земля и Свет не попадают в комбинацию", buffer.RuneCount == 0 && _sim.Score == score);
            await UiKey(Key.Key1);
            await UiKey(Key.Escape);
            float time = _sim.Time, pending = buffer.CommitLeft;
            await UiFrames(20);
            Verify("пауза сохраняет незавершённую комбинацию", _paused && time == _sim.Time
                && pending > 0 && buffer.CommitLeft == pending);
            await UiKey(Key.Escape);
            await UiFrames(12);
            Verify("после паузы отложенная комбинация завершается", !_paused && _sim.Player.LastCast?.Combo == "F");
            buffer.Clear();
            _sim.Player.Mana = _sim.Player.MaxMana; // Фикстура ресурса для отдельной проверки дождя.
            float hp = _sim.Player.Hp;
            for (int i = 0; i < 4; i++) await UiKey(Key.Key1);
            Verify("четыре нажатия 1 создают дружественный метеоритный дождь",
                _sim.Player.LastCast?.Combo == "FFFF" && _sim.Effects.Telegraphs.Count > 0
                && _sim.Effects.Telegraphs.All(t => !t.Hostile));
            await UiFrames(90);
            Verify("после собственного дождя здоровье Мага сохранено", _sim.Player.Hp == hp);
            await CaptureUi("mage-combo-input");
            Console.WriteLine($"[mage-input-check] PASSED {checks}");
            RequestQuit();
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[mage-input-check] FAILED " + e);
            _exitCode = 1;
            RequestQuit();
        }
    }
}
