using AetherSequence.Art;
using Godot;
using System.Diagnostics;
using System.IO;

namespace AetherSequence.Game;

public partial class World
{
    /// <summary>Диагностическая запись настоящего меню, без подмены его отрисовки презентацией.</summary>
    private async void RecordGateMenu()
    {
        Process? encoder = null;
        try
        {
            if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Запись меню требует отрисовывающего окна");
            await UiFrames(6);
            if (!_menu.GateView.Available || !_menu.IsOpen) throw new InvalidOperationException("Новое главное меню не открыто");
            string path = OS.GetCmdlineUserArgs().First(a => a.StartsWith("--gate-video="))[13..];
            path = Path.GetFullPath(path); Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            using Image first = GetViewport().GetTexture().GetImage();
            int width = first.GetWidth(), height = first.GetHeight();
            var start = new ProcessStartInfo("ffmpeg")
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardError = true,
            };
            foreach (string value in new[]
            {
                "-hide_banner", "-loglevel", "error", "-y", "-f", "rawvideo", "-pixel_format", "rgba",
                "-video_size", $"{width}x{height}", "-framerate", "24", "-i", "pipe:0",
                "-vf", "scale=1280:720:flags=neighbor", "-c:v", "libx264", "-threads", "2", "-preset", "veryfast",
                "-crf", "18", "-pix_fmt", "yuv420p", "-an", "-movflags", "+faststart", path,
            }) start.ArgumentList.Add(value);
            encoder = Process.Start(start) ?? throw new IOException("Не удалось запустить запись видео");
            var errors = encoder.StandardError.ReadToEndAsync();
            for (int frame = 0; frame < 384; frame++)
            {
                // Реальные события мыши проходят вьюпорт и штатные обработчики меню.
                int portrait = frame == 0 ? 0 : frame == 72 ? 1 : frame == 144 ? 2 : -1;
                if (portrait >= 0)
                {
                    Vector2 at = GateScreenPoint(GateMenuLayout.Portrait(portrait).GetCenter());
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true, Position = at, GlobalPosition = at }, true);
                    GetViewport().PushInput(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = false, Position = at, GlobalPosition = at }, true);
                }
                if (frame is 24 or 48 or 96)
                {
                    Vector2 at = GateScreenPoint(GateMenuLayout.Button(frame == 24 ? 1 : 0).GetCenter());
                    GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
                }
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                using Image image = GetViewport().GetTexture().GetImage();
                image.Convert(Image.Format.Rgba8);
                byte[] pixels = image.GetData();
                encoder.StandardInput.BaseStream.Write(pixels);
            }
            encoder.StandardInput.Close(); await encoder.WaitForExitAsync();
            string error = await errors;
            if (encoder.ExitCode != 0) throw new IOException(error);
            Console.WriteLine($"[gate-video] OK 384 кадров: {path}");
            RequestQuit();
        }
        catch (Exception e)
        {
            if (encoder is not null && !encoder.HasExited) encoder.Kill(true);
            Console.Error.WriteLine("[gate-video] FAILED " + e);
            _exitCode = 1; RequestQuit();
        }
        finally { encoder?.Dispose(); }
    }
}
