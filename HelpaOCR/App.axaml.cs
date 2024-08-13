using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using HelpaOCR.Models;
using HelpaOCR.Models.Screen;
using HelpaOCR.ViewModels.Page;
using HelpaOCR.ViewModels.Page.RealizationOCR;
using HelpaOCR.Views;

namespace HelpaOCR;

public class App : Application
{
    private IPlatform _platform = null!;
    private TrayIcon? _trayIcon;
    private LinuxTrayIconHost? _linuxTrayHost;
    private LauncherWindow? _launcherWindow;
    private static Mutex? _mutex;
    private static bool _mutexCreated;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        _mutex = new Mutex(true, "AvaloniaAppMutex", out _mutexCreated);

        if (!_mutexCreated)
        {
            // Программа уже запущена
            ServiceLocator.ShutdownService.Shutdown();
        }

        ServiceLocator.Register<IPageFactory>(new PageFactory());
        _platform = PlatformFactory.CreatePlatform();

        // Загружаем конфиг, но не изменяем его
        AppConfig config = AppConfig.Instance;

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            bool immediateCapture = desktop.Args?.Any(a =>
                string.Equals(a, "--capture", StringComparison.OrdinalIgnoreCase)) ?? false;

            if (immediateCapture)
            {
                try
                {
                    if (!_platform.RequiresRegionSelectionOverlay)
                    {
                        string screenshotPath = _platform.CaptureDirectScreenshot();
                        OpenCaptureOcrWindow(desktop, screenshotPath);
                    }
                    else if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
                    {
                        string screenshotPath = _platform.CaptureDirectScreenshot();
                        using var bmp = new Avalonia.Media.Imaging.Bitmap(screenshotPath);
                        var primary = ScreenManager.Instance.GetPrimaryScreen();
                        bool isAlreadyCroppedFragment = primary != null &&
                            bmp.PixelSize.Width < primary.Bounds.Width * 0.85 &&
                            bmp.PixelSize.Height < primary.Bounds.Height * 0.85;

                        if (isAlreadyCroppedFragment)
                        {
                            OpenCaptureOcrWindow(desktop, screenshotPath);
                        }
                        else
                        {
                            var windows = _platform.CreateWindowsFromScreenshot(screenshotPath);
                            desktop.MainWindow = windows.FirstOrDefault();
                        }
                    }
                    else
                    {
                        var windows = _platform.CreateWindowsAsync();
                        desktop.MainWindow = windows.FirstOrDefault();
                    }
                }
                catch (OperationCanceledException)
                {
                    ServiceLocator.ShutdownService.Shutdown();
                    return;
                }
            }
            else
            {
                var launcher = new LauncherWindow(_platform);
                _launcherWindow = launcher;
                desktop.MainWindow = launcher;
                if (InitializeTrayIcon(desktop, launcher))
                {
                    desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                }
                launcher.Show();
            }
        }
        else
        {
            _platform.CreateWindowsAsync();
        }

        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        Console.CancelKeyPress += OnCancelKeyPress;

        base.OnFrameworkInitializationCompleted();
    }

    private static void OpenCaptureOcrWindow(IClassicDesktopStyleApplicationLifetime desktop, string screenshotPath)
    {
        var vm = new SecondWindowViewModel();
        vm.ImageCropper.ImageCropperFromBindingPath = screenshotPath;
        vm.NavigateToPage<OCRPage>();
        var win = new SecondWindow { DataContext = vm };
        desktop.MainWindow = win;
        win.Show();
    }

    public void ExitApplication()
    {
        _launcherWindow?.AllowExit();
        DisposeTrayIcon();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
        else
        {
            ServiceLocator.ShutdownService.Shutdown();
        }
    }

    private bool InitializeTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, LauncherWindow launcher)
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux) &&
            InitializeLinuxTrayIcon(desktop, launcher))
        {
            return true;
        }

        try
        {
            string iconUri = RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? "avares://HelpaOCR/Assets/helpaocr.ico"
                : "avares://HelpaOCR/Assets/helpaocr.png";

            using var iconStream = AssetLoader.Open(new Uri(iconUri));
            var windowIcon = new WindowIcon(iconStream);

            var captureItem = new NativeMenuItem("Сделать снимок экрана");
            captureItem.Click += (_, _) => Dispatcher.UIThread.Post(launcher.TriggerCaptureFromTray);

            var clipboardItem = new NativeMenuItem("Из буфера обмена");
            clipboardItem.Click += (_, _) => Dispatcher.UIThread.Post(launcher.TriggerClipboardFromTray);

            var openImageItem = new NativeMenuItem("Открыть изображение...");
            openImageItem.Click += (_, _) => Dispatcher.UIThread.Post(launcher.TriggerOpenImageFromTray);

            var openMenuItem = new NativeMenuItem("Открыть меню");
            openMenuItem.Click += (_, _) => Dispatcher.UIThread.Post(launcher.ShowAndFocus);

            var settingsItem = new NativeMenuItem("Настройки");
            settingsItem.Click += (_, _) => Dispatcher.UIThread.Post(launcher.TriggerSettingsFromTray);

            var exitItem = new NativeMenuItem("Выход");
            exitItem.Click += (_, _) => Dispatcher.UIThread.Post(ExitApplication);

            var menu = new NativeMenu
            {
                Items =
                {
                    captureItem,
                    clipboardItem,
                    openImageItem,
                    new NativeMenuItemSeparator(),
                    openMenuItem,
                    settingsItem,
                    new NativeMenuItemSeparator(),
                    exitItem
                }
            };

            _trayIcon = new TrayIcon
            {
                Icon = windowIcon,
                ToolTipText = "HelpaOCR",
                Menu = menu,
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => Dispatcher.UIThread.Post(launcher.ShowAndFocus);

            TrayIcon.SetIcons(this, new TrayIcons { _trayIcon });
            desktop.Exit += (_, _) => DisposeTrayIcon();
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"TrayIcon unavailable: {ex.Message}");
            DisposeTrayIcon();
            return false;
        }
    }

    private bool InitializeLinuxTrayIcon(IClassicDesktopStyleApplicationLifetime desktop, LauncherWindow launcher)
    {
        try
        {
            string iconPath = Path.Combine(Path.GetTempPath(), "helpaocr_tray_icon.png");
            using (var stream = AssetLoader.Open(new Uri("avares://HelpaOCR/Assets/helpaocr.png")))
            using (var fs = File.Create(iconPath))
            {
                stream.CopyTo(fs);
            }

            var host = LinuxTrayIconHost.TryStart(iconPath);
            if (host == null)
            {
                return false;
            }

            host.ActionInvoked += action => Dispatcher.UIThread.Post(() =>
            {
                switch (action)
                {
                    case "capture":
                        launcher.TriggerCaptureFromTray();
                        break;
                    case "clipboard":
                        launcher.TriggerClipboardFromTray();
                        break;
                    case "open":
                        launcher.TriggerOpenImageFromTray();
                        break;
                    case "show":
                        launcher.ShowAndFocus();
                        break;
                    case "settings":
                        launcher.TriggerSettingsFromTray();
                        break;
                    case "exit":
                        ExitApplication();
                        break;
                }
            });

            _linuxTrayHost = host;
            desktop.Exit += (_, _) => DisposeTrayIcon();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void DisposeTrayIcon()
    {
        if (_linuxTrayHost != null)
        {
            try
            {
                _linuxTrayHost.Dispose();
            }
            catch
            {
                // Игнорируем ошибки остановки процесса трея
            }
            finally
            {
                _linuxTrayHost = null;
            }
        }

        if (_trayIcon == null)
        {
            return;
        }

        try
        {
            _trayIcon.IsVisible = false;
            _trayIcon.Dispose();
        }
        catch
        {
            // Игнорируем ошибки освобождения нативного трея при выходе
        }
        finally
        {
            _trayIcon = null;
        }
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        Cleanup();
    }

    private void OnCancelKeyPress(object? sender, ConsoleCancelEventArgs e)
    {
        Cleanup();
    }

    private void Cleanup()
    {
        DisposeTrayIcon();
        _platform.CleanupAsync();
        if (_mutexCreated && _mutex != null)
        {
            try
            {
                // Проверяем, активно ли еще приложение
                if (!_mutex.WaitOne(TimeSpan.Zero))
                {
                    // Если mutex не был захвачен, значит, приложение уже завершилось
                    return;
                }

                _mutex.ReleaseMutex();
            }
            catch (ApplicationException ex)
            {
                Console.WriteLine($"Failed to release mutex: {ex.Message}");
            }
        }
    }
}


public enum OCREngine
{
    TesseractOCR,
    EasyOCR
}

public class AppConfig
{
    private static AppConfig _instance = null!;
    private static readonly object _lock = new();

    public OCREngine OCREngine { get; set; }
    public string OCRLanguage { get; set; }
    public string LaunchKeyCombination { get; set; }

    private static readonly string ConfigFileName = Path.Combine(ProjectPathProvider.CurrentDirectory, "appconfig.json");


    public AppConfig()
    {
        OCREngine = OCREngine.TesseractOCR;
        OCRLanguage = "eng+rus";
        LaunchKeyCombination = string.Empty;
    }

    public static AppConfig Instance
    {
        get
        {
            lock (_lock)
            {
                if (_instance == null)
                {
                    _instance = LoadConfig();
                }

                return _instance;
            }
        }
    }

    private static AppConfig LoadConfig()
    {
        if (File.Exists(ConfigFileName))
        {
            string json = File.ReadAllText(ConfigFileName);
            var cfg = JsonSerializer.Deserialize<AppConfig>(json) ?? new AppConfig();
            string normalizedLang = cfg.OCRLanguage switch
            {
                "ru" => "rus",
                "en" => "eng",
                "en+ru" or "ru+en" or "rus+eng" => "eng+rus",
                "rus" or "eng" or "eng+rus" => cfg.OCRLanguage,
                _ => "eng+rus"
            };
            if (cfg.OCREngine != OCREngine.TesseractOCR || cfg.OCRLanguage != normalizedLang)
            {
                cfg.OCREngine = OCREngine.TesseractOCR;
                cfg.OCRLanguage = normalizedLang;
                cfg.SaveConfig();
            }
            return cfg;
        }
        else
        {
            AppConfig defaultConfig = new AppConfig();
            defaultConfig.SaveConfig(); // Сохранение конфигурации по умолчанию
            return defaultConfig;
        }
    }

    public void SaveConfig()
    {
        string json = JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(ConfigFileName, json);
    }

    public void SetOCREngine(OCREngine engine)
    {
        if (OCREngine != engine)
        {
            OCREngine = engine;
            SaveConfig();
        }
    }

    public void SetOCRLanguage(string language)
    {
        if (OCREngine == OCREngine.TesseractOCR)
        {
            if (language == "rus" || language == "eng" || language == "eng+rus")
            {
                if (OCRLanguage != language)
                {
                    OCRLanguage = language;
                    SaveConfig();
                }
            }
            else
            {
                throw new ArgumentException("Для Tesseract допустимые языки: rus, eng, eng+rus");
            }
        }
        else if (OCREngine == OCREngine.EasyOCR)
        {
            if (language == "ru" || language == "en")
            {
                if (OCRLanguage != language)
                {
                    OCRLanguage = language;
                    SaveConfig();
                }
            }
            else
            {
                throw new ArgumentException("Для EasyOCR допустимые языки: ru, en");
            }
        }
    }

    public string GetPythonScript()
    {
        return "main.py";
    }

    public void SetLaunchKeyCombination(string keyCombination)
    {
        if (LaunchKeyCombination != keyCombination)
        {
            LaunchKeyCombination = keyCombination;
            SaveConfig();
        }
    }
}

