using System;
using Avalonia.Media.Imaging;
using HelpaOCR.ViewModels;
namespace HelpaOCR.Models;
using ReactiveUI;

public class ImageCropper : ViewModelBase
{
    private Bitmap? _image;

    public Bitmap? ImageCropperFromBinding
    {
        get => _image;
        set => this.RaiseAndSetIfChanged(ref _image, value);
    }

    private string? _imagePath;

    public string? ImageCropperFromBindingPath
    {
        get => _imagePath;
        set
        {
            this.RaiseAndSetIfChanged(ref _imagePath, value);
            UpdateImage();
        }
    }

    private string _text = null!;

    public string Text
    {
        get => _text;
        set => this.RaiseAndSetIfChanged(ref _text, value);
    }
    private void UpdateImage()
    {
        if (string.IsNullOrEmpty(_imagePath))
        {
            ImageCropperFromBinding = null;
        }
        else
        {
            try
            {
                ImageCropperFromBinding = new Bitmap(_imagePath);
            }
            catch (Exception)
            {
                // Handle exceptions, e.g., log the error
                ImageCropperFromBinding = null;
            }
        }
    }
}
