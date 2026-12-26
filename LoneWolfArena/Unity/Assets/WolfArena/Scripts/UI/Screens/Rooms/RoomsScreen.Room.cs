// The room's own page (the "room" page while this phone hosts a room or sits in one), ported from scripts/room_page.gd, in its places
// (its numbers below; the page's own top bar over them): this phone's banner strip at the top left, the room's name as the title and X
// (asked first: CLOSE THIS ROOM? / LEAVE THIS ROOM?); the INFO panel (ID with its COPY mark, the arena's picture, the MODE line with a
// padlock when the room has a password, PUBLIC / PRIVATE, the rule table: four values, a chevron unfolds the rest over what is below)
// and the room's chat box under it (RoomsScreen.Chat.cs); the PLAYERS panel (n / max, ONE status line from RoomTexts.Status: the rule
// that also enables START, one line under it: RoomNote, or the page's passing note, the seats of the SlotPanel) and the speaker and the
// mic at the left under it (RoomsScreen.Voice.cs); INVITE above START, the host's START in the bottom right corner (dimmed when it
// cannot go: a tap on it then says why) or the status in START's place for a player; a PAID room's ENTRY chip (PRIZE UP TO and ENTRY,
// PAID or TAP TO PAY) in the top bar and the host's INVITE ALL ONLINE. A tap on another player's seat opens their card (PlayerMenu,
// room_page.gd card): their banner, PROFILE, ADD FRIEND, MUTE and the host's KICK; new in Unity (REPORT A PLAYER, no Godot source: OWNER
// CHANGE 15 Dec) REPORT under them. A join that ended has its own "room" page (lobby_friends.gd _build_room_tab: BuildJoinEnded).
// Somebody in another app (not in Godot: Tools/ported_from/gap_away.txt): a player on the way in reads why nobody answers, with CANCEL
// and CHANGE CODE where the seats stand later; AWAY on a seat; the status line says it, and START asks before it goes without them.
// Node names: RoomHead (RoomMe), RoomInfo, RoomId, RoomCopyId, RoomShare, RoomArena, RoomMode (RoomModeLock), RoomClass, RoomRuleTable,
// RoomRulesMore, RoomRulesAll, RoomPlayers, RoomCount, RoomStatus, RoomNote, SlotPanel (its own names), RoomInvite, RoomStart,
// RoomStartWhy, RoomWait, RoomPaid, RoomLeft (RoomLeftText), RoomInviteAll, RoomFeeWhen; PlayerMenu (RoomPlayerCard, CardProfile, CardAddFriend, CardMute,
// SeatKick, SeatReport, ConfirmCancel); a join on its way: RoomJoin (JoinQuiet, JoinCancel, JoinChange); one that ended:
// JoinState, JoinFee, JoinBack, JoinRetry.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Map;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        const float INFO_W = 0.35f;              // the INFO column's share of the page's width
        const float TOP = 72f;                   // the panels start under the top bar
        const float INFO_BOTTOM = 502f;          // the INFO panel's foot; the chat box below it
        const float PLAYERS_BOTTOM = 562f;       // the PLAYERS panel's foot; INVITE and START below it
        const float PAGE_BOTTOM = 712f;          // the chat box's foot (and the unfolded rules')
        const float PIC_H = 176f;                // the arena's picture (the list rows' thumbnail, larger)
        const int RULES_FOLDED = 4;              // the values the folded rule table shows
        static readonly Color DIM_START = UiColor.WithAlpha(UiKit.SLATE_LO, 0.92f);          // START dimmed: dark yellow
        static readonly Color PANEL_BG = UiColor.WithAlpha(UiKit.GLASS, 0.88f);

        // The parts of the room's page now on screen (null: not built; a host's page has no rWait, a player's no rStart or
        // rFeeWhen). ForgetRoomPage lets them go whenever a page is shown, so a refresh never reaches a page built before.
        Label rCount, rStatus, rNote, rWait, rFeeWhen, rJoinQuiet;
        UiButton rStart, rStartWhy, rInvite, rInviteAll, rPaid, rJoinChange;
        UiBox rJoin;                    // a player on the way in: why nobody answers, CANCEL and CHANGE CODE
        VisualElement rRulesAll;        // the unfolded rules (null: folded)
        SlotPanel rSeats;
        Canvas2D rPaidArt;              // the ENTRY chip's drawing, of these four:
        long rPaidFee, rPaidSize;
        bool rPaidIs, rPaidHost;
        UiPanel rLeftBox;               // a paid room's time (CLOSES IN m:ss), at the right end of the players' head
        Label rLeft;
        string leftTid = "";            // the paid room it is of ("" none), what the game's server said of it, when that is asked again
        GDict leftPage = new GDict();
        long leftAt, leftSaid = -1;     // (ticks; the second it shows, -1 none)
        bool leftOut;                   // an ask is under way
        string feeJoin = "";            // the room this phone's player paid for on the way in: a join that fails says that the fee comes back
        string rInviting = "";          // the paid room whose INVITE ALL ONLINE waits for its answer ("" none)
        bool rStarting;
        string rSig = "";
        string rBuiltAs = "";           // what the room's page on screen was built for: "host", "player"; "" none (the list, the create form)
        string rDrawn = "";             // what its title and INFO column were drawn from (RoomDrawnNow); "" none
        bool joinEnded;                 // the "room" page shows a join that ended (BuildJoinEnded), not the create form

        /// <summary>The room is on this phone: hosted, or joined (or being joined).</summary>
        bool InThisRoom => link.RoomCode != "" || link.JoinState == "asking" || link.JoinState == "in" || link.InRoom();

        /// <summary>What the room's page on screen was built for: "host", "player", or "" when none is (the list or the create
        /// form shows).</summary>
        public string RoomPageRole => rBuiltAs;

        /// <summary>Whether the "room" page shows a join that ended (WRONG PASSWORD, FULL, ...: BuildJoinEnded).</summary>
        public bool JoinEndedShown => joinEnded;

        /// <summary>Show's first step: the room page's parts are let go (the page is built again, or another one comes). A START
        /// on its way (rStarting) is kept: the next room page follows it.</summary>
        void ForgetRoomPage()
        {
            rBuiltAs = "";
            rDrawn = "";
            joinEnded = false;
            rCount = rStatus = rNote = rWait = rFeeWhen = rJoinQuiet = null;
            rStart = rStartWhy = rInvite = rInviteAll = rPaid = rAbsent = rJoinChange = null;
            rJoin = null;
            rRulesAll = null;
            rSeats = null;
            rPaidArt = null;
            rLeftBox = null;
            rLeft = null;
            leftSaid = -1;
            rAbsentText = null;
            rSig = "";
            ForgetChat();
            CloseVoicePopup();
        }

        /// <summary>RoomRules of the room this phone is in (the hosted room's, else the joined room's).</summary>
        GDict RoomRulesNow => link.RoomCode != "" ? link.RoomRules : link.JoinedRules;

        /// <summary>room_page.gd build's size: the room's group (1 SOLO, 2 DUO, 4 SQUAD; a host with no group yet: its rules').</summary>
        long PageSize(bool host)
        {
            long size = link.GroupSize();
            if (size < 1)
                size = GV.Int(host ? link.RoomRules.Get("size", 1L) : 1L);
            return size;
        }

        /// <summary>
        /// What the room's page draws once, when it is built (room_page.gd build: the title from RoomPage.title, the INFO column
        /// from _info_panel): the role, the room's ID, its size, PUBLIC / PRIVATE, the padlock, the host's password and the room's
        /// rules. Godot builds the page again at every room_changed and group_changed (lobby_friends.gd _on_room_changed,
        /// _on_room_group_changed: open("room")); here the page is built again when this changed (RefreshRoomPage), so a join the
        /// host let in shows the room's own name, team size and rules (Cloud.joined_rules came with the host's roster).
        /// </summary>
        string RoomDrawnNow()
        {
            bool host = link.RoomCode != "";
            return (host ? "host|" : "player|") + (host ? link.RoomCode : link.JoiningCode()) + "|" + GV.Str(PageSize(host)) + "|"
                + GV.Str(link.RoomListed()) + "|" + (link.RoomLocked() ? "locked" : "open") + "|" + (link.RoomPin ?? "") + "|"
                + GodotJson.Stringify(RoomRulesNow ?? new GDict());
        }

        /// <summary>RoomPage.paid_state: {} for a free room, else fee, size, whether this phone hosts it, whether its fee is paid and the card.
        /// Not as Godot (W03: hidden, not greyed): {} while the paid rooms are hidden (IRoomsServer.PaidShown), so the page shows
        /// no ENTRY chip (TAP TO PAY), INVITE ALL ONLINE or fee line.</summary>
        public GDict PaidStateNow()
        {
            if (!server.PaidShown())
                return new GDict();
            GDict p = server.RoomPaid();
            if (p != null && !p.IsEmpty())
                return new GDict { ["fee"] = GV.Int(p.Get("fee", 0L)), ["size"] = GV.Int(p.Get("size", 1L)), ["host"] = GV.Str(p.Get("role", "")) == "host", ["paid"] = true, ["card"] = new GDict() };
            if (link.RoomCode != "" || !link.InRoom())
                return new GDict();
            string code = link.GroupRoom() != "" ? link.GroupRoom() : link.JoiningCode();
            GDict c = server.CardFor(code, link.GroupLeader());
            if (c.IsEmpty())
                return new GDict();
            return new GDict { ["fee"] = GV.Int(c.Get("fee", 0L)), ["size"] = GV.Int(c.Get("size", 1L)), ["host"] = false, ["paid"] = false, ["card"] = c };
        }

        /// <summary>RoomPage.status from what the group says now.</summary>
        public RoomStatus StatusNow()
        {
            List<GDict> members = link.Members();
            long size = link.GroupSize();
            var f = new RoomFacts
            {
                InRoom = link.InRoom(),
                Host = link.RoomCode != "",
                Size = size,
                Members = members.Count,
                Starting = link.Starting() || rStarting,
                Online = link.Online,
                GuestThere = link.GuestThere(),
                Plan = link.Plan(),
                FeesWait = !server.RoomPaid().IsEmpty(),
            };
            foreach (GDict m in members)
            {
                long t = Math.Max(0, Math.Min(GV.Int(m.Get("team", 0L)), 1));
                if (t == 0) f.Blue++;
                else f.Orange++;
                if (!IsAway(m))
                    continue;
                if (!GV.Truthy(m.Get("leader", false)))
                    f.Away.Add(GV.Str(m.Get("name", "PLAYER")));
                else if (GV.Truthy(m.Get("guess", false)))
                    f.HostMayBeAway = true;
                else
                    f.HostAway = true;
            }
            return RoomTexts.Status(f);
        }

        /// <summary>Whether a player of the room is in another app now, or may be (Cloud.GroupMembers' "away", "guess").</summary>
        static bool IsAway(GDict member) => GV.Truthy(member.Get("away", false));

        /// <summary>The names of the other players of the room who are.</summary>
        List<string> AwayNow() => RoomsFlow.AwayOf(link.Members());

        /// <summary>Whether this phone's player paid the entry fee of the room `code`, and no START took it: it comes back when he is
        /// not in that room (a host's own fee is not taken before START).</summary>
        bool FeeComesBack(string code) =>
            code != "" && GV.Str(server.Paid.Get("code", "")) == code && GV.Str(server.Paid.Get("role", "")) != "host" && !server.PaidStartKnown();

        /// <summary>
        /// lobby_friends.gd _build_room_tab, a join that ended (Cloud.join_state wrong, full, none, closed, version) on the "room"
        /// page: YOUR ROOM with its "?", the line why (JoinState: WRONG PASSWORD FOR ROOM n, ROOM n IS FULL, ...), BACK TO THE ROOMS
        /// (JoinBack: the join let go, the list) and, after a wrong password, TRY ANOTHER PASSWORD (JoinRetry: the join let go,
        /// ROOM PASSWORD again for the same room and host: Cloud.join_card). Not as Godot: on the way into a room (asking) the
        /// room's page is built (Show), not this page with JOINING ROOM n... and CANCEL; and to a join that brought no password the
        /// same answer says that the room has one (RoomTexts.HasPassword, TYPE THE PASSWORD): nothing wrong was typed. A join whose
        /// entry fee was paid says under it that the fee comes back (JoinFee; the challenge itself is let go meanwhile: feeJoin).
        /// </summary>
        void BuildJoinEnded()
        {
            joinEnded = true;
            string join = link.JoinState ?? "";
            string code = link.JoiningCode();
            UiBox col = PageColumn(false, out _);
            col.AddChild(SectionHead("JoinHead", "YOUR ROOM"));
            PlaceNote(col, 20);
            bool none = join == "wrong" && !link.RoomLocked();
            Label st = UiKit.Label(none ? RoomTexts.HasPassword(code) : RoomTexts.JoinStateText(join, code, false, false), 24, UiKit.TEXT, "heavy");
            st.name = "JoinState";
            col.AddChild(st);
            if (FeeComesBack(code))
                feeJoin = code;
            if (code != "" && feeJoin == code)
            {
                Label fee = UiKit.Label(RoomTexts.FEE_BACK, 20, UiKit.TEXT, "bold");
                fee.name = "JoinFee";
                col.AddChild(fee);
            }
            var row = HBox(12);
            UiButton back = UiKit.Button("BACK TO THE ROOMS", 19, "light", new Vector2(240f, 56f));
            back.name = "JoinBack";
            back.Pressed += () =>
            {
                link.LeaveJoin();
                Open("rooms");
            };
            row.AddChild(back);
            if (join == "wrong")
            {
                UiButton again = UiKit.Button(none ? RoomTexts.TYPE_PASSWORD : RoomTexts.TRY_PASSWORD, 19, "primary", new Vector2(300f, 56f));
                again.name = "JoinRetry";
                GDict card = link.JoinCard();       // (the same host again: the room picked from the list)
                bool left = link.InGroup();         // (who is in a team said before this join that he leaves it for the room)
                again.Pressed += () =>
                {
                    link.LeaveJoin();
                    AskPin(code, "", false, card, new GDict(), left);
                };
                row.AddChild(again);
            }
            col.AddChild(row);
        }

        void BuildRoomPage()
        {
            bool host = link.RoomCode != "";
            GDict rules = RoomRulesNow;
            long size = PageSize(host);
            var root = new VisualElement { name = "RoomPageRoot", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(root);
            body.Add(root);
            OwnStrip(root, "RoomHead", "RoomMe");
            InfoPanel(root, host, rules, size);
            ChatBox(root);
            PlayersPanel(root);
            ActionRow(root, host);
            PaidParts(root, host);
            rBuiltAs = host ? "host" : "player";
            rDrawn = RoomDrawnNow();
            RefreshRoomPage();
        }

        /// <summary>room_page.gd own_strip: this phone's banner strip in a page's top bar, at its left (`headName`: its place, `meName`: the
        /// strip); nothing in it where no game runs (tests of a page alone).</summary>
        void OwnStrip(VisualElement parent, string headName, string meName)
        {
            var head = new VisualElement { name = headName, pickingMode = PickingMode.Ignore };
            UiKit.Anchor(head, 0f, 0f, 0f, 0f, 8f, 6f, 348f, 66f);
            parent.Add(head);
            GameState game = env.Social?.Invoke()?.Game ?? (Services.TryGet(out GameState g) ? g : null);
            if (game == null)
                return;
            PlayerBanner me = PlayerBanner.Make(PlayerBanner.Mine(game), 340f, 60f, game);
            me.name = meName;
            head.Add(me);
        }

        /// <summary>room_page.gd _panel: a dark panel with a thin light edge and a short yellow bar on its top edge.</summary>
        static VisualElement PagePanel(string nodeName, Color bg)
        {
            var p = new UiPanelBox { name = nodeName, pickingMode = PickingMode.Ignore, Panel = UiKit.Box(bg, 0, 1, UiColor.WithAlpha(UiKit.LINE, 0.09f), 0f) };
            var bar = new UiColorRect { name = "PanelBar", Color = UiColor.WithAlpha(UiKit.LINE, 0.34f), pickingMode = PickingMode.Ignore };
            UiKit.Anchor(bar, 0f, 0f, 0f, 0f, 0f, 0f, 56f, 3f);
            p.Add(bar);
            return p;
        }

        /// <summary>room_page.gd _info_panel: ID and COPY, the arena, the mode line, PUBLIC / PRIVATE and the rule table.</summary>
        void InfoPanel(VisualElement root, bool host, GDict rules, long size)
        {
            VisualElement p = PagePanel("RoomInfo", PANEL_BG);
            UiKit.Anchor(p, 0f, 0f, INFO_W, 0f, 8f, TOP, -6f, INFO_BOTTOM);
            root.Add(p);
            UiBox v = VBox(4);
            UiKit.Anchor(v, 0f, 0f, 1f, 1f, 14f, 6f, -14f, -6f);
            p.Add(v);
            string code = host ? link.RoomCode : link.JoiningCode();
            UiBox idRow = HBox(2);
            Label idl = UiKit.Label("ID  " + code, 25, UiKit.TEXT, "heavy");
            idl.name = "RoomId";
            idl.style.unityTextAlign = TextAnchor.MiddleLeft;
            idRow.AddChild(idl);
            UiButton copy = DrawnButton("RoomCopyId", new Vector2(UiKit.TOUCH_MIN, UiKit.TOUCH_MIN), DrawCopy);
            copy.Pressed += () =>
            {
                env.ClipboardSet(RoomTexts.ShareRoom(code, host, link.RoomPin));
                Note(RoomTexts.COPIED);
            };
            idRow.AddChild(copy);
            if (env.ShareText != null)
            {
                // not in the Godot game (NOTES 11.05): the phone's share sheet with the invite and the download page; when
                // it does not open, the invite goes to the clipboard as COPY puts it there
                idRow.AddChild(Gap());
                UiButton share = UiKit.Button(RoomTexts.SHARE, 17, "dark", new Vector2(100f, UiKit.TOUCH_MIN));
                share.name = "RoomShare";
                share.Pressed += () =>
                {
                    string invite = RoomTexts.InviteText(code, host, link.RoomPin, env.DownloadLink?.Invoke() ?? "");
                    if (!env.ShareText(invite))
                    {
                        env.ClipboardSet(invite);
                        Note(RoomTexts.COPIED);
                    }
                };
                idRow.AddChild(share);
            }
            v.AddChild(idRow);
            // the arena, as a wide banner with its name on a dark strip
            var pic = new VisualElement { name = "RoomArena", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(pic, new Vector2(0f, PIC_H));
            pic.style.overflow = Overflow.Hidden;
            int hall = Maps.OfRoom(rules);
            Texture2D map = Halls.Picture(hall);
            var art = new Canvas2D { name = "RoomArenaArt" };
            art.Draw += ci =>
            {
                var r = new Rect(Vector2.zero, ci.Size);
                DrawMap(ci, map, r);
                ci.DrawRect(new Rect(0f, r.height - 30f, r.width, 30f), UiColor.WithAlpha(UiKit.GLASS, 0.62f));
                HudDraw.Text(ci, Halls.Name(hall), new Vector2(r.width * 0.5f, r.height - 15f), 18, UiKit.TEXT, 1, 0, "heavy");
                ci.DrawRect(r, UiColor.WithAlpha(UiKit.GLASS, 0.62f), false, 1f);
            };
            pic.Add(art);
            v.AddChild(pic);
            // the mode line, with a padlock at its right end when the room has a password
            UiBox line = HBox(0);
            UiLayout.SetCustomMinimumSize(line, new Vector2(0f, 32f));
            Label mode = UiKit.Ellipsis(UiKit.Label(RoomTexts.ModeLine(rules, size), 19, UiKit.TEXT, "heavy"));
            mode.name = "RoomMode";
            mode.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(mode, UiLayout.SIZE_EXPAND_FILL);
            line.AddChild(mode);
            if (link.RoomLocked() || (host && link.RoomPin != ""))
            {
                var holder = new VisualElement { name = "RoomModeLock", pickingMode = PickingMode.Ignore };
                UiLayout.SetCustomMinimumSize(holder, new Vector2(30f, 32f));
                var padlock = new Canvas2D { name = "Padlock" };
                padlock.Draw += ci => DrawLock(ci, new Vector2(ci.Size.x - 11f, ci.Size.y * 0.5f - 2f), UiKit.TEXT_DIM);
                holder.Add(padlock);
                line.AddChild(holder);
            }
            v.AddChild(line);
            Label cls = UiKit.Ellipsis(UiKit.Label(RoomTexts.ClassLine(link.RoomListed(), host, link.RoomPin), 19, UiKit.TEXT, "bold"));
            cls.name = "RoomClass";
            v.AddChild(cls);
            // the rule table: four values folded; the chevron unfolds the rest under them
            UiGrid table = RuleGrid(rules, size > 1, 0, RULES_FOLDED);
            table.name = "RoomRuleTable";
            v.AddChild(table);
            UiButton more = DrawnButton("RoomRulesMore", new Vector2(0f, UiKit.TOUCH_MIN), (ci, _) => DrawChevron(ci, rRulesAll != null));
            more.Pressed += () =>
            {
                ToggleRules(root, rules, size > 1);
                more.Q<Canvas2D>("Glyph").QueueRedraw();
            };
            v.AddChild(more);
        }

        /// <summary>room_page.gd rule_grid: two columns of label (grey caps) and value (white, right-aligned; yellow when it differs from
        /// CLASSIC), the rows `from` .. `to` (without it) of RoomRules.Table.</summary>
        static UiGrid RuleGrid(GDict rules, bool team, int from, int to)
        {
            var g = new UiGrid { Columns = 4, HSeparation = 10, VSeparation = 2 };
            List<RoomRules.TableRow> list = RoomRules.Table(rules, team);
            for (int i = from; i < Math.Min(list.Count, to); i++)
            {
                RoomRules.TableRow row = list[i];
                Label k = UiKit.Ellipsis(UiKit.Label(row.Label, 17, UiKit.TEXT_DIM, "bold"));
                k.name = "RuleKey_" + row.Key;
                UiLayout.SetSizeFlagsHorizontal(k, UiLayout.SIZE_EXPAND_FILL);
                g.Add(k);
                Label val = UiKit.Label(RoomTexts.RuleValue(row), 17, row.Differs ? UiKit.TEXT : UiKit.TEXT_DIM, "heavy");
                val.name = "RuleValue_" + row.Key;
                val.style.unityTextAlign = TextAnchor.UpperRight;
                g.Add(val);
            }
            return g;
        }

        /// <summary>room_page.gd _toggle_rules: the rows after the four of the folded table over the chat box (RoomRulesAll: one table, read
        /// on), or folded again.</summary>
        void ToggleRules(VisualElement root, GDict rules, bool team)
        {
            if (rRulesAll != null)
            {
                rRulesAll.RemoveFromHierarchy();
                rRulesAll = null;
                return;
            }
            rRulesAll = PagePanel("RoomRulesAll", UiColor.WithAlpha(UiKit.GLASS, 0.92f));
            UiLayout.SetMouseFilter(rRulesAll, UiLayout.MOUSE_FILTER_STOP);
            UiKit.Anchor(rRulesAll, 0f, 0f, INFO_W, 0f, 8f, INFO_BOTTOM - 6f, -6f, PAGE_BOTTOM);
            root.Add(rRulesAll);
            UiGrid g = RuleGrid(rules, team, RULES_FOLDED, int.MaxValue);
            UiKit.Anchor(g, 0f, 0f, 1f, 1f, 14f, 12f, -14f, 0f);
            rRulesAll.Add(g);
        }

        /// <summary>A button that is only its drawing (Godot's StyleBoxEmpty in every state): `draw` gets the canvas and whether a finger
        /// holds it; a tap plays "ui_click" at `db` (null: its own sound; room_page.gd _glyph_button).</summary>
        static UiButton DrawnButton(string nodeName, Vector2 size, Action<ICanvas2D, bool> draw, double? db = -6.0)
        {
            var b = new UiButton { name = nodeName, focusable = false, Flat = true };
            b.CustomMinimumSize = size;
            var art = new Canvas2D { name = "Glyph" };
            art.Draw += ci => draw(ci, b.IsPressed());
            b.Add(art);
            RedrawOnPress(b, art);
            if (db.HasValue)
                b.Pressed += () => UiKit.Play("ui_click", db.Value);
            return b;
        }

        /// <summary>_glyph_button's "copy": two sheets.</summary>
        static void DrawCopy(ICanvas2D ci, bool pressed)
        {
            Vector2 c = ci.Size * 0.5f;
            Color ink = pressed ? UiKit.ACCENT : UiKit.TEXT;
            ci.DrawRect(new Rect(c.x - 9f, c.y - 12f, 15f, 19f), ink, false, 2f);
            var front = new Rect(c.x - 4f, c.y - 6f, 15f, 19f);
            ci.DrawRect(front, UiKit.INK);
            ci.DrawRect(front, ink, false, 2f);
        }

        static readonly Vector2[] chevron = new Vector2[3];

        /// <summary>_glyph_button's "chevron": down, or up while what it unfolds is open.</summary>
        static void DrawChevron(ICanvas2D ci, bool open)
        {
            Vector2 c = ci.Size * 0.5f;
            float d = open ? -1f : 1f;
            chevron[0] = c + new Vector2(-11f, -4f * d);
            chevron[1] = c + new Vector2(0f, 5f * d);
            chevron[2] = c + new Vector2(11f, -4f * d);
            ci.DrawPolyline(chevron, UiKit.TEXT, 3f, true);
        }

        /// <summary>room_page.gd _players_panel: the head (people mark, n / max, the status line), one line under it and the seats.</summary>
        void PlayersPanel(VisualElement root)
        {
            VisualElement p = PagePanel("RoomPlayers", PANEL_BG);
            UiKit.Anchor(p, INFO_W, 0f, 1f, 0f, 10f, TOP, -8f, PLAYERS_BOTTOM);
            root.Add(p);
            UiBox v = VBox(8);
            UiKit.Anchor(v, 0f, 0f, 1f, 1f, 16f, 8f, -16f, -10f);
            p.Add(v);
            UiBox head = HBox(10);
            UiLayout.SetCustomMinimumSize(head, new Vector2(0f, 40f));
            UiTextureRect people = UiKit.Icon("v_player", 26f, Color.white);
            UiLayout.SetSizeFlagsVertical(people, UiLayout.SIZE_SHRINK_CENTER);
            head.AddChild(people);
            rCount = UiKit.Label("", 21, UiKit.TEXT, "heavy");
            rCount.name = "RoomCount";
            rCount.style.unityTextAlign = TextAnchor.MiddleLeft;
            head.AddChild(rCount);
            rStatus = UiKit.Ellipsis(UiKit.Label("", 18, UiKit.TEXT_DIM, "bold"));
            rStatus.name = "RoomStatus";
            rStatus.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(rStatus, UiLayout.SIZE_EXPAND_FILL);
            head.AddChild(rStatus);
            rLeftBox = new UiPanel { name = "RoomLeft", pickingMode = PickingMode.Ignore };      // (VIEW DETAILS' chip, as high as this head)
            rLeftBox.Panel = UiKit.Chamfer(new Color(0f, 0f, 0f, 0.55f), 6, 1, UiColor.WithAlpha(PaidArt.GOLD_HI, 0.7f), 8f, new[] { "br" });
            UiLayout.SetSizeFlagsVertical(rLeftBox, UiLayout.SIZE_SHRINK_CENTER);
            rLeft = UiKit.Label("", 17, PaidArt.GOLD_HI, "heavy");
            rLeft.name = "RoomLeftText";
            rLeftBox.AddChild(rLeft);
            rLeftBox.style.display = DisplayStyle.None;
            head.AddChild(rLeftBox);
            v.AddChild(head);
            var rule = new UiColorRect { Color = UiColor.WithAlpha(UiKit.LINE, 0.13f), pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(rule, new Vector2(0f, 1f));
            v.AddChild(rule);
            rNote = UiKit.Label("", 17, UiKit.TEXT, "bold");
            rNote.name = "RoomNote";
            rNote.style.whiteSpace = WhiteSpace.Normal;
            v.AddChild(rNote);
            PlaceNote(v, 17);
            if (link.RoomCode == "")
                JoinBox(v);
            rSeats = new SlotPanel { Seats = true };
            rSeats.TakeEmpty = true;
            rSeats.SlotTapped += AskPlace;
            rSeats.PlayerTapped += SeatTapped;
            v.AddChild(rSeats);
            if (link.RoomCode != "")
                AbsentBar(v);
        }

        /// <summary>
        /// A player on the way into the room, where its seats stand later (not in Godot: gap_away.txt): once nobody has answered for a
        /// while why that may be, and always CANCEL and CHANGE CODE. The join goes on asking meanwhile (Rooms/GroupAway.cs): the host's
        /// first answer lets the player in.
        /// </summary>
        void JoinBox(UiBox v)
        {
            rJoin = VBox(10);
            rJoin.name = "RoomJoin";
            rJoin.style.paddingTop = 18f;
            rJoinQuiet = UiKit.Label(RoomTexts.JoinQuietText(link.RoomListed() == 1), 24, UiKit.TEXT, "heavy");
            rJoinQuiet.name = "JoinQuiet";
            rJoinQuiet.style.whiteSpace = WhiteSpace.Normal;
            rJoin.AddChild(rJoinQuiet);
            UiBox row = HBox(12);
            UiButton cancel = UiKit.Button("CANCEL", 20, "light", new Vector2(190f, UiKit.TOUCH_MIN));
            cancel.name = "JoinCancel";
            cancel.Pressed += () => LeaveTheJoin(false);
            row.AddChild(cancel);
            rJoinChange = UiKit.Button(RoomTexts.CHANGE_CODE, 20, "dark", new Vector2(230f, UiKit.TOUCH_MIN));
            rJoinChange.name = "JoinChange";
            rJoinChange.Pressed += () => LeaveTheJoin(true);
            row.AddChild(rJoinChange);
            rJoin.AddChild(row);
            v.AddChild(rJoin);
        }

        void FollowJoin()
        {
            if (rJoin == null)
                return;
            bool on = !link.InRoom() && (link.JoinState == "asking" || link.JoinState == "in");
            UiLayout.SetVisible(rJoin, on);
            if (!on)
                return;
            UiLayout.SetVisible(rJoinQuiet, link.JoinQuiet());
            UiLayout.SetVisible(rJoinChange, !link.RoomWaitingHost());              // (back to his own room after its match)
        }

        /// <summary>CANCEL and CHANGE CODE of a join on its way: it ends, and the list shows; `change`: with the ID in the field, to put it
        /// right. Where the ENTRY FEE is paid the page's X does it: it asks first.</summary>
        void LeaveTheJoin(bool change)
        {
            if (GV.Truthy(PaidStateNow().Get("paid", false)))
            {
                AskLeave();
                return;
            }
            string code = link.JoiningCode();
            link.LeaveJoin();
            Open("rooms");
            if (!change)
                return;
            UiLineEdit field = idField;
            field.Text = code;
            ShowJoin(false);
            // (once the page is up, as every field that opens the phone's keyboard)
            field.schedule.Execute(() =>
            {
                if (field.panel == null || popup != null)
                    return;
                field.Focus();
                field.CaretColumn = field.Text.Length;
            }).ExecuteLater(200);
        }

        /// <summary>room_page.gd _action_row: the voice's marks, INVITE above START in the bottom right corner (or, for a player, the status
        /// there).</summary>
        void ActionRow(VisualElement root, bool host)
        {
            VoiceRow(root);
            var br = new[] { "br" };
            rInvite = UiKit.Button("INVITE", 18, "light", new Vector2(210f, UiKit.TOUCH_MIN));
            rInvite.name = "RoomInvite";
            rInvite.Icon = UiKit.IconTexture("v_friend_add");
            rInvite.AddThemeConstantOverride("icon_max_width", 26);
            foreach (string c in new[] { "icon_normal_color", "icon_pressed_color", "icon_hover_color" })
                rInvite.AddThemeColorOverride(c, UiKit.ON_ACCENT);
            UiKit.Anchor(rInvite, 1f, 0f, 1f, 0f, -218f, PLAYERS_BOTTOM + 8f, -8f, PLAYERS_BOTTOM + 8f + UiKit.TOUCH_MIN);
            rInvite.Pressed += OpenInvite;
            root.Add(rInvite);
            if (!host)
            {
                rWait = UiKit.Label("", 18, UiKit.TEXT, "heavy");
                rWait.name = "RoomWait";
                rWait.style.unityTextAlign = TextAnchor.MiddleCenter;
                rWait.style.whiteSpace = WhiteSpace.Normal;
                UiKit.SetLabelStyle(rWait, UiKit.Chamfer(UiColor.WithAlpha(UiKit.GLASS, 0.88f), 10, 1, UiColor.WithAlpha(UiKit.LINE, 0.34f), 10f, br));
                Corner(rWait);
                root.Add(rWait);
                return;
            }
            rStart = UiKit.Button("START", 34, "primary", new Vector2(300f, 78f));
            rStart.name = "RoomStart";
            StyleBoxFlat dim = UiKit.Chamfer(DIM_START, 11, 0, Color.clear, 12f, br);
            dim.BorderWidthBottom = 3;
            dim.BorderColor = UiColor.Darkened(DIM_START, 0.3f);
            rStart.AddThemeStyleboxOverride("disabled", dim);
            rStart.AddThemeColorOverride("font_disabled_color", UiColor.WithAlpha(UiKit.GLASS, 0.62f));
            rStart.Pressed += OnStart;
            Corner(rStart);
            root.Add(rStart);
            // dimmed, a tap says why (the same line as the PLAYERS panel's head); beside START, not in it: UI Toolkit gives a disabled
            // button's children no tap either
            rStartWhy = new UiButton { name = "RoomStartWhy", focusable = false, Flat = true };
            rStartWhy.Pressed += SayWhyNoStart;
            Corner(rStartWhy);
            root.Add(rStartWhy);
        }

        /// <summary>room_page.gd _corner: in the page's bottom right corner, START's size.</summary>
        static void Corner(VisualElement c) => UiKit.Anchor(c, 1f, 1f, 1f, 1f, -308f, -86f, -8f, -8f);

        /// <summary>START live or dimmed; dimmed, RoomStartWhy takes its taps.</summary>
        void DimStart(bool dim)
        {
            rStart.Disabled = dim;
            UiLayout.SetVisible(rStartWhy, dim);
        }

        /// <summary>room_page.gd _paid_parts' places: a PAID room's ENTRY chip (PRIZE UP TO, ENTRY, PAID / TAP TO PAY) in the top bar beside
        /// this phone's strip, the host's INVITE ALL ONLINE at the left of INVITE, when its fee is taken at the left of START.</summary>
        void PaidParts(VisualElement root, bool host)
        {
            rPaid = new UiButton { name = "RoomPaid", focusable = false, Flat = true };
            UiKit.Anchor(rPaid, 0f, 0f, 0f, 0f, 360f, 6f, 660f, 66f);
            rPaidFee = -1;
            rPaidArt = new Canvas2D { name = "PaidChip" };
            rPaidArt.Draw += ci => DrawPaidChip(ci, ci.Size, rPaidFee, rPaidSize, rPaidIs, rPaidHost);
            rPaid.Add(rPaidArt);
            rPaid.Add(new PaidMark("PaidMark", 38f).At(28f, 1f));
            rPaid.Pressed += OnPaidChip;
            root.Add(rPaid);
            if (!host)
                return;
            rInviteAll = UiKit.Button("INVITE ALL ONLINE", 17, "dark", new Vector2(250f, UiKit.TOUCH_MIN));
            rInviteAll.name = "RoomInviteAll";
            rInviteAll.Pressed += OnInviteAll;
            UiKit.Anchor(rInviteAll, 1f, 0f, 1f, 0f, -480f, PLAYERS_BOTTOM + 8f, -230f, PLAYERS_BOTTOM + 8f + UiKit.TOUCH_MIN);
            root.Add(rInviteAll);
            rFeeWhen = UiKit.Label(RoomTexts.HOST_FEE_LINE.Replace(". ", ".\n"), 17, UiKit.TEXT, "bold");      // (a sentence a line)
            rFeeWhen.name = "RoomFeeWhen";
            rFeeWhen.pickingMode = PickingMode.Ignore;
            rFeeWhen.style.whiteSpace = WhiteSpace.Normal;
            rFeeWhen.style.unityTextAlign = TextAnchor.MiddleRight;
            UiKit.Anchor(rFeeWhen, INFO_W, 1f, 1f, 1f, 168f, -86f, -322f, -8f);
            root.Add(rFeeWhen);
        }

        /// <summary>
        /// room_page.gd follow_status: everything the page shows that follows the room (called when the room, the group, the
        /// wallets or the open list change, and every RoomsHost.REFRESH_S), only the parts the page was built with (a host's
        /// START, INVITE ALL ONLINE and fee line; a player's line in START's place). With lobby_friends.gd _on_room_changed's page
        /// part (open("room") at each room_changed and group_changed): this phone's own room or join changed what the page is
        /// (the create form gave way to the room CREATE ROOM opened, a player became a host or a host a player, or the room's
        /// ID, team size, PUBLIC / PRIVATE, padlock, password or rules are not what the page drew: RoomDrawnNow, such as a join
        /// its host let in, whose roster brought the room's rules), so the room's page is built again, unless a popup is over it
        /// (RoomPage.asking: the page goes on following the room under it, and the next refresh after it closed builds it);
        /// the create form is never redrawn otherwise. Out of the room, why is the lobby's to say (RoomsHost.OnRoomChanged:
        /// Cloud.room_notice, then the list); a join that ended has its own page (BuildJoinEnded).
        /// </summary>
        void RefreshRoomPage()
        {
            if (page != "room")
                return;
            bool inside = InThisRoom;
            bool host = link.RoomCode != "";
            if (inside && !host)
                feeJoin = FeeComesBack(link.JoiningCode()) ? link.JoiningCode() : "";
            if (rBuiltAs.Length == 0)
            {
                // (the create form: the room's page once this phone is in a room, CREATE ROOM's)
                if (inside && popup == null)
                    Open("room");
                return;
            }
            if (!inside)
            {
                if (link.RoomNotice != "")
                    return;                     // (the room went: its host closed it, this phone was kicked; the lobby says why)
                if (link.ClosedForMatch())
                    return;                     // (its host has its seat, this phone's comes next: STARTING... and who plays stay)
                if (link.JoinState != "" && link.JoinState != "asking" && link.JoinState != "in")
                {
                    // (_on_room_changed: open("room"): the join that ended has its page, why with BACK TO THE ROOMS and TRY
                    //  ANOTHER PASSWORD; under a popup the page waits, and the next refresh after it closed builds it)
                    if (popup == null)
                        Open("room");
                    return;
                }
                if (!host && link.JoinState == "" && link.Members().Count > 0)
                {
                    env.Close();                // (not in Godot, gap_away.txt: a friend's GROUP INVITE taken on the way in: his team is in the lobby)
                    return;
                }
            }
            else if ((rBuiltAs == "host") != host || !string.Equals(RoomDrawnNow(), rDrawn, StringComparison.Ordinal))
            {
                // (a page built for the other role, or for another room, team size or rules: the room's page for what this
                //  phone is in now; under a popup the page goes on following the room, and is built once the popup closed)
                if (popup == null)
                {
                    Open("room");
                    return;
                }
            }
            RoomStatus st = StatusNow();
            List<GDict> members = link.Members();
            long size = link.GroupSize();
            long per = NetGroup.Places(size, true);
            rCount.text = GStr.Format("%d/%d", members.Count, 2 * per);
            string line = st.Text;
            if (link.JoinState == "asking" || link.JoinState == "in")
            {
                if (!link.InRoom())
                    line = RoomTexts.JoinStateText(link.JoinState, link.JoiningCode(), link.RoomWaitingHost(), link.RoomHeld());
            }
            rStatus.text = line;
            string note = host && members.Count < 2 ? RoomTexts.HostedLine(link.RoomPublic) : "";
            if (link.ClockSkewed && host && link.RoomPublic)
                note = RoomTexts.CLOCK_WRONG;
            rNote.text = link.Online ? note : link.OfflineLine;
            // the seats: each player in their team's place (the roster slot, team * per_team + place)
            long baseSlots = NetGroup.PerTeam(size);
            var entries = new List<GDict>();
            foreach (GDict m in members)
            {
                long t = Math.Max(0, Math.Min(GV.Int(m.Get("team", 0L)), 1));
                entries.Add(new GDict
                {
                    ["id"] = GV.Str(m.Get("id", "")),
                    ["name"] = GV.Str(m.Get("name", "PLAYER")),
                    ["team"] = t,
                    ["slot"] = GV.Int(m.Get("slot", 0L)) - t * baseSlots,
                    ["host"] = GV.Truthy(m.Get("leader", false)),
                    ["me"] = GV.Truthy(m.Get("me", false)),
                    ["lk"] = m.Get("lk", new List<object>()),
                    ["away"] = IsAway(m),
                });
            }
            string sig = SeatsDrawnNow(size, entries);
            if (sig != rSig)
            {
                rSig = sig;
                rSeats.HostWord = "HOST";
                rSeats.ShowSlots((int)per, entries);
            }
            UiLayout.SetVisible(rSeats, link.InRoom());     // (_players_panel: no places on the way into a room)
            FollowJoin();
            rInvite.Disabled = !link.InRoom();
            GDict ps = PaidStateNow();
            bool paid = !ps.IsEmpty();
            rPaid.style.display = paid ? DisplayStyle.Flex : DisplayStyle.None;
            if (paid)
            {
                long fee = GV.Int(ps["fee"]), of = GV.Int(ps["size"]);
                bool isPaid = GV.Truthy(ps["paid"]), hosts = GV.Truthy(ps["host"]);
                if (fee != rPaidFee || of != rPaidSize || isPaid != rPaidIs || hosts != rPaidHost)
                {
                    rPaidFee = fee;
                    rPaidSize = of;
                    rPaidIs = isPaid;
                    rPaidHost = hosts;
                    rPaidArt.QueueRedraw();
                }
            }
            FollowLeft(!paid ? null : server.RoomPaid().IsEmpty() ? (GDict)ps["card"] : server.RoomPaid());
            if (rStart != null)
            {
                // (a host's page: INVITE ALL ONLINE, the fee line and START)
                GDict p = server.RoomPaid();
                rInviteAll.style.display = paid && link.RoomPublic ? DisplayStyle.Flex : DisplayStyle.None;
                ShowInviteAll(p, false);
                rFeeWhen.style.display = paid && GV.Truthy(ps["host"]) ? DisplayStyle.Flex : DisplayStyle.None;
                DimStart(!st.Ok || rStarting);
                if (!rStarting)
                    UiKit.SetCaption(rStart, "START");
                FollowAbsent(paid && !rStarting ? p : null, members);
            }
            if (rWait != null)
                rWait.text = line;              // (a player's page: the status in START's place)
            FillChat();
            ShowStatusLine();                   // (one line at a time under the head: RoomNote or the page's note)
        }

        /// <summary>What the seats are drawn from: who sits where, and all a seat shows of its player (the name, the host's mark, the
        /// own row, the picture, banner and level, muted here or not, in another app or not): one that comes or changes later draws the
        /// seats again.</summary>
        static string SeatsDrawnNow(long size, List<GDict> entries)
        {
            var sb = new System.Text.StringBuilder().Append(GV.Str(size));
            foreach (GDict e in entries)
            {
                sb.Append('|').Append(GV.Str(e["id"])).Append(':').Append(GV.Str(e["team"])).Append(':').Append(GV.Str(e["slot"]))
                    .Append(GV.Truthy(e["host"]) ? ":host" : "").Append(GV.Truthy(e["me"]) ? ":me" : "")
                    .Append(VoiceButtons.Voice.IsMuted(GV.Str(e["id"])) ? ":muted" : "").Append(GV.Truthy(e["away"]) ? ":away" : "")
                    .Append(':').Append(GV.Str(e["name"]));
                if (e["lk"] is List<object> look)
                    foreach (object part in look)
                        sb.Append(':').Append(GV.Str(part));
            }
            return sb.ToString();
        }

        /// <summary>Not in Godot: the time the paid room `card` (null: none) has left before the game's server closes it, as VIEW DETAILS shows
        /// it: the server says when, asked once (again every RoomTexts.POLL_S while it does not answer; until then from when the card says
        /// that the room was made). Hidden while it is not known.</summary>
        void FollowLeft(GDict card)
        {
            if (rLeft == null)
                return;
            string tid = TidOf(card);
            if (tid != leftTid)
            {
                leftTid = tid;
                leftPage = new GDict();
                leftAt = 0;
                leftOut = false;
            }
            long now = env.Ticks();
            if (tid != "" && !leftOut && leftPage.IsEmpty() && now >= leftAt)
            {
                leftOut = true;
                leftAt = now + RoomTexts.POLL_S * 1000;
                server.FetchChallenge(tid, (ok, got) =>
                {
                    if (leftTid != tid)
                        return;
                    leftOut = false;
                    if (ok && got != null && GV.Int(got.Get("deadline", 0L)) > 0)
                        leftPage = got;
                });
            }
            long ms = tid == "" ? -1 : RoomTexts.LeftMs(card, leftPage, env.UnixMs() + server.ServerOffset);
            long said = ms < 0 ? -1 : ms / 1000;
            if (said == leftSaid)
                return;
            leftSaid = said;
            rLeftBox.style.display = said < 0 ? DisplayStyle.None : DisplayStyle.Flex;
            rLeft.text = ServerApi.LeftText(ms);
        }

        // ---------------------------------------------------------------- the actions

        /// <summary>_paid_parts' drawing without its mark (PaidMark): the ENTRY chip of a room of `size` a team for `fee` coins: PRIZE UP TO
        /// behind our gem, ENTRY behind our coin, PAID or TAP TO PAY at its right end. Not as Godot: AT START on the page of its host
        /// (`atStart`), whose fee is taken only then.</summary>
        public static void DrawPaidChip(ICanvas2D ci, Vector2 sz, long fee, long size, bool paid, bool atStart = false)
        {
            Vector2[] plate = UiKit.ChamferPoints(new Rect(Vector2.zero, sz), 10f, new[] { "br" });
            ci.DrawColoredPolygon(plate, UiColor.WithAlpha(UiKit.GLASS, 0.88f));
            var edge = new Vector2[plate.Length + 1];
            plate.CopyTo(edge, 0);
            edge[plate.Length] = plate[0];
            ci.DrawPolyline(edge, UiColor.WithAlpha(UiKit.LINE, 0.34f), 1.5f);
            PaidArt.DrawGem(ci, new Vector2(61f, 20f), 7.5f);
            HudDraw.Text(ci, RoomTexts.ChipPrize(fee, size), new Vector2(73f, 20f), 19, PaidArt.GEM_BLUE, 0, 0, "heavy");     // (before START: every place's fee at most)
            PaidArt.DrawCoin(ci, new Vector2(61f, 43f), 7f);
            HudDraw.Text(ci, RoomTexts.ChipEntry(fee), new Vector2(73f, 43f), 17, UiKit.TEXT, 0, 0, "bold");
            HudDraw.Text(ci, atStart ? "AT START" : paid ? "PAID" : "TAP TO PAY", new Vector2(sz.x - 14f, sz.y * 0.5f), 17,
                atStart ? UiKit.TEXT : paid ? UiKit.TEXT : UiColor.Lightened(UiKit.BAD, 0.2f), 2, 0, "heavy");
        }

        void OnPaidChip()
        {
            GDict ps = PaidStateNow();
            if (ps.IsEmpty())
                return;
            UiKit.Play("ui_click", -4.0);
            if (!GV.Truthy(ps["paid"]))
                Flow.PayInRoom((GDict)ps["card"]);
            else
                Notice("PAID CHALLENGE", RoomTexts.FeeText(GV.Int(ps["fee"])));
        }

        /// <summary>INVITE ALL ONLINE of the paid room `p` (null: none), INVITING... until the server answered, INVITED once every player online
        /// has the invite (`done`: this answer said so).</summary>
        void ShowInviteAll(GDict p, bool done)
        {
            done |= p != null && GV.Truthy(p.Get("invited", false));
            bool waits = !done && rInviting != "" && rInviting == TidOf(p);
            rInviteAll.Disabled = done || waits;
            UiKit.SetCaption(rInviteAll, done ? "INVITED" : waits ? "INVITING..." : "INVITE ALL ONLINE");
        }

        static string TidOf(GDict p) => p == null ? "" : GV.Str(p.Get("tid", ""));

        void OnInviteAll()
        {
            string tid = TidOf(server.RoomPaid());
            rInviting = tid;
            ShowInviteAll(server.RoomPaid(), false);
            server.InviteAll(r =>
            {
                if (rInviting == tid)
                    rInviting = "";
                if (rInviteAll == null || page != "room" || tid != TidOf(server.RoomPaid()))
                    return;
                ShowInviteAll(server.RoomPaid(), r.Ok || r.Err == "invited");
                if (r.Ok || r.Err == "invited")
                {
                    Note(r.Ok ? "EVERY PLAYER ONLINE GETS YOUR INVITE" : ServerApi.ErrText(r.Err, r.Data));
                    return;
                }
                if (ServerApi.SaysClosed(r.Err, r.Data))
                    Notice(ServerApi.CLOSED_TEXT, server.RefusedWhy(r.Err, "paid"));      // (and why: the server's text)
                else if (!Flow.AskedAdult(r, "room", () =>
                         {
                             OpenPage("room");
                             OnInviteAll();
                         }))
                    Note(ServerApi.ErrText(r.Err, r.Data));
            });
        }

        /// <summary>RoomStartWhy: the dimmed START says why it cannot go (the status line).</summary>
        void SayWhyNoStart()
        {
            UiKit.Play("ui_click", -6.0);
            Notice("NOT YET", StatusNow().Text);
        }

        /// <summary>START (dimmed: why not); while a player is in another app it asks first (not in Godot: gap_away.txt).</summary>
        void OnStart()
        {
            List<string> away = rStart.Disabled ? new List<string>() : AwayNow();
            if (away.Count > 0)
                Ask(RoomTexts.StartAwayTitle(away), RoomTexts.StartAwayText(away), RoomTexts.START_ANYWAY, StartNow);
            else
                StartNow();
        }

        /// <summary>START goes (dimmed: why not); a PAID room sends its seated players and sides to the server first.</summary>
        void StartNow()
        {
            if (rStart == null)
                return;                         // (the room went while the question was open)
            if (rStart.Disabled)
            {
                SayWhyNoStart();
                return;
            }
            Flow.Start(starting =>
            {
                rStarting = starting;
                if (rStart == null)
                    return;                     // (the page went while the server answered: the next room page follows rStarting)
                if (starting)
                {
                    DimStart(true);
                    UiKit.SetCaption(rStart, "STARTING");
                    rStatus.text = "STARTING...";
                }
                else
                {
                    DimStart(false);
                    UiKit.SetCaption(rStart, "START");
                }
            });
        }

        /// <summary>
        /// RoomTickets.Ended for a room's match ("room", "paid"; RoomsHost hears it for the lobby's screen, shown or not): a START
        /// that did not go after all is given back (room_page.gd follow_status: "a start that did not go: START again", once
        /// status() says it can start) and the page follows the room again. The notice itself is said over the lobby
        /// (LobbyOnline.OnRoomFailed).
        /// </summary>
        public void TicketEnded(string kind)
        {
            if (!string.Equals(kind, "room", StringComparison.Ordinal) && !string.Equals(kind, "paid", StringComparison.Ordinal))
                return;
            rStarting = false;
            RefreshRoomPage();
        }

        /// <summary>The host's START went and its match is not seated yet (tests).</summary>
        public bool StartGoing => rStarting;

        /// <summary>A tap on an empty place: CHANGE PLACE?; a place taken meanwhile says so, a START that went meanwhile too (the
        /// match keeps the places START had: Cloud.RoomTake).</summary>
        void AskPlace(int team, int slot)
        {
            long per = NetGroup.Places(link.GroupSize(), true);
            Ask("CHANGE PLACE?", RoomTexts.PlaceText(team, slot, per), "CONFIRM", () =>
            {
                if (!link.RoomTake(team, slot))
                    Note(link.Starting() ? TeamSearch.STARTING_TEXT : RoomTexts.PLACE_TAKEN);
            });
        }

        /// <summary>
        /// room_page.gd card, a tap on another player's seat (your own: nothing): their banner (RoomPlayerCard), PROFILE, ADD FRIEND
        /// (or that a request went: REQUEST SENT only once it did, TRY AGAIN when it could not go), MUTE / UNMUTE (NetVoice's own
        /// mute of this session, the one of a match) and, for the host, KICK (asked first). PROFILE and ADD FRIEND are the
        /// lobby's social screens' (RoomsEnv.Social: none without a lobby). Under them, only in Unity: REPORT, and CANCEL. An id
        /// that is no player's account: the host's KICK question at once.
        /// </summary>
        public void SeatTapped(string id)
        {
            if (id == link.MyId)
                return;
            bool host = link.RoomCode != "";
            if (!ReportHooks.CanReport(id))
            {
                if (host)
                    AskKick(id);
                return;
            }
            GDict m = MemberOf(id);
            string who = m != null ? GV.Str(m.Get("name", "")) : "";
            UiBox v = OpenPopup(m != null ? "PLAYER" : ReportRules.A_PLAYER, CARD_W, null);
            popup.name = "PlayerMenu";
            if (m != null)
            {
                GDict info = PlayerBanner.FromMember(m);
                info["style"] = "strip";
                PlayerBanner ban = PlayerBanner.Make(info, CARD_W - 52f, 72f);
                ban.name = "RoomPlayerCard";
                v.AddChild(ban);
            }
            UiBox row = HBox(10);
            v.AddChild(row);
            SocialLobby social = env.Social?.Invoke();
            if (social != null)
            {
                row.AddChild(CardButton("CardProfile", "PROFILE", "dark", 150f, () =>
                {
                    ClosePopup();
                    social.Profile.OpenPlayer(id, "room");
                }));
                if (!social.Game.IsFriend(id))
                    row.AddChild(CardAddFriend(social, id));
            }
            UiButton mute = null;
            mute = CardButton("CardMute", VoiceButtons.Voice.IsMuted(id) ? "UNMUTE" : "MUTE", "dark", 140f, () =>
            {
                VoiceButtons.Voice.SetMuted(id, !VoiceButtons.Voice.IsMuted(id));
                UiKit.SetCaption(mute, VoiceButtons.Voice.IsMuted(id) ? "UNMUTE" : "MUTE");
                RefreshRoomPage();              // (their seat's muted speaker, under the card)
            });
            mute.Disabled = social != null && social.Game.IsBlocked(id);        // (always muted: the voice's own list has its switch off too)
            row.AddChild(mute);
            if (host)
                row.AddChild(CardButton("SeatKick", "KICK", "danger", 130f, () => AskKick(id)));
            UiBox foot = HBox(10);
            v.AddChild(foot);
            foot.AddChild(CardButton("SeatReport", ReportRules.REPORT, "dark", 150f, () =>
            {
                ClosePopup();
                ReportHooks.Open(new ReportTarget { Id = id, Name = who, Ctx = ReportRules.CTX_ROOM, CtxId = ReportRoomId() }, this);
            }));
            foot.AddChild(Gap());
            foot.AddChild(CardButton("ConfirmCancel", "CANCEL", "light", 160f, Back));
        }

        /// <summary>The card's width: room_page.gd's 700, which its row of four buttons stretches to 702.</summary>
        const float CARD_W = 702f;

        static UiButton CardButton(string nodeName, string word, string style, float w, Action tap)
        {
            UiButton b = UiKit.Button(word, 18, style, new Vector2(w, UiKit.TOUCH_MIN));
            b.name = nodeName;
            b.Pressed += tap;
            return b;
        }

        /// <summary>The card's ADD FRIEND. A player the FRIENDS search found by the start of an ID only is asked about first (IS IT
        /// YOUR FRIEND?, in the page's place): either answer leads back to the room's page.</summary>
        UiButton CardAddFriend(SocialLobby social, string id)
        {
            bool asked = social.Link.FriendAsked(id);
            UiButton add = null;
            add = CardButton("CardAddFriend", asked ? "REQUEST SENT" : "ADD FRIEND", asked ? "dark" : "light", 200f, () =>
            {
                if (!social.Friends.AddFriend(id, () => OpenPage("room")))
                    return;                     // (asked first: nothing went yet)
                bool sent = social.Link.FriendAsked(id);
                add.Disabled = sent;
                UiKit.SetCaption(add, sent ? "REQUEST SENT" : "TRY AGAIN");
            });
            add.Disabled = asked;
            return add;
        }

        /// <summary>The room's player `id` as the group says them (null: not in it).</summary>
        GDict MemberOf(string id)
        {
            foreach (GDict m in link.Members())
                if (GV.Str(m.Get("id", "")) == id)
                    return m;
            return null;
        }

        /// <summary>The room's id for a report: its paid challenge's tid (the challenge this phone is in, else the card it can
        /// pay), else "" (a free room: the server takes the day).</summary>
        string ReportRoomId()
        {
            GDict p = server.RoomPaid();
            string tid = p != null ? GV.Str(p.Get("tid", "")) : "";
            if (tid == "" && PaidStateNow().Get("card") is GDict card)
                tid = GV.Str(card.Get("tid", ""));
            return ReportRules.CtxIdOf(tid);
        }

        /// <summary>The host's KICK, asked first: the room lets a kicked player in no more (PutOut).</summary>
        void AskKick(string id) =>
            Ask("KICK PLAYER?", RoomTexts.KickText(NameOf(id), !server.RoomPaid().IsEmpty()), "KICK", () => PutOut(id), true);
    }
}
