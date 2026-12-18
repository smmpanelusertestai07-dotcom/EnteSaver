// sp-e2e lane (Unity only: the Godot game has no counterpart): Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Apps.cs.
// MIXED APPS IN ONE GROUP. The Godot game (1.14.x) and this Unity port both say the gun numbers "wv" 2, so a relay group (a
// lobby DUO / SQUAD group, a custom room: a room is a group, Cloud.Rooms.cs) can hold a phone of each. Only this port plays
// on the match server: a Godot phone never asks it for a seat or a room's place, so a Unity leader's group search, DUEL or
// room START waits for ever for it; and a Godot leader's match is the relay's own, which this port does not play. The
// Godot game is not changed (rule A19), so this port tells the two apart by itself:
// - every group room message of this port's says "app": "unity" (GroupPacket, beside "bt": inside the text a leader's,
//   member's or room host's signature covers; the Godot game reads the keys it knows and leaves this one);
// - what each sender said is written down for the group's life (OnGroup: HeardApp; a table of its own, made anew for
//   each group: Group "gid");
// - a leader of this port refuses START (the group's DUO / SQUAD search, its DUEL, PLAY AGAIN TOGETHER, a room's START:
//   LobbyOnline) while a member was heard without the marker: OtherAppMember names the first such member;
// - a member of this port whose leader's roster comes without the marker leaves that group at once (LeaderOfOtherApp: a
//   lobby group with "gleave" and GroupNotice, which the lobby says once under ANOTHER VERSION; a room with "gleave" and
//   the room's own notice, as a host of other gun numbers: RoomGone).
// A member never heard from (none in the game: the leader lets a member in on its "gjoin") is not refused. The words
// follow the Godot game's own for a player of another version (lobby_friends.gd _other_version: "ANOTHER VERSION", "%s
// plays another version of the game: ... Both players need the latest update.").
using System;
using WolfArena.Core;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        /// The marker's key and value in a group room message of this port's.
        public const string APP_KEY = "app";
        public const string APP = "unity";

        /// The notice's title (lobby_friends.gd _other_version's).
        public const string OTHER_APP_TITLE = "ANOTHER VERSION";

        /// A leader's START while `%s` (a member's name) plays the Godot game.
        public const string OTHER_APP_MEMBER =
            "%s plays another version of the game: the match cannot start. Ask them to install the latest update, then press START again.";

        /// A member that left its group because its leader `%s` plays the Godot game.
        public const string OTHER_APP_LEADER =
            "Your group's leader %s plays another version of the game, so you left the group. Ask them to install the latest update.";

        /// A room player that left the room of a host of the Godot game (`%s` the room's code): the words of a host of
        /// other gun numbers (OnGroster's).
        public const string ROOM_OTHER_APP = "ROOM %s: ITS HOST PLAYS ANOTHER VERSION";

        /// A player without a name of its own in the words above.
        public const string APP_SOMEONE = "A player";

        /// Why this phone left its lobby group (OTHER_APP_LEADER): the lobby says it once (under OTHER_APP_TITLE) and clears
        /// it. "" none.
        public string GroupNotice = "";

        /// Whether this phone's group messages say the marker: always in the game; a test's phone of the Godot game says
        /// none.
        internal bool SaysApp = true;

        GDict apps = new GDict();        // what each sender in the group appsGid said it is: {id: true this port's, false not}
        string appsGid = "";

        // the table of this phone's group now (a new group, or none: a new, empty one)
        GDict AppsNow()
        {
            string gid = GV.Str(Group.Get("gid", ""));
            if (!string.Equals(gid, appsGid, StringComparison.Ordinal))
            {
                apps = new GDict();
                appsGid = gid;
            }
            return apps;
        }

        /// Whether a group room message says it comes from this port.
        public static bool IsUnityApp(GDict d) => d != null && d.Get(APP_KEY) is string s && string.Equals(s, APP, StringComparison.Ordinal);

        // GroupPacket: the marker, beside "bt", before the message is signed
        void MarkApp(GDict d)
        {
            if (SaysApp)
                d[APP_KEY] = APP;
        }

        /// What `id`, a sender in this phone's group, said it is (OnGroup, for each message heard): this port's (true) or
        /// another app's (false). Kept until the group closes.
        public void HeardApp(string id, bool unity)
        {
            if (Group.IsEmpty() || string.IsNullOrEmpty(id))
                return;
            AppsNow()[id] = unity;
        }

        /// What `id` said it is in this phone's group: true this port's, false another app's, null not heard yet.
        public bool? AppOf(string id)
        {
            if (!Group.IsEmpty() && !string.IsNullOrEmpty(id) && AppsNow().Get(id) is bool unity)
                return unity;
            return null;
        }

        /// The name of the first member of this phone's group (not this phone) heard without the marker: one that plays
        /// the Godot game ("" none, or no group). A leader's START waits until it is "".
        public string OtherAppMember()
        {
            if (Group.IsEmpty())
                return "";
            GDict heard = AppsNow();
            foreach (object o in GroupList())
            {
                if (!(o is GDict m))
                    continue;
                string id = GV.Str(m.Get("id", ""));
                if (id.Length == 0 || id == MyId || !(heard.Get(id) is bool unity) || unity)
                    continue;
                string name = GV.Str(m.Get("name", ""));
                return name.Length != 0 ? name : APP_SOMEONE;
            }
            return "";
        }

        // OnGroup's "groster" of this phone's leader: false when the leader says the marker (the roster goes on to
        // OnGroster); else this phone leaves the group (a room: its host's room) with the notice, and true
        bool LeaderOfOtherApp(GDict d)
        {
            if (IsUnityApp(d))
                return false;
            string leader = GV.Str(Group.Get("leader", ""));
            string name = APP_SOMEONE;
            foreach (object o in GroupList())
            {
                if (o is GDict m && GV.Str(m.Get("id", "")) == leader && m.Get("name") is string n && n.Length != 0)
                    name = n;
            }
            if (InRoom())
            {
                GroupSend(new GDict { { "k", "gleave" } });     // (its host drops this phone at once: no wait for the silence)
                RoomGone(ROOM_OTHER_APP);
                return true;
            }
            GroupNotice = GStr.Format(OTHER_APP_LEADER, name);
            GroupClose(true);                                    // ("gleave": the leader drops this phone)
            GroupChanged?.Invoke();
            return true;
        }
    }
}
