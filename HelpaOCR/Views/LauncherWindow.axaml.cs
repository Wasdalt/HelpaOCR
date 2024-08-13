using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using HelpaOCR.Models;
using HelpaOCR.Models.SelectionToolCropping;
using HelpaOCR.ViewModels.Page;
using HelpaOCR.ViewModels.Page.RealizationOCR;
using HelpaOCR.ViewModels.Page.Settings;

namespace HelpaOCR.Views;

public partial class LauncherWindow : Window
{
    private readonly IPlatform _platform;
    private bool _isExiting;

    public LauncherWindow() : this(PlatformFactory.CreatePlatform())
    {
    }

    public LauncherWindow(IPlatform platform)
    {
        _platform = platform;
        InitializeComponent();
        UpdateSubtitle();
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Close();
            }
        };
    }

    public void AllowExit()
    {
        _isExiting = true;
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (!_isExiting &&
            Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
            {
                ShutdownMode: ShutdownMode.OnExplicitShutdown
            })
        {
            e.Cancel = true;
            Hide();
            return;
        }

        base.OnClosing(e);
    }

    public void TriggerCaptureFromTray()
    {
        _ = RunCaptureAsync(returnToLauncher: false);
    }

    public void TriggerClipboardFromTray()
    {
        _ = RunPasteClipboardAsync(returnToLauncher: false);
    }

    public void TriggerOpenImageFromTray()
    {
        ShowAndFocus();
        _ = RunOpenImageAsync();
    }

    public void TriggerSettingsFromTray()
    {
        ShowAndFocus();
        _ = RunSettingsAsync();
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

    private void OnCaptureClick(object? sender, RoutedEventArgs e)
    {
        _ = RunCaptureAsync(returnToLauncher: true);
    }

    private async Task RunCaptureAsync(bool returnToLauncher)
    {
        StatusText.Text = string.Empty;
        Hide();

        try
        {
            await Task.Delay(200);

            if (!_platform.RequiresRegionSelectionOverlay)
            {
                string screenshotPath = await Task.Run(() => _platform.CaptureDirectScreenshot());
                OpenImageResultWindow(screenshotPath, returnToLauncher);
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
                    OpenImageResultWindow(screenshotPath, returnToLauncher);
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
                if (returnToLauncher)
                {
                    ShowAndFocus();
                }
                return;
            }

            int openCount = captureWindows.Count;
            foreach (var win in captureWindows)
            {
                win.Closed += (_, _) =>
                {
                    openCount--;
                    if (openCount <= 0 && returnToLauncher)
                    {
                        ShowAndFocus();
                    }
                };
            }
        }
        catch (OperationCanceledException)
        {
            if (returnToLauncher)
            {
                ShowAndFocus();
            }
            StatusText.Text = "Снимок экрана отменён.";
        }
        catch (Exception ex)
        {
            ShowAndFocus();
            StatusText.Text = ex.InnerException?.Message ?? ex.Message;
        }
    }

    private void OnPasteClipboardClick(object? sender, RoutedEventArgs e)
    {
        _ = RunPasteClipboardAsync(returnToLauncher: true);
    }

    private async Task RunPasteClipboardAsync(bool returnToLauncher)
    {
        StatusText.Text = string.Empty;
        try
        {
            string? imagePath = await TrySaveClipboardImageAsync();
            if (string.IsNullOrEmpty(imagePath))
            {
                StatusText.Text = "В буфере обмена нет изображения.";
                if (!returnToLauncher)
                {
                    ShowAndFocus();
                }
                return;
            }

            var vm = new SecondWindowViewModel();
            vm.ImageCropper.ImageCropperFromBindingPath = imagePath;
            vm.NavigateToPage<OCRPage>();

            var dialog = new SecondWindow
            {
                DataContext = vm
            };
            if (IsVisible && returnToLauncher)
            {
                await dialog.ShowDialog(this);
                UpdateSubtitle();
            }
            else
            {
                dialog.Closed += (_, _) => UpdateSubtitle();
                dialog.Show();
            }
        }
        catch (Exception ex)
        {
            StatusText.Text = ex.Message;
            ShowAndFocus();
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

    private void OpenImageResultWindow(string imagePath, bool returnToLauncher)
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
            if (returnToLauncher)
            {
                ShowAndFocus();
            }
        };
        dialog.Show();
    }

    private void OnOpenImageClick(object? sender, RoutedEventArgs e)
    {
        _ = RunOpenImageAsync();
    }

    private async Task RunOpenImageAsync()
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

    private void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        _ = RunSettingsAsync();
    }

    private async Task RunSettingsAsync()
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
        if (Application.Current is App app)
        {
            app.ExitApplication();
        }
        else
        {
            AllowExit();
            Close();
        }
    }

    public void ShowAndFocus()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }
}
