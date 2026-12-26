// The word NEW on WARDROBE's cards: this game's own, the Godot game has none. The four people who came with this version are new
// for a week after its first start on the phone, each until the player has looked at them once. Kept in a small file of its own,
// user://looks_new.json {"since": unix time of that start, "opened": [ids]}, and not in the profile: the profile's "created" is
// years old for a player who updates. DELETE MY DATA takes it with the other .json files (SettingsAccount.EraseFiles).
// Tests: Tests/UI/WardrobeTests.Signs.cs.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    public static class NewLooks
    {
        public const string PATH = "user://looks_new.json";

        /// <summary>How long after the first start a look is new (s).</summary>
        public const long FOR_S = 7L * 86400L;

        /// <summary>The looks that came with this version.</summary>
        public static readonly ReadOnlyCollection<string> IDS = Array.AsReadOnly(new[] { "w_jugnu", "w_koel", "m_garaj", "m_cheel" });

        static readonly HashSet<string> opened = new HashSet<string>(StringComparer.Ordinal);
        static long since;                  // 0: not started: nothing is new

        /// <summary>A lobby starts: the file is read; the first time the week begins now. So it does when the phone's clock has gone
        /// back behind the week's start.</summary>
        public static void Start()
        {
            opened.Clear();
            since = 0L;
            long now = Now();
            if (now <= 0L || !Services.TryGet(out IFileStore files) || files == null)
                return;
            var data = new GDict();
            if (files.Exists(PATH) && files.ReadText(PATH) is string text && GodotJson.TryParse(text, out object read, out _, out _) && read is GDict d)
                data = d;
            since = data.Get("since") is long s ? s : data.Get("since") is double f ? (long)f : 0L;
            if (data.Get("opened") is List<object> ids)
                foreach (object id in ids)
                    if (id is string known && IDS.Contains(known))
                        opened.Add(known);
            if (since > 0L && since <= now)
                return;
            since = now;
            Write(files);
        }

        /// <summary>Whether a look's card says NEW now.</summary>
        public static bool Is(string id)
        {
            if (since == 0L || id == null || opened.Contains(id) || !IDS.Contains(id))
                return false;
            long now = Now();
            return now >= since && now < since + FOR_S;
        }

        /// <summary>The player has looked at it: never new again.</summary>
        public static void Open(string id)
        {
            if (!Is(id))
                return;
            opened.Add(id);
            if (Services.TryGet(out IFileStore files) && files != null)
                Write(files);
        }

        static void Write(IFileStore files)
        {
            var ids = new List<object>();
            foreach (string id in IDS)
                if (opened.Contains(id))
                    ids.Add(id);
            GameState.WriteJson(files, PATH, new GDict { ["since"] = since, ["opened"] = ids });
        }

        static long Now() => Services.TryGet(out IClock clock) && clock != null ? (long)clock.UnixTime : 0L;
    }
}
