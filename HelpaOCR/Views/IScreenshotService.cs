using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HelpaOCR.Models;
using HelpaOCR.Models.SelectionToolCropping;

namespace HelpaOCR.Views;

// Интерфейс реализующий классы для создания скриншота экрана/экранов
public interface IScreenshotService<T>
{
    string CaptureScreenshot(params T[] args);
    // string CropScreenshot(int startX, int startY, int width, int height);
    void CleanupTemporaryImages();
}

public abstract class ScreenshotService : IScreenshotService<double>
{
    // protected readonly ScreenshotCropper Cropper;
    //
    // protected ScreenshotService()
    // {
    //     Cropper = new ScreenshotCropper();
    // }

    public abstract string CaptureScreenshot(params double[] args);

    // public string CropScreenshot(int startX, int startY, int width, int height)
    // {
    //     return Task.Run(() => Cropper.CropScreenshotAsync(startX, startY, width, height)).Result;
    // }


    public void CleanupTemporaryImages()
    {
        var temporaryImagePaths = TemporaryImageManager.Instance.TemporaryImagePaths
            .Where(File.Exists)
            .ToList();

        foreach (var path in temporaryImagePaths)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Failed to delete temporary file {path}: {ex.Message}");
            }
        }

        TemporaryImageManager.Instance.Clear();
    }

    protected string GetScreenshotPath()
    {
        string path = ProjectPathProvider.ImagePattern;
        TemporaryImageManager.Instance.Add(path);
        return path;
    }
}

public class WindowsScreenshotService : ScreenshotService
{
    public override string CaptureScreenshot(params double[] args)
    {
        if (args.Length < 4)
        {
            throw new ArgumentException("Insufficient arguments. Provide x, y, width, and height.");
        }

        double x = args[0];
        double y = args[1];
        double width = args[2];
        double height = args[3];

        string savePath = GetScreenshotPath();

        using (var bitmap = new Bitmap((int)width, (int)height))
        {
            using (var g = Graphics.FromImage(bitmap))
            {
                g.CopyFromScreen((int)x, (int)y, 0, 0, bitmap.Size);
            }

            bitmap.Save(savePath, ImageFormat.Png);
        }

        return savePath;
    }
}

public class GnomeWaylandScreenshotService : ScreenshotService
{
    private const string PortalScript = @"
import sys, os, shutil, uuid, urllib.parse
import dbus, dbus.mainloop.glib
from gi.repository import GLib

out_path = sys.argv[1]
dbus.mainloop.glib.DBusGMainLoop(set_as_default=True)
bus = dbus.SessionBus()
portal = bus.get_object('org.freedesktop.portal.Desktop', '/org/freedesktop/portal/desktop')
iface = dbus.Interface(portal, 'org.freedesktop.portal.Screenshot')
sender = bus.get_unique_name().lstrip(':').replace('.', '_')

def call_portal(interactive):
    token = 'helpaocr_' + uuid.uuid4().hex[:12]
    req_path = f'/org/freedesktop/portal/desktop/request/{sender}/{token}'
    loop = GLib.MainLoop()
    state = {'response': -1, 'uri': None}

    def on_response(response, results):
        state['response'] = int(response)
        if 'uri' in results:
            state['uri'] = str(results['uri'])
        loop.quit()

    sig = bus.add_signal_receiver(
        on_response,
        signal_name='Response',
        dbus_interface='org.freedesktop.portal.Request',
        bus_name='org.freedesktop.portal.Desktop',
        path=req_path,
    )
    GLib.timeout_add_seconds(60, loop.quit)
    iface.Screenshot('', {'handle_token': token, 'interactive': dbus.Boolean(interactive)})
    loop.run()
    sig.remove()
    return state['response'], state['uri']

resp, uri = call_portal(False)
if resp != 0 or not uri:
    resp, uri = call_portal(True)

if resp in (1, 2):
    sys.stderr.write('CANCELLED\n')
    sys.exit(2)

if resp != 0 or not uri:
    sys.stderr.write(f'xdg-desktop-portal Screenshot failed (response={resp}).\n')
    sys.exit(1)

parsed = urllib.parse.urlparse(uri)
src_path = urllib.parse.unquote(parsed.path)
if not os.path.exists(src_path):
    sys.stderr.write(f'Portal screenshot file not found: {src_path}\n')
    sys.exit(1)

os.makedirs(os.path.dirname(out_path), exist_ok=True)
shutil.move(src_path, out_path)
";

    public override string CaptureScreenshot(params double[] args)
    {
        string outputPath = GetScreenshotPath();

        try
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = "python3",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(PortalScript);
            startInfo.ArgumentList.Add(outputPath);

            using (var process = new Process())
            {
                process.StartInfo = startInfo;
                process.Start();
                process.WaitForExit();

                if (process.ExitCode == 2)
                {
                    throw new OperationCanceledException("Снимок экрана отменён пользователем.");
                }

                if (process.ExitCode != 0)
                {
                    string errorOutput = process.StandardError.ReadToEnd();
                    throw new InvalidOperationException($"Error creating screenshot: {errorOutput}");
                }

                if (!File.Exists(outputPath))
                {
                    throw new InvalidOperationException($"Screenshot file not found at path: {outputPath}");
                }
            }

            return outputPath;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to create screenshot: {ex.Message}", ex);
        }
    }
}


public class GnomeX11ScreenshotService : ScreenshotService
{
    public override string CaptureScreenshot(params double[] args)
    {
        string outputPath = GetScreenshotPath();

        try
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = "scrot",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("-o");
            startInfo.ArgumentList.Add(outputPath);

            using (var process = new Process())
            {
                process.StartInfo = startInfo;
                process.Start();
                process.WaitForExit();

                if (process.ExitCode == 2)
                {
                    throw new OperationCanceledException("Снимок экрана отменён пользователем.");
                }

                if (process.ExitCode != 0)
                {
                    string errorOutput = process.StandardError.ReadToEnd();
                    throw new InvalidOperationException($"Error creating screenshot: {errorOutput}");
                }

                if (!File.Exists(outputPath))
                {
                    throw new InvalidOperationException($"Screenshot file not found at path: {outputPath}");
                }
            }

            return outputPath;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to create screenshot: {ex.Message}", ex);
        }
    }
}

public class MacScreenshotService : ScreenshotService
{
    public override string CaptureScreenshot(params double[] args)
    {
        string outputPath = GetScreenshotPath();

        try
        {
            if (File.Exists(outputPath))
            {
                File.Delete(outputPath);
            }

            var startInfo = new ProcessStartInfo
            {
                FileName = "/usr/sbin/screencapture",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("-x");
            startInfo.ArgumentList.Add("-t");
            startInfo.ArgumentList.Add("png");
            startInfo.ArgumentList.Add(outputPath);

            using (var process = new Process())
            {
                process.StartInfo = startInfo;
                process.Start();
                process.WaitForExit();

                if (process.ExitCode == 2)
                {
                    throw new OperationCanceledException("Снимок экрана отменён пользователем.");
                }

                if (process.ExitCode != 0)
                {
                    string errorOutput = process.StandardError.ReadToEnd();
                    throw new InvalidOperationException($"Error creating screenshot: {errorOutput}");
                }

                if (!File.Exists(outputPath))
                {
                    throw new InvalidOperationException(
                        $"Screenshot file not found at path: {outputPath}. Проверьте разрешение Screen Recording для приложения в System Settings -> Privacy & Security.");
                }
            }

            return outputPath;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException($"Failed to create screenshot: {ex.Message}", ex);
        }
    }
}