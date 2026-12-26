using System.Collections.Generic;

namespace TaskbarPlayer
{
    public sealed class SessionInfo { public string Id; public bool Playing; public bool IsSystemCurrent; }

    /// <summary>Which player to show when several report to Windows.</summary>
    public static class SessionPicker
    {
        public static int Pick(IList<SessionInfo> all, string shownId, string pinnedId)
        {
            int shown = -1, current = -1, playing = -1;
            for (int i = 0; i < all.Count; i++)
            {
                if (pinnedId != null && all[i].Id == pinnedId) return i;
                if (shown < 0 && all[i].Id == shownId) shown = i;
                if (current < 0 && all[i].IsSystemCurrent) current = i;
                if (all[i].Playing && (playing < 0 || (all[i].IsSystemCurrent && !all[playing].IsSystemCurrent))) playing = i;
            }
            if (shown >= 0 && all[shown].Playing) return shown;   // don't jump away from what is playing
            if (playing >= 0) return playing;
            if (shown >= 0) return shown;
            if (current >= 0) return current;
            return all.Count > 0 ? 0 : -1;
        }
    }
}
