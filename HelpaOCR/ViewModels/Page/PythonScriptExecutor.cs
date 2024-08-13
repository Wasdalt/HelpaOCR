using System;
using System.Diagnostics;
using System.IO;
using HelpaOCR.Models;
using HelpaOCR.Views;

namespace HelpaOCR.ViewModels.Page;

public static class PythonScriptExecutor
{
    public static string CaptureScannerText(string imagePath)
    {
        var config = AppConfig.Instance;
        var scriptName = config.GetPythonScript();
        var scriptFullPath = Path.Combine(ProjectPathProvider.RecognitionCodeDirectory, scriptName);

        if (!File.Exists(scriptFullPath))
        {
            throw new FileNotFoundException($"OCR script not found: {scriptFullPath}");
        }

        var startInfo = new ProcessStartInfo
        {
            RedirectStandardOutput = true,
            RedirectStandardInput = false,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = ProjectPathProvider.RecognitionCodeDirectory
        };

        var activator = ServiceLocator.Resolve<IVirtualEnvActivator>();
        activator.ActivateVirtualEnv(startInfo, imagePath, scriptFullPath);

        using var process = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Не удалось запустить процесс Python для распознавания.");

        var output = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0 || !string.IsNullOrWhiteSpace(error))
        {
            throw new InvalidOperationException(
                string.IsNullOrWhiteSpace(error)
                    ? $"Python OCR завершился с кодом {process.ExitCode}."
                    : $"Ошибка OCR:\n{error.Trim()}");
        }

        return output.Trim();
    }
}
