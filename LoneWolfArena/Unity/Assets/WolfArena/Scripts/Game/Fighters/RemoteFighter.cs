// duelnet lane (STEP 1): scripts/remote_fighter.gd on main (a404eb58; the file's last commit 4d28e5f3): the other phone's
// player in a 1 vs 1 over the phone-to-phone session, which in Unity is PLAY WITHOUT INTERNET (the LAN; the online 1 vs
// 1 plays on the match server, where MatchOthers draws the others). Its state is Core.Rules/Net/RemotePack.cs, its
// smoothing and its body among the others' Core.Rules/Net/NetSmoother.cs, its drawn body Bot.Net.cs; fighter.gd's
// held_recently and net_arms are FighterBase.Net.cs. The arena's session code (arena.gd: _on_net_state, _on_net_event,
// _on_peer_away, net_hit ...) is STEP 2's Arena.Net.cs. Goldens: Goldens/Duel/push.json and stream.json (make_opponent.gd),
// made by remote_fighter.gd itself. What it does beyond the Godot game is in Tools/ported_from/gap_lan_motion.txt. The
// DUO / SQUAD parts (knocked, the knock HP, the bleed while away, hits from the host's bots) serve the team matches
// over a session (TeamArenaNet), which the match server plays in Unity: they are marked TODO(squad) where the team
// modes' knock is needed, and never happen in the 1 vs 1 (team -1 never knocks).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Core.Rules.Net;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    /// <summary>
    /// remote_fighter.gd: the other phone's player in an online match (it stands in for the bot, so the arena, HUD and
    /// results treat it the same: a Bot). It has no AI: it follows the state that phone sends (20 times a second, drawn a
    /// little in the past between the states: NetSmoother), shows its shots (RemoteShot), and never loses HP by itself:
    /// hits on it are sent to its phone (HitSent: the arena's net_hit), which applies them and reports its HP and its
    /// death back. Places are the arena's own space (Unity's; the movement state's in Godot space, as the bot's); the
    /// states and shots come in Godot space. Its tick is remote_fighter.gd's _physics_process, never the bot's movement
    /// or brain. It is also the HUD's IAwayFighterView (Game/Contracts/HudNetContracts.cs): Away (hud.gd _draw_away:
    /// RECONNECTING over it).
    /// </summary>
    [DefaultExecutionOrder(1)]
    public sealed class RemoteFighter : Bot, IFighterView, IAwayFighterView
    {
        public const int STATE_SIZE = RemotePack.STATE_SIZE;
        public const int FACING_SENT = RemotePack.FACING_SENT;
        public const int FACING_STEPS = RemotePack.FACING_STEPS;
        public const double SHOT_FACE_S = RemotePack.SHOT_FACE_S;
        public const double RESYNC_S = RemotePack.RESYNC_S;
        public const int HELD_GRACE_MS = RemotePack.HELD_GRACE_MS;

        /// <summary>
        /// UNITY ONLY: two more flags of a state (RemotePack's, past the body's facing: a Godot phone reads them as nothing):
        /// its player reloads, and throws a grenade (from the throw to the grenade leaving the hand). The match server tells
        /// them of every fighter; the Godot game's phone-to-phone states do not, so its opponent never reloads.
        /// </summary>
        public const long RELOADING = 1 << 17, THROWING = 1 << 18;

        const long NotHeld = -1000000;          // _held_ms.get(index, -1000000)

        GVec3 netPos = GVec3.INF;               // _net_pos (Godot space)
        double netYaw;
        double netPitch;
        double netTurn;
        double shotAt = -99.0;                  // when its last shot showed (_now)
        bool netFloor = true;
        double netY = double.PositiveInfinity;  // the height in the last state (a rise off the floor is a jump)
        bool netHeal, netReload, netThrow;
        int down;                               // physics ticks since it was eliminated (Fall)
        double hpReported = FighterRules.MAX_HP;
        double hitSentAt = -99.0;
        readonly NetSmoother smooth = new NetSmoother();
        NetAhead ahead;                         // _ahead: its newest state and how to carry it on (NetSmoother.Ahead)
        bool hasAhead;                          // (_ahead is not empty)
        // _held_ms: the kit index each of its states reported, with when (this phone's clock, ms)
        readonly long[] heldMs = { NotHeld, NotHeld, NotHeld };
        // knock_hp as its states report it while knocked (DUO / SQUAD only). TODO(squad): FighterBase's knock HP once the
        // team modes keep it; the 1 vs 1 never knocks.
        double knockHp;

        /// <summary>
        /// hp_left: its HP as this phone's own hits leave it: its reports come back a round trip late, so a hit shows (and
        /// counts) what it will really take there, never more than is left (hit_points: the same armour and whole points
        /// its phone applies). Back in step with its reports once no hit has been sent for RESYNC_S, or at once when they
        /// show less (the zone, a fall).
        /// </summary>
        public double HpLeft { get; private set; } = FighterRules.MAX_HP;

        /// <summary>
        /// away: its player is AWAY (no link, the app in the background): it stands where its last state left it, moves
        /// and shoots no more.
        /// </summary>
        public bool Away { get; private set; }

        /// <summary>
        /// decided_here: this phone decides its HP while it is away (1 vs 1: the phone still there): hits and the zone take
        /// it here as a fighter's own (FighterBase.TakeDamage), so it can go down.
        /// </summary>
        public bool DecidedHere { get; private set; }

        /// <summary>hp_cap: back, its reports may not heal what it lost meanwhile until its phone took the word (-1: none).</summary>
        public double HpCap { get; private set; } = -1.0;

        /// <summary>body_turn: the drawn body's yaw off the aim (radians): where its phone draws it.</summary>
        public double BodyTurn => motion.BodyTurn;

        /// <summary>
        /// trip_ms: the trip its states take to this phone (ms) beyond what the smoother's clock offset holds (NetSmoother.
        /// Ahead adds its margin); below 0: AheadTrip, asked each tick.
        /// </summary>
        public double TripMs { get; set; } = -1.0;

        /// <summary>arena.ahead_trip(): the session's trip (s) for a TripMs below 0 (the arena sets it; none: 0).</summary>
        public Func<double> AheadTrip { get; set; }

        /// <summary>
        /// The walk the character model plays (model.update_locomotion's first argument: the velocity in the drawn body's
        /// frame, x right, y forward).
        /// </summary>
        public Vector2 Locomotion { get; private set; }

        /// <summary>
        /// arena.net_hit(amount, zone, from_pos) (net_hit_by in the team matches): a hit this phone's player landed on it
        /// (the target, the attacker, the damage before the armour, the zone, where it came from in Unity space), for the
        /// session to send to its phone.
        /// </summary>
        public event Action<RemoteFighter, FighterBase, double, string, Vector3> HitSent;

        /// <summary>model.on_jump(): off the floor going up (the take-off, not the fall).</summary>
        public event Action ModelJumped;

        /// <summary>model.play_heal(on): it heals (or revives) on its phone.</summary>
        public event Action<bool> ModelHealing;

        /// <summary>model.on_fire(): its shot or punch.</summary>
        public event Action ModelFired;

        /// <summary>
        /// RemoteFighter.new() under `parent` (arena.gd _spawn_fighters, online), moving through `world`, named "Bot",
        /// drawn wearing the other player's `bundle` (Game.session.opponent.bundle) with `gunModel` in its hands
        /// (setup_fighter(bot_bundle, pick): Bot.CreateAs).
        /// </summary>
        public static new RemoteFighter Create(Transform parent, MotionWorld world, string bundle = "default",
            string gunModel = CharacterModel.FallbackGunModel)
        {
            var made = CreateAs<RemoteFighter>(parent, world, bundle, gunModel);
            made.motion.BodyFacesLie = true;    // (not is_player: its drawn body leans with its slope, each frame: DrawBody)
            made.JoinBodies();
            made.BePuppet();
            return made;
        }

        // `if model:` (null once Unity destroyed it, so `?.` is safe on it)
        CharacterModel Drawn
        {
            get
            {
                CharacterModel m = Model;
                return m != null ? m : null;
            }
        }

        // setup_fighter's `collision_layer = LAYER_PUPPET; collision_mask = 0`, and _placed_by_net(): put where its states
        // say, never moved by physics here, colliding with nothing (the fighters run here keep clear of it themselves:
        // FighterBodies.KeepApart). reset_for_round sets the layer again after the bot's.
        void BePuppet() => NetPuppet.Make(world.Bodies, motion.BodyId);

        protected override void OnEnable()
        {
            base.OnEnable();
            if (world != null)
                BePuppet();                     // (back in the tree with a new body: the other phone's again)
        }

        /// <summary>pack(f, round_index): `f`'s state into `state` (STATE_SIZE floats): FighterBase.PackState.</summary>
        public static void Pack(FighterBase f, float[] state, long roundIndex = 1)
        {
            if (f == null)
                throw new ArgumentNullException(nameof(f));
            f.PackState(state, roundIndex);
        }

        /// <summary>facing_bits(turn).</summary>
        public static long FacingBits(double turn) => RemotePack.FacingBits(turn);

        /// <summary>facing_from(flags).</summary>
        public static double FacingFrom(long flags) => RemotePack.FacingFrom(flags);

        /// <summary>drawn_yaw(): aim_yaw + body_turn (where its body faces).</summary>
        public double DrawnYaw() => motion.AimYaw + motion.BodyTurn;

        /// <summary>fighter.gd drawn_yaw() for the HUD and the minimap (Godot radians).</summary>
        public new float DrawnYawGodot => (float)DrawnYaw();

        /// <summary>set_away(on, here): its player went away (frozen; `here`: decided by this phone) or came back.</summary>
        public void SetAway(bool on, bool here)
        {
            if (on == Away)
            {
                DecidedHere = on && here;
                return;
            }
            Away = on;
            DecidedHere = on && here;
            smooth.Clear();
            netPos = motion.Position;
            if (!on && motion.Alive)
                HpCap = HpValue;
            ShowAhead(false);
        }

        /// <summary>
        /// held_recently(index): whether its states had weapon `index` in hand now or within HELD_GRACE_MS (a hit and the
        /// state that says the hand changed may arrive in either order, and late).
        /// </summary>
        public override bool HeldRecently(int index) => index == Current || TicksMsec() - HeldAt(index) <= HELD_GRACE_MS;

        /// <summary>reset_for_round(pos, yaw): the bot's, then its net state anew (the HP as its round starts).</summary>
        public override void ResetForRound(Vector3 pos, double yaw)
        {
            if (netHeal)
                Drawn?.PlayHeal(false);         // UNITY ONLY: a heal the round's end cut short (Godot's hero heals on till its next one)
            base.ResetForRound(pos, yaw);
            BePuppet();                         // (reset_for_round: collision_layer = LAYER_PUPPET; a fall was a step of its own)
            motion.OnFloor = false;
            down = 0;
            netPos = GodotSpace.ToGodot(pos);
            netYaw = yaw;
            netPitch = 0.0;
            netTurn = 0.0;
            shotAt = -99.0;
            netHeal = netReload = netThrow = false;
            HpLeft = HpValue;
            hpReported = HpValue;
            HpCap = -1.0;
            for (int i = 0; i < heldMs.Length; i++)
                heldMs[i] = NotHeld;
            smooth.Clear();
            ShowAhead(false);
        }

        /// <summary>
        /// apply_state(s, sent_ms): a state from the other phone (RemotePack's layout); `sentMs` is its clock when it sent
        /// it (-1: an older build). A state with a place or an aim that is not finite, or a place past 500 m, is dropped.
        /// </summary>
        public void ApplyState(float[] s, long sentMs = -1)
        {
            if (!motion.Alive || s == null || s.Length < STATE_SIZE)
                return;                         // (the arena takes only states of STATE_SIZE)
            var pos = new GVec3(s[RemotePack.X], s[RemotePack.Y], s[RemotePack.Z]);
            if (!(float.IsFinite(pos.x) && float.IsFinite(pos.y) && float.IsFinite(pos.z)) || pos.Length() > 500.0
                || !float.IsFinite(s[RemotePack.YAW]) || !float.IsFinite(s[RemotePack.PITCH]))
                return;
            long flags = RemotePack.Int(s[RemotePack.FLAGS]);
            long now = TicksMsec();
            smooth.Push(pos, s[RemotePack.YAW], GMath.Clampf(s[RemotePack.PITCH], -1.5, 1.5), sentMs, now,
                RemotePack.FacingFrom(flags));
            int st = (int)GMath.Clampi(RemotePack.Int(s[RemotePack.STANCE]), 0, 2);
            if (st != (int)motion.Stance)
                FighterMotion.SetStance(ref motion, (MotionStance)st, world, true, true);
            motion.Sprinting = (flags & RemotePack.SPRINT) != 0;
            motion.Ads = (flags & RemotePack.ADS) != 0;
            bool onFloor = (flags & RemotePack.ON_FLOOR) != 0;
            if (onFloor && !netFloor)
                PlayAt("land", ArenaPoint(pos), -9.0);          // back on its feet after a jump or a drop
            else if (netFloor && !onFloor && pos.y > netY + 0.02)
            {
                Drawn?.OnJump();                                // off the floor going up: the take-off, not the fall
                ModelJumped?.Invoke();
            }
            netFloor = onFloor;
            netY = pos.y;
            bool heal = (flags & RemotePack.HEALING) != 0 || (flags & RemotePack.REVIVING) != 0;     // (a revive plays the healing motion)
            if (heal != netHeal)
            {
                netHeal = heal;
                Drawn?.PlayHeal(heal);
                ModelHealing?.Invoke(heal);
            }
            int wi = (int)GMath.Clampi(RemotePack.Int(s[RemotePack.WEAPON]), 0, WeaponCount - 1);
            heldMs[wi] = now;
            bool drew = wi != Current;
            if (drew)
                SwitchWeapon(wi);
            // UNITY ONLY: its reload and its throw, as they begin (as the online match shows them)
            bool reload = (flags & RELOADING) != 0, thrown = (flags & THROWING) != 0;
            if (reload && (drew || !netReload))
                Drawn?.PlayReload((float)Weapon().Def.Reload);
            if (thrown && !netThrow)
                PlayThrow();
            netReload = reload;
            netThrow = thrown;
            if ((flags & RemotePack.KNOCKED) != 0)
            {
                // Knocked on its phone: the number is its knock HP (shown once the referee's word knocked it here too);
                // its HP is 0 meanwhile.
                if (motion.Knocked)
                    knockHp = GMath.Clampf(s[RemotePack.HP], 0.0, FighterRules.KNOCK_HP);
                return;
            }
            double reported = GMath.Clampf(s[RemotePack.HP], 0.0, HpMax);
            if (HpCap >= 0.0)
            {
                if (reported <= HpCap + 0.5)
                    HpCap = -1.0;               // its phone took the word on its HP
                else
                    reported = HpCap;           // (no healing back what it lost while away)
            }
            SetHpFromNet(reported);
            double hp = HpValue;
            if (hp > hpReported)
                HpLeft = GMath.Minf(HpLeft + hp - hpReported, HpMax);      // it healed
            hpReported = hp;
            if (hp < HpLeft || Now() - hitSentAt > RESYNC_S)
                HpLeft = hp;
        }

        void FixedUpdate()
        {
            NetTick(FighterMotion.Dt);
        }

        /// <summary>
        /// One physics tick (remote_fighter.gd _physics_process): away, it stands still; else it is drawn where the smoother
        /// puts it (a quick blend takes the edge off a correction; more than 4 m behind, a jump), turned to its aim, its
        /// body where its phone draws it (the aim for SHOT_FACE_S after a shot of its own), its weapon's timers run, and its
        /// character walks, crouches, lies and aims as it does there. Its body among the others' (BodyRoster) stands there,
        /// and where its phone has it now (_ahead: ahead_motion()): the fighters run here keep out of both.
        /// </summary>
        public void NetTick(double delta)
        {
            BodiesFrame();                      // (the physics tick, as the bot's)
            if (!motion.Alive)
            {
                Fall();
                return;
            }
            if (Away)
            {
                motion.Velocity = GVec3.ZERO;   // frozen where it was (its phone sends nothing)
                ShowAhead(false);
                Locomotion = Vector2.zero;
                StandModel(netFloor, delta);    // model.update_locomotion(Vector2.ZERO, stance, _net_floor, delta)
                // TODO(squad): knocked and away, decided here, it bleeds out here as a fighter run here does (knock_hp down
                // by KNOCK_HP / BLEED_S a second, then knock_finished, "bleed"): the team matches only.
                return;
            }
            if (netPos == GVec3.INF)
            {
                netPos = motion.Position;
                netYaw = motion.AimYaw;
            }
            long now = TicksMsec();
            if (smooth.Sample(now, out NetPose at))
            {
                netPos = at.CarriedOn ? NetPuppet.StopAtWalls(motion, at.From, at.Pos, world) : at.Pos;
                netYaw = at.Yaw;
                netPitch = at.Pitch;
                netTurn = at.Turn;
            }
            GVec3 prev = motion.Position;
            if (motion.Position.DistanceTo(netPos) > 4.0)
            {
                motion.Position = netPos;       // too far behind (a hitch): jump (no run, no step sound)
                prev = motion.Position;
            }
            else
            {
                // Already smooth (NetSmoother): a quick blend only takes the edge off a correction.
                motion.Position = motion.Position.Lerp(netPos, (float)(1.0 - Math.Exp(-30.0 * delta)));
            }
            motion.Velocity = (motion.Position - prev) / (float)GMath.Maxf(delta, 0.0001);
            ShowAhead(smooth.Ahead(now, TripNow(), out ahead));
            motion.AimYaw = GMath.LerpAngle(motion.AimYaw, netYaw, 1.0 - Math.Exp(-30.0 * delta));
            AimPitch = GMath.Lerp(AimPitch, netPitch, 1.0 - Math.Exp(-30.0 * delta));
            // Its body faces where its phone draws it: where it runs, or still while its camera goes round (a shot of its
            // own: the aim, for a moment; lying it turns over slowly, as its phone has it).
            double turn = Now() - shotAt < SHOT_FACE_S && motion.Stance != MotionStance.Prone ? 0.0 : netTurn;
            motion.BodyTurn = GMath.Wrapf(GMath.LerpAngle(motion.BodyTurn, turn, 1.0 - Math.Exp(-30.0 * delta)), -Math.PI, Math.PI);
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            ShowBodyNow();                      // rotation.y = aim_yaw, model.rotation.y = body_turn
            motion.ProneYaw = GMath.Wrapf(DrawnYaw(), -Math.PI, Math.PI);      // (lying, its pads lie the way it is drawn)
            LeanOnFloor(delta);
            world.Bodies.PosePads(motion);
            world.Bodies.Publish(motion);
            PlaceHitZones(motion.BodyTurn);
            Weapon().Tick(delta);               // (its phone plays the reload's sounds: no pump here)
            // local_v = Basis(UP, drawn_yaw()).inverse() * velocity: the walk in the drawn body's frame
            GVec2 v = CharacterGait.LocalVelocity(motion.Velocity, DrawnYaw());
            Locomotion = new Vector2(v.x, v.y);
            DriveModel(v, netFloor, delta);     // model.sprint, model.aiming, update_locomotion, then _set_model_aim()
            // Its steps as loud as a bot's (a run carries, a walk or a crouch only close by) and its footprints on the
            // minimap: the other phone sends no steps, they follow its movement here (_footsteps: FighterBase.Steps.cs).
            Footsteps(delta, netFloor);
        }

        /// <summary>
        /// UNITY ONLY: eliminated in the air it falls to the floor, as every fighter run here (fighter.gd's physics tick of a
        /// dead body); the Godot game leaves it hanging there until the next round. One that stood lies where it was drawn.
        /// </summary>
        void Fall()
        {
            // (from the tick after: in the one it died in, the others still meet it, and it them: BodyRoster.OnBodyLayer)
            if (down++ == 0 || motion.OnFloor)
                return;
            FighterMotionState next = FighterMotion.Step(motion, world);
            if (down == 2 && next.OnFloor && next.Position.DistanceTo(motion.Position) < 0.02f)
            {
                motion.OnFloor = true;
                return;
            }
            motion = next;
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
        }

        /// <summary>
        /// ahead_motion(): where its phone has it now, to be carried on from (the fighters run here keep out of it there
        /// too: FighterBodies.KeepApart): its newest state's feet, its movement (m/s, flat), for how long (s); still, no
        /// movement (the newest state's age tells how soon a step of it would show); false while away or before its first
        /// state.
        /// </summary>
        public bool AheadMotion(out NetAhead motionAhead)
        {
            motionAhead = ahead;
            return hasAhead;
        }

        // _ahead as `on` says, for the others' bodies too (BodyRoster: what they read of ahead_motion())
        void ShowAhead(bool on)
        {
            hasAhead = on;
            if (on)
            {
                world.Bodies.SetAhead(motion.BodyId, ahead.Pos, ahead.Vel, ahead.Age);
                return;
            }
            ahead = default;
            world.Bodies.ClearAhead(motion.BodyId);
        }

        // _trip_ms()
        double TripNow() => TripMs >= 0.0 ? TripMs : AheadTrip != null ? AheadTrip() * 1000.0 : 0.0;

        /// <summary>
        /// _lean_on_floor(delta): lying on a slope it leans with it as its phone has it (FighterBodies.UpdateLean, a fighter
        /// run here): its pads lie on the floor, not in it nor above it (the fighters run here keep clear of them). Its
        /// phone sends no lean: the floor's normal comes from a short ray down at its feet (on the floor as its state
        /// says), and it takes the lean wherever its states put it (no room check: it is put where they say).
        /// </summary>
        void LeanOnFloor(double delta)
        {
            GVec3 n = GVec3.UP;
            if (netFloor && Trace(transform.position + transform.up * 0.4f, -transform.up, 0.8f, 1 << Layers.World, out RaycastHit hit))
            {
                Transform arena = transform.parent;
                GVec3 up = GodotSpace.ToGodot(arena != null ? arena.InverseTransformDirection(hit.normal) : hit.normal);
                if (up.y > 0.1f)
                    n = up;
            }
            motion.FloorN = motion.FloorN.Lerp(n, (float)(1.0 - Math.Exp(-12.0 * delta))).Normalized();
            if (motion.Stance == MotionStance.Prone)
                motion.ProneTilt = motion.ProneTilt.MoveToward(FighterBodies.TiltFor(motion.ProneYaw, motion.FloorN), (float)(2.0 * delta));
        }

        /// <summary>
        /// take_damage: hits from this phone's player (DUO / SQUAD: from any fighter running here, never a teammate) are
        /// sent to the other phone (HitSent); its HP comes back in its state. What it shows (and returns) is what it will
        /// really take there, never more than HpLeft. Away and decided here, it is a fighter's own damage.
        /// </summary>
        public override double TakeDamage(double amount, string zone, FighterBase attacker, Vector3 fromPos, string cause = "")
        {
            if (Away && DecidedHere)
            {
                double dmg0 = base.TakeDamage(amount, zone, attacker, fromPos, cause);
                HpLeft = HpValue;
                hpReported = HpValue;
                return dmg0;
            }
            if (!motion.Alive || RoundOver || attacker == null || attacker == this
                || !((attacker is IFighterView view && view.IsPlayer) || attacker.NetLocal) || AllyOf(attacker, this))
                return 0.0;
            LastHitCause = cause ?? "";
            double dmg = GMath.Clampf(HitPoints(amount, zone), 0.0, motion.Knocked ? knockHp : HpLeft);
            if (!motion.Knocked)
                HpLeft -= dmg;
            hitSentAt = Now();
            HitSent?.Invoke(this, attacker, amount, zone, fromPos);
            damaged?.Invoke((float)dmg, fromPos, zone == "head", attacker as IFighterView);
            if (dmg > 0.0)
                PlayHit();                      // model.play_hit()
            return dmg;
        }

        /// <summary>
        /// remote_shot(origin, dir): its shot as the other phone fired it (Godot space, the arena's): muzzle flash, sound,
        /// one tracer, the bullet's impact and its whiz past this phone's player (no damage here). A shot of its own turns
        /// its body to the aim at once (SHOT_FACE_S).
        /// </summary>
        public void RemoteShot(GVec3 origin, GVec3 dir)
        {
            if (!motion.Alive || dir.Length() < 0.5)
                return;
            dir = dir.Normalized();
            WeaponDef d = Weapon().Def;
            shotAt = Now();
            if (motion.Stance == MotionStance.Prone)
            {
                // lying, its phone shoots only with the body within PRONE_FIRE_CONE of the aim: the chest and the gun
                // turned to it
                AimModelForShot();
            }
            else if (Math.Abs(motion.BodyTurn) > 0.01)
            {
                motion.BodyTurn = 0.0;          // (its phone turned it to the crosshair for the shot; lying, it turns over slowly)
                ShowBodyNow();
                PlaceHitZones(0.0);
                AimModelForShot();
            }
            Vector3 muzzle = MuzzlePosition();
            bool punch = Weapons.IsMelee(d);
            if (punch)
                Drawn?.OnPunch();               // UNITY ONLY: the jab the bot's punch shows (Godot: on_fire(), no jab)
            else
                Drawn?.OnFire();
            ModelFired?.Invoke();
            if (punch)
                return;
            Vector3 from = ArenaPoint(origin);
            Vector3 along = ArenaDir(dir);
            float reach = (float)(d.Range * 1.6);
            Physics.SyncTransforms();           // (as PerformShot: the fighters moved since the last physics step)
            bool met = Trace(from, along, reach, Layers.HitscanMask, out RaycastHit res);
            Vector3 endPos = met ? res.point : from + along * reach;
            Effects.Tracer(this, muzzle, endPos);
            FighterBase hitFighter = null;
            if (met)
            {
                if (res.collider.isTrigger)
                {
                    hitFighter = HitZone.OwnerOf(res.collider);       // (an Area3D: a hit zone's fighter, else nothing)
                }
                else
                {
                    Effects.Impact(this, endPos, res.normal);
                    Effects.ImpactSound(this, endPos, res.collider);
                }
            }
            // (as a bot's shots: the ones that pass this phone's player close by whiz)
            NetNearMiss(from, along, hitFighter);
            Effects.MuzzleFlash(this, muzzle, AimForward(), d.Pellets > 1);
            PlayAt(d.Sound, muzzle, 2.0, d.Pitch * rng.RandfRange(0.95, 1.05), 120.0);
            NetGunshot();
        }

        /// <summary>
        /// UNITY ONLY: the toss of the wall its player put up (Player.QuickWall's; the session's "wall" event: a state tells of
        /// a grenade's alone, THROWING).
        /// </summary>
        public void ShowToss()
        {
            if (motion.Alive)
                PlayThrow();
        }

        // Time.get_ticks_msec(): the fighters' clock (FighterBase.Clock, which tests hold) in whole ms.
        static long TicksMsec() => (long)(Clock() * 1000.0);

        long HeldAt(int index) => index >= 0 && index < heldMs.Length ? heldMs[index] : NotHeld;

        // fighter.gd ally_of(other): on the same team (team modes only; never itself). TODO(squad): FighterBase's own once
        // the team modes keep the teams there.
        static bool AllyOf(FighterBase f, FighterBase other) =>
            f is IFighterView a && other is IFighterView b && other != f && a.Team >= 0 && b.Team == a.Team;

        // A place in the arena's own Godot space (a state's, a shot's) in Unity's world space.
        Vector3 ArenaPoint(GVec3 p)
        {
            Vector3 local = GodotSpace.ToUnity(p);
            return transform.parent != null ? transform.parent.TransformPoint(local) : local;
        }

        Vector3 ArenaDir(GVec3 d)
        {
            Vector3 local = GodotSpace.ToUnity(d);
            return transform.parent != null ? transform.parent.TransformDirection(local) : local;
        }
    }
}
