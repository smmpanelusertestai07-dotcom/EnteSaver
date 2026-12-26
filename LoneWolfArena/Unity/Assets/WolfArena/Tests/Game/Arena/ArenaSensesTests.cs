// Brain lane: Assets/WolfArena/Tests/Game/Arena/ArenaSensesTests.cs. scripts/arena.gd's senses (Arena.Senses.cs:
// on_gunshot, on_footstep, is_enemy, apply_outlines) on main 63d87e2 and scripts/fighter.gd's _footsteps
// (FighterBase.Steps.cs) on main b2353d6 (unchanged since), on the greybox's counted match: a HUD that writes down what the
// senses show it, a sound log with each sound's volume, pitch and reach, the fighters' clock held. The outline is read
// off the fighters' character models (CharacterModel.Outlined).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class ArenaSensesTests
    {
        const double Dt = FighterMotion.Dt;

        GameObject parent;
        Camera camera;
        Arena arena;
        GameState game;
        SensesHud hud;
        SoundLog audio;
        Func<double> keepClock;
        float scale3D;
        double now;

        static string N(double v) => v.ToString(CultureInfo.InvariantCulture);

        // a Unity place in the arena's own Godot space, and back
        GVec3 G(Vector3 world) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(world));
        Vector3 W(GVec3 godot) => arena.transform.TransformPoint(GodotSpace.ToUnity(godot));

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            scale3D = GraphicsLevels.Scale3D;
            audio = new SoundLog();
            Services.Register<IAudio>(audio);
            game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            game.LoadAll();                         // (a running game's settings)
            game.PickBotLevel(1);                   // (a player past his first steps: NORMAL)
            Services.Register(game);
            keepClock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject("ArenaSensesTests");
            camera = new GameObject("ArenaSensesTests camera", typeof(Camera)).GetComponent<Camera>();
            hud = new SensesHud();
            arena = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false);
            arena.OnWeaponPicked(Weapons.DEFAULT_PICK);   // round 1's pick landed: both hold the gun
            audio.Calls.Clear();
            hud.Calls.Clear();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                if (r.sharedMaterial != null && r.sharedMaterial != ShieldWall.GhostMaterial())
                    Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            FighterBase.Clock = keepClock;
            GraphicsLevels.Scale3D = scale3D;
            Services.Reset();
        }

        /// <summary>The bot `metres` from the player along the hall (+X), on the player's own height, knowing nothing.</summary>
        Bot BotAway(float metres)
        {
            Bot b = arena.Bot;
            GVec3 at = G(arena.Player.transform.position);
            b.Place(W(new GVec3(at.x + metres, at.y, at.z)));
            b.AimYaw = Math.PI * 0.5;                    // facing the player
            b.HasInfo = false;
            Physics.SyncTransforms();
            Assert.That(b.SeeTarget, Is.False, "(it has not looked yet)");
            return b;
        }

        // A shot of `f`'s gun from its eyes along `dir` (Unity space; away from anyone), with no spread.
        static bool Shoot(FighterBase f, Vector3 dir)
        {
            f.HoldFire = false;                          // (the prep holds the fire)
            f.Weapon().Cooldown = 0.0;
            f.FocusDir = GodotSpace.ToGodot(dir);
            f.FocusPellets = 1;
            f.FocusSpread = 0.0;
            return f.PerformShot(f.EyePosition(), dir);
        }

        // --- is_enemy and apply_outlines --------------------------------------------------------------------------

        // the frame's step of the model (its LateUpdate)
        static bool LineOf(FighterBase f)
        {
            CharacterModel m = f is Player p ? p.Model : ((Bot)f).Model;
            m.UpdateDetail();
            return m.Outlined;
        }

        [Test]
        public void TheOtherSideHasTheLineAndTheSettingTurnsItOffAndOnAtOnce()
        {
            // arena.gd _ready -> apply_graphics -> apply_outlines: f.model.set_outline(is_enemy(f)) on each fighter
            CharacterModel own = arena.Player.Model, other = arena.Bot.Model;
            Assert.That(own, Is.Not.Null, "the player drawn as the character model");
            Assert.That(other, Is.Not.Null, "the bot drawn as the character model");
            Assert.That((own.Side, other.Side), Is.EqualTo((FighterSide.Own, FighterSide.Enemy)));
            Assert.That(own.Outlined, Is.False, "as the match was made: never the player's own");
            Assert.That(other.Outlined, Is.True, "as the match was made: the other side's");
            Assert.That(arena.IsEnemy(arena.Player), Is.False);
            Assert.That(arena.IsEnemy(arena.Bot), Is.True);

            // SETTINGS > INFORMATION > Enemy outline, from the pause page too: read with the frame's view, no message needed
            game.Settings[CharacterModel.LINE_SETTING] = false;
            Assert.That(LineOf(arena.Bot), Is.False, "off: at the next picture");
            Assert.That(other.Side, Is.EqualTo(FighterSide.Enemy), "he stays an enemy: no light of one's own side on him");
            foreach (Material m in other.BodyRenderer.sharedMaterials)
                Assert.That((m == CharacterModel.OutlineMaterial(), m.GetVector("_Edge")), Is.EqualTo((false, Vector4.zero)), "nothing marks him: " + m.name);
            game.EmitSettingsChanged();
            Assert.That(LineOf(arena.Bot), Is.False, "and another setting's change does not bring it back");
            game.Settings[CharacterModel.LINE_SETTING] = true;
            Assert.That(LineOf(arena.Bot), Is.True, "on again");
            Assert.That(LineOf(arena.Player), Is.False, "never the player's own");
        }

        [Test]
        public void WhoIsOutOrKnockedOrWatchedHasNoLine()
        {
            Assert.That(LineOf(arena.Bot), Is.True);
            arena.Player.Die(arena.Bot);
            Assert.That(arena.Player.SpectatingNow(), Is.Null, "the own fall is shown first");
            Assert.That(LineOf(arena.Bot), Is.True, "the camera is still the player's own");
            typeof(Player).GetMethod("SpectateFrame", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(arena.Player, new object[] { 60.0 });       // (a frame of the player's: the wait runs out)
            Assert.That(arena.Player.SpectatingNow(), Is.SameAs(arena.Bot), "the camera follows who did it");
            Assert.That(LineOf(arena.Bot), Is.False, "watched over his shoulder: no line on him");
            arena.Player.ResetForRound(arena.Player.transform.localPosition, 0f);
            Assert.That(LineOf(arena.Bot), Is.True, "the next round: an enemy again");

            arena.Bot.Knock(arena.Player);
            Assert.That(LineOf(arena.Bot), Is.False, "knocked down");
            arena.Bot.ResetForRound(arena.Bot.transform.localPosition, 0f);
            Assert.That(LineOf(arena.Bot), Is.True, "up again");
            arena.Bot.Die(arena.Player);
            Assert.That(LineOf(arena.Bot), Is.False, "out");
        }

        // --- on_gunshot ------------------------------------------------------------------------------------------

        [Test]
        public void TheBotHearsAShotWithinItsLevelsHearingAndAnothersShotShowsOnTheHud()
        {
            Player p = arena.Player;
            Bot b = BotAway(37f);
            Assert.That(b.Level.Hear, Is.EqualTo(38.0), "NORMAL hears a shot 38 m off");
            Assert.That(Shoot(p, Vector3.forward), Is.True, "the player fired");
            Assert.That(b.HasInfo, Is.True, "37 m: heard (hear(shooter.global_position, 1.0))");
            Assert.That((b.LastSeenPos - G(p.transform.position)).Length(), Is.LessThan(1e-4f), "where the shot came from");
            Assert.That(hud.Calls, Is.Empty, "the player's own shot shows nothing");

            b = BotAway(39f);
            Assert.That(Shoot(p, Vector3.forward), Is.True);
            Assert.That(b.HasInfo, Is.False, "39 m: out of its hearing");

            b = BotAway(10f);
            b.SeeTarget = true;
            Assert.That(Shoot(p, Vector3.forward), Is.True);
            Assert.That(b.HasInfo, Is.False, "a bot that sees its target takes no hint");
            b.SeeTarget = false;

            // the bot's own shot: no other bot to hear it; the HUD reveals the shooter for 2.5 s and marks the shot
            Assert.That(Shoot(b, Vector3.forward), Is.True, "the bot fired");
            Assert.That(b.HasInfo, Is.False, "nobody hears their own shot");
            Assert.That(hud.Calls, Is.EqualTo(new[] { "Reveal " + b.DisplayName + " 2.5", "ShotHeard " + b.DisplayName }));
        }

        // --- on_footstep -----------------------------------------------------------------------------------------

        [Test]
        public void AStepIsHeardAThirdAsFarAsAShotAndAnothersShowsOnTheHud()
        {
            Player p = arena.Player;
            Bot b = BotAway(13f);
            arena.OnFootstep(p);
            Assert.That(b.HasInfo, Is.True, "13 m: within 0.35 x 38 m (hear(f.global_position, 0.35))");
            Assert.That((b.LastSeenPos - G(p.transform.position)).Length(), Is.LessThan(1e-4f));
            Assert.That(hud.Calls, Is.Empty, "the player's own step shows nothing");
            b = BotAway(13.6f);
            arena.OnFootstep(p);
            Assert.That(b.HasInfo, Is.False, "13.6 m: past 13.3 m");
            arena.OnFootstep(b);
            Assert.That(b.HasInfo, Is.False, "nobody hears their own step");
            Assert.That(hud.Calls, Is.EqualTo(new[] { "Reveal " + b.DisplayName + " 1", "Footstep " + b.DisplayName }),
                "another's step: revealed for 1 s, its footprint on the minimap");
        }

        // --- _footsteps --------------------------------------------------------------------------------------------

        [Test]
        public void ThePlayersRunStepsSoftlyAtThePaceOfItsSpeedAndTheBotHearsIt()
        {
            Player p = arena.Player;
            Bot b = BotAway(10f);
            const ulong Seed = 4242UL;
            p.SeedRng(Seed);
            var twin = new Pcg32 { Seed = Seed };
            p.MoveDir = new Vector2(0f, 1f);             // forward: along the hall toward the bot
            // (his first foot lands before the game's count draws its first sound: that one is the sound he starts with)
            double shadow = p.StepTimer, feet = p.HeardTimer, pitch = 1.0;
            string sound = FighterSteps.Sound(0u);
            int told = 0, steps = 0;
            for (int i = 0; i < 90; i++)
            {
                now += Dt;
                p.Tick();
                double speed = FighterRules.HorizontalSpeed(p.Motion.Velocity);
                if (FighterSteps.Step(ref shadow, Dt, p.Motion.OnFloor, speed, p.Motion.Stance, out bool quiet))
                {
                    // the game's step: the bot's ears, and the draws of the fighter's own generator
                    Assert.That(quiet, Is.False, "a run");
                    sound = FighterSteps.Sound(twin.Randi());            // the sound first (rng.randi() % 4 + 1),
                    pitch = twin.RandfRange(0.9, 1.1);                   // then the pitch (rng.randf_range(0.9, 1.1))
                    if (++told == 1)
                    {
                        Assert.That(b.HasInfo, Is.True, "a run gives the player away: the bot 10 m off heard it");
                        Assert.That((b.LastSeenPos - G(p.transform.position)).Length(), Is.LessThan(1e-4f));
                    }
                }
                Assert.That(p.StepTimer, Is.EqualTo(shadow), "tick " + i + ": _step_timer");
                Assert.That(told > 0 || !b.HasInfo, Is.True, "tick " + i + ": the bot hears nothing before the first of them");
                bool step = FighterSteps.Heard(ref feet, Dt, p.Motion.OnFloor, speed, p.Motion.Stance, p.Motion.Sprinting, out quiet);
                Assert.That(p.HeardTimer, Is.EqualTo(feet), "tick " + i + ": the count of what is heard");
                List<SoundLog.Sound> heard = audio.Steps();
                Assert.That(heard.Count, Is.EqualTo(steps + (step ? 1 : 0)), "tick " + i + ": a step's sound only when a foot lands");
                if (!step)
                    continue;
                steps++;
                SoundLog.Sound s = heard[heard.Count - 1];
                Assert.That(s.Name, Is.EqualTo(sound), "the last one drawn");
                Assert.That(s.Pitch, Is.EqualTo(pitch));
                Assert.That(s.Db, Is.EqualTo(-12.0), "the player's own steps stay soft");
                Assert.That(s.Reach, Is.EqualTo(40.0));
                Assert.That((s.At - G(p.transform.position)).Length(), Is.LessThan(1e-4f), "where it stands");
            }
            Assert.That(told, Is.InRange(4, 5), "about every 18 ticks at RUN_SPEED (4.05)");
            Assert.That(steps, Is.InRange(3, 4), "about every 22 ticks");
            Assert.That(hud.Calls, Is.Empty, "the player's own steps show nothing");
        }

        [Test]
        public void ACrouchedStepIsQuietAndInTheAirTheCountHolds()
        {
            Player p = arena.Player;
            Bot b = BotAway(9f);
            p.ToggleCrouch();
            Assert.That(p.Motion.Stance, Is.EqualTo(MotionStance.Crouch));
            p.MoveDir = new Vector2(0f, 1f);             // forward, crouched: toward the bot 9 m off (4 m in 150 ticks)
            double shadow = p.StepTimer, feet = p.HeardTimer;
            int steps = 0;
            for (int i = 0; i < 150; i++)
            {
                now += Dt;
                p.Tick();
                double speed = FighterRules.HorizontalSpeed(p.Motion.Velocity);
                if (FighterSteps.Step(ref shadow, Dt, p.Motion.OnFloor, speed, p.Motion.Stance, out bool quiet))
                    Assert.That(quiet, Is.True, "crouched");
                if (FighterSteps.Heard(ref feet, Dt, p.Motion.OnFloor, speed, p.Motion.Stance, p.Motion.Sprinting, out quiet))
                {
                    steps++;
                    Assert.That(quiet, Is.True, "crouched");
                }
                Assert.That(p.StepTimer, Is.EqualTo(shadow), "tick " + i);
                Assert.That(p.HeardTimer, Is.EqualTo(feet), "tick " + i);
            }
            Assert.That(steps, Is.InRange(2, 3), "every 0.5 s at the pace of 2.35 m/s: about once in 52 ticks");
            Assert.That(audio.Steps().Count, Is.EqualTo(steps));
            Assert.That(audio.Steps().All(s => s.Db == -12.0 && s.Reach == 40.0), Is.True, "the player's own: soft all the same");
            Assert.That(b.HasInfo, Is.False, "a crouched step tells the arena nothing (no arena.on_footstep)");

            // standing up and running, then a jump: off the floor the count holds
            p.ToggleCrouch();
            p.MoveDir = new Vector2(0f, 1f);
            for (int i = 0; i < 40 && !(p.StepTimer > 0.1); i++)
            {
                now += Dt;
                p.Tick();
            }
            Assert.That(p.Motion.Stance, Is.EqualTo(MotionStance.Stand));
            Assert.That(p.StepTimer, Is.GreaterThan(0.1), "counting toward the next step");
            p.DoJump();
            int air = 0;
            for (int i = 0; i < 60; i++)
            {
                double before = p.StepTimer, feetBefore = p.HeardTimer;
                now += Dt;
                p.Tick();
                if (p.Motion.OnFloor)
                    break;
                air++;
                Assert.That(p.StepTimer, Is.EqualTo(before), "in the air: _footsteps returns at once");
                Assert.That(p.HeardTimer, Is.EqualTo(feetBefore), "and no foot lands");
            }
            Assert.That(air, Is.GreaterThan(5), "the jump left the floor");
        }

        [Test]
        public void ABotsRunIsLoudAndFarAndShowsOnTheHudButNotToItself()
        {
            Bot b = arena.Bot;
            b.Frozen = false;                            // (the prep holds it: let it think)
            b.Target = null;                             // nobody to fight: it walks to its point
            b.Place(W(new GVec3(10f, 0f, 0f)));
            b.AimYaw = Math.PI * 0.5;                    // facing -X, down the hall
            b.HasInfo = false;
            Physics.SyncTransforms();
            b.WanderPoint = new GVec3(-15f, 0f, 0f);     // 25 m ahead: no navigation on the greybox, a straight sprint
            double shadow = b.StepTimer, feet = b.HeardTimer;
            int steps = 0, loud = 0;
            var expected = new List<string>();
            for (int i = 0; i < 180; i++)
            {
                now += Dt;
                b.Tick();
                double speed = FighterRules.HorizontalSpeed(b.Motion.Velocity);
                if (FighterSteps.Step(ref shadow, Dt, b.Motion.OnFloor, speed, b.Motion.Stance, out bool quiet) && !quiet)
                {
                    loud++;
                    expected.Add("Reveal " + b.DisplayName + " 1");
                    expected.Add("Footstep " + b.DisplayName);
                }
                Assert.That(b.StepTimer, Is.EqualTo(shadow), "tick " + i + ": _step_timer");
                bool step = FighterSteps.Heard(ref feet, Dt, b.Motion.OnFloor, speed, b.Motion.Stance, b.Motion.Sprinting, out quiet);
                Assert.That(b.HeardTimer, Is.EqualTo(feet), "tick " + i + ": the count of what is heard");
                List<SoundLog.Sound> heard = audio.Steps();
                Assert.That(heard.Count, Is.EqualTo(steps + (step ? 1 : 0)), "tick " + i);
                if (!step)
                    continue;
                steps++;
                SoundLog.Sound s = heard[heard.Count - 1];
                Assert.That(s.Db, Is.EqualTo(quiet ? -11.0 : 1.0), "another's run is loud, a walk or a crouch quiet");
                Assert.That(s.Reach, Is.EqualTo(quiet ? 16.0 : 48.0));
                Assert.That(s.Pitch, Is.InRange(0.9f, 1.1f));
            }
            Assert.That(loud, Is.GreaterThanOrEqualTo(5), "3 s of its run");
            Assert.That(steps, Is.InRange(5, loud), "heard as its feet land: no more often than the small map shows it");
            Assert.That(hud.Calls, Is.EqualTo(expected), "each loud step: hud.reveal(f, 1.0), hud.footstep(f)");
            Assert.That(b.HasInfo, Is.False, "its own steps tell it nothing");
        }

        // --- fakes -----------------------------------------------------------------------------------------------

        /// <summary>autoload/audio.gd as the fighters call it: each call's name, volume, pitch, reach and place.</summary>
        sealed class SoundLog : IAudio
        {
            public readonly struct Sound
            {
                public readonly string Name;
                public readonly double Db, Pitch, Reach;
                public readonly GVec3 At;

                public Sound(string name, double db, double pitch, double reach, GVec3 at)
                {
                    Name = name;
                    Db = db;
                    Pitch = pitch;
                    Reach = reach;
                    At = at;
                }
            }

            public readonly List<Sound> Calls = new List<Sound>();

            /// <summary>The step sounds so far (footstep_1..4).</summary>
            public List<Sound> Steps() => Calls.Where(s => s.Name.StartsWith("footstep_", StringComparison.Ordinal)).ToList();

            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) =>
                Calls.Add(new Sound(soundName, volumeDb, pitch, 0.0, GVec3.ZERO));

            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) =>
                Calls.Add(new Sound(soundName, volumeDb, pitch, maxDistance, godotPos));

            public void PlayMusic(string soundName, double volumeDb = -3.0) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
            public void StopAmbience() { }
        }

        /// <summary>A HUD that writes down what the senses show (the reveals, the shots, the steps, the alerts).</summary>
        sealed class SensesHud : IHud
        {
            public readonly List<string> Calls = new List<string>();

            public event Action PausePressed { add { } remove { } }
            public void Bind(IPlayerControls player, IArenaView arena) { }
            public void ReloadLayout() { }
            public void ReleaseAll() { }
            public bool ControlsShown() => true;
            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "") { }
            public void ShowRoundBanner(int roundIndex, string area, string sub = "") { }
            public void SkipRoundBanner() { }
            public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") { }
            public string BreakStep() => "";
            public int BreakScore(bool mine) => 0;
            public void ShowResult(string title, string sub = "", float delay = -1f) { }
            public string ResultTitle() => "";
            public bool ResultWon() => false;

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) { }

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) { }

            public void CloseWeaponPick() { }
            public string WeaponPicking() => "";
            public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") { }

            public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
                string weaponIcon, bool headshot, bool mine, string verb = "") { }

            public void KnockBanner(string victimName) { }
            public void KillBanner(string victimName, bool headshot) { }
            public void OutBanner(string victimName, string cause) { }
            public string BannerKind() => "";
            public void ConfirmKill(Vector3 pos) { }
            public void Reveal(IFighterView f, float seconds = 2.5f) => Calls.Add("Reveal " + f.DisplayName + " " + N(seconds));
            public void ShotHeard(IFighterView f) => Calls.Add("ShotHeard " + f.DisplayName);
            public void GunAlert(IFighterView f) => Calls.Add("GunAlert " + f.DisplayName);
            public void Footstep(IFighterView f) => Calls.Add("Footstep " + f.DisplayName);
            public bool OnScreen(Vector3 p) => false;
            public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) { }
            public float ButtonDistance(Vector2 pos) => 0f;
            public float FireScale() => 1f;
            public string HitKind() => "";
            public Rect ScoreRect() => default;
            public string SpectateFriendState(IFighterView who) => "";
            public bool SpectateAddFriend() => false;
            public bool MatchOver { get; set; }
            public float TipsTime { get; set; }
            public int FeedLines { get; set; } = 1;
            public bool EditorMode { get; set; }
            public string SelectedId { get; set; } = "";
            public GDict Layout { get; } = new GDict();
            public Rect EditorPanel { get; set; }
        }
    }
}
