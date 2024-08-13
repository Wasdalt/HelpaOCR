using System.Diagnostics;
using System.IO;
using ProjectX.Models;

namespace ProjectX.ViewModels.Page;

public class LinuxVirtualEnvActivator : IVirtualEnvActivator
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
