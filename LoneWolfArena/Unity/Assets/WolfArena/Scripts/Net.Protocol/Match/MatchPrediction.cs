// sp-net lane: Assets/WolfArena/Scripts/Net.Protocol/Match/MatchPrediction.cs, assembly WolfArena.Net.Protocol
// (engine-free). The phone's own fighter stepped ahead of the room: STEP 2a of MatchOwnFighter's head, the design's
// PREDICTION AND RECONCILIATION (design/MATCH_SERVER.txt): on each snapshot its YOUR STATE, stepped again through every
// input tick the phone sent after the snapshot's ack_seq, and one step more on every input tick the phone sends, with
// the room's own step: FighterMotion (motion.js stepMove: fighter.gd's movement over Godot's move_and_slide) inside the
// room's lines around it (rules.js _fighterStep and _input as server/match/test/predict.test.mjs's Prediction steps
// them: the look, the hand and the stance when the wanted one changes, FIRE, ADS, SPRINT, JUMP, RELOAD and HEAL, the
// stance lock, a shot as combat.js tryFire gates it with the weapon's timers, and the gun's fire_move on a shot's tick
// and the 11 after it).
//
// WHAT IT KEEPS. The input ticks the phone sent, by seq (the last Kept: more than ever wait for the room), each with what
// its step made of the timers (the stance lock, the weapon's cooldown and reload, the hand, the cooldowns of the two
// weapons put away, which the room keeps as they were) and of the way a lying body lies; and the newest YOUR STATE with its ack_seq and phase (the base). YOUR STATE carries all of the room's movement
// state but the way a lying body lies, and its timers in whole ms: the phone keeps its own exact timers while they
// agree with YOUR STATE's to the ms, and takes YOUR STATE's when they do not (the design), and its own body yaw. A seq
// given again (MatchInputPacker's early rebase) or one never given (a tick the room then repeats: its held buttons,
// never a press, TIMING) makes the prediction start again from the base.
//
// WHEN IT PREDICTS (Predicting): alive, in the PREP or the FIGHT (the phases a fighter moves in), on the map its world
// is (WELCOME's), once the room has stepped an input tick the phone still keeps (ack_seq's own: the stance and the hand
// the room last saw wanted, and the look), and no more than MostAhead ticks behind the newest sent. Otherwise the
// fighter is where YOUR STATE says (MatchOwnFighter).
//
// THE RECOIL (design RECOIL): the room adds the kick of each shot to the aim it shoots along, all but the RECOIL_KEEP the
// phone adds to its own aim, and lets it settle (combat.js applyRecoil, decayRecoil). RecoilPitchDeg and RecoilYawDeg
// are that part after the newest tick: YOUR STATE's, settled through the ticks after it, with the kick up of every shot
// this phone's own ticks fire. The kick to the side is the room's own random number: YOUR STATE alone brings it.
// Goldens/Match/recoil_vectors.json holds this to the room's (Tests/Net.Protocol/Match/MatchRecoilGoldenTests.cs).
// THE SHOTS' LINES (ShotAt): what a shot of the phone's own ticks was aimed with (combat.js aimRig: the place before that
// tick's move, the tick's aim, the recoil before the shot's own kick), kept with its tick: the room's word of the shot (a
// SHOT) comes a round trip later, when the fighter stands and looks elsewhere.
//
// WHICH TICK THE ROOM STEPS. In time each seq's own. On a line that turned slower the ticks come after their turn, and the
// room steps the newest that has come by then, so many ticks late; but before it, one a step in their order, each with a
// press or with FIRE going down (the design's LATE TICKS: of taps that wait together only the newest is stepped, and a
// press more than 30 ticks late is dropped).
// MatchClock says when what left the phone is there (LateLine: Late, Left). Stepped by their own
// seqs, as if they were in time, the fighter was drawn 1 to 3 m from where the room had it and pulled back with every
// snapshot until the clock had caught up. The price: it walks as many ticks later than the stick as the room has it walk
// (the look stays at once: MatchOwnFighter).
//
// THE OWN SHOTS AHEAD OF THE ROOM'S WORD (design PREDICTION: "the phone may show its own guess at once (the muzzle flash, the
// tracer, the recoil ...); hit markers and damage come only from HIT"): MatchOwnShots, at the end of this file. A shot is shown
// on the input tick the prediction fires it, not a round trip later with the room's SHOT, and once: a snapshot may move it (a
// tick that came late to the room fires later), the SHOT takes it off the list, and one the room went past is told as refused.
//
// THE BODY RULES (design BODIES and PREDICTION; bodies.js initBody, fitStance and moveBody): what the room runs around its
// step to keep a fighter out of the map, the shield walls and the other fighters runs around this one in the same places
// (MatchBodies, at the end of this file): a new stance's room (moved up to 9 cm to where it fits, lying down turned off the
// aim, or refused), the lying body's turn as far as it fits, its pads' part of a move taken back, the push off another and out
// of a wall. The others stand where the last snapshot saw them (See, which MatchClient calls before each YOUR STATE). Without
// these the own fighter lying at a wall, in a corner, by another or changing its stance in a narrow place was drawn 5 cm to
// most of a metre beside the room's place, and slid back.
//   - FighterMotion itself steps without its body rules (BodiesOn false: motion.js stepMove; their state at
//     FighterMotion.Spawn's neutral values). Those are fighter.gd's own (Core.Rules' FighterBodies), which the offline game
//     plays by; the room's are other code with other answers (it steps the capsule alone and takes the pads' part back), and
//     the phone has to be where the room is.
//   - HOW A BODY LIES the wire does not say: YOUR STATE has no body yaw (the phone keeps its own: BodyYaw) and OTHER only the
//     aim. MatchBodies.Begin puts aside what then cannot be true.
//   - Not here: what a press starts that the room alone can place or time (WALL, THROW, a revive, a heal's end): YOUR STATE and
//     the room's events bring those.
// Goldens/Match (made by the room's own code: predict_vectors.mjs) holds this step to the room's: predict_bodies.json with the
// body rules (Tests/Net.Protocol/Match/MatchPredictionBodiesGoldenTests.cs), predict_vectors.json without them (BodyRules off:
// within 1 mm and 1 cm/s, MatchPredictionGoldenTests).
//
// THE SHIELD WALLS standing are boxes in the room's world (world.js addWall), which its step meets: so they stand in this
// world too, from the room's WALL to its WALL_GONE (WallUp, WallGone: MatchClient passes on what MatchView tells): the same
// boxes, for the room puts a wall where the wire can say it stands (combat.js wallSpot; MatchWallBoxesTests). Without them
// a run against one goes on through it on the phone alone: the fighter and the camera up to a metre past where the room
// has them and shoots from.
//
// THE WEAPONS' NUMBERS (what the weapon in hand does to the run and the trigger: move_mult, fire_move, equip, interval,
// the magazine and the reload) are weapons.gd's as Core.Rules has them (Weapons), the game's own. HELLO tells the room
// their version (NUMBERS_V) and the room refuses another version (KICK BAD_NUMBERS), but the version does not prove the
// tables: the room's (server gen/weapons.js) are made from weapons.gd and may lag behind it under the same NUMBERS_V
// (MatchPredictionGoldenTests.TheRoomsWeaponNumbersAreTheGames writes out each weapon whose numbers differ). With a gun
// whose numbers differ the prediction parts from the room (its run, the timing of its shots, its magazine) and each
// snapshot corrects it, smoothed (MatchOwnFighter): the room's tables must follow weapons.gd (the integrator's). A room
// of other numbers (a test's, the golden's) gives its own with SetNumbers.
//
// Zero allocations per tick and per snapshot: numbers, and arrays made once.
using System;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;

namespace WolfArena.Net.Protocol.Match
{
    /// What the weapon in hand does to the movement and the trigger (MatchPrediction, THE WEAPONS' NUMBERS).
    public struct MatchGunNumbers
    {
        public double MoveMult;     // Weapons.move_mult(def): the run with it in hand
        public double FireMove;     // fire_move: the run on a shot's tick and the 11 after it
        public double Equip;        // s before it may fire once drawn
        public double Interval;     // s between shots
        public double Reload;       // s
        public double ReloadShort;  // s, with rounds left in the magazine
        public int Mag;             // -1: no magazine (the fists)
        public bool Melee;          // no sight
        public double RecoilV;      // recoil_v: degrees a shot kicks up
        public double RecoilRamp;   // recoil_ramp: more of it for each shot of the burst

        /// A weapon of Core.Rules' Weapons (weapons.gd).
        public static MatchGunNumbers Of(WeaponDef d) => new MatchGunNumbers {
            MoveMult = Weapons.MoveMult(d),
            FireMove = d.FireMove,
            Equip = d.Equip,
            Interval = d.Interval,
            Reload = d.Reload,
            ReloadShort = d.ReloadShort,
            Mag = d.Mag,
            Melee = d.Melee,
            RecoilV = d.RecoilV,
            RecoilRamp = d.RecoilRamp,
        };
    }

    /// What a shot of the phone's own was aimed with (MatchPrediction, THE SHOTS' LINES).
    public struct MatchShotLine
    {
        public GVec3 At;                                // the feet
        public double Eye;                              // how high over them it looked and shot from
        public double Yaw, Pitch;                       // the aim, radians
        public double RecoilPitchDeg, RecoilYawDeg;     // the room's part of the recoil on it
        public byte Weapon;                             // the weapon it was fired with (MatchProtocol.WeaponIds)
        public bool Ads;                                // down its sight
    }

    /// The phone's own fighter stepped ahead of the room (see the file's head).
    public sealed class MatchPrediction
    {
        /// Input ticks kept by seq (more than ever wait for the room: it drops a tick 12 early or 30 late).
        public const int Kept = 256;
        /// The most ticks the fighter is stepped in front of YOUR STATE (1.5 s: a round trip and the room's queue are a
        /// fraction of it); a room further behind is not predicted (its fighter where YOUR STATE says), nor is a replay
        /// that long ever stepped in one frame.
        public const int MostAhead = 90;
        /// combat.js FIRE_MOVE_S / DT (fighter.gd is_firing_recently, 0.2 s): the shot's tick and the 11 after it.
        public const int FireMoveTicks = 12;
        /// bodies.js PRONE_TURN_RATE (fighter.gd): a lying body turns toward the aim at this, rad/s.
        public const double ProneTurnRate = 3.5;
        /// bodies.js PRONE_FIRE_CONE (combat.js proneFaces): lying, a shot goes once the body is within this of the aim.
        public const double ProneFireCone = 0.6;
        /// codec.js RECOIL_KEEP: the share of a kick the phone adds to its own aim (MatchControls.OwnShot); the room adds the
        /// rest to the line it shoots along.
        public const double RecoilKeep = 0.2;
        // combat.js applyRecoil: the sight's, the crouch's and the lying body's share of a kick, and the shots of a burst
        // the ramp counts at most; decayRecoil: how it settles, once the gun is quiet and while it fires
        const double KickAds = 0.8, KickCrouch = 0.75, KickProne = 0.6;
        const int KickRampMost = 14;
        // (what one tick leaves of it: 9 a second, and 3.5)
        static readonly double LeftQuiet = Math.Exp(-9 * FighterMotion.Dt), LeftFiring = Math.Exp(-3.5 * FighterMotion.Dt);
        // the weapon's since_shot after n + 1 ticks (weapon_state.gd tick: summed tick by tick as the room sums it): the ticks
        // from a shot's own (0) on which it still counts as firing (since_shot <= 0.08), and from which the burst is over
        // (since_shot > 0.3)
        static readonly int FiringTicks = TicksUntil(0.08), BurstTicks = TicksUntil(0.3);
        // YOUR STATE's "long ago" (65535 ms) in ticks, as predict.test.mjs counts it: round(65535 x 60 / 1000)
        const int SinceLongAgo = 3932;

        MotionWorld world;
        readonly bool ofAMap;       // the world is MapWorld's: the map WELCOME names (its spawn barriers stand until the fight)
        readonly MatchBayGround bay;    // the world is the big map's (OnBay), whose water and second gun every tick asks
        bool barriersOn;
        bool onMap = true;          // the room plays the map the world is

        // the shield walls standing: each one's boxes in the world, by its id (-1: none)
        readonly int[] wallBoxes = new int[256 * ShieldWallBoxes.SHAPES];

        MatchBodies bodies;             // the room's body rules around the step (THE BODY RULES)

        // the ticks sent, at seq % Kept, and what the step made of each
        readonly MatchInputTick[] tickAt = new MatchInputTick[Kept];
        readonly uint[] seqAt = new uint[Kept];
        readonly bool[] sentAt = new bool[Kept];
        readonly bool[] madeAt = new bool[Kept];
        readonly double[] lockAt = new double[Kept];
        readonly double[] eyeAt = new double[Kept];
        readonly double[] coolAt = new double[Kept];
        readonly double[] reloadAt = new double[Kept];
        readonly bool[] reloadingAt = new bool[Kept];
        readonly byte[] handAt = new byte[Kept];
        readonly double[] coolOfAt = new double[Kept * 3];  // the three weapons' cooldowns, by kit index
        readonly int[] quietOfAt = new int[Kept * 3];       // and the ticks since each one's own last shot
        readonly double[] bodyYawAt = new double[Kept];
        readonly bool[] firedAt = new bool[Kept];
        readonly MatchShotLine[] shotAt = new MatchShotLine[Kept];
        bool anySent;
        uint newest;
        // which tick the room steps (the head's): when each one's INPUT left the phone (ms), and up to which they did
        const double TicksPerMs = MatchProtocol.TickHz / 1000.0;
        readonly double[] leftAt = new double[Kept];
        uint newestLeft;
        double lateLine = double.NaN;
        double frameMs;
        uint taken;                 // the newest tick stepped ...
        MatchInputTick takenTick;   // ... as the room holds it
        const int LateKeep = 30;    // a press is kept up to this many ticks late (room.js LIMITS.LATE_KEEP)
        const int LateWaits = 8;    // no late tick waits longer for its step (room.js LIMITS.LATE_ASKS: 6)

        // the base: the newest YOUR STATE
        MatchSelf baseMe;
        uint baseAck;
        MatchPhase basePhase;
        bool hasBase;

        // the room's rules (WELCOME)
        double ruleSpeed = 1, ruleJump = 1, hpMax = 200;

        // the fighter after tick `at`
        FighterMotionState m;
        GVec3 before, beforeThat;   // where it was before that tick, and before the one before it
        bool predicting;
        uint at;
        double bodyYaw;
        bool frozen, holdFire, awaitingPick, wasFiring, firing;
        bool lyingAway;             // lying, the room does not fire though all else is ready (LiesAway)
        byte wantStance, wantHand;
        int since;
        double hp;
        int medkits;
        // the weapons' numbers, by the protocol's weapon index
        readonly MatchGunNumbers[] numbers = new MatchGunNumbers[MatchProtocol.WeaponIds.Count];
        // the weapon in hand (combat.js WeaponState's timers), and the other two's magazines, reserves and cooldowns
        byte hand, gun, weapon;     // (weapon: the one in hand, by the protocol's index)
        MatchGunNumbers def;
        double cooldown, reloadLeft;
        bool reloading;
        readonly int[] magOf = new int[3];
        readonly int[] reserveOf = new int[3];      // -1: endless
        readonly double[] coolOf = new double[3];
        readonly int[] quietOf = new int[3];        // the ticks since its own last shot (weapon_state.gd since_shot: it stands still put away)
        int quiet;                                  // the weapon in hand's
        // the room's part of the recoil after tick `at` and before it, degrees; the shots of the burst
        double recoilPitch, recoilYaw, recoilPitchBefore, recoilYawBefore;
        double eyeBefore;                           // the eye's height before tick `at` (after it: m.Eye)
        int burst;

        /// A prediction on `world`: a map of the game (OnMap: `ofAMap`, MapWorld.Build's, whose spawn barriers stand until
        /// the fight; it becomes the map the room's WELCOME names), or a world of a test's own (no barriers).
        public MatchPrediction(MotionWorld world, bool ofAMap = false)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            this.ofAMap = ofAMap;
            barriersOn = ofAMap && MapWorld.BarriersOn(world);
            bodies = new MatchBodies(world);
            for (int i = 0; i < numbers.Length; i++) numbers[i] = MatchGunNumbers.Of(Weapons.Def(MatchProtocol.WeaponIds[i]));
            BodyRulesOff(ref m);
            Array.Fill(wallBoxes, -1);
            Reset();
        }

        /// The numbers of weapon `index` (MatchProtocol.WeaponIds) the prediction steps by (THE WEAPONS' NUMBERS).
        public MatchGunNumbers NumbersOf(int index) => numbers[index];

        /// A room of other numbers: weapon `index` steps by `n` from now on.
        public void SetNumbers(int index, in MatchGunNumbers n) => numbers[index] = n;

        /// A prediction on the room's map (MapWorld.Build, the boxes the room steps against): the first arena until a WELCOME
        /// names another (OnWelcome).
        public static MatchPrediction OnMap() => new MatchPrediction(MapWorld.Build(), true);

        /// A prediction on the big map (Core.Rules.Bay): its boxes, its water and the gun in the second hand as `ground` keeps
        /// them (MatchBayGround). In a room on another map the fighter is where YOUR STATE says.
        public static MatchPrediction OnBay(MatchBayGround ground) => new MatchPrediction(ground);

        MatchPrediction(MatchBayGround ground) : this(ground.World)
        {
            bay = ground;
            bay.Bodies = bodies;
        }

        /// The big map's ground (OnBay); null in the halls.
        public MatchBayGround Bay => bay;

        /// THE BODY RULES run around the step, as in the room. Off (tests): the capsule's step alone (motion.js), the lying body
        /// turning unblocked.
        public bool BodyRules { get; set; } = true;

        // ------------------------------------------------------------------------------------- readouts

        /// The fighter is predicted (the file's head): State is where it is after input tick Seq.
        public bool Predicting => predicting;
        public uint Seq => at;
        public ref readonly FighterMotionState State => ref m;
        /// Where it was before input tick Seq (State's place where no tick of this phone's was stepped yet): the picture
        /// between two ticks goes from here to State's place (MatchOwnFighter).
        public ref readonly GVec3 Before => ref before;
        /// And where it was a tick earlier still (before the ack's own tick: by YOUR STATE's velocity).
        public ref readonly GVec3 BeforeThat => ref beforeThat;
        /// How far tick Seq's stance changes moved it to where it fits (player.gd _nudged: 9 cm at most, 0 on nearly every
        /// tick). Before and BeforeThat moved with it: between two ticks is the fighter's own move alone.
        public double NudgedX => bodies.NudgeX;
        public double NudgedZ => bodies.NudgeZ;
        /// The part of the recoil the room adds to the aim (degrees up, and to the left as the yaw counts) after input
        /// tick Seq, and before it: the head's THE RECOIL.
        public double RecoilPitchDeg => recoilPitch;
        public double RecoilYawDeg => recoilYaw;
        public double RecoilPitchBeforeDeg => recoilPitchBefore;
        public double RecoilYawBeforeDeg => recoilYawBefore;
        /// How high the fighter looks and shoots from after input tick Seq, and before it (FighterMotion.EaseEye).
        public double Eye => m.Eye;
        public double EyeBefore => eyeBefore;
        /// The shots of the burst going on (0: none).
        public int Burst => burst;

        /// The share of the recoil now that is left when the weapon in hand can fire next, the trigger held (1: with the
        /// next tick): what it settles by in between (MatchControls' aim assist).
        public double RecoilLeftAtNextShot
        {
            get
            {
                if (!predicting) return 1;
                double left = 1, wait = cooldown;
                for (int n = quiet + 1; wait > 1e-9 && left > 0.001; n++)
                {
                    left *= n < FiringTicks ? LeftFiring : LeftQuiet;
                    wait -= FighterMotion.Dt;
                }
                return left;
            }
        }
        /// The way the lying body lies (radians, Godot's yaw), as the prediction turned it (State.ProneYaw is the same).
        public double BodyYaw => bodyYaw;
        /// The weapon in hand after Seq as the prediction has it (combat.js WeaponState): its kit index (MatchKit), its
        /// cooldown and reload left (s), whether it reloads, its magazine (-1: none); and whether a med kit goes on.
        public byte Hand => hand;
        public double Cooldown => cooldown;
        public bool Reloading => reloading;
        public double ReloadLeft => reloadLeft;
        public int Mag => Infinite ? -1 : magOf[hand];
        public bool Healing => m.Healing;
        /// What the shot of input tick `seq` was aimed with (the head's THE SHOTS' LINES); false when none went on it here, or
        /// it is not kept any more.
        public bool ShotAt(uint seq, out MatchShotLine line)
        {
            bool fired = Has(seq, out int i) && firedAt[i];
            line = fired ? shotAt[i] : default;
            return fired;
        }
        /// The newest input tick sent (Sent), and whether any was.
        public bool AnySent => anySent;
        public uint NewestSeq => newest;

        /// Counts: the replays from YOUR STATE (one a snapshot, and one for each seq given again or skipped), the ticks
        /// stepped (replays and the steps on), and those whose move_and_slide ended on a wall or under a ceiling (where
        /// FighterMotion and the room's motion.js, two ports of Godot's single-precision touch test, may tip a touch
        /// differently: the design's MOVEMENT).
        public int Replays { get; private set; }
        public long Steps { get; private set; }
        public long WallSteps { get; private set; }
        /// The times the body rules moved the fighter (bodies.js pushes), the replays' too.
        public long Pushes => bodies.Pushes;

        // ------------------------------------------------------------------------------------- the match

        /// A new match: nothing kept, the rules at their neutral values.
        public void Reset()
        {
            Forget();
            ruleSpeed = 1;
            ruleJump = 1;
            hpMax = 200;
            onMap = true;
            Replays = 0;
            Steps = 0;
            WallSteps = 0;
            for (int id = 0; id < 256; id++) WallGone((byte)id);
        }

        /// A WELCOME (a socket's first message): the room's speed and jump rules (rules.js: speed / 100, sqrt(jump /
        /// 100)), its health and its map (OnMap's world becomes that map's; on a map this game has not got the fighter is
        /// where YOUR STATE says); the ticks of a socket before are forgotten (stepped already, or given again from the
        /// WELCOME's next_seq).
        public void OnWelcome(in MatchWelcome w)
        {
            ruleSpeed = w.Speed / 100.0;
            ruleJump = Math.Sqrt(w.Jump / 100.0);
            hpMax = w.Hp;
            onMap = bay != null ? w.Map == BayOnline.MAP : !ofAMap || PlayOn(w.Map);
            bay?.Forget();
            bodies.Salt = w.You * 1999 + 7;     // bodies.js initBody
            Forget();
        }

        /// The others as a snapshot has them (its Others), given before its YOUR STATE (OnSnapshot): the fighter is kept out of
        /// them from then on.
        public void See(MatchOther[] others, int count) => bodies.See(others, count);

        /// The room plays the map this prediction's world is (WELCOME's map).
        public bool OnTheMap => onMap;

        /// The map this prediction's world is (Maps' number; 0: a world of a test's own).
        public int Map => world.Map;

        // The room plays map `id`: the world is its boxes from now on (its barriers down and no shield wall standing: the
        // room's ROUND and WALLs come after its WELCOME). False, and nothing changed: this game has not got that map.
        bool PlayOn(int id)
        {
            if (world.Map == id)
                return true;
            MapData map = Maps.Of(id);
            if (map == null)
                return false;
            world = MapWorld.Build(map);
            barriersOn = false;
            bodies = new MatchBodies(world);
            Array.Fill(wallBoxes, -1);
            return true;
        }

        /// A shield wall stands at (x, y, z), facing along `yaw` (the room's WALL): the next steps meet it.
        public void WallUp(byte id, double x, double y, double z, double yaw)
        {
            WallGone(id);
            var at = new GVec3((float)x, (float)y, (float)z);
            var along = new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw));
            for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
            {
                ShieldWallBoxes.BoxOf(k, at, along, out GVec3 center, out GVec3 half, out GVec3 ax, out GVec3 ay, out GVec3 az);
                int box = world.AddBox(center, half, ax, ay, az, MotionWorld.LayerShield);
                wallBoxes[id * ShieldWallBoxes.SHAPES + k] = box;
                bodies.BoxUp(box);
            }
        }

        /// Wall `id` stands no more (WALL_GONE, a new round); nothing without it.
        public void WallGone(byte id)
        {
            for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
            {
                ref int box = ref wallBoxes[id * ShieldWallBoxes.SHAPES + k];
                if (box >= 0)
                {
                    world.RemoveBox(box);
                    bodies.BoxGone(box);
                }
                box = -1;
            }
        }

        void Forget()
        {
            Array.Clear(sentAt, 0, Kept);
            Array.Clear(madeAt, 0, Kept);
            anySent = false;
            hasBase = false;
            predicting = false;
            bodies.SeeNobody();
        }

        /// The input tick `seq` went to the room as `t` (MatchInputPacker.Add's answer): kept, and the fighter steps
        /// on through it (from the base again when the seq does not follow the last one stepped).
        public void Sent(uint seq, in MatchInputTick t)
        {
            int i = Slot(seq);
            tickAt[i] = t;
            seqAt[i] = seq;
            sentAt[i] = true;
            madeAt[i] = false;
            firedAt[i] = false;
            leftAt[i] = frameMs;                    // (at the earliest: Left)
            if (!anySent || seq <= newestLeft) newestLeft = unchecked(seq - 1);
            newest = seq;
            anySent = true;
            if (predicting && seq == unchecked(at + 1) && unchecked(seq - baseAck) <= MostAhead)
            {
                Mark();
                MatchInputTick u = Taken(seq);
                Step(in u, seq);
                at = seq;
            }
            else if (hasBase) Replay();     // from YOUR STATE again (and no further than MostAhead: else not at all)
        }

        /// Before a frame's ticks: MatchClock.LateLine (NaN: each seq's own tick is stepped), and the phone's ms.
        public void Late(double line, double nowMs)
        {
            lateLine = line;
            frameMs = nowMs;
        }

        /// After them: the INPUTs up to the tick newestSent (MatchClock.NewestSent) have left the phone. A tick that waits
        /// for the rest of its INPUT has not.
        public void Left(long newestSent)
        {
            for (; anySent && newestLeft < newestSent && newestLeft != newest; newestLeft++)
                if (Has(newestLeft + 1, out int i)) leftAt[i] = frameMs;
        }

        /// A snapshot's YOUR STATE (MatchView.Me, the newest), its ack_seq and phase: the fighter from there through
        /// every tick sent after the ack. True when it is predicted (Predicting).
        public bool OnSnapshot(in MatchSelf me, uint ackSeq, MatchPhase phase)
        {
            lyingAway = LiesAway(in me, ackSeq);
            baseMe = me;
            baseAck = ackSeq;
            basePhase = phase;
            hasBase = true;
            Replay();
            return predicting;
        }

        // A lying body the map keeps from turning to the aim fires nothing in the room (combat.js proneFaces after bodies.js
        // turnProne), and YOUR STATE does not say how it lies: FIRE held, everything else ready on the YOUR STATE before
        // (`baseMe`) and this one, and no shot say it. No shot is predicted lying down then (its kick would come and go with
        // every snapshot).
        bool LiesAway(in MatchSelf me, uint ackSeq)
        {
            uint ticks = unchecked(ackSeq - baseAck);
            if (!hasBase || ticks < 2 || ticks > MostAhead || !LiesReady(in baseMe) || !LiesReady(in me) || me.Hand != baseMe.Hand) return false;
            if (!double.IsNaN(me.SinceShotS) && me.SinceShotS * 60 < ticks) return false;
            for (uint k = 0; k < 2; k++)
                if (!Has(unchecked(ackSeq - k), out int i) || (tickAt[i].Buttons & MatchButtons.Fire) == 0) return false;
            return true;
        }

        static bool LiesReady(in MatchSelf me) => me.Stance == MatchStance.Prone && me.Alive && !me.Knocked && !me.HoldFire && !me.Frozen
            && !me.Healing && !me.Reloading && !(me.ReviveS > 0) && !(me.CooldownS > 0) && !(me.StanceLockS > 0)
            && (me.Hand == MatchKit.Gun ? me.GunMag > 0 : me.Hand != MatchKit.Side || me.SideMag > 0);

        static int Slot(uint seq) => (int)(seq % Kept);

        bool Has(uint seq, out int i)
        {
            i = Slot(seq);
            return sentAt[i] && seqAt[i] == seq;
        }

        // ------------------------------------------------------------------------------------- the replay

        void Replay()
        {
            bool stands = predicting && at == newest;   // (`before` is the newest tick's)
            predicting = false;
            if (!onMap || !hasBase || !anySent || baseAck == MatchProtocol.NoSeq) return;
            if (basePhase != MatchPhase.Prep && basePhase != MatchPhase.Fight) return;
            if (!baseMe.Alive) return;
            uint span = unchecked(newest - baseAck);
            if (span > MostAhead) return;           // an ack past the newest tick (a socket's before), or long gone
            if (!Has(baseAck, out int ia)) return;  // the ack's own tick: not one this phone keeps
            Replays++;
            taken = baseAck;
            takenTick = tickAt[ia];
            MatchInputTick acked = takenTick;
            if (!double.IsNaN(lateLine))
            {
                // the newest the room had a few steps before the ack's, and from there what it stepped up to the ack's own
                // (none kept: the ack's own, as in time)
                long from = Math.Max(0, (long)baseAck - LateWaits);
                for (long s = from; s >= 0 && s > from - MostAhead; s--)
                {
                    if (!Has((uint)s, out int il) || Comes(il) > from) continue;
                    taken = (uint)s;
                    acked = takenTick = tickAt[il];
                    takenTick.Buttons &= MatchButtons.Held;
                    for (long k = from + 1; k <= baseAck; k++) acked = Taken((uint)k);
                    break;
                }
            }
            From(in acked, baseAck);
            if (span > 0 || !stands || baseMe.MovedByRoom)
            {
                Mark();
                if (!baseMe.MovedByRoom)
                    before = new GVec3((float)(before.x - m.Velocity.x * FighterMotion.Dt), (float)(before.y - m.Velocity.y * FighterMotion.Dt),
                        (float)(before.z - m.Velocity.z * FighterMotion.Dt));
                if (span == 0) Mark();
            }
            for (uint k = 1; k <= span; k++)
            {
                if (k + 1 >= span) Mark();
                uint seq = unchecked(baseAck + k);
                MatchInputTick t = Taken(seq);
                Step(in t, seq);
            }
            at = newest;
            predicting = true;
        }

        // the first seq the room steps with this tick there
        double Comes(int i) => Math.Floor(lateLine + leftAt[i] * TicksPerMs);

        // the tick the room steps on seq (the head's WHICH TICK THE ROOM STEPS): the next one there with a press or with
        // FIRE going down, none waiting the newest there; stepped before, and for one never given, the room repeats what was
        // held (TIMING). FIRE going down is a new press (Input: a heal stops), though the step before held FIRE and none has
        // the tick it was let go in
        MatchInputTick Taken(uint seq)
        {
            bool late = !double.IsNaN(lateLine), tap = false, anew = false;
            ushort had = takenTick.Buttons;
            for (uint s = late ? unchecked(taken + 1) : seq; s <= seq; s++)
            {
                if (!Has(s, out int i)) continue;
                double comes = late ? Comes(i) : s;
                if (comes > seq) break;                 // not there yet, nor are those after it
                ushort b = tickAt[i].Buttons;
                if (comes - s > LateKeep) b &= unchecked((ushort)~MatchButtons.Presses);
                bool press = (b & MatchButtons.Presses) != 0, down = (b & ~had & MatchButtons.Fire) != 0;
                had = b;
                if (tap && !down)                       // a tap waits: a press after it comes after it
                {
                    if (press) break;
                    continue;
                }
                takenTick = tickAt[i];                  // (a newer tap in the older one's place)
                takenTick.Buttons = b;
                taken = s;
                anew = down;
                if (late && press) break;
                tap = late && down;
            }
            if (anew) wasFiring = false;
            MatchInputTick t = takenTick;
            takenTick.Buttons &= MatchButtons.Held;
            return t;
        }

        // where the fighter and its recoil are before the newest tick
        void Mark()
        {
            beforeThat = before;
            before = m.Position;
            recoilPitchBefore = recoilPitch;
            recoilYawBefore = recoilYaw;
            eyeBefore = m.Eye;
        }

        // the ticks of a weapon's since_shot, the shot's own first, until it is over `s`
        static int TicksUntil(double s)
        {
            int n = 0;
            for (double sum = FighterMotion.Dt; sum <= s; sum += FighterMotion.Dt) n++;
            return n;
        }

        // predict.test.mjs Prediction.from: the fighter where YOUR STATE puts it (the barriers stand until the fight);
        // `want` is the ack's own tick
        void From(in MatchInputTick want, uint seq)
        {
            ref readonly MatchSelf me = ref baseMe;
            int i = Slot(seq);
            bool made = madeAt[i] && seqAt[i] == seq;
            bool own = made && handAt[i] == (byte)me.Hand;
            m.Position = new GVec3((float)me.X, (float)me.Y, (float)me.Z);
            m.Velocity = new GVec3((float)me.Vx, (float)me.Vy, (float)me.Vz);
            m.OnFloor = me.OnFloor;
            m.OnWall = false;
            m.OnCeiling = false;
            m.FloorNormal = new GVec3((float)me.FloorNx, (float)me.FloorNy, (float)me.FloorNz);
            m.Stance = (Stance)me.Stance;
            m.Sprinting = me.Sprinting;
            m.Ads = me.Ads;
            m.Alive = me.Alive;
            m.Knocked = me.Knocked;
            m.Frozen = false;
            m.WantJump = false;
            m.Healing = me.Healing;
            m.Reviving = me.ReviveS > 0 && me.Partner != MatchProtocol.None;
            m.RuleSpeed = ruleSpeed;
            m.RuleJump = ruleJump;
            frozen = me.Frozen;
            holdFire = me.HoldFire;
            awaitingPick = me.AwaitingPick;
            hp = me.Hp;
            medkits = me.Medkits;
            // the timers come in whole ms: the phone keeps its own exact ones when they agree with them
            m.StanceLock = own && Ms(lockAt[i]) == Ms(me.StanceLockS) ? lockAt[i] : me.StanceLockS;
            bool sameEye = made && Math.Abs(eyeAt[i] - me.EyeUp) < 0.00051;       // (whole mm)
            m.Eye = sameEye ? eyeAt[i] : me.EyeUp;
            if (!sameEye) eyeBefore = m.Eye;
            gun = me.Gun;
            magOf[(int)MatchKit.Gun] = me.GunMag;
            magOf[(int)MatchKit.Side] = me.SideMag;
            magOf[(int)MatchKit.Fists] = 0;
            reserveOf[(int)MatchKit.Gun] = me.GunReserve;
            reserveOf[(int)MatchKit.Side] = me.SideReserve;
            reserveOf[(int)MatchKit.Fists] = 0;
            // the weapons put away keep their cooldowns (combat.js: only the one in hand ticks, rules.js _fighterStep's
            // w.tick; switchWeapon draws one at max(its cooldown, its equip)): as this phone's step left them after the
            // ack's tick; none at a new round's place (combat.js resetForRound's setLoadout sets every weapon) or without
            // that tick's step
            if (made && !me.MovedByRoom)
            {
                int c = i * 3;
                coolOf[0] = coolOfAt[c];
                coolOf[1] = coolOfAt[c + 1];
                coolOf[2] = coolOfAt[c + 2];
            }
            else coolOf[0] = coolOf[1] = coolOf[2] = 0;
            Hold(me.Hand <= MatchKit.Side ? (byte)me.Hand : (byte)MatchKit.Fists);
            cooldown = own && Ms(coolAt[i]) == Ms(me.CooldownS) ? coolAt[i] : me.CooldownS;
            // (a reload's last moment, under half a ms, is 0 on the wire, the same as none: the magazine not yet full says which.
            // Taken for none, an empty magazine began its reload over again here, and the shots after it went off the picture)
            bool still = own && reloadingAt[i] && Ms(reloadAt[i]) == Ms(me.ReloadS) && (me.Reloading || magOf[hand] < def.Mag);
            reloading = me.Reloading || still;
            reloadLeft = still ? reloadAt[i] : me.ReloadS;
            firing = false;
            wasFiring = (want.Buttons & MatchButtons.Fire) != 0;
            since = double.IsNaN(me.SinceShotS) ? SinceLongAgo : (int)MatchQuant.JsRound(Ms(me.SinceShotS) * 60 / 1000.0);
            // YOUR STATE's shot is the fighter's last: the weapon in hand's own, unless this phone fired another one then
            quiet = since;
            bool kept = made && !me.MovedByRoom;
            bool another = false;
            for (int k = 0; k < 3; k++)
            {
                quietOf[k] = kept ? quietOfAt[i * 3 + k] : SinceLongAgo;
                if (k != hand && quietOf[k] <= since + 1) another = true;
            }
            if (another && quietOf[hand] > since) quiet = quietOf[hand];
            recoilPitch = me.RecoilPitchDeg;
            recoilYaw = me.RecoilYawDeg;
            burst = me.Burst;
            SetBarriers(basePhase != MatchPhase.Fight);
            // a new round's place (moved by the room): the room wants the standing stance and the hand it gave
            // (rules.js _place: wantHand = current, wantStance = STAND)
            wantStance = me.MovedByRoom ? (byte)MatchStance.Stand : want.Stance;
            wantHand = me.MovedByRoom ? (byte)me.Hand : want.Hand;
            m.AimYaw = MatchQuant.YawOf16(want.Yaw);
            bodyYaw = made ? bodyYawAt[i] : m.AimYaw;
            BodyRulesOff(ref m);
            if (BodyRules) bodies.Begin(in m, ref bodyYaw);
            m.ProneYaw = bodyYaw;
        }

        // FighterMotion's own body rules (BodiesOn: fighter.gd's; the head's THE BODY RULES) off, and their state as
        // FighterMotion.Spawn leaves it: no body among the world's, the lying body turning toward the aim (ProneGoalYaw NaN)
        // and lying level on a flat floor, the drawn body on the feet; and no basis yet (the node's identity, turned to the
        // aim in the first step: YOUR STATE carries none, nor does the room's motion.js), so a replay is YOUR STATE's and
        // its ticks' alone. The way the body lies is the prediction's own (bodyYaw: m.ProneYaw follows it).
        static void BodyRulesOff(ref FighterMotionState s)
        {
            s.BodyId = 0;
            s.BodiesOn = false;
            s.BodyFacesLie = false;
            s.BodyTurn = 0.0;
            s.ProneGoalYaw = double.NaN;
            s.ProneTilt = default;
            s.FloorN = new GVec3(0f, 1f, 0f);
            s.EaseOff = default;
            s.EaseFrom = default;
            s.EaseT = 1.0;
            s.Nudged = default;
            s.StanceRefused = false;
            s.BasisYaw = 0f;
            s.BasisSx = 0f;
            s.BasisSz = 0f;
        }

        // the tick on the big map: its water, its second gun and the fight's first tick (MatchBayGround), then the step as everywhere
        void Step(in MatchInputTick t, uint seq)
        {
            if (bay == null)
            {
                StepOn(in t, seq);
                return;
            }
            MatchInputTick u = t;
            long tick = baseMe.Tick + (long)unchecked(seq - baseAck);
            if (bay.Fights(tick))
            {
                frozen = holdFire = false;
                m.RuleSpeed = bay.Pace(tick, in m.Position, out bool sprint);
                if (!sprint)
                {
                    u.Buttons &= unchecked((ushort)~MatchButtons.Sprint);
                    m.Sprinting = false;
                }
            }
            else bay.Stand();
            if (u.Hand == (byte)MatchKit.Side && bay.Side == MatchProtocol.None) u.Hand = wantHand;
            StepOn(in u, seq);
        }

        // rules.js _fighterStep for a living fighter with this tick's input (predict.test.mjs Prediction.step), then
        // what it made of the tick kept for the next snapshot
        void StepOn(in MatchInputTick t, uint seq)
        {
            Steps++;
            const double dt = FighterMotion.Dt;
            // 1. the input (_look every tick; _input unless frozen)
            bodies.Nudge = bodies.NudgeX = bodies.NudgeZ = 0;
            m.AimYaw = MatchQuant.YawOf16(t.Yaw);
            if (!frozen) Input(in t);
            else
            {
                m.MoveDir = new GVec2(0f, 0f);
                firing = false;
                wasFiring = false;
            }
            // 2. the stance change's lock (combat.js beginStep: FighterMotion.Step counts it down the same way), the
            // trigger (combat.js tryFire's gates), the weapon's timers
            double lockNow = Math.Max(m.StanceLock - dt, 0.0);
            FighterMotion.EaseEye(ref m);
            bool fired = false;
            MatchShotLine line = default;
            since++;
            quiet++;
            if (m.Alive && !frozen)
            {
                if (firing)
                {
                    if (!(reloading || cooldown > 0 || lockNow > 0))
                    {
                        if (!Infinite && magOf[hand] <= 0) StartReload();
                        else if (CanFire && !m.Healing && !holdFire && !m.Knocked && !m.Reviving && ProneFaces()
                            && !(lyingAway && m.Stance == Stance.Prone))
                        {
                            m.Sprinting = false;
                            fired = true;
                            line.At = m.Position;
                            line.Eye = m.Eye;
                            line.Yaw = m.AimYaw;
                            line.Pitch = MatchQuant.PitchOf16(t.Pitch);
                            line.RecoilPitchDeg = recoilPitch;
                            line.RecoilYawDeg = recoilYaw;
                            line.Weapon = weapon;
                            line.Ads = m.Ads;
                            OnFire();
                            since = 0;
                            quiet = 0;
                        }
                    }
                }
                else if (!Infinite && magOf[hand] <= 0 && !reloading) StartReload();
            }
            TickWeapon(dt);
            Settle();
            // 3. the movement (bodies.js moveBody); the step's lying body lies the way this one turned it (FighterMotion leaves it
            // as it lies without BodiesOn)
            m.FiringRecently = since < FireMoveTicks;
            if (BodyRules)
            {
                bodies.TurnProne(in m, ref bodyYaw, dt);
                StandForJump();
                m.ProneYaw = bodyYaw;
                GVec3 from = m.Position;
                m = FighterMotion.Step(m, world);
                bodies.AfterStep(ref m, in from, bodyYaw);
            }
            else
            {
                TurnProne(dt);
                m.ProneYaw = bodyYaw;
                m = FighterMotion.Step(m, world);
            }
            if (bodies.Nudge > 0)
            {
                before = new GVec3((float)(before.x + bodies.NudgeX), before.y, (float)(before.z + bodies.NudgeZ));
                beforeThat = new GVec3((float)(beforeThat.x + bodies.NudgeX), beforeThat.y, (float)(beforeThat.z + bodies.NudgeZ));
            }
            if (m.OnWall || m.OnCeiling) WallSteps++;
            int i = Slot(seq);
            if (sentAt[i] && seqAt[i] == seq)
            {
                madeAt[i] = true;
                lockAt[i] = m.StanceLock;
                eyeAt[i] = m.Eye;
                coolAt[i] = cooldown;
                reloadAt[i] = reloadLeft;
                reloadingAt[i] = reloading;
                handAt[i] = hand;
                bodyYawAt[i] = bodyYaw;
                firedAt[i] = fired;
                shotAt[i] = line;
                int c = i * 3;
                coolOfAt[c] = coolOf[0];
                coolOfAt[c + 1] = coolOf[1];
                coolOfAt[c + 2] = coolOf[2];
                coolOfAt[c + hand] = cooldown;
                quietOfAt[c] = quietOf[0];
                quietOfAt[c + 1] = quietOf[1];
                quietOfAt[c + 2] = quietOf[2];
                quietOfAt[c + hand] = quiet;
            }
        }

        // rules.js _input: the stick, then (not knocked) the hand and the stance when the wanted one changes, FIRE's
        // press stopping a heal, ADS, SPRINT, JUMP, RELOAD, HEAL
        void Input(in MatchInputTick t)
        {
            MatchStepInput inp = MatchInputLimits.Read(in t);
            m.MoveDir = new GVec2((float)inp.MoveX, (float)inp.MoveY);
            ushort bt = inp.Buttons;
            bool fire = (bt & MatchButtons.Fire) != 0 && !m.Knocked;
            if (m.Knocked)
            {
                m.Ads = false;
                m.Sprinting = false;
                firing = false;
                wasFiring = false;
                return;
            }
            if (inp.Hand != wantHand)
            {
                wantHand = inp.Hand;
                SwitchWeapon(inp.Hand);
            }
            if (inp.Stance != wantStance)
            {
                wantStance = inp.Stance;
                SetStance((Stance)inp.Stance);
            }
            if (fire && !wasFiring) m.Healing = false;     // set_firing: a heal stops (a revive too: YOUR STATE's)
            firing = fire;
            wasFiring = fire;
            m.Ads = (bt & MatchButtons.Ads) != 0 && !m.Healing && !m.Reviving && !def.Melee;
            FighterMotion.SetSprint(ref m, (bt & MatchButtons.Sprint) != 0 && !fire, fire);
            if ((bt & MatchButtons.Jump) != 0) FighterMotion.DoJump(ref m);
            if ((bt & MatchButtons.Reload) != 0) StartReload();
            if ((bt & MatchButtons.Heal) != 0) UseMedkit();
        }

        // motion.js setStance: the head-room ray, then the body's room (bodies.js fitStance): moved a little to where it fits, or
        // refused; a lying body lies along its facing, or turned off it where it must. (Without the body rules: along its facing.)
        void SetStance(Stance s)
        {
            Stance before = m.Stance;
            if (before == s) return;
            if (!BodyRules)
            {
                if (FighterMotion.SetStance(ref m, s, world))
                    bodyYaw = WrapAngle(before == Stance.Prone ? bodyYaw : m.AimYaw);
                return;
            }
            if (!m.Alive || m.Knocked) return;
            if (!bodies.Fits(in m, s, bodyYaw, out GVec3 at, out double yaw) || !FighterMotion.SetStance(ref m, s, world)) return;
            bodies.Placed(ref m, in at);
            bodyYaw = yaw;
        }

        // A jump from a crouch or lying down stands up in the step (stepMove, FighterMotion.Step): with no room for that it does
        // not; where the room for it is a little beside, the step begins there, the fighter stopped (fitStance).
        void StandForJump()
        {
            if (!m.WantJump || !m.OnFloor || m.Healing || m.Knocked || !m.Alive || m.Stance == Stance.Stand) return;
            if (!bodies.Fits(in m, Stance.Stand, bodyYaw, out GVec3 at, out _))
            {
                m.WantJump = false;
                return;
            }
            if (at.Equals(m.Position)) return;
            FighterMotionState probe = m;
            if (!FighterMotion.SetStance(ref probe, Stance.Stand, world)) return;   // (no head room: refused before the body's room)
            bodies.Placed(ref m, in at);
            m.MoveDir = new GVec2(0f, 0f);
        }

        // combat.js switchWeapon: canDraw; the reload of the one put away stops; the one drawn may fire after its
        // equip time (or its own cooldown, kept while it was away)
        void SwitchWeapon(byte index)
        {
            if (index == hand || index > (byte)MatchKit.Side || !m.Alive || m.Knocked) return;
            if (awaitingPick && index != (byte)MatchKit.Fists) return;
            if (index != (byte)MatchKit.Fists && gun == MatchProtocol.None) return;
            reloading = false;
            coolOf[hand] = cooldown;
            quietOf[hand] = quiet;
            Hold(index);
            quiet = quietOf[index];
            burst = 0;      // (the drawn one's own burst ends before it may fire: its equip time)
            cooldown = Math.Max(coolOf[index], def.Equip);
            m.Ads = false;
        }

        // the kit index in hand: its weapon's move_mult and fire_move (combat.js syncMove)
        void Hold(byte index)
        {
            hand = index;
            int id = index == (byte)MatchKit.Gun ? gun
                : index == (byte)MatchKit.Fists ? MatchProtocol.WeaponFists : bay != null ? bay.Side : MatchProtocol.WeaponSidearm;
            if (id >= numbers.Length) id = MatchProtocol.WeaponFists;
            weapon = (byte)id;
            def = numbers[id];
            m.MoveMult = def.MoveMult;
            m.FireMove = def.FireMove;
        }

        // combat.js useMedkit: a med kit starts (sprint and the sight off, the reload of the weapon in hand stopped:
        // f.weapon().cancelReload()), or the one going on stops
        void UseMedkit()
        {
            if (m.Healing)
            {
                m.Healing = false;
                return;
            }
            if (medkits <= 0 || hp >= hpMax || !m.Alive || m.Knocked || m.Reviving) return;
            m.Healing = true;
            m.Sprinting = false;
            m.Ads = false;
            reloading = false;
        }

        // weapon_state.gd, the timers and the magazine of the weapon in hand
        bool Infinite => def.Mag < 0;
        bool CanFire => !reloading && cooldown <= 0 && (Infinite || magOf[hand] > 0);

        // combat.js startReload (the RELOAD button's, the empty magazine's): never while a med kit goes on, down or dead;
        // then weapon_state.gd start_reload
        void StartReload()
        {
            if (m.Healing || !m.Alive || m.Knocked) return;
            int reserve = reserveOf[hand];
            if (Infinite || reloading || magOf[hand] >= def.Mag || reserve == 0) return;
            reloading = true;
            reloadLeft = magOf[hand] > 0 ? def.ReloadShort : def.Reload;
        }

        void OnFire()
        {
            if (!Infinite) magOf[hand]--;
            cooldown = def.Interval;
            burst++;
            if (def.Melee) return;
            double k = m.Ads ? KickAds : 1.0;
            if (m.Stance == Stance.Crouch) k *= KickCrouch;
            else if (m.Stance == Stance.Prone) k *= KickProne;
            recoilPitch += def.RecoilV * (1 + def.RecoilRamp * Math.Min(burst, KickRampMost)) * k * (1 - RecoilKeep);
        }

        // the burst over, the kick settling (weapon_state.gd tick, combat.js decayRecoil): once a tick, after the trigger
        void Settle()
        {
            if (quiet >= BurstTicks) burst = 0;
            double left = quiet < FiringTicks ? LeftFiring : LeftQuiet;
            recoilPitch *= left;
            recoilYaw *= left;
        }

        void TickWeapon(double dt)
        {
            cooldown = Math.Max(cooldown - dt, 0.0);
            if (!reloading) return;
            reloadLeft -= dt;
            if (reloadLeft > 0) return;
            reloading = false;
            int reserve = reserveOf[hand];
            int take = def.Mag - magOf[hand];
            if (reserve >= 0 && reserve < take) take = reserve;
            magOf[hand] += take;
            if (reserve >= 0) reserveOf[hand] = reserve - take;
        }

        // combat.js proneFaces: lying, a shot goes once the body is within PRONE_FIRE_CONE of the aim
        bool ProneFaces() => m.Stance != Stance.Prone || Math.Abs(WrapAngle(bodyYaw - m.AimYaw)) <= ProneFireCone;

        // bodies.js turnProne with nothing in the way: toward the aim at PRONE_TURN_RATE (BodyRules off)
        void TurnProne(double dt)
        {
            if (m.Stance != Stance.Prone) return;
            double diff = WrapAngle(m.AimYaw - bodyYaw);
            if (Math.Abs(diff) < 0.001) return;
            double max = ProneTurnRate * dt;
            bodyYaw = WrapAngle(bodyYaw + (diff < -max ? -max : diff > max ? max : diff));
        }

        void SetBarriers(bool on)
        {
            if (!ofAMap || on == barriersOn) return;
            MapWorld.SetBarriers(world, on);
            barriersOn = on;
            bodies.MapChanged();
        }

        /// bodies.js wrapAngle (wrapf(a, -PI, PI)).
        public static double WrapAngle(double a)
        {
            const double t = Math.PI * 2;
            return a - t * Math.Floor((a + Math.PI) / t);
        }

        static int Ms(double seconds) => MatchQuant.Ms16(seconds);
    }

    /// THE BODY RULES around the predicted step (MatchPrediction's head): the room's server/match/src/core/bodies.js for the one
    /// fighter this phone steps, among the map, the shield walls standing and the others where the last snapshot saw them. The
    /// names are bodies.js' own (planStance, fitStance, turnProne, padsBack, keepApart, keepOut), and so are the numbers. What is
    /// not: the shapes' touch is their closest distance (world.js finds the same way out and depth by Godot's axes), a push stops
    /// at the map by halving it (motion.js sweeps it), and what the wire does not say (Begin).
    /// Zero allocations: the arrays are made once, with room for the shield walls to come.
    sealed class MatchBodies
    {
        /// The others looked at, at most (a room seats 8).
        public const int Most = 16;
        const double PadR = 0.28;                       // PRONE_PAD_R
        // PRONE_PADS: the head and the arms with the gun, the hips, the legs, in the lying body's frame
        static readonly double[] Pads = { 0.25, 0.30, -0.37, -0.02, 0.30, 0.44, 0.03, 0.30, 0.93 };
        const int PadCount = 3;
        // PRONE_TURNS: lying down, the turns off its facing it may lie at, the nearest first
        static readonly double[] Turns =
        {
            0, Math.PI / 4, -Math.PI / 4, Math.PI / 2, -Math.PI / 2, Math.PI * 0.75, -Math.PI * 0.75, Math.PI,
        };
        const double Slop = 0.002;                      // FIT_SLOP
        // The room's boxes are in double precision, this world's in single: a body the room left lying at a wall as deep as it
        // may be (padsBack: FIT_SLOP) is a millionth of a metre deeper here at times. keepOut leaves it, as the room does.
        const double Hair = 0.00001;
        const double NudgeMost = 0.09;                  // NUDGE_MAX
        const double SoftPush = 0.04;                   // SOFT_PUSH
        const double TiltLeast = 0.0785;                // TILT_MIN
        static readonly double WallY = Math.Cos((float)(50 * Math.PI / 180)), TiltY = Math.Cos(TiltLeast);
        static readonly double ProneReach = Reach();
        // Begin: two bodies the wire has deeper in each other than this were not so in the room (it keeps them apart; the wire's
        // places are 8 mm off at most): one of the two lies another way than taken here
        const double Untrue = 0.012;
        const int Part = 7;                             // a part: ax, ay, az, bx, by, bz, r (a pad: a = b)

        struct Box
        {
            public double Cx, Cy, Cz, Hx, Hy, Hz;       // centre, half extents
            public double Xx, Xy, Xz, Yx, Yy, Yz, Zx, Zy, Zz;   // the columns of its basis
            public double LowX, LowY, LowZ, HighX, HighY, HighZ;
            public bool There, Upright;
        }

        struct Other
        {
            public double X, Y, Z, R, H, Yaw;
            public Stance Stance;
            public bool Pads, On;                       // its pads count; it counts at all (Begin)
        }

        readonly MotionWorld world;
        // (as many shield walls more than the world has when it is given as a room lets stand: world.js wallSlots)
        const int MoreBoxes = 32 * ShieldWallBoxes.SHAPES;
        Box[] boxes;
        readonly int ofTheMap;                          // the world's boxes when it was given: its map's
        int known;                                      // the world's boxes looked at
        // the boxes near the fighter: those within NearM of where they were gathered last, each way
        const double NearM = 3.0, NearSlack = 1.2;
        int[] near;
        int nearCount;
        double nearX, nearY, nearZ;
        bool gathered;

        readonly Other[] others = new Other[Most];
        int otherCount;
        readonly double[] was = new double[Most];       // keepApart's _was
        readonly int[] close = new int[Most];           // nearOf's _near

        readonly double[] mine = new double[(1 + PadCount) * Part], theirs = new double[(1 + PadCount) * Part];
        double tiltX, tiltZ;                            // tiltFor's
        double awayX, awayZ;                            // apartFrom's
        double p0, p1, p2, q0, q1, q2;                  // closestPoints' _cp

        // the overlaps found: the way out (unit) and the depth of each (Contacts)
        const int MostFound = 64;
        readonly double[] fx = new double[MostFound], fy = new double[MostFound], fz = new double[MostFound], fd = new double[MostFound];
        int found;

        // planStance's _room
        double roomX, roomY, roomZ;

        /// How far this tick's stance changes moved the fighter (m.nudge): bodies.js zeroes it as the tick begins.
        public double Nudge;
        /// And where to, all of them together.
        public double NudgeX, NudgeZ;
        /// The side the fighter takes off a body it is right on top of (initBody's salt: its slot's own).
        public double Salt = 7;
        /// The times the rules moved the fighter (bodies.js pushes).
        public long Pushes { get; private set; }

        public MatchBodies(MotionWorld world)
        {
            this.world = world;
            ofTheMap = world.Count;
            boxes = new Box[ofTheMap + MoreBoxes];
            near = new int[boxes.Length];
            Known();
        }

        static double Reach()
        {
            double far = 0;
            for (int i = 0; i < PadCount; i++)
                far = Math.Max(far, Math.Sqrt(Pads[i * 3] * Pads[i * 3] + Pads[i * 3 + 1] * Pads[i * 3 + 1] + Pads[i * 3 + 2] * Pads[i * 3 + 2]));
            return far + PadR;
        }

        // --------------------------------------------------------------------------------- the world

        // the boxes added to the world since the last look
        void Known()
        {
            if (known == world.Count) return;
            if (boxes.Length < world.Count)
            {
                Array.Resize(ref boxes, world.Count + MoreBoxes);
                near = new int[boxes.Length];
            }
            for (int i = known; i < world.Count; i++) BoxUp(i);
            known = world.Count;
        }

        /// Box `i` stands in the world from now on, as it is there (a shield wall's, or its solidity changed).
        public void BoxUp(int i)
        {
            if (i >= boxes.Length) return;              // (Known looks at it)
            world.GetBox(i, out GVec3 c, out GVec3 h, out GVec3 x, out GVec3 y, out GVec3 z, out int layer);
            ref Box b = ref boxes[i];
            b.Cx = c.x; b.Cy = c.y; b.Cz = c.z;
            b.Hx = h.x; b.Hy = h.y; b.Hz = h.z;
            b.Xx = x.x; b.Xy = x.y; b.Xz = x.z;
            b.Yx = y.x; b.Yy = y.y; b.Yz = y.z;
            b.Zx = z.x; b.Zy = z.y; b.Zz = z.z;
            double ex = Math.Abs(b.Xx) * b.Hx + Math.Abs(b.Yx) * b.Hy + Math.Abs(b.Zx) * b.Hz;
            double ey = Math.Abs(b.Xy) * b.Hx + Math.Abs(b.Yy) * b.Hy + Math.Abs(b.Zy) * b.Hz;
            double ez = Math.Abs(b.Xz) * b.Hx + Math.Abs(b.Yz) * b.Hy + Math.Abs(b.Zz) * b.Hz;
            b.LowX = b.Cx - ex; b.LowY = b.Cy - ey; b.LowZ = b.Cz - ez;
            b.HighX = b.Cx + ex; b.HighY = b.Cy + ey; b.HighZ = b.Cz + ez;
            b.Upright = Math.Abs(b.Yy) > 0.9999999;
            b.There = world.IsSolid(i) && (layer & MotionWorld.BodyMask) != 0;
            gathered = false;
        }

        /// The map's boxes stand or not as they do now (its barriers went up or down).
        public void MapChanged()
        {
            for (int i = 0; i < ofTheMap; i++) BoxUp(i);
        }

        /// Box `i` is out of the world.
        public void BoxGone(int i)
        {
            if (i < boxes.Length) boxes[i].There = false;
            gathered = false;
        }

        void Gather(double x, double y, double z)
        {
            Known();
            if (gathered && Math.Abs(x - nearX) <= NearSlack && Math.Abs(y - nearY) <= NearSlack && Math.Abs(z - nearZ) <= NearSlack) return;
            gathered = true;
            nearX = x; nearY = y; nearZ = z;
            nearCount = 0;
            for (int i = 0; i < known; i++)
            {
                ref Box b = ref boxes[i];
                if (b.There && b.LowX <= x + NearM && b.HighX >= x - NearM && b.LowZ <= z + NearM && b.HighZ >= z - NearM
                    && b.LowY <= y + NearM && b.HighY >= y - NearM)
                    near[nearCount++] = i;
            }
        }

        // --------------------------------------------------------------------------------- the others

        /// The others as a snapshot has them: the living ones where the wire says, lying ones along their aim and level (it says
        /// neither how one lies nor what is under it).
        public void See(MatchOther[] seen, int count)
        {
            otherCount = 0;
            for (int i = 0; i < count && otherCount < Most; i++)
            {
                ref readonly MatchOther o = ref seen[i];
                if ((o.Flags & OtherFlags.Dead) != 0) continue;
                ref Other b = ref others[otherCount++];
                b.Stance = (Stance)Math.Min(o.Flags & OtherFlags.StanceMask, (int)Stance.Prone);
                b.R = FighterMotion.StanceRadius(b.Stance);
                b.H = FighterMotion.StanceHeight(b.Stance);
                b.X = MatchQuant.PosOf16(o.X); b.Y = MatchQuant.PosOf16(o.Y); b.Z = MatchQuant.PosOf16(o.Z);
                b.Yaw = MatchQuant.YawOf16(o.Yaw);
                b.On = b.Pads = true;
            }
        }

        public void SeeNobody() => otherCount = 0;

        /// The fighter stands where YOUR STATE puts it, lying along `bodyYaw`. Neither YOUR STATE nor the others' part of a
        /// snapshot says how a body lies, and a wrong guess throws the fighter off what is not there: the room left nobody inside
        /// a wall or another. So its own pads in a wall there: it lies the nearest way they fit. And another deeper in it than the
        /// wire's rounding, one of the two lying: that one counts by its capsule alone, and not at all where that is in it too,
        /// until the next snapshot.
        public void Begin(in FighterMotionState m, ref double bodyYaw)
        {
            double x = m.Position.x, y = m.Position.y, z = m.Position.z;
            bool lies = m.Stance == Stance.Prone;
            if (lies && PadsInRoom(in m, x, y, z, bodyYaw) > 2 * Slop)
            {
                for (int k = 1; k <= 36; k++)
                {
                    double turn = k * (Math.PI / 36);
                    double yaw = MatchPrediction.WrapAngle(bodyYaw + turn);
                    if (PadsInRoom(in m, x, y, z, yaw) > Slop)
                    {
                        yaw = MatchPrediction.WrapAngle(bodyYaw - turn);
                        if (PadsInRoom(in m, x, y, z, yaw) > Slop) continue;
                    }
                    bodyYaw = yaw;
                    break;
                }
            }
            for (int j = 0; j < otherCount; j++)
            {
                ref Other o = ref others[j];
                o.On = o.Pads = true;
                if (!lies && o.Stance != Stance.Prone) continue;
                if (DepthIn(in m, bodyYaw, ref o) <= Untrue) continue;
                o.Pads = false;
                if (DepthIn(in m, bodyYaw, ref o) > Untrue) o.On = false;
            }
        }

        // depthAmong for one of them
        double DepthIn(in FighterMotionState m, double bodyYaw, ref Other o)
        {
            int n = PartsFor(in m, m.Stance, m.Position.x, m.Position.y, m.Position.z, bodyYaw, mine);
            found = 0;
            BodyContacts(n, ref o, 1, 0, 0);
            return Deepest();
        }

        // --------------------------------------------------------------------------------- the parts

        // tiltFor: the lean of a body lying along `yaw` on the floor the fighter stands on (its normal as YOUR STATE carries it)
        void TiltFor(in FighterMotionState m, double yaw)
        {
            tiltX = 0;
            tiltZ = 0;
            if (!m.OnFloor) return;
            double nx = MatchQuant.NOf16(MatchQuant.N16(m.FloorNormal.x)), ny = MatchQuant.NOf16(MatchQuant.N16(m.FloorNormal.y)),
                nz = MatchQuant.NOf16(MatchQuant.N16(m.FloorNormal.z));
            double l = Math.Sqrt(nx * nx + ny * ny + nz * nz);
            if (l < 1e-6) return;
            nx /= l; ny /= l; nz /= l;
            if (ny >= TiltY || ny <= 0.1) return;
            double c = (float)Math.Cos(yaw), s = (float)Math.Sin(yaw);
            double lx = nx * c - nz * s, lz = nx * s + nz * c;
            tiltX = (float)Math.Atan2(lz, ny);
            tiltZ = (float)Math.Asin(-lx < -1 ? -1 : -lx > 1 ? 1 : -lx);
        }

        // partsAt: the capsule's axis, then (pads) the lying body's pads; their count
        static int PartsAt(bool pads, double x, double y, double z, double r, double h, double yaw, double[] to, double ax, double az)
        {
            to[0] = x; to[1] = y + r; to[2] = z; to[3] = x; to[4] = y + h - r; to[5] = z; to[6] = r;
            if (!pads) return 1;
            double c = (float)Math.Cos(yaw), sn = (float)Math.Sin(yaw);
            double ca = (float)Math.Cos(ax), sa = (float)Math.Sin(ax), cz = (float)Math.Cos(az), sz = (float)Math.Sin(az);
            for (int k = 0; k < PadCount; k++)
            {
                double a = Pads[k * 3], b = Pads[k * 3 + 1], d = Pads[k * 3 + 2];
                int o = (k + 1) * Part;
                double q0 = cz * a - sz * b, q1 = sz * a + cz * b;
                double w1 = ca * q1 - sa * d, w2 = sa * q1 + ca * d;
                to[o] = to[o + 3] = x + c * q0 + sn * w2;
                to[o + 1] = to[o + 4] = y + w1;
                to[o + 2] = to[o + 5] = z - sn * q0 + c * w2;
                to[o + 6] = PadR;
            }
            return 1 + PadCount;
        }

        // partsFor: the fighter's body of stance `s` with its feet at (x, y, z), lying (prone) along `yaw` and leaning
        int PartsFor(in FighterMotionState m, Stance s, double x, double y, double z, double yaw, double[] to)
        {
            double r = FighterMotion.StanceRadius(s), h = FighterMotion.StanceHeight(s);
            if (s != Stance.Prone) return PartsAt(false, x, y, z, r, h, yaw, to, 0, 0);
            TiltFor(in m, yaw);
            return PartsAt(true, x, y, z, r, h, yaw, to, tiltX, tiltZ);
        }

        // --------------------------------------------------------------------------------- the overlaps

        void Add(double x, double y, double z, double depth)
        {
            if (found == MostFound) return;
            fx[found] = x; fy[found] = y; fz[found] = z; fd[found] = depth;
            found++;
        }

        double Deepest()
        {
            double d = 0;
            for (int i = 0; i < found; i++) d = Math.Max(d, fd[i]);
            return d;
        }

        // roomContacts: the overlaps of `mine`'s parts from `first` on with the map and the walls. A pad's touch from above (a
        // floor under it) is none: it rests there.
        void RoomContacts(int n, int first)
        {
            Gather(mine[0], mine[1] - mine[6], mine[2]);
            for (int k = first; k < n; k++)
            {
                int o = k * Part;
                double x = mine[o], low = mine[o + 1], z = mine[o + 2], high = mine[o + 4], r = mine[o + 6];
                for (int i = 0; i < nearCount; i++)
                {
                    ref Box b = ref boxes[near[i]];
                    if (b.LowX > x + r || b.HighX < x - r || b.LowZ > z + r || b.HighZ < z - r || b.LowY > high + r || b.HighY < low - r) continue;
                    if (!Touch(ref b, x, low, high, z, r, out double nx, out double ny, out double nz, out double depth)) continue;
                    if (depth > 0.00001 && !(k > 0 && ny >= WallY)) Add(nx, ny, nz, depth);
                }
            }
        }

        // Whether an upright capsule (the segment from (x, low, z) to (x, high, z), `r` round it; a ball: low = high) is in box b:
        // the way out (unit) and how deep.
        static bool Touch(ref Box b, double x, double low, double high, double z, double r, out double nx, out double ny, out double nz, out double depth)
        {
            double at = low;
            if (high > low)
            {
                // the point of the segment nearest the box
                if (b.Upright) at = Math.Clamp(b.Cy, low, high);
                else
                {
                    // (the distance to a box is convex along a line)
                    double lo = low, hi = high;
                    for (int i = 0; i < 24; i++)
                    {
                        double third = (hi - lo) / 3, a = lo + third, c = hi - third;
                        if (Off(ref b, x, a, z) <= Off(ref b, x, c, z)) hi = c; else lo = a;
                    }
                    at = (lo + hi) * 0.5;
                }
            }
            double dx = x - b.Cx, dy = at - b.Cy, dz = z - b.Cz;
            double lx = dx * b.Xx + dy * b.Xy + dz * b.Xz, ly = dx * b.Yx + dy * b.Yy + dz * b.Yz, lz = dx * b.Zx + dy * b.Zy + dz * b.Zz;
            double ox = lx - Math.Clamp(lx, -b.Hx, b.Hx), oy = ly - Math.Clamp(ly, -b.Hy, b.Hy), oz = lz - Math.Clamp(lz, -b.Hz, b.Hz);
            double off = Math.Sqrt(ox * ox + oy * oy + oz * oz);
            if (off >= r)
            {
                nx = ny = nz = depth = 0;
                return false;
            }
            if (off > 1e-9)
            {
                depth = r - off;
                ox /= off; oy /= off; oz /= off;
                nx = ox * b.Xx + oy * b.Yx + oz * b.Zx;
                ny = ox * b.Xy + oy * b.Yy + oz * b.Zy;
                nz = ox * b.Xz + oy * b.Yz + oz * b.Zz;
                return true;
            }
            // its middle is in the box: out by the nearest of its faces
            double half = (high - low) * 0.5, mid = (high + low) * 0.5;
            dy = mid - b.Cy;
            depth = double.PositiveInfinity;
            nx = ny = nz = 0;
            Out(b.Xx, b.Xy, b.Xz, b.Hx, dx, dy, dz, half, r, ref nx, ref ny, ref nz, ref depth);
            Out(b.Yx, b.Yy, b.Yz, b.Hy, dx, dy, dz, half, r, ref nx, ref ny, ref nz, ref depth);
            Out(b.Zx, b.Zy, b.Zz, b.Hz, dx, dy, dz, half, r, ref nx, ref ny, ref nz, ref depth);
            return true;
        }

        static void Out(double ax, double ay, double az, double h, double dx, double dy, double dz, double half, double r,
            ref double nx, ref double ny, ref double nz, ref double depth)
        {
            double along = dx * ax + dy * ay + dz * az, d = h + half * Math.Abs(ay) + r - Math.Abs(along);
            if (d >= depth) return;
            depth = d;
            double side = along < 0 ? -1 : 1;
            nx = ax * side; ny = ay * side; nz = az * side;
        }

        // the distance of a point to box b
        static double Off(ref Box b, double x, double y, double z)
        {
            double dx = x - b.Cx, dy = y - b.Cy, dz = z - b.Cz;
            double lx = dx * b.Xx + dy * b.Xy + dz * b.Xz, ly = dx * b.Yx + dy * b.Yy + dz * b.Yz, lz = dx * b.Zx + dy * b.Zy + dz * b.Zz;
            double ox = lx - Math.Clamp(lx, -b.Hx, b.Hx), oy = ly - Math.Clamp(ly, -b.Hy, b.Hy), oz = lz - Math.Clamp(lz, -b.Hz, b.Hz);
            return ox * ox + oy * oy + oz * oz;
        }

        static double ReachOf(Stance s, double r) => s == Stance.Prone ? ProneReach : r;

        // far: the other cannot touch a body reaching `reach` from its feet at (x, y, z)
        static bool Far(ref Other o, double x, double y, double z, double reach)
        {
            double dx = o.X - x, dz = o.Z - z, d = reach + ReachOf(o.Stance, o.R) + 0.001;
            return dx * dx + dz * dz > d * d || Math.Abs(o.Y - y) > 3;
        }

        // bodyContacts: the overlaps of `mine`'s parts from `first` on with the other: the way out of it (for a part right on one
        // of its own, (apartX, 0, apartZ))
        void BodyContacts(int n, ref Other o, double apartX, double apartZ, int first)
        {
            if (Far(ref o, mine[0], mine[1] - mine[6], mine[2], n > 1 ? ProneReach : mine[6])) return;
            int on = PartsAt(o.Pads && o.Stance == Stance.Prone, o.X, o.Y, o.Z, o.R, o.H, o.Yaw, theirs, 0, 0);
            for (int j = 0; j < on; j++)
            {
                int t = j * Part;
                for (int k = first; k < n; k++)
                {
                    int p = k * Part;
                    ClosestPoints(mine, p, theirs, t);
                    double vx = p0 - q0, vy = p1 - q1, vz = p2 - q2;
                    double dist = Math.Sqrt(vx * vx + vy * vy + vz * vz), depth = mine[p + 6] + theirs[t + 6] - dist;
                    if (depth <= 0) continue;
                    if (dist > 0.0001) Add(vx / dist, vy / dist, vz / dist, depth);
                    else Add(apartX, 0, apartZ, depth);
                }
            }
        }

        // the closest points of segments a (at ia) and b (at ib) of two parts (Ericson)
        void ClosestPoints(double[] a, int ia, double[] b, int ib)
        {
            double p1x = a[ia], p1y = a[ia + 1], p1z = a[ia + 2], p2x = b[ib], p2y = b[ib + 1], p2z = b[ib + 2];
            double d1x = a[ia + 3] - p1x, d1y = a[ia + 4] - p1y, d1z = a[ia + 5] - p1z;
            double d2x = b[ib + 3] - p2x, d2y = b[ib + 4] - p2y, d2z = b[ib + 5] - p2z;
            double rx = p1x - p2x, ry = p1y - p2y, rz = p1z - p2z;
            double lenA = d1x * d1x + d1y * d1y + d1z * d1z, lenB = d2x * d2x + d2y * d2y + d2z * d2z;
            double f = d2x * rx + d2y * ry + d2z * rz;
            double s = 0, t = 0;
            if (lenA <= 1e-9 && lenB > 1e-9) t = Math.Clamp(f / lenB, 0, 1);
            else if (lenA > 1e-9)
            {
                double c = d1x * rx + d1y * ry + d1z * rz;
                if (lenB <= 1e-9) s = Math.Clamp(-c / lenA, 0, 1);
                else
                {
                    double both = d1x * d2x + d1y * d2y + d1z * d2z, denom = lenA * lenB - both * both;
                    s = denom > 1e-9 ? Math.Clamp((both * f - c * lenB) / denom, 0, 1) : 0;
                    t = (both * s + f) / lenB;
                    if (t < 0)
                    {
                        t = 0;
                        s = Math.Clamp(-c / lenA, 0, 1);
                    }
                    else if (t > 1)
                    {
                        t = 1;
                        s = Math.Clamp((both - c) / lenA, 0, 1);
                    }
                }
            }
            p0 = p1x + d1x * s; p1 = p1y + d1y * s; p2 = p1z + d1z * s;
            q0 = p2x + d2x * t; q1 = p2y + d2y * t; q2 = p2z + d2z * t;
        }

        // apartFrom: away from the other on the floor (a side of the fighter's own when right on top of it)
        void ApartFrom(in FighterMotionState m, ref Other o)
        {
            double x = m.Position.x - o.X, z = m.Position.z - o.Z, l = Math.Sqrt(x * x + z * z);
            if (l > 0.001)
            {
                x /= l;
                z /= l;
            }
            else
            {
                double a = Salt * 0.001;
                x = (float)Math.Cos(a);
                z = -(float)Math.Sin(a);
            }
            awayX = x;
            awayZ = z;
        }

        // overlaps: every one of stance s's body at (x, y, z) lying along `yaw` (its parts from `first` on: 1 for the pads alone)
        // with the map, the walls and the others
        void Overlaps(in FighterMotionState m, Stance s, double x, double y, double z, double yaw, int first, bool fighters)
        {
            found = 0;
            int n = PartsFor(in m, s, x, y, z, yaw, mine);
            RoomContacts(n, first);
            if (!fighters) return;
            double reach = ReachOf(s, FighterMotion.StanceRadius(s));
            for (int j = 0; j < otherCount; j++)
            {
                ref Other o = ref others[j];
                if (!o.On || Far(ref o, x, y, z, reach)) continue;
                ApartFrom(in m, ref o);
                BodyContacts(n, ref o, awayX, awayZ, first);
            }
        }

        // --------------------------------------------------------------------------------- a stance's room

        // findRoom: the feet nearest (x, y, z) where stance s's body fits, at most `most` away with nothing of the map in between
        bool FindRoom(in FighterMotionState m, Stance s, double x, double y, double z, double yaw, double most)
        {
            double ax = x, az = z;
            for (int i = 0; i < 6; i++)
            {
                Overlaps(in m, s, ax, y, az, yaw, 0, true);
                double px = 0, pz = 0;
                for (int k = 0; k < found; k++)
                {
                    double depth = fd[k] - (fx[k] * px + fz[k] * pz);
                    if (depth <= Slop * 0.5) continue;
                    double side = Math.Sqrt(fx[k] * fx[k] + fz[k] * fz[k]);
                    if (side < 0.25) continue;
                    double push = (depth + Slop * 0.5) / side;
                    px += fx[k] / side * push;
                    pz += fz[k] / side * push;
                }
                if (Deepest() <= Slop)
                {
                    double top = Math.Min(FighterMotion.StanceHeight(m.Stance), FighterMotion.StanceHeight(s));
                    if ((ax != x || az != z) && !WayClear(x, y, z, ax, az, top)) return false;
                    roomX = ax; roomY = y; roomZ = az;
                    return true;
                }
                if (Math.Sqrt(px * px + pz * pz) < 0.0005) return false;
                ax += px;
                az += pz;
                if (Math.Sqrt((ax - x) * (ax - x) + (az - z) * (az - z)) > most) return false;
            }
            return false;
        }

        // wayClear: nothing of the map or a wall between feet (x, y, z) and (tx, y, tz), low, in the middle and high
        bool WayClear(double x, double y, double z, double tx, double tz, double top)
        {
            if (Math.Sqrt((tx - x) * (tx - x) + (tz - z) * (tz - z)) < 0.01) return true;
            for (int i = 0; i < 3; i++)
            {
                double k = i == 0 ? Math.Min(0.3, top * 0.5) : i == 1 ? top * 0.5 : Math.Max(top - 0.2, top * 0.5);
                var from = new GVec3((float)x, (float)(y + k), (float)z);
                var to = new GVec3((float)tx, (float)(y + k), (float)tz);
                if (world.RayHits(from, to, MotionWorld.BodyMask) || world.RayHits(to, from, MotionWorld.BodyMask)) return false;
            }
            return true;
        }

        /// planStance with what of NUDGE_MAX is left on this tick: whether the fighter can take stance `s` now, where (`at`: its
        /// feet, moved a little if it must) and lying which way. (fitStance: FighterMotion.SetStance takes it, then Placed.)
        public bool Fits(in FighterMotionState m, Stance s, double bodyYaw, out GVec3 at, out double yaw)
        {
            double face = m.Stance == Stance.Prone ? bodyYaw : m.AimYaw, most = Math.Max(NudgeMost - Nudge, 0);
            int turns = s == Stance.Prone ? Turns.Length : 1;
            for (int i = 0; i < turns; i++)
            {
                yaw = MatchPrediction.WrapAngle(face + Turns[i]);
                if (!FindRoom(in m, s, m.Position.x, m.Position.y, m.Position.z, yaw, most)) continue;
                bool moved = roomX != m.Position.x || roomZ != m.Position.z;
                at = moved ? new GVec3((float)roomX, (float)roomY, (float)roomZ) : m.Position;
                return true;
            }
            at = m.Position;
            yaw = face;
            return false;
        }

        /// fitStance's move to `at` (Fits): it stops there.
        public void Placed(ref FighterMotionState m, in GVec3 at)
        {
            if (at.Equals(m.Position)) return;
            double dx = at.x - m.Position.x, dz = at.z - m.Position.z;
            Nudge += Math.Sqrt(dx * dx + dz * dz);
            NudgeX += dx;
            NudgeZ += dz;
            m.Position = at;
            m.Velocity = new GVec3(0f, m.Velocity.y, 0f);
            Pushes++;
        }

        // --------------------------------------------------------------------------------- around the step

        /// turnProne: lying, the body turns toward the aim at PRONE_TURN_RATE, as far as its pads fit
        public void TurnProne(in FighterMotionState m, ref double bodyYaw, double dt)
        {
            if (m.Stance != Stance.Prone) return;
            double diff = MatchPrediction.WrapAngle(m.AimYaw - bodyYaw);
            if (Math.Abs(diff) < 0.001) return;
            double now = PadsDepth(in m, bodyYaw), max = MatchPrediction.ProneTurnRate * dt;
            double step = diff < -max ? -max : diff > max ? max : diff;
            for (int i = 0; i < 3; i++)
            {
                double yaw = MatchPrediction.WrapAngle(bodyYaw + step * (i == 0 ? 1 : i == 1 ? 0.5 : 0.25));
                if (PadsDepth(in m, yaw) > Math.Max(Slop, now)) continue;
                bodyYaw = yaw;
                return;
            }
        }

        double PadsDepth(in FighterMotionState m, double yaw)
        {
            Overlaps(in m, Stance.Prone, m.Position.x, m.Position.y, m.Position.z, yaw, 1, true);
            return Deepest();
        }

        double PadsInRoom(in FighterMotionState m, double x, double y, double z, double yaw)
        {
            Overlaps(in m, Stance.Prone, x, y, z, yaw, 1, false);
            return Deepest();
        }

        /// moveBody after its step, from where the step began: the pads' part of the move taken back, then the body kept out of
        /// the others and out of the map
        public void AfterStep(ref FighterMotionState m, in GVec3 from, double bodyYaw)
        {
            PadsBack(ref m, in from, bodyYaw);
            KeepApart(ref m, in from, bodyYaw);
            KeepOut(ref m, bodyYaw);
        }

        void PadsBack(ref FighterMotionState m, in GVec3 from, double yaw)
        {
            if (m.Stance != Stance.Prone || m.Position.Equals(from)) return;
            double bx = from.x, by = from.y, bz = from.z, dx = (double)m.Position.x - bx, dy = (double)m.Position.y - by, dz = (double)m.Position.z - bz;
            double most = Math.Max(PadsInRoom(in m, bx, by, bz, yaw), Slop);
            if (PadsInRoom(in m, m.Position.x, m.Position.y, m.Position.z, yaw) <= most) return;
            double lo = 0, hi = 1;
            for (int i = 0; i < 10; i++)
            {
                double t = (lo + hi) * 0.5;
                if (PadsInRoom(in m, bx + dx * t, by + dy * t, bz + dz * t, yaw) > most) hi = t; else lo = t;
            }
            GVec3 was = m.Position;
            Push(ref m, bx + dx * lo - was.x, by + dy * lo - was.y, bz + dz * lo - was.z);
            AlongGone(ref m, dx, dy, dz);
            if (!m.Position.Equals(was)) Pushes++;
        }

        // nearOf: the others whose bodies reach within `extra` of the fighter's; their count
        int CloseOf(in FighterMotionState m, double extra)
        {
            double mineReach = ReachOf(m.Stance, FighterMotion.StanceRadius(m.Stance)) + extra;
            int n = 0;
            for (int j = 0; j < otherCount; j++)
            {
                ref Other o = ref others[j];
                if (!o.On) continue;
                double dx = o.X - m.Position.x, dz = o.Z - m.Position.z, d = mineReach + ReachOf(o.Stance, o.R) + 0.001;
                if (dx * dx + dz * dz > d * d || Math.Abs(o.Y - m.Position.y) > 3 + extra) continue;
                close[n++] = j;
            }
            return n;
        }

        // keepApart: what the move made of an overlap with another is taken back at once, against its side flat, on top of it or
        // under it along the way out; what was there before eases out at half its depth a tick, at most SOFT_PUSH, to the side;
        // the velocity into the other goes. Where that is blocked, back along its own move as far as that frees it.
        void KeepApart(ref FighterMotionState m, in GVec3 from, double yaw)
        {
            if (otherCount == 0) return;
            double mx = (double)m.Position.x - from.x, my = (double)m.Position.y - from.y, mz = (double)m.Position.z - from.z;
            int nn = CloseOf(in m, Math.Sqrt(mx * mx + my * my + mz * mz) + 2 * SoftPush);
            if (nn == 0) return;
            int n0 = PartsFor(in m, m.Stance, from.x, from.y, from.z, yaw, mine);
            for (int i = 0; i < nn; i++)
            {
                found = 0;
                BodyContacts(n0, ref others[close[i]], 1, 0, 0);
                was[close[i]] = Deepest();
            }
            GVec3 at = m.Position;
            bool touched = false;
            for (int pass = 0; pass < 2; pass++)
            {
                int n = PartsFor(in m, m.Stance, m.Position.x, m.Position.y, m.Position.z, yaw, mine);
                double px = 0, py = 0, pz = 0;
                for (int i = 0; i < nn; i++)
                {
                    ref Other o = ref others[close[i]];
                    ApartFrom(in m, ref o);
                    found = 0;
                    BodyContacts(n, ref o, awayX, awayZ, 0);
                    int k = -1;
                    for (int c = 0; c < found; c++)
                        if (k < 0 || fd[c] > fd[k]) k = c;
                    if (k < 0) continue;
                    touched = true;
                    double ox = fx[k], oy = fy[k], oz = fz[k], depth = fd[k] - (ox * px + oy * py + oz * pz);
                    if (depth <= 0.0005) continue;
                    double made = Math.Min(Math.Max(depth - was[close[i]], 0), depth);
                    double soft = pass == 0 ? Math.Min((depth - made) * 0.5, SoftPush) : 0;
                    double side = Math.Sqrt(ox * ox + oz * oz);
                    GVec3 v = m.Velocity;
                    if (Math.Abs(oy) < WallY)
                    {
                        double hx = ox / side, hz = oz / side, t = made / side + soft;
                        px += hx * t;
                        pz += hz * t;
                        double into = -(v.x * hx + v.z * hz);
                        if (into > 0) m.Velocity = new GVec3((float)(v.x + hx * into), v.y, (float)(v.z + hz * into));
                    }
                    else
                    {
                        px += ox * made; py += oy * made; pz += oz * made;
                        double sx = ox, sz = oz, sl = side;
                        if (sl < 0.3)
                        {
                            sx = awayX;
                            sz = awayZ;
                            sl = 1;
                        }
                        px += sx / sl * soft;
                        pz += sz / sl * soft;
                        double into = -(v.x * ox + v.y * oy + v.z * oz);
                        if (into > 0) m.Velocity = new GVec3((float)(v.x + ox * into), (float)(v.y + oy * into), (float)(v.z + oz * into));
                    }
                }
                if (py < 0 && m.OnFloor) py = 0;            // (the floor holds it: the push to the side stays)
                if (Math.Sqrt(px * px + py * py + pz * pz) < 0.0001) break;
                Push(ref m, px, py, pz);
            }
            // squeezed: back the way it came, as far as that frees it
            if (touched && MadeAt(in m, nn, m.Position.x, m.Position.y, m.Position.z, yaw) > Slop)
            {
                double bx = from.x, by = from.y, bz = from.z, dx = m.Position.x - bx, dy = m.Position.y - by, dz = m.Position.z - bz;
                double lo = 0, hi = 1;
                for (int i = 0; i < 10; i++)
                {
                    double t = (lo + hi) * 0.5;
                    if (MadeAt(in m, nn, bx + dx * t, by + dy * t, bz + dz * t, yaw) > Slop) hi = t; else lo = t;
                }
                Push(ref m, bx + dx * lo - m.Position.x, by + dy * lo - m.Position.y, bz + dz * lo - m.Position.z);
                AlongGone(ref m, dx, dy, dz);
            }
            if (!m.Position.Equals(at)) Pushes++;
        }

        // madeAt: the deepest of the overlaps with the near others at (x, y, z) beyond what was
        double MadeAt(in FighterMotionState m, int nn, double x, double y, double z, double yaw)
        {
            int n = PartsFor(in m, m.Stance, x, y, z, yaw, mine);
            double worst = 0;
            for (int i = 0; i < nn; i++)
            {
                found = 0;
                BodyContacts(n, ref others[close[i]], 1, 0, 0);
                worst = Math.Max(worst, Deepest() - was[close[i]]);
            }
            return worst;
        }

        // alongGone: the velocity along a move taken back goes
        static void AlongGone(ref FighterMotionState m, double dx, double dy, double dz)
        {
            double l = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            GVec3 v = m.Velocity;
            double along = l > 1e-6 ? (v.x * dx + v.y * dy + v.z * dz) / l : 0;
            if (along > 0) m.Velocity = new GVec3((float)(v.x - dx / l * along), (float)(v.y - dy / l * along), (float)(v.z - dz / l * along));
        }

        // keepOut: out of anything of the map or a wall the body is in by more than FIT_SLOP, along each overlap's own way out, and
        // the velocity into it goes; never across a wall and only further out, else it stays
        void KeepOut(ref FighterMotionState m, double yaw)
        {
            double x = m.Position.x, y = m.Position.y, z = m.Position.z;
            double tx = 0, ty = 0, tz = 0, before = 0;
            for (int i = 0; i < 3; i++)
            {
                found = 0;
                RoomContacts(PartsFor(in m, m.Stance, x + tx, y + ty, z + tz, yaw, mine), 0);
                if (i == 0) before = Deepest();
                double sx = 0, sy = 0, sz = 0;
                for (int k = 0; k < found; k++)
                {
                    double depth = fd[k] - (fx[k] * sx + fy[k] * sy + fz[k] * sz);
                    if (depth <= Slop + Hair) continue;
                    sx += fx[k] * depth;
                    sy += fy[k] * depth;
                    sz += fz[k] * depth;
                }
                if (Math.Sqrt(sx * sx + sy * sy + sz * sz) < 0.0005) break;
                tx += sx;
                ty += sy;
                tz += sz;
            }
            if (tx == 0 && ty == 0 && tz == 0) return;
            if ((tx != 0 || tz != 0) && !WayClear(x, y, z, x + tx, z + tz, FighterMotion.StanceHeight(m.Stance))) return;
            found = 0;
            RoomContacts(PartsFor(in m, m.Stance, x + tx, y + ty, z + tz, yaw, mine), 0);
            if (Deepest() > before - 0.0005) return;
            Pushes++;
            m.Position = new GVec3((float)(x + tx), (float)(y + ty), (float)(z + tz));
            double l = Math.Sqrt(tx * tx + ty * ty + tz * tz), nx = tx / l, ny = ty / l, nz = tz / l;
            GVec3 v = m.Velocity;
            double into = -(v.x * nx + v.y * ny + v.z * nz);
            if (into > 0) m.Velocity = new GVec3((float)(v.x + nx * into), (float)(v.y + ny * into), (float)(v.z + nz * into));
        }

        // The mover's move_and_collide of a push: along (dx, dy, dz) as far as the capsule stays out of the map and the walls (what it
        // leans on already is no stop: it may stay as deep in it).
        void Push(ref FighterMotionState m, double dx, double dy, double dz)
        {
            double x = m.Position.x, y = m.Position.y, z = m.Position.z;
            double r = FighterMotion.StanceRadius(m.Stance), h = FighterMotion.StanceHeight(m.Stance);
            Gather(x, y, z);
            double go = 1;
            if (!Free(x, y, z, dx, dy, dz, 1, r, h))
            {
                double lo = 0, hi = 1;
                for (int i = 0; i < 8; i++)
                {
                    double t = (lo + hi) * 0.5;
                    if (Free(x, y, z, dx, dy, dz, t, r, h)) lo = t; else hi = t;
                }
                go = lo;
            }
            m.Position = new GVec3((float)(x + dx * go), (float)(y + dy * go), (float)(z + dz * go));
        }

        bool Free(double x, double y, double z, double dx, double dy, double dz, double t, double r, double h)
        {
            const double Lean = 0.0001;
            double ax = x + dx * t, ay = y + dy * t, az = z + dz * t;
            for (int i = 0; i < nearCount; i++)
            {
                ref Box b = ref boxes[near[i]];
                if (b.LowX > ax + r || b.HighX < ax - r || b.LowZ > az + r || b.HighZ < az - r || b.LowY > ay + h || b.HighY < ay) continue;
                if (!Touch(ref b, ax, ay + r, ay + h - r, az, r, out _, out _, out _, out double depth) || depth <= Lean) continue;
                Touch(ref b, x, y + r, y + h - r, z, r, out _, out _, out _, out double at);
                if (depth > at + Lean) return false;
            }
            return true;
        }
    }

    /// The phone's own shots as they are shown ahead of the room's word (MatchPrediction's head, THE OWN SHOTS AHEAD): each once,
    /// on the input tick the prediction first fires it, and which of them the room has told, moved or refused since. MatchClient
    /// asks for each tick it sends (Sent) and each snapshot its own fighter takes (Taken, Refused), and pairs the room's SHOTs
    /// with them (Told). Allocates nothing.
    public sealed class MatchOwnShots
    {
        /// A shot the prediction fires within this many ticks of the tick another was shown on, which it no longer has anywhere, is
        /// that one, moved: the trigger pressed once and shown once.
        public const int MostMoved = 12;
        /// room.js LATE_KEEP: what a tick asks for still counts this many ticks late. A SHOT that far behind is still the one shown,
        /// and a shot without one is refused then.
        public const int MostLate = 30;
        /// So many refused with none of the room's in between: it does not fire as this phone thinks. The next ones are shown with
        /// the room's word again, until it tells one.
        public const int MostRefused = 2;
        /// The most that wait (the quickest gun's, every fifth tick, over MatchPrediction.MostAhead and MostLate).
        public const int MostWaiting = 32;

        struct Waiting
        {
            public MatchOwnShot Shot;
            public long At;             // the tick the prediction fires it on now
        }

        readonly MatchPrediction prediction;
        readonly Waiting[] waiting = new Waiting[MostWaiting];      // the oldest first
        int count, refusedInARow, made;
        long ack = -1;

        /// The shots of `prediction` (null: none is ever shown ahead).
        public MatchOwnShots(MatchPrediction prediction) => this.prediction = prediction;

        /// The shots shown whose SHOT the room has not told yet.
        public int Count => count;
        /// Counts: shots shown ahead; those a snapshot moved to another tick; the room's SHOTs that were shown before, and those
        /// that were not; the shots shown that the room refused.
        public int Shown => made;
        public int Moved { get; private set; }
        public int ToldShown { get; private set; }
        public int ToldNew { get; private set; }
        public int RefusedCount { get; private set; }

        /// A shot through a bolt action's scope waits for the room's word: the player's sight comes down with the shot, but the
        /// room must still have it up should the shot's tick come late (without it the bullet flies wide).
        public bool HoldsScope
        {
            get
            {
                for (int i = 0; i < count; i++)
                    if (waiting[i].Shot.Line.Ads && Scoped(waiting[i].Shot.Weapon)) return true;
                return false;
            }
        }

        static bool Scoped(byte weapon) => Weapons.Def(MatchProtocol.WeaponIds[weapon]).Scope == "sniper";

        /// A new match, a new socket, a new round: nothing waits (and the counts go on).
        public void Forget()
        {
            count = 0;
            refusedInARow = 0;
            ack = -1;
        }

        /// The prediction was just given input tick `seq` (MatchPrediction.Sent): true when a shot goes on it that was not shown
        /// yet: `shot`, to be shown now.
        public bool Sent(uint seq, out MatchOwnShot shot)
        {
            shot = default;
            if (prediction == null || !prediction.ShotAt(seq, out MatchShotLine line)) return false;
            for (int i = 0; i < count; i++)
            {
                ref Waiting w = ref waiting[i];
                if (w.Shot.Weapon != line.Weapon || Stands(in w, seq) || Math.Abs(seq - (long)w.Shot.Seq) > MostMoved) continue;
                if (w.At != seq) Moved++;
                w.At = seq;
                return false;
            }
            if (refusedInARow >= MostRefused) return false;
            if (count == MostWaiting) Remove(0);
            made++;
            shot = new MatchOwnShot { Seq = seq, Weapon = line.Weapon, Id = made, Line = line };
            waiting[count].Shot = shot;
            waiting[count].At = seq;
            count++;
            return true;
        }

        /// The prediction took a snapshot (its ack_seq): where it fires the waiting ones now, stepped again from there.
        public void Taken(uint ackSeq)
        {
            ack = ackSeq == MatchProtocol.NoSeq ? -1 : ackSeq;
            if (prediction == null || !prediction.Predicting) return;
            long end = prediction.NewestSeq + 1L;
            for (int i = 0; i < count; i++)
            {
                ref Waiting w = ref waiting[i];
                if (Stands(in w, end)) continue;
                long from = Math.Max(ack + 1, (long)w.Shot.Seq - MostMoved), to = Math.Min(end - 1, (long)w.Shot.Seq + MostMoved);
                if (i > 0) from = Math.Max(from, waiting[i - 1].At + 1);
                for (long q = from; q <= to; q++)
                {
                    if (!prediction.ShotAt((uint)q, out MatchShotLine line) || line.Weapon != w.Shot.Weapon || Another(i, q)) continue;
                    w.At = q;
                    Moved++;
                    break;
                }
            }
        }

        /// One shown that the room went past without firing it (Taken's ack, MostLate ticks on): true once for each, `shot` as it
        /// was shown.
        public bool Refused(out MatchOwnShot shot)
        {
            for (int i = 0; i < count; i++)
            {
                if (ack - waiting[i].Shot.Seq < MostLate) continue;
                shot = waiting[i].Shot;
                Remove(i);
                refusedInARow++;
                RefusedCount++;
                return true;
            }
            shot = default;
            return false;
        }

        /// The room told a shot of the player's own with `weapon`, fired on input tick `seq` (a SHOT, Mine): true when it was shown
        /// already, `shot` as it was shown; it waits no more.
        public bool Told(long seq, byte weapon, out MatchOwnShot shot)
        {
            refusedInARow = 0;
            int at = -1;
            for (int i = 0; i < count && at < 0; i++)
                if (waiting[i].At == seq && waiting[i].Shot.Weapon == weapon) at = i;
            // else the oldest that fits: its tick came late to the room, or the room fired a little sooner than the prediction had it
            // (two shots of a gun are never closer than its interval: it is no other)
            for (int i = 0; i < count && at < 0; i++)
            {
                ref Waiting w = ref waiting[i];
                if (w.Shot.Weapon != weapon) continue;
                if (seq > w.At ? seq - w.Shot.Seq <= MostLate : w.At - seq < Apart(weapon)) at = i;
            }
            if (at < 0)
            {
                ToldNew++;
                shot = default;
                return false;
            }
            shot = waiting[at].Shot;
            Remove(at);
            ToldShown++;
            return true;
        }

        // the ticks between two shots of a weapon with the trigger held
        int Apart(byte weapon) => (int)Math.Ceiling(prediction.NumbersOf(weapon).Interval * MatchProtocol.TickHz - 1e-6);

        // the prediction still fires a waiting one where it was last, before tick `end` and after what the room has stepped
        bool Stands(in Waiting w, long end) => w.At > ack && w.At < end && prediction.ShotAt((uint)w.At, out _);

        // another of those waiting is the shot on tick `q` (the ones before `i` are earlier: Taken)
        bool Another(int i, long q)
        {
            for (int k = i + 1; k < count; k++)
                if (waiting[k].At == q) return true;
            return false;
        }

        void Remove(int i)
        {
            count--;
            for (int k = i; k < count; k++) waiting[k] = waiting[k + 1];
        }
    }
}
