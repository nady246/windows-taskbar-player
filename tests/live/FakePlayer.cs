// A silent player that reports to Windows like a real one. Usage: FakePlayer.exe  (rename to FakeSpotify.exe to look like Spotify)
using System;using System.IO;using System.Threading;using System.Threading.Tasks;using System.Runtime.InteropServices;
using Windows.Media;using Windows.Media.Core;using Windows.Media.Playback;using Windows.Storage;using Windows.Storage.Streams;
class FakePlayer
{
    static void Main(string[] a) { Run(a.Length > 0 ? a[0] : ".").Wait(); }
    static async Task Run(string dir)
    {
        dir = Path.GetFullPath(dir); string wav = Path.Combine(dir, "silence.wav"), log = Path.Combine(dir, "player.log"); File.WriteAllText(log, "");
        using (var w = new BinaryWriter(File.Create(wav)))
        {
            int n = 8000 * 200; w.Write(0x46464952); w.Write(36 + n); w.Write(0x45564157); w.Write(0x20746d66); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(8000); w.Write(8000); w.Write((short)1); w.Write((short)8); w.Write(0x61746164); w.Write(n);
            var b = new byte[n]; for (int i = 0; i < n; i++) b[i] = 128; w.Write(b);
        }
        var list = new MediaPlaybackList(); string[,] t = { { "First Song", "The Testers" }, { "שיר שני עם שם ארוך במיוחד שלא נכנס בשורה", "להקת הבדיקה, אורחת" }, { "Third", "" } };
        string own = Path.Combine(dir, "tracks.txt");          // optional: three lines of title|artist
        if (File.Exists(own)) { var l = File.ReadAllLines(own); for (int i = 0; i < 3; i++) { t[i, 0] = l[i].Split('|')[0]; t[i, 1] = l[i].Split('|')[1]; } }
        for (int i = 0; i < 3; i++)
        {
            var item = new MediaPlaybackItem(MediaSource.CreateFromStorageFile(await StorageFile.GetFileFromPathAsync(wav)));
            var p = item.GetDisplayProperties(); p.Type = MediaPlaybackType.Music; p.MusicProperties.Title = t[i, 0]; p.MusicProperties.Artist = t[i, 1];
            string png = Path.Combine(dir, "cover" + i + ".png"); if (File.Exists(png)) p.Thumbnail = RandomAccessStreamReference.CreateFromFile(await StorageFile.GetFileFromPathAsync(png));
            item.ApplyDisplayProperties(p); list.Items.Add(item);
        }
        list.AutoRepeatEnabled = true;
        var player = new MediaPlayer { Source = list, AutoPlay = true, Volume = 0 };
        list.CurrentItemChanged += delegate { File.AppendAllText(log, "item " + list.CurrentItemIndex + "\n"); };
        player.PlaybackSession.PlaybackStateChanged += delegate(MediaPlaybackSession s, object o) { File.AppendAllText(log, "state " + s.PlaybackState + "\n"); };
        player.PlaybackSession.SeekCompleted += delegate(MediaPlaybackSession s, object o) { File.AppendAllText(log, "seek " + (int)s.Position.TotalSeconds + "\n"); };
        Thread.Sleep(Timeout.Infinite); GC.KeepAlive(player);
    }
}
