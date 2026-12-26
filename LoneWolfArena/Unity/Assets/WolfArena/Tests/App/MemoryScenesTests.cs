// PlayMode: what the game's own scenes hold in memory, by Unity's count: the lobby as the game starts, a SQUAD match with its
// HUD, the lobby after it. A phone short of memory (App's PhoneHost: 4 GB or less, or one that got a warning) holds in each
// what that scene uses and not what the one before it used: no lobby pictures and music in a match, no HUD icons, map pictures,
// fight sounds and other fighters' outfits in the lobby. The sizes go to the test's output (MEMORY lines).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class MemoryScenesTests
    {
        string folder;
        Func<int> memoryMb;
        Func<bool> fighting;
        Action<Lobby> backInLobby;

        static void ResetServices()
        {
            PhoneHost.ResetForTests();
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
        }

        [SetUp]
        public void Fresh()
        {
            ResetServices();
            memoryMb = PhoneHost.MemoryMb;
            fighting = PhoneHost.Fighting;
            backInLobby = LobbyHooks.BackInLobby;
            LobbyHooks.BackInLobby = null;      // (the online side's hooks keep a lobby until the app's Pump serves it: none runs here)
            UiKit.NewScene();
            Login.ForgetPictures();
            UiKit.ForgetPictures();
            CharacterModel.ForgetOutfits();
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            PhoneHost.MemoryMb = memoryMb;
            PhoneHost.Fighting = fighting;
            LobbyHooks.BackInLobby = backInLobby;
            Scene now = SceneManager.GetActiveScene();
            SceneManager.SetActiveScene(SceneManager.CreateScene("MemoryScenesTests.Empty"));
            yield return SceneManager.UnloadSceneAsync(now);
            ResetServices();
            if (folder != null)
                PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        sealed class Flow : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneManager.GetActiveScene().name;
        }

        /// What is in memory now: each picture, mesh and loaded sound with its size.
        sealed class Held
        {
            readonly Dictionary<int, (string kind, string name, long bytes)> each = new Dictionary<int, (string, string, long)>();

            public static Held Now()
            {
                var h = new Held();
                h.Add<Texture>("pictures", o => true);
                h.Add<Mesh>("meshes", o => true);
                h.Add<AudioClip>("sounds", o => o.loadState == AudioDataLoadState.Loaded);
                return h;
            }

            void Add<T>(string kind, Func<T, bool> loaded) where T : Object
            {
                foreach (T o in Resources.FindObjectsOfTypeAll<T>())
                    if (loaded(o))
                        each[o.GetInstanceID()] = (kind, o.name, Profiler.GetRuntimeMemorySizeLong(o));
            }

            public double Mb(string kind) => each.Values.Where(e => e.kind == kind).Sum(e => e.bytes) / 1048576.0;

            public double Total => Mb("pictures") + Mb("meshes") + Mb("sounds");

            public IEnumerable<string> Names(string kind) => each.Values.Where(e => e.kind == kind).Select(e => e.name).Distinct().OrderBy(n => n, StringComparer.Ordinal);

            public string Line() => string.Join(" + ", new[] { "pictures", "meshes", "sounds" }.Select(k => k + " " + F(Mb(k)))) + " = " + F(Total) + " MB";

            /// The names that `this` has and `other` has not.
            public IEnumerable<string> NamesBeyond(Held other, string kind) => Names(kind).Except(other.Names(kind));

            /// The biggest of what `this` has and `other` has not.
            public string Beyond(Held other)
            {
                var s = new StringBuilder();
                foreach (var one in each.Where(e => !other.each.ContainsKey(e.Key)).Select(e => e.Value).GroupBy(e => e.kind + " " + e.name)
                             .Select(g => (name: g.Key, sum: g.Sum(e => e.bytes))).OrderByDescending(g => g.sum).Take(25))
                    s.Append("\n    " + F(one.sum / 1048576.0) + " MB  " + one.name);
                return s.ToString();
            }

            static string F(double mb) => mb.ToString("0.0", CultureInfo.InvariantCulture);
        }

        static IEnumerator Until(Func<bool> done, string what)
        {
            float until = Time.realtimeSinceStartup + 40f;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what);
                yield return null;
            }
        }

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
                yield return null;
        }

        /// The lobby of a player who has no name yet: it asks for one by itself, and its text field has the focus (UI Toolkit's focus
        /// kept that field, and with it the whole lobby, in the match after it).
        static IEnumerator OpenLobby()
        {
            yield return SceneManager.LoadSceneAsync(SceneNames.Lobby, LoadSceneMode.Single);
            LobbyEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<LobbyEntry>()) != null && entry.View != null, "the lobby is built");
            yield return Until(() => entry.View.Q<UiLineEdit>("NameEdit") is UiLineEdit name && name.HasFocus, "the name is asked for");
            yield return Frames(30);
        }

        /// A SQUAD match offline, as TRAINING GROUND makes it, up to its fight.
        static IEnumerator OpenMatch(GameState game)
        {
            game.TeamMatch = TeamRules.OfflineMatch(4, "training", 0, "ME", "desert");
            yield return SceneManager.LoadSceneAsync(SceneNames.TeamArena, LoadSceneMode.Single);
            TeamArenaEntry entry = null;
            yield return Until(() => (entry = Object.FindAnyObjectByType<TeamArenaEntry>()) != null && entry.Arena != null, "the match is built");
            Assert.That(entry.Hud, Is.Not.Null, "the game's own HUD");
            entry.Arena.PrepLeft = 0.05;
            yield return Until(() => entry.Arena.Phase == ArenaPhase.Fight, "the fight starts");
            entry.Arena.Player.Invulnerable = true;
            yield return Frames(60);
        }

        /// What a phone does once a scene is up: with 4 GB or less by itself, in the scene's first frame (its sounds once they have
        /// rung out); with more as the system warns that its memory runs out.
        static IEnumerator LetGo(PhoneHost host, bool small)
        {
            if (small)
            {
                yield return new WaitForSecondsRealtime((float)PhoneHost.SOUNDS_S + 0.5f);
                host.Step(PhoneHost.SOUNDS_S);      // (a slow machine's frames count for a second at most)
            }
            else
            {
                host.Step(MemoryTrim.GAP_S);
                host.Life.MemoryLow();
            }
            yield return Frames(30);
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EachSceneHoldsWhatItUsesAndNotWhatTheOneBeforeItUsed([Values(2800, 5600)] int mb)
        {
            bool small = mb <= PhoneHost.SMALL_PHONE_MB;
            folder = PlatformTestKit.NewFolder();
            UiServices.Register();
            Services.Register<ISceneFlow>(new Flow());
            var game = new GameState(new FileStore(folder, new Log()), null, null, null);
            game.LoadAll();
            game.Profile["bundle"] = "desert";
            Assert.That(game.Profile["name_set"], Is.False, "a new player");
            Services.Register(game);
            Game.Audio.Register();
            PhoneHost.MemoryMb = () => mb;
            PhoneHost.Fighting = () => false;       // (what goes is looked at here; that no sweep comes into a fight: PhoneHostTests)
            PhoneHost host = PhoneHost.Ensure(new PhoneHostTests.TestClock(), null, new PhoneHostTests.TestPhone());

            yield return Resources.UnloadUnusedAssets();
            Held before = Held.Now();               // (a closed screen of another test may still hold something: not this game's)
            yield return OpenLobby();
            Held first = Held.Now();
            Say(mb, "the lobby as the game starts", first);
            Assert.That(first.Names("sounds"), Does.Contain("lobby_music"));
            // pages that the player opened and closed again: the name cards of the profile, the cards of the outfits
            for (int i = 1; i <= 12; i++)
                Assert.That(UiKit.Texture("banners/banner_" + i + ".png") != null, Is.True);
            foreach (string outfit in new[] { "default", "desert", "neon", "shadow", "royal", "wolf" })
                Assert.That(UiKit.Texture("bundle_" + outfit + ".png") != null, Is.True, outfit);
            Say(mb, "the lobby with two pages looked at", Held.Now());

            for (int n = 1; n <= 2; n++)
            {
                yield return OpenMatch(game);
                if (n == 1)
                    Say(mb, "a SQUAD match", Held.Now());
                yield return LetGo(host, small);
                Held match = Held.Now();
                Say(mb, "match " + n, match);
                Assert.That(match.NamesBeyond(before, "pictures").Where(OfThePages), Is.Empty, "the lobby's pictures in a match");
                Assert.That(match.Names("pictures"), Does.Contain("weapon_ar").And.Contain("badge_elim"), "the HUD's stay");
                Assert.That(match.NamesBeyond(before, "sounds"), Has.No.Member("lobby_music"));
                Assert.That(match.Names("sounds"), Does.Contain("ar_shot (stereo)"));

                yield return OpenLobby();
                yield return LetGo(host, small);
                Held lobby = Held.Now();
                Say(mb, "the lobby after match " + n, lobby);
                string more = " more than as the game started:" + lobby.Beyond(first);
                Assert.That(lobby.NamesBeyond(before, "pictures"), Has.No.Member("badge_elim").And.No.Member("weapon_lever"), "the HUD's icons in the lobby");
                Assert.That(lobby.NamesBeyond(before, "pictures"), Has.No.Member("wall_grime").And.No.Member("floor_hatch"), "the map's pictures in the lobby");
                Assert.That(lobby.NamesBeyond(first, "sounds").Where(NoClick), Is.Empty, "a match's sounds in the lobby");
                Assert.That(lobby.Names("sounds"), Does.Contain("lobby_music"));
                Assert.That(lobby.NamesBeyond(before, "meshes").Where(m => m.StartsWith("Character ", StringComparison.Ordinal)
                    && !m.StartsWith("Character desert", StringComparison.Ordinal)), Is.Empty, "the other fighters' outfits in the lobby");
                Assert.That(lobby.Mb("pictures") - first.Mb("pictures"), Is.LessThan(6.0), "MB of pictures" + more);
                Assert.That(lobby.Mb("meshes") - first.Mb("meshes"), Is.LessThan(8.0), "MB of meshes" + more);
            }
        }

        /// Not one of the menus' clicks, a few KB each, which a match's own menus make too: they stay.
        static bool NoClick(string sound) => !sound.StartsWith("ui_", StringComparison.Ordinal);

        static bool OfThePages(string picture) => picture.StartsWith("banner_", StringComparison.Ordinal) || picture.StartsWith("bundle_", StringComparison.Ordinal)
            || picture == "logo" || picture == "keyart_clean" || picture == "duel" || picture == "squad" || picture == "practice" || picture == "bay"
            || picture == "counter";

        static void Say(int mb, string when, Held held) => TestContext.WriteLine("MEMORY a phone with " + mb + " MB, " + when + ": " + held.Line());
    }
}
