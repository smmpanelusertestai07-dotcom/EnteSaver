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
// NOT HERE YET: the body rules (design BODIES, bodies.js, which the sp-body lane ports to Core.Rules): the room keeps
// fighters apart and out of the map around its step (a stance's room, the lying body's pads, the pushes). Here a stance
// change needs only the head-room ray, a lying body lies along the aim and turns toward it unblocked (bodies.js
// turnProne's first try: BodyYaw, which the step's own ProneYaw follows), FighterMotion steps without its body rules
// (BodiesOn false: motion.js stepMove, which leaves the lying body as it lies; their state at FighterMotion.Spawn's
// neutral values), and nothing pushes: where the room's body rules move the fighter (bodies.js counts each push:
// a touch of another fighter, a pad against a wall, a stance with no room) the next snapshot corrects it, smoothed
// (MatchOwnFighter). Nor what a press starts that the room alone can place or time (WALL, THROW, a revive, a heal's end):
// YOUR STATE brings those. Goldens/Match/predict_vectors.json (made by the room's own code: predict_vectors.mjs) holds
// this step to the room's within 1 mm and 1 cm/s (Tests/Net.Protocol/Match/MatchPredictionGoldenTests.cs).
//
// THE SHIELD WALLS standing are boxes in the room's world (world.js addWall), which its step meets: so they stand in this
// world too, from the room's WALL to its WALL_GONE (WallUp, WallGone: MatchClient passes on what MatchView tells; where the
// wire has them, at most 8 mm off along each axis). Without them a run against one goes on through it on the phone alone:
// the fighter and the camera up to a metre past where the room has them and shoots from.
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
using WolfArena.Core.Rules.Combat;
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
        public double Yaw, Pitch;                       // the aim, radians
        public double RecoilPitchDeg, RecoilYawDeg;     // the room's part of the recoil on it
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

        readonly MotionWorld world;
        readonly bool cargo;        // the world is MapWorld's (its spawn barriers stand until the fight)
        bool barriersOn;
        bool onMap = true;          // the room plays the map the world is (WELCOME's map: CARGO CAGE's for MapWorld's)

        // the shield walls standing: each one's boxes in the world, by its id (-1: none)
        readonly int[] wallBoxes = new int[256 * ShieldWallBoxes.SHAPES];

        // the ticks sent, at seq % Kept, and what the step made of each
        readonly MatchInputTick[] tickAt = new MatchInputTick[Kept];
        readonly uint[] seqAt = new uint[Kept];
        readonly bool[] sentAt = new bool[Kept];
        readonly bool[] madeAt = new bool[Kept];
        readonly double[] lockAt = new double[Kept];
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
        byte hand, gun;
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
        int burst;

        /// A prediction on `world`: the match's map (OnMap: `cargoCage`, MapWorld.Build's, whose spawn barriers stand
        /// until the fight), or a world of a test's own (no barriers).
        public MatchPrediction(MotionWorld world, bool cargoCage = false)
        {
            this.world = world ?? throw new ArgumentNullException(nameof(world));
            cargo = cargoCage;
            barriersOn = cargo && MapWorld.BarriersOn(world);
            for (int i = 0; i < numbers.Length; i++) numbers[i] = MatchGunNumbers.Of(Weapons.Def(MatchProtocol.WeaponIds[i]));
            BodyRulesOff(ref m);
            Array.Fill(wallBoxes, -1);
            Reset();
        }

        /// The numbers of weapon `index` (MatchProtocol.WeaponIds) the prediction steps by (THE WEAPONS' NUMBERS).
        public MatchGunNumbers NumbersOf(int index) => numbers[index];

        /// A room of other numbers: weapon `index` steps by `n` from now on.
        public void SetNumbers(int index, in MatchGunNumbers n) => numbers[index] = n;

        /// A prediction on CARGO CAGE (WELCOME's map 1, the only one: MapWorld.Build, the boxes the room steps against).
        public static MatchPrediction OnMap() => new MatchPrediction(MapWorld.Build(), true);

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
        /// The part of the recoil the room adds to the aim (degrees up, and to the left as the yaw counts) after input
        /// tick Seq, and before it: the head's THE RECOIL.
        public double RecoilPitchDeg => recoilPitch;
        public double RecoilYawDeg => recoilYaw;
        public double RecoilPitchBeforeDeg => recoilPitchBefore;
        public double RecoilYawBeforeDeg => recoilYawBefore;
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
        /// 100)), its health and its map (MapWorld's world predicts CARGO CAGE only: on another map the fighter is where
        /// YOUR STATE says); the ticks of a socket before are forgotten (stepped already, or given again from the
        /// WELCOME's next_seq).
        public void OnWelcome(in MatchWelcome w)
        {
            ruleSpeed = w.Speed / 100.0;
            ruleJump = Math.Sqrt(w.Jump / 100.0);
            hpMax = w.Hp;
            onMap = !cargo || w.Map == MatchProtocol.MapCargoCage;
            Forget();
        }

        /// The room plays the map this prediction's world is (WELCOME's map).
        public bool OnTheMap => onMap;

        /// A shield wall stands at (x, y, z), facing along `yaw` (the room's WALL): the next steps meet it.
        public void WallUp(byte id, double x, double y, double z, double yaw)
        {
            WallGone(id);
            var at = new GVec3((float)x, (float)y, (float)z);
            var along = new GVec3((float)-Math.Sin(yaw), 0f, (float)-Math.Cos(yaw));
            for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
            {
                ShieldWallBoxes.BoxOf(k, at, along, out GVec3 center, out GVec3 half, out GVec3 ax, out GVec3 ay, out GVec3 az);
                wallBoxes[id * ShieldWallBoxes.SHAPES + k] = world.AddBox(center, half, ax, ay, az, MotionWorld.LayerShield);
            }
        }

        /// Wall `id` stands no more (WALL_GONE, a new round); nothing without it.
        public void WallGone(byte id)
        {
            for (int k = 0; k < ShieldWallBoxes.SHAPES; k++)
            {
                ref int box = ref wallBoxes[id * ShieldWallBoxes.SHAPES + k];
                if (box >= 0) world.RemoveBox(box);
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
            newest = seq;
            anySent = true;
            if (predicting && seq == unchecked(at + 1) && unchecked(seq - baseAck) <= MostAhead)
            {
                Mark();
                Step(in t, seq);
                at = seq;
            }
            else if (hasBase) Replay();     // from YOUR STATE again (and no further than MostAhead: else not at all)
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
            From(in tickAt[ia], baseAck);
            MatchInputTick last = tickAt[ia];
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
                if (Has(seq, out int i)) last = tickAt[i];
                else last.Buttons &= MatchButtons.Held;     // never given: the room repeats the held buttons (TIMING)
                Step(in last, seq);
            }
            at = newest;
            predicting = true;
        }

        // where the fighter and its recoil are before the newest tick
        void Mark()
        {
            beforeThat = before;
            before = m.Position;
            recoilPitchBefore = recoilPitch;
            recoilYawBefore = recoilYaw;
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
            reloading = me.Reloading;
            reloadLeft = own && reloadingAt[i] && Ms(reloadAt[i]) == Ms(me.ReloadS) ? reloadAt[i] : me.ReloadS;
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
            m.ProneYaw = bodyYaw;
        }

        // FighterMotion's body rules (BodiesOn: the room's bodies.js, not here yet, the file's head) off, and their state as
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

        // rules.js _fighterStep for a living fighter with this tick's input (predict.test.mjs Prediction.step), then
        // what it made of the tick kept for the next snapshot
        void Step(in MatchInputTick t, uint seq)
        {
            Steps++;
            const double dt = FighterMotion.Dt;
            // 1. the input (_look every tick; _input unless frozen)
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
                            line.Yaw = m.AimYaw;
                            line.Pitch = MatchQuant.PitchOf16(t.Pitch);
                            line.RecoilPitchDeg = recoilPitch;
                            line.RecoilYawDeg = recoilYaw;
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
            // 3. the movement (bodies.js moveBody without the body rules: the file's head); the step's lying body lies
            // the way this one turned it (FighterMotion leaves it as it lies without BodiesOn)
            m.FiringRecently = since < FireMoveTicks;
            TurnProne(dt);
            m.ProneYaw = bodyYaw;
            m = FighterMotion.Step(m, world);
            if (m.OnWall || m.OnCeiling) WallSteps++;
            int i = Slot(seq);
            if (sentAt[i] && seqAt[i] == seq)
            {
                madeAt[i] = true;
                lockAt[i] = m.StanceLock;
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

        // fighter.gd set_stance with the head-room ray (the body's room: not here, the file's head); a lying body lies
        // along its facing (bodies.js planStance's first try)
        void SetStance(Stance s)
        {
            Stance before = m.Stance;
            if (before == s) return;
            if (FighterMotion.SetStance(ref m, s, world))
                bodyYaw = WrapAngle(before == Stance.Prone ? bodyYaw : m.AimYaw);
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
                : index == (byte)MatchKit.Fists ? MatchProtocol.WeaponFists : MatchProtocol.WeaponSidearm;
            if (id >= numbers.Length) id = MatchProtocol.WeaponFists;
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
            reloadLeft = def.Reload;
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

        // bodies.js turnProne with nothing in the way: toward the aim at PRONE_TURN_RATE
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
            if (!cargo || on == barriersOn) return;
            MapWorld.SetBarriers(world, on);
            barriersOn = on;
        }

        /// bodies.js wrapAngle (wrapf(a, -PI, PI)).
        public static double WrapAngle(double a)
        {
            const double t = Math.PI * 2;
            return a - t * Math.Floor((a + Math.PI) / t);
        }

        static int Ms(double seconds) => MatchQuant.Ms16(seconds);
    }
}
