using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace TaskbarPlayer
{
    public sealed class Settings
    {
        public bool HideWhenIdle { get; set; }
        public bool AllMonitors { get; set; }
        public bool Welcomed { get; set; }
        public bool SpotifyLater { get; set; }
        public bool? SpinDisc { get; set; }            // null follows the animation setting in Windows
        public string Language { get; set; }            // "en" on a new install, "he", or null to follow Windows
        public string SpotifyClientId { get; set; }
        public string SpotifyPreviousId { get; set; }   // the app being replaced, until the new one is connected

        public static string FolderForTests;
        public static string Folder
        {
            get { return FolderForTests ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TaskbarPlayer"); }
        }
        static string FilePath { get { return Path.Combine(Folder, "settings.json"); } }

        public static Settings Load() { Flush(); return Load(FilePath); }

        public static Settings Load(string path)
        {
            if (!File.Exists(path)) return new Settings { AllMonitors = true, Language = "en" };
            try
            {
                return new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(path, Encoding.UTF8)) ?? new Settings();
            }
            catch (Exception e) { Log.Write("settings load", e); return new Settings(); }
        }

        static Task writing = Task.FromResult(0);      // one after the other, so the last one stays

        /// <summary>The disk may be slow just now, so the click that changed a setting doesn't wait for it.</summary>
        public void Save()
        {
            string path = FilePath; byte[] data = Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(this));
            writing = writing.ContinueWith(delegate
            {
                try { SafeFile.Write(path, data); }
                catch (Exception e) { Log.Write("settings save", e); }
            }, TaskScheduler.Default);
        }

        /// <summary>Before leaving: waits until everything is on the disk.</summary>
        public static void Flush() { writing.Wait(3000); }
    }

    public static class SafeFile
    {
        /// <summary>Writes beside the target and swaps, so a crash never leaves half a file.</summary>
        public static void Write(string path, byte[] data)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllBytes(tmp, data);
            if (File.Exists(path)) File.Replace(tmp, path, null); else File.Move(tmp, path);
        }
    }

    public static class Log
    {
        static readonly object gate = new object();
        static string last;
        public static void Write(string where, Exception e)
        {
            try
            {
                lock (gate)
                {
                    string text = where + ": " + e.GetType().Name + " 0x" + e.HResult.ToString("X8") + " " + e.Message;
                    if (text == last) return;                 // a repeating fault must not fill the disk
                    last = text;
                    Directory.CreateDirectory(Settings.Folder);
                    string path = Path.Combine(Settings.Folder, "app.log");
                    if (File.Exists(path) && new FileInfo(path).Length > 256 * 1024) File.Delete(path);
                    File.AppendAllText(path, DateTime.Now.ToString("s") + " " + text + Environment.NewLine + e.StackTrace + Environment.NewLine);
                }
            }
            catch { }
        }
    }
}
