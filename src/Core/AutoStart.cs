using System;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;

namespace TaskbarPlayer
{
    /// <summary>"Start with Windows", through the package's startup task.</summary>
    public static class AutoStart
    {
        const string Id = "TaskbarPlayerStartup";

        public static bool Packaged
        {
            get { try { return Package.Current != null; } catch (Exception) { return false; } }
        }

        public static async Task<StartupTaskState?> GetAsync()
        {
            if (!Packaged) return null;
            try { return (await StartupTask.GetAsync(Id)).State; }
            catch (Exception e) { Log.Write("startup get", e); return null; }
        }

        public static async Task<StartupTaskState?> SetAsync(bool on)
        {
            try
            {
                var t = await StartupTask.GetAsync(Id);
                if (on) return await t.RequestEnableAsync();
                t.Disable(); return t.State;
            }
            catch (Exception e) { Log.Write("startup set", e); return null; }
        }

        public static bool LaunchedByWindows
        {
            get
            {
                if (!Packaged) return false;
                try { var a = AppInstance.GetActivatedEventArgs(); return a != null && a.Kind == ActivationKind.StartupTask; }
                catch (Exception) { return false; }
            }
        }
    }
}
