// netarena lane, tests only: Assets/WolfArena/Tests/App/NetarenaHooksTests.cs (PlayMode, WolfArena.App.Tests).
// NetarenaHooks.Attach as TeamArenaNetEntry calls it, on an OnlineMatch still searching for a seat (its asks kept here,
// never answered: nothing leaves the machine) with the game's GameState over files in memory:
// - the player's controls, the match's view and the screens over the match on the match's object, wired to each other
//   and to the match's session; team_match's mode_id as the view's mode; the pause menu's QUIT MATCH question from the
//   view (online, counted or not);
// - the match's HUD (NewHud) made under the scene's entry and bound to the controls and the view, the stand-in controls
//   then muted (their switch stays on); no HUD: the stand-in controls stay on;
// - nothing without an entry or a match;
// - the match's session for the HUD (OnlineNetView) registered where the HUD looks Game.session up and pointed at the
//   match attached (no session before the WELCOME, nor once the match's scene is gone); the match's talk (OnlineTalk) on
//   the match, the session's talk and the match's PlayerIdOf (no talk room here: cloud.gd's answers out of a session);
//   the other fighters' puppets (OnlineFighters) on the match;
// - and with the room's word put into the session's view by hand (a client with no socket): round 1's fight counts the
//   match once in the profile (game.gd count_match), QUIT MATCH's record puts it in HISTORY as LEFT once (record_left),
//   a phone that joined in the fight counts and records nothing, the pick saves last_pick and the next panel opens on
//   it; the progress marks in the log.
// The pause menu itself (flow's PauseMenu in OnlineScreens' UI document) is not opened here: UI's PauseMenuTests cover
// the menu, TeamArenaNetSceneTests the online scene on the local match stack.
using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class NetarenaHooksTests
    {
        GameObject entryGo, matchGo;
        OnlineMatch match;
        OnlineControls stand;
        GameState game;
        MemoryStore files;
        LinesLog log;
        MatchHud hud;
        double tick;
        readonly List<GDict> asks = new List<GDict>();
        readonly MatchRoomMessage msg = new MatchRoomMessage();

        [SetUp]
        public void AMatchSearchingForASeat()
        {
            Services.Reset();
            files = new MemoryStore();
            log = new LinesLog();
            game = new GameState(files, new StillClock(), null, log);
            game.LoadAll();
            Services.Register<GameState>(game);
            entryGo = new GameObject("Team arena net entry (test)");
            matchGo = new GameObject("Online match (test)");
            match = matchGo.AddComponent<OnlineMatch>();
            asks.Clear();
            match.Begin(new MatchSearch((body, done) => asks.Add(body)), new NoNet(), (int)MatchMode.Duo, false);
            Assert.That(match.Session, Is.Not.Null);
            Assert.That(asks.Count, Is.EqualTo(1), "the seat asked for (never answered here)");
            stand = matchGo.AddComponent<OnlineControls>();
            stand.Session = match.Session;
            hud = new MatchHud();
            tick = 0;
        }

        [TearDown]
        public void NothingLeft()
        {
            NetarenaHooks.NewHud = null;
            if (matchGo != null)
                UnityEngine.Object.DestroyImmediate(matchGo);
            if (entryGo != null)
                UnityEngine.Object.DestroyImmediate(entryGo);
            Services.Reset();
        }

        OnlineArenaView Attach() => NetarenaHooks.Attach(entryGo.transform, match, stand, null, null);

        // the session's client and view (no socket: not a match url), the view bound to it, the room's tick the test's
        MatchView Joined(OnlineArenaView arena)
        {
            Assert.That(match.Session.Begin(new NoNet(), "", ""), Is.EqualTo(MatchConnect.BadUrl));
            match.Session.enabled = false;
            arena.TickClock = () => tick;
            arena.Bind();
            Assert.That(arena.View, Is.SameAs(match.Session.Client.View));
            return arena.View;
        }

        void DuoRoom(MatchView v)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 0, Team = 0, Mode = (byte)MatchMode.Duo,
                Map = MatchProtocol.MapCargoCage, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 4,
                Rounds = 5, RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100,
                GunMode = (byte)GunMode.Pick, Gun = MatchProtocol.None,
            };
            Assert.That(v.OnWelcome(in w, 0), Is.True);
            msg.Clear();
            msg.Type = RoomMsg.Roster;
            string[] names = { "WOLF", "MATE", "FOE1", "FOE2" };
            for (int i = 0; i < names.Length; i++)
                msg.Roster.Players[msg.Roster.Count++] = new MatchRosterPlayer
                {
                    Slot = (byte)i, Team = (byte)(i / 2), Flags = RosterFlags.Connected, Name = names[i], Outfit = "default",
                };
            Assert.That(v.OnMessage(msg, 0), Is.True);
        }

        void Round(MatchView v, MatchPhase phase, int round, uint start, uint end, uint fightStart = 0)
        {
            msg.Clear();
            msg.Type = RoomMsg.Round;
            msg.Round.Phase = (byte)phase;
            msg.Round.Round = (byte)round;
            msg.Round.PhaseStart = start;
            msg.Round.PhaseEnd = end;
            msg.Round.Teams = 2;
            msg.Round.LastWinner = MatchProtocol.None;
            msg.Round.Flags = RoundFlags.Zone;
            msg.Round.Gun = MatchProtocol.None;
            msg.Round.Picker = MatchProtocol.None;
            msg.Round.ZoneStartR = MatchQuant.ZoneR16(40);
            msg.Round.Stage2 = 90;
            msg.Round.FightStart = fightStart;
            Assert.That(v.OnMessage(msg, 0), Is.True);
        }

        long Matches() => GV.Int(game.Profile.Get("matches", 0L));

        long ModeMatches(string mode) => GV.Int(((GDict)((GDict)game.Profile.Get("modes")).Get(mode)).Get("matches", 0L));

        System.Collections.IList History() => (System.Collections.IList)game.Profile.Get("history");

        // ------------------------------------------------------------------ the wiring

        [Test]
        public void AttachPutsTheControlsTheViewAndTheScreensOnTheMatch()
        {
            game.TeamMatch = new GDict { { "size", 4L }, { "online", true }, { "mode_id", "squad" } };
            Transform madeUnder = null;
            NetarenaHooks.NewHud = t =>
            {
                madeUnder = t;
                return hud;
            };
            OnlineArenaView arena = Attach();
            Assert.That(arena, Is.Not.Null);
            Assert.That(arena.gameObject, Is.SameAs(matchGo));
            var controls = matchGo.GetComponent<MatchControls>();
            Assert.That(controls, Is.Not.Null);
            Assert.That(controls.Session, Is.SameAs(match.Session));
            Assert.That(controls.Switch, Is.SameAs(stand), "the stand-in controls' switch is the controls' too");
            Assert.That(controls.Arena, Is.SameAs(arena));
            Assert.That(arena.Session, Is.SameAs(match.Session));
            Assert.That(arena.Controls, Is.SameAs(controls));
            Assert.That(arena.ModeId, Is.EqualTo("squad"), "team_match's mode_id");
            Assert.That(arena.Mode, Is.EqualTo("squad"));

            var screens = matchGo.GetComponent<OnlineScreens>();
            Assert.That(screens, Is.Not.Null);
            Assert.That(arena.Screens, Is.SameAs(screens));
            Assert.That(screens.Entry, Is.SameAs(entryGo.transform));
            Assert.That(screens.PauseOpen, Is.False);
            Assert.That(screens.Menu, Is.Null, "made the first time the pause opens");
            screens.ClosePause();
            screens.Back();
            screens.AppPaused();
            Assert.That(screens.PauseOpen, Is.False, "nothing open: nothing to close, go back from or save");
            PauseMenu.QuitState q = screens.State();
            Assert.That(q.Mode, Is.EqualTo("squad"));
            Assert.That(q.Online, Is.True);
            Assert.That(q.Practice, Is.False);
            Assert.That(q.Counted, Is.False, "nothing counted before round 1's fight");

            Assert.That(madeUnder, Is.SameAs(entryGo.transform), "the HUD under the scene's entry");
            Assert.That(arena.Hud, Is.SameAs(hud));
            Assert.That(hud.Binds, Is.EqualTo(1));
            Assert.That(hud.BoundControls, Is.SameAs(controls), "the HUD drives the player through the controls");
            Assert.That(hud.BoundArena, Is.SameAs(arena));
            Assert.That(stand.Session, Is.Null, "the stand-in controls muted");
            Assert.That(stand.enabled, Is.True, "their switch stays on");
        }

        [Test]
        public void WithNoHudTheStandInControlsStayOn()
        {
            NetarenaHooks.NewHud = _ => null;
            OnlineArenaView arena = Attach();
            Assert.That(arena.Hud, Is.Null);
            Assert.That(stand.Session, Is.SameAs(match.Session));
            Assert.That(arena.ModeId, Is.EqualTo(""), "no team_match: the room's mode");
            Assert.That(arena.View, Is.Null, "no seat yet: no client");
        }

        [Test]
        public void TheMatchsSessionForTheHudIsRegisteredAndPointedAtTheMatch()
        {
            NetarenaHooks.NewHud = _ => null;
            OnlineArenaView arena = Attach();
            Assert.That(Services.TryGet(out IHudNetLink link), Is.True, "where the HUD looks Game.session up");
            Assert.That(link, Is.SameAs(NetarenaHooks.Net));
            Assert.That(NetarenaHooks.Net.Arena, Is.SameAs(arena), "pointed at the match attached");
            Assert.That(link.InSession, Is.False, "no seat yet: no WELCOME");
            DuoRoom(Joined(arena));
            Assert.That(link.InSession, Is.True);
            Assert.That(link.SessionMulti, Is.True, "a DUO");
            Assert.That(link.SessionRoster.Count, Is.EqualTo(4));
            var talk = matchGo.GetComponent<OnlineTalk>();
            Assert.That(talk, Is.Not.Null, "the match's talk on the match");
            Assert.That(NetarenaHooks.Net.Talk, Is.SameAs(talk), "the session's talk");
            Assert.That(talk.Arena, Is.SameAs(arena));
            Assert.That(talk.Net, Is.SameAs(NetarenaHooks.Net));
            Assert.That(talk.ServerRoom(), Is.EqualTo(""), "no seat: no server room to key the talk room with");
            Assert.That(arena.PlayerIdOf(1), Is.EqualTo(""), "the match's PlayerIdOf: the talk's (no id heard)");
            talk.Step();
            Assert.That(talk.InSession, Is.False, "no talk room (none registered: the Cloud's is TODO(lan))");
            Assert.That(link.SendChat("hello"), Is.EqualTo(OnlineNetView.OFF), "cloud.gd's answer out of a session");
            UnityEngine.Object.DestroyImmediate(matchGo);
            matchGo = null;
            Assert.That(link.InSession, Is.False, "the match's scene gone: no session");
            Assert.That(NetarenaHooks.Net.Talk, Is.Null, "nor its talk");
        }

        [Test]
        public void NothingWithoutAnEntryOrAMatch()
        {
            NetarenaHooks.NewHud = _ => hud;
            Assert.That(NetarenaHooks.Attach(null, match, stand, null, null), Is.Null);
            Assert.That(NetarenaHooks.Attach(entryGo.transform, null, stand, null, null), Is.Null);
            Assert.That(matchGo.GetComponent<MatchControls>(), Is.Null);
            Assert.That(matchGo.GetComponent<OnlineArenaView>(), Is.Null);
            Assert.That(matchGo.GetComponent<OnlineScreens>(), Is.Null);
            Assert.That(matchGo.GetComponent<OnlineFighters>(), Is.Null);
            Assert.That(hud.Binds, Is.EqualTo(0));
            Assert.That(stand.Session, Is.SameAs(match.Session));
        }

        [Test]
        public void TheOtherFightersPuppetsGoOnTheMatch()
        {
            NetarenaHooks.NewHud = _ => null;
            OnlineArenaView arena = Attach();
            var fighters = matchGo.GetComponent<OnlineFighters>();
            Assert.That(fighters, Is.Not.Null, "the other fighters' models (the capsules stay until CharacterModel is in)");
            Assert.That(fighters.Arena, Is.SameAs(arena));
        }

        // ------------------------------------------------------------------ the match counted, left, picked

        [Test]
        public void RoundOnesFightCountsTheMatchOnceAndQuitMatchRecordsItLeft()
        {
            game.TeamMatch = new GDict { { "size", 2L }, { "online", true }, { "mode_id", "duo" } };
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            var screens = (OnlineScreens)arena.Screens;
            MatchView v = Joined(arena);
            DuoRoom(v);
            Round(v, MatchPhase.Lobby, 0, 0, 0);
            Round(v, MatchPhase.Prep, 1, 0, 600);
            Assert.That(Matches(), Is.EqualTo(0L), "the PREP counts nothing");
            tick = 600;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(arena.Counted, Is.True);
            Assert.That(screens.State().Counted, Is.True, "QUIT MATCH now asks about a counted match");
            Assert.That(Matches(), Is.EqualTo(1L), "count_match: the totals");
            Assert.That(ModeMatches("duo"), Is.EqualTo(1L), "and the mode's numbers");
            tick = 700;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(Matches(), Is.EqualTo(1L), "once");

            screens.RecordLeft();
            Assert.That(GV.Truthy(game.LastResult.Get("left", false)), Is.True, "QUIT MATCH: LEFT");
            Assert.That(game.LastResult.Get("mode_id"), Is.EqualTo("duo"));
            Assert.That(GV.Truthy(game.LastResult.Get("team", false)), Is.True);
            Assert.That(History().Count, Is.EqualTo(1));
            Assert.That(((GDict)History()[0]).Get("result"), Is.EqualTo("left"));
            screens.RecordLeft();
            Assert.That(History().Count, Is.EqualTo(1), "recorded once");
            Assert.That(log.Lines, Has.Member("[LoneWolf] prep started"));
            Assert.That(log.Lines, Has.Member("[LoneWolf] match started"));
            Assert.That(log.Lines, Has.Member("[LoneWolf] match left"));
        }

        [Test]
        public void APhoneThatJoinedInTheFightCountsAndRecordsNothing()
        {
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            var screens = (OnlineScreens)arena.Screens;
            MatchView v = Joined(arena);
            DuoRoom(v);
            tick = 900;
            Round(v, MatchPhase.Fight, 1, 600, 600 + 110 * 60, 600);
            Assert.That(arena.Counted, Is.False);
            Assert.That(Matches(), Is.EqualTo(0L));
            screens.RecordLeft();
            Assert.That(game.LastResult.Count, Is.EqualTo(0), "nothing recorded");
            Assert.That(History().Count, Is.EqualTo(0));
            Assert.That(log.Lines, Has.No.Member("[LoneWolf] match left"));
        }

        [Test]
        public void APickSavesLastPickAndThePanelOpensOnIt()
        {
            game.Settings["last_pick"] = "sks";
            NetarenaHooks.NewHud = _ => hud;
            OnlineArenaView arena = Attach();
            MatchView v = Joined(arena);
            DuoRoom(v);
            Round(v, MatchPhase.Lobby, 0, 0, 0);
            Round(v, MatchPhase.Prep, 1, 0, 600);
            Assert.That(hud.Opened, Is.EqualTo(new[] { "sks" }), "the panel on the player's last pick");
            hud.Pick("smg");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("smg"));
            Assert.That(files.ReadText(GameState.SETTINGS_PATH), Does.Contain("\"smg\""), "save_settings");
            Assert.That(arena.PickedWeapon, Is.EqualTo("smg"), "the pick sent this PREP");
        }

        // ------------------------------------------------------------------ the fakes

        /// The match's HUD as the hooks and the view use it here: its binding, the pick panel (Pick: a gun chosen on it), the
        /// words over the match (Words: "ShowCenter <text>|<sub>", "ShowResult <title>|<sub>"; NetarenaEndTests' too).
        internal sealed class MatchHud : IHud
        {
            public int Binds;
            public readonly List<string> Words = new List<string>();
            public IPlayerControls BoundControls;
            public IArenaView BoundArena;
            public readonly List<string> Opened = new List<string>();
            Action<string> onPick;
            string picking = "";

            public event Action PausePressed;

            public void Press() => PausePressed?.Invoke();

            public void Pick(string id)
            {
                Action<string> cb = onPick;
                onPick = null;
                picking = "";
                cb?.Invoke(id);
            }

            public void Bind(IPlayerControls player, IArenaView arena)
            {
                Binds++;
                BoundControls = player;
                BoundArena = arena;
            }

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null)
            {
                Opened.Add(preselect);
                this.onPick = onPick;
                picking = "pick";
            }

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => picking = "watch";

            public void CloseWeaponPick()
            {
                onPick = null;
                picking = "";
            }

            public string WeaponPicking() => picking;
            public void ReloadLayout() { }
            public void ReleaseAll() { }
            public bool ControlsShown() => true;
            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") =>
                Words.Add("ShowCenter " + text + "|" + sub);
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") { }
            public void SkipRoundBanner() { }
            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") { }
            public string BreakStep() => "";
            public int BreakScore(bool mine) => 0;
            public void ShowResult(string title, string sub = "", float delay = -1f) => Words.Add("ShowResult " + title + "|" + sub);
            public string ResultTitle() => "";
            public bool ResultWon() => false;
            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") { }
            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
                string weaponIcon, bool headshot, bool mine, string verb = "") { }
            public void KnockBanner(string victimName) { }
            public void KillBanner(string victimName, bool headshot) { }
            public void OutBanner(string victimName, string cause) { }
            public string BannerKind() => "";
            public void ConfirmKill(Vector3 pos) { }
            public void Reveal(IFighterView f, float seconds = 2.5f) { }
            public void ShotHeard(IFighterView f) { }
            public void GunAlert(IFighterView f) { }
            public void Footstep(IFighterView f) { }
            public bool OnScreen(Vector3 p) => true;
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) { }
            public float ButtonDistance(Vector2 pos) => 999f;
            public float FireScale() => 1f;
            public string HitKind() => "";
            public Rect ScoreRect() => default;
            public string SpectateFriendState(IFighterView who) => "";
            public bool SpectateAddFriend() => false;
            public bool MatchOver { get; set; }
            public float TipsTime { get; set; }
            public int FeedLines { get; set; }
            public bool EditorMode { get; set; }
            public string SelectedId { get; set; } = "";
            public GDict Layout { get; } = new GDict();
            public Rect EditorPanel { get; set; }
        }

        /// No sockets: the session's client is made with a url no socket is opened for.
        sealed class NoNet : INetFactory
        {
            public IWebSocketPeer NewWebSocket() => throw new InvalidOperationException("WolfArena: no sockets in this test");
            public IUdpPeer NewUdp() => throw new InvalidOperationException("WolfArena: no sockets in this test");
        }

        /// user:// in memory.
        internal sealed class MemoryStore : IFileStore
        {
            readonly Dictionary<string, string> text = new Dictionary<string, string>(StringComparer.Ordinal);

            public string Root => "memory";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => text.ContainsKey(userPath);
            public string ReadText(string userPath) => text.TryGetValue(userPath, out string t) ? t : null;

            public byte[] ReadBytes(string userPath) =>
                text.TryGetValue(userPath, out string t) ? System.Text.Encoding.UTF8.GetBytes(t) : null;

            public bool WriteText(string userPath, string t)
            {
                if (t == null)
                    return false;
                text[userPath] = t;
                return true;
            }

            public bool WriteBytes(string userPath, byte[] data) =>
                data != null && WriteText(userPath, System.Text.Encoding.UTF8.GetString(data));

            public bool Rename(string fromUserPath, string toUserPath)
            {
                if (!text.TryGetValue(fromUserPath, out string t))
                    return false;
                text.Remove(fromUserPath);
                text[toUserPath] = t;
                return true;
            }

            public bool Remove(string userPath) => text.Remove(userPath);
            public string[] List(string userDirPath) => Array.Empty<string>();
        }

        internal sealed class StillClock : IClock
        {
            public long TicksMs => 1000;
            public long TicksUs => 1000000;
            public double UnixTime => 1.7e9;
            public long UnixMs => 1700000000000L;
        }

        /// The log's printed lines, as printed.
        internal sealed class LinesLog : ILog
        {
            public readonly List<string> Lines = new List<string>();
            public void Print(string line) => Lines.Add(line);
            public void Warn(string line) => Lines.Add("warn: " + line);
            public void Error(string line) => Lines.Add("error: " + line);
        }
    }
}
