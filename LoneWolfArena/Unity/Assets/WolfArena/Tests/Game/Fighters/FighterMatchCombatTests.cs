using System;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// FighterMatchCombat (unity/squad STEP 1): flow's IMatchCombat over the combat lane's fighters, the one Arena.Create
    /// sets, read against the fighters' own numbers as fighter.gd keeps them on main 46a80e5: hp and hp_max (a room's HP
    /// rule), the stats (one MatchStats a fighter, refreshed at each read), last_hit_cause, gun() and weapon() (the id,
    /// the def's name and icon: Weapons.DEFS), round_over (no damage lands), round_taken (each attacker's HP this round,
    /// nobody's for a fall, cleared by a new round), a knocked fighter's HP (0), and arena.gd _conclude's victory: the
    /// player's victory_cam (the view holds: FighterTeamTests), nothing for a bot.
    /// </summary>
    public class FighterMatchCombatTests
    {
        GameObject parent;
        Camera camera;
        MotionWorld world;
        Func<double> keepClock;
        double now;
        Player player;
        Bot bot;
        FighterMatchCombat combat;

        [SetUp]
        public void MakeTheFighters()
        {
            Services.Reset();
            Services.Register<IAudio>(new SilentAudio());
            keepClock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject("FighterMatchCombatTests");
            camera = new GameObject("FighterMatchCombatTests camera", typeof(Camera)).GetComponent<Camera>();
            world = GreyboxMap.NewMotionWorld();
            player = Player.Create(parent.transform, camera, world);
            player.ResetForRound(new Vector3(0f, 0f, 0f), 0.0);
            bot = Bot.Create(parent.transform, world);
            bot.ResetForRound(new Vector3(6f, 0f, 0f), 0.0);
            combat = new FighterMatchCombat();
        }

        [TearDown]
        public void RemoveTheFighters()
        {
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (var r in parent.GetComponentsInChildren<Renderer>())
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            FighterBase.Clock = keepClock;
            Services.Reset();
        }

        [Test]
        public void HpAndHpMaxAreTheFightersOwn()
        {
            Assert.That(combat.Hp(bot), Is.EqualTo((float)FighterRules.MAX_HP));
            Assert.That(combat.HpMax(bot), Is.EqualTo((float)FighterRules.MAX_HP), "Fighter.MAX_HP without a room's rule");
            double took = bot.TakeDamage(60.0, "body", player, player.transform.position);
            Assert.That(took, Is.GreaterThan(0.0));
            Assert.That(combat.Hp(bot), Is.EqualTo(bot.Hp));
            Assert.That(combat.Hp(bot), Is.EqualTo((float)(FighterRules.MAX_HP - took)), "what the hit took");
            bot.HpMax = 150.0;
            Assert.That(combat.HpMax(bot), Is.EqualTo(150f), "a room's HP rule");
        }

        [Test]
        public void TheStatsAreTheFightersOwnInOneObjectAFighter()
        {
            FighterStats s = player.Stats;
            s.Kills = 2;
            s.Damage = 345.5;
            s.Headshots = 3;
            s.Shots = 17;
            s.Hits = 9;
            s.Taken = 120.25;
            MatchStats m = combat.Stats(player);
            Assert.That(m.Kills, Is.EqualTo(2));
            Assert.That(m.Damage, Is.EqualTo(345.5));
            Assert.That(m.Headshots, Is.EqualTo(3));
            Assert.That(m.Shots, Is.EqualTo(17));
            Assert.That(m.Hits, Is.EqualTo(9));
            Assert.That(m.Taken, Is.EqualTo(120.25));
            Assert.That(m.Accuracy, Is.EqualTo(9.0 / 17.0 * 100.0), "hits over shots");
            s.Kills = 3;
            s.Shots = 18;
            Assert.That(combat.Stats(player), Is.SameAs(m), "the scoreboard may read every frame: no new object");
            Assert.That(m.Kills, Is.EqualTo(3), "refreshed at each read");
            Assert.That(m.Shots, Is.EqualTo(18));
            Assert.That(combat.Stats(bot), Is.Not.SameAs(m), "one a fighter");
            Assert.That(combat.Stats(bot).Kills, Is.EqualTo(0));
        }

        [Test]
        public void TheLastHitsCauseIsTheFightersOwn()
        {
            Assert.That(combat.LastHitCause(bot), Is.EqualTo(""), "a new fighter");
            bot.TakeDamage(10.0, "body", player, player.transform.position, "frag");
            Assert.That(combat.LastHitCause(bot), Is.EqualTo("frag"));
            bot.TakeDamage(10.0, "zone", null, bot.transform.position, "zone");
            Assert.That(combat.LastHitCause(bot), Is.EqualTo("zone"));
            bot.TakeDamage(10.0, "body", player, player.transform.position);
            Assert.That(combat.LastHitCause(bot), Is.EqualTo(""), "a gun's hit has no cause");
        }

        [Test]
        public void TheGunIsTheRoundsGunAndTheWeaponTheOneInHand()
        {
            WeaponDef pick = Weapons.DEFS[Weapons.DEFAULT_PICK];
            Assert.That(combat.GunId(player), Is.EqualTo(Weapons.DEFAULT_PICK));
            Assert.That(combat.GunName(player), Is.EqualTo(pick.Name));
            Assert.That(combat.GunIcon(player), Is.EqualTo(pick.Icon));
            Assert.That(combat.WeaponId(player), Is.EqualTo(Weapons.DEFAULT_PICK), "the gun in hand");
            Assert.That(combat.WeaponName(player), Is.EqualTo(pick.Name));
            Assert.That(combat.WeaponIcon(player), Is.EqualTo(pick.Icon));

            player.SetLoadout("sniper");
            WeaponDef sniper = Weapons.DEFS["sniper"];
            Assert.That(combat.GunId(player), Is.EqualTo("sniper"));
            Assert.That(combat.GunName(player), Is.EqualTo(sniper.Name));
            Assert.That(combat.GunIcon(player), Is.EqualTo(sniper.Icon));

            player.SwitchWeapon(Weapons.FISTS);
            WeaponDef fists = Weapons.DEFS["fists"];
            Assert.That(combat.WeaponId(player), Is.EqualTo("fists"), "the fists in hand (the kill feed's FISTS)");
            Assert.That(combat.WeaponName(player), Is.EqualTo(fists.Name));
            Assert.That(combat.WeaponIcon(player), Is.EqualTo(fists.Icon));
            Assert.That(combat.GunId(player), Is.EqualTo("sniper"), "gun() stays the round's gun");

            player.SwitchWeapon(Weapons.SIDE);
            Assert.That(combat.WeaponId(player), Is.EqualTo(Weapons.SIDEARM));
            Assert.That(combat.WeaponName(player), Is.EqualTo(Weapons.DEFS[Weapons.SIDEARM].Name));
        }

        [Test]
        public void RoundOverHoldsTheDamageUntilTheNextRoundClearsIt()
        {
            combat.SetRoundOver(bot, true);
            Assert.That(bot.RoundOver, Is.True);
            Assert.That(bot.TakeDamage(50.0, "body", player, player.transform.position), Is.EqualTo(0.0), "no damage lands");
            Assert.That(combat.Hp(bot), Is.EqualTo((float)FighterRules.MAX_HP));
            combat.SetRoundOver(bot, false);
            Assert.That(bot.RoundOver, Is.False);
            Assert.That(bot.TakeDamage(50.0, "body", player, player.transform.position), Is.GreaterThan(0.0));
        }

        [Test]
        public void RoundTakenIsWhatEachAttackerTookThisRound()
        {
            double body = player.TakeDamage(40.0, "body", bot, bot.transform.position);
            double head = player.TakeDamage(40.0, "head", bot, bot.transform.position);
            Assert.That(body, Is.GreaterThan(0.0));
            Assert.That(head, Is.GreaterThan(0.0));
            Assert.That(combat.RoundTaken(player, bot), Is.EqualTo(body + head), "the ELIMINATED BY card's damage");
            Assert.That(combat.RoundTaken(bot, player), Is.EqualTo(0.0), "nothing the other way");
            Assert.That(combat.RoundTaken(player, null), Is.EqualTo(0.0), "nobody");
            player.TakeDamage(30.0, "fall", null, player.transform.position, "fall");
            Assert.That(combat.RoundTaken(player, bot), Is.EqualTo(body + head), "a fall is nobody's");
            player.ResetForRound(Vector3.zero, 0.0);
            Assert.That(combat.RoundTaken(player, bot), Is.EqualTo(0.0), "reset_for_round clears it");
        }

        [Test]
        public void AKnockedFightersHpIsZero()
        {
            player.Team = 0;
            bot.Team = 1;
            bot.TakeDamage(9999.0, "body", player, player.transform.position);
            Assert.That(bot.Knocked && bot.IsAlive, Is.True, "knocked, not out");
            Assert.That(combat.Hp(bot), Is.EqualTo(0f), "the scoreboard's HP: 0 while knocked");
        }

        [Test]
        public void TheVictoryIsThePlayersCameraNotABots()
        {
            combat.PlayVictory(bot);
            Assert.That(player.VictoryCam, Is.False, "a bot's victory is no camera of the player's");
            combat.PlayVictory(player);
            Assert.That(player.VictoryCam, Is.True, "arena.gd _conclude: player.victory_cam = true (the view: FighterTeamTests)");
        }

        /// <summary>The arenas' win is this one call, alone and in a team: what he chose in the wardrobe is read there.</summary>
        [Test]
        public void TheWinnersEmoteIsTheOneHeChose()
        {
            var game = new GameState(new EmptyFiles(), null, null, new MatchLog());
            Services.Register(game);
            Assert.That(Player.WinEmote(), Is.EqualTo(Emotes.Champion), "the game's own choice");
            combat.PlayVictory(player);
            Assert.That(player.WinsWithEmote, Is.True);
            player.ResetForRound(Vector3.zero, 0.0);
            game.Profile["victory_emote"] = "";
            combat.PlayVictory(player);
            Assert.That(player.VictoryCam && !player.WinsWithEmote, Is.True, "the cheer");
            game.Profile.Erase("victory_emote");
            game.Profile["emotes"] = "dhol";
            Assert.That(Player.WinEmote(), Is.EqualTo(Emotes.Dhol), "the first on his wheel");
        }

        sealed class SilentAudio : IAudio
        {
            public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0) { }
            public void PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0) { }
            public void PlayMusic(string soundName, double volumeDb = -3.0) { }
            public void StopMusic() { }
            public void DuckMusic(double db) { }
            public void PlayAmbience(string soundName, double volumeDb = -10.0) { }
            public void StopAmbience() { }
        }
    }
}
