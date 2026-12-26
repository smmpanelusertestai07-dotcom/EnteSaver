// The lobby's chat panel: the lines the chat says itself (new in Unity: Tools/ported_from/lobby.txt). They stand in the middle, without a
// box, in pale teal, between the messages: who came into the team or the custom room and who left it, a room's map, and before the
// first message of the day (at the end while there is none) one sentence every player should know. They are made on this phone from what it knows of
// the group anyway: nothing of them is sent, and no message of a player can look like one (a message has its row with picture and name).
// Node name: ChatSaid.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class SocialChat
    {
        public const string CAUTION = "NEVER SEND A CODE OR MONEY TO ANYBODY";
        const int SAID_MAX = 20;            // a room many come to and leave: the newest ones
        const float SAID_ALPHA = 0.8f;
        static readonly List<SaidLine> NO_LINES = new List<SaidLine>();

        public static string CameText(string name) => name + " IS HERE";
        public static string LeftText(string name) => name + " LEFT";
        public static string MapText(string map) => "MAP: " + map;

        /// <summary>One of these lines: its text, the message it was said after (null: before the first), and its number in this
        /// group.</summary>
        sealed class SaidLine
        {
            public string Text;
            public object After;
            public int Number;
        }

        /// <summary>What was said of one group (a team or a custom room), and who is in it. It outlives the lobby's screens, as the
        /// group and its messages do: a match lies between two lobbies.</summary>
        sealed class GroupSays
        {
            public GameState Of;
            public string Gid = "";
            public readonly Dictionary<string, string> Here = new Dictionary<string, string>(StringComparer.Ordinal);      // id -> name
            public readonly List<SaidLine> Lines = new List<SaidLine>();
            public int Said;
        }

        static GroupSays says = new GroupSays();

        List<SaidLine> SaidIn(string gid) => says.Of == Game && says.Gid == gid ? says.Lines : NO_LINES;

        /// <summary>The group changed (or the lobby opens): who is new in it and who is gone is said in its chat. A player who comes
        /// into a group himself is not told who was there before him: they stand in the column beside the chat.</summary>
        public void WatchGroup()
        {
            string gid = Link.InGroup() ? GV.Str(Link.Group.Get("gid", "")) : "";
            bool first = says.Of != Game || says.Gid != gid;
            if (first)
                says = new GroupSays { Of = Game, Gid = gid };
            if (gid.Length == 0)
                return;
            if (first && Link.InRoom())
                AddLine(gid, MapText(Halls.Name(Maps.OfRoom(Link.RoomRulesNow))));
            var gone = new List<string>(says.Here.Keys);
            foreach (object o in Link.GroupMembers())
            {
                if (!(o is GDict m) || GV.Truthy(m.Get("me", false)))
                    continue;
                string pid = GV.Str(m.Get("id", ""));
                string name = GV.Str(m.Get("name", ""));
                if (!gone.Remove(pid) && (!first || Link.IsGroupLeader()))
                    AddLine(gid, CameText(name));
                says.Here[pid] = name;
            }
            foreach (string pid in gone)
            {
                AddLine(gid, LeftText(says.Here[pid]));
                says.Here.Remove(pid);
            }
        }

        void AddLine(string gid, string text)
        {
            List<object> msgs = Link.GroupMessages(gid);
            says.Lines.Add(new SaidLine { Text = text, After = msgs.Count == 0 ? null : msgs[msgs.Count - 1], Number = ++says.Said });
            if (says.Lines.Count > SAID_MAX)
                says.Lines.RemoveAt(0);
        }

        /// <summary>The day of a time, by this phone's clock and time zone.</summary>
        long Day(long ts) => (long)Math.Floor((ts + (double)s.Env.Bias()) / 86400.0);

        long Today() => Day(s.Env.Now());

        void Say(string text)
        {
            Color c = UiKit.ACCENT_LINE;
            c.a = SAID_ALPHA;
            Label l = SocialKit.Wrapped(text, 17, c, "semi");
            l.name = "ChatSaid";
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            list.AddChild(l);
        }
    }
}
