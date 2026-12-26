using System;
using System.Collections.Generic;
namespace TaskbarPlayer.Tests
{
    static class Program
    {
        static SessionInfo S(string id, bool playing, bool cur) { return new SessionInfo { Id = id, Playing = playing, IsSystemCurrent = cur }; }
        static int Main(string[] a)
        {
            string only = a.Length > 0 ? a[0] : "";
            if (only == "" || only == "layout") LayoutTests.Run();
            if (only == "" || only == "spotify") SpotifyTests.Run();
            if (only == "" || only == "picker")
            {
                T.Eq(-1, SessionPicker.Pick(new List<SessionInfo>(), null, null), "picker empty");
                var l = new List<SessionInfo> { S("a", false, true), S("b", true, false), S("c", true, false) };
                T.Eq(1, SessionPicker.Pick(l, null, null), "picker prefers playing");
                T.Eq(2, SessionPicker.Pick(l, "c", null), "picker stays on shown while it plays");
                T.Eq(1, SessionPicker.Pick(l, "a", null), "picker leaves paused for playing");
                T.Eq(0, SessionPicker.Pick(l, "c", "a"), "picker pinned wins");
                T.Eq(1, SessionPicker.Pick(l, null, "gone"), "picker missing pin ignored");
                var p = new List<SessionInfo> { S("a", false, true), S("b", false, false) };
                T.Eq(1, SessionPicker.Pick(p, "b", null), "picker keeps shown when all paused");
                T.Eq(0, SessionPicker.Pick(p, null, null), "picker system current");
                var q = new List<SessionInfo> { S("a", true, false), S("b", true, true) };
                T.Eq(1, SessionPicker.Pick(q, null, null), "picker playing and current first");
            }
            Console.WriteLine("passed " + T.Passed + ", failed " + T.Failed);
            return T.Failed == 0 ? 0 : 1;
        }
    }
}
