// READY in the lobby (Lobby.Ready.cs, LobbyPlate's marks, LobbyRules; not in the Godot game): whom the team waits for, what a member's
// plate in PLAY's place says and does, the bell at a plate, the bell that comes, and PLAY's one question to the leader.
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI.Tests
{
    public sealed class LobbyReadyTests
    {
        // the online seam over the fake link: who leads, how many they are, and what was started
        sealed class Online : ILobbyOnline
        {
            public FakeSocialLink Link;
            public readonly List<string> Started = new List<string>();
            public string Searching = "";

            public string Start(Lobby lobby, string route, int size)
            {
                Started.Add(route);
                return "";
            }

            public string SearchKind() => Searching;
            public void CancelSearch() { }
            public double SearchElapsed() => 0.0;
            public string SearchStatus() => "";
            public void SearchPlayers(out int found, out int needed) => found = needed = 0;
            public GDict Group() => Link.Group;
            public void SetGroupMode(string mode, int size, bool duel) { }
            public int GroupPlayers() => Link.InGroup() ? Link.GroupMembers().Count : 1;
            public bool IsMember() => Link.InGroup() && !Link.IsGroupLeader();
            public string LeaderName() => "RAVI";
            public bool InRoom() => Link.InRoom();
            public bool DuelWaiting() => false;
            public bool CodeOpen() => false;
            public void SetCodeJoin(bool on) { }
            public VisualElement CodeRow(Lobby lobby, bool member) => null;
        }

        SocialTestKit kit;
        GameObject screen;
        Lobby view;
        SocialLobby social;
        Online online;

        string Me => kit.Link.MyId;
        static string Id(string seed) => SocialTestKit.Id(seed);

        [SetUp]
        public void Fresh()
        {
            kit = new SocialTestKit();
            LobbyHooks.ResetForTests();
            GameScenes.SceneIn = null;
            GameScenes.PendingNotice = null;
            GameMarks.ResetForTests();
            Loading.TopicForTest = "rounds";
            foreach (var pair in GameState.FIXED_SETTINGS)
                kit.Game.Settings[pair.Key] = pair.Value;
            Services.Register<ISceneFlow>(new FakeSceneFlow());
            Services.Register<AutoGraphics>(new AutoGraphics(kit.Game, null, () => 1) { Autotest = "unit" });
            online = new Online { Link = kit.Link };
            LobbyHooks.Online = online;
            view = new Lobby { Lineup = new Stage() };
            view.Ready(new Vector2(1280f, 720f));
            kit.Env.Env.PillPlace = null;
            kit.Env.Env.WardrobeOpen = null;
            kit.Env.Env.ShowLobby = null;
            social = SocialOnLobby.Build(view, kit.Game, kit.Link, kit.Env.Env);
            view.Process(1.0 / 60.0);
        }

        [TearDown]
        public void Drop()
        {
            SocialOnLobby.Leave(social);
            LobbyHooks.ResetForTests();
            GameMarks.ResetForTests();
            Loading.TopicForTest = "";
            if (screen != null)
                UnityEngine.Object.DestroyImmediate(screen);
            kit.Dispose();
        }

        /// <summary>The yard the mates stand in, without a picture (their plates find no place on it).</summary>
        sealed class Stage : ILineupStage
        {
            public int MemberCount { get; private set; }
            public void ShowMembers(IReadOnlyList<(string id, int slot, string bundle)> others) => MemberCount = others.Count;
            public void SyncLineup(bool on, bool force) { }
            public void StepLineup(double delta, bool groupShown) { }
            public void FrameMainView() { }

            public bool PlatePoints(string id, float r, IPanel panel, out Vector2 lifted, out Vector2 feet, out Vector2 rim)
            {
                lifted = feet = rim = Vector2.zero;
                return false;
            }
        }

        // The lobby on a screen: only there do the plates take their places in the row.
        void OnAScreen()
        {
            screen = new GameObject("LobbyReadyTests");
            UiRoot.Create(screen.transform, kit.Fonts).rootVisualElement.Add(view);
            view.style.width = 1280f;
            view.style.height = 720f;
            view.style.right = StyleKeyword.Auto;
            view.style.bottom = StyleKeyword.Auto;
            ScreenTree.LayOut(view);
        }

        // A team, its first one leads; those of `not` are not ready, those of `away` in another app.
        void Team(string not, string away, params string[] ids)
        {
            kit.Link.SetGroup("g1", ids.Select(i => (i == "me" ? Me : Id(i), i.ToUpperInvariant())).ToArray());
            foreach (object o in kit.Link.MemberList)
            {
                var m = (GDict)o;
                string name = GV.Str(m["name"]).ToLowerInvariant();
                if (not.Split(' ').Contains(name))
                    m["ready"] = false;
                if (away.Split(' ').Contains(name))
                    m["away"] = true;
            }
            kit.Link.FireGroup();
        }

        string Waited()
        {
            var ids = new List<string>();
            LobbyRules.WaitedFor(kit.Link.GroupMembers(), ids);
            return string.Join(" ", ids.Select(id => GV.Str(kit.Link.MemberList.Cast<GDict>().First(m => GV.Str(m["id"]) == id)["name"])));
        }

        [Test]
        public void TheTeamWaitsForThoseWhoAreNotReadyElseAMemberForTheLeader()
        {
            Team("", "", "me", "ann", "bob");
            Assert.That(Waited(), Is.EqualTo(""), "all are ready and this player leads: he waits for nobody");
            Team("ann bob", "", "me", "ann", "bob");
            Assert.That(Waited(), Is.EqualTo("ANN BOB"));
            Team("ann", "bob", "me", "ann", "bob");
            Assert.That(Waited(), Is.EqualTo("ANN"), "who is in another app hears no bell");
            Team("", "", "ann", "me", "bob");
            Assert.That(Waited(), Is.EqualTo("ANN"), "everybody is ready: the leader's turn");
            Team("bob", "", "ann", "me", "bob");
            Assert.That(Waited(), Is.EqualTo("BOB"));
            Team("me", "", "ann", "me", "bob");
            Assert.That(Waited(), Is.EqualTo(""), "they wait for this player");
            Team("", "ann", "ann", "me", "bob");
            Assert.That(Waited(), Is.EqualTo(""));
            LobbyRules.WaitedFor(null, new List<string>());
        }

        [Test]
        public void EachPlateShowsItAndTheBellRingsForTheOneItStandsAt()
        {
            OnAScreen();
            Team("ann", "bob", "me", "ann", "bob");
            view.Process(0.3);
            Assert.That(view.LineupOn, Is.True, "the row stands");
            LobbyPlate ann = view.MemberPlates[Id("ann")], bob = view.MemberPlates[Id("bob")];
            Assert.That((ann.Ready, ann.Waited, bob.Ready, bob.Waited), Is.EqualTo((false, true, false, false)));
            Assert.That(view.HeroPlate.Ready, Is.True);
            float with = ann.Size.x;
            UiButton bell = ann.Bell;
            Assert.That(bell, Is.Not.Null);
            Assert.That(UiLayout.IsVisible(bell), Is.True);
            Assert.That(bell.style.width.value.value, Is.GreaterThanOrEqualTo(UiKit.TOUCH_MIN));
            Assert.That(bob.Bell, Is.Null);

            bell.EmitPressed();
            Assert.That(kit.Link.Bells, Is.EqualTo(new[] { Id("ann") }));
            kit.Link.BellWait = 9.0;
            bell.EmitPressed();
            Assert.That(kit.Link.Bells.Count, Is.EqualTo(1), "one in ten seconds");

            Team("", "", "me", "ann", "bob");
            Assert.That((ann.Ready, ann.Waited, bob.Ready), Is.EqualTo((true, false, true)));
            Assert.That(UiLayout.IsVisible(ann.Bell), Is.False);
            Assert.That(ann.Size.x, Is.EqualTo(with - LobbyPlate.BELL_W).Within(0.01f), "the plate is as wide as before");
            online.Searching = "group";
            Team("ann", "", "me", "ann");
            Assert.That(ann.Waited, Is.False, "the search runs: nobody is waited for");
        }

        [Test]
        public void AMembersPlateSaysReadyAndATapChangesIt()
        {
            Team("", "", "ravi", "me");
            view.Process(0.3);
            Assert.That(UiLayout.IsVisible(view.WaitLeader), Is.True);
            Assert.That(UiLayout.IsVisible(view.StartButton), Is.False);
            Assert.That(view.WaitLabel.text, Is.EqualTo("WAITING FOR RAVI TO START"));
            Assert.That(Painted(), Is.EqualTo(("READY", UiKit.ACCENT)));
            view.ReadyButton.EmitPressed();
            Assert.That(kit.Link.Ready, Is.False);
            Assert.That(view.WaitLabel.text, Is.EqualTo("TAP WHEN YOU ARE READY"));
            Assert.That(Painted(), Is.EqualTo(("NOT READY", UiKit.TEXT)));
            view.ReadyButton.EmitPressed();
            Assert.That(kit.Link.Ready, Is.True);
            Team("", "", "me", "ravi");
            view.Process(0.3);
            Assert.That(UiLayout.IsVisible(view.WaitLeader), Is.False, "the leader has PLAY");
        }

        (string, Color) Painted()
        {
            var ci = new RecordingCanvas { Size = new Vector2(240f, 86f) };
            view.PaintReady(ci);
            string word = (string)ci.Calls.Find(c => c.Op == "draw_string")["text"];
            return (word, (Color)ci.Calls.Find(c => c.Op == "draw_colored_polygon")["color"]);
        }

        [Test]
        public void APageOverTheLobbyPausesIt()
        {
            Team("", "", "ravi", "me");
            view.Process(0.3);
            Assert.That(kit.Link.Paused, Is.False);
            view.Dialogs.Notice("A NOTICE", "Nothing to do with it.");
            view.Process(0.3);
            Assert.That(kit.Link.Paused, Is.False, "a small window is no other page");
            view.Dialogs.CloseModal();
            view.OpenSettings();
            view.Process(0.3);
            Assert.That(kit.Link.Paused, Is.True);
            view.FindSettings().ClosePanel();
            view.Process(0.3);
            Assert.That(kit.Link.Paused, Is.False);
        }

        [Test]
        public void ABellThatComesSaysWhoWaits()
        {
            Team("", "", "ravi", "me");
            kit.Link.FireBell(Id("ravi"));
            Assert.That(view.Q<Label>("ToastText")?.text, Is.EqualTo("RAVI IS WAITING FOR YOU"));
        }

        [Test]
        public void PlayAsksOnceAndNeverHoldsTheMatchUp()
        {
            kit.Game.Mode = "lonewolf";
            kit.Game.TeamSize = 2;
            Team("ann", "", "me", "ann");
            view.PressStart();
            Assert.That(online.Started, Is.Empty);
            Assert.That(view.Dialogs.Modal.Q<Label>("ReadyText").text, Is.EqualTo("ANN is not ready yet."));
            view.Dialogs.Modal.Q<UiButton>("ReadyRing").EmitPressed();
            Assert.That(view.Dialogs.Modal, Is.Null);
            Assert.That(kit.Link.Bells, Is.EqualTo(new[] { Id("ann") }));
            view.PressStart();
            Assert.That(view.Dialogs.Modal, Is.Null, "the same one is still not ready: asked once");
            Assert.That(online.Started.Count, Is.EqualTo(1));

            Team("ann bob", "", "me", "ann", "bob");
            view.PressStart();
            Assert.That(view.Dialogs.Modal.Q<Label>("ReadyText").text, Is.EqualTo("ANN and BOB are not ready yet."), "another one: asked again");
            view.Dialogs.Modal.Q<UiButton>("ReadyStart").EmitPressed();
            Assert.That(online.Started.Count, Is.EqualTo(2));
            Team("", "", "me", "ann", "bob");
            view.PressStart();
            Assert.That(online.Started.Count, Is.EqualTo(3), "all are ready: no question");
        }
    }
}
