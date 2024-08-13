using System;
using System.IO;
using HelpaOCR.Models;
using HelpaOCR.Models.SelectionToolCropping;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Processing;

namespace HelpaOCR.Views;

public class ScreenshotCropper
{
    public static string CropScreenshot(int startX, int startY, int width, int height)
    {
        string outputPath = Path.Combine(ProjectPathProvider.AssetsDirectory,
            $"screenshot_cropped_{startX}_{startY}_{width}_{height}.png");

        try
        {
            string inputPath = ProjectPathProvider.ImagePattern;

            using Image image = Image.Load(inputPath);
            Rectangle requested = new Rectangle(startX, startY, width, height);
            Rectangle cropArea = Rectangle.Intersect(requested, image.Bounds);
            if (cropArea.Width <= 0 || cropArea.Height <= 0)
            {
                cropArea = image.Bounds;
            }

            image.Mutate(x => x.Crop(cropArea));
            image.Save(outputPath);
            TemporaryImageManager.Instance.Add(outputPath);
            return outputPath;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{ex.Message}");
            return null!;
        }
    }
}

public class ScreenshotCropperWindow
{
    public static string CropScreenshotWindow(string imagepath, int startX, int startY, int width, int height)
    {
        string outputPath = Path.Combine(ProjectPathProvider.AssetsDirectory, "screenshot_cropped_window.png");

        try
        {
            string inputPath = Path.Combine(ProjectPathProvider.AssetsDirectory, imagepath);

            using Image image = Image.Load(inputPath);
            Rectangle requested = new Rectangle(startX, startY, width, height);
            Rectangle cropArea = Rectangle.Intersect(requested, image.Bounds);
            if (cropArea.Width <= 0 || cropArea.Height <= 0)
            {
                cropArea = image.Bounds;
            }

            image.Mutate(x => x.Crop(cropArea));
            image.Save(outputPath);
            TemporaryImageManager.Instance.Add(outputPath);
            return outputPath;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"{ex.Message}");
            return null!;
        }
    }
}
