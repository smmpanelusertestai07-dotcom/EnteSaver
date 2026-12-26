// Social lane: the group's popups and notices around the lobby (scripts/lobby_friends.gd's groups part, lobby_social.gd's
// GROUP CODE keypad and code ask, lobby_net.gd's ask_toast, on main):
//  - a GROUP INVITE came in (Cloud.group_invited): the social panel's status answers first (JOIN ME ANYTIME joins at once
//    with a notice, BUSY declines), else GROUP INVITE "<NAME> invites you to their group" with BLOCK (asked first), DECLINE
//    (also X and back) and ACCEPT; behind a busy popup or a loading match it waits and shows when that popup closes
//    (SocialFriends' _on_modal_closed: ShowWaitingInvite). A version the server no longer takes: ACCEPT declines it and
//    shows UPDATE NEEDED. An invite nobody answered in Cloud.INVITE_TIMEOUT_MS takes its popup with it and a notice says so
//    (not as Godot: there the popup stayed, with a yellow ACCEPT that did nothing any more).
//  - GROUP CODE (OpenPad): a keypad for a friend's Cloud.CODE_LEN-digit group code: light grey keys CodeKey_<0-9>,
//    CodeKeyBack (yellow), CodeKeyGo (the yellow tick: Cloud.join_group_code) and CodeKeyPaste above them; the line under
//    it follows Cloud.code_state and the pad closes once the join it started let this player in. Not in Godot (Tools/
//    ported_from/gap_away.txt): a join that nobody answers goes on for minutes, so the line says why that may be, CodePadCancel
//    ends it, and so does closing the pad.
//  - the leader: a player typed this group's code while JOIN BY CODE is off (Cloud.code_asked): a notice at the top
//    "<NAME> WANTS TO JOIN" with ACCEPT and DECLINE for Cloud.CODE_ASK_WAIT_MS (no answer: no); an ACCEPT that cannot let
//    them in any more says why (COULD NOT LET <NAME> IN).
// Node names: GroupInvitePopup (GroupInviteText, GroupInviteBlock, DeclineButton, AcceptButton), CodePad (CodePadShown,
// CodeKeyPaste, CodePadCancel, CodeKey_<n>, CodeKeyBack, CodeKeyGo, CodePadState), AskLayer (AskToast: AskText, AskAccept, AskDecline).
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The GROUP INVITE popup, the GROUP CODE keypad and the code ask's notice.</summary>
    public sealed class SocialGroup
    {
        public const float TOAST_TOP = 10f;
        public const float TOAST_STEP = 84f;

        readonly SocialLobby s;
        Label padShown;
        Label padState;
        UiButton padCancel;
        string padDigits = "";
        bool padAsked;
        bool listening;
        string inviter = "";            // whose GROUP INVITE stands on the screen, not answered yet ("": none)
        InviteCard card;                // the one invitation on the screen (a GROUP INVITE or a custom room's)
        double waited;                  // how long the GROUP INVITE here has been waiting
        readonly List<Ask> asks = new List<Ask>();

        /// <summary>One open ask_toast: its notice, its row, the time left and its two answers.</summary>
        sealed class Ask
        {
            public UiPanel Panel;
            public int Slot;
            public double Left;
            public Action Accept, Decline;
            public bool Done;
        }

        public SocialGroup(SocialLobby owner)
        {
            s = owner;
        }

        ISocialLink Link => s.Link;
        GameState Game => s.Game;

        bool Alive(VisualElement e)
        {
            var m = s.Dialogs.Modal;
            return e != null && m != null && (m == e || m.Contains(e));
        }

        /// <summary>The group's links to the online service (build's code_asked, lobby_friends.gd's group_invited).</summary>
        public void Connect()
        {
            if (listening)
                return;
            listening = true;
            Link.GroupInvited += OnGroupInvited;
            Link.GroupChanged += OnInviteOver;
            Link.CodeAsked += OnCodeAsked;
        }

        public void Disconnect()
        {
            if (!listening)
                return;
            listening = false;
            Link.GroupInvited -= OnGroupInvited;
            Link.GroupChanged -= OnInviteOver;
            Link.CodeAsked -= OnCodeAsked;
            inviter = "";
            CloseCard();
            for (int i = asks.Count - 1; i >= 0; i--)
                asks[i].Panel.RemoveFromHierarchy();
            asks.Clear();
        }

        // ---------------------------------------------------------------- GROUP INVITE in

        void ShowCard(InviteCard c)
        {
            CloseCard();
            card = c;
            s.Dialogs.Root.Add(c);
            UiLayout.KeepCanvasLayers(s.Dialogs.Root);                  // (under the notices at the top and a match's loading)
        }

        void CloseCard()
        {
            card?.RemoveFromHierarchy();
            card = null;
        }

        bool Asked => card != null && card.name == InviteCard.TEAM;

        /// <summary>The picture of a player's card.</summary>
        Sprite ArtOf(string id)
        {
            object mine = GameState.DEFAULT_PROFILE["avatar"];
            return SocialKit.AvatarArt(GV.Str(Link.Directory.Get(id) is GDict of ? of.Get("avatar", mine) : mine), Game);
        }

        /// <summary>_on_group_invited: its card at once, unless a match loads (then when the lobby is back). Not as Godot
        /// (Tools/ported_from/pages.txt): an open window is not taken away; a notice says it, and the card shows when that window
        /// closes. A version the server no longer takes never joins by itself.</summary>
        void OnGroupInvited(string who)
        {
            // The social panel's status: JOIN ME ANYTIME joins at once, BUSY declines.
            string said = !s.Env.Loading() ? SocialTexts.InviteAnswer(SocialTexts.Status(Game)) : "ask";
            if (said == "accept" && s.Env.NeedsUpdate())
                said = "ask";
            if (InviteCard.Quiet(s.Env.Now()))
                said = "decline";
            switch (said)
            {
                case "accept":
                    Link.AnswerGroupInvite(true);
                    s.Toast(GStr.Format("YOU JOINED %s'S TEAM", who), "JOIN ME ANYTIME", () => { });
                    return;
                case "decline":
                    Link.AnswerGroupInvite(false);
                    return;
            }
            waited = 0.0;
            s.Play("ui_select", 0.0);
            if (GV.Truthy(Game.Settings.Get("vibration", true)))
                s.Vibrate(250);
            if (s.Env.Loading())
                return;
            if (s.Dialogs.Modal == null)
                ShowGroupInvite(who);
            else
                s.Toast(SocialTexts.GroupInviteText(who), "TAP TO ANSWER", FromTheNotice, "v_friend_add");
        }

        /// <summary>The notice over an open window, tapped: the window makes room for the card (not one that asks something or is being
        /// typed in: the card waits for it).</summary>
        void FromTheNotice()
        {
            if (Link.GroupInviteFrom().IsEmpty() || s.Friends.PopupBusy())
                return;
            s.Dialogs.CloseModal();
            ShowWaitingInvite();
        }

        /// <summary>_on_modal_closed's group part: a GROUP INVITE that waited behind a popup shows now.</summary>
        public void ShowWaitingInvite()
        {
            GDict gi = Link.GroupInviteFrom();
            if (!gi.IsEmpty() && !Asked)
                ShowGroupInvite(GV.Str(gi.Get("name", "PLAYER")));
        }

        /// <summary>The invite on the screen is no more, and nobody answered it (Cloud.TickInvites: it waited too long): its card
        /// goes, as a duel challenge's popup does (SocialFriends.OnInviteCancelled), and a notice says why (not over a window).</summary>
        void OnInviteOver()
        {
            if (inviter == "" || !Link.GroupInviteFrom().IsEmpty())
                return;
            string who = inviter;
            inviter = "";
            if (!Asked)
                return;
            CloseCard();
            if (s.Dialogs.Modal == null)
                s.Toast(GStr.Format("%s'S TEAM INVITE RAN OUT", who), "ASK FOR A NEW ONE", () => { });
        }

        /// <summary>This player's word on the invite on the screen.</summary>
        void Answer(bool accept)
        {
            inviter = "";
            CloseCard();
            Link.AnswerGroupInvite(accept);
        }

        /// <summary>_show_group_invite: GROUP INVITE: "&lt;NAME&gt; invites you to their group", NOT NOW and ACCEPT
        /// (Cloud.answer_group_invite(true): this player joins the group; no match starts), BLOCK behind the three dots (asked first).
        /// Not as Godot (Tools/ported_from/pages.txt), where it was a window over the blurred lobby: a card at the edge.</summary>
        public void ShowGroupInvite(string who)
        {
            const double lasts = Cloud.INVITE_TIMEOUT_MS / 1000.0;
            inviter = who;
            ShowCard(new InviteCard(InviteCard.TEAM, "TEAM INVITE", ArtOf(GV.Str(Link.GroupInviteFrom().Get("id", ""))),
                SocialTexts.GroupInviteText(who), "Up to 4 players  ·  The leader starts", "ACCEPT", lasts, lasts - waited, s.Env.Now, who,
                () =>
                {
                    bool old = s.Env.NeedsUpdate();
                    Answer(!old);
                    if (old)
                        s.Env.ShowUpdatePanel?.Invoke();
                },
                () => Answer(false),
                () => AskBlock(GV.Str(Link.GroupInviteFrom().Get("id", "")), who)));
        }

        /// <summary>A friend's INVITE into a custom room (it comes as a message of the chat, where it is a ticket: SocialChat.Ticket): its
        /// card, with JOIN as the ticket has it. False where the notice of every message is right: over a window, over a GROUP INVITE,
        /// for a player who is BUSY, for a room that is full, playing or his own.</summary>
        public bool ShowRoomInvite(string from, string who, string code, string pin)
        {
            if (s.Dialogs.Modal != null || Asked || SocialTexts.InviteAnswer(SocialTexts.Status(Game)) == "decline" || !SocialChat.RoomOpen(code))
                return false;
            GDict card = RoomsHooks.Link?.ByCode(code) ?? new GDict();
            long per = GV.Int(card.Get("size", 0L));
            // (a room that is not on the list: nobody here knows its hall)
            string hall = card.IsEmpty() ? "" : Halls.Name(Maps.OfRoom(RoomTexts.RulesOf(card, false))) + "  ·  ";
            ShowCard(new InviteCard(InviteCard.ROOM, "ROOM INVITE", ArtOf(from), GStr.Format("%s invites you to a custom room", who),
                (per > 0 ? RoomTexts.SizeLine(per) + "  ·  " : "") + hall + "ROOM " + code, SocialChat.TICKET_JOIN,
                InviteCard.ROOM_S, InviteCard.ROOM_S, s.Env.Now, who,
                () =>
                {
                    CloseCard();
                    s.Env.JoinRoom?.Invoke(code, pin);
                },
                CloseCard,
                () => AskBlock(from, who)));
            return true;
        }

        /// <summary>_ask_block_group_inviter: BLOCK on an invitation, asked first: declined and the player blocked; CANCEL leaves the card
        /// as it is.</summary>
        void AskBlock(string id, string who) =>
            s.Dialogs.Confirm("BLOCK PLAYER", SocialTexts.BlockQuestion(who, Game, Link), "BLOCK", () =>
            {
                if (inviter != "")
                    Answer(false);
                CloseCard();
                if (id != "")
                    Game.Block(id, who);
            }, s.Dialogs.CloseModal, true);

        // ---------------------------------------------------------------- GROUP CODE keypad

        /// <summary>pad_text: what the keypad's line says for Cloud.code_state: a leader with JOIN BY CODE off is asked first
        /// (ASKED THE LEADER..., then the join, or THE LEADER SAID NO), else SocialTeam.CodeStateText.</summary>
        public static string PadText(string state)
        {
            switch (state)
            {
                case "waiting": return "ASKED THE LEADER...";
                case "said_no": return "THE LEADER SAID NO";
                case "no_answer": return "THE LEADER DID NOT ANSWER";
            }
            return SocialTeam.CodeStateText(state);
        }

        /// <summary>The keypad's line while nobody has answered for a while (Cloud.CodeQuiet).</summary>
        public const string PAD_QUIET = RoomTexts.CODE_QUIET + "\n" + RoomTexts.JOIN_QUIET_CODE;

        /// <summary>The keypad's line before a code is asked for.</summary>
        string PadHint() => Link.InGroup() ? "LEAVE YOUR TEAM FIRST: a code joins another team."
            : GStr.Format("Enter your friend's %d-digit TEAM CODE. If JOIN BY CODE is off, they are asked first.", Cloud.CODE_LEN);

        /// <summary>The keypad's digits now (tests).</summary>
        public string PadDigits => padDigits;

        /// <summary>open_pad: GROUP CODE, a keypad for a friend's group code; the line under it follows Cloud.code_state
        /// and the pad closes once the join it started let the player in (a player already in a group reads EXIT YOUR
        /// GROUP FIRST there and the pad stays open).</summary>
        public void OpenPad()
        {
            UiBox v = s.Dialogs.OpenModal("TEAM CODE", 520f, true);
            v.name = "CodePad";
            padDigits = "";
            padAsked = false;
            padShown = UiKit.Label("", 34, UiKit.TEXT, "heavy");
            padShown.name = "CodePadShown";
            padShown.style.unityTextAlign = TextAnchor.MiddleCenter;
            UiLayout.SetCustomMinimumSize(padShown, new Vector2(440f, 56f));
            UiKit.SetLabelStyle(padShown, UiKit.Box(new Color(0f, 0f, 0f, 0.5f), 0, 0, Color.clear, 8f));
            v.AddChild(padShown);
            var over = SocialKit.HBox(8);           // (PASTE, and CANCEL beside it while a join goes on)
            UiLayout.SetSizeFlagsHorizontal(over, UiLayout.SIZE_SHRINK_CENTER);
            v.AddChild(over);
            var paste = UiKit.Button("PASTE", 17, "dark", new Vector2(140f, 44f));
            paste.name = "CodeKeyPaste";
            paste.Pressed += () => PadKey("PASTE");
            over.AddChild(paste);
            padCancel = UiKit.Button("CANCEL", 17, "light", new Vector2(140f, 44f));
            padCancel.name = "CodePadCancel";
            padCancel.Pressed += CancelPad;
            UiLayout.SetVisible(padCancel, false);
            over.AddChild(padCancel);
            // Light grey digit keys, the yellow back key and the yellow tick (JOIN) as the 12th key.
            var grid = new UiGrid { Columns = 3, HSeparation = 8, VSeparation = 8 };
            UiLayout.SetSizeFlagsHorizontal(grid, UiLayout.SIZE_SHRINK_CENTER);
            v.AddChild(grid);
            foreach (string k in new[] { "1", "2", "3", "4", "5", "6", "7", "8", "9", "<", "0", "GO" })
            {
                var b = UiKit.Button(k == "GO" ? "" : k, 24, k == "<" || k == "GO" ? "primary" : "light", new Vector2(140f, 60f));
                b.name = k == "<" ? "CodeKeyBack" : (k == "GO" ? "CodeKeyGo" : "CodeKey_" + k);
                if (k == "GO")
                {
                    var tick = UiKit.Icon("v_tick", 34f, UiKit.ON_ACCENT);
                    tick.pickingMode = PickingMode.Ignore;
                    UiKit.Anchor(tick, 0.5f, 0.5f, 0.5f, 0.5f, -17f, -17f, 17f, 17f);
                    b.Add(tick);
                    b.Pressed += () =>
                    {
                        string why = SocialTexts.InTeamWords(Link.JoinGroupCode(padDigits));
                        padAsked = why == "";
                        padState.text = why != "" ? why : PadText(Link.CodeState);
                    };
                }
                else
                {
                    string key = k;
                    b.Pressed += () => PadKey(key);
                }
                grid.Add(b);
            }
            // (in a group already the code cannot be used: said at once, and the pad stays open)
            padState = SocialKit.Wrapped(PadHint(), 17, UiKit.TEXT_DIM, "semi", 440f);
            padState.name = "CodePadState";
            v.AddChild(padState);
            ShowPad();
        }

        /// <summary>_pad_key: a digit, "&lt;" (one back) or "PASTE" (the clipboard's digits, CODE_LEN at most; of what SHARE sent the
        /// code's, and of a room's invitation none).</summary>
        public void PadKey(string k)
        {
            UiKit.Play("ui_click", -4.0);
            if (k == "<")
                padDigits = GStr.Left(padDigits, Math.Max(padDigits.Length - 1, 0));
            else if (k == "PASTE")
            {
                string clip = s.Env.ClipboardGet != null ? s.Env.ClipboardGet() ?? "" : "";
                bool room = RoomTexts.ReadShare(clip, out _, out _);
                padDigits = room ? "" : GStr.Left(RoomTexts.TeamCodeIn(clip), (int)Cloud.CODE_LEN);
                if (padState != null && !padAsked)
                    padState.text = room ? RoomTexts.ROOM_NOT_TEAM : PadHint();
            }
            else if (padDigits.Length < Cloud.CODE_LEN)
                padDigits += k;
            ShowPad();
        }

        /// <summary>CANCEL: the join that goes on ends, and the pad waits for a code again.</summary>
        void CancelPad()
        {
            Link.CancelGroupCode();
            padAsked = false;
            UiLayout.SetVisible(padCancel, false);
            if (padState != null)
                padState.text = PadHint();
        }

        void ShowPad()
        {
            if (padShown != null && Alive(padShown))
                padShown.text = padDigits != "" ? Cloud.CodeDisplay(padDigits) : new string('-', (int)Cloud.CODE_LEN);
        }

        /// <summary>_follow_pad: every frame while the keypad is open: it closes once the join this pad started let the
        /// player in, and its line follows Cloud.code_state. Closed by the player, it takes a join along that nobody has answered:
        /// that one would go on for minutes, and put him into the team while he does something else.</summary>
        void FollowPad()
        {
            if (padState == null)
                return;
            if (!Alive(padState))
            {
                padState = null;
                if (padAsked && Link.CodeState == "asking")
                    Link.CancelGroupCode();
                return;
            }
            // Closes once the join this pad started let the player in (not for a player who was in a group already:
            // their JOIN reads EXIT YOUR GROUP FIRST and the pad stays).
            if (padAsked && Link.InGroup())
            {
                padState = null;
                s.Dialogs.CloseModal();
                return;
            }
            string code = Link.CodeState;
            string st = Link.CodeQuiet() ? PAD_QUIET : PadText(code);
            if (padAsked && st != "" && padState.text != st)
                padState.text = st;
            bool goesOn = padAsked && (code == "asking" || code == "waiting" || code == "in");
            if (UiLayout.IsVisible(padCancel) != goesOn)
                UiLayout.SetVisible(padCancel, goesOn);
        }

        // ---------------------------------------------------------------- the code ask (the leader's notice)

        /// <summary>_on_code_asked: a notice "&lt;NAME&gt; WANTS TO JOIN" with ACCEPT and DECLINE for Cloud.CODE_ASK_WAIT_MS (no
        /// answer: no).</summary>
        void OnCodeAsked(string id, string who)
        {
            AskToast(GStr.Format("%s WANTS TO JOIN", who), Cloud.CODE_ASK_WAIT_MS / 1000.0,
                () => AcceptCodeAsk(id, who), () => Link.AnswerCodeAsk(id, false));
        }

        /// <summary>accept_code_ask: ACCEPT on that notice. When the join cannot go through any more (a match, a room or a
        /// search meanwhile, or the group filled up) the joiner was told no, and the leader reads why nothing happened.</summary>
        public bool AcceptCodeAsk(string id, string who)
        {
            GDict answer = Link.AnswerCodeAsk(id, true);
            if (GV.Str(answer.Get("t", "")) == "gin")
                return true;
            s.Toast(GStr.Format("COULD NOT LET %s IN", who), CodeRefusalText(answer), () => { });
            return false;
        }

        /// <summary>code_refusal_text: why ACCEPT let nobody in, from Cloud.answer_code_ask's answer: the ask ran out ({}),
        /// the group filled up meanwhile ("gno" {"full"}), or this phone cannot take players in now ("gno" {"no"}).</summary>
        public static string CodeRefusalText(GDict answer)
        {
            if (answer == null || answer.IsEmpty())
                return "THE REQUEST RAN OUT";
            if (answer.Get("full") is bool full && full)
                return "THE TEAM IS FULL";
            return "You cannot take players in right now.";
        }

        /// <summary>LobbyNet.ask_toast: a notice at the top of the lobby that asks: `text`, ACCEPT and DECLINE (AskAccept /
        /// AskDecline), for `seconds`; nothing tapped by then is a DECLINE. Plays ui_invite (and a short buzz).</summary>
        public UiPanel AskToast(string text, double seconds, Action onAccept, Action onDecline)
        {
            var root = s.Dialogs.Root;
            var layer = UiKit.Child(root, "AskLayer");
            if (layer == null)
            {
                layer = new VisualElement { name = "AskLayer", pickingMode = PickingMode.Ignore };
                UiKit.FullRect(layer);
                UiLayout.MarkCanvasLayer(layer, SocialKit.ASK_LAYER);       // (it covers no SETTINGS)
                root.Add(layer);
            }
            UiLayout.KeepCanvasLayers(root);        // (over the notices and a popup opened since, under a match's loading)
            var p = new UiPanel { name = "AskToast" };
            p.Panel = UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.96f), 12, 2, UiColor.WithAlpha(UiKit.LINE, 0.9f), 14f, new[] { "tl", "br" });
            int slot = FreeToastSlot();
            p.style.position = Position.Absolute;
            p.style.left = Length.Percent(50f);
            p.style.marginLeft = -SocialKit.TOAST_W * 0.5f;
            p.style.width = SocialKit.TOAST_W;
            p.style.top = TOAST_TOP + slot * TOAST_STEP;
            UiLayout.SetMouseFilter(p, UiLayout.MOUSE_FILTER_STOP);
            layer.Add(p);
            var row = SocialKit.HBox(10);
            p.AddChild(row);
            var l = UiKit.Ellipsis(UiKit.Label(text, 19, UiKit.TEXT, "semi"));
            l.name = "AskText";
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(l, UiLayout.SIZE_EXPAND_FILL);
            l.style.flexBasis = 0f;             // (a long text is cut, the buttons keep their place: SocialKit.Toast)
            row.AddChild(l);
            var ask = new Ask { Panel = p, Slot = slot, Left = seconds, Accept = onAccept, Decline = onDecline };
            var acc = UiKit.Button("ACCEPT", 17, "primary", new Vector2(120f, 56f));
            acc.name = "AskAccept";
            acc.Pressed += () => Answer(ask, true);
            row.AddChild(acc);
            var dec = UiKit.Button("DECLINE", 17, "dark", new Vector2(120f, 56f));
            dec.name = "AskDecline";
            dec.Pressed += () => Answer(ask, false);
            row.AddChild(dec);
            asks.Add(ask);
            s.Alert(true);
            return p;
        }

        void Answer(Ask ask, bool yes)
        {
            if (ask.Done)
                return;
            ask.Done = true;
            ask.Panel.RemoveFromHierarchy();
            asks.Remove(ask);
            (yes ? ask.Accept : ask.Decline)?.Invoke();
        }

        /// <summary>free_toast_slot: the highest row of the notice layer that no notice stands on (an answered notice frees
        /// its row, so the next one never lands on a notice that is still open).</summary>
        int FreeToastSlot()
        {
            int slot = 0;
            while (asks.Exists(a => a.Slot == slot))
                slot++;
            return slot;
        }

        /// <summary>The open asks' notices (tests).</summary>
        public int OpenAsks => asks.Count;

        /// <summary>process: the keypad follows Cloud.code_state; an ask's time runs out (a DECLINE).</summary>
        public void Process(double delta)
        {
            FollowPad();
            waited += delta;
            if (card != null)
            {
                // a window opened since has the screen; the card's time goes on, and it is there again when that closes
                bool free = s.Dialogs.Modal == null;
                if (UiLayout.IsVisible(card) != free)
                    UiLayout.SetVisible(card, free);
                card.Step(delta);
                if (card.Over && !Asked)
                    CloseCard();
            }
            for (int i = asks.Count - 1; i >= 0; i--)
            {
                if (i >= asks.Count)
                    continue;
                Ask a = asks[i];
                a.Left -= delta;
                if (a.Left <= 0.0)
                    Answer(a, false);
            }
        }
    }
}
