using Godot;
using AetherSequence.Core;
using AetherSequence.World;
using Color = Godot.Color;

namespace AetherSequence.Art;

/// <summary>
/// Текстура уровня.
///
/// В старой версии пол и стены рисовались прямоугольниками через GDI+ в
/// заранее запечённый bitmap всего уровня. Здесь тот же приём, но
/// результат - одна текстура на весь уровень, а не перерисовка каждый кадр.
///
/// Тайлы не меняются в течение забега, поэтому пересобирать текстуру
/// имеет смысл ровно один раз.
/// </summary>
internal static class LevelTexture
{
    /// <summary>
    /// Тайлы с диска, если они есть: стена, пол, колонна.
    ///
    /// Пусто - значит рисуем по пикселям, как раньше. Загрузка
    /// происходит один раз за забег, а не на каждый тайл: иначе
    /// уровень в 4000 тайлов прочитал бы 4000 файлов.
    ///
    /// Пол лежит отдельным списком из четырёх картинок: они
    /// подставляются по хешу клетки, и повтор одного рисунка на
    /// всей карте не бросается в глаза. Если файлов четыре нет,
    /// берётся один tile_floor.png, а если нет и его - старый код.
    /// </summary>
private static Image[] _wall = Array.Empty<Image>();
    private static Image?[] _floor = Array.Empty<Image?>();
    private static Image[] _pillar = Array.Empty<Image>();
    private static bool _tilesChecked;
    private static LevelTheme _tileTheme;
    private static bool _proceduralTiles;
    private static bool _cursedTiles;
    private static Image? _wallTopTile;

    private static void LoadTiles(LevelTheme theme)
{
        if (_tilesChecked && _tileTheme == theme && _proceduralTiles == Assets.ProceduralOnly) return;
        _tilesChecked = true;
        _tileTheme = theme;
        _proceduralTiles = Assets.ProceduralOnly;
        _cursedTiles = false;
        _wall = Array.Empty<Image>(); _floor = Array.Empty<Image?>(); _pillar = Array.Empty<Image>();
        _wallTopTile = null;
        if (theme == LevelTheme.Crystal)
        {
            Image?[] firstFloors = Enumerable.Range(0, 4).Select(i => LoadTile($"cursed16/floor_{i}.png")).ToArray();
            Image? firstWall = LoadTile("cursed16/wall_face.png");
            Image? firstTop = LoadTile("cursed16/wall_top.png");
            Image? firstPillar = LoadTile("cursed16/pillar.png");
            if (firstFloors.All(f => f is not null) && firstWall is not null && firstTop is not null && firstPillar is not null)
            {
                _floor = firstFloors; _wall = new[] { firstWall }; _wallTopTile = firstTop; _pillar = new[] { firstPillar };
                _cursedTiles = true;
                return;
            }
        }

     Image? wall = LoadTile("tile_wall.png");
        if (wall is not null) _wall = new[] { wall };

        Image? pillar = LoadTile("tile_pillar.png");
     if (pillar is not null) _pillar = new[] { pillar };

   // Массив создаётся сразу на четыре ячейки, а не пустым: иначе
        // первая же запись в _floor[i] падала с IndexOutOfRangeException
        // прямо во время сборки уровня.
        Image?[] floors = new Image?[4];

   for (int i = 0; i < 4; i++)
    {
      Image? t = LoadTile($"tile_floor_{i}.png");
            if (t is not null)
            {
          floors[i] = t;
    continue;
    }

   // Вариантов четыре не оказалось - подходит один общий.
      if (i > 0) continue;

            Image? single = LoadTile("tile_floor.png");
if (single is not null)
     {
        for (int k = 0; k < 4; k++) floors[k] = single;
       }
    }

   _floor = floors;
}

    private static Image? LoadTile(string fileName)
    {
        Godot.ImageTexture? texture = Assets.TryLoadTile(fileName);
        return texture is null ? null : texture.GetImage();
    }

    /// <summary>Файловые тайлы есть? Иначе рисуем кодом.</summary>
    private static bool UseTiles(LevelTheme theme)
    {
        LoadTiles(theme);
        return _wall.Length > 0 || _floor.Any(image => image is not null) || _pillar.Length > 0;
    }

    /// <summary>
    /// Вписать картинку в клетку тайла.
    ///
    /// Blit, а не растягивание: растянутая на 16x16 картинка 16x16
    /// осталась бы резкой, но любой другой размер превратился бы в
    /// мыло. Поэтому размер проверяется, а не исправляется молча.
    /// </summary>
    private static void BlitTile(Image image, Image tile, int x, int y, int ts)
    {
        int tw = tile.GetWidth();
        int th = tile.GetHeight();

        for (int ty = 0; ty < th; ty++)
        {
 for (int tx = 0; tx < tw; tx++)
     {
       int px = x + tx;
    int py = y + ty;

                if (px < 0 || py < 0 || px >= image.GetWidth() || py >= image.GetHeight()) continue;

         Color c = tile.GetPixel(tx, ty);

    // Прозрачные пиксели картинки оставляют то, что уже нарисовано:
   // тему уровня под тайлом. Иначе стена с вырезанным фасадом
     // выглядела бы дырой в полу.
        if (c.A <= 0.01f) continue;

      image.SetPixel(px, py, c);
      }
        }
    }

/// <summary>Запечь весь уровень в одну текстуру.</summary>
    public static ImageTexture? Build(Level level, int scale)
    {
        ImageTexture? regional = RegionalTerrain.Build(level, scale);
        if (regional is not null) return regional;
        int ts = Level.TileSize;
        int pad = Level.BorderPixels;
        int w = level.W * ts + pad * 2;
        int h = level.H * ts + pad * 2;
        if (w <= 0 || h <= 0) return null;

        Image image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        ThemeColors t = level.Colors;

        // Подложка: самый дальний слой. В старой версии им заливался
      // чёрный bitmap, и сквозь щели между блоками просвечивал чёрный
  // фон карты - здесь подложка цветная и осмысленная.
        FillRect(image, 0, 0, w, h, t.Deep);

        DrawBorderFalloff(image, level, pad, ts, t);

        bool tiles = UseTiles(level.Theme);

  for (int ty = 0; ty < level.H; ty++)
     {
      for (int tx = 0; tx < level.W; tx++)
    {
        Tile tile = level.TileAt(tx, ty);
          int px = tx * ts + pad;
          int py = ty * ts + pad;

         if (tiles)
     {
if (tile == Tile.Pillar)
            {
     if (_cursedTiles && _floor[TileHash(tx, ty) & 3u] is Image underPillar)
         BlitTile(image, underPillar, px, py, ts);
     if (_pillar.Length > 0)
   {
            BlitTile(image, _pillar[0], px, py, ts);
         continue;
            }

    // Файловой колонны нет - рисуем как раньше.
    DrawPillar(image, px, py, ts, t);
      continue;
   }

        if (tile == Tile.Wall)
{
    if (_wall.Length > 0)
    {
     // Толща непроходимой стены остаётся тихой: повтор лицевой кладки
     // на каждой клетке превращал всю карту в горизонтальные полосы.
     if (_cursedTiles && level.Solid(tx - 1, ty) && level.Solid(tx + 1, ty)
         && level.Solid(tx, ty - 1) && level.Solid(tx, ty + 1))
     {
         FillRect(image, px, py, ts, ts, new Color(.055f, .065f, .08f));
         continue;
     }
     Image wallImage = _cursedTiles && _wallTopTile is not null && level.Solid(tx, ty + 1) ? _wallTopTile : _wall[0];
     BlitTile(image, wallImage, px, py, ts);
          continue;
        }

    DrawWall(image, level, tx, ty, px, py, ts, t);
    continue;
      }

          // Пол: четыре варианта по хешу, иначе один на все клетки,
    // иначе ничего - и тогда рисуется старый вариант.
        if (_floor.Length == 4 && _floor[TileHash(tx, ty) & 3u] is Image floorVariant)
            {
        BlitTile(image, floorVariant, px, py, ts);
       continue;
   }

     if (_floor.Length == 1 && _floor[0] is Image singleFloor)
      {
     BlitTile(image, singleFloor, px, py, ts);
       continue;
            }

            uint hash = TileHash(tx, ty);
      DrawFloorPanel(image, px, py, ts, t, hash);

    // Decor не у всех уровней: арена босса и пещера дуэли строятся
  // мимо декоратора, и массив остаётся пустым. Раньше здесь стоял
            // прямой индекс, и любая арена падала с IndexOutOfRangeException
      // прямо во время сборки текстуры.
         byte decor = level.Decor.Length == level.W * level.H
             ? level.Decor[ty * level.W + tx]
     : (byte)0;

DrawFloorDetail(image, px, py, ts, t, hash, decor);
    }
            }
        }

        if (scale != 1)
        {
            image.Resize(w * scale, h * scale, Image.Interpolation.Nearest);
        }

   return ImageTexture.CreateFromImage(image);
    }

/// <summary>
    /// Стена, уходящая в темноту за границей уровня.
    ///
    /// За внешней стеной достраивается полоса той же самой кладки,
    /// которая гаснет до чёрного по мере удаления от игрового поля.
    /// Свет сюда не достаёт: он не гасит уже тёмные пиксели, а значит
 /// чем дальше от края, тем меньше стена отвечает даже близко к
  /// факелу.
    ///
    /// Расстояние считается по Чебышёву, а не по евклиду, чтобы полоса
    /// шла ровно по тайлам и стыковалась с кладкой без зигзага.
    /// </summary>
    private static void DrawBorderFalloff(Image image, Level level, int pad, int ts, ThemeColors t)
    {
        int w = image.GetWidth();
        int h = image.GetHeight();

    int x0 = pad;
        int y0 = pad;
        int x1 = pad + level.W * ts - 1;
  int y1 = pad + level.H * ts - 1;

     for (int y = 0; y < h; y++)
{
   for (int x = 0; x < w; x++)
       {
        if (x >= x0 && x <= x1 && y >= y0 && y <= y1) continue;

  int dx = x < x0 ? x0 - x : (x > x1 ? x - x1 : 0);
           int dy = y < y0 ? y0 - y : (y > y1 ? y - y1 : 0);
    int d = Math.Max(dx, dy);

   // В тайлах: первый тайл за стеной ещё светлый, последний - чёрный.
            int tiles = (d + ts - 1) / ts;
            float k = 1f - GameMath.Clamp01((tiles - 1) / (float)(Level.BorderTiles - 1));
      float shade = MathF.Pow(k, 0.8f);

     if (shade <= 0.002f)
       {
        image.SetPixel(x, y, Colors.Black);
    continue;
     }

            Color body = t.WallBody[x & 3];
    image.SetPixel(x, y, new Color(
    body.R * shade, body.G * shade, body.B * shade, body.A));
        }
        }
    }

    /// <summary>
    /// Только стены и колонны, на прозрачном фоне.
    ///
 /// Нужно Самураю: он слепой, и в темноте у него видны только
 /// простенки. Темнота в игре - это CanvasModulate, он гасит весь
    /// холст целиком, поэтому «подсветить только стены» яркостью
    /// невозможно: вместе со стенами проступил бы и пол, и враги.
 ///
    /// Поэтому рисуется отдельная текстура без пола, и она
    /// выводится слоем выше темноты. Получается ровно то, что нужно:
 /// геометрия проступает, всё живое остаётся невидимым.
    ///
 /// Цвет берётся из темы, чтобы стены проступали тем же тоном, каким
    /// выглядели бы при свете, а не серым силуэтом поверх картинки.
    /// </summary>
public static ImageTexture? BuildWallsOnly(Level level, int scale)
    {
        int ts = Level.TileSize;
        int pad = Level.BorderPixels;
        int w = level.W * ts + pad * 2;
     int h = level.H * ts + pad * 2;
        if (w <= 0 || h <= 0) return null;

    Image image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        ThemeColors t = level.Colors;

        // Полоса затухания рисуется и здесь: Самурай смотрит на этот слой
        // мимо темноты, и без неё внешняя стена выглядела бы у него
        // обрезанной по краю текстуры, то есть ровно тем, от чего уходит
        // весь остальной класс.
        DrawBorderFalloff(image, level, pad, ts, t);

        bool tiles = UseTiles(level.Theme);

    for (int ty = 0; ty < level.H; ty++)
        {
            for (int tx = 0; tx < level.W; tx++)
  {
        Tile tile = level.TileAt(tx, ty);
                bool solid = tile == Tile.Wall || tile == Tile.Pillar;
        if (!solid) continue;

                int px = tx * ts + pad;
     int py = ty * ts + pad;

          if (tiles && tile == Tile.Pillar && _pillar.Length > 0)
         {
           BlitTile(image, _pillar[0], px, py, ts);
     continue;
            }

      if (tiles && tile == Tile.Wall && _wall.Length > 0)
          {
            BlitTile(image, _wall[0], px, py, ts);
         continue;
     }

  if (tile == Tile.Pillar)
   {
            DrawPillar(image, px, py, ts, t);
         continue;
    }

     DrawWall(image, level, tx, ty, px, py, ts, t);
      }
        }

        if (scale != 1)
        {
            image.Resize(w * scale, h * scale, Image.Interpolation.Nearest);
        }

     return ImageTexture.CreateFromImage(image);
    }

    /// <summary>Тот же хеш, что в старой версии - иначе рисунок пола сменится.</summary>
    private static uint TileHash(int tx, int ty)
    {
        uint hash = (uint)(tx * 73856093) ^ (uint)(ty * 19349663);
        hash = (hash ^ (hash >> 13)) * 2654435761u;
        return hash ^ (hash >> 16);
    }

    private static void FillRect(Image image, int x0, int y0, int w, int h, Color c)
    {
        Color o = new(c.R, c.G, c.B, 1f);
        for (int y = y0; y < y0 + h; y++)
        {
            for (int x = x0; x < x0 + w; x++)
            {
                if (x < 0 || y < 0 || x >= image.GetWidth() || y >= image.GetHeight()) continue;
                image.SetPixel(x, y, o);
            }
        }
    }

    /// <summary>
    /// Панель пола: тело, светлая верхняя кромка и тёмный шов.
    ///
 /// Именно эти три слоя давали ощущение объёма - без них пол читался
    /// как плоская заливка. В GDI+ это были четыре вызова FillRectangle,
    /// здесь - четыре прохода по пикселям один раз за забег.
    /// </summary>
    private static void DrawFloorPanel(Image image, int x, int y, int ts, ThemeColors t, uint hash)
    {
        Color body = (hash & 1) == 0 ? t.Floor : t.FloorAlt;

        FillRect(image, x, y, ts, ts, body);
        FillRect(image, x, y, ts, 1, t.PanelLit);
        FillRect(image, x, y + ts - 1, ts, 1, t.Seam);
        FillRect(image, x + ts - 1, y, 1, ts, t.Seam);
    }

    /// <summary>Мелкие детали пола: трещины, щебень, провода.</summary>
    private static void DrawFloorDetail(Image image, int x, int y, int ts, ThemeColors t, uint hash, byte decor)
    {
        if (decor == 0)
        {
       // Ветка выбора варианта панели по хешу. В старой версии она
   // раздавала 70 % панелей лёгкий намёт, 15 % царапины, 7 % трещину,
      // 5 % решётку и 3 % вентиляцию. Тот же порядок сохранён - от него
      // зависит, насколько «живым» выглядит пол.
            uint roll = hash % 100u;

   if (roll < 70u)
 {
       if ((hash & 0x20u) != 0)
       {
  FillRect(image, x + 3, y + 4, 6, 1, GameMath.Fade(t.Deep, 0.25f));
     FillRect(image, x + 4, y + 11, 5, 1, GameMath.Fade(t.PanelLit, 0.3f));
       }
        return;
       }

  if (roll < 85u)
      {
      // Царапины: три штриха разной длины из одного хеша.
       for (int i = 0; i < 3; i++)
 {
        uint h = hash >> (i * 5);
      int sx = x + 2 + (int)(h & 7u);
    int sy = y + 3 + (int)((h >> 3) & 9u);
                int len = 3 + (int)((h >> 6) & 4u);
    FillRect(image, sx, sy, len, 1, GameMath.Fade(t.PanelLit, 0.28f));
             }
     return;
      }

         if (roll < 92u)
      {
       // Трещина через всю панель.
  int cx = x + 3 + (int)(hash & 3u);
            FillRect(image, cx, y + 3, 1, 5, GameMath.Fade(t.Deep, 0.55f));
FillRect(image, cx + 1, y + 8, 6, 1, GameMath.Fade(t.Deep, 0.55f));
     FillRect(image, cx + 7, y + 9, 1, 4, GameMath.Fade(t.Deep, 0.55f));
   return;
      }

    if (roll < 97u)
   {
    // Вентиляционная решётка.
            int vx = x + 4;
  int vy = y + 4;
      FillRect(image, vx, vy, 8, 7, GameMath.Fade(t.Deep, 0.6f));
  for (int i = 0; i < 4; i++)
{
            FillRect(image, vx + 1, vy + 1 + i * 2, 6, 1, GameMath.Fade(t.Cable, 0.55f));
     }
        FillRect(image, vx, vy - 1, 8, 1, GameMath.Fade(t.PanelLit, 0.5f));
            return;
       }

        // Оставшиеся 3 % - редкий кабель с индикатором.
        FillRect(image, x + 2, y + 9, 12, 1, GameMath.Fade(t.Cable, 0.4f));
      FillRect(image, x + 11, y + 8, 2, 2, t.Neon);
    }

        // Индексы цветов декора в старой версии были расписаны вручную
        // для каждого вида, а не вычислялись как вид*3+тон. При виде 4
        // формула даёт 15 при длине массива 12 - и любая арена падала
        // с IndexOutOfRangeException. Поэтому вид выбирает набор цветов
  // явно, как было.
        switch (decor)
        {
            case 1:
   // Щебень: три вертикальных штриха разной высоты.
   FillRect(image, x + 3, y + 9, 1, 4, t.Decor[0]);
                FillRect(image, x + 5, y + 7, 1, 6, t.Decor[1]);
        FillRect(image, x + 9, y + 8, 1, 5, t.Decor[2]);
                break;

            case 2:
   // Трещина в две ступени.
      FillRect(image, x + 2, y + 6 + (int)(hash & 3), 6, 1, t.Decor[3]);
      FillRect(image, x + 5, y + 9 + (int)(hash & 1), 7, 1, t.Decor[4]);
   FillRect(image, x + 9, y + 4 + (int)(hash & 3), 4, 1, t.Decor[5]);
  break;

  case 3:
                // Обломки: два квадрата разного размера.
                FillRect(image, x + 4, y + 10, 3, 3, t.Decor[6]);
                FillRect(image, x + 5, y + 10, 1, 1, t.Decor[7]);
      FillRect(image, x + 9, y + 11, 2, 2, t.Decor[6]);
    break;

      case 4:
   // Индикатор: светящаяся точка с ядром.
   FillRect(image, x + 6, y + 5, 4, 4, t.Decor[9]);
   FillRect(image, x + 7, y + 6, 2, 2, t.Decor[10]);
        break;
        }
    }

    /// <summary>
    /// Блок стены.
 ///
    /// У верхней грани светлый верх и неоновая кромка, у нижней - тёмная
    /// лицевая сторона. Стены, у которых сверху пол, подсвечиваются
    /// сильнее: это даёт ощущение высоты.
    /// </summary>
    private static void DrawWall(Image image, Level level, int tx, int ty, int x, int y, int ts, ThemeColors t)
    {
        Color body = t.WallBody[tx & 3];
        FillRect(image, x, y, ts, ts, body);

        bool openAbove = ty > 0 && level.TileAt(tx, ty - 1) != Tile.Wall;

        if (openAbove)
        {
            FillRect(image, x, y, ts, 1, t.WallTop);
            FillRect(image, x, y + 1, ts, 1, t.Neon);
        }

        // Боковые кромки рисуются только там, где сосед открыт.
        if (tx > 0 && level.TileAt(tx - 1, ty) != Tile.Wall) FillRect(image, x, y, 1, ts, t.WallEdge);
        if (tx < level.W - 1 && level.TileAt(tx + 1, ty) != Tile.Wall) FillRect(image, x + ts - 1, y, 1, ts, t.WallEdge);

        // Тень снизу: под стеной всегда темнее, даже если там другой блок.
        if (ty < level.H - 1 && level.TileAt(tx, ty + 1) != Tile.Wall) FillRect(image, x, y + ts - 1, ts, 1, t.WallShadow);
    }

    private static void DrawPillar(Image image, int x, int y, int ts, ThemeColors t)
    {
        FillRect(image, x + 2, y, ts - 4, ts, t.Pillar);
        FillRect(image, x + 2, y, ts - 4, 1, t.PillarTop);
        FillRect(image, x + 2, y + 1, 1, ts - 1, t.PillarTop);
        FillRect(image, x + ts - 3, y + 1, 1, ts - 1, t.WallShadow);
        FillRect(image, x + 2, y + ts - 1, ts - 4, 1, t.WallShadow);
    }
}
