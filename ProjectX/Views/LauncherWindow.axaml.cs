using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ProjectX.Models;
using ProjectX.Models.SelectionToolCropping;
using ProjectX.ViewModels.Page;
using ProjectX.ViewModels.Page.RealizationOCR;
using ProjectX.ViewModels.Page.Settings;

namespace ProjectX.Views;

public partial class LauncherWindow : Window
{
    private readonly IPlatform _platform;

    public LauncherWindow() : this(PlatformFactory.CreatePlatform())
    {
    }

    public LauncherWindow(IPlatform platform)
    {
        _platform = platform;
        InitializeComponent();
        UpdateSubtitle();
    }

    private void UpdateSubtitle()
    {
        var os = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? "Windows"
            : RuntimeInformation.IsOSPlatform(OSPlatform.OSX)
                ? "macOS"
                : "Linux";
        var cfg = AppConfig.Instance;
        SubtitleText.Text = $"{os} · {cfg.OCREngine} ({cfg.OCRLanguage})";
    }

    private async void OnCaptureClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        Hide();

        try
        {
            await Task.Delay(200);

            if (!_platform.RequiresRegionSelectionOverlay)
            {
                string screenshotPath = await Task.Run(() => _platform.CaptureDirectScreenshot());
                OpenImageResultWindow(screenshotPath);
                return;
            }

            List<Window> captureWindows;
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
            {
                string screenshotPath = await Task.Run(() => _platform.CaptureDirectScreenshot());
                using var bmp = new Avalonia.Media.Imaging.Bitmap(screenshotPath);
                var primary = Models.Screen.ScreenManager.Instance.GetPrimaryScreen();
                bool isAlreadyCroppedFragment = primary != null &&
                    bmp.PixelSize.Width < primary.Bounds.Width * 0.85 &&
                    bmp.PixelSize.Height < primary.Bounds.Height * 0.85;

                if (isAlreadyCroppedFragment)
                {
                    OpenImageResultWindow(screenshotPath);
                    return;
                }

                captureWindows = _platform.CreateWindowsFromScreenshot(screenshotPath);
            }
            else
            {
                captureWindows = _platform.CreateWindowsAsync();
            }

            if (captureWindows.Count == 0)
            {
                ShowAndFocus();
                return;
            }

            int openCount = captureWindows.Count;
            foreach (var win in captureWindows)
            {
                win.Closed += (_, _) =>
                {
                    openCount--;
                    if (openCount <= 0)
                    {
                        ShowAndFocus();
                    }
                };
            }
        }
        catch (OperationCanceledException)
        {
            ShowAndFocus();
            StatusText.Text = "Снимок экрана отменён.";
        }
        catch (Exception ex)
        {
            ShowAndFocus();
            StatusText.Text = ex.InnerException?.Message ?? ex.Message;
        }
    }

    private async void OnPasteClipboardClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        try
        {
            string? imagePath = await TrySaveClipboardImageAsync();
            if (string.IsNullOrEmpty(imagePath))
            {
                StatusText.Text = "В буфере обмена нет изображения.";
                return;
            }

            var vm = new SecondWindowViewModel();
            vm.ImageCropper.ImageCropperFromBindingPath = imagePath;
            vm.NavigateToPage<OCRPage>();

            var dialog = new SecondWindow
            {
                DataContext = vm
            };
            await dialog.ShowDialog(this);
            UpdateSubtitle();
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }

    private async Task<string?> TrySaveClipboardImageAsync()
    {
        string outPath = Path.Combine(ProjectPathProvider.AssetsDirectory, $"clipboard_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.png");

        if (Clipboard != null)
        {
            var formats = await Clipboard.GetFormatsAsync();
            string[] preferred = ["image/png", "PNG", "public.png", "image/jpeg", "image/bmp", "image/tiff"];
            string? matched = preferred.FirstOrDefault(p => formats.Contains(p, StringComparer.OrdinalIgnoreCase));
            if (matched != null)
            {
                object? data = await Clipboard.GetDataAsync(matched);
                if (data is byte[] bytes && bytes.Length > 0)
                {
                    await File.WriteAllBytesAsync(outPath, bytes);
                    TemporaryImageManager.Instance.Add(outPath);
                    return outPath;
                }
            }
        }

        bool saved = await Task.Run(() => TrySaveClipboardImageViaSystem(outPath));
        if (saved && File.Exists(outPath))
        {
            TemporaryImageManager.Instance.Add(outPath);
            return outPath;
        }

        return null;
    }

    private static bool TrySaveClipboardImageViaSystem(string outPath)
    {
        var startInfo = new ProcessStartInfo
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            startInfo.FileName = "python3";
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(@"
import sys, gi
gi.require_version('Gtk', '3.0')
from gi.repository import Gtk, Gdk
cb = Gtk.Clipboard.get(Gdk.SELECTION_CLIPBOARD)
pix = cb.wait_for_image()
if pix is None:
    sys.exit(2)
pix.savev(sys.argv[1], 'png', [], [])
");
            startInfo.ArgumentList.Add(outPath);
        }
        else
        {
            string venvPython = ProjectPathProvider.VirtualEnvPythonPath;
            startInfo.FileName = File.Exists(venvPython)
                ? venvPython
                : (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) ? "python" : "python3");
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(@"
import sys
from PIL import ImageGrab, Image
img = ImageGrab.grabclipboard()
if isinstance(img, Image.Image):
    img.save(sys.argv[1], 'PNG')
    sys.exit(0)
if isinstance(img, list) and img:
    with Image.open(img[0]) as f:
        f.save(sys.argv[1], 'PNG')
    sys.exit(0)
sys.exit(2)
");
            startInfo.ArgumentList.Add(outPath);
        }

        using var process = Process.Start(startInfo);
        if (process == null)
        {
            return false;
        }

        process.WaitForExit();
        return process.ExitCode == 0;
    }

    private void OpenImageResultWindow(string imagePath)
    {
        var vm = new SecondWindowViewModel();
        vm.ImageCropper.ImageCropperFromBindingPath = imagePath;
        vm.NavigateToPage<OCRPage>();

        var dialog = new SecondWindow
        {
            DataContext = vm
        };
        dialog.Closed += (_, _) =>
        {
            UpdateSubtitle();
            ShowAndFocus();
        };
        dialog.Show();
    }

    private async void OnOpenImageClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Выберите изображение для распознавания",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("Изображения")
                    {
                        Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp", "*.webp", "*.tiff" }
                    }
                }
            });

            if (files.Count == 0)
            {
                return;
            }

            string? localPath = files[0].TryGetLocalPath();
            if (string.IsNullOrEmpty(localPath))
            {
                StatusText.Text = "Не удалось получить локальный путь к файлу.";
                return;
            }

            var vm = new SecondWindowViewModel();
            vm.ImageCropper.ImageCropperFromBindingPath = localPath;
            vm.NavigateToPage<OCRPage>();

            var dialog = new SecondWindow
            {
                DataContext = vm
            };
            await dialog.ShowDialog(this);
            UpdateSubtitle();
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
        }
    }

    private async void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        StatusText.Text = string.Empty;
        var vm = new SecondWindowViewModel();
        vm.NavigateToPage<SettingsPage>();

        var dialog = new SecondWindow
        {
            DataContext = vm
        };
        await dialog.ShowDialog(this);
        UpdateSubtitle();
    }

    private void OnExitClick(object? sender, RoutedEventArgs e)
    {
        Close();
    }

    private void ShowAndFocus()
    {
        Show();
        Activate();
    }
}
