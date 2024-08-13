using System;
using HelpaOCR.ViewModels.Page;
using HelpaOCR.Views;
using ReactiveUI;

namespace HelpaOCR.ViewModels;

public class ViewModelBase : ReactiveObject
{
    protected INavigationService NavigationService => ServiceLocator.NavigationService;

    public virtual void NavigateToPage<TPage>() where TPage : IPage, new()
    {
        NavigationService.NavigateTo<TPage>();
    }
}
public interface INavigationService
{
    void NavigateTo<TPage>() where TPage : IPage, new();
}

public class NavigationService : INavigationService
{
    public void NavigateTo<TPage>() where TPage : IPage, new()
    {
        // Implement navigation logic here
        // For example, set the current page in a frame or a content control
        Console.WriteLine($"Navigating to {typeof(TPage).Name}");
    }
}

