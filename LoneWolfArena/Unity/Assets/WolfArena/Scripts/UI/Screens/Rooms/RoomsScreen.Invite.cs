// INVITE inside a CUSTOM ROOM (RoomInvite), ported from scripts/lobby_friends.gd room_invite and _in_this_room: a popup over the room's
// page with what to send (the room's ID, the host's password with it) and COPY, and the friends online now who are not in the room, each
// with INVITE: it goes to them as a friends chat message, which only their phone can read (Cloud.SendFriendChat). No friend online:
// the line that says to send the ID oneself. The friends, who is online and the message are the lobby's social screens' (RoomsEnv.Social:
// without a lobby there is nobody to list).
// Node names: RoomInvitePopup, RoomInviteText (Godot's RoomShare: that name is the SHARE button's here), RoomShareCopy, RoomInviteNone,
// RoomInviteHead, RoomInviteName, RoomInvite_<the start of the friend's ID>.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        /// <summary>At most this many friends are listed.</summary>
        const int INVITE_MAX = 6;
        const string JOIN_MY_ROOM = "JOIN MY CUSTOM ROOM! ";      // (what the popup leaves out of the text it sends)
        const string NOBODY_ONLINE = "No friend is online right now. Send them the room ID yourself: they type it in CUSTOM ROOM.";

        void OpenInvite()
        {
            bool host = link.RoomCode != "";
            string text = RoomTexts.ShareRoom(host ? link.RoomCode : link.JoiningCode(), host, link.RoomPin);
            UiBox v = OpenPopup("INVITE TO THE ROOM", 720f, null);
            popup.name = "RoomInvitePopup";
            UiBox line = HBox(12);
            Label what = UiKit.Label(text.StartsWith(JOIN_MY_ROOM, StringComparison.Ordinal) ? text.Substring(JOIN_MY_ROOM.Length) : text, 22, UiKit.TEXT, "heavy");
            what.name = "RoomInviteText";
            what.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(what, UiLayout.SIZE_EXPAND_FILL);
            line.AddChild(what);
            UiButton copy = UiKit.Button("COPY", 17, "light", new Vector2(110f, UiKit.TOUCH_MIN));
            copy.name = "RoomShareCopy";
            copy.Pressed += () =>
            {
                env.ClipboardSet(text);
                UiKit.SetCaption(copy, "COPIED");
            };
            line.AddChild(copy);
            v.AddChild(line);
            SocialLobby social = env.Social?.Invoke();
            List<string> online = FriendsToInvite(social);
            if (online.Count == 0)
            {
                v.AddChild(Wrapped(NOBODY_ONLINE, 18, UiKit.TEXT_DIM, "semi", 640f, "RoomInviteNone"));
                return;
            }
            Label head = UiKit.Label("FRIENDS ONLINE", 17, UiKit.TEXT_DIM, "bold");
            head.name = "RoomInviteHead";
            v.AddChild(head);
            foreach (string id in online)
                v.AddChild(InviteRow(social, id, text));
        }

        /// <summary>The friends to offer: online now, not blocked, not in the room already; INVITE_MAX at most.</summary>
        List<string> FriendsToInvite(SocialLobby social)
        {
            var online = new List<string>();
            if (social == null || !(social.Game.Profile.Get("friends") is GDict friends))
                return online;
            foreach (string id in friends.Keys())
                if (online.Count < INVITE_MAX && social.Link.Peers.Has(id) && !social.Game.IsBlocked(id) && MemberOf(id) == null)
                    online.Add(id);
            return online;
        }

        /// <summary>One friend's row: their name and INVITE (SENT once it went; WAIT: a message a second at most, or CANNOT: to be tapped
        /// again).</summary>
        UiBox InviteRow(SocialLobby social, string id, string text)
        {
            UiBox row = HBox(12);
            GDict peer = social.Link.Peers.Get(id) as GDict ?? new GDict();
            Label who = UiKit.Ellipsis(UiKit.Label(GV.Str(peer.Get("name", "PLAYER")), 20, UiKit.TEXT, "bold"));
            who.name = "RoomInviteName";
            who.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(who, UiLayout.SIZE_EXPAND_FILL);
            row.AddChild(who);
            UiButton b = UiKit.Button("INVITE", 17, "primary", new Vector2(150f, UiKit.TOUCH_MIN));
            b.name = "RoomInvite_" + SocialTexts.FriendCode(id);
            b.Pressed += () =>
            {
                string why = social.Link.SendFriendChat(id, text);
                b.Disabled = why == "";
                UiKit.SetCaption(b, why == "" ? "SENT" : why == "WAIT" ? "WAIT" : "CANNOT");
            };
            row.AddChild(b);
            return row;
        }
    }
}
