using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using WolfArena.Save;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The team arena (unity/squad STEP 2: scripts/team_arena.gd offline, Arena.Team.cs and Arena.TeamRevive.cs) on the
    /// greybox, from TeamRules.OfflineMatch as Game.team_match: the fighters by the roster (the player in my_slot, the
    /// bots named and in their teams, the alcoves' spots by slot, the mode's name, the round goal), the read API (team_of,
    /// ally, members, team_leader, status_of, slot_stats), stage 2's length by team size, the zone's hurt and the loud
    /// stage change, the prep where every fighter picks its own gun (each bot in 1.5 to 3.5 s, the player's pick kept as
    /// last_pick), the fight's start, the revives (in range, REVIVE_S long; the stick, the distance, FIRE, the reviver's
    /// knock and another reviver stop or refuse one), the spectating of the nearest teammate UP (NEXT, the killer at the
    /// end), the shadows cut past SHADOW_CUT_M at LOW, the bots' teams (IBotTeam), the HUD's view (ITeamArenaView) and
    /// the 1 vs 1 left as it was. The referee's decisions, the rounds and the results (STEP 3) are ArenaTeamRoundsTests'.
    /// </summary>
    public class ArenaTeamTests
    {
        static readonly double Dt = FighterMotion.Dt;

        GameObject parent;
        Camera camera;
        MatchAudio audio;
        MatchLog log;
        GameState game;
        MatchHud hud;
        float scale3D;
        Func<double> keepClock;

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            keepClock = FighterBase.Clock;
            FighterBase.Clock = () => 100.0;
            audio = new MatchAudio();
            log = new MatchLog();
            game = new GameState(new EmptyFiles(), null, null, log);
            game.LoadAll();             // (a running game's settings: the picks save last_pick)
            Services.Register<IAudio>(audio);
            Services.Register(game);
            hud = new MatchHud();
            parent = new GameObject("ArenaTeamTests");
            camera = new GameObject("ArenaTeamTests camera", typeof(Camera)).GetComponent<Camera>();
            Time.timeScale = 1f;
        }

        [TearDown]
        public void RemoveTheScene()
        {
            Time.timeScale = 1f;
            foreach (Arena a in parent.GetComponentsInChildren<Arena>(true))
            {
                if (a.Map is IDisposable map)
                    map.Dispose();
                a.ZoneWall?.Dispose();
            }
            foreach (EffectsRunner r in Object.FindObjectsByType<EffectsRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                r.Release();
                Object.DestroyImmediate(r.gameObject);
            }
            foreach (var r in parent.GetComponentsInChildren<Renderer>(true))
                Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            FighterBase.Clock = keepClock;
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
        }

        Arena NewTeam(int playersATeam, int diff = 1) => NewTeam(TeamRules.OfflineMatch(playersATeam, "training", diff, "ME", "neon"));

        Arena NewTeam(GDict match) =>
            Arena.CreateTeam(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, match, hud);

        static void TickFor(Arena a, double seconds)
        {
            int n = (int)Math.Round(seconds / Dt);
            for (int i = 0; i < n; i++)
                a.Tick(Dt);
        }

        // the prep's end now: the next tick starts the fight (the bots still picking pick then)
        static void ToTheFight(Arena a)
        {
            a.PrepLeft = Dt * 0.5;
            a.Tick(Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight), "the fight");
        }

        static bool Frozen(FighterBase f) => f is Player p ? p.Frozen : ((Bot)f).Frozen;

        // `f` moved `metres` from the player along the arena's X (Unity space; both stay in team 0's alcove)
        static void NextToPlayer(Arena a, Bot f, float metres) =>
            f.Place(a.Player.transform.localPosition + new Vector3(metres, 0f, 0f));

        [Test]
        public void ADuoIsThePlayerAndThreeBotsInTwoTeams()
        {
            Arena a = NewTeam(2);
            Assert.That(a.IsTeamArena, Is.True);
            Assert.That(a.TeamSize, Is.EqualTo(2));
            Assert.That(a.Fighters, Has.Count.EqualTo(4));
            Assert.That(a.Roster, Has.Count.EqualTo(4));
            Assert.That(a.MySlot, Is.EqualTo(0));
            Assert.That(a.Player, Is.SameAs(a.SlotFighter(0)), "the player in my_slot");
            Assert.That(a.MyTeam, Is.EqualTo(0));
            Assert.That(a.Player.DisplayName, Is.EqualTo("ME"), "the roster's name");
            Assert.That(a.Player.gameObject.name, Is.EqualTo("Player"));
            var names = new HashSet<string>();
            for (int s = 1; s < 4; s++)
            {
                FighterBase f = a.SlotFighter(s);
                Assert.That(f, Is.InstanceOf<Bot>(), "a bot in slot " + s);
                Assert.That(f.Slot, Is.EqualTo(s));
                Assert.That(f.Team, Is.EqualTo(s < 2 ? 0 : 1), "team 0 = slots 0..n-1");
                Assert.That(f.gameObject.name, Is.EqualTo("Fighter" + s));
                string name = ((Bot)f).DisplayName;
                Assert.That(name, Does.StartWith("BOT "), "an empty name: BOT and one of BOT_NAMES");
                Assert.That(Arena.BOT_NAMES, Does.Contain(name.Substring(4)));
                Assert.That(names.Add(name), Is.True, "each bot its own name");
            }
            Assert.That(a.SlotFighter(4), Is.Null);
            Assert.That(a.SlotFighter(-1), Is.Null);
            Assert.That(a.Bot, Is.SameAs(a.SlotFighter(2)), "the 1 vs 1's bot: the first enemy");
            Assert.That(a.Members(0), Is.EqualTo(new[] { a.SlotFighter(0), a.SlotFighter(1) }));
            Assert.That(a.Members(1), Is.EqualTo(new[] { a.SlotFighter(2), a.SlotFighter(3) }));
            Assert.That(a.Members(2), Is.Empty);
            Assert.That(a.Mode, Is.EqualTo("training"));
            Assert.That(a.ModeName, Is.EqualTo("TRAINING GROUND · DUO"));
            Assert.That(a.Practice, Is.False, "never against the dummy");
            Assert.That(a.RoundsToWin, Is.EqualTo(TeamRules.TEAM_ROUNDS_TO_WIN), "no platform service: an exported game's goal");
            Assert.That(a.Referee.Slots, Has.Count.EqualTo(4), "the referee knows every slot's team");
            Assert.That(a.Referee.Winner(), Is.EqualTo(-1), "everyone up");
        }

        [Test]
        public void ASquadIsFourATeamWithTheLongerStage2()
        {
            Arena a = NewTeam(4);
            Assert.That(a.TeamSize, Is.EqualTo(4));
            Assert.That(a.Fighters, Has.Count.EqualTo(TeamRules.MAX_FIGHTERS));
            Assert.That(a.Members(0), Has.Count.EqualTo(4));
            Assert.That(a.Members(1), Has.Count.EqualTo(4));
            Assert.That(a.ModeName, Is.EqualTo("TRAINING GROUND · SQUAD"));
            Assert.That(a.Stage2Time(), Is.EqualTo(RoundRules.SQUAD_STAGE2_S));
            Assert.That(a.RoundTime(), Is.EqualTo(RoundRules.FightTime(RoundRules.SQUAD_STAGE2_S)));
            Assert.That(a.QuietStageChange(), Is.False, "DUO / SQUAD announce stage 2");
        }

        [Test]
        public void ADuosStage2IsTheOneVsOnes()
        {
            Arena a = NewTeam(2);
            Assert.That(a.Stage2Time(), Is.EqualTo(RoundRules.STAGE2_S));
            Assert.That(a.QuietStageChange(), Is.False);
        }

        [Test]
        public void AModeOtherThanTrainingIsLoneWolf()
        {
            Arena a = NewTeam(TeamRules.OfflineMatch(2, "duo", 1, "ME", "neon"));
            Assert.That(a.Mode, Is.EqualTo("duo"), "what the profile counts it as");
            Assert.That(a.ModeName, Is.EqualTo("LONE WOLF · DUO"));
        }

        [Test]
        public void EachTeamStandsInItsAlcoveBySlot()
        {
            Arena a = NewTeam(4);
            IMapBuilder map = a.Map;
            for (int s = 0; s < 8; s++)
            {
                FighterBase f = a.SlotFighter(s);
                bool teamA = s < 4;
                double yaw = teamA ? map.SpawnAYaw : map.SpawnBYaw;
                Vector3 spot = Arena.SpawnSpot(teamA ? map.SpawnA : map.SpawnB, yaw, s % 4);
                Golden.Near(f.transform.localPosition, spot, 1e-3f, "slot " + s + " at its team's spot " + (s % 4));
                Assert.That(f.AimYawNow, Is.EqualTo(yaw).Within(1e-5), "slot " + s + " facing into the hall");
            }
            Vector3 s0 = Arena.SpawnSpot(map.SpawnA, map.SpawnAYaw, 0), s1 = Arena.SpawnSpot(map.SpawnA, map.SpawnAYaw, 1);
            Vector3 s2 = Arena.SpawnSpot(map.SpawnA, map.SpawnAYaw, 2);
            Assert.That(Vector3.Distance(s0, s1), Is.EqualTo((float)(2.0 * TeamRules.SPAWN_SIDE)).Within(1e-4f), "two beside the middle line");
            Assert.That(Vector3.Distance(s0, s2), Is.EqualTo((float)TeamRules.SPAWN_BACK).Within(1e-4f), "two more deeper in");
            Assert.That(Vector3.Distance(s2, map.SpawnB), Is.GreaterThan(Vector3.Distance(s0, map.SpawnB)), "deeper in: farther from the hall");
        }

        [Test]
        public void TheReadApiTellsTeamsLeadersAndStatus()
        {
            Arena a = NewTeam(2);
            FighterBase mate = a.SlotFighter(1), foe = a.SlotFighter(2);
            Assert.That(a.TeamOf(foe), Is.EqualTo(1));
            Assert.That(a.TeamOf(null), Is.EqualTo(-1));
            Assert.That(a.Ally(a.Player) && a.Ally(mate) && !a.Ally(foe) && !a.Ally(null), Is.True, "ally: the player's team");
            Assert.That(a.TeamLeader(0), Is.SameAs(a.Player), "offline the player's team: the player");
            Assert.That(a.TeamLeader(1), Is.SameAs(foe), "a team of bots: its first member");
            Assert.That(a.TeamLeader(5), Is.Null);
            Assert.That(a.StatusOf(mate), Is.EqualTo("up"));
            mate.Knock(foe);
            Assert.That(a.StatusOf(mate), Is.EqualTo("knocked"));
            mate.Die(foe);
            Assert.That(a.StatusOf(mate), Is.EqualTo("out"));
            Assert.That(a.StatusOf(null), Is.EqualTo("out"));
            a.Referee.Leave(foe.Slot);
            Assert.That(a.StatusOf(foe), Is.EqualTo("left"), "the referee's word first");
        }

        [Test]
        public void AnAllHumanMatchKnowsNoLeaderOfItsTeams()
        {
            GDict match = TeamRules.OfflineMatch(2, "training", 1, "ME", "neon");
            match["multi"] = true;
            Arena a = NewTeam(match);
            Assert.That(a.AllHuman, Is.True);
            Assert.That(a.TeamLeader(0), Is.Null);
            Assert.That(a.TeamLeader(1), Is.Null);
        }

        [Test]
        public void SlotStatsAreTheFightersNumbersOrWhatWasSent()
        {
            Arena a = NewTeam(2);
            FighterBase mate = a.SlotFighter(1);
            mate.Knocks = 2;
            mate.Revives = 1;
            GDict st = a.SlotStats(1);
            Assert.That(st.Keys(), Is.EqualTo(new[] { "shots", "hits", "headshots", "damage", "kills", "taken", "healed", "knocks",
                "revives", "deaths" }));
            Assert.That(st["knocks"], Is.EqualTo(2L));
            Assert.That(st["revives"], Is.EqualTo(1L));
            Assert.That(st["deaths"], Is.EqualTo(0L));
            Assert.That(a.SlotStats(7).IsEmpty(), Is.True, "no fighter in the slot");
            var sent = new GDict { { "kills", 3L } };
            a.FinalStats[1] = sent;
            Assert.That(a.SlotStats(1), Is.SameAs(sent), "the other phone's final numbers");
        }

        [Test]
        public void TheZoneHurtsEveryLivingFighter()
        {
            Arena a = NewTeam(2);
            FighterBase foe = a.SlotFighter(2);
            Assert.That(a.ZoneHurts(a.Player), Is.True);
            Assert.That(a.ZoneHurts((IFighterView)foe), Is.True, "offline every fighter runs here");
            foe.Die(null);
            Assert.That(a.ZoneHurts((IFighterView)foe), Is.False);
        }

        [Test]
        public void ThePrepLetsEveryFighterPickItsOwnGun()
        {
            Arena a = NewTeam(2);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            Assert.That(a.PrepLeft, Is.EqualTo(TeamRules.TEAM_PREP_S));
            Assert.That(a.PickNote, Is.EqualTo("EVERY FIGHTER PICKS A GUN"));
            Assert.That(hud.Calls, Does.Contain("OpenWeaponPick"), "the player's panel");
            Assert.That(a.PickedWeapon, Is.EqualTo(""));
            Assert.That(a.Player.Frozen, Is.False, "the player walks its alcove");
            Assert.That(a.Player.HoldFire, Is.True);
            Assert.That(a.PickTimer(0), Is.EqualTo(-1.0), "the player picks on the panel");
            for (int s = 1; s < 4; s++)
            {
                FighterBase b = a.SlotFighter(s);
                Assert.That(((Bot)b).Waiting && !Frozen(b) && b.HoldFire, Is.True, "bot " + s + " waits for the doors, holding fire");
                Assert.That(a.PickTimer(s), Is.InRange(1.5, 3.5), "bot " + s + " picks in 1.5 to 3.5 s");
            }
            TickFor(a, 3.6);
            for (int s = 1; s < 4; s++)
            {
                Assert.That(a.PickTimer(s), Is.EqualTo(-1.0), "bot " + s + " picked");
                string id = a.PickedBySlot[s];
                Assert.That(Weapons.PICKABLE, Does.Contain(id));
                Assert.That(a.SlotFighter(s).WeaponId(Weapons.GUN), Is.EqualTo(id), "its gun this round");
            }
            Assert.That(a.PickedBySlot.ContainsKey(0), Is.False, "the player has not picked");
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
        }

        [Test]
        public void TheBotsOfATeamAreNoDollsBeforeTheDoorsOpen_AndStandAtTheirPlacesAsTheyDo()
        {
            Arena a = NewTeam(4);
            var bots = new List<Bot>();
            var home = new List<Vector3>();
            var yaw = new List<double>();
            for (int s = 1; s < 8; s++)
            {
                bots.Add((Bot)a.SlotFighter(s));
                home.Add(a.SlotFighter(s).transform.localPosition);
                yaw.Add(a.SlotFighter(s).AimYawNow);
            }
            int looked = 0, walked = 0;
            var far = new double[bots.Count];
            var turned = new double[bots.Count];
            while (a.Phase == ArenaPhase.Prep)
            {
                bool last = a.PrepLeft < 1.3;
                a.Tick(Dt);
                for (int i = 0; i < bots.Count && a.Phase == ArenaPhase.Prep; i++)
                {
                    Bot b = bots[i];
                    b.Hear(a.Player.transform.localPosition, 1.0);
                    b.Tick();
                    Vector3 off = b.transform.localPosition - home[i];
                    off.y = 0f;
                    double turn = Math.Abs(GMath.Wrapf(b.AimYaw - yaw[i], -Math.PI, Math.PI)) * 180.0 / Math.PI;
                    far[i] = Math.Max(far[i], off.magnitude);
                    turned[i] = Math.Max(turned[i], turn);
                    Assert.That(b.Waiting && b.HoldFire && !b.HasInfo, Is.True, "bot " + (i + 1) + " waits, holds its fire and hears nothing");
                    if (last)
                        Assert.That(off.magnitude < 0.08 && turn < 1.0 && b.Motion.Stance == Stance.Stand, Is.True,
                            "bot " + (i + 1) + " stands at its place and faces the way out");
                }
            }
            for (int i = 0; i < bots.Count; i++)
            {
                Assert.That(far[i], Is.LessThan(BotWait.FAR_M), "bot " + (i + 1) + " stays near its place");
                Assert.That(bots[i].Wait.Acts, Is.GreaterThan(0), "bot " + (i + 1) + " does something");
                Assert.That(bots[i].Waiting || Frozen(bots[i]) || bots[i].HoldFire, Is.False, "bot " + (i + 1) + " is let go");
                walked += far[i] > 0.7 ? 1 : 0;
                looked += turned[i] > 39.0 ? 1 : 0;
            }
            Assert.That(walked, Is.GreaterThan(0), "one of the seven walked a step or two");
            Assert.That(looked, Is.GreaterThan(1), "and some looked to a side");

            // the round's end holds them still, and the next one's wait begins anew
            Bot one = bots[0];
            one.WaitForTheDoors(1.0, 5UL);
            one.Frozen = true;
            Assert.That(one.Waiting, Is.False);
            one.WaitForTheDoors(1.0, 5UL);
            one.ResetForRound(home[0], yaw[0]);
            Assert.That(one.Waiting, Is.False);
        }

        [Test]
        public void TheMenOfATeamSetOffOneAfterTheOther()
        {
            Arena a = NewTeam(4);
            ToTheFight(a);
            for (int t = 0; t < 2; t++)
            {
                var waits = new List<int>();
                for (int s = 0; s < 8; s++)
                    if (a.SlotFighter(s) is Bot b && b.Team == t)
                    {
                        Assert.That(Frozen(b) || b.HoldFire, Is.False, "bot " + s + " is let go with the others");
                        waits.Add((int)Math.Round(b.StartsIn / Arena.START_GAP_S));
                    }
                waits.Sort();
                Assert.That(waits, Has.Count.EqualTo(t == 0 ? 3 : 4));
                Assert.That(waits, Is.Unique, "no two men of a team take their first step in one tick");
                Assert.That(waits[waits.Count - 1], Is.LessThanOrEqualTo(3), "the last one after 0.6 s");
            }
            for (int i = 0; i < 42; i++)                // (0.7 s; in the game each bot's own FixedUpdate)
                for (int s = 1; s < 8; s++)
                    ((Bot)a.SlotFighter(s)).Tick();
            for (int s = 1; s < 8; s++)
                Assert.That(((Bot)a.SlotFighter(s)).StartsIn, Is.Zero, "bot " + s + " has set off");
        }

        [Test]
        public void ThePlayersPickIsKeptAsTheLastPick()
        {
            Arena a = NewTeam(2);
            a.OnTeamWeaponPicked("sg");
            Assert.That(game.Settings["last_pick"], Is.EqualTo("sg"), "saved as the setting last_pick");
            Assert.That(a.PickedWeapon, Is.EqualTo("sg"));
            Assert.That(a.PickedBySlot[0], Is.EqualTo("sg"));
            Assert.That(a.Player.WeaponId(Weapons.GUN), Is.EqualTo("sg"));
            a.OnTeamWeaponPicked("nope");
            Assert.That(a.PickedWeapon, Is.EqualTo(Weapons.DEFAULT_PICK), "not a gun of PICKABLE: DEFAULT_PICK");
        }

        /// Nobody waits for the rest of the pick's time once the one player here has his gun: the bots have picked by then.
        [Test]
        public void ThePrepGoesOnOnceThePlayerHasPicked()
        {
            Arena a = NewTeam(2);
            TickFor(a, 0.5);
            Assert.That(a.PrepLeft, Is.EqualTo(TeamRules.TEAM_PREP_S - 0.5).Within(1e-9));
            a.OnTeamWeaponPicked("sg");
            const double Seen = RoundRules.PICK_SEEN_S + Arena.PREP_SHORT;
            Assert.That(a.PrepLeft, Is.EqualTo(Seen));
            TickFor(a, 3.5);
            for (int s = 1; s < 4; s++)
                Assert.That(a.PickedBySlot.ContainsKey(s), Is.True, "bot " + s + " picked meanwhile");
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Prep));
            a.OnTeamWeaponPicked("ak");
            Assert.That(a.PrepLeft, Is.EqualTo(Seen - 3.5).Within(1e-9), "a change of mind makes nothing longer");
            TickFor(a, Seen - 3.5 + Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(a.PickedWeapon, Is.EqualTo("ak"));
        }

        [Test]
        public void TheFightStartsWhenThePrepRunsOut()
        {
            game.Settings["last_pick"] = "smg";
            Arena a = NewTeam(2);
            TickFor(a, TeamRules.TEAM_PREP_S + Dt);
            Assert.That(a.Phase, Is.EqualTo(ArenaPhase.Fight));
            Assert.That(hud.Calls, Does.Contain("CloseWeaponPick"), "the player had not picked: the panel closes");
            Assert.That(a.PickedWeapon, Is.EqualTo("smg"), "the gun last picked");
            Assert.That(a.PickNote, Is.EqualTo(""));
            for (int s = 0; s < 4; s++)
            {
                FighterBase f = a.SlotFighter(s);
                Assert.That(!f.HoldFire && !Frozen(f), Is.True, "slot " + s + " free to move and fire");
                Assert.That(a.PickedBySlot.ContainsKey(s), Is.True, "slot " + s + " has its gun");
            }
            Assert.That(a.TimeLeft, Is.EqualTo(a.RoundTime()).Within(Dt * 1.5), "the round's clock");
            Assert.That(a.ZoneWall.Visible, Is.True, "the zone's wall shown");
            Assert.That(hud.Calls, Does.Contain("ShowRoundBanner 1|" + a.MapName + "|" + a.RoundSub(1)), "round 1's band");
            Assert.That(audio.Calls, Does.Contain("Play countdown_go 0"));
            Assert.That(audio.Calls.FindAll(c => c == "Play countdown_beep -2"), Has.Count.EqualTo(3), "beeps at 3, 2 and 1");
            Assert.That(a.Counted, Is.True);
            Assert.That(game.Profile["matches"], Is.EqualTo(1L), "round 1's fight counts the match");
        }

        [Test]
        public void OneBotAloneHelpsAKnockedPlayerUp_TheNearestThatHasPeace()
        {
            Arena a = NewTeam(4);
            ToTheFight(a);
            Player p = a.Player;
            var m = new[] { (Bot)a.SlotFighter(1), (Bot)a.SlotFighter(2), (Bot)a.SlotFighter(3) };
            for (int i = 0; i < 3; i++)
                NextToPlayer(a, m[i], 4f + 4f * i);
            Assert.That(a.HelperOf(p), Is.Null, "he is up");
            Assert.That(a.HelperOf(null), Is.Null);
            p.Knock((Bot)a.SlotFighter(4));
            Assert.That(a.HelperOf(p), Is.SameAs(m[0]), "4 m from him");
            for (int i = 0; i < 3; i++)
                Assert.That(m[i].HelpsNow() == p, Is.EqualTo(i == 0), "bot " + (i + 1));

            // somebody comes into its sight: half a second later at the latest the next one goes
            m[0].LastSeenTime = 100.0 - 0.7;
            Assert.That(m[0].CanHelp, Is.False);
            TickFor(a, BotRules.HELPER_S + 2 * Dt);
            Assert.That(a.HelperOf(p), Is.SameAs(m[1]), "8 m from him");
            m[1].LastAttackedTime = 100.0 - 0.7;
            m[0].LastSeenTime = 100.0 - 0.9;
            m[0].State = BotRules.S.HEAL;
            TickFor(a, BotRules.HELPER_S + 2 * Dt);
            Assert.That(a.HelperOf(p), Is.SameAs(m[2]), "one is shot at, one heals: 12 m from him");
            m[2].Knock((Bot)a.SlotFighter(4));
            TickFor(a, BotRules.HELPER_S + 2 * Dt);
            Assert.That(a.HelperOf(p), Is.Null, "nobody");

            // a shot it hears does not hold it back (its enemy counts as seen a second ago then)
            m[0].State = BotRules.S.SEARCH;
            m[0].LastSeenTime = -999.0;
            m[0].Hear(p.transform.localPosition, 1.0);
            Assert.That(m[0].LastSeenTime, Is.EqualTo(99.0));
            TickFor(a, BotRules.HELPER_S + 2 * Dt);
            Assert.That(a.HelperOf(p), Is.SameAs(m[0]));

            // too late: he has bled out before it could help him
            p.KnockHp = 5.5 * TeamRules.KNOCK_HP / TeamRules.BLEED_S;
            TickFor(a, BotRules.HELPER_S + 2 * Dt);
            Assert.That(a.HelperOf(p), Is.Null, "5.5 s left, 4 m to go");
            p.KnockHp = TeamRules.KNOCK_HP;
            NextToPlayer(a, m[0], 26f);
            TickFor(a, BotRules.HELPER_S + 2 * Dt);
            Assert.That(a.HelperOf(p), Is.Null, "26 m off");

            // whoever is at it already goes on
            NextToPlayer(a, m[0], 1.4f);
            Assert.That(a.StartRevive(m[0], p), Is.True);
            Assert.That(a.HelperOf(p), Is.SameAs(m[0]));
        }

        [Test]
        public void BesideHimItSetsUpAWallTowardTheEnemyItKnowsOf_ThenHelpsHimUp()
        {
            double now = 100.0;
            FighterBase.Clock = () => now;
            Arena a = NewTeam(2, 2);
            ToTheFight(a);
            Player p = a.Player;
            var b = (Bot)a.SlotFighter(1);
            NextToPlayer(a, b, 1.4f);
            p.Knock((Bot)a.SlotFighter(2));
            Assert.That(b.Shields, Is.GreaterThan(0));
            Assert.That(b.RunTeamErrand(Dt, false), Is.True);
            Assert.That(p.RevivedBy, Is.SameAs(b), "it kneels down to him");
            Assert.That(parent.GetComponentsInChildren<ShieldWall>(), Is.Empty, "it knows of nobody: no wall");

            int walls = 0;
            const int Times = 40;
            for (int i = 0; i < Times; i++)
            {
                now += 20.0;
                a.CancelRevive(b);
                b.SetShields(3);
                b.SeedRng((ulong)(i + 1));
                b.HasInfo = true;
                b.LastSeenPos = b.Motion.Position + new GVec3(9f, 0f, 0f);
                b.LastSeenTime = now - 3.0;
                Physics.SyncTransforms();
                int had = b.Shields;
                Assert.That(b.RunTeamErrand(Dt, false), Is.True);
                Assert.That(p.RevivedBy, Is.SameAs(b));
                walls += had - b.Shields;
                int left = b.Shields;
                a.CancelRevive(b);
                Assert.That(b.RunTeamErrand(Dt, false), Is.True);
                Assert.That(b.Shields, Is.EqualTo(left), "one wall, not one after the other");
                foreach (ShieldWall w in parent.GetComponentsInChildren<ShieldWall>())
                    Object.DestroyImmediate(w.gameObject);
            }
            Assert.That(walls, Is.InRange(Times * 0.75, Times), "HARD: nine times of ten");
        }

        [Test]
        public void ARevivesRunsItsTimeNextToTheKnockedMate()
        {
            Arena a = NewTeam(2);
            Player p = a.Player;
            var mate = (Bot)a.SlotFighter(1);
            FighterBase foe = a.SlotFighter(2);
            mate.Knock(foe);
            NextToPlayer(a, mate, 1.5f);
            Assert.That(a.ReviveCandidate(p), Is.Null, "in the prep: no revive");
            Assert.That(a.StartRevive(p, mate), Is.False);
            ToTheFight(a);
            NextToPlayer(a, mate, 3f);
            Assert.That(a.ReviveCandidate(p), Is.Null, "3 m away: out of REVIVE_RANGE");
            Assert.That(a.StartRevive(p, mate), Is.False, "too far");
            NextToPlayer(a, mate, 1.5f);
            Assert.That(a.ReviveCandidate(p), Is.SameAs(mate), "a knocked teammate in range");
            Assert.That(a.ReviveProgress(mate), Is.EqualTo(-1.0), "nobody revives it");
            Assert.That(a.StartRevive(p, mate), Is.True);
            Assert.That(p.Reviving, Is.SameAs(mate));
            Assert.That(mate.RevivedBy, Is.SameAs(p));
            Assert.That(p.Firing, Is.False);
            Assert.That(a.ReviveProgress(mate), Is.EqualTo(0.0));
            Assert.That(a.StartRevive(p, mate), Is.True, "already reviving it");
            Assert.That(a.ReviveCandidate(p), Is.SameAs(mate), "its own revive's target stays the candidate");
            TickFor(a, 1.0);
            Assert.That(a.ReviveProgress(mate), Is.EqualTo(1.0 / TeamRules.REVIVE_S).Within(1e-6), "a second of REVIVE_S");
            Assert.That(p.ReviveT, Is.EqualTo(1.0).Within(1e-6));
            TickFor(a, TeamRules.REVIVE_S - 1.0 + Dt);
            Assert.That(p.Reviving, Is.Null, "done at REVIVE_S");
            Assert.That(p.ReviveT, Is.EqualTo(0.0));
            Assert.That(mate.RevivedBy, Is.Null);
            Assert.That(a.ReviveProgress(mate), Is.EqualTo(-1.0));
        }

        [Test]
        public void ARevivesStopsOnTheStickTheDistanceFireOrAKnock()
        {
            Arena a = NewTeam(2);
            ToTheFight(a);
            Player p = a.Player;
            var mate = (Bot)a.SlotFighter(1);
            FighterBase foe = a.SlotFighter(2);
            mate.Knock(foe);
            NextToPlayer(a, mate, 1.5f);

            Assert.That(a.StartRevive(p, mate), Is.True);
            p.MoveDir = new Vector2(0.1f, 0.1f);
            a.Tick(Dt);
            Assert.That(p.Reviving, Is.SameAs(mate), "the stick within 0.2: it holds");
            p.MoveDir = new Vector2(0f, 0.5f);
            a.Tick(Dt);
            Assert.That(p.Reviving, Is.Null, "the stick past 0.2");
            Assert.That(mate.RevivedBy, Is.Null, "it bleeds again");
            p.MoveDir = Vector2.zero;

            Assert.That(a.StartRevive(p, mate), Is.True);
            NextToPlayer(a, mate, 2.4f);
            a.Tick(Dt);
            Assert.That(p.Reviving, Is.SameAs(mate), "2.4 m: within REVIVE_CANCEL_M");
            NextToPlayer(a, mate, 2.7f);
            a.Tick(Dt);
            Assert.That(p.Reviving, Is.Null, "farther apart than REVIVE_CANCEL_M");

            NextToPlayer(a, mate, 1.5f);
            Assert.That(a.StartRevive(p, mate), Is.True);
            p.SetFiring(true);
            Assert.That(p.Reviving, Is.Null, "FIRE cancels it");
            Assert.That(mate.RevivedBy, Is.Null);
            p.SetFiring(false);

            Assert.That(a.StartRevive(p, mate), Is.True);
            a.CancelRevive(p);
            Assert.That(p.Reviving, Is.Null, "cancel_revive");
            Assert.DoesNotThrow(() => a.CancelRevive(p), "nothing to cancel");
            Assert.DoesNotThrow(() => a.CancelRevive(null));

            Assert.That(a.StartRevive(p, mate), Is.True);
            p.Knock(foe);
            Assert.That(p.Reviving, Is.Null, "the reviver knocked");
            Assert.That(mate.RevivedBy, Is.Null);
            Assert.That(a.StartRevive(p, mate), Is.False, "a knocked fighter revives nobody");
            Assert.That(a.ReviveCandidate(p), Is.Null);
        }

        [Test]
        public void OneReviverATargetAndOneTargetAReviver()
        {
            Arena a = NewTeam(4);
            ToTheFight(a);
            Player p = a.Player;
            var m1 = (Bot)a.SlotFighter(1);
            var m2 = (Bot)a.SlotFighter(2);
            var m3 = (Bot)a.SlotFighter(3);
            var foe = (Bot)a.SlotFighter(4);
            m1.Knock(foe);
            NextToPlayer(a, m1, 1.5f);
            NextToPlayer(a, m2, 1.0f);
            foe.Knock(p);
            NextToPlayer(a, foe, 0.5f);
            Assert.That(a.ReviveCandidate(p), Is.SameAs(m1), "a knocked enemy is nobody's to revive");
            Assert.That(a.StartRevive(p, foe), Is.False, "not a teammate");
            Assert.That(a.StartRevive(p, m2), Is.False, "not knocked");
            Assert.That(a.StartRevive(m2, m1), Is.True, "a bot revives too");
            Assert.That(a.StartRevive(p, m1), Is.False, "another revives it");
            Assert.That(a.ReviveCandidate(p), Is.Null, "revived by another");
            m3.Knock(foe);
            NextToPlayer(a, m3, 1.2f);
            Assert.That(a.ReviveCandidate(p), Is.SameAs(m3));
            Assert.That(a.StartRevive(m2, m3), Is.False, "it revives another already");
            Assert.That(a.StartRevive(p, m3), Is.True);
            m3.Die(foe);
            a.Tick(Dt);
            Assert.That(p.Reviving, Is.Null, "the target out: the revive stops");
            Assert.That(m2.Reviving, Is.SameAs(m1), "the other revive goes on");
        }

        [Test]
        public void OutOfTheRoundTheCameraFollowsTheNearestMateUp()
        {
            Arena a = NewTeam(4);
            ToTheFight(a);
            Player p = a.Player;
            FighterBase m1 = a.SlotFighter(1), m2 = a.SlotFighter(2), m3 = a.SlotFighter(3), foe = a.SlotFighter(4);
            a.SpectateKiller = foe;
            Assert.That(a.Spectated(), Is.Null, "alive: its own view");
            a.SpectateNext();
            Assert.That(p.Spectating, Is.Null, "alive: no NEXT");
            p.Die(foe);
            a.Tick(Dt);
            // slot 2 stands SPAWN_BACK (2 m) behind the player's spot, slot 1 two SPAWN_SIDE (2.4 m) beside it
            Assert.That(p.Spectating, Is.SameAs(m2), "the nearest teammate UP, not the killer");
            Assert.That(a.Spectated(), Is.Null, "spectating_now: not before the fall was shown (the camera's frames count it)");
            a.SpectateNext();
            Assert.That(p.Spectating, Is.SameAs(m3), "NEXT: the next one UP in slot order");
            a.SpectateNext();
            Assert.That(p.Spectating, Is.SameAs(m1), "and round again");
            a.Tick(Dt);
            Assert.That(p.Spectating, Is.SameAs(m1), "a teammate UP stays followed");
            m1.Knock(foe);
            a.Tick(Dt);
            Assert.That(p.Spectating, Is.SameAs(m2), "knocked: the nearest UP again");
            m2.Knock(foe);
            m3.Knock(foe);
            a.Tick(Dt);
            Assert.That(p.Spectating, Is.SameAs(m2), "nobody UP: the knocked one stays");
            a.SpectateNext();
            Assert.That(p.Spectating, Is.SameAs(m2), "nobody UP: no NEXT");
            m2.Die(foe);
            a.Tick(Dt);
            Assert.That(p.Spectating, Is.SameAs(foe), "the one followed out: the killer");
            foe.Die(null);
            a.Tick(Dt);
            Assert.That(p.Spectating, Is.Null, "the killer out too: its own view");
        }

        [Test]
        public void FarFightersCastNoShadowAtLowAndMedium()
        {
            game.Settings["graphics"] = 0L;
            Arena a = NewTeam(2);
            var foe = (Bot)a.SlotFighter(2);
            var casting = new List<Renderer>();
            foreach (Renderer r in foe.Body.GetComponentsInChildren<Renderer>(true))
            {
                if (r.shadowCastingMode == ShadowCastingMode.On)
                    casting.Add(r);
            }
            Assert.That(casting, Is.Not.Empty, "the drawn body casts a shadow");
            a.Tick(Dt);
            Assert.That(a.ShadowCut(2) && a.ShadowCut(3), Is.True, "the other team's alcove, past SHADOW_CUT_M");
            Assert.That(a.ShadowCut(1), Is.False, "the teammate beside the player");
            Assert.That(a.ShadowCut(0), Is.False, "never the player");
            foreach (Renderer r in casting)
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.Off), r.name);
            game.Settings["graphics"] = 2L;
            a.Tick(Dt);
            Assert.That(a.ShadowCut(2), Is.True, "checked SHADOW_CUT_S apart");
            TickFor(a, TeamRules.SHADOW_CUT_S);
            Assert.That(a.ShadowCut(2), Is.False, "HIGH: every shadow");
            foreach (Renderer r in casting)
                Assert.That(r.shadowCastingMode, Is.EqualTo(ShadowCastingMode.On), r.name + " back");
        }

        [Test]
        public void TheBotsJoinTheirTeams()
        {
            Arena a = NewTeam(2, 2);
            var b1 = (Bot)a.SlotFighter(1);
            var b2 = (Bot)a.SlotFighter(2);
            var b3 = (Bot)a.SlotFighter(3);
            Assert.That(b1.TeamArena, Is.SameAs(a));
            Assert.That(b1.Allies, Is.EqualTo(new FighterBase[] { a.Player }));
            Assert.That(b1.Enemies, Is.EqualTo(new FighterBase[] { b2, b3 }));
            Assert.That(b2.Allies, Is.EqualTo(new FighterBase[] { b3 }));
            Assert.That(b2.Enemies, Is.EqualTo(new FighterBase[] { a.Player, b1 }));
            Assert.That(b1.Target, Is.SameAs(b2), "configure: its first foe");
            Assert.That(b2.Target, Is.SameAs(a.Player));
            Assert.That(b1.Difficulty, Is.EqualTo(2), "the roster's level");
            Assert.That(b1.PerceiveTimer, Is.InRange(0.0, 0.1), "the looks staggered");
            Assert.That(b1.RetargetT, Is.InRange(0.0, BotRules.RETARGET_S));
            IBotTeam team = a;
            Assert.That(team.SlotOf(b3), Is.EqualTo(3));
            Assert.That(team.SlotOf(null), Is.EqualTo(-1));
            Assert.That(team.Knocked(b1), Is.False);
            b1.Knock(b2);
            Assert.That(team.Knocked(b1), Is.True);
            Assert.That(team.RevivedBy(b1), Is.Null);
            Assert.That(team.Members(1), Is.EqualTo(new FighterBase[] { b2, b3 }));
        }

        [Test]
        public void TheHudReadsTheTeamsThroughITeamArenaView()
        {
            Arena a = NewTeam(2);
            ITeamArenaView v = a;
            var mate = (IFighterView)a.SlotFighter(1);
            Assert.That(hud.BoundArena, Is.SameAs(a), "the HUD bound to the team arena");
            Assert.That(v.TeamSize, Is.EqualTo(2), "more than 1: the HUD's team match");
            Assert.That(v.MyTeam, Is.EqualTo(0));
            Assert.That(v.Members(0), Is.EqualTo(new IFighterView[] { a.Player, mate }));
            Assert.That(v.Members(3), Is.Empty);
            Assert.That(v.TeamLeader(0), Is.SameAs(a.Player));
            Assert.That(v.StatusOf(mate), Is.EqualTo("up"));
            Assert.That(v.ReviveCandidate(a.Player), Is.Null);
            Assert.That(v.ReviveProgress(mate), Is.EqualTo(-1f));
            Assert.That(v.Spectated(), Is.Null);
            Assert.That(v.StartRevive(a.Player, mate), Is.False, "in the prep");
            Assert.DoesNotThrow(() => v.CancelRevive(a.Player));
            Assert.DoesNotThrow(() => v.SpectateNext());
        }

        [Test]
        public void TheOneVsOneIsNoTeamArena()
        {
            var a = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false);
            ITeamArenaView v = a;
            Assert.That(a.IsTeamArena, Is.False);
            Assert.That(v.TeamSize, Is.EqualTo(0), "the HUD shows no team");
            Assert.That(v.Members(0), Is.Empty);
            Assert.That(a.Members(0), Is.Empty);
            Assert.That(a.SlotFighter(0), Is.Null);
            Assert.That(a.Fighters, Has.Count.EqualTo(2));
            Assert.That(a.QuietStageChange(), Is.True);
            Assert.That(a.Stage2Time(), Is.EqualTo(RoundRules.STAGE2_S));
            Assert.That(a.PickNote, Is.Not.EqualTo("EVERY FIGHTER PICKS A GUN"));
            Assert.That(a.Bot.TeamArena, Is.Null, "its bot fights alone");
            Assert.DoesNotThrow(() => TickFor(a, 0.5));
        }

        [Test]
        public void ATeamMatchHasAPlayerAndAtMostEightFighters()
        {
            GDict big = TeamRules.OfflineMatch(4, "training", 1, "ME", "neon");
            ((List<object>)big["roster"]).Add(new GDict { { "slot", 8L }, { "team", 1L } });
            Assert.Throws<ArgumentException>(() => NewTeam(big), "nine fighters");
            GDict noPlayer = TeamRules.OfflineMatch(2, "training", 1, "ME", "neon");
            noPlayer["my_slot"] = 7L;
            Assert.Throws<ArgumentException>(() => NewTeam(noPlayer), "no fighter in my_slot");
            Assert.Throws<ArgumentNullException>(() => NewTeam(null));
            var one = Arena.Create(parent.transform, new GreyboxMap(), GreyboxMap.NewMotionWorld(), camera, hud, false);
            Assert.That(one.IsTeamArena, Is.False, "a refused team match leaves nothing for the next arena");
        }
    }
}
