// Social lane: the lobby's right-hand social panel (scripts/lobby_social.gd on main): an arrow tab at the screen's
// right edge (SocialArrow, "<") slides it in over the lobby's right side (SocialPanel; a tap beside it or its ">"
// closes it). Tabs FRIENDS / RECENT (SocialTab_<friends|recent>), the status choice (SocialStatus: JOIN ME ANYTIME /
// ONLINE / BUSY, setting team_status 0 / 1 / 2), REFRESH, GROUP CODE (the group's keypad: SocialEnv.OpenGroupCode) and
// a search (SocialSearch: name or ID). Each row (SocialRow_<code>): the player's picture, name and where they are,
// and the invite "+" (SocialInvite_<code>: a GROUP INVITE through SocialEnv.AskFriendToGroup; greyed when they are
// offline, in a match, already in the group, or this player may not invite); a player who is not a friend has ADD
// FRIEND there instead (SocialAdd_<code>; ASKED once sent). No friends: ADD FRIENDS (FRIENDS > PLAYERS). Under the
// friends PLAYERS ONLINE (SocialOnline_<code>, a tap opens their card). Hidden while online teams are off, in a
// custom room and in the wardrobe. The lobby's sounds for what comes in (an invite or challenge, a message) are here.
using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>The lobby's social panel (LobbySocial, without its GROUP CODE keypad: the group's screens).</summary>
    public sealed partial class SocialPanel
    {
        const float SLIDE_S = 0.16f;
        const float SLIDE_PX = 40f;

        readonly SocialLobby s;
        string tab = "friends";
        string query = "";
        UiBox list;
        UiScroll scroll;
        VisualElement frame;
        string sig = "";
        bool refillDue;
        bool listening;
        bool soundsOn;
        double slideT = -1.0;
        float keepScroll = -1f;
        readonly StringBuilder sb = new StringBuilder();

        public SocialPanel(SocialLobby owner)
        {
            s = owner;
        }

        /// <summary>The right edge's holder: the arrow, clear of a camera cutout (null before Build).</summary>
        public VisualElement Edge { get; private set; }

        /// <summary>A window of the lobby lies over the right edge (the team-size box): the arrow is not shown.</summary>
        public bool Covered { get; set; }

        /// <summary>The arrow tab at the right edge (null before Build).</summary>
        public UiButton Arrow { get; private set; }

        /// <summary>Times the open panel's rows were made again (tests).</summary>
        public int Rebuilds { get; private set; }

        /// <summary>The open tab ("friends" or "recent").</summary>
        public string Tab => tab;

        /// <summary>The open panel's rows (null: closed).</summary>
        public UiBox List => Alive(list) ? list : null;

        ISocialLink Link => s.Link;
        GameState Game => s.Game;

        bool Alive(VisualElement e)
        {
            var m = s.Dialogs.Modal;
            return e != null && m != null && (m == e || m.Contains(e));
        }

        /// <summary>build: the arrow at the right edge, and the lobby's sounds for what comes in (a challenge or a GROUP
        /// INVITE: the invite sound; a friend's or the group's message while no chat is open: the message sound). The
        /// GROUP CODE ask's notice (code_asked) is the group's screens'.</summary>
        public void Build(VisualElement root)
        {
            // (not as Godot, whose arrow hung alone higher up: under ADD, on the ground the lobby draws for the two, LobbyPlaces)
            Edge = new VisualElement { name = "SocialEdge", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(Edge);
            root.Add(Edge);
            UiKit.KeepClearOfCutout(Edge);
            Arrow = new UiButton { name = "SocialArrow", focusable = false };
            const float top = LobbyPlaces.M_DOCK + LobbyPlaces.ADD_H;
            UiKit.Anchor(Arrow, 1f, 0.5f, 1f, 0.5f, -LobbyPlaces.R_DOCK - LobbyPlaces.DOCK_W, top, -LobbyPlaces.R_DOCK, top + UiKit.TOUCH_MIN);
            var sign = new Canvas2D { name = "SocialArrowDraw", pickingMode = PickingMode.Ignore };
            sign.Draw += PaintArrow;
            Arrow.Add(sign);
            foreach (string k in UiButton.STYLE_NAMES)
                Arrow.AddThemeStyleboxOverride(k, new StyleBoxEmpty());
            Arrow.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                Open();
            };
            Edge.Add(Arrow);
            if (!soundsOn)
            {
                soundsOn = true;
                Link.Invited += OnInviteSound;
                Link.GroupInvited += OnInviteSound;
                Link.FriendChatChanged += OnMessageSound;
                Link.GroupChatChanged += OnGroupMessageSound;
            }
        }

        // two strokes, in the middle of its part of the ground and near its right end
        void PaintArrow(ICanvas2D ci)
        {
            Color col = Arrow != null && Arrow.IsPressed() ? UiKit.ACCENT : UiKit.TEXT;
            const float h = 10f;
            var tip = new Vector2(ci.Size.x - 43f, LobbyPlaces.ARROW_H * 0.5f);
            ci.DrawLine(tip, tip + new Vector2(h, -h), col, 3.5f);
            ci.DrawLine(tip, tip + new Vector2(h, h), col, 3.5f);
        }

        /// <summary>The arrow's exit: the sounds' links go with it.</summary>
        public void Unbuild()
        {
            if (soundsOn)
            {
                soundsOn = false;
                Link.Invited -= OnInviteSound;
                Link.GroupInvited -= OnInviteSound;
                Link.FriendChatChanged -= OnMessageSound;
                Link.GroupChatChanged -= OnGroupMessageSound;
            }
            Unlisten();
            Edge?.RemoveFromHierarchy();
            Edge = null;
            Arrow = null;
        }

        /// <summary>process: the arrow shows with the lobby's own controls (not in a room, not in the wardrobe, not while
        /// teams are off); the open panel slides in and refills after a change (deferred, as Godot's call_deferred).</summary>
        public void Process(double delta)
        {
            if (Arrow != null)
                UiLayout.SetVisible(Arrow, GameState.TEAMS_ONLINE && !Covered && !Link.InRoom()
                    && !(s.Env.WardrobeOpen != null && s.Env.WardrobeOpen()));
            if (listening && !Alive(list))
                Unlisten();
            StepAsked(delta);
            if (slideT >= 0.0 && frame != null)
            {
                slideT += delta;
                float t = Mathf.Clamp01((float)(slideT / SLIDE_S));
                float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                frame.style.translate = new Translate(SLIDE_PX * (1f - eased), 0f);
                if (t >= 1f)
                    slideT = -1.0;
            }
            if (keepScroll >= 0f && Alive(scroll))
            {
                scroll.ScrollVertical = keepScroll;
                keepScroll = -1f;
            }
            if (refillDue)
                Refresh();
        }

        /// <summary>open: the panel on a tab ("" keeps the one open last); the rows are made from scratch.</summary>
        public void Open(string newTab = "")
        {
            if (!string.IsNullOrEmpty(newTab))
                tab = newTab;
            var dlg = s.Dialogs;
            dlg.CloseModal();
            var page = new VisualElement { name = "SocialLayer", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(page);
            var outside = new UiButton { name = "SocialOutside", focusable = false };
            UiKit.FullRect(outside);
            foreach (string k in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                outside.AddThemeStyleboxOverride(k, new StyleBoxEmpty());
            outside.Pressed += dlg.CloseModal;
            page.Add(outside);
            var panel = new UiPanel { name = "SocialPanel" };
            var fs = UiKit.Box(new Color(0.05f, 0.045f, 0.06f, 0.94f), 0, 0, Color.clear, 0f);
            fs.BorderWidthLeft = 1;
            fs.BorderColor = new Color(1f, 1f, 1f, 0.14f);
            panel.AddThemeStyleboxOverride("panel", fs);
            UiKit.Anchor(panel, SocialTexts.PANEL_X, 0f, 1f, SocialTexts.PANEL_BOTTOM);
            UiLayout.SetMouseFilter(panel, UiLayout.MOUSE_FILTER_STOP);
            page.Add(panel);
            frame = panel;
            var safe = new UiPanel { name = "SocialSafe" };
            panel.Add(safe);
            UiKit.PadClearOfCutout(safe);
            var v = SocialKit.VBox(8);
            safe.Add(v);
            var tabs = SocialKit.HBox(0);
            v.AddChild(tabs);
            var close = UiKit.Button(">", 24, "dark", new Vector2(56f, 56f));
            close.name = "SocialClose";
            close.Pressed += dlg.CloseModal;
            tabs.AddChild(close);
            foreach (var (key, cap) in new[] { ("friends", "FRIENDS"), ("recent", "RECENT") })
            {
                var b = SocialKit.TopTab(cap, tab == key, 18, new Vector2(0f, 56f));
                b.name = "SocialTab_" + key;
                UiLayout.SetSizeFlagsHorizontal(b, UiLayout.SIZE_EXPAND_FILL);
                b.style.flexBasis = 0f;             // (Godot shares the row equally, not what the texts leave of it)
                b.Pressed += () =>
                {
                    if (tab != key)
                        Open(key);
                };
                tabs.AddChild(b);
            }
            var tools = SocialKit.HBox(6);
            Inset(tools);
            v.AddChild(tools);
            int status = SocialTexts.Status(Game);
            var stb = UiKit.Button(SocialTexts.STATUS_NAMES[status], 17, "dark", new Vector2(132f, 56f));
            stb.name = "SocialStatus";
            stb.AddThemeColorOverride("font_color", SocialTexts.STATUS_COLORS[status]);
            stb.Pressed += () =>
            {
                Game.Settings["team_status"] = (long)((SocialTexts.Status(Game) + 1) % SocialTexts.STATUS_NAMES.Count);
                Game.SaveSettings();
                Open();
            };
            tools.AddChild(stb);
            var rf = UiKit.Button("REFRESH", 17, "dark", new Vector2(0f, 56f));
            rf.name = "SocialRefresh";
            rf.Pressed += () =>
            {
                Link.StartLobby();
                Open();
            };
            tools.AddChild(rf);
            var tc = UiKit.Button("TEAM CODE", 17, "light", new Vector2(0f, 56f));
            tc.name = "SocialGroupCode";
            UiLayout.SetSizeFlagsHorizontal(tc, UiLayout.SIZE_EXPAND_FILL);
            tc.Pressed += () => s.Env.OpenGroupCode?.Invoke();
            tools.AddChild(tc);
            var search = SocialKit.TextField("SEARCH NAME OR ID", 24, 17);      // (the field of the page FRIENDS)
            search.name = "SocialSearch";
            search.Text = query;
            Inset(search);
            search.TextSubmitted += t =>
            {
                query = GStr.ToUpper(GStr.StripEdges(t));
                Open();
            };
            v.AddChild(search);
            scroll = SocialKit.Scroll("SocialScroll");
            Inset(scroll);
            v.AddChild(scroll);
            list = SocialKit.VBox(6);
            UiLayout.SetSizeFlagsHorizontal(list, UiLayout.SIZE_EXPAND_FILL);
            scroll.Add(list);
            dlg.Host(page);
            sig = Signature();
            refillDue = false;
            Fill();
            UiKit.DragScroll(scroll, list);
            // The rows follow the players: who is online, the friends, player cards (pictures), the group.
            Listen();
            slideT = 0.0;
            panel.style.translate = new Translate(SLIDE_PX, 0f);
        }

        /// <summary>Between the panel's edges and what stands in it under the tabs (px): no word is glued to an edge.</summary>
        public const float INSET = 14f;

        static void Inset(VisualElement e) => e.style.marginLeft = e.style.marginRight = INSET;

        void Listen()
        {
            if (listening)
                return;
            listening = true;
            Link.PeersChanged += OnChanged;
            Link.DirectoryChanged += OnChanged;
            Link.FriendsChanged += OnChanged;
            Link.GroupChanged += OnChanged;
        }

        /// <summary>_unlisten: the panel went; its links to the service go too.</summary>
        void Unlisten()
        {
            if (!listening)
                return;
            listening = false;
            Link.PeersChanged -= OnChanged;
            Link.DirectoryChanged -= OnChanged;
            Link.FriendsChanged -= OnChanged;
            Link.GroupChanged -= OnChanged;
            list = null;
            scroll = null;
            frame = null;
        }

        void OnChanged() => refillDue = true;

        /// <summary>The panel is open with its rows.</summary>
        public bool Shown => Alive(list);

        /// <summary>refresh: the open panel's rows again, where the list was scrolled to; nothing is rebuilt while what
        /// they show (_signature) is the same.</summary>
        public void Refresh()
        {
            refillDue = false;
            if (!Alive(list))
                return;
            string now = Signature();
            if (now == sig)
                return;
            sig = now;
            float keep = Alive(scroll) ? scroll.ScrollVertical : 0f;
            list.Clear();
            Fill();
            Rebuilds++;
            keepScroll = keep;
        }

        /// <summary>_signature: what the rows show (the players listed, each with online / in a match / in the group,
        /// picture, level and friend-request state, plus whether this player may invite).</summary>
        string Signature()
        {
            List<string> mates = Link.GroupMemberIds();
            sb.Clear();
            sb.Append(tab).Append('|').Append(query).Append('|').Append(Link.IsGroupLeader()).Append('|').Append(mates.Count);
            var ids = new List<string>();
            if (tab == "friends")
            {
                if (Game.Profile.Get("friends") is GDict fr)
                    ids.AddRange(fr.Keys());
                ids.AddRange(SocialTexts.OnlinePlayers(Link, Game));
            }
            else
            {
                foreach (object r in SocialTexts.Items(Game.Profile, "recent"))
                    ids.Add(r is GDict rd ? GV.Str(rd.Get("id", "")) : "");
            }
            GDict friends = Game.Profile.Get("friends") as GDict ?? new GDict();
            foreach (string id in ids)
            {
                GDict card = Link.Directory.Get(id) as GDict ?? new GDict();
                bool on = Link.Peers.Has(id);
                string shown = !Game.IsFriend(id)
                    ? (Link.Peers.Get(id) is GDict p ? GV.Str(p.Get("name", "")) : "")
                    : (friends.Get(id) is GDict f ? GV.Str(f.Get("name", "")) : "");
                sb.Append("|[").Append(id).Append(',').Append(Game.IsBlocked(id)).Append(',').Append(Game.IsFriend(id)).Append(',').Append(on)
                    .Append(',').Append(on && Link.PeerInMatch(id)).Append(',').Append(mates.Contains(id)).Append(',')
                    .Append(s.Team == null ? 0 : (int)s.Team.Sent.Of(id)).Append(',')
                    .Append(GV.Str(card.Get("avatar", ""))).Append(',').Append(SocialTexts.Num(card.Get("level", 0L), 0)).Append(',')
                    .Append(Link.FriendAsked(id)).Append(',').Append(shown).Append(']');
            }
            return sb.ToString();
        }

        /// <summary>_fill: FRIENDS (online first, never blocked ones) or RECENT (the players last met, newest first),
        /// filtered by the search; under the friends PLAYERS ONLINE (each with ADD FRIEND; a tap opens their card).</summary>
        void Fill()
        {
            asked.Clear();
            var ids = new List<string>();
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            if (tab == "recent")
            {
                foreach (object r in SocialTexts.Items(Game.Profile, "recent"))
                {
                    if (r is GDict rd && GV.Str(rd.Get("id", "")) != "")
                    {
                        string rid = GV.Str(rd.Get("id", ""));
                        ids.Add(rid);
                        names[rid] = GV.Str(rd.Get("name", "PLAYER"));
                    }
                }
            }
            else
            {
                if (Game.Profile.Get("friends") is GDict fr)
                {
                    foreach (string f in fr.Keys())
                    {
                        ids.Add(f);
                        names[f] = fr.Get(f) is GDict fd ? GV.Str(fd.Get("name", "")) : "";
                    }
                }
                GV.SortCustom(ids, (a, b) =>
                {
                    bool aOn = Link.Peers.Has(a);
                    if (aOn != Link.Peers.Has(b))
                        return aOn;
                    return string.CompareOrdinal(names[a], names[b]) < 0;
                });
            }
            int shown = 0;
            foreach (string id in ids)
            {
                if (Game.IsBlocked(id))
                    continue;
                string who = names[id] != "" ? names[id] : "PLAYER";
                if (query != "" && !who.Contains(query) && !SocialTexts.IdMatches(id, query))
                    continue;
                list.AddChild(Row(id, who));
                shown++;
            }
            if (shown == 0)
            {
                var empty = SocialKit.Wrapped(SocialTexts.PanelEmpty(query != "", tab), 17, UiKit.TEXT_DIM, "semi");
                empty.name = "SocialEmpty";
                list.AddChild(empty);
                if (tab == "friends")
                {
                    var add = UiKit.Button("ADD FRIENDS", 17, "light", new Vector2(0f, 56f));
                    add.name = "SocialAddFriends";
                    add.Pressed += () => s.Friends.Open("online");
                    list.AddChild(add);
                }
            }
            if (tab != "friends" || query != "")
                return;
            List<string> others = SocialTexts.OnlinePlayers(Link, Game);
            if (others.Count == 0)
                return;
            var head = UiKit.Label("PLAYERS ONLINE", 17, UiKit.TEXT_DIM, "bold");
            head.name = "SocialOnlineHead";
            list.AddChild(head);
            foreach (string id in others)
            {
                string who = Link.Peers.Get(id) is GDict p ? GV.Str(p.Get("name", "PLAYER")) : "PLAYER";
                VisualElement row = Row(id, who != "" ? who : "PLAYER");
                row.name = "SocialOnline_" + SocialTexts.FriendCode(id);
                // (a tap on the row opens the player's card: on the finger's release, so a drag scrolls the list)
                UiLayout.SetMouseFilter(row, UiLayout.MOUSE_FILTER_STOP);
                string pid = id;
                UiKit.OnTap(row, () => s.Profile.OpenPlayer(pid));
                list.AddChild(row);
            }
        }

        // the rows of those who are asked (not in Godot): the line under the three dots gets shorter as the question's time goes by, a pixel at
        // a time; a change of what a row shows fills the list again
        readonly List<(string id, VisualElement line)> asked = new List<(string id, VisualElement line)>();
        int askedSeen;

        void StepAsked(double delta)
        {
            SentInvites sent = s.Team?.Sent;
            if (sent == null)
                return;
            sent.Step(delta);
            if (sent.Changes != askedSeen)
            {
                askedSeen = sent.Changes;
                refillDue = true;
            }
            for (int i = 0; i < asked.Count; i++)
            {
                float w = Mathf.Ceil(PLUS * sent.Share(asked[i].id));
                if (asked[i].line.style.width.value.value != w)
                    asked[i].line.style.width = w;
            }
        }

        /// <summary>The side of a row's "+", and of the plate with three dots that takes its place while the question stands.</summary>
        public const float PLUS = 56f, ASKED_LINE = 4f;

        VisualElement AskedPlate(string id, string code)
        {
            var plate = new Canvas2D { name = "SocialAsked_" + code, pickingMode = PickingMode.Ignore };
            plate.style.width = plate.style.height = PLUS;
            plate.Draw += ci =>
            {
                ci.DrawColoredPolygon(UiKit.ChamferPoints(new Rect(Vector2.zero, ci.Size), 8f), UiColor.WithAlpha(UiKit.TEXT, 0.10f));
                for (int i = -1; i <= 1; i++)
                    HudDraw.Disk(ci, ci.Size * 0.5f + new Vector2(i * 12f, -1f), 3.2f, UiKit.TEXT_DIM);
            };
            var line = new UiColorRect { Color = SocialTexts.ASKED_MARIGOLD, pickingMode = PickingMode.Ignore };
            line.style.position = Position.Absolute;
            line.style.left = line.style.bottom = 0f;
            line.style.height = ASKED_LINE;
            line.style.width = Mathf.Ceil(PLUS * s.Team.Sent.Share(id));
            plate.Add(line);
            asked.Add((id, line));
            return plate;
        }

        /// <summary>_row: one player: picture, name, where they are, and the invite "+" (ADD FRIEND for a stranger).</summary>
        VisualElement Row(string id, string who)
        {
            string code = SocialTexts.FriendCode(id);
            UiBox row = SocialKit.PlainRow(id, Link, Game);
            row.name = "SocialRow_" + code;
            if (Link.GroupMemberIds().Contains(id) && row.Q("RowAvatar") is VisualElement picture)
                TalkIndicator.OnPicture(picture, id);   // [sp-voice] a group mate talking: their picture buzzes, rings on it
            var col = SocialKit.VBox(-2);
            UiLayout.SetSizeFlagsHorizontal(col, UiLayout.SIZE_EXPAND_FILL);
            col.Alignment = UiBox.AlignmentMode.Center;
            row.AddChild(col);
            var name = UiKit.Ellipsis(UiKit.Label(who, 18, UiKit.TEXT, "heavy"));
            name.name = "SocialName";
            col.AddChild(name);
            bool on = Link.Peers.Has(id);
            bool playing = on && Link.PeerInMatch(id);
            List<string> mates = Link.GroupMemberIds();
            bool mate = mates.Contains(id);
            SentInvites.State sent = mate || s.Team == null ? SentInvites.State.None : s.Team.Sent.Of(id);
            string where = sent == SentInvites.State.Asked ? "INVITED" : sent == SentInvites.State.Declined ? "DECLINED" : SocialTexts.Where(mate, playing, on);
            var wl = UiKit.Label(where, 17, sent != SentInvites.State.None ? SocialTexts.ASKED_MARIGOLD : mate ? UiKit.ACCENT
                : where == "ONLINE" ? SocialTexts.ONLINE_GREEN : UiKit.TEXT_DIM, "bold");
            wl.name = "SocialWhere";
            col.AddChild(wl);
            if (!Game.IsFriend(id))
            {
                // (RECENT: only a friend can be invited, so a stranger's row offers ADD FRIEND instead of a greyed "+";
                // ASKED once the request went out)
                bool asked = Link.FriendAsked(id);
                var add = UiKit.Button(asked ? "ASKED" : "ADD FRIEND", 17, asked ? "dark" : "light", new Vector2(112f, 56f));
                add.name = "SocialAdd_" + code;
                UiLayout.SetSizeFlagsVertical(add, UiLayout.SIZE_SHRINK_CENTER);
                add.Disabled = asked;
                add.Pressed += () =>
                {
                    UiKit.Play("ui_click", -4.0);
                    if (Link.RequestFriend(id))
                    {
                        s.Toast("FRIEND REQUEST SENT", who, null);
                        Open();
                    }
                    else
                        s.Toast("REQUEST NOT SENT", "Try again when you are online.", null);
                };
                row.AddChild(add);
                return row;
            }
            if (sent == SentInvites.State.Asked)
            {
                VisualElement plate = AskedPlate(id, code);
                UiLayout.SetSizeFlagsVertical(plate, UiLayout.SIZE_SHRINK_CENTER);
                row.AddChild(plate);
                return row;
            }
            var plus = UiKit.Button("+", 26, "primary", new Vector2(56f, 56f));
            plus.name = "SocialInvite_" + code;
            UiLayout.SetSizeFlagsVertical(plus, UiLayout.SIZE_SHRINK_CENTER);
            bool may = Link.IsGroupLeader() && (!Link.InGroup() || mates.Count < Link.GroupMax);
            plus.Disabled = !(on && !playing && !mates.Contains(id) && may);
            plus.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                s.Env.AskFriendToGroup?.Invoke(id, who);
            };
            row.AddChild(plus);
            return row;
        }

        /// <summary>_on_invite_sound: an invite or a challenge came in (LobbyNet.alert(true): ui_invite and a short buzz). Not in Godot: no
        /// sound for an invite while QUIET FOR 5 MINUTES holds (InviteCard).</summary>
        void OnInviteSound(string who)
        {
            if (Link.HasInvite() || !InviteCard.Quiet(s.Env.Now()))
                s.Alert(true);
        }

        /// <summary>_on_message_sound: a message while no chat is open (LobbyNet.alert(false): ui_msg).</summary>
        void OnMessageSound(string id)
        {
            var m = s.Dialogs.Modal;
            if (m != null && m.Q<VisualElement>("ChatWindow") != null)
                return;                          // (the chat is open: it shows the message itself)
            if (id == "" || !s.Chat.Hushed(id))
                s.Alert(false);
        }

        void OnGroupMessageSound() => OnMessageSound("");
    }
}
