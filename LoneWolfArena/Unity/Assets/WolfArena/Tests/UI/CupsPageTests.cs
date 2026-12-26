// tests only: Assets/WolfArena/Tests/UI/CupsPageTests.cs (EditMode, WolfArena.UI.Tests).
// The page CUPS (new in Unity, design/CUPS.txt): its row on the mode page, the cups' cards, each moment of a cup with its words
// and its one button, what is asked once more, what a cup with an entry pays, the table and the tree, the way to a match and
// back, and that the page asks the server again by itself and stands still in between. The words and the acts themselves:
// CupsRulesTests; the door: CupsMatchTests; every text on every screen: PageTextTests.
using System.Linq;
using NUnit.Framework;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;
using static WolfArena.UI.Tests.FakeCupsLink;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    public sealed class CupsPageTests
    {
        static readonly string[] MONEY = { "ENTRY", "ENTRIES", "PRIZE", "COIN", "DIAMOND", "UPI", "PAY", "WALLET" };

        CupsScreen screen;
        FakeCupsLink link;

        [SetUp]
        public void SetUp()
        {
            screen = new CupsScreen();
            link = screen.Link;
        }

        [TearDown]
        public void TearDown() => screen.Dispose();

        // ------------------------------------------------------------------ the door in the mode page, the list

        [Test]
        public void TheRowOnTheModePageIsThereOnlyWhileTheServerHasTheCupsOn()
        {
            link.On = false;
            screen.Lobby.ModeCard.EmitPressed();
            Assert.That(screen.Find("ModeWay_cups"), Is.Null);
            Assert.That(screen.Find("ModeWays").Query<UiButton>().ToList().Count, Is.EqualTo(LobbyRules.MODE_WAYS.Count));
            link.On = true;
            screen.Lobby.ModeCard.EmitPressed();
            screen.Settle();
            Assert.That(screen.Caption("ModeWay_cups"), Is.EqualTo("CUPS"));
            Assert.That(link.Asked, Is.Empty, "nothing is asked for before he opens it");
            screen.Tap("ModeWay_cups");
            Assert.That(screen.Page, Is.Not.Null);
            Assert.That(screen.Text("PageTitle"), Is.EqualTo("CUPS"));
            screen.Lobby.GoBack();
            Assert.That(screen.Find("ModeRows"), Is.Not.Null, "back: the page it was opened from");
        }

        /// <summary>The phone's back over a "?"'s tooltip: the tooltip closes, the page under it stays.</summary>
        [Test]
        public void BackClosesAnOpenTooltipFirst()
        {
            screen.Lobby.ModeCard.EmitPressed();
            screen.Settle();
            var tip = UiKit.ShowTooltip(screen.Lobby.Dialogs.Modal, "WHAT THIS PAGE DOES");
            Assert.That(tip.panel, Is.Not.Null);
            screen.Lobby.GoBack();
            Assert.That(tip.panel, Is.Null, "the tooltip is gone");
            Assert.That(screen.Find("ModeRows"), Is.Not.Null, "and the page is there");
            screen.Lobby.GoBack();
            Assert.That(screen.Lobby.Dialogs.Modal, Is.Null, "then the page");
        }

        [Test]
        public void EachCardSaysTheNameTheDayWhatItCostsAndOneTag()
        {
            link.NowMs = START - 24 * 60 * MIN;
            screen.Open();
            Assert.That(screen.Texts("CupName"), Is.EqualTo(new[] { "EVENING CUP", "NIGHT CUP", "LATE CUP" }));
            Assert.That(screen.Texts("CupWhen"), Is.All.StartsWith("TOMORROW "));
            Assert.That(screen.Texts("CupTag"), Is.All.EqualTo("YOU ARE IN"), "that comes before the places that are left");
            Assert.That(screen.Find("Cup_0").Query<Label>().ToList().Select(l => l.text), Is.EqualTo(new[] { "EVENING CUP", "TOMORROW 8:00 PM", "FREE", "YOU ARE IN" }));
            Assert.That(screen.Find("Cup_1").Query<Label>().ToList().Select(l => l.text), Does.Contain("20"));
            Assert.That(screen.Page.Cid, Is.EqualTo(FREE), "the first one he is in");
            screen.Tap("Cup_1");
            Assert.That(screen.Page.Cid, Is.EqualTo(PAID));
            Assert.That(screen.Text("CupTitle"), Is.EqualTo("NIGHT CUP"));
        }

        [Test]
        public void WhilePaidRoomsAreHiddenSoAreTheCupsWithAnEntry()
        {
            link.PaidShown = false;
            GDict list = Of("list");
            foreach (object o in (System.Collections.Generic.List<object>)list["list"])
                ((GDict)o)["me"] = "";
            link.ListSaid = new CupsAnswer { Ok = true, Data = list, List = CupsData.ListOf(list) };
            screen.Open();
            Assert.That(screen.Texts("CupName"), Is.EqualTo(new[] { "EVENING CUP" }));
            link.ListSaid = Cups("list");
            screen.Open();
            Assert.That(screen.Texts("CupName").Count, Is.EqualTo(3), "one he is in stays");
        }

        [Test]
        public void NoCupsNoNetAndAFailureAreSaid_ThePageAsksAgainByItself()
        {
            link.ListSaid = No("net");
            screen.Open();
            Assert.That(screen.Words(), Does.Contain(CupsRules.NO_NET));
            screen.After(4);
            Assert.That(link.Asked.Count(a => a == "list"), Is.EqualTo(1));
            screen.After(2);
            Assert.That(link.Asked.Count(a => a == "list"), Is.EqualTo(2));
            link.ListSaid = No("server_error");
            screen.Open();
            Assert.That(screen.Words(), Does.Contain(CupsRules.FAILED));
            link.ListSaid = No("off", true);
            screen.Open();
            Assert.That(screen.Words(), Does.Contain(CupsRules.NO_CUPS));
            link.ListSaid = Cups("list");
            screen.After(6);
            Assert.That(screen.Text("CupTitle"), Is.EqualTo("EVENING CUP"), "there they are");
        }

        // ------------------------------------------------------------------ what he does

        [Test]
        public void AFreeCupIsJoinedWithOneTap()
        {
            link.Said["join"] = Cup("free_in");
            screen.Open("free_open");
            Assert.That(screen.Page.Tab, Is.EqualTo(CupsPage.WHO));
            Assert.That(screen.Page.Tabs, Is.EqualTo(new[] { CupsPage.WHO, CupsPage.RULES }), "a free cup has no prizes to show, and he has played no match yet");
            Assert.That(screen.Caption("CupAct"), Is.EqualTo("SIGN UP"));
            Assert.That(screen.Shown("CupLeave"), Is.False);
            screen.Tap("CupAct");
            Assert.That(link.Asked, Does.Contain("join 0"));
            Assert.That(screen.Text("CupHead"), Is.EqualTo("YOU ARE IN"));
            Assert.That(screen.Shown("CupAct"), Is.False, "nothing to press now");
            Assert.That(screen.Modal.Query("CupFact").ToList().Select(f => f.Query<Label>().ToList().Count), Is.EqualTo(new[] { 2, 2, 2 }), "a word and a number each");
            Assert.That(screen.Shown("CupLeave"), Is.True);
        }

        [Test]
        public void ASignUpWithAnEntryIsAskedOnceMoreWithWhatItCosts()
        {
            link.Said[""] = PaidOpen();
            link.Said["join"] = Cup("paid_in");
            screen.Open("", PAID);
            Assert.That(screen.Caption("CupAct"), Is.EqualTo("SIGN UP"));
            screen.Tap("CupAct");
            Assert.That(screen.Words().Any(w => w.Contains("The entry is 20 coins.")), Is.True);
            Assert.That(link.Asked, Has.None.StartsWith("join"));
            screen.Tap("ConfirmCancel");
            Assert.That(screen.Page.Cid, Is.EqualTo(PAID), "back on its page");
            Assert.That(link.Asked, Has.None.StartsWith("join"));
            screen.Tap("CupAct");
            screen.Tap("ConfirmOk");
            Assert.That(link.Asked, Does.Contain("join 20"));
            Assert.That(screen.Text("CupHead"), Is.EqualTo("YOU ARE IN"));
        }

        // ------------------------------------------------------------------ four against four

        // (the page asks again and has this answer)
        void Now(CupsAnswer a)
        {
            link.Said[""] = a;
            screen.After(40);
        }

        [Test]
        public void HeMakesATeam_ItsCodeGoesToHisFriends_AndThePageSaysWhoIsThere()
        {
            link.MyId = "mate1";
            CupsAnswer open = Cup("team_open");
            open.View.Card.Entry = 0;
            link.Said["join"] = Cup("team_one");
            link.Said[""] = open;
            screen.Open("", TEAMS);
            Assert.That((screen.Caption("CupAct"), screen.Caption("CupCode"), screen.Page.Tab), Is.EqualTo(("MAKE A TEAM", "I HAVE A CODE", CupsPage.WHO)));
            Assert.That(screen.Modal.Q("CupTeam"), Is.Null);
            screen.Tap("CupAct");
            Assert.That(link.Asked, Does.Contain("join 0"));
            Assert.That((screen.Page.Tab, screen.Text("CupTeamCode")), Is.EqualTo((CupsPage.WHO, "100 001")), "his team, with the code to read out");
            Assert.That(screen.Texts("CupMateName"), Is.EqualTo(new[] { "P1", "EMPTY", "EMPTY", "EMPTY" }));
            Assert.That((screen.Caption("CupAct"), screen.Shown("CupCode"), screen.Shown("CupLeave")), Is.EqualTo(("SEND THE CODE", false, true)));
            screen.Tap("CupAct");
            Assert.That(link.Asked, Does.Contain("send 100001"));
            Assert.That(screen.Shown("CupSub"), Is.False);
            link.Sheet = false;
            screen.Tap("CupAct");
            Assert.That(screen.Text("CupSub"), Is.EqualTo("COPIED. SEND IT TO YOUR FRIENDS."));
            Now(Cup("team_checked"));
            Assert.That(screen.Modal.Q("CupTeamCode"), Is.Null, "with four nobody needs the code any more");
            Assert.That(screen.Texts("CupMateCheck"), Is.EqualTo(new[] { "CHECKED IN", "CHECKED IN" }), "the two who have done it");
            Assert.That(screen.Texts("CupRowName"), Is.EqualTo(new[] { "TEAM P5", "TEAM P9", "TEAM P1" }));
        }

        [Test]
        public void AFriendsCodeIsTypedInTheFoot_AWrongOneStaysThereToBeMended()
        {
            link.MyId = "mate2";
            CupsAnswer open = Cup("team_open");
            open.View.Card.Entry = 0;
            link.Said[""] = open;
            link.Said["join"] = No("code");
            screen.Open("", TEAMS);
            Assert.That(screen.Shown("CupCodeField"), Is.False);
            screen.Tap("CupCode");
            var field = screen.Modal.Q<UiLineEdit>("CupCodeField");
            Assert.That((screen.Shown("CupCodeField"), screen.Shown("CupHead"), screen.Shown("CupCode"), screen.Caption("CupAct"), screen.Caption("CupLeave")),
                Is.EqualTo((true, false, false, "JOIN", "BACK")));
            Assert.That(screen.Modal.Q<UiButton>("CupAct").Disabled, Is.True, "not before all six digits are there");
            field.Text = "10000";
            field.EmitTextChanged();
            Assert.That(screen.Modal.Q<UiButton>("CupAct").Disabled, Is.True);
            Now(Cup("team_two"));
            Assert.That((screen.Shown("CupCodeField"), screen.Shown("CupCode")), Is.EqualTo((false, false)), "he has a team now: no field any more");
            Now(open);
            Assert.That((screen.Shown("CupCodeField"), screen.Shown("CupCode")), Is.EqualTo((false, true)), "it does not come back by itself");
            // what the server says while he types builds nothing anew under his finger
            CupsAnswer more = Cup("team_open");
            more.Data["cup"] = ((GDict)more.Data["cup"]).Duplicate();
            ((GDict)more.Data["cup"])["n"] = 2L;
            more.View.Card.Entry = 0;
            screen.Tap("CupCode");
            field = screen.Modal.Q<UiLineEdit>("CupCodeField");
            field.Text = "100009";
            field.EmitTextChanged();
            Now(more);
            Assert.That((ReferenceEquals(screen.Modal.Q<UiLineEdit>("CupCodeField"), field), field.Text), Is.EqualTo((true, "100009")));
            screen.Tap("CupAct");
            Assert.That(link.Asked, Does.Contain("join 0 100009"));
            Assert.That((screen.Shown("CupCodeField"), screen.Modal.Q<UiLineEdit>("CupCodeField").Text, screen.Text("CupSub")),
                Is.EqualTo((true, "100009", "NO TEAM OF THIS CUP HAS THIS CODE.")));
            field = screen.Modal.Q<UiLineEdit>("CupCodeField");
            field.Text = "100001";
            field.EmitTextChanged();
            Assert.That(screen.Shown("CupSub"), Is.False, "the refusal goes with the next digit");
            link.Said["join"] = Cup("team_in");
            screen.Tap("CupAct");
            Assert.That(link.Asked, Does.Contain("join 0 100001"));
            Assert.That((screen.Shown("CupCodeField"), screen.Text("CupHead"), screen.Page.Tab), Is.EqualTo((false, "YOUR TEAM IS IN", CupsPage.WHO)));
        }

        [Test]
        public void WithAnEntryTheCodeIsAskedOnceMoreToo_AndBackLeavesTheField()
        {
            link.MyId = "mate2";
            link.Said[""] = Cup("team_open");
            link.Said["join"] = Cup("team_in");
            screen.Open("", TEAMS);
            screen.Tap("CupCode");
            screen.Tap("CupLeave");
            Assert.That((screen.Shown("CupCodeField"), screen.Shown("CupHead"), screen.Caption("CupAct"), screen.Shown("CupLeave")), Is.EqualTo((false, true, "MAKE A TEAM", false)));
            screen.Tap("CupCode");
            var field = screen.Modal.Q<UiLineEdit>("CupCodeField");
            Assert.That(field.Text, Is.Empty);
            field.Text = "100001";
            field.EmitTextChanged();
            screen.Tap("CupAct");
            Assert.That(screen.Words().Any(w => w.Contains("Your entry is 20 coins, each of the four pays his own.")), Is.True);
            Assert.That(link.Asked, Has.None.StartsWith("join"));
            screen.Tap("ConfirmOk");
            Assert.That(link.Asked, Does.Contain("join 20 100001"));
            Assert.That(screen.Text("CupHead"), Is.EqualTo("YOUR TEAM IS IN"));
        }

        [TestCase("team_next", "YOUR TEAM", "TEAM P5", "PLAY")]
        [TestCase("team_without", "YOUR TEAM", "TEAM P5", "")]
        public void HisTeamsMatchIsShownAsTeams(string moment, string left, string right, string act)
        {
            link.MyId = moment == "team_next" ? "mate1" : "mate4";
            link.Said[""] = Cup(moment);
            screen.Open("", TEAMS);
            Assert.That(screen.Modal.Q("CupVersus").Query<Label>().ToList().Select(l => l.text), Is.EqualTo(new[] { "FINAL", left, "VS", right }));
            Assert.That(screen.Shown("CupAct") ? screen.Caption("CupAct") : "", Is.EqualTo(act));
        }

        [Test]
        public void LeavingIsAskedOnceMore_AndARefusalIsSaidUnderHisState()
        {
            link.Said["leave"] = Cup("free_open");
            screen.Open("free_in");
            screen.Tap("CupLeave");
            Assert.That(link.Asked, Has.None.EqualTo("leave"));
            screen.Tap("ConfirmOk");
            Assert.That(link.Asked, Does.Contain("leave"));
            Assert.That(screen.Caption("CupAct"), Is.EqualTo("SIGN UP"));
            link.Said["join"] = No("full");
            screen.Tap("CupAct");
            Assert.That(screen.Text("CupSub"), Is.EqualTo(CupsRules.ErrorText(CupsRules.JOIN, "full", null, null)));
            link.Said[""] = Cup("free_open");
            screen.After(8);
            Assert.That(screen.Text("CupSub"), Does.StartWith("CHECK IN FROM"), "the refusal goes by itself");
        }

        [Test]
        public void CheckInIsOneTap()
        {
            link.NowMs = START - 14 * MIN;
            link.Said["check"] = Cup("free_checked");
            screen.Open("free_check");
            Assert.That(screen.Caption("CupAct"), Is.EqualTo("CHECK IN"));
            screen.Tap("CupAct");
            Assert.That(link.Asked, Does.Contain("check"));
            Assert.That(screen.Text("CupHead"), Is.EqualTo("CHECKED IN"));
        }

        // ------------------------------------------------------------------ what it shows

        [Test]
        public void AFreeCupsPageHasNoWordAboutMoney()
        {
            link.PaidShown = false;
            GDict list = Of("list");
            ((System.Collections.Generic.List<object>)list["list"]).RemoveRange(1, 2);
            link.ListSaid = new CupsAnswer { Ok = true, Data = list, List = CupsData.ListOf(list) };
            foreach (string moment in new[] { "free_open", "free_check", "free_next", "free_table", "free_over" })
            {
                screen.Open(moment);
                Assert.That(screen.Page.Tabs, Has.None.EqualTo(CupsPage.PRIZES));
                foreach (string tab in screen.Page.Tabs.ToList())
                {
                    screen.Page.ShowTab(tab);
                    foreach (string w in screen.Words())
                        foreach (string money in MONEY)
                            Assert.That(w.ToUpperInvariant(), Does.Not.Contain(money), moment + " " + tab);
                }
                Assert.That(screen.Find("CupPay"), Is.Null);
            }
        }

        [Test]
        public void ThePrizesFollowTheNumberOfPlayers_TheRulesSayWhatTheGameKeeps()
        {
            screen.Open("paid_in");
            Assert.That(screen.Page.Tab, Is.EqualTo(CupsPage.PRIZES));
            Assert.That(screen.Page.Tabs, Is.EqualTo(new[] { CupsPage.PRIZES, CupsPage.WHO, CupsPage.RULES }));
            var rows = screen.Modal.Query("CupPayRow").ToList();
            Assert.That(rows.Select(r => string.Join(" ", r.Query<Label>().ToList().Select(l => l.text))), Is.EqualTo(new[] { "1 82 94", "2 44 50" }));
            Assert.That(screen.Find("CupPayHead").Query<Label>().ToList().Select(l => l.text), Is.EqualTo(new[] { "PLACE", "7 PLAYERS", "8 PLAYERS" }));
            screen.Page.ShowTab(CupsPage.RULES);
            Assert.That(screen.Words(), Does.Contain("7 ENTRIES OF 20 COINS: 140. THE GAME KEEPS 14, THE REST IS PAID OUT."));
        }

        [Test]
        public void TheTableAndTheTreeStandOnTheirTab_HisRowIsTheBrightOne()
        {
            screen.Open("free_table");
            Assert.That(screen.Page.Tab, Is.EqualTo(CupsPage.WHO), "a cup that began opens on its table");
            Assert.That(screen.Texts("CupRowName"), Is.EqualTo(new[] { "PLAYER", "P1", "P2", "P3", "P4" }));
            Assert.That(screen.Texts("CupRowPoints"), Is.EqualTo(new[] { "POINTS", "3.5", "0.2", "0.0", "0.0" }));
            Assert.That(screen.Modal.Query<UiPanel>("CupRow").ToList().Select(r => ((StyleBoxFlat)r.Panel).BorderWidthLeft), Is.EqualTo(new[] { 6, 0, 0, 0 }));
            screen.Page.ShowTab(CupsPage.MINE);
            Assert.That(screen.Words(), Does.Contain("AGAINST P2").And.Contain("WON 5 : 2"));
            screen.Open("paid_third");
            Assert.That(screen.Modal.Query("CupRound").ToList().Select(c => c.Query("CupNode").ToList().Count), Is.EqualTo(new[] { 3, 1, 1 }), "the last one: the final");
            Assert.That(screen.Modal.Query("CupRound").ToList().Select(c => c.Query<UiPanel>("CupNodeMine").ToList().Select(p => ((StyleBoxFlat)p.Panel).BorderWidthLeft).ToArray()),
                Is.EqualTo(new[] { new[] { 5 }, new[] { 5 }, new[] { 5 } }), "his own boxes are the bright ones, the match for place 3 too");
            Assert.That(screen.Words(), Does.Contain("QUARTER-FINALS").And.Contain("SEMI-FINALS").And.Contain("FINAL").And.Contain("PLACE 3").And.Contain("FREE PASS"));
        }

        [TestCase("paid_lost", "SEE THE TREE")]
        [TestCase("paid_over", "SEE RESULT")]
        [TestCase("free_over", "SEE RESULT")]
        public void TheButtonToTheTableOrTheTreeIsThereOnlyWhileAnotherTabIsOpen(string sample, string word)
        {
            screen.Open(sample);
            Assert.That((screen.Page.Tab, screen.Shown("CupAct")), Is.EqualTo((CupsPage.WHO, false)), "what it opens is open: a press would do nothing");
            screen.Page.ShowTab(CupsPage.RULES);
            Assert.That((screen.Shown("CupAct"), screen.Caption("CupAct")), Is.EqualTo((true, word)));
            screen.Tap("CupAct");
            Assert.That((screen.Page.Tab, screen.Shown("CupAct")), Is.EqualTo((CupsPage.WHO, false)));
        }

        [Test]
        public void TheTwelveRulesAreNumbered()
        {
            screen.Open("free_in");
            screen.Page.ShowTab(CupsPage.RULES);
            Assert.That((screen.Modal.Query("CupLine").ToList().Count, screen.Modal.Query("CupRule").ToList().Count), Is.EqualTo((4, 12)), "how it goes first, then the twelve");
        }

        [Test]
        public void AFingerThatStartsOnACardARowOrABoxOfTheTreeMovesTheList()
        {
            foreach (string moment in new[] { "free_in", "free_table", "paid_third", "paid_in" })
            {
                screen.Open(moment);
                Moves("CupsCards");
                foreach (string tab in screen.Page.Tabs.ToList())
                {
                    screen.Page.ShowTab(tab);
                    Moves(tab == CupsPage.PRIZES ? "CupPay" : tab == CupsPage.WHO ? "CupWho" : tab == CupsPage.MINE ? "CupMine" : "CupRules");
                }
            }
        }

        /// <summary>Nothing below `list` keeps a finger to itself (UiScroll: such a drag would not move the list).</summary>
        void Moves(string list) => Assert.That(screen.Find(list).Query<VisualElement>().ToList()
            .Where(e => e.name != list && UiLayout.GetMouseFilter(e) == UiLayout.MOUSE_FILTER_STOP).Select(e => e.name), Is.Empty, list);

        // ------------------------------------------------------------------ his match

        [Test]
        public void FindMyMatchSaysItEveryFewSeconds_AndGoesToTheDoorByItself()
        {
            link.NowMs = START + 15 * MIN;
            link.Said["ready"] = Cup("free_run");
            screen.Open("free_run");
            Assert.That(screen.Caption("CupAct"), Is.EqualTo("FIND MY MATCH"));
            screen.Tap("CupAct");
            Assert.That(link.Asked.Count(a => a == "ready"), Is.EqualTo(1));
            Assert.That(screen.Page.Looking, Is.True);
            Assert.That(screen.Caption("CupLeave"), Is.EqualTo("STOP"));
            screen.After(CupsRules.READY_S + 0.1);
            Assert.That(link.Asked.Count(a => a == "ready"), Is.EqualTo(2));
            link.NowMs = View("free_next").Next.At;
            link.Said["ready"] = Cup("free_next");
            link.Said[""] = Cup("free_next");
            screen.After(CupsRules.READY_S + 0.1);
            Assert.That(link.Asked, Does.Contain("door P2 186"));
            Assert.That(CupsHooks.Played, Is.EqualTo(FREE));
            Assert.That((screen.Shown("CupAct"), screen.Text("CupHead"), screen.Caption("CupLeave")), Is.EqualTo((false, "WAITING FOR P2", "STOP")));
            screen.Tap("CupLeave");
            Assert.That(link.Asked[link.Asked.Count - 1], Is.EqualTo("leave the door"));
            Assert.That(CupsHooks.Played, Is.Empty);
            Assert.That(screen.Caption("CupAct"), Is.EqualTo("PLAY"));
        }

        static CupView View(string moment) => Cup(moment).View;

        [Test]
        public void StopEndsTheSearchForAMatch()
        {
            link.NowMs = START + 15 * MIN;
            link.Said["ready"] = Cup("free_run");
            screen.Open("free_run");
            screen.Tap("CupAct");
            screen.Tap("CupLeave");
            Assert.That(screen.Page.Looking, Is.False);
            Assert.That(link.Asked[link.Asked.Count - 1], Is.EqualTo("stop"), "the server hears it");
            link.Asked.Clear();
            screen.After(20);
            Assert.That(link.Asked, Is.EqualTo(new[] { "one" }));
            // the page closed while he waits says it too, once
            screen.Tap("CupAct");
            screen.Tap("Close");
            Assert.That(link.Asked.Count(a => a == "stop"), Is.EqualTo(1));
        }

        [Test]
        public void StopWorksWhileACallIsUnderWay_AndItsAnswerDoesNotTakeHimToTheDoor()
        {
            link.NowMs = START + 15 * MIN;
            screen.Open("free_run");
            link.Hold = true;
            screen.Tap("CupAct");
            System.Action<CupsAnswer> ready = link.StepDone;
            Assert.That(ready, Is.Not.Null, "the call is under way");
            screen.Tap("CupLeave");
            Assert.That(screen.Page.Looking, Is.False);
            Assert.That(link.Asked[link.Asked.Count - 1], Is.EqualTo("stop"));
            ready(Cup("free_next"));
            Assert.That(link.Door, Is.Empty);
            Assert.That(screen.Caption("CupAct"), Is.EqualTo("PLAY"));
        }

        [Test]
        public void PlayGoesToTheDoor_WhyNotIsSaid_AClosedPageLeavesIt()
        {
            link.NowMs = View("paid_won").Next.At + MIN;
            link.EnterSaid = LobbyOnline.CUP_GROUP;
            screen.Open("paid_won");
            screen.Tap("CupAct");
            Assert.That(screen.Text("CupSub"), Is.EqualTo(LobbyOnline.CUP_GROUP));
            Assert.That(CupsHooks.Played, Is.Empty);
            link.EnterSaid = "";
            screen.Tap("CupAct");
            Assert.That(link.Door, Is.EqualTo(View("paid_won").Next.Gid));
            Assert.That(CupsHooks.Played, Is.EqualTo(PAID));
            screen.Tap("Close");
            Assert.That(link.Door, Is.Empty);
            Assert.That(CupsHooks.Played, Is.Empty);
        }

        [Test]
        public void TheDoorThatClosedIsSaid_AndTheCupIsAskedForAgain()
        {
            link.NowMs = View("paid_won").Next.At;
            screen.Open("paid_won");
            screen.Tap("CupAct");
            link.Door = "";
            link.Asked.Clear();
            link.Said[""] = Cup("paid_lost");
            LobbyOnline.CupEnded("match_off", "ONLINE MATCHES ARE CLOSED.");
            Assert.That(screen.Text("CupSub"), Is.EqualTo("ONLINE MATCHES ARE CLOSED."));
            screen.After(1);
            Assert.That(link.Asked, Is.EqualTo(new[] { "one" }));
            Assert.That(screen.Text("CupHead"), Is.EqualTo("YOU ARE OUT"));
        }

        [Test]
        public void APageThatShowsACupKeepsItWhenTheListDoesNotCome()
        {
            link.ListSaid = No("net");
            screen.Open("paid_in");
            Assert.That((screen.Page.Cid, screen.Text("CupHead")), Is.EqualTo((PAID, "YOU ARE IN")));
            Assert.That(screen.Words(), Does.Not.Contain(CupsRules.NO_NET));
            Assert.That(link.Asked, Does.Not.Contain("leave the door"));
            link.ListSaid = Cups("list");
            link.Asked.Clear();
            screen.After(6);
            Assert.That(link.Asked, Does.Contain("list"), "it is asked for again by itself");
            Assert.That(screen.Page.Cid, Is.EqualTo(PAID));
            link.ListSaid = No("off", true);
            screen.After(61);
            Assert.That(screen.Words(), Does.Contain(CupsRules.NO_CUPS), "the cups are off: that is said");
        }

        [Test]
        public void AfterItsMatchTheCupsPageComesBack()
        {
            CupsHooks.Played = PAID;
            CupsHooks.Back(screen.Lobby);
            Assert.That(CupsHooks.Played, Is.Empty, "once");
            CupsHooks.Reopen(screen.Lobby, PAID);       // (what Back has the new lobby do as soon as it is on the screen)
            screen.Settle();
            Assert.That(screen.Page?.Cid, Is.EqualTo(PAID));
            screen.Lobby.Dialogs.Notice("A", "B");
            CupsHooks.Reopen(screen.Lobby, PAID);
            Assert.That(screen.Page, Is.Null, "not over a window that is open");
            VisualElement notice = screen.Modal;
            Assert.That((CupsHooks.AfterNotice(screen.Lobby, PAID, notice), screen.Page), Is.EqualTo((false, (CupsPage)null)), "he reads the notice of his match first");
            screen.Lobby.Dialogs.CloseModal();
            Assert.That(CupsHooks.AfterNotice(screen.Lobby, PAID, notice), Is.True);
            screen.Settle();
            Assert.That(screen.Page?.Cid, Is.EqualTo(PAID), "and then his cup");
            screen.Lobby.Dialogs.OpenPage("ANOTHER PAGE", false);
            Assert.That(CupsHooks.AfterNotice(screen.Lobby, PAID, notice), Is.True);
            Assert.That(screen.Page, Is.Null, "he went on to another page: his stays");
            screen.Lobby.Dialogs.CloseModal();
            CupsHooks.Played = CupsHooks.FOUND;
            CupsHooks.Back(screen.Lobby);
            CupsHooks.Reopen(screen.Lobby, "");         // (a match found again after the app was closed: its cup is the one he is in)
            screen.Settle();
            Assert.That(link.ListSaid.List.Find(c => c.Cid == screen.Page?.Cid)?.Mine, Is.True);
        }

        // ------------------------------------------------------------------ by itself, and still

        [Test]
        public void ThePageAsksAgainAsOftenAsTheMomentNeeds_AndIsNotBuiltAgainForTheSameWords()
        {
            link.NowMs = START + 15 * MIN;
            screen.Open("free_table");
            VisualElement table = screen.Find("CupWho");
            link.Asked.Clear();
            screen.After(CupsRules.RUN_S - 1);
            Assert.That(link.Asked, Is.Empty);
            GDict later = Of("free_table");
            later["now"] = START + 16 * MIN;
            link.Said[""] = With(later);
            screen.After(1.1);
            Assert.That(link.Asked, Is.EqualTo(new[] { "one" }));
            Assert.That(screen.Find("CupWho"), Is.SameAs(table), "only the server's clock went on");
            link.Said[""] = Cup("free_over");
            screen.After(CupsRules.RUN_S + 0.1);
            Assert.That(screen.Text("CupHead"), Is.EqualTo("YOU WON THE CUP"));
            Assert.That(screen.Page.Tab, Is.EqualTo(CupsPage.WHO), "his tab stays");
        }

        [Test]
        public void WhileNothingChangesNothingIsAllocated()
        {
            CupsPage page = screen.Open("free_in");
            page.Follow();
            Assert.That(() => page.Follow(), Is.Not.AllocatingGCMemory());
        }
    }
}
