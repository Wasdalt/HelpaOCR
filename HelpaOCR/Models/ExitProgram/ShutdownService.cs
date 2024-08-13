using System;

namespace HelpaOCR.Models.ExitProgram;

public class ShutdownService : IShutdownService
{
    public void Shutdown()
    {
        Environment.Exit(0);
    }
}
