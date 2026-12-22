using System;
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The fighters' team modes (unity/squad STEP 1: fighter.gd's and player.gd's team parts on main 46a80e5) on real
    /// fighters in the greybox's world: tests/team_rules_unit.gd's _test_fighters (ally_of, friendly fire, a
    /// teammate's frag, a fighter's own frag, HP gone: knocked, prone and staying down, hits on the knock HP, stand_up
    /// with REVIVE_HP, finished once, the 1 vs 1 never knocks); the bleed over BLEED_S at the physics ticks (not while
    /// frozen or revived); ignore_fighters' shots through teammates; the player's knock (the item away, FIRE let go,
    /// facing the aim); the eliminated view (the kit at death, the look down at the body, one cut to the killer after
    /// 1 s: its eye height, its pitch, CAM_DIST); FighterMatchCombat.PlayVictory's victory camera (the view holds); the
    /// HUD's views of a fighter.
    /// </summary>
    public class FighterTeamTests
    {
        const double DegToRad = Math.PI / 180.0;
        const float Frame = 1f / 60f;

        GameObject parent;
        Camera camera;
        MotionWorld world;
        Func<double> keepClock;
        double now;

        [SetUp]
        public void MakeTheWorld()
        {
            Services.Reset();
            Services.Register<IAudio>(new SilentAudio());
            keepClock = FighterBase.Clock;
            now = 100.0;
            FighterBase.Clock = () => now;
            parent = new GameObject("FighterTeamTests");
            camera = new GameObject("FighterTeamTests camera", typeof(Camera)).GetComponent<Camera>();
            world = GreyboxMap.NewMotionWorld();
        }

        [TearDown]
        public void RemoveTheWorld()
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

        Bot NewBot(int team, Vector3 at)
        {
            Bot b = Bot.Create(parent.transform, world);
            b.ResetForRound(at, 0.0);
            b.Team = team;
            return b;
        }

        Player NewPlayer(int team, Vector3 at)
        {
            Player p = Player.Create(parent.transform, camera, world);
            p.ResetForRound(at, 0.0);
            p.Team = team;
            return p;
        }

        [Test]
        public void AllyOfIsTheSameTeamNeverItselfNorTheOneVsOne()
        {
            Bot a = NewBot(0, new Vector3(0f, 0f, 0f));
            Bot b = NewBot(0, new Vector3(2f, 0f, 0f));
            Bot c = NewBot(1, new Vector3(4f, 0f, 0f));
            Bot solo = NewBot(-1, new Vector3(6f, 0f, 0f));
            Assert.That(a.AllyOf(b) && !a.AllyOf(c) && !a.AllyOf(a) && !solo.AllyOf(a) && !a.AllyOf(null), Is.True, "ally_of");
            Assert.That(((IFighterView)c).Team, Is.EqualTo(1), "IFighterView.Team is the fighter's team");
            Assert.That(((IFighterView)solo).Team, Is.EqualTo(-1), "the 1 vs 1: no teams");
        }

        [Test]
        public void FriendlyFireTakesNothingButAFightersOwnFragStillHurtsIt()
        {
            Bot a = NewBot(0, new Vector3(0f, 0f, 0f));
            Bot b = NewBot(0, new Vector3(2f, 0f, 0f));
            Assert.That(b.TakeDamage(60.0, "body", a, Vector3.zero), Is.EqualTo(0.0));
            Assert.That(b.HpValue, Is.EqualTo(FighterRules.MAX_HP), "friendly fire takes no HP");
            Assert.That(b.TakeDamage(60.0, "body", a, Vector3.zero, "frag"), Is.EqualTo(0.0));
            Assert.That(b.HpValue, Is.EqualTo(FighterRules.MAX_HP), "a teammate's frag takes no HP");
            Assert.That(a.TakeDamage(30.0, "body", a, Vector3.zero, "frag"), Is.GreaterThan(0.0));
            Assert.That(a.HpValue, Is.LessThan(FighterRules.MAX_HP), "a fighter's own frag still hurts it");
        }

        [Test]
        public void HpGoneInATeamMatchKnocksThenTheKnockHpTakesTheHitsAndAReviveStandsItUp()
        {
            Bot a = NewBot(0, new Vector3(0f, 0f, 0f));
            Bot c = NewBot(1, new Vector3(4f, 0f, 0f));
            var knocks = new List<(FighterBase victim, FighterBase killer, bool headshot)>();
            c.KnockedDown += (v, k, h) => knocks.Add((v, k, h));
            int died = 0;
            c.Died += (v, k, h) => died++;
            c.TakeDamage(9999.0, "head", a, Vector3.zero);
            Assert.That(c.IsAlive && c.Knocked && c.KnockHp == TeamRules.KNOCK_HP && c.HpValue == 0.0 && c.KnockedBy == a,
                Is.True, "HP gone in a team match: KNOCKED, not out");
            Assert.That(knocks.Count, Is.EqualTo(1));
            Assert.That(knocks[0], Is.EqualTo(((FighterBase)c, (FighterBase)a, true)), "knocked_down(victim, killer, headshot)");
            Assert.That(died, Is.EqualTo(0));
            FighterMotionState m = c.Motion;
            Assert.That(m.Stance, Is.EqualTo(Stance.Prone), "a knocked fighter lies prone");
            Assert.That(FighterMotion.SetStance(ref m, Stance.Stand, world), Is.False, "and stays down");
            Assert.That(FighterMotion.MoveSpeed(c.Motion), Is.EqualTo(TeamRules.KNOCK_SPEED).Within(1e-9), "crawling at KNOCK_SPEED");

            int finished = 0;
            c.KnockFinished += (v, k, h) => finished++;
            double took = c.TakeDamage(40.0, "body", a, Vector3.zero);
            Assert.That(took, Is.GreaterThan(0.0));
            Assert.That(c.KnockHp, Is.EqualTo(TeamRules.KNOCK_HP - took).Within(1e-9), "hits take knock HP");
            Assert.That(finished, Is.EqualTo(0));
            Assert.That(c.HpValue, Is.EqualTo(0.0), "not the HP");

            var revived = new List<FighterBase>();
            c.Revived += (v, by) => revived.Add(by);
            c.StandUp(TeamRules.REVIVE_HP, a);
            Assert.That(!c.Knocked && c.HpValue == TeamRules.REVIVE_HP && c.IsAlive, Is.True, "a revive stands it up with REVIVE_HP");
            Assert.That(c.Motion.Stance, Is.EqualTo(Stance.Stand), "standing (head room in the open hall)");
            Assert.That(revived, Is.EqualTo(new FighterBase[] { a }));

            c.TakeDamage(9999.0, "head", a, Vector3.zero);
            c.TakeDamage(9999.0, "head", a, Vector3.zero);
            Assert.That(c.Knocked && c.KnockHp == 0.0 && finished == 1 && c.IsAlive, Is.True,
                "knock HP gone: finished once, out on the referee's word");
            Assert.That(c.TakeDamage(10.0, "body", a, Vector3.zero), Is.EqualTo(0.0), "nothing more to take");
        }

        [Test]
        public void TheOneVsOneNeverKnocks()
        {
            Bot c = NewBot(1, new Vector3(4f, 0f, 0f));
            Bot solo = NewBot(-1, new Vector3(6f, 0f, 0f));
            solo.TakeDamage(9999.0, "head", c, Vector3.zero);
            Assert.That(!solo.IsAlive && !solo.Knocked, Is.True, "the 1 vs 1 never knocks");
        }

        [Test]
        public void AKnockedFighterNobodyRevivesBleedsOutInBleedS()
        {
            Bot a = NewBot(0, new Vector3(0f, 0f, 0f));
            Bot c = NewBot(1, new Vector3(4f, 0f, 0f));
            var finishes = new List<(FighterBase killer, bool headshot)>();
            c.KnockFinished += (v, k, h) => finishes.Add((k, h));
            c.TakeDamage(9999.0, "body", a, Vector3.zero);
            int ticks = (int)Math.Round(TeamRules.BLEED_S / FighterMotion.Dt);
            for (int i = 0; i < ticks - 1; i++)
                c.Tick();
            Assert.That(finishes, Is.Empty, "still bleeding a tick before BLEED_S");
            Assert.That(c.KnockHp, Is.EqualTo(TeamRules.KNOCK_HP / TeamRules.BLEED_S * FighterMotion.Dt).Within(1e-9));
            c.Tick();
            Assert.That(finishes.Count, Is.EqualTo(1), "bled out at BLEED_S");
            Assert.That(finishes[0].killer, Is.Null, "nobody's");
            Assert.That(c.LastHitCause, Is.EqualTo("bleed"));
            Assert.That(c.IsAlive && c.Knocked, Is.True, "down until the referee's word");
            c.Tick();
            Assert.That(finishes.Count, Is.EqualTo(1), "finished once");
        }

        [Test]
        public void AKnockedFighterDoesNotBleedFrozenOrWhileATeammateRevivesIt()
        {
            Bot a = NewBot(0, new Vector3(0f, 0f, 0f));
            Bot b = NewBot(1, new Vector3(2f, 0f, 0f));
            Bot c = NewBot(1, new Vector3(4f, 0f, 0f));
            c.TakeDamage(9999.0, "body", a, Vector3.zero);
            c.Frozen = true;
            for (int i = 0; i < 30; i++)
                c.Tick();
            Assert.That(c.KnockHp, Is.EqualTo(TeamRules.KNOCK_HP), "frozen");
            c.Frozen = false;
            c.RevivedBy = b;
            b.Reviving = c;
            Assert.That(b.Motion.Reviving, Is.True, "the reviver stands still (the movement's reviving)");
            for (int i = 0; i < 30; i++)
                c.Tick();
            Assert.That(c.KnockHp, Is.EqualTo(TeamRules.KNOCK_HP), "revived by a teammate");
            b.TakeDamage(9999.0, "body", a, Vector3.zero);
            Assert.That(b.Knocked && b.Reviving == null && !b.Motion.Reviving && b.ReviveT == 0.0, Is.True, "knocked: its revive stops");
            Assert.That(c.RevivedBy, Is.Null, "the teammate bleeds again");
            c.Tick();
            Assert.That(c.KnockHp, Is.LessThan(TeamRules.KNOCK_HP));
        }

        [Test]
        public void ShotsAndSightLinesPassThroughIgnoredTeammates()
        {
            Bot a = NewBot(0, new Vector3(-8f, 0f, 0f));
            Bot b = NewBot(0, new Vector3(0f, 0f, 0f));
            b.Tick();
            Physics.SyncTransforms();
            Vector3 chest = b.ChestPosition();
            Vector3 from = chest + Vector3.left * 2f;
            Assert.That(a.Trace(from, Vector3.right, 4f, Layers.HitscanMask, out RaycastHit hit), Is.True, "the teammate's zones are hit");
            Assert.That(HitZone.OwnerOf(hit.collider), Is.SameAs(b));
            a.IgnoreFighters(new FighterBase[] { b, a, null });
            bool through = !a.Trace(from, Vector3.right, 4f, Layers.HitscanMask, out hit) || HitZone.OwnerOf(hit.collider) != b;
            Assert.That(through, Is.True, "ignore_fighters: bullets pass through teammates");
            Assert.That(b.Trace(from, Vector3.right, 4f, Layers.HitscanMask, out hit) && HitZone.OwnerOf(hit.collider) == b, Is.False,
                "and a fighter never hits its own zones");
        }

        // player.gd's _shot_wait and _scope_hold (Player's private shotWait, scopeHold): what knock() resets
        static T PlayerField<T>(Player p, string name)
        {
            FieldInfo field = typeof(Player).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.That(field, Is.Not.Null, "Player." + name);
            return (T)field.GetValue(p);
        }

        [Test]
        public void AKnockedPlayerPutsItsItemAwayLetsGoOfFireAndFacesTheAim()
        {
            Player p = NewPlayer(0, new Vector3(0f, 0f, 0f));
            Bot e = NewBot(1, new Vector3(6f, 0f, 0f));
            p.SetLoadout("ar");
            p.SetFiring(true);
            Assert.That(p.Firing, Is.True);
            Assert.That(PlayerField<double>(p, "shotWait"), Is.EqualTo(0.0), "the press's first shot waits (_shot_wait)");
            p.TakeDamage(9999.0, "body", e, Vector3.zero);
            Assert.That(p.Knocked && p.IsAlive, Is.True);
            Assert.That(p.Firing, Is.False, "FIRE lets go");
            Assert.That(PlayerField<double>(p, "shotWait"), Is.EqualTo(-1.0), "no first shot waits (_shot_wait = -1)");
            Assert.That(p.FacingMode(), Is.EqualTo("aim"), "knocked: the body faces the crosshair");
            p.SetFiring(true);
            Assert.That(p.Firing, Is.False, "no firing while knocked");
        }

        [Test]
        public void AKnockPutsTheGrenadeInHandAway()
        {
            Player p = NewPlayer(0, new Vector3(0f, 0f, 0f));
            Bot e = NewBot(1, new Vector3(6f, 0f, 0f));
            int grenades = p.Grenades;
            p.UseGrenade();
            Assert.That(p.ReadyItem, Is.EqualTo("grenade"), "the grenade in hand");
            p.SetFiring(true);
            Assert.That(p.ItemHeld, Is.True, "FIRE holds it");
            p.TakeDamage(9999.0, "body", e, Vector3.zero);
            Assert.That(p.Knocked, Is.True);
            Assert.That(p.ReadyItem, Is.EqualTo(""), "put_away_item: nothing in hand");
            Assert.That(p.ItemHeld, Is.False, "nothing held on FIRE");
            p.SetFiring(false);
            Assert.That(p.Throwing, Is.False, "letting go of FIRE throws nothing");
            Assert.That(p.Grenades, Is.EqualTo(grenades), "the grenade is kept");
            p.UseGrenade();
            Assert.That(p.ReadyItem, Is.EqualTo(""), "no item in hand while knocked");
        }

        [Test]
        public void AKnockLetsGoOfASnipersHeldScope()
        {
            Player p = NewPlayer(0, new Vector3(0f, 0f, 0f));
            Bot e = NewBot(1, new Vector3(6f, 0f, 0f));
            p.SetLoadout("sniper");
            p.SetFiring(true);
            Assert.That(p.Ads, Is.True, "hold_fire_scope (on by default): FIRE held scopes in");
            Assert.That(PlayerField<bool>(p, "scopeHold"), Is.True, "_scope_hold");
            int ammo = p.Ammo;
            p.TakeDamage(9999.0, "body", e, Vector3.zero);
            Assert.That(p.Knocked, Is.True);
            Assert.That(PlayerField<bool>(p, "scopeHold"), Is.False, "_scope_hold = false");
            Assert.That(p.Ads, Is.False, "the sight down");
            p.SetFiring(false);
            Assert.That(p.Ammo, Is.EqualTo(ammo), "letting go of FIRE fires nothing");
        }

        [Test]
        public void AnEliminatedPlayerKeepsItsKitLooksDownAtTheBodyThenCutsToTheKiller()
        {
            Player p = NewPlayer(-1, new Vector3(0f, 0f, 0f));
            Bot killer = NewBot(-1, new Vector3(8f, 0f, 3f));
            killer.AimYaw = 1.1;
            killer.AimPitch = 0.3;
            for (int i = 0; i < 10; i++)
                p.Draw(1f, Frame);
            int walls = p.Shields, frags = p.Grenades, medkits = p.Medkits;
            p.Die(killer, false);
            Assert.That(GV.Int(p.KitAtDeath["walls"]), Is.EqualTo(walls));
            Assert.That(GV.Int(p.KitAtDeath["frags"]), Is.EqualTo(frags));
            Assert.That(GV.Int(p.KitAtDeath["medkits"]), Is.EqualTo(medkits));
            Assert.That(p.Spectating, Is.SameAs(killer));
            Assert.That(p.SpectatingNow(), Is.Null, "the fall first");
            for (int i = 0; i < 54; i++)                     // 0.9 s
                p.Draw(1f, Frame);
            Assert.That(p.Rig.OutView, Is.True);
            Assert.That(p.Rig.Watched, Is.Null, "still on the own body");
            Assert.That(p.SpectatingNow(), Is.Null);
            Assert.That(p.Rig.OutPitch, Is.LessThan(-30.0 * DegToRad).And.GreaterThan(-38.0 * DegToRad), "looking down at the body");
            Assert.That(p.Rig.SpringLength, Is.EqualTo(PlayerCamera.OUT_DIST).Within(0.01f), "4.5 m with nobody watched");
            Assert.That(p.Rig.CamY, Is.EqualTo(0.6).Within(0.05), "the rig sinks to 0.6 m");
            Assert.That(Vector3.Dot(camera.transform.forward, Vector3.down), Is.GreaterThan(0.5f), "the camera looks down");
            Assert.That(((IHudPlayerView)p).SpectatingNow(), Is.Null, "the HUD's: nobody yet");
            for (int i = 0; i < 12; i++)                     // past 1 s
                p.Draw(1f, Frame);
            Assert.That(p.SpectatingNow(), Is.SameAs(killer));
            var hud = (IHudPlayerView)p;
            Assert.That(hud.SpectatingNow(), Is.SameAs(killer),
                "the HUD's spectating_now is the killer too (the SPECTATING card: never a stand-in's null)");
            Assert.That(GV.Int(hud.KitAtDeath["walls"]), Is.EqualTo(walls), "the HUD's kit_at_death");
            Assert.That(p.Rig.Watched, Is.SameAs(killer), "one cut to the killer");
            Assert.That(p.Rig.OutYaw, Is.EqualTo((float)GMath.Wrapf(1.1, -Math.PI, Math.PI)).Within(1e-5f), "its aim's yaw at once");
            double pitch = GMath.Clampf(0.3 * 0.6, -25.0 * DegToRad, 15.0 * DegToRad) - 6.0 * DegToRad;
            Assert.That(p.Rig.OutPitch, Is.EqualTo((float)pitch).Within(1e-5f), "its pitch x 0.6, clamped, 6 deg lower");
            Assert.That(p.Rig.SpringLength, Is.EqualTo(PlayerCamera.CAM_DIST).Within(1e-5f), "CAM_DIST behind it");
            Assert.That(p.Rig.CamY, Is.EqualTo(killer.EyeHeightNow + 0.02).Within(1e-6), "at its eye height");
            Assert.That(p.Rig.RigPosition, Is.EqualTo(killer.transform.position + Vector3.up * (float)p.Rig.CamY));
            killer.Die(null, false);
            p.Draw(1f, Frame);
            Assert.That(p.SpectatingNow(), Is.Null, "a killer no longer up is not followed");
            p.ResetForRound(Vector3.zero, 0.0);
            Assert.That(p.Spectating, Is.Null);
            Assert.That(p.Rig.Watched, Is.Null);
            Assert.That(p.Rig.OutView, Is.False, "a new round: the living view");
            Assert.That(GV.Int(p.KitAtDeath["walls"]), Is.EqualTo(walls), "the kit at death stays, as Godot's");
        }

        [Test]
        public void TheFirstEliminatedViewBeginsWhereTheLastShotsRecoilHeldTheView()
        {
            Player p = NewPlayer(-1, new Vector3(0f, 0f, 0f));
            p.Draw(1f, Frame);
            p.Recoil.Pitch = 6.0;
            p.Draw(1f, Frame);
            Assert.That(p.Recoil.Pitch, Is.GreaterThan(3.0), "the climb is on the view");
            Vector3 living = camera.transform.forward;
            p.Die(null, false);
            p.Draw(1f, 1e-4f);                               // (a frame of hardly any time: nothing has turned yet)
            Assert.That(p.Rig.OutView, Is.True);
            Assert.That(Vector3.Angle(camera.transform.forward, living), Is.LessThan(0.1f),
                "player.gd _process: the nodes hold the last living frame's turn, the climb too");
        }

        [Test]
        public void ASelfEliminationWatchesNobody()
        {
            Player p = NewPlayer(-1, new Vector3(0f, 0f, 0f));
            p.Draw(1f, Frame);
            p.Die(p, false);
            Assert.That(p.Spectating, Is.Null);
            for (int i = 0; i < 90; i++)
                p.Draw(1f, Frame);
            Assert.That(p.Rig.Watched, Is.Null);
            Assert.That(p.Rig.OutPitch, Is.EqualTo(-38.0 * DegToRad).Within(0.02), "on the body");
        }

        [Test]
        public void PlayVictoryHoldsTheView()
        {
            Player p = NewPlayer(-1, new Vector3(0f, 0f, 0f));
            p.AimYaw = 0.4;
            for (int i = 0; i < 10; i++)
                p.Draw(1f, Frame);
            Quaternion before = camera.transform.rotation;
            new FighterMatchCombat().PlayVictory(p);
            Assert.That(p.VictoryCam, Is.True);
            Assert.That(p.FacingMode(), Is.EqualTo("aim"), "the victory pose faces the crosshair");
            p.AimYaw = 2.0;
            p.AimPitch = 0.5;
            for (int i = 0; i < 30; i++)
                p.Draw(1f, Frame);
            Assert.That(Quaternion.Angle(camera.transform.rotation, before), Is.LessThan(0.01f), "the view holds where the last kill left it");
            p.ResetForRound(Vector3.zero, 0.0);
            Assert.That(p.VictoryCam, Is.False, "reset_for_round");
        }

        [Test]
        public void TheHudReadsTheFightersViews()
        {
            Player p = NewPlayer(0, new Vector3(0f, 0f, 0f));
            Bot b = NewBot(1, new Vector3(4f, 0f, 0f));
            var kit = (IKitView)p;
            Assert.That(kit.KitSize, Is.EqualTo(p.WeaponCount));
            Assert.That(kit.AmmoOf(0), Is.EqualTo(p.WeaponAt(0).Ammo));
            Assert.That(kit.ReserveOf(0), Is.EqualTo(p.WeaponAt(0).Reserve));
            Assert.That(kit.AmmoOf(-1) + kit.AmmoOf(9) + kit.ReserveOf(9), Is.EqualTo(0), "0 for an index not carried");
            var hud = (IHudFighterView)b;
            Assert.That(hud.HpMax, Is.EqualTo((float)b.HpMax));
            Assert.That(hud.HeadPosition, Is.EqualTo(b.HeadPosition()));
            Assert.That(hud.ChestPosition, Is.EqualTo(b.ChestPosition()));
            var team = (ITeamFighterView)b;
            Assert.That(team.Knocked, Is.False);
            b.TakeDamage(9999.0, "body", p, Vector3.zero);
            Assert.That(team.Knocked, Is.True);
            Assert.That(team.KnockHp, Is.EqualTo((float)TeamRules.KNOCK_HP));
            Assert.That(team.Reviving, Is.Null);
            var me = (IHudPlayerView)p;
            Assert.That(me.LastShotTime, Is.EqualTo(-99.0), "before the first shot");
            Assert.That(me.SpectatingNow(), Is.Null);
            Vector3[] arc = me.GrenadeArc();
            Assert.That(arc.Length, Is.EqualTo(p.GrenadeArc().Count));
            Assert.That(me.GrenadeArc(), Is.SameAs(arc), "no array a frame");
        }

        [Test]
        public void TheCrosshairCoverTestsSegments()
        {
            Assert.That(FighterBase.SegmentDistance(Vector3.zero, Vector3.right * 2f, new Vector3(1f, 1f, 0f), new Vector3(1f, 3f, 0f)),
                Is.EqualTo(1f).Within(1e-6f), "crossing at a right angle, 1 m apart");
            Assert.That(FighterBase.SegmentDistance(Vector3.zero, Vector3.right, new Vector3(3f, 0f, 0f), new Vector3(4f, 0f, 0f)),
                Is.EqualTo(2f).Within(1e-6f), "on one line: end to end");
            Assert.That(FighterBase.SegmentDistance(Vector3.zero, Vector3.right, new Vector3(0.5f, 0.2f, 0f), new Vector3(0.5f, 0.2f, 0f)),
                Is.EqualTo(0.2f).Within(1e-6f), "a point");
            Player p = NewPlayer(-1, new Vector3(0f, 0f, 0f));
            p.Draw(1f, Frame);
            Physics.SyncTransforms();
            Assert.That(p.CoversCrosshair(10f), Is.True, "the body within 10 m of the crosshair's ray");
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
