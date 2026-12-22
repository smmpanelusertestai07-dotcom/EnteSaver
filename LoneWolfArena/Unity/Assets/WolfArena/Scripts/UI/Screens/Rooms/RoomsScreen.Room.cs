// The room's own page (the "room" page while this phone hosts a room or sits in one), ported from scripts/room_page.gd: the room's
// name as the title and X (asked first: CLOSE THIS ROOM? / LEAVE THIS ROOM?); the INFO column (ID with COPY, the arena, the MODE
// line with its padlock, PUBLIC / PRIVATE, the rule table); the PLAYERS panel (n / max, ONE status line from RoomTexts.Status:
// the rule that also enables START, the join state, the seats of the SlotPanel); a PAID room's ENTRY chip (PRIZE UP TO and ENTRY,
// PAID or TAP TO PAY) and the host's INVITE ALL ONLINE; START of the host (dimmed with the status line when it cannot go; a tap
// on it says why) or the status in START's place for a player. A tap on another player's seat opens their card (PlayerMenu, room_page.gd
// card): their banner, PROFILE, ADD FRIEND, MUTE and the host's KICK; new in Unity (REPORT A PLAYER, no Godot source: OWNER CHANGE 15
// Dec) REPORT under them. A join that ended has its own "room" page (lobby_friends.gd _build_room_tab: BuildJoinEnded).
// Node names: RoomHead, RoomId, RoomCopyId, RoomArena, RoomMode, RoomClass, RoomRuleTable, RoomPlayers, RoomCount, RoomStatus, RoomNote,
// SlotPanel (its own names), RoomPaid, RoomInviteAll, RoomFeeWhen, RoomStart (RoomStartWhy), RoomWait; PlayerMenu (RoomPlayerCard,
// CardProfile, CardAddFriend, CardMute, SeatKick, SeatReport, ConfirmCancel); a join that ended: JoinState, JoinBack, JoinRetry.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        // The parts of the room's page now on screen (null: not built; a host's page has no rWait, a player's no rStart or
        // rFeeWhen). ForgetRoomPage lets them go whenever a page is shown, so a refresh never reaches a page built before.
        Label rCount, rStatus, rNote, rWait, rFeeWhen;
        UiButton rStart, rInviteAll, rPaid;
        SlotPanel rSeats;
        Label rPaidPrize, rPaidEntry, rPaidState;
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
            rCount = rStatus = rNote = rWait = rFeeWhen = null;
            rStart = rInviteAll = rPaid = null;
            rSeats = null;
            rPaidPrize = rPaidEntry = rPaidState = null;
            rSig = "";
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
            };
            foreach (GDict m in members)
            {
                long t = Math.Max(0, Math.Min(GV.Int(m.Get("team", 0L)), 1));
                if (t == 0) f.Blue++;
                else f.Orange++;
            }
            return RoomTexts.Status(f);
        }

        /// <summary>
        /// lobby_friends.gd _build_room_tab, a join that ended (Cloud.join_state wrong, full, none, closed, version) on the "room"
        /// page: YOUR ROOM with its "?", the line why (JoinState: WRONG PASSWORD FOR ROOM n, ROOM n IS FULL, ...), BACK TO THE ROOMS
        /// (JoinBack: the join let go, the list) and, after a wrong password, TRY ANOTHER PASSWORD (JoinRetry: the join let go,
        /// ROOM PASSWORD again for the same room and host: Cloud.join_card). Not as Godot: on the way into a room (asking) the
        /// room's page is built (Show), not this page with JOINING ROOM n... and CANCEL.
        /// </summary>
        void BuildJoinEnded()
        {
            joinEnded = true;
            string join = link.JoinState ?? "";
            string code = link.JoiningCode();
            var col = VBox(10);
            UiKit.FullRect(col);
            body.Add(col);
            UiBox head = UiKit.Section("YOUR ROOM", 21);
            head.AddChild(UiKit.HelpButton(RoomTexts.CREATE_HELP));
            col.AddChild(head);
            Label st = UiKit.Label(RoomTexts.JoinStateText(join, code, false, false), 24, UiKit.TEXT, "heavy");
            st.name = "JoinState";
            col.AddChild(st);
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
                UiButton again = UiKit.Button("TRY ANOTHER PASSWORD", 19, "primary", new Vector2(300f, 56f));
                again.name = "JoinRetry";
                GDict card = link.JoinCard();       // (the same host again: the room picked from the list)
                again.Pressed += () =>
                {
                    link.LeaveJoin();
                    AskPin(code, "", false, card, new GDict());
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
            var root = new VisualElement { name = "RoomPageRoot" };
            UiKit.FullRect(root);
            body.Add(root);
            // INFO column (left)
            var info = VBox(8);
            info.name = "RoomInfo";
            UiKit.Anchor(info, 0f, 0f, 0.35f, 0f, 0f, 0f, -10f, 0f);
            info.style.bottom = 70f;
            string code = host ? link.RoomCode : link.JoiningCode();
            var idRow = HBox(10);
            Label idl = UiKit.Label("ID " + code, 24, UiKit.TEXT, "heavy");
            idl.name = "RoomId";
            idRow.AddChild(idl);
            var copy = UiKit.Button("COPY", 16, "dark", new Vector2(100f, 44f));
            copy.name = "RoomCopyId";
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
                var share = UiKit.Button(RoomTexts.SHARE, 16, "dark", new Vector2(100f, 44f));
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
            info.AddChild(idRow);
            Label arena = UiKit.Label(RoomTexts.MAP_NAME, 20, UiKit.TEXT, "heavy");
            arena.name = "RoomArena";
            info.AddChild(arena);
            Label mode = UiKit.Label(RoomTexts.ModeLine(rules, size) + (link.RoomLocked() || (host && link.RoomPin != "") ? "  ·  PASSWORD" : ""), 17, UiKit.ACCENT, "heavy");
            mode.name = "RoomMode";
            info.AddChild(mode);
            Label cls = UiKit.Label(RoomTexts.ClassLine(link.RoomListed(), host, link.RoomPin), 16, UiKit.TEXT, "bold");
            cls.name = "RoomClass";
            info.AddChild(cls);
            var table = new UiGrid { name = "RoomRuleTable", Columns = 2 };
            foreach (RoomRules.TableRow row in RoomRules.Table(rules, size > 1))
            {
                Label k = UiKit.Label(row.Label, 14, UiKit.TEXT_DIM, "heavy");
                k.name = "RuleKey_" + row.Key;
                UiLayout.SetCustomMinimumSize(k, new Vector2(190f, 28f));
                Label val = UiKit.Label(row.Value, 15, row.Differs ? UiKit.ACCENT : UiKit.TEXT, "heavy");
                val.name = "RuleValue_" + row.Key;
                table.Add(k);
                table.Add(val);
            }
            info.AddChild(table);
            root.Add(info);
            // PLAYERS panel (right)
            var players = VBox(8);
            players.name = "RoomPlayers";
            UiKit.Anchor(players, 0.35f, 0f, 1f, 0f, 0f, 0f, 0f, 0f);
            players.style.bottom = 70f;
            var head = HBox(14);
            rCount = UiKit.Label("", 22, UiKit.TEXT, "number");
            rCount.name = "RoomCount";
            head.AddChild(rCount);
            rStatus = UiKit.Label("", 17, UiKit.TEXT_DIM, "bold");
            rStatus.name = "RoomStatus";
            head.AddChild(rStatus);
            players.AddChild(head);
            rNote = UiKit.Label("", 15, UiKit.ACCENT, "semi");
            rNote.name = "RoomNote";
            rNote.style.whiteSpace = WhiteSpace.Normal;
            players.AddChild(rNote);
            rSeats = new SlotPanel { Seats = true };
            rSeats.TakeEmpty = true;
            rSeats.SlotTapped += AskPlace;
            rSeats.PlayerTapped += SeatTapped;
            players.AddChild(rSeats);
            root.Add(players);
            // the action row
            var actions = HBox(12);
            UiKit.Anchor(actions, 0f, 1f, 1f, 1f, 0f, -70f, 0f, 0f);
            actions.Alignment = UiBox.AlignmentMode.End;
            actions.name = "RoomActions";
            // a PAID room: the ENTRY chip (PRIZE UP TO, ENTRY, PAID / TAP TO PAY)
            rPaid = new UiButton { name = "RoomPaid" };
            rPaid.focusable = false;
            rPaid.CustomMinimumSize = new Vector2(300f, 60f);
            StyleBox chip = UiKit.Chamfer(new Color(0.06f, 0.045f, 0.02f, 0.9f), 10, 1, UiColor.WithAlpha(UiKit.ACCENT, 0.85f), 0f, new[] { "br" });
            foreach (string s in UiButton.STYLE_NAMES)
                if (s != "focus")
                    rPaid.AddThemeStyleboxOverride(s, chip);
            var chipBox = VBox(0);
            chipBox.pickingMode = PickingMode.Ignore;
            UiKit.FullRect(chipBox);
            chipBox.style.paddingLeft = 14f;
            rPaidPrize = UiKit.Label("", 19, PaidArt.GEM_BLUE, "heavy");
            rPaidEntry = UiKit.Label("", 16, UiKit.TEXT, "bold");
            rPaidState = UiKit.Label("", 15, UiKit.TEXT, "heavy");
            chipBox.AddChild(rPaidPrize);
            var line2 = HBox(10);
            line2.AddChild(rPaidEntry);
            line2.AddChild(rPaidState);
            chipBox.AddChild(line2);
            rPaid.Add(chipBox);
            rPaid.Pressed += OnPaidChip;
            actions.AddChild(rPaid);
            if (host)
            {
                rInviteAll = UiKit.Button("INVITE ALL ONLINE", 16, "dark", new Vector2(250f, UiKit.TOUCH_MIN));
                rInviteAll.name = "RoomInviteAll";
                rInviteAll.Pressed += OnInviteAll;
                actions.AddChild(rInviteAll);
                rFeeWhen = Wrapped(RoomTexts.HOST_FEE_LINE, 14, UiKit.ACCENT, "bold", 340f, "RoomFeeWhen");
                actions.AddChild(rFeeWhen);
                rStart = UiKit.Button("START", 34, "primary", new Vector2(300f, 78f));
                rStart.name = "RoomStart";
                rStart.Pressed += OnStart;
                actions.AddChild(rStart);
            }
            else
            {
                rWait = Wrapped("", 18, UiKit.ACCENT, "heavy", 300f, "RoomWait");
                actions.AddChild(rWait);
            }
            root.Add(actions);
            rBuiltAs = host ? "host" : "player";
            rDrawn = RoomDrawnNow();
            RefreshRoomPage();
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
                if (link.JoinState != "" && link.JoinState != "asking" && link.JoinState != "in")
                {
                    // (_on_room_changed: open("room"): the join that ended has its page, why with BACK TO THE ROOMS and TRY
                    //  ANOTHER PASSWORD; under a popup the page waits, and the next refresh after it closed builds it)
                    if (popup == null)
                        Open("room");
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
                });
            }
            string sig = SeatsDrawnNow(size, entries);
            if (sig != rSig)
            {
                rSig = sig;
                rSeats.HostWord = "HOST";
                rSeats.ShowSlots((int)per, entries);
            }
            GDict ps = PaidStateNow();
            bool paid = !ps.IsEmpty();
            rPaid.style.display = paid ? DisplayStyle.Flex : DisplayStyle.None;
            if (paid)
            {
                long fee = GV.Int(ps["fee"]);
                Put(rPaidPrize, RoomTexts.ChipPrize(fee, GV.Int(ps["size"])));
                Put(rPaidEntry, RoomTexts.ChipEntry(fee));
                bool isPaid = GV.Truthy(ps["paid"]);
                Put(rPaidState, isPaid ? "PAID" : "TAP TO PAY");
                rPaidState.style.color = isPaid ? new Color(0.6f, 0.9f, 0.55f) : UiColor.Lightened(UiKit.BAD, 0.2f);
            }
            if (rStart != null)
            {
                // (a host's page: INVITE ALL ONLINE, the fee line and START)
                GDict p = server.RoomPaid();
                bool done = p != null && GV.Truthy(p.Get("invited", false));
                rInviteAll.style.display = paid && link.RoomPublic ? DisplayStyle.Flex : DisplayStyle.None;
                rInviteAll.Disabled = done;
                UiKit.SetCaption(rInviteAll, done ? "INVITED" : "INVITE ALL ONLINE");
                rFeeWhen.style.display = paid && GV.Truthy(ps["host"]) ? DisplayStyle.Flex : DisplayStyle.None;
                rStart.Disabled = !st.Ok || rStarting;
                if (!rStarting)
                    UiKit.SetCaption(rStart, "START");
            }
            if (rWait != null)
                rWait.text = st.Text;           // (a player's page: the status in START's place)
        }

        /// <summary>What the seats are drawn from: who sits where, and all a seat shows of its player (the name, the host's mark, the
        /// own row, the picture, banner and level, muted here or not): one that comes or changes later draws the seats again.</summary>
        static string SeatsDrawnNow(long size, List<GDict> entries)
        {
            var sb = new System.Text.StringBuilder().Append(GV.Str(size));
            foreach (GDict e in entries)
            {
                sb.Append('|').Append(GV.Str(e["id"])).Append(':').Append(GV.Str(e["team"])).Append(':').Append(GV.Str(e["slot"]))
                    .Append(GV.Truthy(e["host"]) ? ":host" : "").Append(GV.Truthy(e["me"]) ? ":me" : "")
                    .Append(VoiceButtons.Voice.IsMuted(GV.Str(e["id"])) ? ":muted" : "").Append(':').Append(GV.Str(e["name"]));
                if (e["lk"] is List<object> look)
                    foreach (object part in look)
                        sb.Append(':').Append(GV.Str(part));
            }
            return sb.ToString();
        }

        // ---------------------------------------------------------------- the actions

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

        void OnInviteAll()
        {
            rInviteAll.Disabled = true;
            UiKit.SetCaption(rInviteAll, "INVITING...");
            server.InviteAll(r =>
            {
                if (rInviteAll == null || page != "room")
                    return;
                if (r.Ok || r.Err == "invited")
                {
                    UiKit.SetCaption(rInviteAll, "INVITED");
                    Note(r.Ok ? "EVERY PLAYER ONLINE GETS YOUR INVITE" : ServerApi.ErrText(r.Err));
                    return;
                }
                rInviteAll.Disabled = false;
                UiKit.SetCaption(rInviteAll, "INVITE ALL ONLINE");
                if (r.Err == "maintenance" || r.Err == "off")
                    Notice(ServerApi.CLOSED_TEXT, server.RefusedWhy(r.Err, "paid"));      // (and why: the server's text)
                else
                    Note(ServerApi.ErrText(r.Err));
            });
        }

        /// <summary>START: dimmed it says why (the status line) on a tap; a PAID room sends its seated players and sides to the server first.</summary>
        void OnStart()
        {
            if (rStart.Disabled)
            {
                UiKit.Play("ui_click", -6.0);
                Notice("NOT YET", StatusNow().Text);
                return;
            }
            Flow.Start(starting =>
            {
                rStarting = starting;
                if (rStart == null)
                    return;                     // (the page went while the server answered: the next room page follows rStarting)
                if (starting)
                {
                    rStart.Disabled = true;
                    UiKit.SetCaption(rStart, "STARTING");
                    rStatus.text = "STARTING...";
                }
                else
                {
                    rStart.Disabled = false;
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

        /// <summary>The host's KICK, asked first: the room lets a kicked player in no more (Cloud.KickFromGroup).</summary>
        void AskKick(string id)
        {
            string who = GV.Str((MemberOf(id) ?? new GDict()).Get("name", "PLAYER"));
            Ask("KICK PLAYER?", GStr.Format("Put %s out of the room? They cannot come back into it.", who), "KICK", () => link.KickFromGroup(id), true);
        }
    }
}
