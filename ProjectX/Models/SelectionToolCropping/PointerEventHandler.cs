using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using ProjectX.ViewModels;
using ProjectX.Views;

namespace ProjectX.Models.SelectionToolCropping;

public class PointerEventHandler<T> : IPointerEventHandler
    where T : MainWindowViewModel
{
    private readonly T _currentViewModel;
    private readonly List<T> _allViewModels;
    private bool _isSelecting;

    public PointerEventHandler(T currentViewModel, List<T>? allViewModels = null)
    {
        _currentViewModel = currentViewModel;
        _allViewModels = allViewModels ?? new List<T>();
    }

    public void HandlePointerPressed(PointerPressedEventArgs args)
    {
        var point = args.GetCurrentPoint(null);

        if (point.Properties.IsRightButtonPressed)
        {
            _isSelecting = false;
            _currentViewModel.ResetToDefault();
            return;
        }

        // Начинаем выделение только по левому клику по фону/рамке, не перехватывая кнопки панели
        if (!point.Properties.IsLeftButtonPressed ||
            args.Source is not (Path or Canvas or Rectangle))
        {
            return;
        }

        // Сбрасываем состояние всех других ViewModel'ей
        foreach (var viewModel in _allViewModels)
        {
            if (!viewModel.Equals(_currentViewModel))
            {
                viewModel.ResetToDefault();
            }
        }

        // Очищаем прошлый кроп и распознанный текст до нового выделения
        _currentViewModel.ImageCropper.Text = string.Empty;
        _currentViewModel.ImageCropper.ImageCropperFromBindingPath = null;
        _currentViewModel.PathModel.Data = _currentViewModel.PathModel.OriginalGeometry;
        _currentViewModel.RectangleModel.Reset();
        _currentViewModel.PointerModel.StartPosition =
        _currentViewModel.PointerModel.CurrentPosition =
            _currentViewModel.ValidatePosition(point.Position);
        _isSelecting = true;
    }

    public void HandlePointerMoved(PointerEventArgs args)
    {
        if (!_isSelecting)
        {
            return;
        }

        var point = args.GetCurrentPoint(null);
        if (!point.Properties.IsLeftButtonPressed)
        {
            return;
        }

        _currentViewModel.PointerModel.CurrentPosition = _currentViewModel.ValidatePosition(point.Position);

        double width = Math.Abs(_currentViewModel.PointerModel.CurrentPosition.X -
                                _currentViewModel.PointerModel.StartPosition.X);
        double height = Math.Abs(_currentViewModel.PointerModel.CurrentPosition.Y -
                                 _currentViewModel.PointerModel.StartPosition.Y);

        _currentViewModel.RectangleModel.Width = width;
        _currentViewModel.RectangleModel.Height = height;
        _currentViewModel.RectangleModel.Left = Math.Min(_currentViewModel.PointerModel.StartPosition.X,
                                                         _currentViewModel.PointerModel.CurrentPosition.X);
        _currentViewModel.RectangleModel.Top = Math.Min(_currentViewModel.PointerModel.StartPosition.Y,
                                                        _currentViewModel.PointerModel.CurrentPosition.Y);

        _currentViewModel.CutOutRectangleFromPath(_currentViewModel.RectangleModel);
    }

    public void HandlePointerReleased(PointerReleasedEventArgs args)
    {
        if (!_isSelecting)
        {
            return;
        }

        _isSelecting = false;

        // Если выделение слишком маленькое (случайный клик), сбрасываем рамку
        if (_currentViewModel.RectangleModel.Width < 2 || _currentViewModel.RectangleModel.Height < 2)
        {
            _currentViewModel.ResetToDefault();
            return;
        }

        // Масштабируем координаты окна в реальные пиксели изображения (учитывает HiDPI и растяжение)
        var bitmap = _currentViewModel.ImageWindow.ImageFromBinding;
        double scaleX = 1.0;
        double scaleY = 1.0;
        if (bitmap != null && _currentViewModel.SizeWindow.Width > 0 && _currentViewModel.SizeWindow.Height > 0)
        {
            scaleX = bitmap.PixelSize.Width / _currentViewModel.SizeWindow.Width;
            scaleY = bitmap.PixelSize.Height / _currentViewModel.SizeWindow.Height;
        }

        int startX = (int)Math.Round(_currentViewModel.RectangleModel.Left * scaleX);
        int startY = (int)Math.Round(_currentViewModel.RectangleModel.Top * scaleY);
        int width = Math.Max(1, (int)Math.Round(_currentViewModel.RectangleModel.Width * scaleX));
        int height = Math.Max(1, (int)Math.Round(_currentViewModel.RectangleModel.Height * scaleY));

        // Обрезка скриншота
        string croppedImagePath = ScreenshotCropperWindow.CropScreenshotWindow(
            _currentViewModel.ImageWindow.ImageFromBindingPath,
            startX, startY, width, height);

        if (!string.IsNullOrEmpty(croppedImagePath))
        {
            _currentViewModel.ImageCropper.Text = string.Empty;
            _currentViewModel.ImageCropper.ImageCropperFromBindingPath = croppedImagePath;
        }
    }
}
