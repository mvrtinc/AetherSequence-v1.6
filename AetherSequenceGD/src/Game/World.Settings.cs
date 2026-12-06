using Godot;
using System;
using System.Numerics;
using AetherSequence.Art;
using AetherSequence.Audio;
using AetherSequence.Bow;
using AetherSequence.Combat;
using AetherSequence.Core;
using AetherSequence.Entities;
using AetherSequence.Simulation;
using AetherSequence.World;
using Color = Godot.Color;
using NVector2 = System.Numerics.Vector2;
using GVector2 = Godot.Vector2;
using Vector2 = System.Numerics.Vector2;

namespace AetherSequence.Game;

// Settings: отдельная обязанность корневого узла.

public partial class World : Node2D
{

    /// <summary>
    /// Перенести настройки в звук и камеру.
    ///
    /// Вызывается и при старте, и после каждой правки в меню: иначе
    /// ползунок громкости двигал бы картинку, а звук оставался бы
    /// прежним.
    /// </summary>
    private void ApplySettings()
    {
        if (_audio is not null)
     {
   _audio.SetSfxVolume(_settings.SfxVolume);
            _audio.SetMusicVolume(_settings.MusicVolume);
   }

   ShakeEnabled = _settings.ScreenShake;

        // Режим прицела и мягкий захват живут в логике, а настройка -
  // в Godot-слое: связать их можно только здесь.
if (_sim is not null)
    {
        _sim.Aim = _settings.AimMode == 1 ? AimMode.MouseSoftLock : AimMode.Mouse;
        _sim.AutoAimDegrees = _settings.AutoAimDegrees;

  // Авто-стрельба и её интервал живут в логике стрелка, а настройка -
        // в Godot-слое.
        _sim.Player.AutoFireEnabled = _settings.AutoFire;
      _sim.Player.AutoFireInterval = _settings.AutoFireInterval / 100f;
    }

        // Интерфейс масштабируется и показывает FPS по тем же настройкам.
        if (_hud is not null)
        {
   _hud.UiScale = _settings.UiScale;
     _hud.ShowFps = _settings.ShowFps;
      _hud.ShowMinimap = _settings.Minimap;
            _hud.ShowTargetLock = _settings.TargetLock;
            _hud.OwnCrosshair = _settings.OwnCrosshair;
    _hud.NativeUi = _settings.NativeUi;
   }

        // Темнота, тени и пыль зависят от качества графики.
        ApplyGraphics();

     // Целое масштабирование окна: пиксель остаётся квадратным.
        // Применяется к окну, а не к настройкам проекта, потому что
        // настройка меняется на лету из меню.
        ApplyWindowScale();

        // Курсор прячется по требованию и возвращается при выходе из
        // игры: иначе его некуда будет вернуть. Свой прицел тоже
        // требует спрятать системный, иначе на экране будут сразу два.
        bool hideCursor = _settings.LockCursor || _settings.OwnCrosshair;
  Input.MouseMode = hideCursor ? Input.MouseModeEnum.Hidden : Input.MouseModeEnum.Visible;

        Console.WriteLine($"[gd] настройки: класс={CharacterClasses.Name(_settings.Class)} " +
            $"звук={_settings.SfxVolume:F2} музыка={_settings.MusicVolume:F2} " +
      $"прицел={_settings.AimMode} захват={_settings.AutoAimDegrees}° " +
 $"автострельба={( _settings.AutoFire ? $"{_settings.AutoFireInterval}мс" : "выкл")} " +
            $"ui={_settings.UiScale:F2} fps={_settings.ShowFps} курсор={_settings.LockCursor} " +
 $"колчан={string.Join(',', _settings.Quiver)} привязок={_settings.Bindings.Count}");
    }

    /// <summary>
 /// Тряска отключается не в камере, а в логике.
///
/// У <c>Camera</c> нет выключателя: настройка повесина на флаг, и
    /// <c>Camera.Add</c> просто не зовётся. Иначе пришлось бы хранить
  /// состояние в двух местах сразу.
    /// </summary>
    public bool ShakeEnabled = true;

    /// <summary>
/// Применить сохранённые клавиши при старте.
///
/// Читается после того, как InputMap уже загружен из файла настроек.
/// Иначе переназначения переживали бы только текущий запуск.
/// </summary>
    private void ApplyWindowScale()
    {
        Window window = GetWindow();
        Vector2I basis = window.ContentScaleSize;
        bool fits = window.Size.X >= basis.X && window.Size.Y >= basis.Y;
        // Масштаб 1:1 при окне меньше базового кадра обрезает меню и HUD.
        var stretch = _settings.ScaleMode == 0 && fits
            ? Window.ContentScaleStretchEnum.Integer
            : Window.ContentScaleStretchEnum.Fractional;
        if (window.ContentScaleStretch != stretch) window.ContentScaleStretch = stretch;
    }

    private void ApplySavedBindings() => KeyBindings.Apply(_settings.Bindings);

    private void ApplySavedQuiver()
    {
    for (int i = 0; i < 3; i++)
      {
    int t = _settings.Quiver[i];
    if (t < 0 || t >= TechniqueSet.Count) t = 0;
    _sim.Player.Quiver[i] = t;
        }
    }

    /// <summary>
    /// Применить качество графики.
    ///
    /// На низком отключается темнота и тени: это самый дорогой кусок
    /// отрисовки, и на слабой машине игра уходила в неё одной
    /// настройкой. Качество не трогает настройки --no-dark и
    /// --no-shadow, а дополняет их: флаг приоритетнее.
 /// </summary>
    private void ApplyGraphics()
    {
        if (_settings is null) return;

        int quality = Math.Clamp(_settings.GraphicsQuality, 0, 2);

        if (_light is not null)
        {
            _light.SetDarkness(!_noDark && quality > 0);
            _light.SetShadows(!_noShadow && quality > 0);
        }

        bool dust = _dustRect is not null && quality >= 2 && _settings.Dust;
        if (_dustLayer is not null) _dustLayer.Visible = dust;
    }
}
