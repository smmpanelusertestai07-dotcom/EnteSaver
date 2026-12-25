// Assembly WolfArena.Server.Tests (engine-free, also under dotnet): the CUSTOM ROOM screens' words and money rules
// (Server/RoomTexts.cs, Server/RoomDraft.cs) held to the Godot game's scripts/room_list.gd, room_create.gd,
// room_details.gd, room_page.gd and lobby_friends.gd.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;
using WolfArena.Core.Rules;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public sealed class RoomTextsTests
    {
        static GDict Card(string code, long filled = 1, long total = 2, bool pw = false, bool playing = false, long sv = 3, long size = 1) => new GDict
        {
            ["code"] = code, ["name"] = "ROOM " + code, ["host"] = "HOST", ["id"] = "id" + code, ["size"] = size,
            ["filled"] = filled, ["total"] = total, ["pw"] = pw, ["playing"] = playing, ["sv"] = sv, ["rules"] = "FIRST TO 5",
        };

        [Test]
        public void Signs_Is_The_Rooms_Version() => Assert.That(RoomTexts.SIGNS, Is.EqualTo(3L));

        [Test]
        public void Size_Words_And_Tabs()
        {
            Assert.That(RoomTexts.SizeWord(1), Is.EqualTo("SOLO"));
            Assert.That(RoomTexts.SizeWord(2), Is.EqualTo("DUO"));
            Assert.That(RoomTexts.SizeWord(4), Is.EqualTo("SQUAD"));
            Assert.That(RoomTexts.SizeWord(3), Is.EqualTo(""));
            Assert.That(RoomTexts.SIZE_TABS.Count, Is.EqualTo(4));
            Assert.That(RoomTexts.SIZE_TABS[0].Value, Is.EqualTo("ALL TEAM SIZES"));
            Assert.That(RoomTexts.TabText("DUO", 3), Is.EqualTo("DUO  3"));
            Assert.That(RoomTexts.TabText("DUO", 0), Is.EqualTo("DUO"));
        }

        [Test]
        public void Count_Text_Open_Full_Playing()
        {
            Assert.That(RoomTexts.CountText(new List<GDict>()), Is.EqualTo(""));
            var all = new List<GDict> { Card("111111"), Card("222222", 2, 2), Card("333333", playing: true), Card("444444", sv: 1) };
            Assert.That(RoomTexts.CountText(all), Is.EqualTo("1 OPEN  ·  1 FULL  ·  1 PLAYING"));
            Assert.That(RoomTexts.CountText(new List<GDict> { Card("111111") }), Is.EqualTo("1 OPEN"));
        }

        [Test]
        public void Empty_Texts()
        {
            Assert.That(RoomTexts.EmptyText(false, false, false, 0, false, out string sub), Is.EqualTo("CONNECTING..."));
            Assert.That(sub, Is.EqualTo(""));
            Assert.That(RoomTexts.EmptyText(true, true, false, 0, false, out sub), Is.EqualTo("LOOKING FOR ROOMS..."));
            Assert.That(RoomTexts.EmptyText(true, false, false, 0, false, out sub), Is.EqualTo("NO OPEN ROOMS RIGHT NOW"));
            Assert.That(sub, Is.EqualTo("CREATE ONE: IT IS LISTED HERE FOR EVERY PLAYER ONLINE"));
            Assert.That(RoomTexts.EmptyText(true, false, true, 2, false, out sub), Is.EqualTo("NO DUO ROOMS RIGHT NOW"));
            Assert.That(sub, Is.EqualTo("SEE ALL ROOMS, OR CREATE YOURS"));
            Assert.That(RoomTexts.EmptyText(true, false, true, 4, true, out sub), Is.EqualTo("NO OPEN SQUAD ROOMS RIGHT NOW"));
        }

        /// <summary>Not as Godot (its list says CONNECTING... all the time): the list of a phone that is offline says what the
        /// phone waits for (Cloud.OfflineLine); a list that is heard never does.</summary>
        [Test]
        public void Empty_Text_Of_An_Offline_Phone_Is_Its_Offline_Line()
        {
            const string OFFLINE = "NO INTERNET: RETRYING... TRAINING STILL WORKS";
            Assert.That(RoomTexts.EmptyText(false, false, true, 2, true, out string sub, OFFLINE), Is.EqualTo(OFFLINE));
            Assert.That(sub, Is.EqualTo(""), "no CREATE ROOM under it");
            Assert.That(RoomTexts.EmptyText(true, true, false, 0, false, out sub, OFFLINE), Is.EqualTo("LOOKING FOR ROOMS..."), "online: never");
            Assert.That(RoomTexts.EmptyText(true, false, false, 0, false, out sub, OFFLINE), Is.EqualTo("NO OPEN ROOMS RIGHT NOW"));
            Assert.That(sub, Is.EqualTo("CREATE ONE: IT IS LISTED HERE FOR EVERY PLAYER ONLINE"));
        }

        [Test]
        public void Paid_Empty_Texts()
        {
            Assert.That(RoomTexts.PaidEmptyText(true, false, false, "", false, out string sub, out bool create), Is.EqualTo("NO PAID ROOMS RIGHT NOW"));
            Assert.That(sub, Is.EqualTo("CREATE ONE: EVERY PLAYER ONLINE SEES IT HERE"));
            Assert.That(create, Is.True);
            Assert.That(RoomTexts.PaidEmptyText(false, false, false, "", false, out sub, out create), Is.EqualTo("SERVER NOT REACHABLE"));
            Assert.That(sub, Is.EqualTo("PAID CUSTOM NEEDS THE GAME'S SERVER: FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB"));
            Assert.That(create, Is.False);
            Assert.That(RoomTexts.PaidEmptyText(true, false, false, "", true, out sub, out create), Is.EqualTo("NO PAID ROOMS RIGHT NOW"));
            Assert.That(sub, Is.EqualTo("SEE ALL TEAM SIZES, OR CREATE YOURS"));
            RoomTexts.PaidEmptyText(true, false, true, "FULL TEXT", false, out sub, out create);
            Assert.That(sub, Is.EqualTo("FULL TEXT"));
            Assert.That(create, Is.False);
            Assert.That(RoomTexts.PaidClosedSub("PAID ROOMS ARE OFF"), Is.EqualTo("FREE ROOMS STILL WORK ON THE CUSTOM ROOM TAB. YOUR COINS AND DIAMONDS ARE SAFE."));
            Assert.That(RoomTexts.PaidClosedSub("only free rooms work"), Is.EqualTo("YOUR COINS AND DIAMONDS ARE SAFE."));
        }

        /// <summary>W03 (hidden, not greyed): the paid rooms show only while the server's paid switch is on and this build may make
        /// the paid calls; the live server gets none while LiveWrites is off, a test server (the mock, DeadUrl) every one.</summary>
        [Test]
        public void The_Paid_Rooms_Show_Only_While_Paid_Is_On_And_Its_Calls_May_Leave_This_Build()
        {
            Assert.That(RoomTexts.PAID_PATH, Is.EqualTo("/v1/t/create"));
            Assert.That(ServerApi.CFG_BAD_PATHS, Does.Contain(RoomTexts.PAID_PATH), "the paid rooms' create call");
            Assert.That(ServerConfig.LiveWrites, Is.False, "dev builds: ServerConfig.LiveWrites stays false (PLAN 2.6)");
            Assert.That(RoomTexts.PaidCallsOn(ServerConfig.BaseUrl), Is.False, "no paid call leaves for the live server while LiveWrites is off");
            Assert.That(RoomTexts.PaidCallsOn(ServerConfig.DeadUrl), Is.True, "the Editor's and dotnet's dead port is a test server");
            Assert.That(RoomTexts.PaidCallsOn("http://127.0.0.1:47862"), Is.True, "the local mock");
            Assert.That(RoomTexts.PaidCallsOn(""), Is.False);
            Assert.That(RoomTexts.PaidShown(true, true), Is.True);
            Assert.That(RoomTexts.PaidShown(false, true), Is.False, "the server's paid switch off");
            Assert.That(RoomTexts.PaidShown(true, false), Is.False, "no paid call may leave this build");
            Assert.That(RoomTexts.PaidShown(false, false), Is.False);
        }

        /// <summary>The free list's guide names the PAID CUSTOM tab only while that tab is there.</summary>
        [Test]
        public void The_Free_Lists_Guide_Names_The_Paid_Tab_Only_While_It_Shows()
        {
            Assert.That(RoomTexts.FREE_HELP, Is.EqualTo("The free rooms open right now, live: a new room shows at once, a closed one goes. Tap one to join it (a password is asked only when it has a padlock), type a room ID, or tap ANY OPEN ROOM for one with a free place and no password. The tabs on the left show one team size. Rooms with an entry fee are on the PAID CUSTOM tab."));
            Assert.That(RoomTexts.FreeHelp(true), Is.EqualTo(RoomTexts.FREE_HELP));
            Assert.That(RoomTexts.FreeHelp(false), Is.EqualTo(RoomTexts.FREE_HELP_ROOMS));
            Assert.That(RoomTexts.FreeHelp(false), Does.Not.Contain("PAID").And.Not.Contain("fee"));
            Assert.That(RoomTexts.FREE_HELP, Does.StartWith(RoomTexts.FREE_HELP_ROOMS));
        }

        [Test]
        public void More_And_Clock_Lines()
        {
            Assert.That(RoomTexts.MoreText(1), Is.EqualTo("+ 1 MORE ROOM: PICK A TEAM SIZE OR OPEN ONLY TO NARROW THE LIST"));
            Assert.That(RoomTexts.MoreText(5), Does.StartWith("+ 5 MORE ROOMS:"));
            Assert.That(RoomTexts.ClockText(1), Does.StartWith("1 ROOM NOT SHOWN: ITS TIME"));
            Assert.That(RoomTexts.ClockText(2), Does.StartWith("2 ROOMS NOT SHOWN: THEIR TIME"));
        }

        [Test]
        public void Digits_Only()
        {
            Assert.That(RoomTexts.Digits("ROOM 123 456"), Is.EqualTo("123456"));
            Assert.That(RoomTexts.Digits("abc"), Is.EqualTo(""));
        }

        [Test]
        public void Tap_Decides_Like_Room_Tapped()
        {
            GDict ok = Card("123456");
            Assert.That(RoomTexts.Tap("123456", null, false, 1, 99999, false).Note, Is.EqualTo("ROOM 123456 JUST CLOSED"));
            Assert.That(RoomTexts.Tap("123456", Card("999999"), false, 1, 99999, false).Note, Is.EqualTo("ROOM 123456 JUST CLOSED"));
            Assert.That(RoomTexts.Tap("123456", ok, true, 2, 99999, false).Note, Is.EqualTo("MORE THAN ONE ROOM SAYS ID 123456: TAP THE ONE YOU MEAN IN THE LIST"));
            Assert.That(RoomTexts.Tap("123456", ok, false, 1, 349, false).Note, Is.EqualTo("THE LIST JUST MOVED: TAP THE ROOM AGAIN"));
            Assert.That(RoomTexts.Tap("123456", ok, false, 1, 350, false).Kind, Is.EqualTo(RoomTapKind.Join));
            Assert.That(RoomTexts.Tap("123456", ok, false, 1, 0, true).Kind, Is.EqualTo(RoomTapKind.Join), "the sheet's JOIN: no row moved under that finger");
            Assert.That(RoomTexts.Tap("123456", ok, true, 1, 0, false).Kind, Is.EqualTo(RoomTapKind.Join), "a typed ID aims at no row");
            Assert.That(RoomTexts.Tap("123456", Card("123456", 2, 2), false, 1, 999, false).Note, Is.EqualTo("ROOM 123456 IS FULL"));
            Assert.That(RoomTexts.Tap("123456", Card("123456", playing: true), false, 1, 999, false).Note, Is.EqualTo("ROOM 123456 IS PLAYING A MATCH: JOIN IT WHEN THE MATCH ENDS"));
            Assert.That(RoomTexts.Tap("123456", Card("123456", sv: 1), false, 1, 999, false).Note, Is.EqualTo("ROOM 123456: ITS HOST MUST UPDATE THE GAME FIRST (AN OLDER VERSION)"));
            Assert.That(RoomTexts.Tap("123456", Card("123456", pw: true), false, 1, 999, false).Kind, Is.EqualTo(RoomTapKind.AskPin));
        }

        [Test]
        public void Join_By_Id()
        {
            Assert.That(RoomTexts.JoinById("12345", Card("12345")).Note, Is.EqualTo("ENTER THE 6-DIGIT ROOM ID"));
            Assert.That(RoomTexts.JoinById("", null).Note, Is.EqualTo("ENTER THE 6-DIGIT ROOM ID"));
            Assert.That(RoomTexts.JoinById("123456", Card("123456")).Kind, Is.EqualTo(RoomTapKind.Join));
            Assert.That(RoomTexts.JoinById("123456", Card("123456", 2, 2)).Note, Is.EqualTo("ROOM 123456 IS FULL"), "a typed ID of a full room is refused as a tap would");
            Assert.That(RoomTexts.JoinById("123456", Card("123456", pw: true)).Kind, Is.EqualTo(RoomTapKind.AskPin));
            Assert.That(RoomTexts.JoinById("123456", Card("123456", sv: 2)).Note, Does.Contain("MUST UPDATE"), "sv 2 is an older version");
            RoomTap t = RoomTexts.JoinById("123456", new GDict());
            Assert.That(t.Kind, Is.EqualTo(RoomTapKind.Join), "an ID that is not listed is joined at once: the room itself says whether it has a password");
        }

        [Test]
        public void Pin_Question()
        {
            Assert.That(RoomTexts.PinOk("123", false), Is.False);
            Assert.That(RoomTexts.PinOk("1234", false), Is.True);
            Assert.That(RoomTexts.PinOk("", false), Is.False);
            Assert.That(RoomTexts.PinOk("", true), Is.True);
            Assert.That(RoomTexts.PinHead("MY ROOM", "123456"), Is.EqualTo("MY ROOM  ·  ID 123456"));
            Assert.That(RoomTexts.PinHead("", "123456"), Is.EqualTo("ROOM ID 123456"));
        }

        static GDict Paid(long fee, long paid = 1, long total = 2, bool pw = false) => new GDict
        {
            ["tid"] = "t1", ["code"] = "123456", ["name"] = "BIG", ["host"] = "hid", ["host_name"] = "HOST", ["size"] = 1L,
            ["fee"] = fee, ["paid"] = paid, ["total"] = total, ["pw"] = pw, ["rules"] = "", ["created"] = 1000L,
        };

        /// <summary>JOIN on a paid room: closed, full, its host not there, too few coins, a host to update, a password, then the join.
        /// Without the host's room card nothing is asked or paid (not as Godot: Tools/ported_from/gap_money.txt), except
        /// for a fee that is paid already.</summary>
        [Test]
        public void Join_Paid_Order_Of_Answers()
        {
            GDict host = Card("123456");
            Assert.That(RoomTexts.JoinPaid(Paid(10), "OFF", false, false, null).Kind, Is.EqualTo(RoomTapKind.Closed));
            Assert.That(RoomTexts.JoinPaid(Paid(10, 2), "", false, false, null).Note, Is.EqualTo("ROOM 123456 IS FULL"));
            RoomTap gone = RoomTexts.JoinPaid(Paid(20), "", false, false, null);
            Assert.That(gone.Kind, Is.EqualTo(RoomTapKind.NoHost));
            Assert.That(gone.Note, Is.EqualTo("THE HOST MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME, THEN TAP JOIN AGAIN."));
            Assert.That(RoomTexts.JoinPaid(Paid(20), "", true, false, null).Kind, Is.EqualTo(RoomTapKind.NoHost), "said before the coins: none are bought for it");
            Assert.That(RoomTexts.JoinPaid(Paid(20, pw: true), "", false, false, null).Kind, Is.EqualTo(RoomTapKind.NoHost), "and before its password");
            RoomTap nc = RoomTexts.JoinPaid(Paid(20), "", true, false, host);
            Assert.That(nc.Kind, Is.EqualTo(RoomTapKind.NotEnough));
            Assert.That(nc.Need, Is.EqualTo(20L));
            Assert.That(RoomTexts.JoinPaid(Paid(20), "", true, true, null).Kind, Is.EqualTo(RoomTapKind.Join), "the fee of this room is paid already");
            Assert.That(RoomTexts.JoinPaid(Paid(20), "", false, false, Card("123456", sv: 1)).Note,
                Is.EqualTo("ROOM 123456: ITS HOST MUST UPDATE THE GAME FIRST (AN OLDER VERSION)"));
            Assert.That(RoomTexts.JoinPaid(Paid(20, pw: true), "", false, false, host).Kind, Is.EqualTo(RoomTapKind.AskPin));
            Assert.That(RoomTexts.JoinPaid(Paid(20), "", false, false, Card("123456", pw: true)).Kind, Is.EqualTo(RoomTapKind.AskPin));
            Assert.That(RoomTexts.JoinPaid(Paid(20), "", false, false, Card("654321", pw: true)).Kind, Is.EqualTo(RoomTapKind.NoHost), "another room's card is not this room's");
            Assert.That(RoomTexts.JoinPaid(Paid(20), "", false, false, host).Kind, Is.EqualTo(RoomTapKind.Join));
        }

        [Test]
        public void Create_Lines_And_Captions()
        {
            Assert.That(RoomTexts.CreateCaption(0), Is.EqualTo("CREATE ROOM"));
            Assert.That(RoomTexts.CreateCaption(10), Is.EqualTo("CREATE PAID ROOM"));
            Assert.That(RoomTexts.FeeLine(0, 1), Is.EqualTo("FREE ROOM: NO COINS"));
            Assert.That(RoomTexts.FeeLine(10, 1), Is.EqualTo("EVERY PLAYER PAYS 10 COINS: THE WINNERS SHARE UP TO 20 DIAMONDS. ALWAYS PUBLIC. "
                + "ENTRY FEE IS TAKEN FROM YOU ONLY WHEN THE MATCH STARTS. CANCEL ANY TIME BEFORE THAT FOR FREE."));
            Assert.That(RoomTexts.FeeLine(5, 4), Does.Contain("UP TO 40 DIAMONDS"));
            Assert.That(RoomTexts.FeeLine(50, 2), Does.Contain("EVERY PLAYER PAYS 50 COINS"));
            Assert.That(RoomTexts.FeeLine(50, 2), Does.Contain("UP TO 200 DIAMONDS"));
            Assert.That(RoomTexts.StepText("rounds", 5), Is.EqualTo("FIRST TO 5"));
            Assert.That(RoomTexts.StepName("rounds", 5), Is.EqualTo("ROUNDS"));
            Assert.That(RoomTexts.StepName("rounds", 7) + "  " + RoomTexts.StepText("rounds", 7), Is.EqualTo("ROUNDS (AT MOST 9)  FIRST TO 7"), "it can end 5-4");
            Assert.That(RoomTexts.StepName("jump", 100), Is.EqualTo("JUMP HEIGHT"));
            Assert.That(RoomTexts.StepText("speed", 125), Is.EqualTo("125%"));
            Assert.That(RoomTexts.StepText("hp", 200), Is.EqualTo("200"));
            Assert.That(RoomTexts.CreateHead("game"), Is.EqualTo("GAME SETTINGS"));
            Assert.That(RoomTexts.CreateHead("room"), Is.EqualTo("ROOM SETTINGS"));
            Assert.That(RoomTexts.YES_NO.Count, Is.EqualTo(6));
            Assert.That(RoomTexts.YES_NO[1][1], Is.EqualTo("WALLS AND FRAGS"));
        }

        [Test]
        public void Draft_Mode_Radios_Keep_Classic_Rounds()
        {
            var d = new RoomDraft();
            Assert.That(GV.Int(d.Rules["rounds"]), Is.EqualTo(5L));
            d.SetSize(2);
            Assert.That(d.Size, Is.EqualTo(2L));
            Assert.That(GV.Int(d.Rules["rounds"]), Is.EqualTo(4L), "CLASSIC follows the mode's rounds");
            d.Rules["hp"] = 100L;
            d.SetSize(1);
            Assert.That(GV.Int(d.Rules["rounds"]), Is.EqualTo(4L), "custom rules are left alone");
            d.SetPreset("classic");
            Assert.That(GV.Int(d.Rules["rounds"]), Is.EqualTo(5L));
            Assert.That(d.Page, Is.EqualTo("game"));
        }

        [Test]
        public void Draft_Steps_Round()
        {
            var d = new RoomDraft();
            d.Step("rounds");
            Assert.That(GV.Int(d.Rules["rounds"]), Is.EqualTo(7L));     // 1, 3, 4, 5, 7: 5 -> 7
            d.Step("rounds");
            Assert.That(GV.Int(d.Rules["rounds"]), Is.EqualTo(1L));
            d.Step("hp");
            Assert.That(GV.Int(d.Rules["hp"]), Is.EqualTo(150L));       // 200, 150, 100, 50
            d.Step("speed");
            Assert.That(GV.Int(d.Rules["speed"]), Is.EqualTo(50L));     // 100, 50, 75, 125, 150
            d.Step("jump");
            Assert.That(GV.Int(d.Rules["jump"]), Is.EqualTo(150L));
        }

        [Test]
        public void Draft_Public_Private_And_Pin()
        {
            var d = new RoomDraft();
            d.SetPublic(false);
            d.EnsurePin(() => 42);
            Assert.That(d.Pin, Is.EqualTo("000042"));
            Assert.That(d.PinAuto, Is.True);
            d.SetPublic(true);
            Assert.That(d.Pin, Is.EqualTo(""), "a made-up password goes with PRIVATE");
            d.SetPublic(false);
            d.TypePin("12ab34567");
            Assert.That(d.Pin, Is.EqualTo("123456"));
            d.SetPublic(true);
            Assert.That(d.Pin, Is.EqualTo("123456"), "a typed password stays");
        }

        [Test]
        public void Draft_Paid_Is_Always_Public()
        {
            var d = new RoomDraft();
            d.ForForm(true, 10);
            Assert.That(d.SetPublic(false), Is.False);
            Assert.That(d.Public, Is.True);
            d.SetFee(20);
            Assert.That(d.Fee, Is.EqualTo(20L));
            d.ForForm(false, 20);
            Assert.That(d.FeeShown, Is.EqualTo(0L));
        }

        static readonly List<object> Fees = new List<object> { 5L, 10L, 20L, 30L, 40L, 50L };

        [Test]
        public void Create_Checks_Password_First()
        {
            var d = new RoomDraft();
            d.Public = false;
            d.Pin = "12";
            RoomCreateStep s = d.Check(Fees, 10, false, false);
            Assert.That(s.Kind, Is.EqualTo(RoomCreateKind.Note));
            Assert.That(s.Note, Is.EqualTo("THE PASSWORD NEEDS 4 TO 6 DIGITS"));
            d.Public = true;
            s = d.Check(Fees, 10, false, false);
            Assert.That(s.Note, Is.EqualTo("THE PASSWORD NEEDS 4 TO 6 DIGITS (OR NONE)"));
            d.Pin = "";
            Assert.That(d.Check(Fees, 10, false, false).Kind, Is.EqualTo(RoomCreateKind.OpenFree));
        }

        [Test]
        public void Create_Guard_And_Group_Order()
        {
            var d = new RoomDraft();
            d.ForForm(true, 20);
            Assert.That(d.Check(Fees, 10, true, true).Kind, Is.EqualTo(RoomCreateKind.LeaveGroup), "the group is asked before the fee checks");
            d.Fee = 25;
            Assert.That(d.Check(Fees, 10, true, false).Kind, Is.EqualTo(RoomCreateKind.LeaveGroup));
            d.Pin = "1";
            d.Public = false;
            Assert.That(d.Check(Fees, 10, true, false).Kind, Is.EqualTo(RoomCreateKind.Note), "the password first");
            d.Creating = true;
            Assert.That(d.Check(Fees, 10, false, false).Kind, Is.EqualTo(RoomCreateKind.Busy), "a second tap makes no second challenge");
        }

        [Test]
        public void Create_Paid_Fee_Rules()
        {
            var d = new RoomDraft();
            d.ForForm(true, 20);
            Assert.That(d.Check(Fees, 10, false, false).Kind, Is.EqualTo(RoomCreateKind.CreatePaid));
            Assert.That(d.Check(Fees, 10, false, false).Fee, Is.EqualTo(20L));
            RoomCreateStep nc = d.Check(Fees, 10, false, true);
            Assert.That(nc.Kind, Is.EqualTo(RoomCreateKind.NotEnough));
            Assert.That(nc.Fee, Is.EqualTo(20L));
            d.Fee = 25;
            RoomCreateStep gone = d.Check(Fees, 10, false, false);
            Assert.That(gone.Kind, Is.EqualTo(RoomCreateKind.FeeGone));
            Assert.That(gone.Note, Is.EqualTo("THIS ENTRY FEE IS NOT OFFERED RIGHT NOW: PICK ONE AGAIN"));
            Assert.That(gone.Fee, Is.EqualTo(10L), "the draft takes the fee the server picks");
        }

        [Test]
        public void Create_Rules_Are_Named_And_Copied()
        {
            var d = new RoomDraft();
            GDict r = d.RulesFor("NIGHTFOX");
            Assert.That(GV.Str(r["name"]), Is.EqualTo("NIGHTFOX'S ROOM"));
            Assert.That(GV.Str(d.Rules["name"]), Is.EqualTo(""), "the draft's rules are not touched");
            d.Name = "My  Room";
            Assert.That(GV.Str(d.RulesFor("X")["name"]), Is.EqualTo(RoomRules.CleanName("My  Room")));
        }

        [Test]
        public void Challenge_Info_For_The_Server()
        {
            var d = new RoomDraft();
            d.ForForm(true, 10);
            d.Size = 2;
            d.Pin = "1234";
            GDict rules = d.RulesFor("A");
            GDict info = d.ChallengeInfo("123456", rules, 10);
            Assert.That(GV.Str(info["code"]), Is.EqualTo("123456"));
            Assert.That(GV.Int(info["size"]), Is.EqualTo(2L));
            Assert.That(GV.Int(info["fee"]), Is.EqualTo(10L));
            Assert.That(GV.Truthy(info["public"]), Is.True);
            Assert.That(GV.Truthy(info["pw"]), Is.True);
            Assert.That(GV.Str(info["rules"]), Is.EqualTo(RoomRules.Text(rules)));
        }

        [Test]
        public void Details_Paid_State()
        {
            GDict c = Paid(10);
            GDict none = new GDict();
            long now = 1000L + 60000;
            Assert.That(RoomTexts.PaidState(c, none, true, now, "WHY", "me"), Is.EqualTo("shut"));
            Assert.That(RoomTexts.PaidState(c, none, true, now, "", "hid"), Is.EqualTo("mine"));
            Assert.That(RoomTexts.PaidState(c, new GDict { ["state"] = "started" }, true, now, "", "me"), Is.EqualTo("started"));
            Assert.That(RoomTexts.PaidState(c, new GDict { ["state"] = "done" }, true, now, "", "me"), Is.EqualTo("closed"));
            Assert.That(RoomTexts.PaidState(c, new GDict { ["state"] = "refunded" }, true, now, "", "me"), Is.EqualTo("closed"));
            Assert.That(RoomTexts.PaidState(c, new GDict { ["state"] = "gone" }, true, now, "", "me"), Is.EqualTo("closed"));
            Assert.That(RoomTexts.PaidState(c, none, false, now, "", "me"), Is.EqualTo("closed"), "off the list and the page does not say open");
            Assert.That(RoomTexts.PaidState(c, new GDict { ["state"] = "open" }, false, now, "", "me"), Is.EqualTo("open"));
            Assert.That(RoomTexts.PaidState(c, none, true, 1000L + ServerApi.OPEN_MAX_MS + 1, "", "me"), Is.EqualTo("closed"), "its time ran out");
            Assert.That(RoomTexts.PaidState(Paid(10, 2), none, true, now, "", "me"), Is.EqualTo("full"));
            Assert.That(RoomTexts.PaidState(c, none, true, now, "", "me"), Is.EqualTo("open"));
        }

        [Test]
        public void Details_Free_State()
        {
            Assert.That(RoomTexts.FreeState(null), Is.EqualTo("closed"));
            Assert.That(RoomTexts.FreeState(new GDict()), Is.EqualTo("closed"));
            Assert.That(RoomTexts.FreeState(Card("1", playing: true)), Is.EqualTo("playing"));
            Assert.That(RoomTexts.FreeState(Card("1", 2, 2)), Is.EqualTo("full"));
            Assert.That(RoomTexts.FreeState(Card("1", sv: 1)), Is.EqualTo("update"));
            Assert.That(RoomTexts.FreeState(Card("1")), Is.EqualTo("open"));
        }

        [Test]
        public void Details_Time_Left_Prefers_The_Servers_Deadline()
        {
            GDict c = Paid(10);
            Assert.That(RoomTexts.LeftMs(c, new GDict { ["deadline"] = 5000L }, 4000), Is.EqualTo(1000L));
            Assert.That(RoomTexts.LeftMs(c, new GDict { ["deadline"] = 5000L }, 9000), Is.EqualTo(0L));
            Assert.That(RoomTexts.LeftMs(c, new GDict(), 1000L + 1000), Is.EqualTo(ServerApi.OPEN_MAX_MS - 1000));
        }

        [Test]
        public void Details_Money_Words()
        {
            Assert.That(RoomTexts.ShareText(10, 1), Is.EqualTo("The winner gets all 20 diamonds."));
            Assert.That(RoomTexts.ShareText(10, 2), Is.EqualTo("The winning team shares it: 20 diamonds each when every place is taken."));
            Assert.That(RoomTexts.ShareText(10, 4), Is.EqualTo("The winning team shares it: 20 diamonds each when every place is taken."));
            Assert.That(RoomTexts.PoolWords(10, 2, -1), Is.EqualTo(new[] { "PRIZE POOL UP TO", "40 DIAMONDS", "The winning team shares it: 20 diamonds each when every place is taken." }));
            Assert.That(RoomTexts.PoolWords(10, 1, 20), Is.EqualTo(new[] { "PRIZE POOL", "20 DIAMONDS", "The winner gets all 20 diamonds." }));
            Assert.That(RoomTexts.PoolWords(10, 2, 30), Is.EqualTo(new[] { "PRIZE POOL", "30 DIAMONDS", "The winning team shares all 30 diamonds." }));
        }

        [Test]
        public void Details_Places()
        {
            List<RoomTexts.Place> p = RoomTexts.Places(4, 2, "HOST", null, true);
            Assert.That(p.Count, Is.EqualTo(4));
            Assert.That(p[0].Name, Is.EqualTo("HOST"));
            Assert.That(p[0].Host, Is.True);
            Assert.That(p[1].Name, Is.EqualTo("PLAYER"));
            Assert.That(p[1].Host, Is.False);
            Assert.That(p[2].Name, Is.EqualTo(""));
            p = RoomTexts.Places(2, 2, "HOST", new List<object> { "ANN" }, true);
            Assert.That(p[0].Name, Is.EqualTo("ANN"));
            Assert.That(p[0].Host, Is.True);
            Assert.That(p[1].Name, Is.EqualTo("PLAYER"));
            p = RoomTexts.Places(2, 9, "", null, false);
            Assert.That(p[0].Name, Is.EqualTo("PLAYER"), "no host name: PLAYER");
            Assert.That(p[1].Name, Is.EqualTo("PLAYER"));
        }

        [Test]
        public void Details_Titles_Hosts_Rules_Text()
        {
            Assert.That(RoomTexts.RoomTitle(new GDict { ["name"] = " big one " }, true), Is.EqualTo("BIG ONE"));
            Assert.That(RoomTexts.RoomTitle(new GDict(), true), Is.EqualTo("PAID ROOM"));
            Assert.That(RoomTexts.RoomTitle(new GDict(), false), Is.EqualTo("CUSTOM ROOM"));
            Assert.That(RoomTexts.HostOf(new GDict { ["host_name"] = "ANN" }, true), Is.EqualTo("ANN"));
            Assert.That(RoomTexts.HostOf(new GDict { ["host"] = "BOB" }, false), Is.EqualTo("BOB"));
            Assert.That(RoomTexts.HostOf(new GDict(), false), Is.EqualTo("PLAYER"));
            Assert.That(RoomTexts.RulesText(new GDict { ["rules"] = "A\nB\tC" }), Is.EqualTo("A B C"));
            Assert.That(RoomTexts.RulesText(new GDict { ["rules"] = "  " }), Is.EqualTo("CLASSIC RULES"));
            Assert.That(RoomTexts.RulesText(new GDict { ["rules"] = new string('x', 400) }).Length, Is.EqualTo(300));
            Assert.That(RoomTexts.RulesHint(false, false), Is.EqualTo("AS THE ROOM LISTS THEM"));
            Assert.That(RoomTexts.RulesHint(true, true), Is.EqualTo("CLASSIC RULES"));
            Assert.That(RoomTexts.RulesHint(true, false), Is.EqualTo("YELLOW: CHANGED FROM CLASSIC"));
            Assert.That(RoomTexts.SizeLine(2), Is.EqualTo("DUO  ·  2 VS 2"));
            Assert.That(RoomTexts.RulesOf(new GDict { ["rules"] = RoomRules.Text(RoomRules.Classic(2)) }, true).IsEmpty(), Is.False);
            Assert.That(RoomTexts.RulesOf(new GDict { ["rules"] = "fast" }, true).IsEmpty(), Is.True);
            Assert.That(RoomTexts.RulesOf(new GDict(), false).IsEmpty(), Is.True);
        }

        [Test]
        public void Details_Notes()
        {
            Assert.That(RoomTexts.SheetNote("shut", true, "WHY NOT", 10, false, false, 100, "", false), Is.EqualTo("WHY NOT"));
            Assert.That(RoomTexts.SheetNote("full", false, "", 0, false, false, 0, "", false), Is.EqualTo("Every place is taken. If one frees up, JOIN opens again."));
            Assert.That(RoomTexts.SheetNote("open", true, "", 20, true, false, 100, "", true),
                Is.EqualTo("Your fee for this room is paid: JOIN takes you in. The host's password is asked when you join."));
            Assert.That(RoomTexts.SheetNote("open", true, "", 20, false, true, 5, "", false), Is.EqualTo("You need 15 more coins to join: add coins on the COINS page."));
            Assert.That(RoomTexts.SheetNote("open", true, "", 20, false, false, 100, "", false), Is.EqualTo("The fee is taken from your coins first, then your diamonds."));
            Assert.That(RoomTexts.SheetNote("open", true, "", 20, false, false, 100, "You have no coins: the fee comes from your diamonds.", false),
                Is.EqualTo("You have no coins: the fee comes from your diamonds."));
            Assert.That(RoomTexts.SheetNote("open", false, "", 0, false, false, 0, "", true), Is.EqualTo("The host's password is asked when you join."));
            Assert.That(RoomTexts.SheetNote("open", false, "", 0, false, false, 0, "", false), Is.EqualTo(""));
            Assert.That(RoomTexts.STATE_WORDS["update"], Is.EqualTo("HOST MUST UPDATE"));
            Assert.That(RoomTexts.STATE_WORDS["shut"], Is.EqualTo("NOT AVAILABLE RIGHT NOW"));
        }

        /// Not Godot's words, "no result is agreed": there the players' phones voted. A paid match here is the match server's:
        /// without a winner every fee goes back (server/src/settle.js refund).
        [Test]
        public void Every_Fee_Comes_Back_Without_A_Winner()
        {
            Assert.That(RoomTexts.PAID_HELP, Does.Contain(" Every fee comes back if the match does not start or has no winner. VIEW DETAILS "));
            Assert.That(RoomTexts.HELP_FEE, Does.Contain("; every fee comes back if the match does not start or has no winner. Add coins "));
            Assert.That(RoomTexts.REFUND_NOTE, Is.EqualTo("No start, or no winner: every fee comes back."));
            Assert.That(RoomTexts.FEE_RULES, Is.EqualTo(CoinsTexts.FEE_RULES).And.EndsWith(" Every fee comes back if the match does not start or has no winner. A side that leaves or stays offline for 30 seconds loses."));
        }

        [Test]
        public void Entry_Fee_Popup_Words()
        {
            Assert.That(RoomTexts.FeeText(20), Is.EqualTo("ENTRY FEE 20 COINS. The winners share the prize pool as diamonds. Every fee comes back if the match does not start or has no winner. A side that leaves or stays offline for 30 seconds loses."));
            Assert.That(RoomTexts.FeeSplitText(20, 50, 20), Is.EqualTo(""));
            Assert.That(RoomTexts.FeeSplitText(20, -1, 0), Is.EqualTo(""), "the wallets are not known");
            Assert.That(RoomTexts.FeeSplitText(20, 5, 0), Is.EqualTo("You have no coins: the fee comes from your diamonds."));
            Assert.That(RoomTexts.FeeSplitText(20, 30, 8), Is.EqualTo("The fee takes your 8 coins and 12 diamonds."));
            Assert.That(RoomTexts.ShortOf(20, 5, 15), Is.True);
            Assert.That(RoomTexts.ShortOf(20, 5, 20), Is.False);
            Assert.That(RoomTexts.ShortOf(20, -1, -1), Is.False, "an unknown count never stops it");
            // (NOT ENOUGH COINS and the ENTRY FEE question are the coins lane's one copy: CoinsTextsTests, CoinsPagesTests)
        }

        static RoomFacts Facts(long size = 1, bool host = true, long members = 2) => new RoomFacts { InRoom = true, Host = host, Size = size, Members = members, GuestThere = true };

        [Test]
        public void Page_Status_Follows_Cloud_Room_Start()
        {
            Assert.That(RoomTexts.Status(new RoomFacts()).Text, Is.EqualTo("OPENING THE ROOM..."));
            RoomFacts f = Facts();
            f.Starting = true;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("STARTING..."));
            f = Facts();
            f.Online = false;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("OFFLINE: RECONNECTING..."));
            f = Facts(members: 1);
            f.GuestThere = false;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("NOT ENOUGH PLAYERS (1/2)"));
            f = Facts(members: 2);
            f.GuestThere = false;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("A PLAYER IS JOINING..."));
            Assert.That(RoomTexts.Status(Facts()), Is.EqualTo(new RoomStatus(true, "READY: TAP START")));
            Assert.That(RoomTexts.Status(Facts(host: false)).Ok, Is.False);
            Assert.That(RoomTexts.Status(Facts(host: false)).Text, Is.EqualTo("WAITING FOR THE HOST TO START"));
            f = Facts(2, true, 1);
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("NOT ENOUGH PLAYERS (1/2)"));
            f = Facts(2, true, 3);
            f.Plan = "search";
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("EACH SIDE NEEDS A PLAYER"));
            f.Plan = "SOMETHING ELSE";
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("SOMETHING ELSE"));
            f = Facts(2, true, 3);
            f.Blue = 2;
            f.Orange = 1;
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(true, "THE SIDES ARE UNEVEN (2 VS 1): START WHEN READY")));
            f.Host = false;
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(false, "THE SIDES ARE UNEVEN (2 VS 1): THE HOST CAN START")), "everybody reads it");
            f.Orange = 2;
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(false, "WAITING FOR THE HOST TO START")));
            f.Host = true;
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(true, "READY: TAP START")));
        }

        /// <summary>Not in Godot (Tools/ported_from/gap_away.txt): a player reads where the room's host is.</summary>
        [Test]
        public void Page_Status_While_The_Host_Is_In_Another_App()
        {
            RoomFacts f = Facts(host: false);
            f.HostMayBeAway = true;
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(false, "THE HOST MAY BE IN ANOTHER APP")));
            f.HostAway = true;
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(false, "THE HOST IS IN ANOTHER APP")));
            f.Members = 1;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("THE HOST IS IN ANOTHER APP"), "before who is missing");
            f.Starting = true;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("STARTING..."), "his START was heard");
            f.Starting = false;
            f.Online = false;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("OFFLINE: RECONNECTING..."), "this phone hears nobody");
            Assert.That(RoomTexts.AWAY, Is.EqualTo("AWAY"), "the mark on his seat");
        }

        /// <summary>Not in Godot (gap_away.txt): the host reads which players are away; the room can start, but START asks first.</summary>
        [Test]
        public void Page_Status_And_The_Question_While_Players_Are_Away()
        {
            RoomFacts f = Facts(2, true, 3);
            f.Blue = 2;
            f.Orange = 1;
            f.Away.Add("CATHY");
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("THE SIDES ARE UNEVEN (2 VS 1): START WHEN READY"), "the sides come first");
            f.Orange = 2;
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(true, "CATHY IS AWAY: WAIT, OR START WITHOUT THEM")));
            Assert.That(RoomTexts.StartAwayTitle(f.Away), Is.EqualTo("START WITHOUT CATHY?"));
            Assert.That(RoomTexts.StartAwayText(f.Away),
                Is.EqualTo("CATHY is away and may miss the match. Wait until the AWAY mark goes, or tap their seat to KICK them."));
            f.Away.Add("DAN");
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(true, "2 PLAYERS ARE AWAY: WAIT, OR START WITHOUT THEM")));
            Assert.That(RoomTexts.StartAwayTitle(f.Away), Is.EqualTo("START WITHOUT 2 PLAYERS?"));
            Assert.That(RoomTexts.StartAwayText(f.Away),
                Is.EqualTo("2 players are away and may miss the match. Wait until their AWAY marks go, or tap a seat to KICK its player."));
            Assert.That(RoomTexts.START_ANYWAY, Is.EqualTo("START ANYWAY"));
            f.Members = 1;
            Assert.That(RoomTexts.Status(f).Ok, Is.False, "what keeps the room from starting stands as ever");
        }

        /// <summary>Not in Godot: a paid room's START takes every player's fee, so before it the room waits for those who are away, or its
        /// host puts them out (their fee comes back then).</summary>
        [Test]
        public void A_Paid_Room_Does_Not_Start_While_A_Player_Is_Away()
        {
            RoomFacts f = Facts(2, true, 3);
            f.FeesWait = true;
            f.Blue = 2;
            f.Orange = 1;
            Assert.That(RoomTexts.Status(f).Ok, Is.True, "nobody is away");
            f.Away.Add("CATHY");
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(false, "CATHY IS AWAY: WAIT, OR KICK THEM")));
            f.Away.Add("DAN");
            Assert.That(RoomTexts.Status(f), Is.EqualTo(new RoomStatus(false, "2 PLAYERS ARE AWAY: WAIT, OR KICK THEM")));
            f.Host = false;
            Assert.That(RoomTexts.Status(f).Text, Is.EqualTo("THE SIDES ARE UNEVEN (2 VS 1): THE HOST CAN START"), "(a player reads what the room is)");
        }

        /// <summary>The leave question: before a paid room's START it says what becomes of the fees. A host's own is not taken before it, so
        /// his names every player's.</summary>
        [Test]
        public void The_Leave_Question_Says_What_Becomes_Of_The_Fees()
        {
            Assert.That(RoomTexts.LeaveText(true, false), Is.EqualTo("The room closes for everyone in it: they go back to the lobby."));
            Assert.That(RoomTexts.LeaveText(false, false), Is.EqualTo("You leave the room. You can join it again while it is open."));
            Assert.That(RoomTexts.LeaveText(true, true), Is.EqualTo("The room closes for everyone in it: they go back to the lobby.\nEVERY ENTRY FEE COMES BACK BY ITSELF."));
            Assert.That(RoomTexts.LeaveText(false, true), Is.EqualTo("You leave the room. You can join it again while it is open.\nYOUR ENTRY FEE COMES BACK BY ITSELF."));
        }

        /// <summary>Not in Godot (gap_away.txt): why perhaps nobody answers a join, in a room and in a team.</summary>
        [Test]
        public void Join_Texts_While_Nobody_Answers()
        {
            Assert.That(RoomTexts.JoinQuietText(false), Is.EqualTo("NO ANSWER YET. CHECK THE ID, OR ASK THE HOST TO OPEN THE GAME."), "its ID was typed");
            Assert.That(RoomTexts.JoinQuietText(true), Is.EqualTo("NO ANSWER YET. THE HOST MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME."), "picked from the list");
            Assert.That(RoomTexts.CODE_QUIET, Is.EqualTo("NO ANSWER YET. THE LEADER MAY BE IN ANOTHER APP: ASK THEM TO OPEN THE GAME."));
            Assert.That((RoomTexts.JOIN_QUIET_CODE, RoomTexts.CHANGE_CODE), Is.EqualTo(("OR IS THE CODE WRONG?", "CHANGE CODE")));
        }

        /// Not in Godot: what COPY, INVITE and SHARE write of a room has one reader, for a copied text and for a friend's chat.
        [Test]
        public void ACopiedInvitationNamesItsRoomAndItsPassword()
        {
            const string page = "https://downloads.example.invalid/v24/get?of=123456789";
            void Reads(string text, string code, string pin)
            {
                Assert.That(RoomTexts.ReadPasted(text, out string c, out string p), Is.True, text);
                Assert.That((c, p), Is.EqualTo((code, pin)), text);
            }
            Reads(RoomTexts.ShareRoom("482913", true, "9044"), "482913", "9044");
            Reads(RoomTexts.ShareRoom("048291", false, "9044"), "048291", "");
            Reads(RoomTexts.InviteText("482913", true, "904417", page), "482913", "904417");
            Reads(RoomTexts.InviteText("482913", false, "", page), "482913", "");
            Reads("[25/12, 2:14 pm] Friend 7: " + RoomTexts.InviteText("482913", true, "9044", page) + "\n", "482913", "9044");
            Reads(RoomTexts.ShareRoom("111111", true, "1111") + "\n" + RoomTexts.ShareRoom("222222", false, ""), "222222", "");
            Reads("room id 482913\npassword 9044", "482913", "9044");
            Reads(RoomTexts.ShareRoom("482913", true, "90441726"), "482913", "");
            Reads("482913", "482913", "");
            Reads(" 482 913\n", "482913", "");
            foreach (string text in new[]
            {
                null, "", " ", "HELLO", "48291", "4829135", "12345 67890", "+00 12345 67890", "25/12 482913", "CALL 482913",
                RoomTexts.ShareRoom("48291", true, "9044"), RoomTexts.ShareRoom("4829135", false, ""), "ROOM ID", "ROOM ID: ", "PASSWORD: 9044",
            })
            {
                Assert.That(RoomTexts.ReadPasted(text, out string c, out string p), Is.False, text ?? "null");
                Assert.That((c, p), Is.EqualTo(("", "")), text ?? "null");
            }
        }

        [Test]
        public void ASharedGroupCodeSaysWhereItGoesAndIsFoundAgain()
        {
            const string page = "https://downloads.example.invalid/v24/get";
            string text = RoomTexts.ShareTeam("12 3456 7890", page);
            Assert.That(text, Is.EqualTo("JOIN MY TEAM! TEAM CODE: 12 3456 7890. IN THE LOBBY TAP THE ARROW ON THE RIGHT, THEN TEAM CODE, THEN PASTE. "
                + "GET THE GAME: " + page));
            Assert.That(RoomTexts.ShareTeam("12 3456 7890", ""), Does.EndWith("THEN PASTE."));
            Assert.That(RoomTexts.TeamCodeIn(text), Is.EqualTo("1234567890"), "not the page's digits too");
            Assert.That(RoomTexts.TeamCodeIn("[25/12, 2:14 pm] Friend 7: " + text), Is.EqualTo("1234567890"));
            Assert.That(RoomTexts.TeamCodeIn("48-1516 2342 99"), Is.EqualTo("481516234299"), "a number alone, however it is written");
            Assert.That(RoomTexts.TeamCodeIn("JOIN MY TEAM! GROUP CODE: 12 3456 7890. IN THE LOBBY TAP THE ARROW ON THE RIGHT, THEN GROUP CODE, THEN PASTE."),
                Is.EqualTo("1234567890"), "the text of a phone with an older app");
            Assert.That(RoomTexts.TeamCodeIn("TEAM CODE"), Is.EqualTo(""));
            Assert.That(RoomTexts.TeamCodeIn(null), Is.EqualTo(""));
            Assert.That(RoomTexts.ReadPasted(text, out _, out _), Is.False, "no room's ID");
        }

        [Test]
        public void Page_Texts()
        {
            Assert.That(RoomTexts.PageTitle(new GDict { ["name"] = "MINE" }), Is.EqualTo("MINE"));
            Assert.That(RoomTexts.PageTitle(new GDict()), Is.EqualTo("CUSTOM ROOM"));
            Assert.That(RoomTexts.ModeLine(RoomRules.Classic(1), 1), Is.EqualTo("LONE WOLF  ·  SOLO  ·  CLASSIC"));
            GDict custom = RoomRules.Classic(2);
            custom["hp"] = 100L;
            Assert.That(RoomTexts.ModeLine(custom, 2), Is.EqualTo("LONE WOLF  ·  DUO  ·  CUSTOM"));
            Assert.That(RoomTexts.ClassLine(1, true, "1234"), Is.EqualTo("PUBLIC  ·  PASSWORD 1234"));
            Assert.That(RoomTexts.ClassLine(0, false, "1234"), Is.EqualTo("PRIVATE"));
            Assert.That(RoomTexts.ClassLine(-1, false, ""), Is.EqualTo(""));
            Assert.That(RoomTexts.ShareRoom("123456", true, "9999"), Is.EqualTo("JOIN MY CUSTOM ROOM! ROOM ID: 123456 PASSWORD: 9999"));
            Assert.That(RoomTexts.ShareRoom("123456", false, "9999"), Is.EqualTo("JOIN MY CUSTOM ROOM! ROOM ID: 123456"));
            // the share sheet's invite (not at the pin): the same, then the server's download page when it named one
            const string page = "https://downloads.example.invalid/get";
            Assert.That(RoomTexts.InviteText("123456", true, "9999", page),
                Is.EqualTo("JOIN MY CUSTOM ROOM! ROOM ID: 123456 PASSWORD: 9999 GET THE GAME: " + page));
            Assert.That(RoomTexts.InviteText("123456", false, "9999", page), Is.EqualTo("JOIN MY CUSTOM ROOM! ROOM ID: 123456 GET THE GAME: " + page));
            Assert.That(RoomTexts.InviteText("123456", true, "", ""), Is.EqualTo("JOIN MY CUSTOM ROOM! ROOM ID: 123456"), "no page: COPY's text");
            Assert.That(RoomTexts.InviteText("123456", true, "", null), Is.EqualTo("JOIN MY CUSTOM ROOM! ROOM ID: 123456"));
            Assert.That(RoomTexts.InviteText("123456", true, "9999", page), Does.Not.Contain("COIN").And.Not.Contain("PRIZE")
                .And.Not.Contain("MONEY").And.Not.Contain("\u20B9"), "an invite is not an advert");
            Assert.That(RoomTexts.HostedLine(true), Is.EqualTo("LISTED IN CUSTOM ROOM: WAITING FOR PLAYERS"));
            Assert.That(RoomTexts.StartCoinsText(20), Is.EqualTo("YOU NEED 20 COINS TO START THIS MATCH: ADD COINS ON THE COINS PAGE, THEN START. THE ROOM STAYS OPEN."));
            Assert.That(RoomTexts.UnpaidText("WHY", "ANN, BOB"), Is.EqualTo("WHY: ANN, BOB. THEY PAY THE ENTRY FEE (THE ENTRY CHIP AT THE TOP OF THEIR ROOM) OR LEAVE THE ROOM."));
            Assert.That(RoomTexts.ChipPrize(20, 2), Is.EqualTo("PRIZE UP TO 80"));
            Assert.That(RoomTexts.ChipEntry(20), Is.EqualTo("ENTRY 20"));
            Assert.That(RoomTexts.PlaceText(1, 0, 2), Is.EqualTo("Move to place 3 (ORANGE)?"));
            Assert.That(RoomTexts.PlaceText(0, 1, 2), Is.EqualTo("Move to place 2 (BLUE)?"));
            Assert.That(RoomTexts.LeaveGroupText(true), Does.EndWith("its players are back in their own lobbies."));
            Assert.That(RoomTexts.LeaveGroupText(false), Does.EndWith("You leave your team when you go in."));
        }

        [Test]
        public void Join_State_Words()
        {
            Assert.That(RoomTexts.JoinStateText("asking", "123456", false, false), Is.EqualTo("JOINING ROOM 123456..."));
            Assert.That(RoomTexts.JoinStateText("in", "123456", true, false), Is.EqualTo("BACK TO ROOM 123456: WAITING FOR ITS HOST..."));
            Assert.That(RoomTexts.JoinStateText("in", "123456", true, true), Is.EqualTo("BACK TO ROOM 123456: ITS HOST IS FINISHING THE MATCH..."));
            Assert.That(RoomTexts.JoinStateText("in", "123456", false, true), Is.EqualTo("ROOM 123456 IS PLAYING A MATCH: WAITING FOR IT TO END..."));
            Assert.That(RoomTexts.JoinStateText("wrong", "123456", false, false), Is.EqualTo("WRONG PASSWORD FOR ROOM 123456"));
            Assert.That(RoomTexts.HasPassword("123456"), Is.EqualTo("ROOM 123456 HAS A PASSWORD: ASK ITS HOST"));
            Assert.That((RoomTexts.TYPE_PASSWORD, RoomTexts.TRY_PASSWORD), Is.EqualTo(("TYPE THE PASSWORD", "TRY ANOTHER PASSWORD")));
            Assert.That(RoomTexts.JoinStateText("full", "123456", false, false), Is.EqualTo("ROOM 123456 IS FULL"));
            Assert.That(RoomTexts.JoinStateText("none", "123456", false, false), Is.EqualTo("NO ROOM 123456 FOUND (OR ITS HOST LEFT)"));
            Assert.That(RoomTexts.JoinStateText("closed", "123456", false, false), Is.EqualTo("ROOM 123456 WAS CLOSED BY ITS HOST"));
            Assert.That(RoomTexts.JoinStateText("version", "123456", false, false), Is.EqualTo("ROOM 123456: ITS HOST PLAYS ANOTHER VERSION"));
        }

        [Test]
        public void Rules_Line_Reads_The_Settings_Back_Else_The_Text()
        {
            GDict classic = new GDict { ["size"] = 1L, ["rules"] = RoomRules.Text(RoomRules.Classic(1)) };
            Assert.That(RoomTexts.RulesLine(classic), Is.EqualTo(string.Join("  ·  ", RoomRules.Summary(RoomRules.Classic(1), false))));
            GDict seven = RoomRules.Classic(4);
            seven["rounds"] = 7L;
            Assert.That(RoomTexts.RulesLine(new GDict { ["size"] = 4L, ["rules"] = RoomRules.Text(seven) }), Does.StartWith("FIRST TO 7 (AT MOST 9 ROUNDS)"));
            foreach (RoomRules.TableRow row in RoomRules.Table(seven, true))
                Assert.That(RoomTexts.RuleValue(row), Is.EqualTo(row.Key == "rounds" ? "7 (MAX 9 ROUNDS)" : row.Value), row.Label);
            foreach (RoomRules.TableRow row in RoomRules.Table(RoomRules.Classic(1), false))
                Assert.That(RoomTexts.RuleValue(row), Is.EqualTo(row.Value), row.Label);
            GDict typed = new GDict { ["size"] = 1L, ["rules"] = "fast and furious" };
            Assert.That(RoomTexts.RulesLine(typed), Is.EqualTo("FAST AND FURIOUS"));
            GDict none = new GDict { ["size"] = 1L };
            Assert.That(RoomTexts.RulesLine(none), Is.EqualTo(""));
        }

        /// A started paid match this phone got no seat in: its notice says why and what becomes of the entry fees; one whom the START did
        /// not take has his back already.
        [Test]
        public void ASeatThatDidNotComeSaysWhatBecomesOfTheFees()
        {
            Assert.That(RoomTexts.NoSeatText(ServerApi.NO_ANSWER, false), Is.EqualTo("SERVER NOT REACHABLE\nIF NOBODY PLAYED IT, EVERY ENTRY FEE COMES BACK BY ITSELF."));
            Assert.That(ServerApi.PAID_AGAIN_TEXT, Does.EndWith(" " + RoomTexts.PAID_UNPLAYED), "Godot's words for it");
            Assert.That(RoomTexts.NoSeatText(ServerApi.NO_ANSWER, true), Is.EqualTo("THIS PAID MATCH STARTED WITHOUT YOU: YOUR ENTRY FEE IS BACK."));
        }
    }
}
