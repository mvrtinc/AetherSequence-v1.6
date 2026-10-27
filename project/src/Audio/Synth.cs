using System.Numerics;
using AetherSequence.Core;

namespace AetherSequence.Audio;

/// <summary>
/// Генератор звука: осцилляторы, огибающие и фильтры.
///
/// Перенесён из старой версии почти как есть: формулы дают нужный
/// тембр, а менять их значило бы заново подбирать звук на слух. Разница
/// одна - вместо отправки в SoundPlayer старой версии здесь считается
/// массив, который <see cref="AudioSystem"/> превращает в поток Godot.
///
/// Считается один раз на весь звук и кешируется: звук короткий, но
/// повторяется постоянно, и синтезировать его каждый раз было бы
/// заметной тратой кадра.
/// </summary>
internal static class Synth
{
    /// <summary>
    /// Частота дискретизации.
    ///
    /// 44100 - тот же, что в старой версии. Godot по умолчанию
    /// пересобирает поток под частоту устройства, поэтому звуки не
    /// растягиваются на низком采样率.
    /// </summary>
    public const int Rate = 44100;

    public const float Tau = MathF.PI * 2f;

    public static float[] Buffer(float seconds) => new float[Math.Max(1, (int)(seconds * Rate))];

    public static double Semi(int semitones) => 55.0 * Math.Pow(2.0, semitones / 12.0);

    public static float Sine(double phase) => (float)Math.Sin(phase);

    public static float Tri(double phase)
    {
        double t = phase / (Math.PI * 2.0);
        t -= Math.Floor(t);
        return (float)(t < 0.5 ? 4.0 * t - 1.0 : 3.0 - 4.0 * t);
    }

    public static float Saw(double phase)
    {
        double t = phase / (Math.PI * 2.0);
        t -= Math.Floor(t);
        return (float)(2.0 * t - 1.0);
    }

    public static float Square(double phase, double width = 0.5)
    {
        double t = phase / (Math.PI * 2.0);
        t -= Math.Floor(t);
        return t < width ? 1f : -1f;
    }

    /// <summary>
    /// Шум по,xorshift.
    ///
    /// Свой генератор, а не Random: нужен повторяемый результат для
 /// одного и того же звука. Иначе взрыв отличался бы от кадра к
    /// кадру и звучал бы как треск.
    /// </summary>
    public static float Noise(ref uint state)
    {
        state ^= state << 13;
        state ^= state >> 17;
        state ^= state << 5;
        return (state & 0xFFFFFF) / 8388608f - 1f;
    }

    /// <summary>Огибающая: быстрая атака и спад по степени.</summary>
    public static float Env(int index, int total, float attack, float curve)
    {
        if (index < 0 || index >= total) return 0f;
        float t = index / (float)total;
        float a = attack <= 0f ? 1f : MathF.Min(1f, index / attack);
        return a * (float)Math.Pow(1f - t, curve);
    }

    /// <summary>
    /// Фильтр одного полюса по массиву.
    ///
    /// Применяется к шуму: он резкий и стеклянный, а после фильтра
    /// становится глуше и ближе к удару в камне.
    /// </summary>
    public static float OnePole(float[] data, int index, float state, float coefficient, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            state += coefficient * (data[i] - state);
            data[i] = state;
        }

        return state;
    }

    public static void Add(float[] data, int index, float value)
    {
        if (index >= 0 && index < data.Length) data[index] += value;
    }

    public static void FadeEdges(float[] data, int fadeIn, int fadeOut)
    {
        int n = data.Length;
        for (int i = 0; i < n; i++)
        {
            float g = 1f;
            if (i < fadeIn) g *= i / (float)Math.Max(1, fadeIn);
            if (i > n - fadeOut) g *= (n - i) / (float)Math.Max(1, fadeOut);
            data[i] *= g;
        }
    }

    public static void Normalize(float[] data, float peak)
    {
        float max = 0.0001f;
        for (int i = 0; i < data.Length; i++) max = MathF.Max(max, MathF.Abs(data[i]));
        if (max < 0.0001f) return;

        float k = peak / max;
        for (int i = 0; i < data.Length; i++) data[i] *= k;
    }

    /// <summary>
    /// Нормировка по пику с запасом.
    ///
    /// Почему не по-разному: пики у разных звуков отличаются в разы,
    /// и при общей громкости тихие звуки (подбор, шаг) были бы
    /// неразличимы на фоне взрывов.
    /// </summary>
    public static void NormalizeSafe(float[] data, float peak = 0.82f) => Normalize(data, peak);

    /// <summary>
    /// Перевод моно-сигнала в 16-битное чередующееся stereo.
    ///
    /// Godot ждёт данные в формате PCM: для каждого отсчёта два байта
    /// левого канала, потом два правого, в порядке от младшего байта.
    /// Порядок байт легко перепутать, и тогда звук играет со скоростью
    /// в 256 раз выше - характерный щелчок вместо звука.
    /// </summary>
    public static byte[] ToStereo16(float[] mono)
    {
        byte[] data = new byte[mono.Length * 4];

        for (int i = 0; i < mono.Length; i++)
        {
            int v = (int)(GameMath.Clamp(mono[i], -1f, 1f) * 32767f);

            data[i * 4] = (byte)(v & 0xFF);
            data[i * 4 + 1] = (byte)((v >> 8) & 0xFF);
            data[i * 4 + 2] = data[i * 4];
            data[i * 4 + 3] = data[i * 4 + 1];
        }

        return data;
    }
}