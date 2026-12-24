// The LAN duel, tests only (PlayMode): a whole 1 vs 1 of PLAY WITHOUT INTERNET with both phones' arenas in one process, in
// the engine's own frame loop (the players' and the other phones' fighters' own FixedUpdate and LateUpdate, the engine's
// physics, the characters' own animation graphs), joined by a wire in memory that bunches, delays, turns round and loses
// states as a busy Wi-Fi does (seeded). Nothing leaves the process: no socket, no relay.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using T = WolfArena.Core.Rules.Character.CharacterAnimTree;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode: two phones play a whole duel (first to two rounds) and each sees the other play. In round 1 the host's player,
    /// in round 2 the guest's runs, sprints, crouches, lies down, aims, shoots, reloads, jumps, heals, throws a frag, puts a
    /// wall down and takes the sidearm: the other phone's fighter does each of it there (its character's legs, height,
    /// weapon and hands, its hit places with it) within a moment, where its phone has it. Then the two run into each other:
    /// neither is ever drawn or stands inside the other on either phone, beyond the Godot game's own limits for two phones
    /// (tests/collide_check.gd SHOW_MAX, MEET_MAX). The host then shoots the guest where it sees it: the rounds and the match
    /// end alike on both phones. Everything not seen is told in one failure.
    /// </summary>
    public class LanDuelSceneTests
    {
        const double Dt = FighterMotion.Dt;
        const float FightFrame = (float)(2.0 * Dt), WaitFrame = (float)(4.0 * Dt);     // a cheap phone's 30 frames a second; nothing to see
        const double LongestS = 900.0;                                      // the whole duel's real time on a busy machine
        const float ShowMax = 0.12f, MeetMax = 0.15f;                       // tests/collide_check.gd (Godot a404eb58)
        // A state that comes 130 ms late, or never, just as the two meet lets them run on into each other for a few pictures, and they
        // part again at once: forty other wires gave 0.34 m at the least (at the speeds of before), sixteen that were timed 0.17 s at most.
        const float PartIn = 0.3f, NeverUnder = 0.25f;
        static float Touching => (float)(2.0 * FighterMotion.StanceRadius(Stance.Stand));
        const int Trail = 40;                                               // frames: how long ago a phone's player was where it is seen
        static readonly Vector3 GuestsArena = new Vector3(0f, 0f, 400f);    // (out of the reach of the host's phone's shots and frags)

        /// <summary>The test's clock, both phones' (FighterBase.Clock): a tick more before every tick.</summary>
        [DefaultExecutionOrder(-10000)]
        sealed class Beat : MonoBehaviour
        {
            public double Now = 100.0;
            void FixedUpdate() => Now += Dt;
        }

        /// <summary>The network's turn in a frame, after its ticks.</summary>
        sealed class Wire : MonoBehaviour
        {
            public End[] Ends;

            void Update()
            {
                foreach (End e in Ends)
                    e.Pump();
            }
        }

        /// <summary>After both fighters of a frame are drawn (the effects' runner alone comes later: EffectFramesTests).</summary>
        [DefaultExecutionOrder(EffectsRunner.ORDER - 1)]
        sealed class Eyes : MonoBehaviour
        {
            public Action Look;
            void LateUpdate() => Look();
        }

        /// <summary>One phone's end of the wire: what the other end sends comes in as late as the wire has it.</summary>
        sealed class End : ISession
        {
            sealed class Message
            {
                public double Due;
                public long Seq, SentMs;
                public string Kind, Json;       // an event; Kind null: a state
                public float[] State;
            }

            readonly List<Message> inbox = new List<Message>();
            readonly System.Random random;
            readonly string name;
            long sent;
            int states;

            public End(bool host, string name)
            {
                IsHost = host;
                this.name = name;
                MyId = new string(host ? 'a' : 'b', 32);
                random = new System.Random(host ? 22 : 12);
            }

            public End Other;
            public int Lost, Late;

            public bool InSession { get; private set; } = true;
            public bool IsHost { get; }
            public bool Local => true;
            public string MyId { get; }
            public GDict Opponent => new GDict { { "id", Other.MyId }, { "name", Other.name }, { "bundle", "default" } };
            public List<object> Queue { get; } = new List<object>();
            public bool Resumed => false;
            public GDict ResumeNote { get; } = new GDict();
            public string LastEndReason { get; private set; } = "";
            public List<object> RejoinNotice { get; } = new List<object>();
            public double StateInterval => 0.05;
            public long LastStateSentMs { get; private set; } = -1;
            public long PeerRtt => 60;
            public long RelayRtt => -1;

            public event Action<string, List<object>> EventReceived;
            public event Action<float[]> StateReceived;
            public event Action<string> SessionEnded;
#pragma warning disable 0067
            public event Action<string, bool> PeerAwayChanged;              // (nobody goes away or talks here)
            public event Action<string, string, bool> ChatFrom;
            public event Action<long, string> StickerFrom;
#pragma warning restore 0067

            public void SendEvent(string kind, List<object> data = null)
            {
                if (InSession)
                    Post(new Message { Kind = kind, Json = GodotJson.Stringify(data ?? new List<object>()) }, 0.03);
            }

            // a state takes 10 to 40 ms; every 17th 130 ms more (it comes in after two newer ones, or with them), every 23rd none
            public bool SendState(float[] state)
            {
                if (!InSession)
                    return false;
                states++;
                double takes = 0.01 + 0.03 * random.NextDouble();
                if (states % 23 == 0)
                {
                    Lost++;
                    return true;
                }
                if (states % 17 == 0)
                {
                    Late++;
                    takes += 0.13;
                }
                Post(new Message { State = (float[])state.Clone() }, takes);
                return true;
            }

            void Post(Message m, double takes)
            {
                double now = FighterBase.Clock();
                m.Due = now + takes;
                m.SentMs = (long)(now * 1000.0);
                m.Seq = ++sent;
                Other.inbox.Add(m);
            }

            public void Pump()
            {
                while (true)
                {
                    Message next = null;
                    foreach (Message m in inbox)
                    {
                        if (m.Due <= FighterBase.Clock() && (next == null || m.Due < next.Due || (m.Due == next.Due && m.Seq < next.Seq)))
                            next = m;
                    }
                    if (next == null)
                        return;
                    inbox.Remove(next);
                    if (!InSession)
                        continue;
                    if (next.Kind == null)
                    {
                        LastStateSentMs = next.SentMs;
                        StateReceived?.Invoke(next.State);
                    }
                    else if (next.Kind == "bye")
                        End_("left");
                    else if (EventReceived != null)
                        EventReceived(next.Kind, (List<object>)GodotJson.ParseString(next.Json));
                    else
                        Queue.Add(new List<object> { next.Kind, GodotJson.ParseString(next.Json) });
                }
            }

            public void EndSession(string reason = "left")
            {
                if (!InSession)
                    return;
                Post(new Message { Kind = "bye" }, 0.03);
                End_(reason);
            }

            void End_(string reason)
            {
                InSession = false;
                LastEndReason = reason;
                SessionEnded?.Invoke(reason);
            }

            public bool Rejoining() => false;
            public void Rejoined() { }

            public long MatchSeed(string what)
            {
                long h = 1469598103934665603L;
                foreach (char c in what)
                    h = unchecked((h ^ c) * 1099511628211L);
                return h;
            }

            public void NoteMatch(bool counted, long mine, long theirs, string mode, long roundOn = 0, string picks = "", string modeId = "lonewolf") { }
            public void MatchRecorded() { }
            public bool AppPaused() => false;
            public bool ResumeAllowed() => false;
            public long MatchPing() => InSession ? PeerRtt : -1;
            public string LinkTag() => "LOCAL";
            public string SendChat(string text, bool teamOnly = false) => "OFF";
            public string SendQuick(long id, bool teamOnly = false) => "OFF";
            public string SendSticker(long id) => "OFF";
        }

        sealed class Flow : ISceneFlow
        {
            public void GotoLogin() { }
            public void GotoLobby() { }
            public void GotoArena() { }
            public void GotoHudEditor() { }
            public string Current => SceneNames.Arena;
        }

        sealed class Screens : IMatchScreens
        {
            public GDict Shown;
            public void ShowResults(GDict result, Arena arena) => Shown = result;
            public void OpenPause(Arena arena, Action closed) { }
            public void ClosePause() { }
            public bool PauseOpen => false;
            public void AppPaused() { }
            public void Back() { }
        }

        sealed class Phone
        {
            public string Name;
            public End End;
            public Arena Arena;
            public Camera Camera;
            public readonly Screens Screens = new Screens();
            public readonly Vector3[] Walked = new Vector3[Trail];          // where its player was, a frame each
            public int Frames;                                              // ... since the fight began
            public Player Player => Arena.Player;
            public RemoteFighter Rival => (RemoteFighter)Arena.Bot;         // the other phone's fighter, as seen here
        }

        GameObject root;
        Phone host, guest;
        Beat beat;
        string folder, roundsBefore;
        Func<double> clockBefore;
        readonly List<string> wrong = new List<string>();
        readonly Stopwatch watch = new Stopwatch();
        float nearest, drawnNearest, offTrack, lowest, inOnePlace, longest;
        double beatSeen;
        int still, frames;

        static string N(double v, string format = "F3") => v.ToString(format, CultureInfo.InvariantCulture);

        void Say(string line) =>
            Debug.Log("WolfArena test: LAN DUEL " + line + " (frame " + N(frames, "F0") + ", " + N(watch.Elapsed.TotalSeconds, "F1") + " s)");

        [UnitySetUp]
        public IEnumerator MakeTheTwoPhones()
        {
            Scene scene = SceneManager.CreateScene("LanDuel " + Time.frameCount.ToString(CultureInfo.InvariantCulture));
            SceneManager.SetActiveScene(scene);
            for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
            {
                Scene other = SceneManager.GetSceneAt(i);
                if (other == scene || !other.isLoaded)
                    continue;
                // as a scene load would: nothing else in play, and what it keeps kept: a run's first scene holds the test
                // runner itself, and with that gone the run never ends (AutoTour.KeepRunner)
                foreach (GameObject o in other.GetRootGameObjects())
                {
                    if ((o.hideFlags & HideFlags.DontSave) == HideFlags.DontSave || o.name == "Code-based tests runner")
                        Object.DontDestroyOnLoad(o);
                }
                yield return SceneManager.UnloadSceneAsync(other);
            }
            NavMesh.RemoveAllNavMeshData();
            Services.Reset();
            var log = new Log();
            folder = PlatformTestKit.NewFolder();
            Services.Register<IPlatform>(Platform.ForThisApp(log));     // (the Editor is no exported game: LW_ROUNDS_TO_WIN counts)
            var game = new GameState(new FileStore(folder, log), null, null, log);
            game.LoadAll();
            game.Online = true;
            Services.Register(game);
            Services.Register<ISceneFlow>(new Flow());
            roundsBefore = Environment.GetEnvironmentVariable("LW_ROUNDS_TO_WIN");
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", "2");
            wrong.Clear();
            nearest = drawnNearest = float.PositiveInfinity;
            inOnePlace = longest = 0f;
            offTrack = lowest = 0f;
            beatSeen = 0.0;
            still = frames = 0;
            watch.Restart();

            root = new GameObject("LanDuelSceneTests");
            beat = root.AddComponent<Beat>();
            clockBefore = FighterBase.Clock;
            FighterBase.Clock = () => beat.Now;
            Time.captureDeltaTime = WaitFrame;                          // (so many ticks a frame, as fast as this machine goes)
            host = new Phone { Name = "HOST", End = new End(true, "HOST") };
            guest = new Phone { Name = "GUEST", End = new End(false, "GUEST") };
            host.End.Other = guest.End;
            guest.End.Other = host.End;
            Load(host, Vector3.zero);
            Load(guest, GuestsArena);
            root.AddComponent<Wire>().Ends = new[] { host.End, guest.End };
            root.AddComponent<Eyes>().Look = Look;
            yield return null;
        }

        // The phone's Arena scene, for its session (the LAN's lobby: Game.session before it loads).
        void Load(Phone p, Vector3 at)
        {
            var holder = new GameObject(p.Name);
            holder.transform.SetParent(root.transform, false);
            holder.transform.localPosition = at;
            p.Camera = new GameObject(p.Name + " camera", typeof(Camera)).GetComponent<Camera>();
            p.Camera.transform.SetParent(holder.transform, false);
            p.Camera.enabled = false;                                   // (nobody looks at its picture)
            Arena.GameSession = p.End;
            p.Arena = Arena.Create(holder.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), p.Camera, null, false);
            p.Arena.Screens = p.Screens;
            Arena.GameSession = null;
        }

        [UnityTearDown]
        public IEnumerator RemoveTheTwoPhones()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            Environment.SetEnvironmentVariable("LW_ROUNDS_TO_WIN", roundsBefore);
            foreach (Phone p in new[] { host, guest })
            {
                if (p != null && p.Arena != null && p.Arena.Map is IDisposable map)
                    map.Dispose();
            }
            if (root != null)
                Object.Destroy(root);
            yield return null;
            NavMesh.RemoveAllNavMeshData();
            if (clockBefore != null)
                FighterBase.Clock = clockBefore;
            Arena.GameSession = null;
            Arena.MatchNotice = new List<object>();
            Services.Reset();
            AppRoot.ResetForTests();
            Pump.ResetForTests();
            PlatformTestKit.RemoveFolder(folder);
            folder = null;
        }

        static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        bool Fighting => host.Arena.Phase == ArenaPhase.Fight && guest.Arena.Phase == ArenaPhase.Fight && host.Player.Alive && guest.Player.Alive;

        // Every frame of a fight, as drawn: the two apart on both phones (on their feet: a lying body's length is the goldens'),
        // each where its phone had it a moment ago and never under the floor.
        void Look()
        {
            frames++;
            foreach (Phone p in new[] { host, guest })
            {
                if (!Fighting)
                {
                    p.Frames = 0;
                    continue;
                }
                p.Walked[p.Frames++ % Trail] = p.Player.transform.localPosition;
            }
            if (!Fighting)
                return;
            float apart = Flat(host.Player.transform.localPosition, guest.Player.transform.localPosition);
            nearest = Mathf.Min(nearest, apart);
            inOnePlace = apart < Touching - ShowMax ? inOnePlace + Time.deltaTime : 0f;
            longest = Mathf.Max(longest, inOnePlace);
            foreach (Phone p in new[] { host, guest })
            {
                Vector3 seen = p.Rival.transform.localPosition;
                lowest = Mathf.Min(lowest, seen.y);
                if (p.Player.Stance != (int)Stance.Prone && p.Rival.Motion.Stance != Stance.Prone)
                    drawnNearest = Mathf.Min(drawnNearest, Flat(p.Player.transform.localPosition, seen));
                Phone other = p == host ? guest : host;
                if (other.Frames <= Trail)
                    continue;
                float off = float.PositiveInfinity;
                foreach (Vector3 was in other.Walked)
                    off = Mathf.Min(off, Vector3.Distance(was, seen));
                offTrack = Mathf.Max(offTrack, off);
            }
        }

        // The match's clock is not at `until` yet. A clock that stands still or a machine far too slow ends the test here (the
        // test's own time limit is looked at between its outer steps only, not within one of the waits below).
        bool Before(double until)
        {
            still = beat.Now == beatSeen ? still + 1 : 0;
            beatSeen = beat.Now;
            if (still > 600)
                Assert.Fail("the match's clock stands still (time scale " + N(Time.timeScale) + "), " + Where());
            if (watch.Elapsed.TotalSeconds > LongestS)
                Assert.Fail("the duel is not over after " + N(LongestS, "F0") + " s, " + Where());
            return beat.Now < until;
        }

        string Where() => "after " + N(frames, "F0") + " frames: the host in " + host.Arena.Phase + " of round " + host.Arena.RoundIndex
            + ", the guest in " + guest.Arena.Phase + " of round " + guest.Arena.RoundIndex + "; " + string.Join("; ", wrong);

        /// <summary>
        /// Frames until `cond` holds; not within `seconds` (the match's, and for what runs on the real clock `real` seconds of
        /// that too): `what` is written down as not seen.
        /// </summary>
        IEnumerator See(Func<bool> cond, double seconds, string what, double real = 0.0)
        {
            double until = beat.Now + seconds, realUntil = watch.Elapsed.TotalSeconds + real;
            while (!cond() && (Before(until) || watch.Elapsed.TotalSeconds < realUntil))
                yield return null;
            if (!cond())
            {
                wrong.Add(what);
                Say("NOT SEEN: " + what);
            }
        }

        IEnumerator For(double seconds)
        {
            double until = beat.Now + seconds;
            while (Before(until))
                yield return null;
        }

        /// <summary>As See, for what the duel cannot go on without.</summary>
        IEnumerator Until(Func<bool> cond, double seconds, string what)
        {
            int before = wrong.Count;
            yield return See(cond, seconds, what);
            Assert.That(wrong.Count, Is.EqualTo(before), "never came: " + string.Join("; ", wrong));
        }

        static float HeadHeight(FighterBase f) => f.BonePosition("head").y - f.transform.position.y;

        // the head's hit place on its head, as both are drawn now
        static bool HitPlacesOnIt(RemoteFighter f) =>
            f.ZonesOnBones && Vector3.Distance(f.HeadPosition(), f.BonePosition("head")) < 0.15f;

        [UnityTest]
        [Timeout(900000)]
        public IEnumerator TwoPhonesPlayAWholeDuelAndEachSeesTheOtherPlay()
        {
            Assert.That(host.Arena.Bot, Is.InstanceOf<RemoteFighter>());
            Assert.That(guest.Arena.Bot, Is.InstanceOf<RemoteFighter>());
            for (int round = 1; round <= 2; round++)
            {
                int r = round;
                Time.captureDeltaTime = WaitFrame;
                yield return Until(() => Fighting && host.Arena.RoundIndex == r && guest.Arena.RoundIndex == r, 60.0, "round " + r + "'s fight on both phones");
                Say("round " + r + " begins");
                Time.captureDeltaTime = FightFrame;
                yield return For(0.3);
                if (r == 1)
                    yield return PlaysAndIsSeen(host, guest);
                else
                    yield return PlaysAndIsSeen(guest, host);
                yield return RunIntoEachOther();
                yield return TheHostShootsTheGuest(r);
            }
            Time.captureDeltaTime = WaitFrame;
            yield return Until(() => host.Arena.Phase == ArenaPhase.End && guest.Arena.Phase == ArenaPhase.End, 30.0, "the match's end on both phones");
            Assert.That(host.Arena.ScorePlayer + ":" + host.Arena.ScoreBot, Is.EqualTo("2:0"));
            Assert.That(guest.Arena.ScorePlayer + ":" + guest.Arena.ScoreBot, Is.EqualTo("0:2"));
            yield return Until(() => host.Screens.Shown != null && guest.Screens.Shown != null, 15.0, "the results on both phones");
            Say("the wire: " + host.End.Lost + " + " + guest.End.Lost + " states lost, " + host.End.Late + " + " + guest.End.Late + " late");
            Say("the two apart: at least " + N(nearest) + " m (in one place for " + N(longest) + " s), as drawn " + N(drawnNearest)
                + " m; the opponent at most " + N(offTrack) + " m off its player's way; lowest " + N(lowest) + " m");
            if (longest > PartIn)
                wrong.Add("the two players stood in one place for " + N(longest) + " s: " + N(nearest) + " m apart");
            if (nearest < NeverUnder)
                wrong.Add("the two players ran through each other: " + N(nearest) + " m apart");
            if (drawnNearest < Touching - ShowMax)
                wrong.Add("the opponent was drawn inside a phone's player: " + N(drawnNearest) + " m apart");
            if (offTrack > 0.5f)
                wrong.Add("the opponent was " + N(offTrack) + " m off its player's way");
            if (lowest < -0.05f)
                wrong.Add("the opponent was " + N(-lowest) + " m under the floor");
            Assert.That(string.Join("\n", wrong), Is.Empty);
        }

        // `a`'s player plays; what `b` sees of it.
        IEnumerator PlaysAndIsSeen(Phone a, Phone b)
        {
            Player p = a.Player;
            RemoteFighter it = b.Rival;
            CharacterModel m = it.Model;
            Assert.That(m, Is.Not.Null, "the opponent is drawn as the character model");
            Assert.That(p.Model, Is.Not.Null);
            string who = a.Name + "'s player on " + b.Name + "'s phone: ";
            var l = m.Locomotion;
            T tree = l.Tree;
            p.AssistOn = false;
            float stands = HeadHeight(it);
            if (stands < 1.4f)
                wrong.Add(who + "does not stand: its head " + N(stands) + " m up");

            // runs, sprints: its legs run under it, and it gets on
            Vector3 from = it.transform.localPosition;
            p.MoveDir = Vector2.up;
            yield return See(() => l.Speed > 3.5 && tree.LocoPosition.Length() > 0.6f, 1.5, who + "never ran");
            float least = float.PositiveInfinity, most = float.NegativeInfinity;
            double until = beat.Now + 0.6;
            while (Before(until))
            {
                float stride = Vector3.Dot(it.BonePosition("foot_l") - it.BonePosition("foot_r"), it.Body.forward);
                least = Mathf.Min(least, stride);
                most = Mathf.Max(most, stride);
                yield return null;
            }
            if (most - least < 0.5f)
                wrong.Add(who + "ran with still legs: " + N(most - least) + " m of a stride");
            p.SetSprint(true);
            yield return See(() => l.Sprint && l.Speed > 5.0, 1.0, who + "never sprinted");
            p.SetSprint(false);
            p.MoveDir = Vector2.zero;
            yield return See(() => l.Speed < 0.3 && !l.Sprint, 1.5, who + "never stopped");
            if (Flat(it.transform.localPosition, from) < 4f)
                wrong.Add(who + "never got on");
            if (Vector3.Distance(it.transform.localPosition, p.transform.localPosition) > 0.05f)
                wrong.Add(who + "stands " + N(Vector3.Distance(it.transform.localPosition, p.transform.localPosition)) + " m off");
            Say(who + "stride " + N(most - least) + " m, head " + N(stands) + " m up");

            // crouches, lies down, gets up: its head and its hit places come down with it
            p.ToggleCrouch();
            yield return See(() => l.CrouchAmount > 0.95, 1.0, who + "never crouched");
            yield return For(0.2);
            float crouches = HeadHeight(it);
            if (crouches > stands - 0.25f || !HitPlacesOnIt(it))
                wrong.Add(who + "crouched with its head " + N(crouches) + " m up, its hit places on it: " + HitPlacesOnIt(it));
            p.ToggleProne();
            yield return See(() => l.ProneAmount > 0.95, 1.5, who + "never lay down");
            yield return For(0.2);
            float lies = HeadHeight(it);
            if (lies > 0.65f || !HitPlacesOnIt(it))
                wrong.Add(who + "lay with its head " + N(lies) + " m up, its hit places on it: " + HitPlacesOnIt(it));
            p.ToggleProne();
            yield return See(() => p.Stance == (int)Stance.Stand && l.CrouchAmount < 0.05 && l.ProneAmount < 0.05, 2.0, who + "never got up");
            Say(who + "head crouched " + N(crouches) + " m, lying " + N(lies) + " m up");

            // aims to its side and up, shoots there, reloads
            p.ToggleAds();
            p.AimYaw += 1.2;
            p.AimPitch = 0.35;
            yield return See(() => l.Aiming && m.GunUp() && Math.Abs(it.AimPitch - p.AimPitch) < 0.01
                && Math.Abs(GMath.Wrapf(it.AimYaw - p.AimYaw, -Math.PI, Math.PI)) < 0.02, 1.0, who + "never aimed");
            yield return For(0.4);
            float off = m.Weapon != null ? Vector3.Angle(m.Weapon.forward, p.AimForward()) : 180f;
            if (off > 1f)
                wrong.Add(who + "aimed with its gun " + N(off, "F0") + " degrees off");
            int shown = 0;
            void Fired() => shown++;
            it.ModelFired += Fired;
            int magazine = p.Ammo, shot = p.Stats.Shots;
            p.SetFiring(true);
            yield return See(() => p.Stats.Shots >= shot + 3 || p.Ammo == 0, 3.0, a.Name + "'s player never shot");
            p.SetFiring(false);
            yield return See(() => shown == p.Stats.Shots - shot, 0.5, who + "never shot as often");
            it.ModelFired -= Fired;
            p.ToggleAds();
            yield return For(0.3);
            p.DoReload();
            Assert.That(p.Reloading, Is.True, "it reloads (" + p.Ammo + " of " + magazine + ")");
            yield return See(() => tree.ShotActive(T.ShotReload), 0.5, who + "never reloaded");
            yield return See(() => !p.Reloading, 6.0, a.Name + "'s player reloads for ever");
            yield return See(() => !tree.ShotActive(T.ShotReload), 1.0, who + "reloads for ever");
            Say(who + shown + " shots, its gun " + N(off, "F1") + " degrees off its player's aim");

            // jumps: into the air and down again
            Assert.That(p.Motion.OnFloor, Is.True);
            p.DoJump();
            float up = 0f;
            yield return See(() =>
            {
                up = Mathf.Max(up, it.transform.localPosition.y);
                return up > 0.5f && tree.AirBlend > 0.8;
            }, 1.0, who + "never jumped");
            yield return See(() => it.transform.localPosition.y < 0.02f && tree.AirBlend < 0.05, 1.5, who + "never came down");
            Say(who + "jumped " + N(up) + " m");

            // heals: the kit in its hand, then its gun again
            p.SetHp(90.0);
            p.UseMedkit();
            yield return See(() => l.Healing && m.KitShown && l.HealAmount > 0.9, 1.0, who + "never healed");
            p.UseMedkit();
            yield return See(() => !l.Healing && !m.KitShown && l.HealAmount < 0.1, 1.5, who + "heals for ever");

            // throws a frag, puts a wall down (both to its side)
            p.UseGrenade();
            p.SetFiring(true);
            yield return null;
            p.SetFiring(false);
            yield return See(() => tree.ShotActive(T.ShotThrow), 1.0, who + "never threw");
            yield return See(() => !tree.ShotActive(T.ShotThrow) && !p.Throwing, 2.0, who + "throws for ever");
            p.UseShield();
            yield return See(() => tree.ShotActive(T.ShotThrow) && b.Arena.GetComponentInChildren<ShieldWall>() != null, 1.0, who + "put no wall down");

            // takes the sidearm, then its gun again (the swap's clip runs on the real clock)
            string gun = m.WeaponId;
            p.SelectWeapon(Weapons.SIDE);
            yield return See(() => it.Current == Weapons.SIDE && m.WeaponId != gun && m.WeaponShown, 1.0, who + "never took its sidearm", 3.0);
            p.SelectWeapon(Weapons.GUN);
            yield return See(() => it.Current == Weapons.GUN && m.WeaponId == gun && m.WeaponShown, 1.0, who + "never took its gun again", 3.0);
            p.SetHp(p.HpMax);
        }

        static void Face(Player p, Vector3 at)
        {
            Vector3 to = p.transform.parent.InverseTransformPoint(at) - p.transform.localPosition;
            p.AimYaw = Math.Atan2(-to.x, to.z);                         // (Godot's yaw, 0 along -Z: Unity's +Z)
            p.AimPitch = 0.0;
        }

        // Both sprint at each other as each phone sees the other, and keep on for a while: they stop where they touch.
        IEnumerator RunIntoEachOther()
        {
            float reach = Touching;
            double until = beat.Now + 12.0, met = double.PositiveInfinity;
            float apart = float.PositiveInfinity;
            while (Before(until) && beat.Now < met + 1.5)
            {
                foreach (Phone p in new[] { host, guest })
                {
                    Face(p.Player, p.Rival.transform.position);
                    p.Player.MoveDir = Vector2.up;
                    p.Player.SetSprint(apart > 4f);
                }
                yield return null;
                apart = Flat(host.Player.transform.localPosition, guest.Player.transform.localPosition);
                if (apart < reach + MeetMax && double.IsInfinity(met))
                    met = beat.Now;
            }
            host.Player.MoveDir = guest.Player.MoveDir = Vector2.zero;
            Say("round " + host.Arena.RoundIndex + ": ran up to " + N(apart) + " m of each other (touching is " + N(reach) + " m)");
            if (apart > reach + MeetMax)
                wrong.Add("the two never came up to each other: " + N(apart) + " m apart");
        }

        // The host steps back and shoots at the guest's chest where its phone shows it, until it goes down.
        IEnumerator TheHostShootsTheGuest(int round)
        {
            Player p = host.Player;
            Face(p, host.Rival.transform.position);
            p.MoveDir = Vector2.down;
            yield return For(1.0);
            p.MoveDir = Vector2.zero;
            yield return For(0.3);
            double until = beat.Now + 25.0;
            int frame = 0;
            while (guest.Player.Alive && host.Arena.Phase == ArenaPhase.Fight && Before(until))
            {
                p.ShotRay(out Vector3 start, out Vector3 along);
                Vector3 to = host.Rival.ChestPosition() - start;
                p.AimYaw -= Mathf.DeltaAngle(Mathf.Atan2(along.x, along.z) * Mathf.Rad2Deg, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg) * Mathf.Deg2Rad;
                p.AimPitch += Mathf.Asin(to.normalized.y) - Mathf.Asin(along.normalized.y);
                if (p.Ammo == 0 && !p.Reloading)
                    p.DoReload();
                p.SetFiring(!p.Reloading && frame++ % 20 != 19);        // (let go now and then: a gun of single shots)
                yield return null;
            }
            p.SetFiring(false);
            Assert.That(guest.Player.Alive, Is.False, "round " + round + ": " + p.Stats.Shots + " shots, " + p.Stats.Hits
                + " hits, the guest at " + N(guest.Player.HpValue, "F0") + " HP");
            yield return Until(() => host.Arena.ScorePlayer == round && guest.Arena.ScoreBot == round, 5.0, "round " + round + " for the host on both phones");
            Assert.That(host.Rival.IsAlive, Is.False, "down on the host's phone too");
            Say("round " + round + ": " + p.Stats.Shots + " shots, " + p.Stats.Hits + " hits");
        }
    }
}
