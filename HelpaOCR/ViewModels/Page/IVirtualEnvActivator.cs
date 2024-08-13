using System.Diagnostics;

namespace HelpaOCR.ViewModels.Page;

public interface IVirtualEnvActivator
{
    void ActivateVirtualEnv(ProcessStartInfo startInfo, string imagePath, string scriptPath);
}