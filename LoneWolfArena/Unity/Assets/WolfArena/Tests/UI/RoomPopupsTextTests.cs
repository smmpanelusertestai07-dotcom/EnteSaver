// room-pages lane, tests only: Assets/WolfArena/Tests/UI/RoomPopupsTextTests.cs (EditMode, WolfArena.UI.Tests).
// Every state of a CUSTOM ROOM's page and every popup over it, for the host and for a player, read as PageTextTests reads the
// other pages (PageTexts): no text lies on another or is cut, and no button outside a scrolled list leaves the screen. With the
// widest names there are, eight places, the longest rules and a full chat box, on the smallest screen the UI tests use, a wide
// one with and without a camera cutout on either side, and a tablet's. Over the game's own Cloud on phones joined through a
// relay in memory (RoomPhones): nothing here talks to a network.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Net.Protocol;
using WolfArena.Net.Protocol.Tests.Social;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public sealed class RoomPopupsTextTests
    {
        static readonly string WIDE = new string('W', GameState.NAME_MAX);
        RoomPhones room;
        readonly List<string> faults = new List<string>();
        int pages;

        [SetUp]
        public void SetUp()
        {
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
            VoiceButtons.Voice = null;
            room = new RoomPhones();
            faults.Clear();
            pages = 0;
        }

        [TearDown]
        public void TearDown()
        {
            UiKit.MarginsForTest = new Vector2(-1f, -1f);
            room.Dispose();
            ReportHooks.ResetForTests();
            NetVoice.ResetForTests();
        }

        static readonly object[] SCREENS =
        {
            new object[] { 1280, 720, 0f, 0f }, new object[] { 1600, 720, 0f, 0f }, new object[] { 1600, 720, 58f, 0f },
            new object[] { 1600, 720, 0f, 58f }, new object[] { 1280, 960, 0f, 0f },
        };

        void Read(PhoneLobby l, string page)
        {
            ScreenTree.LayOut(l.Dialogs.Root);
            ScreenTree.LayOut(l.Dialogs.Root);
            // (the lobby's own notice waits above the screen until it slides in; PageTextTests reads it with the lobby)
            l.Dialogs.Root.Query<UiButton>("LobbyToast").ForEach(toast =>
            {
                if (toast.worldBound.yMax <= 0f) toast.visible = false;
            });
            pages++;
            var read = new PageTexts(l.Dialogs.Root);
            Assert.That(read.All.Count, Is.GreaterThan(0), page + ": its texts were read");
            foreach (string f in read.Faults())
                faults.Add(page + ": " + f);
            Rect all = new Rect(0f, 0f, l.Dialogs.Root.worldBound.width, l.Dialogs.Root.worldBound.height);
            l.Dialogs.Root.Query<UiButton>().ForEach(b =>
            {
                if (b.resolvedStyle.display == DisplayStyle.None || b.resolvedStyle.visibility == Visibility.Hidden || b.panel == null) return;
                Rect r = b.worldBound;
                if (r.width > 0f && (r.xMin < -1f || r.yMin < -1f || r.xMax > all.width + 1f || r.yMax > all.height + 1f) && b.GetFirstAncestorOfType<UiScroll>() == null)
                    faults.Add(page + ": the button " + b.name + " " + r + " leaves the screen");
            });
        }

        /// A PAID room's page and what opens over it: eight places, the widest names, the highest fee; its host with players who paid
        /// and are not in the room, and a player who has not paid yet and one who has.
        [TestCaseSource(nameof(SCREENS))]
        public void EveryPopupOfAPaidRoomIsReadable(int w, int h, float left, float right)
        {
            foreach (MemRelay.Phone p in new[] { room.A, room.B })
            {
                p.Game.Profile["name"] = WIDE;
                RoomPhones.Look(p, "default", "default", 99);
            }
            room.OpenRoom(4, true);
            UiKit.MarginsForTest = new Vector2(left, right);
            var paid = new GDict { ["tid"] = "t1", ["role"] = "host", ["fee"] = 500L, ["size"] = 4L, ["code"] = room.Code, ["host"] = room.A.Id, ["public"] = true };
            room.Server.RoomPaidNow = paid;
            room.Server.PageNow = new GDict { ["deadline"] = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1199000L };     // (CLOSES IN 19:58)
            room.Server.RollNow = new List<GDict>();
            for (int i = 0; i < 7; i++)
                room.Server.RollNow.Add(new GDict { ["id"] = new string("0123456"[i], 32), ["name"] = WIDE });
            PhoneLobby l = room.LobbyOf(room.A);
            room.Window(l.Dialogs.Root, w, h);
            Read(l, "host PAID ROOM");
            for (int i = 0; i < 16; i++)
                room.Run(0.4);
            Assert.That(l.Rooms.AbsentNow.Count, Is.EqualTo(7));
            Read(l, "host PAID ROOM, paid and not in it");
            l.Tap("RoomAbsent");
            Read(l, "host PAID, NOT IN THE ROOM YET");
            l.Tap("AbsentKick_6");
            Read(l, "host KICK PLAYER?");
            l.Tap("ConfirmCancel");
            l.Tap("RoomsClose");
            Read(l, "host CLOSE THIS ROOM?");
            l.Tap("ConfirmCancel");
            l.Tap("RoomPaid");
            Read(l, "host PAID CHALLENGE");

            room.Server.RoomPaidNow = new GDict();
            room.Server.Open = new List<object> { new GDict { ["tid"] = "t1", ["fee"] = 500L, ["size"] = 4L, ["code"] = room.Code, ["host"] = room.A.Id, ["paid"] = 1L, ["total"] = 8L } };
            PhoneLobby q = room.LobbyOf(room.B);
            room.Window(q.Dialogs.Root, w, h);
            Read(q, "player PAID ROOM, not paid");
            room.Server.RoomPaidNow = new GDict { ["tid"] = "t1", ["role"] = "player", ["fee"] = 500L, ["size"] = 4L, ["code"] = room.Code };
            room.Run(0.4);
            Read(q, "player PAID ROOM");
            q.Tap("RoomsClose");
            Read(q, "player LEAVE THIS ROOM?");
            q.Tap("ConfirmCancel");
            q.Rooms.Notice(RoomTexts.PAID_OVER_TITLE, RoomTexts.PAID_OVER_TEXT);
            Read(q, "player THE PAID MATCH IS OVER");
            q.Tap("NoticeOk");
            q.Rooms.WaitForHost();
            Read(q, "player WAITING FOR THE HOST");
            q.Tap("ConfirmCancel");
            Assert.That(faults, Is.Empty, w + "x" + h + " " + left + "/" + right + ": " + faults.Count + " faults on " + pages + " pages\n" + string.Join("\n", faults) + "\n");
        }

        /// PAID CUSTOM: its list (the widest names, the highest fee, a password, every place taken, rules of every length), VIEW DETAILS of a
        /// SQUAD room in each of its states with eight wide names and the longest rules, and why the list is empty or closed.
        [TestCaseSource(nameof(SCREENS))]
        public void PaidCustomIsReadable(int w, int h, float left, float right)
        {
            UiKit.MarginsForTest = new Vector2(left, right);
            FakeRoomsServer server = room.Server;
            long made = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string wide = new string('W', (int)RoomRules.NAME_MAX);
            GDict all = RoomRules.Classic(4);
            all["gun"] = "fixed";
            all["rounds"] = 7L;
            GDict Paid(string code, long size, long paid, string rules) => new GDict
            {
                ["tid"] = "t" + code, ["code"] = code, ["host"] = "h" + code, ["host_name"] = WIDE, ["name"] = wide, ["fee"] = ServerApi.FEE_MAX, ["size"] = size,
                ["paid"] = paid, ["total"] = 2 * size, ["pw"] = true, ["rules"] = rules, ["created"] = made,
            };
            string typed = GStr.Left(string.Concat(System.Linq.Enumerable.Repeat("no grenades and no walls please, ", 12)), (int)ServerApi.RULES_MAX);
            server.Open = new List<object> { Paid("111111", 4, 7, RoomRules.Text(all)), Paid("222222", 2, 4, typed), Paid("333333", 1, 1, "") };
            PhoneLobby l = room.LobbyOf(room.B);
            room.Window(l.Dialogs.Root, w, h);
            l.Rooms.Flow.RoomsPaid = true;
            l.Open("rooms");
            Read(l, "PAID CUSTOM");
            Assert.That(l.Rooms.ShownRows, Is.EqualTo(new[] { "111111", "333333", "222222" }), "(a full one last)");

            void Sheet(string state)
            {
                Assert.That(l.Rooms.DetailsState, Is.EqualTo(state));
                Read(l, "VIEW DETAILS " + state);
                Rect p = l.Find<VisualElement>("DetailsPanel").worldBound;
                if (p.yMin < 0f || p.yMax > h)
                    faults.Add("VIEW DETAILS " + state + ": the sheet " + p + " leaves the screen");
            }
            var names = new List<object>();
            for (int i = 0; i < 8; i++)
                names.Add(WIDE);
            foreach (string code in new[] { "111111", "222222" })
            {
                server.PageNow = null;
                server.CoinsNow = server.Total = 0;
                l.Tap("PaidDetails_" + code);
                l.Rooms.DetailsTick();
                Sheet(code == "111111" ? "open" : "full");
                server.PageNow = new GDict { ["state"] = "open", ["deadline"] = 0L, ["paid"] = 7L, ["names"] = names, ["host_in"] = true, ["pot"] = ServerApi.POT_MAX };
                server.CoinsNow = server.Total = ServerApi.FEE_MAX;
                foreach (string st in new[] { "open", "started", "done" })
                {
                    server.PageNow["state"] = st;
                    l.Rooms.Back();
                    l.Tap("PaidDetails_" + code);
                    l.Rooms.DetailsTick();
                    Sheet(st == "done" ? "closed" : st == "open" && code == "222222" ? "full" : st);
                }
                l.Rooms.Back();
            }
            l.Tap("PaidDetails_111111");
            server.Closed = GStr.Left(string.Concat(System.Linq.Enumerable.Repeat("Paid rooms rest while the server is looked after. ", 6)), 160);
            l.Rooms.DetailsTick();
            Sheet("shut");
            l.Rooms.Back();
            l.Rooms.Tick();
            Read(l, "PAID CUSTOM closed");
            Assert.That(l.Find<VisualElement>("PaidClosed"), Is.Not.Null);
            server.Closed = "";
            server.Open = new List<object>();
            l.Rooms.Tick();
            Read(l, "PAID CUSTOM empty");
            server.Reach = false;
            l.Rooms.Tick();
            Read(l, "PAID CUSTOM, no server");
            server.Reach = true;
            server.FullNow = ServerApi.SERVER_FULL_TEXT;
            l.Rooms.Tick();
            Read(l, "PAID CUSTOM, the server full");
            Assert.That(l.Find<VisualElement>("PaidEmpty"), Is.Not.Null);
            Assert.That(faults, Is.Empty, w + "x" + h + " " + left + "/" + right + ": " + faults.Count + " faults on " + pages + " pages\n" + string.Join("\n", faults) + "\n");
        }

        [TestCaseSource(nameof(SCREENS))]
        public void EveryPopupOfARoomIsReadable(int w, int h, float left, float right)
        {
            MemRelay.Phone c = room.Third();
            foreach (MemRelay.Phone p in new[] { room.A, room.B, c })
            {
                p.Game.Profile["name"] = WIDE;
                RoomPhones.Look(p, "default", "default", 99);
            }
            RoomPhones.Friends(room.A, c);
            RoomPhones.Friends(room.B, c);
            room.OpenRoom(4);
            UiKit.MarginsForTest = new Vector2(left, right);
            foreach (MemRelay.Phone p in new[] { room.A, room.B })
            {
                bool host = p == room.A;
                string who = host ? "host " : "player ";
                PhoneLobby l = room.LobbyOf(p, true);
                room.Window(l.Dialogs.Root, w, h);
                Read(l, who + "ROOM");
                string gid = GV.Str(room.A.C.Group.Get("gid", ""));
                for (int i = 0; i < 6; i++)
                    NetChat.GroupAdd(gid, 2000 + i + (host ? 0 : 100), false, WIDE, i % 2 == 0 ? "WWW WWWWWWW WWWWW WWWWWWW WWWWWW " + i : "OK " + i, i % 3 == 0 ? room.A.Id : c.Id);
                room.Run(0.5);
                Read(l, who + "ROOM with its chat");
                l.Tap("RoomRulesMore");
                // (they unfold over the chat box and cover all of it, as in the game: what is under them then is not read)
                ScreenTree.LayOut(l.Dialogs.Root);
                Rect chat = l.Find<VisualElement>("RoomChatBox").worldBound, over = l.Find<VisualElement>("RoomRulesAll").worldBound;
                Assert.That(over.xMin <= chat.xMin && over.yMin <= chat.yMin && over.xMax >= chat.xMax && over.yMax >= chat.yMax, Is.True,
                    who + "ROOM: the unfolded rules " + over + " cover the chat box " + chat);
                l.Find<VisualElement>("RoomChatBox").visible = false;
                Read(l, who + "ROOM, the rules unfolded");
                l.Find<VisualElement>("RoomChatBox").visible = true;
                l.Tap("RoomRulesMore");
                l.Tap("RoomInvite");
                Read(l, who + "INVITE");
                string inv = "RoomInvite_" + SocialTexts.FriendCode(c.Id);
                if (l.Find<UiButton>(inv) != null)
                {
                    l.Tap(inv);
                    Read(l, who + "INVITE, sent");
                }
                else faults.Add(who + "INVITE offers nobody");
                l.Tap("Close");
                l.Rooms.SeatTapped(host ? room.B.Id : room.A.Id);
                Read(l, who + "PLAYER");
                l.Tap("CardAddFriend");
                l.Tap("CardMute");
                Read(l, who + "PLAYER, asked and muted");
                if (host)
                {
                    l.Tap("SeatKick");
                    Read(l, who + "KICK PLAYER?");
                }
                l.Tap("ConfirmCancel");
                l.Tap("Slot_1_3");
                Read(l, who + "CHANGE PLACE?");
                l.Tap("ConfirmCancel");
                l.Tap("RoomsClose");
                Read(l, who + "LEAVE?");
                l.Tap("ConfirmCancel");
                if (host)
                {
                    l.Rooms.Notice("NOT YET", "THE SIDES ARE UNEVEN (4 VS 3): START WHEN READY");
                    Read(l, who + "NOT YET");
                    l.Tap("NoticeOk");
                }
                l.Tap("RoomSpeaker");
                Read(l, who + "SPEAKER");
                l.Rooms.Back();
                l.Tap("RoomMic");
                Read(l, who + "MIC");
                l.Rooms.Back();
                l.Rooms.AskLeaveGroup(true, () => { }, () => { });
                Read(l, who + "LEAVE YOUR GROUP?");
                l.Tap("ConfirmCancel");
            }
            Assert.That(faults, Is.Empty, w + "x" + h + " " + left + "/" + right + ": " + faults.Count + " faults on " + pages + " pages\n" + string.Join("\n", faults) + "\n");
        }
    }
}
