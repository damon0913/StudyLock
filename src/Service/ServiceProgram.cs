using System;
using System.ServiceProcess;

namespace StudyLock.Service
{
    internal static class ServiceProgram
    {
        private static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && string.Equals(args[0], "--console", StringComparison.OrdinalIgnoreCase))
            {
                StudyLockWindowsService svc = new StudyLockWindowsService();
                svc.StartInteractive();
                Console.WriteLine("StudyLockService running in console mode. Press Enter to stop...");
                Console.ReadLine();
                svc.StopInteractive();
                return;
            }

            ServiceBase.Run(new ServiceBase[] { new StudyLockWindowsService() });
        }
    }
}
