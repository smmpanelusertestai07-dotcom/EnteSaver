using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The TRAINING GROUND's practice (Arena and Bot, unity/arena STEP 1f; arena.gd's `practice`): the target dummy (the
    /// bot named TARGET DUMMY with endless HP, frozen at spawn B through the prep), the prep's PREP_TIME and its beeps at
    /// 3, 2 and 1, then the fight: the dummy standing still at dummy_spot() facing the player, the zone off, the centre
    /// line, the clock counting up past the round's time with no time-out, and nothing counted or recorded. dummy_spot()
    /// is checked against Goldens/Arena/dummy_spot.json, made by Godot at the pin with make_motion.gd: its spot on the
    /// greybox, and on the greybox without navigation with each case's boxes, the candidate Godot's search found (straight
    /// ahead, past a wall to the right, off a raised floor, none: the centre bay). The tests tick the arena by hand in
    /// Godot's tree order (the arena, then the player, then the bot), each tick FighterMotion.Dt, as FixedUpdate does.
    /// </summary>
    public class ArenaPracticeTests
    {
        /// <summary>The golden's greybox_no_nav cases, in its order.</summary>
        public static readonly string[] NoNavCases = { "open", "wall_ahead", "raised_ahead", "boxed_in" };

        static GDict golden;

        GameObject parent;
        Camera camera;
        RecordingAudio audio;
        float scale3D;

        static GDict Spots => golden ??= Golden.Load("dummy_spot.json");

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();          // no GameState: a new install's settings
            scale3D = GraphicsLevels.Scale3D;
            audio = new RecordingAudio();
            Services.Register<IAudio>(audio);
            parent = new GameObject("ArenaPracticeTests");
            camera = new GameObject("ArenaPracticeTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;         // (apply_graphics set the level's)
        }

        Arena NewArena(IHud hud = null) => Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud);

        // One physics tick in Godot's tree order: the arena's _physics_process, then its children's (the player, the bot).
        static void TickAll(Arena arena)
        {
            arena.Tick(FighterMotion.Dt);
            arena.Player.Tick();
            arena.Bot.Tick();
        }

        static Vector3 SpotOf(GDict entry) => Golden.U(entry["spot"]);

        static string Candidate(GDict entry) =>
            "side " + Golden.D(entry["side_deg"]).ToString(CultureInfo.InvariantCulture) + " degrees, "
            + Golden.D(entry["dist"]).ToString(CultureInfo.InvariantCulture) + " m";

        [Test]
        public void TheSearchIsArenaGds()
        {
            Assert.That(Golden.List(Spots["DUMMY_DISTS"]).Select(o => Golden.D(o)), Is.EqualTo(Arena.DUMMY_DISTS), "DUMMY_DISTS");
            Assert.That(Golden.List(Spots["DUMMY_SIDES"]).Select(o => Golden.D(o)), Is.EqualTo(Arena.DUMMY_SIDES), "DUMMY_SIDES");
            Assert.That(Golden.D(Spots["EYE_HEIGHT"]), Is.EqualTo(FighterMotion.EYE_HEIGHT), "the eye the dummy is seen from");
            var map = new GreyboxMap();
            Golden.Near(Golden.U(Spots["spawn_a"]), map.SpawnA, 0f, "the golden's spawn A is the greybox's");
            Assert.That((float)Golden.D(Spots["spawn_a_yaw"]), Is.EqualTo(map.SpawnAYaw), "spawn A's yaw");
            Assert.That(Golden.List(Spots["greybox_no_nav"]).Select(c => Golden.S(Golden.Obj(c)["name"])), Is.EqualTo(NoNavCases),
                "every case of the golden is tested");
        }

        [Test]
        public void TheDummyStandsWhereGodotStandsItOnTheGreybox()
        {
            var arena = NewArena();
            var godot = Golden.Obj(Spots["greybox"]);
            Vector3 spot = arena.DummySpot();
            Golden.Near(spot, SpotOf(godot), 1e-4f, "dummy_spot() on the greybox (Godot's: " + Candidate(godot) + ")");
            Golden.Near(spot, new Vector3(-13f, 0f, 0f), 1e-4f, "10 m straight ahead of spawn A, on the floor");
        }

        [Test]
        public void WithoutNavigationTheSearchFindsGodotsCandidate([ValueSource(nameof(NoNavCases))] string name)
        {
            var godot = Golden.Named(Spots["greybox_no_nav"], name);
            var arena = NewArena();
            foreach (object b in Golden.List(godot["boxes"]))
            {
                // make_motion.gd _box: a static box on LAYER_WORLD, not turned, added to the shell's
                var box = Golden.Obj(b);
                var go = new GameObject("ArenaPracticeTests " + name) { layer = Layers.World };
                go.transform.SetParent(arena.transform, false);
                go.transform.localPosition = Golden.U(box["center"]);
                GVec3 size = Golden.G(box["size"]);
                go.AddComponent<BoxCollider>().size = new Vector3(size.x, size.y, size.z);
            }
            Vector3 spot = arena.DummySpot();
            string found = Golden.D(godot["dist"]) < 0.0 ? "no candidate: the centre bay" : "the candidate at " + Candidate(godot);
            Golden.Near(spot, SpotOf(godot), 1e-4f, name + ": Godot's search found " + found);
        }

        [Test]
        public void ThePrepHoldsTheDummyAtSpawnBAndTheFightStandsItInSight()
        {
            var hud = new RecordingHud();
            var arena = NewArena(hud);
            var map = arena.Map;
            var player = arena.Player;
            var bot = arena.Bot;

            // _ready: the HUD bound, the match's sounds, then the first prep
            Assert.That(arena.Hud, Is.SameAs(hud));
            Assert.That(hud.Binds, Is.EqualTo(1), "hud.bind(player, self)");
            Assert.That(hud.BoundPlayer, Is.SameAs(player));
            Assert.That(hud.BoundArena, Is.SameAs(arena));
            Assert.That(hud.Reloads, Is.EqualTo(1), "apply_graphics: hud.reload_layout()");
            Assert.That(audio.Calls, Is.EqualTo(new[] { "StopMusic", "PlayAmbience match_ambience -16" }));
            Assert.That(arena.Practice, Is.True, "the TRAINING GROUND against the target dummy");
            Assert.That(arena.Online, Is.False);
            Assert.That(arena.Mode, Is.EqualTo("training"));
            Assert.That(arena.ModeName, Is.EqualTo("TRAINING GROUND"));
            Assert.That(arena.RoundIndex, Is.EqualTo(1));

            // the prep: the player free and holding fire, the dummy frozen at spawn B
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(((IArenaView)arena).Phase, Is.EqualTo(0), "PREP");
            Assert.That(arena.PrepLeft, Is.EqualTo(Arena.PREP_TIME), "round 1 opens a pick pair: PREP_TIME");
            Assert.That(player.Frozen, Is.False, "the player may move");
            Assert.That(player.HoldFire, Is.True, "not shoot");
            Assert.That(bot.name, Is.EqualTo("Bot"));
            Assert.That(bot.transform.parent, Is.SameAs(arena.transform));
            Assert.That(bot.DisplayName, Is.EqualTo("TARGET DUMMY"));
            Assert.That(bot.EndlessHp, Is.True, "it never goes down");
            Assert.That(bot.Frozen, Is.True);
            Assert.That(bot.HoldFire, Is.True);
            Assert.That(bot.IsPlayer, Is.False);
            Assert.That(bot.Team, Is.EqualTo(-1), "the 1 vs 1");
            Assert.That(((IArenaView)arena).Bot, Is.SameAs(bot));
            Golden.Near(bot.transform.localPosition, map.SpawnB, 1e-6f, "the dummy waits at spawn B");
            Assert.That(bot.AimYaw, Is.EqualTo(map.SpawnBYaw), "facing spawn B's yaw");
            Golden.Near(bot.transform.forward, Vector3.left, 1e-6f, "spawn B faces the middle (west)");
            Assert.That(arena.ZoneRadius, Is.EqualTo(arena.ZoneStartRadius), "the zone over the whole hall");
            Assert.That(arena.TimeLeft, Is.EqualTo(Arena.ROUND_TIME));
            Assert.That(hud.Centers, Is.Empty);

            // Godot's prep: prep_left -= delta each tick, the fight on the tick it reaches 0
            int prepTicks = 0;
            for (double left = Arena.PREP_TIME; left > 0.0; left -= FighterMotion.Dt)
                prepTicks++;
            Assert.That(prepTicks, Is.InRange(900, 901), "15 s of 60 ticks");
            var beeps = new List<double>();
            for (int i = 1; i < prepTicks; i++)
            {
                int before = audio.Calls.Count;
                TickAll(arena);
                if (audio.Calls.Count > before)
                {
                    Assert.That(audio.Calls.Last(), Is.EqualTo("Play countdown_beep -2"));
                    beeps.Add(arena.PrepLeft);
                }
                Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Prep), "tick " + i + ": still the prep");
            }
            Assert.That(beeps.Count, Is.EqualTo(3), "a beep at 3, 2 and 1");
            for (int k = 0; k < 3; k++)
            {
                // on the first tick at or under the second (prep_left adds up 1/60 s steps: a hair either side)
                double at = 3 - k;
                Assert.That(beeps[k], Is.LessThanOrEqualTo(at).And.GreaterThan(at - FighterMotion.Dt - 1e-9), "the beep at " + at);
            }
            Golden.Near(bot.transform.localPosition, map.SpawnB, 1e-5f, "the frozen dummy stays at spawn B through the prep");

            TickAll(arena);
            var spot = SpotOf(Golden.Obj(Spots["greybox"]));
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "the fight on the tick the prep runs out");
            Assert.That(((IArenaView)arena).Phase, Is.EqualTo(1), "FIGHT");
            Assert.That(audio.Calls.Last(), Is.EqualTo("Play countdown_go 0"));
            Assert.That(player.Frozen, Is.False);
            Assert.That(player.HoldFire, Is.False, "the player may fire");
            Golden.Near(bot.transform.localPosition, spot, 1e-4f, "_place_dummy: the dummy at dummy_spot()");
            Assert.That(bot.Frozen, Is.True, "it stands still");
            Assert.That(bot.HoldFire, Is.True, "and never fires");
            GVec3 d = GodotSpace.ToGodot(player.transform.localPosition) - GodotSpace.ToGodot(bot.transform.localPosition);
            Assert.That(bot.AimYaw, Is.EqualTo(Math.Atan2(-d.x, -d.z)).Within(1e-6), "facing the player: atan2(-d.x, -d.z)");
            Assert.That(bot.AimYaw, Is.EqualTo(Math.PI * 0.5).Within(1e-6), "west: Godot's yaw PI / 2");
            Golden.Near(bot.transform.forward, Vector3.left, 1e-5f, "back towards spawn A");
            Assert.That(arena.ZoneRadius, Is.EqualTo(999.0), "no zone against the dummy");
            Assert.That(arena.InZone(new Vector3(500f, 0f, -500f)), Is.True);
            Assert.That(arena.TimeLeft, Is.EqualTo(Arena.ROUND_TIME), "round_time() until the fight's first tick (Godot's 01:50 frame)");
            Assert.That(arena.Elapsed, Is.Zero);
            Assert.That(arena.PickNote, Is.EqualTo(""));
            Assert.That(hud.Centers, Is.EqualTo(new[] { "TRAINING GROUND|2|80|TARGET DUMMY: IT NEVER GOES DOWN" }), "the centre line");
            Assert.That(hud.CenterColor, Is.EqualTo((Color?)new Color(1f, 0.82f, 0.22f)), "in gold");

            // the clock counts the practice time up, past the round's time: no time-out against the dummy
            TickAll(arena);
            Assert.That(arena.Elapsed, Is.EqualTo(FighterMotion.Dt));
            Assert.That(arena.TimeLeft, Is.EqualTo(arena.Elapsed), "time_left = elapsed");
            Assert.That(arena.MatchTime, Is.EqualTo(arena.Elapsed));
            int fightTicks = 1;
            for (; fightTicks < 120 * 60; fightTicks++)
                TickAll(arena);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight), "2 minutes in: still the fight");
            Assert.That(arena.Elapsed, Is.EqualTo(120.0).Within(1e-9));
            Assert.That(arena.TimeLeft, Is.EqualTo(arena.Elapsed), "the clock shows 02:00");
            Assert.That(((IArenaView)arena).TimeLeft, Is.EqualTo((float)arena.Elapsed));
            Assert.That(arena.MatchTime, Is.EqualTo(arena.Elapsed));
            Golden.Near(bot.transform.localPosition, spot, 1e-4f, "the dummy has not moved");
            Assert.That(bot.Motion.OnFloor, Is.True, "standing on its floor");
            Golden.Near(bot.transform.forward, Vector3.left, 1e-5f, "still facing spawn A");
            Assert.That(audio.Calls.Count(c => c.StartsWith("Play ", StringComparison.Ordinal)), Is.EqualTo(4), "no other sound");

            // nothing counted, so nothing to record
            Assert.That(arena.Counted, Is.False, "Game.count_match is not practice's");
            Assert.DoesNotThrow(arena.RecordLeft, "the pause menu's QUIT MATCH: nothing to record");
            Assert.That(arena.PickCooldowns(), Is.Empty);
            Assert.That(arena.Picks, Is.Empty);
            Assert.That(arena.EliminatedBy.Count, Is.Zero);
            Assert.That(arena.ScorePlayer + arena.ScoreBot, Is.Zero);
            Assert.That(hud.Centers.Count, Is.EqualTo(1));
        }

        /// Nobody gets ready behind the gate against the dummy: once the gun is picked it opens (the Godot game waits out the pick's
        /// 15 s, a match against somebody the short prep: ArenaPickTests).
        [Test]
        public void OnceTheGunIsPickedTheGateOpens()
        {
            var hud = new RecordingHud();
            var arena = NewArena(hud);
            for (int i = 0; i < 120; i++)
                TickAll(arena);
            Assert.That(arena.PrepLeft, Is.EqualTo(Arena.PREP_TIME - 2.0).Within(1e-9), "till then the whole time to pick in");
            hud.PickDone("sg");
            Assert.That(arena.PrepLeft, Is.EqualTo(RoundRules.PICK_SEEN_S), "long enough to see what was taken");
            int ticks = 0;
            while (arena.Phase == ArenaPhase.Prep && ticks < 1000)
            {
                TickAll(arena);
                ticks++;
            }
            Assert.That(ticks * FighterMotion.Dt, Is.EqualTo(RoundRules.PICK_SEEN_S).Within(2 * FighterMotion.Dt), "then the fight");
            foreach (FighterBase f in new FighterBase[] { arena.Player, arena.Bot })
                Assert.That(f.WeaponId(Weapons.GUN), Is.EqualTo("sg"), f.name);
            Assert.That(hud.PickClosed, Is.Zero, "the panel closed itself with the pick");
        }

        [Test]
        public void WithoutAHudTheFightStartsAllTheSame()
        {
            var arena = NewArena();
            Assert.That(arena.Hud, Is.Null);
            arena.PrepLeft = FighterMotion.Dt * 0.5;        // (a test may shorten the prep)
            TickAll(arena);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(audio.Calls, Is.EqualTo(new[] { "StopMusic", "PlayAmbience match_ambience -16", "Play countdown_go 0" }),
                "no beep: the prep ended before 1 s was left to count");
            Golden.Near(arena.Bot.transform.localPosition, SpotOf(Golden.Obj(Spots["greybox"])), 1e-4f, "the dummy placed");
            // (_exit_tree's ambience stop is OnDestroy's, which EditMode does not send: ArenaPracticeSceneTests checks it)
        }

        [Test]
        public void TheArenaWarmsUpItsEffectsOnceAfterTheAmbienceStarts()
        {
            // arena.gd _ready: Audio.play_ambience("match_ambience", -16.0), then Effects.warm_up(self), then the minimap
            var saved = Arena.WarmUpEffects;
            var warmed = new List<Component>();
            try
            {
                Arena.WarmUpEffects = ctx =>
                {
                    warmed.Add(ctx);
                    audio.Calls.Add("WarmUp");
                };
                var arena = NewArena();
                Assert.That(warmed, Is.EqualTo(new Component[] { arena }), "once, in the arena's own scene");
                Assert.That(audio.Calls, Is.EqualTo(new[] { "StopMusic", "PlayAmbience match_ambience -16", "WarmUp" }),
                    "after the ambience starts");
            }
            finally
            {
                Arena.WarmUpEffects = saved;
            }

            // the game's own warm-up makes nothing in the Editor's edit mode (nothing draws there; tests count their effects)
            NewArena();
            Assert.That(Object.FindObjectsByType<Camera>(FindObjectsSortMode.None).Count(c => c.name == "WarmUpCamera"),
                Is.Zero, "no warm-up camera outside play");
        }

        [Test]
        public void ThePrepAndTheFightAreMarkedInTheLogOnceARun()
        {
            // arena.gd's progress marks go through Game.mark: "[LoneWolf] <what>" once a run (the emulator test reads them)
            var log = new RecordingLog();
            var game = new GameState(new NoFiles(), null, null, log);
            game.LoadAll();             // (a running game's settings: the prep's pick saves last_pick)
            Services.Register(game);
            var arena = NewArena();
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] prep started" }), "_start_prep: Game.mark(\"prep started\")");
            arena.PrepLeft = FighterMotion.Dt * 0.5;        // (a test may shorten the prep)
            TickAll(arena);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(log.Lines, Is.EqualTo(new[] { "[LoneWolf] prep started", "[LoneWolf] weapon picked: ar", "[LoneWolf] match started" }),
                "_start_fight: no pick in time, the preselected gun (_apply_pick's mark), then Game.mark(\"match started\")");

            // the next match of the run (the scene again): its marks were said already
            arena = NewArena();
            arena.PrepLeft = FighterMotion.Dt * 0.5;
            TickAll(arena);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(log.Lines.Count, Is.EqualTo(3), "once a run");
        }

        [Test]
        public void TheProfilesFirstTwoMatchesShowTheTips()
        {
            // a new install (no GameState yet: game.gd DEFAULT_PROFILE's matches 0): hud.tips_time as the prep starts
            var hud = new RecordingHud();
            NewArena(hud);
            Assert.That(hud.TipsTime, Is.EqualTo(12f), "the first match: the HUD's tips for 12 s of play");

            // the profile's matches: a counted match played, no tips (the TRAINING GROUND counts none, so it keeps them)
            var game = new GameState(new NoFiles(), null, null, new RecordingLog());
            Services.Register(game);
            hud = new RecordingHud();
            NewArena(hud);
            Assert.That(hud.TipsTime, Is.EqualTo(12f), "matches 0");
            game.Profile["matches"] = 1L;
            hud = new RecordingHud();
            NewArena(hud);
            Assert.That(hud.TipsTime, Is.EqualTo(12f), "matches 1: the second match too");
            game.Profile["matches"] = 2L;
            hud = new RecordingHud();
            NewArena(hud);
            Assert.That(hud.TipsTime, Is.Zero, "matches 2: none");
        }

        [Test]
        public void TheDummyIsDrawnAsTheCharacterInABotsOutfit()
        {
            var arena = NewArena();
            var bot = arena.Bot;
            Assert.That(bot.gameObject.layer, Is.EqualTo(Layers.Body));
            var model = bot.Model;
            Assert.That(model, Is.Not.Null, "character.glb is in Resources/Art/character: the model, not the capsule");
            var body = bot.Body;
            Assert.That(body, Is.SameAs(model.transform), "fighter.gd's model");
            Assert.That(body.parent, Is.SameAs(bot.transform));
            Assert.That(body.gameObject.layer, Is.EqualTo(Layers.Actors));
            // _spawn_fighters' draws: the bot's name, then BundleBody.pick_bot_bundle's outfit
            Assert.That(CharacterBundles.BotBundles, Does.Contain(model.Bundle), "one of BOT_BUNDLES");
            Assert.That(CharacterBundles.BotBundlesFor((int)Player.Setting("graphics", 1.0)), Does.Contain(model.Bundle));
            Assert.That(model.Bundle, Is.Not.EqualTo(Player.ProfileBundle()), "never the player's own look");
            Golden.Near(body.position, arena.Map.SpawnB, 1e-4f, "standing on the floor at spawn B");
            // drawn only, FighterMotion moves it as data: its only colliders are the hit zones the shots ask for (triggers
            // on Layers.Hitbox: the combat lane's FighterBase)
            Assert.That(body.GetComponentsInChildren<Collider>(), Is.Empty, "drawn only: FighterMotion moves it as data");
            foreach (var zone in bot.GetComponentsInChildren<Collider>())
            {
                Assert.That(zone.isTrigger, Is.True, zone.name + ": a hit zone, not a body");
                Assert.That(zone.gameObject.layer, Is.EqualTo(Layers.Hitbox), zone.name);
            }
            // the prep of a pick round (arena.gd _start_prep: f.await_pick()): no gun in its hands until the pick, none on
            // its back; the fight's start gives it the player's pick (_start_fight: the preselected pick, set_loadout)
            Assert.That(bot.AwaitingPick, Is.True, "the prep: await_pick");
            Assert.That(model.WeaponId, Is.EqualTo(""), "the prep: empty_hands");
            Assert.That(model.Holster, Is.Null, "nothing on the back either");
            arena.PrepLeft = 0.5 * FighterMotion.Dt;
            arena.Tick(FighterMotion.Dt);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(bot.AwaitingPick, Is.False);
            Assert.That(model.WeaponId, Is.EqualTo(CharacterModel.GunModel(Player.GunPick())), "the player's pick");
            Assert.That(arena.Player.Model.WeaponId, Is.EqualTo(model.WeaponId), "both get the same gun");
        }

        [Test]
        public void TheZoneStartsJustBeyondTheFarthestFloorOffline()
        {
            var map = new GreyboxMap();
            Rect r = map.MapRect;
            double diagonal = Math.Sqrt((double)r.width * r.width + (double)r.height * r.height);
            Assert.That(Arena.ZoneStartFor(r, 30.0, false), Is.EqualTo(0.457 * diagonal).Within(1e-5), "0.457 x the rect's diagonal");
            Assert.That(Arena.ZoneStartFor(r, 30.0, false, diagonal), Is.EqualTo(diagonal + 1.8).Within(1e-5), "or beyond a farther floor");
            Assert.That(Arena.ZoneStartFor(r, 30.0, true), Is.EqualTo(30.0), "online: the map's own");
            Assert.That(Arena.ZoneStartFor(new Rect(0f, 0f, 0f, 5f), 30.0, false), Is.EqualTo(30.0), "no area: the map's own");
            Assert.That(Arena.ZoneStartFor(new Rect(0f, 0f, -4f, 5f), 30.0, false), Is.EqualTo(30.0), "no area: the map's own");
            var arena = NewArena();
            Assert.That(arena.ZoneStartRadius, Is.EqualTo(Arena.ZoneStartFor(r, map.ZoneStartRadius, false)));
            Assert.That(arena.QuietStageChange(), Is.True, "the 1 vs 1");
        }

        [Test]
        public void WhatComesWithLaterStepsSaysWhichStep()
        {
            var arena = NewArena();
            Assert.That(arena.MinimapTexture, Is.Null, "the first frames' (the minimap: STEP 2b)");
        }

        [Test]
        public void TheDummysPrepOpensThePickAndRepickOpensItAgainInTheFight()
        {
            // (the guns: the combat lane) arena.gd _start_prep's pick round against the dummy, legal_pick /
            // preselected_pick / pick_cooldowns, _start_fight's fallback to the preselected gun, repick
            var hud = new RecordingHud();
            var arena = NewArena(hud);
            Assert.That(arena.LegalPick("sniper"), Is.EqualTo("sniper"), "against the dummy: any gun");
            Assert.That(arena.LegalPick("m4"), Is.EqualTo(Weapons.DEFAULT_PICK), "not a gun of DEFS: the default pick");
            Assert.That(arena.PreselectedPick(), Is.EqualTo(Weapons.DEFAULT_PICK), "no GameState: last_pick's default");
            Assert.That(arena.PickCooldowns(), Is.Empty, "none against the dummy");
            Assert.That(arena.Picks, Is.Empty);

            // the prep: this player's pick panel until a second before its end, no cooldowns, no rounds strip; nobody
            // holds a gun until the pick lands
            Assert.That(hud.PickOpened, Is.EqualTo(1), "hud.open_weapon_pick(PICKABLE, preselected_pick(), prep_left - 1.0, ...)");
            Assert.That(hud.PickPreselect, Is.EqualTo(Weapons.DEFAULT_PICK));
            Assert.That(hud.PickSeconds, Is.EqualTo((float)(Arena.PREP_TIME - 1.0)));
            Assert.That(hud.PickCooldown, Is.Empty);
            Assert.That(hud.PickStrip, Is.Empty, "no rounds strip against the dummy");
            Assert.That(arena.PickedWeapon, Is.EqualTo(""));
            Assert.That(arena.PickNote, Is.EqualTo(""));
            foreach (FighterBase f in new FighterBase[] { arena.Player, arena.Bot })
            {
                Assert.That(f.AwaitingPick, Is.True, f.name);
                Assert.That(f.Current, Is.EqualTo(Weapons.FISTS), f.name + ": await_pick, the fists only");
            }
            arena.Repick();
            Assert.That(hud.PickOpened, Is.EqualTo(1), "no CHANGE GUN in the prep");

            // the prep ran out with no pick: the arena closes the panel and takes the preselected gun
            arena.PrepLeft = FighterMotion.Dt * 0.5;
            TickAll(arena);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(hud.PickClosed, Is.EqualTo(1), "hud.close_weapon_pick()");
            Assert.That(arena.PickedWeapon, Is.EqualTo(Weapons.DEFAULT_PICK));
            foreach (FighterBase f in new FighterBase[] { arena.Player, arena.Bot })
            {
                Assert.That(f.AwaitingPick, Is.False, f.name);
                Assert.That(f.Current, Is.EqualTo(Weapons.GUN), f.name);
                Assert.That(f.WeaponId(Weapons.GUN), Is.EqualTo(Weapons.DEFAULT_PICK), f.name);
            }

            arena.Repick();
            arena.Repick();
            Assert.That(hud.PickOpened, Is.EqualTo(2), "once while it is up");
            Assert.That(hud.PickPreselect, Is.EqualTo(Weapons.DEFAULT_PICK), "on the round's gun");
            Assert.That(hud.PickSeconds, Is.EqualTo((float)Arena.PREP_TIME));
            hud.PickDone("sg");
            Assert.That(arena.PickedWeapon, Is.EqualTo("sg"));
            Assert.That(arena.Player.WeaponId(Weapons.GUN), Is.EqualTo("sg"), "both fighters get the new gun at once");
            Assert.That(arena.Bot.WeaponId(Weapons.GUN), Is.EqualTo("sg"));
            Assert.That(arena.Picks, Is.Empty, "the dummy's picks rest nothing");
            arena.Repick();
            Assert.That(hud.PickOpened, Is.EqualTo(3), "again once it closed");
            Assert.That(hud.PickPreselect, Is.EqualTo("sg"));

            // a new prep (the round flow's next round) forgets the CHANGE GUN panel still up (Godot asks the HUD's
            // panels.pick_open): its own pick panel opens, and the fight's repick again
            typeof(Arena).GetMethod("StartPrep", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)
                .Invoke(arena, null);
            Assert.That(hud.PickOpened, Is.EqualTo(4), "the prep's pick panel");
            arena.PrepLeft = FighterMotion.Dt * 0.5;
            TickAll(arena);
            Assert.That(arena.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(hud.PickClosed, Is.EqualTo(2));
            arena.Repick();
            Assert.That(hud.PickOpened, Is.EqualTo(5), "not stuck on the panel the prep replaced");
        }

        [Test]
        public void TheFightersAreThePlayerThenTheDummy()
        {
            var arena = NewArena();
            IArenaView view = arena;
            var map = arena.Map;
            // arena.gd fighters: [player, bot], as _spawn_fighters appends them; the HUD's player.fighter is the player
            Assert.That(view.Fighters, Is.EqualTo(new IFighterView[] { arena.Player, arena.Bot }));
            Assert.That(view.Player, Is.SameAs(arena.Player));
            Assert.That(view.Bot, Is.SameAs(arena.Bot));
            Assert.That(((IPlayerControls)arena.Player).Fighter, Is.SameAs(arena.Player));
            Assert.That(() => ((IList<IFighterView>)view.Fighters).Add(arena.Bot), Throws.InstanceOf<NotSupportedException>(),
                "the HUD reads the list, never changes it");
            IFighterView me = view.Player, dummy = view.Bot;
            Assert.That(me.DisplayName, Is.EqualTo(Arena.NEW_PLAYER_NAME), "no GameState: a new install's name, ROOKIE");
            Assert.That(dummy.DisplayName, Is.EqualTo(Arena.DUMMY_NAME));
            Assert.That(me.IsPlayer, Is.True);
            Assert.That(dummy.IsPlayer, Is.False);
            Assert.That(new[] { me.Team, dummy.Team }, Is.EqualTo(new[] { -1, -1 }), "the 1 vs 1: no teams");
            Assert.That(new[] { me.PlayerId, dummy.PlayerId }, Is.EqualTo(new[] { "", "" }), "no friend request offline");
            Assert.That(me.Alive && dummy.Alive, Is.True);
            Golden.Near(me.Position, parent.transform.TransformPoint(map.SpawnA), 1e-5f, "global_position: the player at spawn A");
            Golden.Near(dummy.Position, parent.transform.TransformPoint(map.SpawnB), 1e-5f, "the dummy at spawn B");
            // drawn_yaw(): the aim and the body's turn off it, none after a new round
            Assert.That(me.DrawnYawGodot, Is.EqualTo((float)map.SpawnAYaw));
            Assert.That(dummy.DrawnYawGodot, Is.EqualTo((float)map.SpawnBYaw));
            Assert.That(arena.Player.BodyTurn, Is.Zero);
            Assert.That(((IPlayerControls)arena.Player).ReadyItem, Is.EqualTo(""), "nothing in hand");
        }

        [Test]
        public void ThePlayerIsNamedByTheProfile()
        {
            Assert.That(Arena.ProfileName(), Is.EqualTo("ROOKIE"), "no GameState: game.gd DEFAULT_PROFILE's name");
            var game = new GameState(new NoFiles(), null, null, null);
            try
            {
                game.Profile["name"] = "SNOW WOLF";
            }
            catch (NotImplementedException)
            {
                // (the data lane's GameState.Profile is merged, integration round 3: a stub of it again is a failure)
                Assert.Fail("the data lane's GameState.Profile (merged in integration round 3) is a stub again");
            }
            Services.Register(game);
            Assert.That(Arena.ProfileName(), Is.EqualTo("SNOW WOLF"));
            var arena = NewArena();
            Assert.That(arena.Player.DisplayName, Is.EqualTo("SNOW WOLF"), "arena.gd: player.display_name = Game.profile.name");
            Assert.That(arena.Bot.DisplayName, Is.EqualTo(Arena.DUMMY_NAME));
        }

        /// <summary>The log Game.mark prints to: its lines in order.</summary>
        sealed class RecordingLog : ILog
        {
            public readonly List<string> Lines = new List<string>();

            public void Print(string line) => Lines.Add(line);
            public void Warn(string line) => Lines.Add("WARN " + line);
            public void Error(string line) => Lines.Add("ERROR " + line);
        }

        // A user folder with nothing in it (a new install's GameState).
        sealed class NoFiles : IFileStore
        {
            public string Root => "";
            public string Abs(string userPath) => userPath;
            public bool Exists(string userPath) => false;
            public string ReadText(string userPath) => null;
            public byte[] ReadBytes(string userPath) => null;
            public bool WriteText(string userPath, string text) => false;
            public bool WriteBytes(string userPath, byte[] data) => false;
            public bool Rename(string fromUserPath, string toUserPath) => false;
            public bool Remove(string userPath) => false;
            public string[] List(string userDirPath) => Array.Empty<string>();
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

        /// <summary>
        /// A HUD that records what the practice calls (Bind, ShowCenter, ReloadLayout); anything else fails the test (the
        /// pick panel, the banners, the results: STEPS 2b and 2c).
        /// </summary>
        sealed class RecordingHud : IHud
        {
            public int Binds;
            public int Reloads;             // ReloadLayout: apply_graphics, as the match starts and on each settings change
            public IPlayerControls BoundPlayer;
            public IArenaView BoundArena;
            public readonly List<string> Centers = new List<string>();
            public Color? CenterColor;

            static Exception Unexpected(string member) => new AssertionException("the practice does not call IHud." + member + " yet");

            public event Action PausePressed { add { } remove { } }       // (the pause menu: STEP 2b)

            public void Bind(IPlayerControls player, IArenaView arena)
            {
                Binds++;
                BoundPlayer = player;
                BoundArena = arena;
            }

            public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "")
            {
                Centers.Add(text + "|" + seconds.ToString(CultureInfo.InvariantCulture) + "|" + fsize.ToString(CultureInfo.InvariantCulture) + "|" + sub);
                CenterColor = color;
            }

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

            public int PickOpened;          // OpenWeaponPick: the prep's pick panel, the dummy's CHANGE GUN (Repick)
            public int PickClosed;          // CloseWeaponPick: the arena closed it (the prep ran out before a pick)
            public string PickPreselect;
            public float PickSeconds;
            public IReadOnlyDictionary<string, int> PickCooldown;
            public IReadOnlyList<bool> PickStrip;
            Action<string> onPicked;

            public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null)
            {
                Assert.That(options, Is.EqualTo(Weapons.PICKABLE), "the pick grid");
                PickOpened++;
                PickPreselect = preselect;
                PickSeconds = seconds;
                PickCooldown = cooldown;
                PickStrip = strip;
                onPicked = onPick;
            }

            // The panel's pick lands (a tap on a gun, or its timer).
            public void PickDone(string id) => onPicked(id);

            public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
                IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) => throw Unexpected(nameof(WatchWeaponPick));

            public void CloseWeaponPick() => PickClosed++;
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
