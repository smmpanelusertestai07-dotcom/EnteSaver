// Social lane: the lobby's group (scripts/lobby_team.gd on main; LONE WOLF, design GROUPS.txt 1). Up to GROUP_MAX (4)
// players: the first invite makes this player the LEADER. While this player is in a group the TEAM bar (TeamBar) shows
// under the player card top-left; a tap opens the TEAM panel from the left (TeamPanel, OpenPanel): TEAM n/4 (GroupHead),
// the GROUP CODE with COPY (GroupCodeRow: GroupCode, GroupCodeCopy; a member sees it only while the leader's JOIN BY
// CODE is on, else GroupCodeNote THE LEADER SHARES THE GROUP CODE), the members (leader first, then in join order:
// GroupMember_<n> with the level, the name, LEADER / YOU, the leader's flag LeaderTag, a free place SpeakMark_<n> for the
// voice's speaking mark, the leader's REMOVE GroupRemove_<n> on others), + INVITE (GroupInvite: the right-hand social
// panel; greyed for a member and in a full group), TEAMS (GroupTeams: the BLUE / ORANGE slot panel, the leader moves
// members, the others see it) and EXIT GROUP (GroupExit, a member) or DISBAND GROUP (GroupDisband, the leader), both
// asked first. The social panel's "+" calls AskFriend (Cloud.group_invite, then the popup GroupInvited says INVITED
// <NAME> and how they answered). SocialLobby builds it (Build), redraws it on Cloud.group_changed (OnGroupChanged) and
// calls Process every frame; the lobby calls Refresh on SELECT MODE, AskLeave from the name plate's leave glyph and
// CodeRow / CodeNote for the mode card's TEAM box (SocialHooks). A CUSTOM ROOM with slots is a group too (InRoom): its
// players show in the room's own slot panel, no TEAM bar.
// Node names: TeamBar, TeamPanel (TeamOutside, TeamPanelClose, GroupHead, GroupCodeRow, GroupCodeNote, GroupMember_<n>,
// LeaderTag, SpeakMark_<n>, GroupRemove_<n>, GroupInvite, GroupTeams, GroupExit, GroupDisband), GroupInvited,
// GroupInvitedOk, GroupTeamPanel (with a SlotPanel).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>The lobby's group: the TEAM bar, its panel, the GROUP INVITE out and TEAMS (LobbyTeam).</summary>
    public sealed class SocialTeam
    {
        public const float BAR_W = 236f;                 // the TEAM bar's width
        public const float PANEL_W = 0.36f;              // the TEAM panel's right edge (share of the width)
        public const float PANEL_MIN_W = 440f;
        public static readonly Color ONLINE_GREEN = new Color(0.38f, 0.86f, 0.44f);
        public const int GROUP_MAX_DEFAULT = 4;
        /// <summary>A member's line where the GROUP CODE would be while the leader's JOIN BY CODE is off.</summary>
        public const string CODE_NOTE = "THE LEADER SHARES THE GROUP CODE";
        /// <summary>Under the code: whom it lets in (the leader's JOIN BY CODE).</summary>
        public const string CODE_OPEN = "OPEN TO ANYONE WITH THE CODE", CODE_ASKS = "YOU ARE ASKED FIRST";

        /// <summary>The phone's share sheet, as a custom room's SHARE has it (RoomsEnv.PhoneShare; null: there is none, and no
        /// SHARE).</summary>
        public Func<string, bool> ShareText = RoomsEnv.PhoneShare();
        const float SLIDE_S = 0.16f;
        const float SLIDE_PX = 40f;

        readonly SocialLobby s;
        Canvas2D barArt;
        UiBox panelV;                         // the open TEAM panel's rows (null when it is not open)
        VisualElement panelFrame;
        double slideT = -1.0;
        string sig = "";                      // what the panel shows now (drawn again only when it changes)
        string invitedId = "";                // the friend the last GROUP INVITE went to
        string invitedName = "";
        Label invitedLabel;
        SlotPanel slotPanel;                  // the open TEAMS popup's panel
        readonly Vector2[] barPts = new Vector2[4];
        readonly Color[] barCols = new Color[4];

        public SocialTeam(SocialLobby owner)
        {
            s = owner;
        }

        /// <summary>The TEAM bar (null before Build).</summary>
        public UiButton Bar { get; private set; }

        /// <summary>The open TEAM panel's rows (null: closed).</summary>
        public UiBox PanelRows => Alive(panelV) ? panelV : null;

        /// <summary>The open TEAMS popup's slot panel (null: closed).</summary>
        public SlotPanel Slots => Alive(slotPanel) ? slotPanel : null;

        ISocialLink Link => s.Link;
        GameState Game => s.Game;

        bool Alive(VisualElement e)
        {
            var m = s.Dialogs.Modal;
            return e != null && m != null && (m == e || m.Contains(e));
        }

        // ---------------------------------------------------------------- the Cloud group API

        /// <summary>Cloud.group: {} | {"gid", "leader", "members", "status", "mode", "size"}.</summary>
        public GDict Group() => Link.Group;

        /// <summary>Cloud.group_members(): [{"id", "name", "bundle", "leader", "me", "team", "slot"}], leader first.</summary>
        public List<object> Members() => Link.GroupMembers();

        /// <summary>How many players the group has (0 in none; 1 alone in one): the count of Cloud.group's members,
        /// without copying them or making anything (the lobby asks every frame for its ADD button).</summary>
        public int Players() => Link.Group != null && Link.Group.Get("members") is List<object> m ? m.Count : 0;

        /// <summary>The search's progress: (found, needed) (needed 0: not searching).</summary>
        public (long found, long needed) SearchProgress() => (Link.SearchFound, Link.SearchNeeded);

        public bool InGroup() => Link.InGroup();

        /// <summary>True when not in a group too (a solo leads itself).</summary>
        public bool IsLeader() => Link.IsGroupLeader();

        /// <summary>In a group and not its leader: START and SELECT MODE are the leader's.</summary>
        public bool IsMember() => InGroup() && !IsLeader();

        public int GroupMax() => Link.GroupMax;

        /// <summary>The leader's name (the member marked leader), "" outside a group.</summary>
        public static string LeaderName(List<object> list)
        {
            foreach (object o in list)
            {
                if (o is GDict m && GV.Truthy(m.Get("leader", false)))
                    return GV.Str(m.Get("name", "PLAYER"));
            }
            return "";
        }

        // ---------------------------------------------------------------- pure rules (unit tested)

        /// <summary>Whether the GROUP bar shows: online teams on, and LONE WOLF picked or already in a group.</summary>
        public static bool BarShown(string m, bool grouped, bool teamsOnline = GameState.TEAMS_ONLINE) =>
            teamsOnline && (m == "lonewolf" || grouped);

        /// <summary>What the bar offers this player: {"invite": shown, "invite_on": tappable, "exit", "disband", "remove":
        /// the leader's REMOVE on other members, "teams": TEAMS shown}.</summary>
        public static GDict BarActions(bool grouped, bool leader, int count, int size, int maxN = GROUP_MAX_DEFAULT) =>
            new GDict { ["invite"] = true, ["invite_on"] = leader && count < maxN, ["exit"] = grouped && !leader,
                ["disband"] = grouped && leader, ["remove"] = grouped && leader, ["teams"] = grouped && size > 1 };

        /// <summary>What sits in START's place outside a search: "" (START works) or the line a member sees.</summary>
        public static string StartGateText(bool grouped, bool leader, string leaderN)
        {
            if (!grouped || leader)
                return "";
            return GStr.Format("WAITING FOR %s TO START", leaderN != "" ? leaderN : "THE LEADER");
        }

        /// <summary>The friends to invite: [{"id", "name", "online", "in_match"}], online ones first, then by name; blocked
        /// players never; members left out.</summary>
        public static List<GDict> InviteRows(GameState game, GDict friends, GDict onlineIds, ICollection<string> inGroupIds = null)
        {
            var outRows = new List<GDict>();
            foreach (var kv in friends)
            {
                string id = kv.Key;
                if (game.IsBlocked(id) || (inGroupIds != null && inGroupIds.Contains(id)))
                    continue;
                string who = kv.Value is GDict f ? GV.Str(f.Get("name", "PLAYER")) : "PLAYER";
                object seen = onlineIds.Get(id);
                outRows.Add(new GDict { ["id"] = id, ["name"] = who != "" ? who : "PLAYER", ["online"] = onlineIds.Has(id),
                    ["in_match"] = seen is GDict sd && GV.Truthy(sd.Get("im", false)) });
            }
            outRows.Sort((a, b) =>
            {
                bool ao = GV.Truthy(a["online"]), bo = GV.Truthy(b["online"]);
                if (ao != bo)
                    return ao ? -1 : 1;
                return string.CompareOrdinal(GV.Str(a["name"]), GV.Str(b["name"]));
            });
            return outRows;
        }

        /// <summary>The teams a group shows in TEAMS: [{"id", "name", "team", "slot", "host", "me"}] for a size (players a
        /// team). A member's own "team" / "slot" (set_group_team) wins; the rest fill in join order: DUO BLUE = leader +
        /// first member, ORANGE = the next two; SQUAD all BLUE.</summary>
        public static List<GDict> TeamEntries(List<object> list, long size)
        {
            int per = (int)NetGroup.PerTeam(size);
            var taken = new HashSet<int>();         // ("%d_%d" % [team, place]: team * per + place)
            var outE = new List<GDict>();
            foreach (object o in list)
            {
                if (!(o is GDict m) || !m.Has("team") || !m.Has("slot"))
                    continue;
                int t = (int)GMath.Clampi(GV.Int(m["team"]), 0, 1);
                int sl = (int)GMath.Clampi(GV.Int(m["slot"]) - t * per, 0, per - 1);     // (Cloud's slot is the roster's: team * per + place)
                int key = t * per + sl;
                if (!taken.Contains(key))
                {
                    taken.Add(key);
                    outE.Add(Entry(m, t, sl));
                }
            }
            int k = 0;
            foreach (object o in list)
            {
                if (!(o is GDict m))
                    continue;
                if (m.Has("team") && m.Has("slot") && outE.Exists(e => GV.Str(e["id"]) == GV.Str(m.Get("id", ""))))
                    continue;
                while (k < per * 2 && taken.Contains(k))
                    k++;
                if (k >= per * 2)
                    break;
                taken.Add(k);
                outE.Add(Entry(m, k / per, k % per));
            }
            return outE;
        }

        static GDict Entry(GDict m, int t, int sl) =>
            new GDict { ["id"] = GV.Str(m.Get("id", "")), ["name"] = GV.Str(m.Get("name", "PLAYER")), ["team"] = (long)t, ["slot"] = (long)sl,
                ["host"] = GV.Truthy(m.Get("leader", false)), ["me"] = GV.Truthy(m.Get("me", false)) };

        /// <summary>A member's level as this phone knows it: its own, else the member's card (Cloud.directory), 0 when
        /// unknown.</summary>
        public static int MemberLevel(GDict m, GameState game, ISocialLink link)
        {
            if (GV.Truthy(m.Get("me", false)))
                return game.Level();
            return link.Directory.Get(GV.Str(m.Get("id", ""))) is GDict card ? (int)GV.Int(card.Get("level", 0L)) : 0;
        }

        /// <summary>What JOIN BY CODE's status line says for Cloud.code_state ("" while nothing is under way).</summary>
        public static string CodeStateText(string state)
        {
            switch (state)
            {
                case "asking": return "LOOKING FOR THE GROUP...";
                case "in": return "JOINING THE GROUP...";
                case "full": return "THE GROUP IS FULL";
                case "none": return "NO GROUP WITH THIS CODE";
                case "blocked": return "YOU BLOCKED THIS GROUP'S LEADER";
                case "failed": return "COULD NOT JOIN: TRY AGAIN";
            }
            return "";
        }

        // ---------------------------------------------------------------- the TEAM bar and its panel

        /// <summary>build: the TEAM bar under the player card top-left, only while this player is in a group (not in a
        /// custom room); "TEAM n/4" and the group's mark. A tap opens the TEAM panel.</summary>
        public void Build(VisualElement root)
        {
            Bar = new UiButton { name = "TeamBar", focusable = false };
            foreach (string st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                Bar.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            UiKit.Anchor(Bar, 0f, 0f, 0f, 0f, 0f, 70f, BAR_W, 70f + UiKit.TOUCH_MIN);
            Bar.CustomMinimumSize = new Vector2(BAR_W, UiKit.TOUCH_MIN);
            barArt = new Canvas2D { name = "TeamBarArt" };
            barArt.Draw += DrawBar;
            Bar.Add(barArt);
            Bar.RegisterCallback<PointerDownEvent>(_ => barArt.QueueRedraw());
            Bar.RegisterCallback<PointerUpEvent>(_ => barArt.QueueRedraw());
            Bar.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                OpenPanel();
            };
            UiLayout.SetVisible(Bar, false);
            root.Add(Bar);
            Refresh();
        }

        public void Unbuild()
        {
            Bar?.RemoveFromHierarchy();
            Bar = null;
            barArt = null;
        }

        /// <summary>_draw_bar: an amber band fading to the right with TEAM, the count and a flag at its right end.</summary>
        void DrawBar(ICanvas2D ci)
        {
            Vector2 sz = ci.Size;
            float y = 6f;
            float h = sz.y - 12f;
            float a = Bar != null && Bar.IsPressed() ? 0.8f : 1f;
            barPts[0] = new Vector2(0f, y);
            barPts[1] = new Vector2(sz.x, y);
            barPts[2] = new Vector2(sz.x - 10f, y + h);
            barPts[3] = new Vector2(0f, y + h);
            var c0 = new Color(0.86f, 0.45f, 0.08f, 0.92f * a);
            var c1 = new Color(0.86f, 0.45f, 0.08f, 0.35f * a);
            barCols[0] = c0;
            barCols[1] = c1;
            barCols[2] = c1;
            barCols[3] = c0;
            ci.DrawPolygon(barPts, barCols);
            ci.DrawRect(new Rect(0f, y + h - 2f, sz.x - 10f, 2f), UiColor.WithAlpha(UiKit.ACCENT, 0.9f));
            int n = Math.Max(Members().Count, 1);
            HudDraw.Text(ci, "TEAM", new Vector2(12f, sz.y * 0.5f), 19, UiKit.TEXT, 0, 0, "heavy");
            HudDraw.Text(ci, GStr.Format("%d/%d", n, GroupMax()), new Vector2(80f, sz.y * 0.5f), 15, UiColor.WithAlpha(UiKit.TEXT, 0.85f), 0, 0, "bold");
            var fc = new Vector2(sz.x - 30f, sz.y * 0.5f);
            ci.DrawCircle(fc, 13f, new Color(0f, 0f, 0f, 0.45f), true, -1f, true);
            DrawFlag(ci, fc, 15f, UiKit.ACCENT);
        }

        /// <summary>draw_flag: a small flag (the leader's mark): a pole and a notched cloth, `sz` px tall, centred on `c`.</summary>
        public static void DrawFlag(ICanvas2D ci, Vector2 c, float sz, Color col)
        {
            float x0 = c.x - sz * 0.38f;
            float top = c.y - sz * 0.5f;
            ci.DrawRect(new Rect(x0, top, Math.Max(1.5f, sz * 0.1f), sz), col);
            ci.DrawColoredPolygon(new[] { new Vector2(x0, top), new Vector2(x0 + sz * 0.78f, top), new Vector2(x0 + sz * 0.6f, top + sz * 0.25f),
                new Vector2(x0 + sz * 0.78f, top + sz * 0.5f), new Vector2(x0, top + sz * 0.5f) }, col);
        }

        /// <summary>refresh: follows the group (Cloud.group_changed) and SELECT MODE: the bar shows in a group, and an open
        /// TEAM panel is drawn again when what it shows changed.</summary>
        public void Refresh()
        {
            if (Bar == null)
                return;
            bool on = InGroup() && BarShown(Game.Mode, true) && !Link.InRoom();
            UiLayout.SetVisible(Bar, on);
            barArt?.QueueRedraw();
            string now = GStr.Format("%s|%s|%s|%d|%s|%s", GodotJson.Stringify(Members()), InGroup() ? "true" : "false",
                IsLeader() ? "true" : "false", Game.TeamSize, Link.GroupCode(), Link.CodeOpen() ? "true" : "false");
            if (now == sig)
                return;
            sig = now;
            if (Alive(panelV))
            {
                if (on)
                    FillPanel();
                else
                    s.Dialogs.CloseModal();          // (the group is gone: so is its panel)
            }
        }

        /// <summary>open_panel: the TEAM panel slides in from the left over the lobby's left part (a tap beside it, its
        /// "&lt;" (TeamPanelClose) or Android back closes it).</summary>
        public void OpenPanel()
        {
            if (!InGroup())
                return;
            var dlg = s.Dialogs;
            dlg.CloseModal();
            var page = new VisualElement { name = "TeamLayer", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(page);
            var outside = new UiButton { name = "TeamOutside", focusable = false };
            UiKit.FullRect(outside);
            foreach (string st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                outside.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            outside.Pressed += dlg.CloseModal;
            page.Add(outside);
            var frame = new UiPanel { name = "TeamPanel" };
            UiKit.Anchor(frame, 0f, 0f, PANEL_W, 1f);
            frame.style.minWidth = PANEL_MIN_W;
            var fs = UiKit.Box(new Color(0.045f, 0.035f, 0.06f, 0.96f), 0, 0, Color.clear, 0f);
            fs.BorderWidthRight = 1;
            fs.BorderColor = new Color(1f, 1f, 1f, 0.14f);
            frame.AddThemeStyleboxOverride("panel", fs);
            UiLayout.SetMouseFilter(frame, UiLayout.MOUSE_FILTER_STOP);
            page.Add(frame);
            var safe = new UiPanel { name = "TeamSafe" };
            frame.AddChild(safe);
            UiKit.PadClearOfCutout(safe);
            var pad = new UiPanel { name = "TeamPad" };
            pad.Panel = new StyleBoxEmpty { ContentMarginLeft = 14f, ContentMarginRight = 14f, ContentMarginTop = 8f, ContentMarginBottom = 14f };
            safe.AddChild(pad);
            panelV = SocialKit.VBox(8);
            pad.AddChild(panelV);
            dlg.Host(page);
            FillPanel();
            panelFrame = frame;
            frame.style.translate = new Translate(-SLIDE_PX, 0f);
            slideT = 0.0;
        }

        void FillPanel()
        {
            panelV.Clear();
            List<object> list = Members();
            bool leader = IsLeader();
            GDict acts = BarActions(true, leader, list.Count, Game.TeamSize, GroupMax());
            var head = SocialKit.HBox(8);
            panelV.AddChild(head);
            var title = UiKit.Label(GStr.Format("TEAM  %d/%d", list.Count, GroupMax()), 24, UiKit.TEXT, "heavy");
            title.name = "GroupHead";
            UiLayout.SetSizeFlagsHorizontal(title, UiLayout.SIZE_EXPAND_FILL);
            head.AddChild(title);
            var close = UiKit.Button("<", 24, "dark", new Vector2(UiKit.TOUCH_MIN, UiKit.TOUCH_MIN));
            close.name = "TeamPanelClose";
            close.Pressed += s.Dialogs.CloseModal;
            head.AddChild(close);
            string code = Link.GroupCode();
            if (code != "" && (leader || Link.CodeOpen()))
            {
                panelV.AddChild(CodeRow(code, leader));
                bool open = Link.CodeOpen();
                var state = UiKit.Label(open ? CODE_OPEN : CODE_ASKS, 15, open ? UiKit.ACCENT_LINE : UiKit.TEXT_DIM, "bold");
                state.name = "GroupCodeState";
                panelV.AddChild(state);
            }
            else if (!leader)
                panelV.AddChild(CodeNote());
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i] is GDict m)
                    panelV.AddChild(MemberTile(i + 1, m, GV.Truthy(acts["remove"])));
            }
            var inv = ActionButton("+ INVITE", "GroupInvite", "light", () =>
            {
                s.Dialogs.CloseModal();
                s.Panel.Open("friends");
            });
            inv.Disabled = !GV.Truthy(acts["invite_on"]);
            panelV.AddChild(inv);
            if (GV.Truthy(acts["teams"]))
                panelV.AddChild(ActionButton("TEAMS", "GroupTeams", "dark", OpenTeams));
            if (GV.Truthy(acts["exit"]))
                panelV.AddChild(ActionButton("EXIT GROUP", "GroupExit", "light", AskExit));
            if (GV.Truthy(acts["disband"]))
                panelV.AddChild(ActionButton("DISBAND GROUP", "GroupDisband", "danger", AskDisband));
        }

        static StyleBoxFlat TileStyle(Color bg, Color edge)
        {
            var st = UiKit.Chamfer(bg, 10, 1, edge, 0f, new[] { "br" });
            st.ContentMarginLeft = 8f;
            st.ContentMarginRight = 8f;
            st.ContentMarginTop = 0f;
            st.ContentMarginBottom = 0f;
            return st;
        }

        /// <summary>_level_badge: the member's level in a small square (the member row's first mark): "LV" over the number.</summary>
        static UiPanel LevelBadge(int lv)
        {
            var p = new UiPanel();
            p.Panel = UiKit.Box(new Color(0.12f, 0.11f, 0.14f), 3, 1, UiColor.WithAlpha(UiKit.ACCENT, 0.5f), 2f);
            UiLayout.SetCustomMinimumSize(p, new Vector2(40f, 40f));
            UiLayout.SetSizeFlagsVertical(p, UiLayout.SIZE_SHRINK_CENTER);
            p.pickingMode = PickingMode.Ignore;
            var v = SocialKit.VBox(-6);
            v.Alignment = UiBox.AlignmentMode.Center;
            v.pickingMode = PickingMode.Ignore;
            p.AddChild(v);
            foreach (var (text, size, col) in new[] { ("LV", 10, UiKit.TEXT_DIM), (lv > 0 ? GStr.Num(lv, 0) : "-", 17, UiKit.ACCENT) })
            {
                var l = UiKit.Label(text, size, col, "heavy");
                l.style.unityTextAlign = TextAnchor.MiddleCenter;
                v.AddChild(l);
            }
            return p;
        }

        static UiBox TileText(string title, Color titleColor, string sub, Color subColor)
        {
            var v = SocialKit.VBox(-4);
            v.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            v.pickingMode = PickingMode.Ignore;
            v.AddChild(UiKit.Ellipsis(UiKit.Label(title, 20, titleColor, "heavy")));
            v.AddChild(UiKit.Ellipsis(UiKit.Label(sub, 12, subColor, "bold")));
            return v;
        }

        /// <summary>A box `size` big (it takes its room in a row) with a canvas over it that `draw` draws on.</summary>
        internal static VisualElement Drawn(string name, Vector2 size, Action<ICanvas2D> draw)
        {
            var box = new VisualElement { name = name, pickingMode = PickingMode.Ignore };
            box.style.flexShrink = 0f;
            box.style.width = size.x;
            box.style.height = size.y;
            UiLayout.SetCustomMinimumSize(box, size);
            var cv = new Canvas2D();
            cv.Draw += draw;
            box.Add(cv);
            return box;
        }

        /// <summary>_member_tile: a member (GroupMember_&lt;n&gt;): the level, the name (yellow for this player), YOU / MEMBER (and AWAY
        /// while he is in another app; not in Godot: gap_away.txt), a
        /// free place for the speaking mark (SpeakMark_&lt;n&gt;), the leader's flag (LeaderTag) or, for the leader, REMOVE on
        /// the others.</summary>
        UiPanel MemberTile(int n, GDict m, bool canRemove)
        {
            var p = new UiPanel { name = "GroupMember_" + n };
            bool lead = GV.Truthy(m.Get("leader", false));
            bool me = GV.Truthy(m.Get("me", false));
            p.Panel = TileStyle(new Color(1f, 1f, 1f, 0.06f), lead ? UiColor.WithAlpha(UiKit.ACCENT, 0.7f) : new Color(1f, 1f, 1f, 0.12f));
            UiLayout.SetCustomMinimumSize(p, new Vector2(0f, UiKit.TOUCH_MIN));
            p.pickingMode = PickingMode.Ignore;
            var h = SocialKit.HBox(8);
            h.pickingMode = PickingMode.Ignore;
            p.AddChild(h);
            h.AddChild(LevelBadge(MemberLevel(m, Game, Link)));
            var tags = new List<string>();
            if (lead)
                tags.Add("LEADER");
            if (me)
                tags.Add("YOU");
            bool away = GV.Truthy(m.Get("away", false));
            if (away)
                tags.Add(RoomTexts.AWAY);
            VisualElement nameBlock = TileText(GV.Str(m.Get("name", "PLAYER")), me ? UiKit.ACCENT : UiKit.TEXT,
                tags.Count > 0 ? string.Join("  ·  ", tags) : "MEMBER", away ? UiKit.ACCENT : UiKit.TEXT_DIM);
            h.AddChild(nameBlock);
            var speak = new VisualElement { name = "SpeakMark_" + n, pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(speak, new Vector2(24f, 24f));
            UiLayout.SetSizeFlagsVertical(speak, UiLayout.SIZE_SHRINK_CENTER);
            h.AddChild(speak);
            // [sp-voice, Unity only] the voice fills the place: the member's speaking indicator (a mic buzzing with sound
            // rings while they talk, their name buzzing with it; a muted speaker while muted here); this player's own
            // tile shows this phone's voice
            string talker = me ? NetVoice.ME : GV.Str(m.Get("id", ""));
            if (me || talker != "")
                speak.Add(new TalkIndicator(talker, 24f) { Shakes = nameBlock });
            if (lead)
            {
                var tag = Drawn("LeaderTag", new Vector2(30f, 30f), ci =>
                {
                    ci.DrawCircle(ci.Size * 0.5f, 15f, UiKit.ACCENT, true, -1f, true);
                    DrawFlag(ci, ci.Size * 0.5f, 16f, UiKit.INK);
                });
                UiLayout.SetSizeFlagsVertical(tag, UiLayout.SIZE_SHRINK_CENTER);
                h.AddChild(tag);
            }
            else if (canRemove && !me)
            {
                var rm = UiKit.Button("REMOVE", 13, "dark", new Vector2(84f, UiKit.TOUCH_MIN));
                rm.name = "GroupRemove_" + n;
                string id = GV.Str(m.Get("id", ""));
                string who = GV.Str(m.Get("name", "PLAYER"));
                rm.Pressed += () => s.Dialogs.Confirm("REMOVE FROM GROUP", GStr.Format("Remove %s from your group?", who), "REMOVE",
                    () => Link.KickFromGroup(id), null, true);
                h.AddChild(rm);
            }
            return p;
        }

        /// <summary>code_row: the GROUP CODE (GroupCodeRow) in the TEAM panel and on the mode card's TEAM panel: the group's
        /// flag, the code (GroupCode, grouped "12 3456 7890") and COPY (GroupCodeCopy: the bare digits; for the leader or a
        /// solo it also turns JOIN BY CODE on, since copying means sharing). On a phone also SHARE (GroupCodeShare, not in Godot):
        /// the code with where it goes, through the phone's share sheet; a sheet that does not open leaves it on the
        /// clipboard.</summary>
        public UiPanel CodeRow(string code, bool leader)
        {
            var p = new UiPanel { name = "GroupCodeRow" };
            p.Panel = TileStyle(new Color(0.02f, 0.02f, 0.025f, 0.66f), new Color(1f, 1f, 1f, 0.14f));
            UiLayout.SetCustomMinimumSize(p, new Vector2(0f, UiKit.TOUCH_MIN));
            var h = SocialKit.HBox(8);
            p.AddChild(h);
            var flag = Drawn("GroupCodeFlag", new Vector2(22f, 22f), ci => DrawFlag(ci, ci.Size * 0.5f, 20f, Color.white));
            UiLayout.SetSizeFlagsVertical(flag, UiLayout.SIZE_SHRINK_CENTER);
            h.AddChild(flag);
            var v = SocialKit.VBox(-4);
            v.Alignment = UiBox.AlignmentMode.Center;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            v.pickingMode = PickingMode.Ignore;
            v.AddChild(UiKit.Label("GROUP CODE", 14, UiKit.TEXT_DIM, "bold"));
            var l = UiKit.Label(Cloud.CodeDisplay(code), 20, UiKit.ACCENT, "heavy");
            l.name = "GroupCode";
            v.AddChild(l);
            h.AddChild(v);
            var copy = UiKit.Button("COPY", 16, "dark", new Vector2(UiKit.TOUCH_MIN + 16f, UiKit.TOUCH_MIN));
            copy.name = "GroupCodeCopy";
            void Copy(string text)
            {
                s.Env.ClipboardSet?.Invoke(text);
                if (leader)
                    Link.SetCodeJoin(true);
                s.Toast("GROUP CODE COPIED", leader ? "JOIN BY CODE IS ON" : Cloud.CodeDisplay(code), null);
            }
            copy.Pressed += () => Copy(code);
            h.AddChild(copy);
            if (ShareText == null)
                return p;
            var share = UiKit.Button(RoomTexts.SHARE, 16, "light", new Vector2(100f, UiKit.TOUCH_MIN));
            share.name = "GroupCodeShare";
            share.Pressed += () =>
            {
                string page = Services.TryGet(out ServerApi api) ? api.UpdateUrl() ?? "" : "";
                string invite = RoomTexts.ShareTeam(Cloud.CodeDisplay(code), page);
                if (!ShareText(invite))
                    Copy(invite);
                else if (leader)
                    Link.SetCodeJoin(true);
            };
            h.AddChild(share);
            return p;
        }

        /// <summary>code_note: a member's line in the code's place while the leader's JOIN BY CODE is off (GroupCodeNote).</summary>
        public static UiPanel CodeNote()
        {
            var p = new UiPanel { name = "GroupCodeNote" };
            p.Panel = TileStyle(new Color(0.02f, 0.02f, 0.025f, 0.5f), new Color(1f, 1f, 1f, 0.1f));
            UiLayout.SetCustomMinimumSize(p, new Vector2(0f, 40f));
            p.pickingMode = PickingMode.Ignore;
            var l = UiKit.Label(CODE_NOTE, 13, UiKit.TEXT_DIM, "bold");
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsVertical(l, UiLayout.SIZE_FILL);
            p.AddChild(UiKit.Ellipsis(l));
            return p;
        }

        UiButton ActionButton(string text, string nodeName, string style, Action action)
        {
            var b = UiKit.Button(text, 18, style, new Vector2(0f, UiKit.TOUCH_MIN));
            b.name = nodeName;
            b.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                action();
            };
            return b;
        }

        /// <summary>ask_leave: the leave glyph on this player's name plate: EXIT GROUP for a member, DISBAND GROUP for the
        /// leader, each asked first. Never for a CUSTOM ROOM (its page has LEAVE / CLOSE ROOM).</summary>
        public void AskLeave()
        {
            if (!InGroup() || Link.InRoom())
                return;
            if (IsLeader())
                AskDisband();
            else
                AskExit();
        }

        /// <summary>EXIT GROUP (a member), asked first.</summary>
        void AskExit() =>
            s.Dialogs.Confirm("EXIT GROUP", GStr.Format("Leave %s's group? The others stay together.", LeaderName(Members())), "EXIT GROUP",
                Link.LeaveGroup, null, true);

        /// <summary>DISBAND GROUP (the leader), asked first: everyone leaves.</summary>
        void AskDisband() =>
            s.Dialogs.Confirm("DISBAND GROUP", "Disband your group? Every member leaves it.", "DISBAND", Link.LeaveGroup, null, true);

        // ---------------------------------------------------------------- invites

        /// <summary>ask_friend: the GROUP INVITE goes to this friend (Cloud.group_invite; the social panel's "+"); then a
        /// popup says INVITED &lt;NAME&gt; and, when it comes, their answer. One that cannot go out says so (a toast).</summary>
        public void AskFriend(string id, string who)
        {
            if (!Link.GroupInvite(id))
            {
                s.Toast(GStr.Format("%s COULD NOT BE REACHED", who), "INVITE AGAIN WHEN THEY ARE ONLINE", null);
                return;
            }
            invitedId = id;
            invitedName = who;
            ShowInvited();
        }

        /// <summary>_show_invited: the popup after an invite went out: INVITED &lt;NAME&gt;, then JOINED / DECLINED.</summary>
        void ShowInvited()
        {
            UiBox v = s.Dialogs.OpenModal("GROUP INVITE", 640f);
            invitedLabel = SocialKit.Wrapped(GStr.Format("INVITED %s", invitedName), 28, UiKit.ACCENT, "heavy", 560f);
            invitedLabel.name = "GroupInvited";
            invitedLabel.style.unityTextAlign = TextAnchor.MiddleCenter;
            v.AddChild(invitedLabel);
            var t = SocialKit.Wrapped("They join your group when they accept. Nothing starts until you press PLAY.", 17, UiKit.TEXT_DIM, "semi", 560f);
            t.style.unityTextAlign = TextAnchor.MiddleCenter;
            v.AddChild(t);
            var ok = UiKit.Button("OK", 22, "primary", new Vector2(240f, 56f));
            ok.name = "GroupInvitedOk";
            UiLayout.SetSizeFlagsHorizontal(ok, UiLayout.SIZE_SHRINK_CENTER);
            ok.Pressed += s.Dialogs.CloseModal;
            v.AddChild(ok);
            FollowInvited();
        }

        /// <summary>_follow_invited: the invite's popup follows the answer: the friend in the group = JOINED.</summary>
        void FollowInvited()
        {
            if (invitedId == "" || invitedLabel == null || !Alive(invitedLabel))
                return;
            foreach (object o in Members())
            {
                if (o is GDict m && GV.Str(m.Get("id", "")) == invitedId)
                {
                    invitedLabel.text = GStr.Format("%s JOINED YOUR GROUP", invitedName);
                    invitedId = "";
                    return;
                }
            }
        }

        /// <summary>on_answered: a declined (or unanswered) invite (SocialFriends hands Cloud.invite_answered on).</summary>
        public void OnAnswered(bool accepted, string who)
        {
            if (accepted || invitedName == "" || who != invitedName)
                return;
            invitedId = "";
            if (invitedLabel != null && Alive(invitedLabel))
                invitedLabel.text = GStr.Format("%s DECLINED", who);
        }

        // ---------------------------------------------------------------- TEAMS

        /// <summary>open_teams: TEAMS (GroupTeams): the BLUE / ORANGE slot panel. The leader taps a member, then a slot
        /// (Cloud.set_group_team(id, team, slot)); uneven teams are fine and empty slots stay empty (no bots). The others
        /// see the arrangement.</summary>
        public void OpenTeams()
        {
            bool leader = IsLeader();
            UiBox v = s.Dialogs.OpenModal("GROUP TEAMS", 760f);
            v.name = "GroupTeamPanel";
            v.AddChild(SocialKit.Wrapped(leader ? "Tap a player, then a place, to move them. Empty places stay empty: no bots."
                : "The leader sets the teams.", 17, UiKit.TEXT_DIM, "semi", 680f));
            slotPanel = new SlotPanel { Editable = leader };
            slotPanel.Moved += (id, team, slot) => Link.SetGroupTeam(id, team, team * NetGroup.PerTeam(Game.TeamSize) + slot);
            v.AddChild(slotPanel);
            slotPanel.ShowSlots((int)NetGroup.PerTeam(Game.TeamSize), TeamEntries(Members(), Game.TeamSize));
        }

        /// <summary>on_group_changed: the bar, its panel, the invite's popup, the open TEAMS panel and the mode card's TEAM
        /// panel follow.</summary>
        public void OnGroupChanged()
        {
            Refresh();
            FollowInvited();
            s.Env.RefreshSizeBox?.Invoke();
            if (slotPanel != null && Alive(slotPanel))
            {
                slotPanel.Editable = IsLeader();
                slotPanel.ShowSlots((int)NetGroup.PerTeam(Game.TeamSize), TeamEntries(Members(), Game.TeamSize));
            }
        }

        /// <summary>process: the panel's slide in (0.16 s, cubic out); a closed panel lets go of its rows.</summary>
        public void Process(double delta)
        {
            if (panelV != null && !Alive(panelV))
            {
                panelV = null;
                panelFrame = null;
                slideT = -1.0;
            }
            if (slideT >= 0.0 && panelFrame != null)
            {
                slideT += delta;
                float t = Mathf.Clamp01((float)(slideT / SLIDE_S));
                float eased = 1f - (1f - t) * (1f - t) * (1f - t);
                panelFrame.style.translate = new Translate(-SLIDE_PX * (1f - eased), 0f);
                if (t >= 1f)
                    slideT = -1.0;
            }
        }
    }
}
