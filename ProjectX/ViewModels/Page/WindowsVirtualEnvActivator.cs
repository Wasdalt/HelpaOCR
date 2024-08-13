using System.Diagnostics;
using System.IO;
using ProjectX.Models;

namespace ProjectX.ViewModels.Page;

public class WindowsVirtualEnvActivator : IVirtualEnvActivator
{
    public void ActivateVirtualEnv(ProcessStartInfo startInfo, string imagePath, string scriptPath)
    {
        string pythonExe = ProjectPathProvider.VirtualEnvPythonPath;
        startInfo.FileName = File.Exists(pythonExe) ? pythonExe : "python";
        startInfo.ArgumentList.Clear();
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add(imagePath);
    }
}
