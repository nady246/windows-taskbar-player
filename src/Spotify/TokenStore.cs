using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace TaskbarPlayer
{
    /// <summary>Keeps the Spotify tokens in a file only this Windows user can decrypt.</summary>
    public sealed class DpapiTokenStore : ITokenStore
    {
        static readonly byte[] Salt = Encoding.ASCII.GetBytes("TaskbarPlayer.v1");
        readonly string path = Path.Combine(Settings.Folder, "spotify.bin");

        public string Load()
        {
            try
            {
                if (!File.Exists(path)) return null;
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(path), Salt, DataProtectionScope.CurrentUser));
            }
            catch (Exception e) { Log.Write("token load", e); return null; }
        }

        public void Save(string json)
        {
            SafeFile.Write(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(json), Salt, DataProtectionScope.CurrentUser));
        }

        public void Clear()
        {
            try { File.Delete(path); File.Delete(path + ".tmp"); }
            catch (Exception e) { Log.Write("token clear", e); }
        }
    }
}
