using AetherSequence.Core;
using Godot;

namespace AetherSequence.Art;

/// <summary>
/// Текстура источника света.
///
/// В старой версии свет считался в маске 160x90 и размывался гауссом
/// 1-2-1, из-за чего пятно выходило квадратным, а теней не было вовсе.
/// Здесь это обычный радиальный градиент: PointLight2D умножает его на
/// свой цвет и масштабирует до нужного радиуса.
///
/// Считается один раз и кешируется - свет берётся десятками штук за
/// кадр, и на каждом создавать Image было бы расточительно.
/// </summary>
internal static class LightTexture
{
private const int Size = 256;

    private static ImageTexture? _cached;

    /// <summary>
    /// Радиальный градиент света.
 ///
    /// Ключевой момент - крутизна падения. Раньше здесь стояло
 /// <c>pow(1 - d, 1.7)</c>, и пятно выглядело втрое меньше заданного
    /// радиуса: на половине радиуса альфа была всего 0.31, то есть
    /// видимая часть света кончалась задолго до края текстуры. Из-за
    /// этого ореол вокруг игрока был слабым пятном, хотя энергия стояла
    /// 2.4.
///
/// Теперь падение пологое, а край гаснет быстро: свет держит яркость
    /// почти до конца радиуса и только у самой кромки уходит в ноль.
    /// Иначе на стыке виден жёсткий ободок.
    /// </summary>
public static ImageTexture Create()
    {
        if (_cached is not null) return _cached;

        // Файл с диска, если он есть.
        //
      // Форма берётся из файла: цвет и характер края остаются
        // нарисованными. Растягивается только расстояние - у файла
        // альфа гаснет на 36% радиуса, и с таким светом пещера
        // уходила в чёрное.
        ImageTexture? fromFile = Assets.TryLoadFx("glow.png");

        if (fromFile is not null)
        {
      ImageTexture stretched = StretchGlow(fromFile);

  if (stretched is not null)
    {
    _cached = stretched;
         return _cached;
     }
  }

  return BuildProcedural();
    }

    /// <summary>
    /// Кодовое пятно света - запасной путь, когда файла нет или он
 /// оказался пустым.
    /// </summary>
    private static ImageTexture BuildProcedural()
    {
        Image image = Image.CreateEmpty(Size, Size, false, Image.Format.Rgba8);

        float half = Size * 0.5f;
        for (int y = 0; y < Size; y++)
        {
     for (int x = 0; x < Size; x++)
            {
       float dx = x - half + 0.5f;
                float dy = y - half + 0.5f;
                float d = MathF.Sqrt(dx * dx + dy * dy) / half;

      if (d > 1f)
   {
      image.SetPixel(x, y, new Color(1f, 1f, 1f, 0f));
       continue;
      }

   // Пологое падение в основной части пятна...
        float body = MathF.Pow(1f - d, 0.9f);

  // ...и резкий срез у самого края, чтобы не было видно границы.
        float edge = 1f - GameMath.Clamp01((d - 0.82f) / 0.18f);

  // Плотное ядро: без него пятно читается как вырезанный из бумаги
        // круг, а с ним - как пламя в руке.
    float core = 0.35f * MathF.Pow(MathF.Max(0f, 1f - d * 1.7f), 2f);

        float a = GameMath.Clamp01((body * edge) + core);

   image.SetPixel(x, y, new Color(1f, 1f, 1f, a));
    }
    }

_cached = ImageTexture.CreateFromImage(image);

      return _cached;
    }

/// <summary>
    /// Растянуть чужое пятно света на весь радиус.
    ///
    /// Форма берётся из файла: цвет и характер края остаются
    /// нарисованными. Растягивается только расстояние - у файла
    /// альфа гаснет на 36% радиуса, и с таким светом пещера уходила
 /// в чёрное.
    ///
    /// Способ: по файлу строится профиль «альфа на расстоянии», и
    /// по нему ищется радиус, на котором он обнуляется. Дальше этот
    /// профиль читается на всю ширину текстуры. Контур пятна
    /// сохраняется, радиус становится тем же, что задаёт TextureScale.
    /// </summary>
    private static ImageTexture StretchGlow(ImageTexture source)
    {
        int size = source.GetWidth();
        Image src = source.GetImage();

        float half = size * 0.5f;
        int bins = (int)half;

        // Профиль файла: максимальная альфа на каждом расстоянии.
        float[] profile = new float[bins + 1];

        for (int y = 0; y < size; y++)
        {
      for (int x = 0; x < size; x++)
       {
    float dx = x - half + 0.5f;
      float dy = y - half + 0.5f;
         int r = (int)MathF.Sqrt(dx * dx + dy * dy);

      if (r < 0 || r > bins) continue;

      float a = src.GetPixel(x, y).A;
          if (a > profile[r]) profile[r] = a;
       }
        }

// Радиус, на котором файл заканчивается.
     int reach = bins;
      while (reach > 0 && profile[reach] <= 0.001f) reach--;

        // Файла с осмысленным пятном нет: лучше кодовая текстура,
        // чем чёрный квадрат.
     if (reach < 4)
        {
  _cached = null;
            return BuildProcedural();
   }

  // Профиль нормируется к единице в центре: иначе берётся сырая
        // альфа из файла, а она низкая даже у самой яркой точки.
        float peak = 0f;
        for (int r = 0; r <= reach; r++)
{
     if (profile[r] > peak) peak = profile[r];
        }

        if (peak > 0.001f)
        {
            for (int r = 0; r <= reach; r++) profile[r] /= peak;
  }

        Image image = Image.CreateEmpty(size, size, false, Image.Format.Rgba8);

        for (int y = 0; y < size; y++)
{
        for (int x = 0; x < size; x++)
            {
    float dx = x - half + 0.5f;
     float dy = y - half + 0.5f;
      float d = MathF.Sqrt(dx * dx + dy * dy) / half;

       if (d > 1f)
      {
      image.SetPixel(x, y, new Color(1f, 1f, 1f, 0f));
            continue;
        }

      // Тот же профиль файла, но на всю ширину текстуры.
   float shape = profile[(int)(d * reach)];

// Форма берётся из файла, а падение остаётся игровым.
      //
 // Растянуть профиль файла до полного радиуса недостаточно: у
        // него альфа падает до 0.2 уже на половине расстояния, и
   // пятно оставалось тусклым в центре. Поэтому форма входит
    // в множитель не полностью, а весом 0.45: ореол светлеет,
 // но характер края и «горячее ядро» из файла остаются видны.
     float body = MathF.Pow(1f - d, 0.9f);
      float edge = 1f - GameMath.Clamp01((d - 0.82f) / 0.18f);
      float falloff = GameMath.Clamp01(body * edge);

        // 0.55 - игровое падение целиком, 0.45 - форма из файла.
   float shapeMix = 0.45f;
        float a = GameMath.Clamp01(falloff * ((1f - shapeMix) + shapeMix * shape) * 1.15f);

  // Плотное ядро из файла: без него пятно читается как вырезанный
        // из бумаги круг. Своё ядро нужно только там, где файл его
        // не дал, то есть почти никогда, - но подстраховка лишней не
  // будет.
        float core = 0.22f * MathF.Pow(MathF.Max(0f, 1f - d * 2.2f), 2f);
        a = GameMath.Clamp01(a + core);

        Color srcColor = src.GetPixel(x, y);
        image.SetPixel(x, y, new Color(srcColor.R, srcColor.G, srcColor.B, a));
     }
   }

        return ImageTexture.CreateFromImage(image);
    }
}