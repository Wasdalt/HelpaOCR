using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using ProjectX.Views;

namespace ProjectX.Models.Screen;

public class ScreenManager
{
    private static readonly Lazy<ScreenManager> _instance = new(() => new ScreenManager());
    public static ScreenManager Instance => _instance.Value;

    private readonly Window _screenProbeWindow;

    private ScreenManager()
    {
        _screenProbeWindow = new Window();
    }

    public IReadOnlyList<Avalonia.Platform.Screen> GetAllScreens()
    {
        if (_screenProbeWindow.Screens.All.Any())
        {
            return new List<Avalonia.Platform.Screen>(_screenProbeWindow.Screens.All);
        }

        return new List<Avalonia.Platform.Screen>();
    }

    public Avalonia.Platform.Screen? GetPrimaryScreen()
    {
        return GetAllScreens().FirstOrDefault(s => s.IsPrimary);
    }

    public MainWindow MainWindow => new MainWindow();
}
