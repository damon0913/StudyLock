using System;
using System.IO;
using System.ServiceProcess;
using StudyLock.Shared;

namespace StudyLock.Service
{
    internal static class ServiceProgram
    {
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                if (string.Equals(args[0], "--init-config", StringComparison.OrdinalIgnoreCase))
                {
                    return RunInitConfig(args);
                }

                if (string.Equals(args[0], "--console", StringComparison.OrdinalIgnoreCase))
                {
                    StudyLockWindowsService svc = new StudyLockWindowsService();
                    svc.StartInteractive();
                    Console.WriteLine("StudyLockService running in console mode. Press Enter to stop...");
                    Console.ReadLine();
                    svc.StopInteractive();
                    return 0;
                }
            }

            ServiceBase.Run(new ServiceBase[] { new StudyLockWindowsService() });
            return 0;
        }

        private static int RunInitConfig(string[] args)
        {
            try
            {
                string mainAccount = args.Length > 1 ? (args[1] ?? "").Trim() : "";
                string studyAccount = args.Length > 2 ? (args[2] ?? "").Trim() : "Study";
                string studyFolder = args.Length > 3 ? (args[3] ?? "").Trim() : "";

                Directory.CreateDirectory(StudyPaths.DataDir);
                AppConfig cfg = JsonStorage.LoadOrDefault<AppConfig>(StudyPaths.ConfigPath);
                cfg.Normalize();

                if (!string.IsNullOrWhiteSpace(mainAccount))
                {
                    cfg.MainAccountName = mainAccount;
                    string mainSid;
                    if (AccountSidHelper.TryResolveNameToSid(mainAccount, out mainSid))
                    {
                        cfg.MainAccountSid = mainSid;
                    }
                }

                if (!string.IsNullOrWhiteSpace(studyAccount))
                {
                    cfg.StudyAccountName = studyAccount;
                    string studySid;
                    if (AccountSidHelper.TryResolveNameToSid(studyAccount, out studySid))
                    {
                        cfg.StudyAccountSid = studySid;
                    }
                }

                // 允許重裝精靈更新或保留 StudyFolderPath
                if (args.Length > 3)
                {
                    cfg.StudyFolderPath = studyFolder;
                }

                cfg.Normalize();
                JsonStorage.SaveAtomic(StudyPaths.ConfigPath, cfg);
                Console.WriteLine(string.Format("Config saved: Main={0} ({1}), Study={2} ({3}), Folder={4}",
                    cfg.MainAccountName, cfg.MainAccountSid, cfg.StudyAccountName, cfg.StudyAccountSid, cfg.StudyFolderPath));
                return 0;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Failed to initialize config.json: " + ex.Message);
                return 1;
            }
        }
    }
}
