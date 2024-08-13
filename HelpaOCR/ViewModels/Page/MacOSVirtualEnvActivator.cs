using System.Diagnostics;
using System.IO;
using HelpaOCR.Models;

namespace HelpaOCR.ViewModels.Page;

public class MacOSVirtualEnvActivator : IVirtualEnvActivator
{
    public void ActivateVirtualEnv(ProcessStartInfo startInfo, string imagePath, string scriptPath)
    {
        string pythonBin = ProjectPathProvider.VirtualEnvPythonPath;
        startInfo.FileName = File.Exists(pythonBin) ? pythonBin : "python3";
        startInfo.ArgumentList.Clear();
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add(imagePath);
    }
}
