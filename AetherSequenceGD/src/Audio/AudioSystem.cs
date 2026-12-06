using System.Numerics;
using AetherSequence.Core;
using Godot;
using Color = Godot.Color;

#nullable enable

namespace AetherSequence.Audio;

/// <summary>
/// Звук в Godot: воспроизведение, громкость, музыка по глубинам.
///
/// Звуки синтезируются кодом, а не грузятся файлами: в проекте нет
/// ни одного звукового файла, и в старой версии их тоже не было -
/// всё считалось формулами в <see cref="SfxBank"/>. Поэтому здесь
/// нужен не <c>AudioStreamPlayer</c> с ресурсом, а узел, который
/// превращает массив в поток один раз и дальше просто играет.
///
/// Пул голосов обязателен: одновременно могут звучать десятки
/// попаданий, и если дать каждому событию свой узел, они кончатся
/// за минуту игры. Кольцо из <see cref="Voices"/> переиспользуется
/// по кругу, а громкость звука слегка варьируется, иначе десяток
/// одинаковых ударов сливается в один протяжный гул.
/// </summary>
internal sealed partial class AudioSystem : Node
{
    /// <summary>Сколько голосов одновременно может играть.</summary>
    private const int Voices = 16;

    /// <summary>Громкость эффектов.</summary>
    private float _sfxVolume = 0.75f;

    /// <summary>Громкость музыки.</summary>
    private float _musicVolume = 0.4f;

    private bool _muted;

    private readonly AudioStreamPlayer[] _voices = new AudioStreamPlayer[Voices];
    private int _next;
    private uint _noiseSeed = 12345u;

    private readonly System.Collections.Generic.Dictionary<Sfx, AudioStreamWav> _cache = new();

    private AudioStreamPlayer? _music;
    private int _musicTrack = -1;

    public void Setup()
    {
        for (int i = 0; i < Voices; i++)
        {
            AudioStreamPlayer voice = new()
            {
                Name = $"Voice{i}",
                Bus = "Master",
            };
            AddChild(voice);
            _voices[i] = voice;
        }

        _music = new AudioStreamPlayer
        {
            Name = "Music",
            Bus = "Master",
        };
        AddChild(_music);
    }

    private bool _shutdown;
    private ulong _shutdownAt;

    public override void _ExitTree()
    {
        Shutdown();
        // При --quit-after новых кадров уже не будет. Аудиопоток завершается
        // по реальным часам; ожидание ограничено остатком 100 мс после Stop.
        int remaining = 100 - (int)(Time.GetTicksMsec() - _shutdownAt);
        if (remaining > 0) System.Threading.Thread.Sleep(remaining);
    }

    public void Shutdown()
    {
        if (_shutdown) return;
        _shutdown = true;
        _shutdownAt = Time.GetTicksMsec();
        // Остановить playback до удаления узлов: аудиопоток держит свою ссылку на WAV.
        AudioHooks.Clear();
        if (_music is not null)
        {
            _music.Stop();
            var stream = _music.Stream;
            _music.Stream = null;
            stream?.Dispose();
        }
        foreach (var voice in _voices)
        {
            if (voice is null) continue;
            voice.Stop();
            voice.Stream = null;
        }
        foreach (var stream in _cache.Values) stream.Dispose();
        _cache.Clear();
    }

    /// <summary>Громкость эффектов, 0..1.</summary>
    public void SetSfxVolume(float v)
    {
        _sfxVolume = GameMath.Clamp01(v);
        ApplyMusicVolume();
    }

    /// <summary>Громкость музыки, 0..1.</summary>
    public void SetMusicVolume(float v)
    {
        _musicVolume = GameMath.Clamp01(v);
        ApplyMusicVolume();
    }

    public void SetMuted(bool m)
    {
        _muted = m;
        ApplyMusicVolume();
    }

    public bool Muted => _muted;

    public float SfxVolume => _sfxVolume;

    public float MusicVolume => _musicVolume;

    private void ApplyMusicVolume()
    {
if (_music is null) return;
        _music.VolumeDb = _muted ? -60f : LinearToDb(_musicVolume);
    }

    /// <summary>
    /// Процент громкости в децибелах.
    ///
    /// В Godot громкость линейная только в единицах, а децибелы считаются
    /// от нуля, где это -бесконечность. Поэтому 0 превращается в -60,
 /// иначе музыка щёлкала бы на паузе и обрывалась на середине.
    /// </summary>
    private static float LinearToDb(float linear)
      => linear <= 0.0001f ? -60f : (float)(20.0 * Math.Log10(linear));

/// <summary>
    /// Сыграть звук с общей громкостью.
    /// </summary>
    public void Play(Sfx id) => Play(id, 1f);

/// <summary>
    /// Сыграть звук.
    ///
    /// Громкость варьируется на пяток процентов: без этого десяток
    /// одинаковых попаданий сливается в один звук, и кажется, что
    /// прозвучало одно событие вместо десяти.
 ///
 /// Частота тоже ограничена. Часть звуков может быть вызвана много
    /// раз за кадр - шаги, попадания по нескольким врагам, следы на
 /// земле. Без предела они складывались бы в сплошной гул из
    /// тридцати голосов, и слышать перестаёшь вообще всё.
    /// </summary>
    public void Play(Sfx id, float scale)
    {
        if (_muted || _shutdown) return;
        if (_voices.Length == 0) return;
        if (!AllowSound(id)) return;

AudioStreamPlayer voice = _voices[_next];
        _next = (_next + 1) % _voices.Length;

        voice.Stream = StreamFor(id);
voice.VolumeDb = LinearToDb(_sfxVolume * GameMath.Clamp(scale, 0f, 2f));
        voice.Play();
    }

/// <summary>
    /// Ограничитель частоты.
    ///
    /// У каждого звука свой минимальный интервал: у попадания он
    /// миллисекунды, у телеграфа - ничего. Ограничивать общий счётчик
    /// нельзя, тогда тихий шаг вытеснил бы громкий взрыв.
    ///
    /// Проверяется по времени Godot, а не по кадрам: при просадке
    /// до 20 кадров в секунду счётчик кадров разрешил бы вдвое больше
    /// звуков за секунду, и громкость плавала бы в зависимости от
    /// нагрузки на машину.
/// </summary>
    private bool AllowSound(Sfx id)
    {
        float minGap = MinGapFor(id);
        if (minGap <= 0f) return true;

        double now = Time.GetTicksMsec() / 1000.0;
        if (_last.TryGetValue(id, out double last) && now - last < minGap) return false;

        _last[id] = now;
        return true;
    }

    private static float MinGapFor(Sfx id) => id switch
    {
        Sfx.EnemyHurt => 0.03f,
        Sfx.ArrowHit => 0.04f,
        Sfx.Step => 0.12f,
        Sfx.BowDraw => 0.15f,
        Sfx.Telegraph => 0.25f,
        Sfx.Pickup => 0.05f,
        Sfx.UiMove => 0.04f,
   _ => 0f,
    };

    /// <summary>Когда каждый звуч��щий звук звучал в последний раз.</summary>
    private readonly System.Collections.Generic.Dictionary<Sfx, double> _last = new();

    /// <summary>
    /// Поток звука из кеша.
    ///
    /// Считается один раз на весь забег: синтез короткого звука стоит
    /// заметно дороже, чем его последующее воспроизведение, а звуки
    /// повторяются сотни раз.
    /// </summary>
    private AudioStreamWav StreamFor(Sfx id)
    {
        if (_cache.TryGetValue(id, out AudioStreamWav? cached)) return cached;

        float[] samples = SfxBank.Render(id);

        AudioStreamWav stream = new()
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = Synth.Rate,
            Stereo = true,
            Data = Synth.ToStereo16(samples),
        };

        _cache[id] = stream;
        return stream;
    }

    /// <summary>
    /// Проиграть музыку для глубины.
    ///
    /// Трек выбирается по глубине и не меняется, пока глубина та же:
    /// иначе музыка переключалась бы на каждом шаге по лестнице
    /// кристаллов.
    /// </summary>
    public void PlayMusic(int depth)
  {
        if (_music is null || _shutdown) return;

        int track = TrackForDepth(depth);
        if (track == _musicTrack && _music.Playing) return;

        _musicTrack = track;

        float[] samples = Music.Render(track);
        _music.Stop();
        var previous = _music.Stream;
        _music.Stream = null;
        previous?.Dispose();
        _music.Stream = new AudioStreamWav
        {
Format = AudioStreamWav.FormatEnum.Format16Bits,
  MixRate = Synth.Rate,
  Stereo = true,
            LoopMode = AudioStreamWav.LoopModeEnum.Forward,
      LoopBegin = 0,
   LoopEnd = samples.Length,
  Data = Synth.ToStereo16(samples),
        };

        ApplyMusicVolume();
        _music.Play();
    }

    public void StopMusic()
    {
        _music?.Stop();
     _musicTrack = -1;
    }

    /// <summary>
    /// Трек по глубине.
    ///
    /// Всего четыре трека, и они идут по кругу. Больше не нужно: на
    /// пятнадцати уровнях различие всё равно не слышно за шумом боя.
 /// </summary>
    private static int TrackForDepth(int depth)
    {
     int d = Math.Max(1, depth);
        return ((d - 1) / 4) % 4;
    }

    /// <summary>Тихий щелчок интерфейса с небольшим разбросом.</summary>
    public void Ui(Sfx id)
    {
      float jitter = 0.94f + NextNoise() * 0.12f;
        Play(id, jitter);
    }

    /// <summary>Шаг с разбросом по высоте, чтобы шаги не звучали роботом.</summary>
    public void Step()
    {
      Play(Sfx.Step, 0.8f + NextNoise() * 0.4f);
    }

    /// <summary>
    /// Случайное число из собственного генератора.
 ///
/// Свой, а не <c>System.Random</c>: тот меняет выдачу при любой правке
 /// порядка вызовов, а разброс громкости звуков должен быть
    /// воспроизводимым, иначе один и тот же бой звучал бы по-разному.
    /// </summary>
    private float NextNoise()
    {
        _noiseSeed ^= _noiseSeed << 13;
        _noiseSeed ^= _noiseSeed >> 17;
        _noiseSeed ^= _noiseSeed << 5;
        return (_noiseSeed & 0xFFFFFF) / 16777216f;
    }
}