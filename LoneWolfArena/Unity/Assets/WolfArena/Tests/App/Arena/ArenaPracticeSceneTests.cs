using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using static WolfArena.App.Tests.ArenaGolden;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (unity/arena STEP 1f): the Arena scene's TRAINING GROUND against the target dummy in the engine's own
    /// frame loop. The arena ticks first in each fixed step (Godot's tree: the arena, then its children), so the prep
    /// counts down one tick per step and ends on the tick it runs out; the fight stands the dummy at dummy_spot() on the
    /// world lane's map, its navigation baked (Godot's candidate in Goldens/Arena/dummy_spot.json "map", within the
    /// meshes' difference at an edge), before the dummy's own tick, and it stays there, still, while the clock counts the
    /// steps up. With a HUD (ArenaEntry.NewHud: the hud lane's once merged, a recording one here) the
    /// entry binds it to the player and the arena and attaches no temporary touch driver. The match's ambience starts
    /// with the arena and stops as it leaves (_exit_tree: OnDestroy, which only PlayMode sends), heard by a recording
    /// IAudio.
    /// </summary>
    public class ArenaPracticeSceneTests
    {
        ArenaEntry entry;
        bool audioSwapped;
        IAudio audioBefore;

        // No HUD (the temporary touch driver) unless a test sets one.
        [SetUp]
        public void NoHud() => ArenaEntry.NewHud = null;

        [TearDown]
        public void Restore()
        {
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
            if (!audioSwapped)
                return;
            audioSwapped = false;
            if (audioBefore != null)
            {
                Services.Register(audioBefore);
            }
            else
            {
                // Services has no single Unregister: the tests' reset (PLAN 2.2), as BootstrapHandOffTests does; the next
                // AppRoot.Start registers again.
                Services.Reset();
                AppRoot.ResetForTests();
                Pump.ResetForTests();
            }
        }

        IEnumerator LoadTheArenaScene()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            // ArenaEntry builds the match in its Start, before the scene's first frame is drawn
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
            }
        }

        static Vector3 GodotsSpot() => GodotSpace.ToUnity(G(((GDict)Load("dummy_spot.json")["map"])["spot"]));

        [UnityTest]
        public IEnumerator TheDummyStandsAtGodotsSpotWhenThePrepRunsOut()
        {
            yield return LoadTheArenaScene();
            var arena = entry.Arena;
            var bot = arena.Bot;
            Assert.That(entry.Hud, Is.Null, "no HUD yet");
            Assert.That(entry.Driver, Is.Not.Null, "the temporary touch driver drives the player");
            Assert.That(arena.Practice, Is.True, "the target dummy");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(bot.DisplayName, Is.EqualTo(Arena.DUMMY_NAME));
            Assert.That(bot.Frozen, Is.True);
            Near(bot.transform.localPosition, arena.Map.SpawnB, 1e-5f, "the dummy waits at spawn B");

            double left = arena.PrepLeft;
            yield return new WaitForFixedUpdate();
            Assert.That(arena.PrepLeft, Is.EqualTo(left - FighterMotion.Dt).Within(1e-12), "one tick of the prep per fixed step");
            // the prep's 15 s bake the map's navigation (dummy_spot() stands the dummy on it): a shortened prep waits for it
            float until = Time.realtimeSinceStartup + 30f;
            while (!arena.NavReady && Time.realtimeSinceStartup < until)
                yield return null;
            Assert.That(arena.NavReady, Is.True, "the navigation baked within 30 s");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            arena.PrepLeft = 2.5 * FighterMotion.Dt;             // (a test may shorten the prep): out on the third tick
            int ticks = 0;
            do
            {
                yield return new WaitForFixedUpdate();
                ticks++;
            } while (arena.Phase == ArenaPhase.Prep && ticks < 10);
            Assert.That(ticks, Is.EqualTo(3), "the fight on the tick the prep runs out");
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Vector3 spot = arena.DummySpot();
            Near(bot.transform.localPosition, spot, 1e-4f, "the dummy at dummy_spot(), its own tick after the placing");
            Vector3 godot = GodotsSpot();
            float apart = new Vector2(spot.x - godot.x, spot.z - godot.z).magnitude;
            Debug.Log("WolfArena test: the dummy stands " + ArenaGolden.Num(apart) + " m from Godot's spot on the map");
            Assert.That(apart, Is.LessThanOrEqualTo(0.35f), "Godot's candidate (within SPOT_ROOM of its spot)");
            Vector3 toPlayer = arena.Player.transform.localPosition - bot.transform.localPosition;
            toPlayer.y = 0f;
            Near(bot.transform.forward, toPlayer.normalized, 1e-5f, "facing the player at spawn A");
            Assert.That(bot.Frozen, Is.True, "it stands still");
            Assert.That(arena.Player.HoldFire, Is.False, "the player may fire");
            Assert.That(arena.TimeLeft, Is.EqualTo(Arena.ROUND_TIME), "round_time() until the fight's first tick");

            for (int i = 0; i < TicksPerSecond; i++)
                yield return new WaitForFixedUpdate();
            Assert.That(arena.Elapsed, Is.EqualTo(TicksPerSecond * FighterMotion.Dt).Within(1e-9), "a second of fixed steps");
            Assert.That(arena.TimeLeft, Is.EqualTo(arena.Elapsed), "the clock counts the practice time up");
            Assert.That(arena.MatchTime, Is.EqualTo(arena.Elapsed));
            Near(bot.transform.localPosition, spot, 1e-4f, "the dummy has not moved");
            Assert.That(bot.Motion.OnFloor, Is.True, "standing on the floor");
            Assert.That(arena.Counted, Is.False, "never counted");
        }

        [UnityTest]
        public IEnumerator AHudBindsThePlayerAndTheArenaInsteadOfTheTouchDriver()
        {
            RecordingHud hud = null;
            Transform madeUnder = null;
            ArenaEntry.NewHud = parent =>
            {
                madeUnder = parent;
                hud = new RecordingHud();
                return hud;
            };
            yield return LoadTheArenaScene();
            Assert.That(hud, Is.Not.Null, "the entry makes the HUD");
            Assert.That(madeUnder, Is.SameAs(entry.transform), "under the entry");
            Assert.That(entry.Hud, Is.SameAs(hud));
            Assert.That(entry.Arena.Hud, Is.SameAs(hud));
            Assert.That(hud.Binds, Is.EqualTo(1), "hud.bind(player, self)");
            Assert.That(hud.BoundPlayer, Is.SameAs(entry.Arena.Player));
            Assert.That(hud.BoundArena, Is.SameAs(entry.Arena));
            Assert.That(entry.Driver, Is.Null, "the HUD drives the player: no temporary touch driver");
            Assert.That(entry.GetComponent<TempTouchDriver>(), Is.Null);
            string open = "OpenWeaponPick " + entry.Arena.PreselectedPick() + " 14";      // (last_pick, "ar" on a new install)
            Assert.That(hud.Picks, Is.EqualTo(new[] { open }), "the prep's pick panel (combat lane)");
            string preselected = entry.Arena.PreselectedPick();

            entry.Arena.PrepLeft = 0.5 * FighterMotion.Dt;
            yield return new WaitForFixedUpdate();
            Assert.That(entry.Arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(hud.Picks, Is.EqualTo(new[] { open, "CloseWeaponPick" }),
                "no pick by the fight's start: closed, the preselected gun taken");
            Assert.That(entry.Arena.PickedWeapon, Is.EqualTo(preselected));
            Assert.That(hud.Centers, Is.EqualTo(new[] { "TRAINING GROUND|2|80|TARGET DUMMY: IT NEVER GOES DOWN" }),
                "the centre line as the fight starts");
        }

        [UnityTest]
        public IEnumerator TheMatchAmbienceStartsWithTheArenaAndStopsWithIt()
        {
            Services.TryGet(out audioBefore);
            var audio = new RecordingAudio();
            Services.Register<IAudio>(audio);
            audioSwapped = true;
            yield return LoadTheArenaScene();
            int n = audio.Calls.Count;
            Assert.That(n, Is.GreaterThanOrEqualTo(2));
            Assert.That(audio.Calls.Skip(n - 2), Is.EqualTo(new[] { "StopMusic", "PlayAmbience match_ambience -16" }),
                "_ready: the menu's music off, the match's ambience on");
            Assert.That(audio.Calls.Take(n - 2), Is.All.EqualTo("StopAmbience"),
                "before it, only an arena an earlier test left in the scene, leaving as this scene loads");
            // a new match: the scene again (the old arena leaves the tree, then the new one is ready)
            audio.Calls.Clear();
            var first = entry.Arena;
            yield return LoadTheArenaScene();
            Assert.That(first == null, Is.True, "the first arena is gone");
            Assert.That(audio.Calls, Is.EqualTo(new[] { "StopAmbience", "StopMusic", "PlayAmbience match_ambience -16" }),
                "_exit_tree: the old match's ambience off, then the new match's _ready");
        }

        static void Near(Vector3 actual, Vector3 expected, float within, string what)
        {
            Assert.That((actual - expected).magnitude, Is.LessThanOrEqualTo(within),
                what + ": " + actual.ToString("F6") + ", expected " + expected.ToString("F6"));
        }

        /// <summary>autoload/audio.gd as the arena calls it: each call as "Name sound volume_db".</summary>
        sealed class RecordingAudio : IAudio
        {
            public readonly List<string> Calls = new List<string>();

            static string Db(double db) => db.ToString(CultureInfo.InvariantCulture);

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) => Calls.Add("Play " + soundName + " " + Db(volumeDb));

            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
                Calls.Add("PlayAt " + soundName + " " + Db(volumeDb));

            public void PlayMusic(string soundName, double volumeDb = -3.0) => Calls.Add("PlayMusic " + soundName + " " + Db(volumeDb));
            public void StopMusic() => Calls.Add("StopMusic");
            public void DuckMusic(double db) => Calls.Add("DuckMusic " + Db(db));
            public void PlayAmbience(string soundName, double volumeDb = -10.0) => Calls.Add("PlayAmbience " + soundName + " " + Db(volumeDb));
            public void StopAmbience() => Calls.Add("StopAmbience");
        }

        /// <summary>A HUD that records what the practice calls (Bind, ShowCenter, ReloadLayout); anything else fails the test.</summary>
        sealed class RecordingHud : IHud
        {
            public int Binds;
            public int Reloads;             // ReloadLayout: apply_graphics, as the match starts and on each settings change
            public IPlayerControls BoundPlayer;
            public IArenaView BoundArena;
            public readonly List<string> Centers = new List<string>();
            public readonly List<string> Picks = new List<string>();      // the pick panel's opens and closes

            static Exception Unexpected(string member) => new AssertionException("the practice does not call IHud." + member + " yet");

            public event Action PausePressed { add { } remove { } }       // (the pause menu: STEP 2b)

            public void Bind(IPlayerControls player, IArenaView arena)
            {
                Binds++;
                BoundPlayer = player;
                BoundArena = arena;
            }

            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") =>
                Centers.Add(text + "|" + seconds.ToString(CultureInfo.InvariantCulture) + "|" + fsize.ToString(CultureInfo.InvariantCulture) + "|" + sub);

            public void ReloadLayout() => Reloads++;
            public void ReleaseAll() => throw Unexpected(nameof(ReleaseAll));
            public bool ControlsShown() => throw Unexpected(nameof(ControlsShown));
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") => throw Unexpected(nameof(ShowRoundBanner));
            public void SkipRoundBanner() => throw Unexpected(nameof(SkipRoundBanner));

            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") =>
                throw Unexpected(nameof(ShowBreak));

            public string BreakStep() => throw Unexpected(nameof(BreakStep));
            public int BreakScore(bool mine) => throw Unexpected(nameof(BreakScore));
            public void ShowResult(string title, string sub = "", float delay = -1f) => throw Unexpected(nameof(ShowResult));
            public string ResultTitle() => throw Unexpected(nameof(ResultTitle));
            public bool ResultWon() => throw Unexpected(nameof(ResultWon));

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) =>
                Picks.Add("OpenWeaponPick " + preselect + " " + seconds.ToString(CultureInfo.InvariantCulture));

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => throw Unexpected(nameof(WatchWeaponPick));

            public void CloseWeaponPick() => Picks.Add("CloseWeaponPick");
            public string WeaponPicking() => throw Unexpected(nameof(WeaponPicking));

            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") =>
                throw Unexpected(nameof(AddKillFeed));

            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName, string weaponIcon,
                bool headshot, bool mine, string verb = "") => throw Unexpected(nameof(AddTeamFeed));

            public void KnockBanner(string victimName) => throw Unexpected(nameof(KnockBanner));
            public void KillBanner(string victimName, bool headshot) => throw Unexpected(nameof(KillBanner));
            public void OutBanner(string victimName, string cause) => throw Unexpected(nameof(OutBanner));
            public string BannerKind() => throw Unexpected(nameof(BannerKind));
            public void ConfirmKill(Vector3 pos) => throw Unexpected(nameof(ConfirmKill));
            public void Reveal(IFighterView f, float seconds = 2.5f) => throw Unexpected(nameof(Reveal));
            public void ShotHeard(IFighterView f) => throw Unexpected(nameof(ShotHeard));
            public void GunAlert(IFighterView f) => throw Unexpected(nameof(GunAlert));
            public void Footstep(IFighterView f) => throw Unexpected(nameof(Footstep));
            public bool OnScreen(Vector3 p) => throw Unexpected(nameof(OnScreen));
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) => throw Unexpected(nameof(AddDamageDir));
            public float ButtonDistance(Vector2 pos) => throw Unexpected(nameof(ButtonDistance));
            public float FireScale() => throw Unexpected(nameof(FireScale));
            public string HitKind() => throw Unexpected(nameof(HitKind));
            public Rect ScoreRect() => throw Unexpected(nameof(ScoreRect));
            public string SpectateFriendState(IFighterView who) => throw Unexpected(nameof(SpectateFriendState));
            public bool SpectateAddFriend() => throw Unexpected(nameof(SpectateAddFriend));
            public bool MatchOver { get; set; }
            public float TipsTime { get; set; }
            public int FeedLines { get; set; }
            public bool EditorMode { get; set; }
            public string SelectedId { get; set; }
            public GDict Layout => throw Unexpected(nameof(Layout));
            public Rect EditorPanel { get; set; }
        }
    }
}
