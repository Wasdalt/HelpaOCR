using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using HelpaOCR.Models.Screen;
using HelpaOCR.Models.SelectionToolCropping;
using HelpaOCR.ViewModels;
using HelpaOCR.ViewModels.Page;

namespace HelpaOCR.Views;

public interface IPlatform
{
    bool RequiresRegionSelectionOverlay { get; }
    string CaptureDirectScreenshot();
    List<Window> CreateWindowsAsync();
    List<Window> CreateWindowsFromScreenshot(string screenshotPath);
    void CleanupAsync();
}

public abstract class PlatformBase : IPlatform
{
    protected IScreenshotService<double> ScreenshotService;
    protected List<MainWindowViewModel> ViewModels = new();

    protected PlatformBase()
    {
        ScreenshotService = ServiceLocator.Resolve<IScreenshotService<double>>();
    }

    public virtual bool RequiresRegionSelectionOverlay => true;

    public virtual string CaptureDirectScreenshot()
    {
        return ScreenshotService.CaptureScreenshot();
    }

    public abstract List<Window> CreateWindowsAsync();

    public virtual List<Window> CreateWindowsFromScreenshot(string screenshotPath)
    {
        return CreateWindowsAsync();
    }

    public virtual void CleanupAsync()
    {
        ScreenshotService.CleanupTemporaryImages();
    }

    protected static void AddEscKeyCloseHandler(Window window)
    {
        window.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                window.Close();
            }
        };
    }

    protected List<Window> CreatePerScreenWindows(bool cropScreens, string? preCapturedPath = null)
    {
        ViewModels.Clear();
        var allScreens = ScreenManager.Instance.GetAllScreens();
        var windows = new List<Window>();

        if (string.IsNullOrEmpty(preCapturedPath))
        {
            ScreenshotService.CaptureScreenshot();
        }

        foreach (var screen in allScreens)
        {
            var viewModel = new MainWindowViewModel();
            ViewModels.Add(viewModel);

            var window = new MainWindow
            {
                DataContext = viewModel,
                Width = screen.Bounds.Width / screen.Scaling,
                Height = screen.Bounds.Height / screen.Scaling,
                Position = screen.Bounds.Position,
                WindowState = WindowState.FullScreen
            };

            viewModel.PointerEventHandler = new PointerEventHandler<MainWindowViewModel>(viewModel, ViewModels);

            window.Closed += (_, _) =>
            {
                foreach (var w in windows.Where(w => w != window))
                {
                    w.Close();
                }
            };

            AddEscKeyCloseHandler(window);
            windows.Add(window);
        }

        if (cropScreens)
        {
            for (int i = 0; i < allScreens.Count; i++)
            {
                var screen = allScreens[i];
                var pathImage = ScreenshotCropper.CropScreenshot(
                    screen.Bounds.X,
                    screen.Bounds.Y,
                    screen.Bounds.Width,
                    screen.Bounds.Height);

                if (!string.IsNullOrEmpty(pathImage))
                {
                    ViewModels[i].ImageWindow.ImageFromBinding = new Bitmap(pathImage);
                    ViewModels[i].ImageWindow.ImageFromBindingPath = pathImage;
                }
            }
        }

        foreach (var win in windows)
        {
            win.Show();
        }

        return windows;
    }
}

public class WindowsPlatform : PlatformBase
{
    public override List<Window> CreateWindowsAsync()
    {
        ViewModels.Clear();
        var mainWindow = new MainWindow();
        var allScreens = ScreenManager.Instance.GetAllScreens();
        var primaryScreen = allScreens.FirstOrDefault(s => s.IsPrimary)
            ?? allScreens.FirstOrDefault()
            ?? throw new InvalidOperationException("Main screen not found.");

        var combinedBounds = new PixelRect(0, 0, 0, 0);
        foreach (var screen in allScreens)
        {
            combinedBounds = combinedBounds.Union(screen.Bounds);
        }

        var viewModel = new MainWindowViewModel();
        ViewModels.Add(viewModel);

        mainWindow.DataContext = viewModel;
        mainWindow.Width = combinedBounds.Width / primaryScreen.Scaling;
        mainWindow.Height = combinedBounds.Height / primaryScreen.Scaling;
        mainWindow.Position = new PixelPoint(combinedBounds.X, combinedBounds.Y);
        mainWindow.Topmost = true;
        mainWindow.ExtendClientAreaToDecorationsHint = true;
        mainWindow.ExtendClientAreaTitleBarHeightHint = 0;
        mainWindow.CanResize = false;
        mainWindow.ExtendClientAreaChromeHints = ExtendClientAreaChromeHints.NoChrome;

        AddEscKeyCloseHandler(mainWindow);

        var screenshotPath = ScreenshotService.CaptureScreenshot(
            combinedBounds.X,
            combinedBounds.Y,
            combinedBounds.Width,
            combinedBounds.Height);

        viewModel.ImageWindow.ImageFromBindingPath = screenshotPath;
        viewModel.ImageWindow.ImageFromBinding = new Bitmap(screenshotPath);

        mainWindow.Show();

        return new List<Window> { mainWindow };
    }
}

public class LinuxPlatform : PlatformBase
{
    private readonly bool _requiresRegionSelectionOverlay;

    public LinuxPlatform(bool requiresRegionSelectionOverlay = true)
    {
        _requiresRegionSelectionOverlay = requiresRegionSelectionOverlay;
    }

    public override bool RequiresRegionSelectionOverlay => _requiresRegionSelectionOverlay;

    public override List<Window> CreateWindowsAsync()
    {
        return CreatePerScreenWindows(cropScreens: true);
    }

    public override List<Window> CreateWindowsFromScreenshot(string screenshotPath)
    {
        return CreatePerScreenWindows(cropScreens: true, preCapturedPath: screenshotPath);
    }
}

public class MacPlatform : PlatformBase
{
    public override List<Window> CreateWindowsAsync()
    {
        return CreatePerScreenWindows(cropScreens: true);
    }

    public override List<Window> CreateWindowsFromScreenshot(string screenshotPath)
    {
        return CreatePerScreenWindows(cropScreens: true, preCapturedPath: screenshotPath);
    }
}

public static class PlatformFactory
{
    private static readonly Lazy<IPlatform> Platform = new(CreatePlatformInternal);

    public static IPlatform CreatePlatform()
    {
        return Platform.Value;
    }

    private static IPlatform CreatePlatformInternal()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
        {
            ServiceLocator.Register<IVirtualEnvActivator>(new WindowsVirtualEnvActivator());
            ServiceLocator.Register<IScreenshotService<double>>(new WindowsScreenshotService());
            return new WindowsPlatform();
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            ServiceLocator.Register<IVirtualEnvActivator>(new LinuxVirtualEnvActivator());
            var waylandDisplay = Environment.GetEnvironmentVariable("WAYLAND_DISPLAY");
            if (!string.IsNullOrEmpty(waylandDisplay))
            {
                ServiceLocator.Register<IScreenshotService<double>>(new GnomeWaylandScreenshotService());
                return new LinuxPlatform(requiresRegionSelectionOverlay: true);
            }

            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
            {
                ServiceLocator.Register<IScreenshotService<double>>(new GnomeX11ScreenshotService());
                return new LinuxPlatform(requiresRegionSelectionOverlay: true);
            }
        }

        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            ServiceLocator.Register<IVirtualEnvActivator>(new MacOSVirtualEnvActivator());
            ServiceLocator.Register<IScreenshotService<double>>(new MacScreenshotService());
            return new MacPlatform();
        }

        throw new PlatformNotSupportedException("Unsupported platform or environment.");
    }
}
