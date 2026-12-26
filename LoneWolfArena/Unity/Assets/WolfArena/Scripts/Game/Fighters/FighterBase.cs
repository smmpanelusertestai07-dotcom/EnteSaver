// Combat lane: scripts/fighter.gd's combat half on main (041233d; the file's last commit 65f9cbc): the kit
// (set_loadout, switch_weapon, next_weapon, await_pick, start_reload), the HP and the items' counts (SecureNums),
// take_damage, hit_points, die and reset_for_round's combat part, the hit zones (_build_hitboxes / _update_hitboxes,
// owner_of, head_position, chest_position), trace(), current_spread(), perform_shot() with its tally (land,
// _after_shot), the punch (_melee) and the medkit's heal (start_heal, cancel_heal, _update_heal, heal_progress). The
// numbers are Core.Rules/Combat's (Weapons, WeaponState, FighterRules); the hit zones stand where StandInSkeleton puts
// them until the hero lane's character model gives its bones. The team modes' parts (knock, revive, allies) come with
// the teams; the near-miss whiz and the bots' own shots with the bot's brain. Combat STEP 2: the items (shield_spot,
// deploy_shield, throw_grenade, grenade_launch, _release_grenade: Grenade.cs), the "fighters" group, can_see(), the
// bones the aim assist reads (model.bone_position, head_up) and the model's cues (play_hit, play_throw: events until
// the hero lane's character model plays them). The integration (unity/integrate): the fight plays its actions on the
// chars lane's CharacterModel (Model) where fighter.gd calls character_model.gd: set_loadout, await_pick, the swap,
// the reload, the heal, the shot's kick, the punch, the hit, the throw, the death and reset_for_round's revive; every
// fighter tells the HUD what hud.gd reads of it (IHudFighterView: hp_max, healing, heal_left, head_position,
// chest_position, aim_yaw, velocity). Lane sp-zones: with a character model the hit zones stand on its bones from its
// first pose on, every frame (fighter.gd _process: _update_hitboxes; PlaceZonesOnBones, the rule HitZone.OnModel's),
// and the muzzle, the head's up and the bones are the model's; the stand-in skeleton stays for a fighter without a
// posed model.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Shop;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    /// <summary>fighter.gd stats: the match's numbers (they carry over the rounds).</summary>
    public sealed class FighterStats
    {
        public int Shots, Hits, Headshots, Kills;
        public double Damage, Taken, Healed;
    }

    /// <summary>
    /// fighter.gd new_tally(): one shot's (or punch's) damage so far: what its pellets took from the fighter they hit,
    /// the body part (arms and legs too) and the head part apart, where each part last landed, and whether it killed.
    /// </summary>
    public struct ShotTally
    {
        public FighterBase Target;
        public double Body, Head;
        public Vector3 BodyPos, HeadPos;
        public bool Killed;
    }

    /// <summary>
    /// fighter.gd: what the player and the bots share. The movement state (`motion`, FighterMotion's) and the boxes it
    /// moves through (`world`) are the subclasses' to step; this keeps the fight: the kit of three weapons (the round's
    /// gun, the fists, the sidearm), the HP, the items, the hit zones and the shots. Places are Unity space; the shots'
    /// spread is drawn in Godot space (Weapons.SpreadDir) from the fighter's own generator, as Godot's.
    /// </summary>
    public abstract partial class FighterBase : MonoBehaviour, IHudFighterView
    {
        protected FighterMotionState motion;
        Vector2 tiltDrawn;              // fighter.gd _tilt_drawn: a lying body's drawn lean (x about its x, y about its z)
        protected MotionWorld world;

        /// <summary>aim_pitch: Godot radians, up positive (a GDScript float: a double).</summary>
        public double AimPitch;

        /// <summary>fighter.gd hold_fire: the prep: may move, may not shoot or use items.</summary>
        public bool HoldFire { get; set; }

        /// <summary>fighter.gd endless_hp: practice: hits land and show their damage, HP never drops.</summary>
        public bool EndlessHp { get; set; }

        /// <summary>fighter.gd invulnerable, the tests' switch: take_damage takes nothing (so a hit on it counts as none).
        /// Godot honours it only off an exported game (not OS.has_feature("template")); here only in the Editor
        /// (Application.isEditor): a player build never.</summary>
        public bool Invulnerable { get; set; }

        /// <summary>round_over: the result is decided: no more shots or damage.</summary>
        public bool RoundOver;

        /// <summary>quiet_death: no ELIMINATED burst (an online restore of who is already out).</summary>
        public bool QuietDeath;

        /// <summary>hp_max (the room's HP rule).</summary>
        public double HpMax = FighterRules.MAX_HP;

        /// <summary>last_hit_cause: the last damage's cause when not a gun ("frag", "zone", "fall" ...).</summary>
        public string LastHitCause = "";

        public double LastShotTime = -99.0;
        public double LastDamageTime = -99.0;
        /// <summary>last_attacked_time: the last damage from the enemy (not the zone or a fall).</summary>
        public double LastAttackedTime = -99.0;
        /// <summary>last_attacker: the last enemy whose damage landed.</summary>
        public FighterBase LastAttacker;

        public readonly FighterStats Stats = new FighterStats();

        /// <summary>
        /// round_taken: the HP each attacker took from this fighter this round (the ELIMINATED BY card's damage).
        /// </summary>
        public readonly Dictionary<FighterBase, double> RoundTaken = new Dictionary<FighterBase, double>();

        /// <summary>
        /// focus_dir, focus_pellets, focus_spread: the next shot's first pellets go along focus_dir (Godot space) with the
        /// spread x focus_spread (the drag headshot); perform_shot clears them.
        /// </summary>
        public GVec3 FocusDir;
        public int FocusPellets;
        public double FocusSpread = 1.0;

        /// <summary>heal_left: s of the heal still to go.</summary>
        public double HealLeft;

        /// <summary>
        /// _now(): Time.get_ticks_msec() / 1000 (the shots' and the damage's times). Tests may set it.
        /// </summary>
        public static Func<double> Clock = () => Time.realtimeSinceStartupAsDouble;

        /// <summary>died(victim, killer, headshot).</summary>
        public event Action<FighterBase, FighterBase, bool> Died;

        /// <summary>fired(w): a shot or a punch went off.</summary>
        public event Action<WeaponState> Fired;

        /// <summary>weapon_switched.</summary>
        public event Action WeaponSwitched;

        /// <summary>arena.on_gunshot(self): a gun went off (the minimap's and the bots' ears).</summary>
        public event Action<FighterBase> Gunshot;

        /// <summary>
        /// model.play_hit(): a hit landed on the fighter and it is still up (the character model's flinch, hit_react; its
        /// own FLINCH_GAP between two). The hero lane's model plays it; until then the stand-in capsule shows nothing.
        /// </summary>
        public event Action HitReacted;

        /// <summary>model.play_throw(): the toss of a grenade or a wall (the character model's throw clip).</summary>
        public event Action ThrowPlayed;

        /// <summary>How many times play_hit() was called (tests).</summary>
        public int HitReacts { get; private set; }

        /// <summary>hit_landed(target, amount, headshot, pos, killed) (the player's event, IPlayerControls).</summary>
        protected Action<IFighterView, float, bool, Vector3, bool> hitLanded;

        /// <summary>damaged(amount, from_pos, headshot, attacker) (the player's event, IPlayerControls).</summary>
        protected Action<float, Vector3, bool, IFighterView> damaged;

        /// <summary>The fighter's own generator (fighter.gd rng: randomized): the spread, the recoil, the sounds' pitch.</summary>
        protected readonly Pcg32 rng = new Pcg32();

        /// <summary>stance_lock while _think runs in a tick (the tick's decrement comes first in Godot); -1 outside.</summary>
        protected double thinkLock = -1.0;

        static readonly List<FighterBase> group = new List<FighterBase>();
        /// What stops a bullet on its way from the gun to the point under the crosshair.
        static readonly int CoverMask = FighterRules.COVER_RAY_MEETS_FIGHTERS ? Layers.HitscanMask : Layers.CamMask;

        readonly List<WeaponState> weapons = new List<WeaponState>(3);
        int current;
        bool throwing;                  // _throwing: a grenade on its way out of the hand (THROW_RELEASE)
        double throwLeft;               // s to the release (fighter.gd's timer)
        bool throwAimed;                // _throw_target != INF: the throw lands at throwTarget (the bots')
        Vector3 throwTarget;
        readonly SecureNum hp = new SecureNum(CombatGuard.Current, FighterRules.MAX_HP);
        readonly SecureNum medkits = new SecureNum(CombatGuard.Current, FighterRules.START_MEDKITS);
        readonly SecureNum shields = new SecureNum(CombatGuard.Current, FighterRules.START_SHIELDS);
        readonly SecureNum grenades = new SecureNum(CombatGuard.Current, FighterRules.START_GRENADES);
        double healT;
        bool healUsed;
        Sound3D healSound;              // _heal_sound: the heal's loop (the app's Audio's player; it never ends by itself)
        Sound3D reloadSound;            // the gun's own reload: it goes with the fighter and stops when the reload is given up (Unity only)
        bool reloadCut;                 // (rounds left: its bolt is not heard)
        Arena arena;                    // the arena the fighter is in (Godot's `arena`: its player hears the near misses)
        Transform zoneRoot;
        readonly HitZone[] zones = new HitZone[FighterRules.HITBOX_DEFS.Count];
        readonly Collider[] zoneColliders = new Collider[FighterRules.HITBOX_DEFS.Count];
        MotionStance zonesStance = (MotionStance)(-1);
        // [sp-zones] the zones on the character model's bones: the model they were built on (null: the stand-in
        // skeleton), each capsule's height sized on its bones then (_build_hitboxes), and whether they stand on the
        // model's posed bones now (from its first pose on)
        CharacterModel zonesModel;
        readonly float[] builtHeights = new float[FighterRules.HITBOX_DEFS.Count];
        bool zonesOnBones;
        static RaycastHit[] rayHits = new RaycastHit[32];      // trace()'s hits: grown when a ray fills it (Trace)

        // ------------------------------------------------------------------ the kit

        static bool unmaskedReported;   // a built game's fighter without the Guard: said once (CombatGuard)

        /// <summary>The kit and the hit zones of a new fighter: the default pick's kit (set_loadout), its zones built.</summary>
        protected void InitCombat()
        {
            if (!CombatGuard.Masked && !Application.isEditor && !unmaskedReported)
            {
                unmaskedReported = true;
                Debug.LogError("WolfArena: a fighter made without the Guard (no IGuardLink registered: the App's data step "
                    + "registers it before any match)");
            }
            BuildHitZones();
            SetLoadout(Weapons.DEFAULT_PICK);
            if (!group.Contains(this))
                group.Add(this);            // (the Editor outside play mode sends no OnEnable)
        }

        /// <summary>
        /// fighter.gd's `model` (character_model.gd): the character model that draws the fighter (Player.Model,
        /// Bot.Model), or null while a capsule stands in for it (no character GLB). The fight plays its actions on it
        /// where fighter.gd calls the model.
        /// </summary>
        public virtual CharacterModel Model => null;

        // `if model:`: the model, null when there is none or Unity destroyed it (so `?.` is safe on it)
        CharacterModel Drawn
        {
            get
            {
                CharacterModel m = Model;
                return m != null ? m : null;
            }
        }

        /// <summary>weapon(): the weapon in hand.</summary>
        public WeaponState Weapon() => weapons[current];

        /// <summary>gun(): the round's gun (slot GUN).</summary>
        public WeaponState Gun() => weapons[Weapons.GUN];

        /// <summary>The kit's weapon `index` (GUN, FISTS, SIDE).</summary>
        public WeaponState WeaponAt(int index) => weapons[index];

        public int WeaponCount => weapons.Count;

        /// <summary>
        /// get_tree().get_nodes_in_group("fighters"): the fighters in play (player.gd and bot.gd _ready add themselves),
        /// in the order they came in (arena.gd's fighters: the player, then the bot); one destroyed or disabled leaves it.
        /// The grenade's blast and the aim assist go through them.
        /// </summary>
        public static IReadOnlyList<FighterBase> InPlay
        {
            get
            {
                for (int i = group.Count - 1; i >= 0; i--)
                    if (group[i] == null)
                        group.RemoveAt(i);
                return group;
            }
        }

        /// <summary>alive.</summary>
        public bool IsAlive => motion.Alive;

        protected virtual void OnEnable()
        {
            if (!group.Contains(this))
                group.Add(this);
            if (world != null && motion.BodiesOn && motion.BodyId == 0)
                JoinBodies();           // (back in the tree: a body again)
        }

        protected virtual void OnDisable()
        {
            group.Remove(this);
            StopHealSound();            // (Godot's loop goes with the scene that frees the fighter)
            StopReloadSound();
            if (world != null && motion.BodyId != 0)
            {
                world.Bodies.Remove(motion.BodyId);   // (out of the tree: fighter.gd _other_bodies is_inside_tree())
                motion.BodyId = 0;
            }
        }

        /// <summary>
        /// fighter.gd setup_fighter's body (collision_layer LAYER_BODY, bodies_on): this fighter takes a body among the
        /// world's (BodyRoster) and keeps its rules (FighterBodies): it never stays inside another fighter, the map or a
        /// wall, and a stance change needs room. The player and the bots run here; the other phone's fighters do not.
        /// </summary>
        protected void JoinBodies()
        {
            motion.BodyId = world.Bodies.Add();
            motion.BodiesOn = true;
            world.Bodies.Publish(motion);
        }

        /// <summary>The body's state as the others meet it, after a change outside a tick (a placement, a death).</summary>
        protected void PublishBody()
        {
            if (world == null)
                return;
            BodiesFrame();              // (a death off the fighters' layer at the end of this physics tick)
            world.Bodies.Publish(motion);
        }

        /// <summary>
        /// The physics tick now, for the bodies (BodyRoster.PhysicsFrame: Godot's Engine.get_physics_frames()): Unity's
        /// fixed steps since the start (FixedUpdate is the physics tick, 60 a second). The fighters tell it first thing in
        /// their tick, and a death before it takes the body off.
        /// </summary>
        protected void BodiesFrame()
        {
            if (world != null)
                world.Bodies.PhysicsFrame((long)Math.Round(Time.fixedTimeAsDouble / Time.fixedDeltaTime));
        }

        /// <summary>fighter.gd prone_faces_aim(): lying, a shot goes only once the lying body is within PRONE_FIRE_CONE of the aim.</summary>
        public bool ProneFacesAim() => FighterBodies.ProneFacesAim(motion);

        /// <summary>
        /// fighter.gd prone_twist(): lying, how far the chest and the gun turn off the drawn lying body (body_turn off the
        /// aim) toward the aim: all the way within PRONE_FIRE_CONE, as far as that beyond it; none on its feet.
        /// </summary>
        public double ProneTwist() => motion.Stance == MotionStance.Prone && motion.Alive
            ? GMath.Clampf(-motion.BodyTurn, -FighterBodies.PRONE_FIRE_CONE, FighterBodies.PRONE_FIRE_CONE) : 0.0;

        /// <summary>fighter.gd stance_refused(stance): a jump from a crouch or prone found no room to stand up (the HUD: NO ROOM).</summary>
        public event Action<int> StanceRefused;

        /// <summary>The tick's stance_refused.emit(Stance.STAND): FighterMotion.Step found no room for the jump's stand-up.</summary>
        protected void TellStanceRefused()
        {
            if (motion.StanceRefused)
                StanceRefused?.Invoke((int)MotionStance.Stand);
        }

        /// <summary>
        /// fighter.gd set_stance's move for room (global_position = to) outside the fighter's own tick (a button, a knock,
        /// a revive, the brain): the node goes with the body at once, and _nudged(by) (the player's drawn tick follows).
        /// </summary>
        protected void FollowNudge()
        {
            GVec3 by = motion.Nudged;
            if (by.x == 0f && by.y == 0f && by.z == 0f)
                return;
            motion.Nudged = default;
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            Nudged(GodotSpace.ToUnity(by));
        }

        /// <summary>fighter.gd _nudged(_by): a stance change moved the body by `by` for room (Unity space; Player: its tick's start goes with it).</summary>
        protected virtual void Nudged(Vector3 by)
        {
        }

        /// <summary>
        /// fighter.gd _draw_offsets(delta), each frame: the offset a nudge for room left (FighterMotionState.EaseOff) eases
        /// out (FighterBodies.DrawOffsets), and the drawn lean of a body lying on a slope follows its lean (8/s).
        /// </summary>
        protected void DrawOffsets(float delta)
        {
            FighterBodies.DrawOffsets(ref motion, delta);
            var want = motion.Stance == MotionStance.Prone ? new Vector2(motion.ProneTilt.x, motion.ProneTilt.z) : Vector2.zero;
            if (want.x != tiltDrawn.x || want.y != tiltDrawn.y)
                tiltDrawn = Vector2.Distance(tiltDrawn, want) > 0.001f
                    ? Vector2.LerpUnclamped(tiltDrawn, want, (float)(1.0 - Math.Exp(-8.0 * delta))) : want;
        }

        /// <summary>
        /// The drawn body's turn: model.rotation = Vector3(_tilt_drawn.x, body_turn, _tilt_drawn.y) (Godot's YXZ: the
        /// turn, then the lean) in Unity's space, whose mirrored z turns the yaw and the pitch the other way.
        /// </summary>
        protected Quaternion DrawnBodyRotation(double turn) =>
            Quaternion.Euler(-tiltDrawn.x * Mathf.Rad2Deg, GodotSpace.YawToUnityDeg((float)turn), tiltDrawn.y * Mathf.Rad2Deg);

        /// <summary>reset_for_round: _tilt_drawn = Vector2.ZERO (the drawn body upright again).</summary>
        protected void ResetDrawnTilt() => tiltDrawn = Vector2.zero;

        /// <summary>current: the kit's index in hand.</summary>
        public int Current => current;

        /// <summary>awaiting_pick: a pick round before its pick: the fists only.</summary>
        public bool AwaitingPick { get; private set; }

        /// <summary>weapons[index].def's id, "" when there is none.</summary>
        public string WeaponId(int index) => index >= 0 && index < weapons.Count ? weapons[index].Id : "";

        /// <summary>
        /// set_loadout(weapon_id): the kit, the same in every mode: the round's gun at GUN, the fists at FISTS and the
        /// sidearm at SIDE, all full, the gun in hand (an id DEFS does not have: the default pick). It ends await_pick.
        /// </summary>
        public void SetLoadout(string weaponId)
        {
            if (weaponId == null || !Weapons.DEFS.ContainsKey(weaponId))
                weaponId = Weapons.DEFAULT_PICK;
            AwaitingPick = false;
            StopReloadSound();              // (the training ground's CHANGE GUN during a reload: it goes with the old gun)
            weapons.Clear();
            weapons.Add(new WeaponState(weaponId));
            weapons.Add(new WeaponState("fists"));
            weapons.Add(new WeaponState(Weapons.SIDEARM));
            current = Weapons.GUN;
            Drawn?.SetLoadout(weapons[Weapons.GUN].Def.Model);     // model.back_model and model.equip_weapon(the gun's model)
            OnWeaponSwitched();
        }

        /// <summary>await_pick(): the fists in hand until the pick (set_loadout) lands.</summary>
        public void AwaitPick()
        {
            if (weapons.Count > Weapons.FISTS)
            {
                GiveUpReload();
                current = Weapons.FISTS;
            }
            AwaitingPick = true;
            Drawn?.EmptyHands();            // model.empty_hands(): no gun held, none on the back
            OnWeaponSwitched();
        }

        /// <summary>
        /// next_weapon(): the weapon SWITCH draws next (NextOf; the Godot game's went on to the fists: Tools/ported_from/own_look.txt).
        /// </summary>
        public int NextWeapon() => NextOf(current, Loaded(Weapons.GUN), Loaded(Weapons.SIDE));

        // can be drawn now and has a round left, in it or for it
        bool Loaded(int index) => CanDraw(index) && weapons[index].Ammo + weapons[index].Reserve > 0;

        /// <summary>
        /// SWITCH's rule: the two guns change places, so twice is back again. A gun with no round left is passed by, and the fists
        /// come when neither has one (before a round's gun is picked, too); else they have their own card. `gun`, `side`: whether that
        /// one may be drawn and has a round left.
        /// </summary>
        public static int NextOf(int current, bool gun, bool side)
        {
            if (current == Weapons.GUN && side)
                return Weapons.SIDE;
            return gun ? Weapons.GUN : side ? Weapons.SIDE : Weapons.FISTS;
        }

        /// <summary>can_draw(index): before the pick only the fists.</summary>
        public bool CanDraw(int index) => index >= 0 && index < weapons.Count && (!AwaitingPick || index == Weapons.FISTS);

        /// <summary>switch_weapon(index): the reload stops, the new weapon waits its equip time.</summary>
        public void SwitchWeapon(int index)
        {
            if (index == current || !CanDraw(index) || !motion.Alive || motion.Knocked)
                return;
            GiveUpReload();
            current = index;
            WeaponState w = Weapon();
            w.Cooldown = GMath.Maxf(w.Cooldown, w.Def.Equip);
            Drawn?.PlaySwap(w.Def.Model, (float)w.Def.Equip);       // model.play_swap(model, equip)
            PlayAt("weapon_draw", IsPlayerSelf ? -6.0 : -10.0);
            OnWeaponSwitched();
        }

        /// <summary>weapon_switched.emit() (the player also updates its sight).</summary>
        protected virtual void OnWeaponSwitched() => WeaponSwitched?.Invoke();

        /// <summary>start_reload(): not while healing, eliminated or knocked.</summary>
        public bool StartReload()
        {
            if (motion.Healing || !motion.Alive || motion.Knocked)
                return false;
            WeaponState w = Weapon();
            if (!w.StartReload())
                return false;
            StartReloadSound(w.Def.ReloadSound);
            Drawn?.PlayReload((float)w.Def.Reload, (float)(w.ReloadTakes / w.Def.Reload));     // model.play_reload(reload)
            reloadCut = w.ReloadTakes < w.Def.Reload;
            return true;
        }

        /// <summary>A reload's sound that is over before its end fades out over this (s).</summary>
        public const double RELOAD_FADE_S = 0.05;

        /// <summary>Whether the reload's sound plays (Unity only).</summary>
        public bool ReloadSoundPlaying => reloadSound.Valid;

        // The gun's own reload, from the first click to the bolt or the pump, as long as the reload takes (as StartHealSound: another
        // IAudio, a test's, only hears it played). Godot plays "reload_mag" or "reload_shell" here and "pump" as a shotgun is done.
        void StartReloadSound(string sound)
        {
            StopReloadSound();
            if (!Services.TryGet<IAudio>(out var audio))
                return;
            double db = IsPlayerSelf ? -4.0 : -8.0;
            if (audio is Audio app)
                reloadSound = app.PlayAt(sound, GodotSpace.ToGodot(transform.position), db);
            else
                audio.PlayAt(sound, GodotSpace.ToGodot(transform.position), db);
        }

        void StopReloadSound()
        {
            if (reloadSound.Valid)
                reloadSound.FadeOut(RELOAD_FADE_S);
            reloadSound = default;
            reloadCut = false;
        }

        /// <summary>The reload is given up (a switch, a med kit, a knock, the pick), and its sound with it.</summary>
        void GiveUpReload()
        {
            Weapon().CancelReload();
            StopReloadSound();
        }

        // ------------------------------------------------------------------ HP and items

        /// <summary>hp: 0..hp_max (a SecureNum, in thousandths).</summary>
        public float Hp => (float)hp.Value();

        /// <summary>hp as the GDScript float it is.</summary>
        public double HpValue => hp.Value();

        public int Medkits => (int)medkits.Value();
        public int Shields => (int)shields.Value();
        public int Grenades => (int)grenades.Value();

        /// <summary>
        /// armor_mult(zone): the share of a hit that gets through the level 2 helmet and vest every fighter wears (at the GUN
        /// COUNTER through what he bought: VestStops, HelmetStops).
        /// </summary>
        public virtual double ArmorMult(string zone) => Weapons.AfterArmor(1.0, zone, VestStops, HelmetStops);

        /// <summary>The share of a hit his vest and his helmet stop: level 2's, but at the GUN COUNTER (Arena.Shop.cs).</summary>
        public double VestStops { get; private set; } = Weapons.VEST_REDUCTION;
        public double HelmetStops { get; private set; } = Weapons.HELMET_REDUCTION;

        public void SetArmor(double vest, double helmet)
        {
            VestStops = vest;
            HelmetStops = helmet;
        }

        /// <summary>Weapons.PenMult for a hit on this fighter: what a gun's bullet goes through is his own armour.</summary>
        double PenMult(WeaponDef d, string zone) => ShopRules.PenMult(d, zone, VestStops, HelmetStops);

        /// <summary>hit_points(amount, zone): whole points through the armour (the zone and falls keep fractions).</summary>
        public double HitPoints(double amount, string zone) => FighterRules.HitPoints(amount, zone, ArmorMult(zone));

        /// <summary>
        /// take_damage(amount, zone, attacker, from_pos, cause): the HP it really took (hit_points, never more than the HP
        /// left; endless_hp: shown, not taken; invulnerable, in the Editor: nothing). At 0 the fighter dies (team modes: it
        /// is knocked; a teammate's damage takes nothing, a knocked fighter's goes to its knock HP: FighterBase.Team.cs).
        /// `fromPos` is Unity space.
        /// </summary>
        public virtual double TakeDamage(double amount, string zone, FighterBase attacker, Vector3 fromPos, string cause = "")
        {
            if (!motion.Alive || RoundOver || (Invulnerable && Application.isEditor))      // (invulnerable: a test switch only)
                return 0.0;
            if (attacker != null && AllyOf(attacker))
                return 0.0;                     // friendly fire is off (a fighter's own frag still hurts it)
            if (motion.Knocked)
                return TakeKnockDamage(amount, zone, attacker, fromPos, cause);
            LastHitCause = cause ?? "";
            bool head = zone == "head";
            double dmg = GMath.Clampf(HitPoints(amount, zone), 0.0, EndlessHp ? double.PositiveInfinity : HpValue);
            if (EndlessHp)
            {
                Stats.Taken += dmg;
                LastDamageTime = Now();
                damaged?.Invoke((float)dmg, fromPos, head, attacker as IFighterView);
                if (attacker != null && dmg > 0.0)
                    PlayHit();
                return dmg;
            }
            hp.SetValue(HpValue - dmg);
            Stats.Taken += dmg;
            LastDamageTime = Now();
            if (attacker != null)
            {
                LastAttackedTime = LastDamageTime;
                if (attacker != this)
                {
                    LastAttacker = attacker;
                    RoundTaken.TryGetValue(attacker, out double before);
                    RoundTaken[attacker] = before + dmg;
                }
            }
            if (motion.Healing && (zone != "zone" || InFlood))
                CancelHeal();                   // (no med kit in the flood)
            damaged?.Invoke((float)dmg, fromPos, head, attacker as IFighterView);
            if (HpValue <= 0.001)
            {
                hp.SetValue(0.0);
                if (Team >= 0)
                    Knock(attacker, head);      // team modes: down first, the referee decides
                else
                    Die(attacker, head);
            }
            else if (attacker != null && dmg > 0.0)
            {
                PlayHit();
            }
            return dmg;
        }

        /// <summary>model.play_hit(): the flinch of a hit taken (the model's hit_react; HitReacted).</summary>
        protected virtual void PlayHit()
        {
            HitReacts++;
            Drawn?.PlayHit();
            HitReacted?.Invoke();
        }

        /// <summary>model.play_throw(): the toss (the model's throw clip; ThrowPlayed).</summary>
        protected virtual void PlayThrow()
        {
            Drawn?.PlayThrow();
            ThrowPlayed?.Invoke();
        }

        /// <summary>hit_landed.emit(target, amount, headshot, pos, killed): a report of this fighter's hit (a frag's too).</summary>
        public void ReportHit(FighterBase target, double amount, bool headshot, Vector3 pos, bool killed) =>
            hitLanded?.Invoke(target as IFighterView, (float)amount, headshot, pos, killed);

        /// <summary>
        /// die(killer, headshot): down for the round: no heal, no sight, no sprint, the fall's velocity only, the hit
        /// zones off, the ELIMINATED burst (Effects.Eliminated), died.
        /// </summary>
        public virtual void Die(FighterBase killer, bool headshot = false)
        {
            NoteDeath(killer);
            if (!motion.Alive)
                return;
            motion.Alive = false;
            motion.Healing = false;
            StopHealSound();
            StopReloadSound();
            motion.Ads = false;
            motion.Sprinting = false;
            motion.Velocity = new GVec3(0f, Math.Min(motion.Velocity.y, 0f), 0f);
            PublishBody();                  // (nothing collides with it any more: off LAYER_BODY)
            SetHitZones(false);
            DieKnock();                     // (knock_hp, the revives: nothing reads knocked in between)
            motion.Knocked = false;
            Drawn?.PlayDeath();             // model.play_death()
            if (!QuietDeath && LastHitCause != "left")
                Effects.Eliminated(this, transform.position);
            Died?.Invoke(this, killer, headshot);
        }

        /// <summary>
        /// reset_for_round's combat part (after the movement's): full HP and items, no heal, the round's gun with a full
        /// magazine (set_loadout of the gun it had), the hit zones on again. The stats carry over.
        /// </summary>
        protected void ResetCombat()
        {
            RoundOver = false;
            ResetTeam();
            LastAttacker = null;
            RoundTaken.Clear();
            InFlood = false;
            throwing = false;
            throwAimed = false;
            CancelHeal();
            StopHealSound();
            StopReloadSound();
            motion.Healing = false;
            hp.SetValue(HpMax);
            medkits.SetValue(FighterRules.START_MEDKITS);
            shields.SetValue(FighterRules.START_SHIELDS);
            grenades.SetValue(FighterRules.START_GRENADES);
            Drawn?.Revive();                // model.revive(): on its feet again (undoes play_death and play_victory)
            SetLoadout(weapons.Count > 0 ? weapons[Weapons.GUN].Id : Weapons.DEFAULT_PICK);
            LastDamageTime = -99.0;
            LastAttackedTime = -99.0;
            SetHitZones(true);
            PlaceHitZones(0.0);
        }

        /// <summary>He stands in the flood outside the zone (Arena.UpdateZone, each tick), on the big map in deep water (BayWade): no
        /// med kit there.</summary>
        public bool InFlood { get; set; }

        /// <summary>
        /// start_heal(): a medkit: HEAL_WINDUP s, then HEAL_RATE HP/s up to HEAL_AMOUNT (the sight drops); the heal's
        /// loop plays where it began (-6 dB) until the heal ends. None in the flood outside the zone (combat.js
        /// useMedkit; Tools/ported_from/flood_ring.txt).
        /// </summary>
        public bool StartHeal()
        {
            if (motion.Healing || Medkits <= 0 || HpValue >= HpMax || !motion.Alive || motion.Knocked || motion.Reviving || InFlood)
                return false;
            motion.Healing = true;
            motion.Sprinting = false;
            healT = 0.0;
            healUsed = false;
            HealLeft = FighterRules.HEAL_TIME;
            motion.Ads = false;
            GiveUpReload();
            Drawn?.PlayHeal(true);          // model.play_heal(true): the heal's loop, the kit in the left hand
            StartHealSound();
            return true;
        }

        /// <summary>cancel_heal(): the heal and its loop stop.</summary>
        public void CancelHeal()
        {
            if (motion.Healing)
            {
                motion.Healing = false;
                Drawn?.PlayHeal(false);
                StopHealSound();
            }
        }

        /// <summary>Whether the heal's loop plays (fighter.gd: is_instance_valid(_heal_sound)).</summary>
        public bool HealSoundPlaying => healSound.Valid;

        // _heal_sound = Audio.play_at("heal", global_position, -6.0): the app's Audio gives the loop's player to stop
        // later; another IAudio (a test's) only hears it played.
        void StartHealSound()
        {
            StopHealSound();
            if (!Services.TryGet<IAudio>(out var audio))
                return;
            if (audio is Audio app)
                healSound = app.PlayAt("heal", GodotSpace.ToGodot(transform.position), -6.0);
            else
                audio.PlayAt("heal", GodotSpace.ToGodot(transform.position), -6.0);
        }

        /// <summary>_stop_heal_sound(): "The heal sound loops, so it never finishes on its own."</summary>
        void StopHealSound()
        {
            if (healSound.Valid)
                healSound.QueueFree();
            healSound = default;
        }

        /// <summary>_update_heal(delta): the medkit goes at the wind-up's end, then the HP comes at HEAL_RATE.</summary>
        protected void UpdateHeal(double delta)
        {
            if (!motion.Healing)
                return;
            healT += delta;
            HealLeft = GMath.Maxf(FighterRules.HEAL_TIME - healT, 0.0);
            if (healT >= FighterRules.HEAL_WINDUP)
            {
                if (!healUsed)
                {
                    healUsed = true;
                    medkits.SetValue(medkits.Value() - 1.0);
                }
                double add = GMath.Minf(FighterRules.HEAL_RATE * delta, HpMax - HpValue);
                if (add > 0.0)
                {
                    hp.SetValue(HpValue + add);
                    Stats.Healed += add;
                }
            }
            if (healT >= FighterRules.HEAL_TIME || HpValue >= HpMax - 0.001)
            {
                motion.Healing = false;
                Drawn?.PlayHeal(false);
                StopHealSound();
                PlayAt("heal_done", -4.0);
            }
        }

        /// <summary>heal_progress(): 0..1 through the heal (0 when none).</summary>
        public float HealProgress() => motion.Healing ? (float)GMath.Clampf(healT / FighterRules.HEAL_TIME, 0.0, 1.0) : 0f;

        // ------------------------------------------------------------------ the wall and the grenade

        /// <summary>Fighter.MASK_SIGHT: what blocks a line of sight (the map and the walls).</summary>
        public const int SightMask = (1 << Layers.World) | (1 << Layers.Shield);

        /// <summary>_throwing: a grenade is on its way out of the hand (THROW_RELEASE s after the throw).</summary>
        public bool Throwing => throwing;

        /// <summary>The med kits the fighter has (the round starts with START_MEDKITS; at the GUN COUNTER with those he bought).</summary>
        public void SetMedkits(int n) => medkits.SetValue(n);

        /// <summary>The shields the fighter has (the round starts with START_SHIELDS); tests and the online copy set it.</summary>
        public void SetShields(int n) => shields.SetValue(n);

        /// <summary>The grenades the fighter has (the round starts with START_GRENADES).</summary>
        public void SetGrenades(int n) => grenades.SetValue(n);

        /// <summary>
        /// fighter.gd shield_spot(toward, dist) (integ/fix-godot 09a26717: 96693997, 214088be; lane sp-body): where a wall
        /// put down toward `toward` (flattened; zero: ahead, the body's facing) stands, `dist` m ahead or nearer when the
        /// map or a wall is in the way (0.7 m short of it, at least 0.9 m), and its facing. Never on the thrower's own
        /// lying body (the aim may point back over its legs: the lying body turns slower than the aim): past its pads as
        /// far as what is in the way lets it (FighterBodies.WallLeast); never inside a fighter of any team: nearer, in
        /// front of one in the way (FighterBodies.WallClearOfBodies). False without a direction, or with no room past
        /// the own pads or a fighter so close in front that the wall would stand in their body: no wall (and no charge
        /// spent). Unity space.
        /// </summary>
        public bool ShieldSpot(Vector3 toward, float dist, out Vector3 position, out Vector3 forward)
        {
            Vector3 fwd = toward == Vector3.zero ? transform.forward : toward;
            fwd.y = 0f;
            position = forward = Vector3.zero;
            if (fwd.magnitude < 0.1f)
                return false;
            fwd = fwd.normalized;
            Transform parent = transform.parent;
            GVec3 fwdG = GodotSpace.ToGodot(parent != null ? parent.InverseTransformDirection(fwd) : fwd);   // the arena's own
            // the thrower's own pads (its capsule is at its feet, nearer than any spot)
            double least = world != null ? FighterBodies.WallLeast(world, motion, fwdG) : 0.9;
            double d = Math.Max(dist, least);
            Vector3 at = transform.position;
            if (Trace(at + Vector3.up * 1.0f, fwd, (float)(d + 0.6), SightMask, out RaycastHit res))
            {
                Vector3 hit = res.point - at;
                hit.y = 0f;
                d = GMath.Clampf(hit.magnitude - 0.7, 0.9, d);
            }
            if (d < least)
                return false;
            // never inside a fighter (any team): nearer, in front of one in the way
            if (world != null && !FighterBodies.WallClearOfBodies(world, motion, fwdG, least, ref d))
                return false;
            position = at + fwd * (float)d;
            forward = fwd;
            return true;
        }

        /// <summary>
        /// deploy_shield(toward, dist): a shield wall at shield_spot (ShieldWall.Place under the fighter's parent, the
        /// arena), one charge spent; not without one, eliminated, in the prep, knocked or reviving.
        /// </summary>
        public bool DeployShield(Vector3 toward, float dist)
        {
            if (Shields <= 0 || !motion.Alive || HoldFire || motion.Knocked || motion.Reviving)
                return false;
            if (!ShieldSpot(toward, dist, out Vector3 pos, out Vector3 fwd))
                return false;
            Transform parent = transform.parent;
            Vector3 localPos = parent != null ? parent.InverseTransformPoint(pos) : pos;
            Vector3 localFwd = parent != null ? parent.InverseTransformDirection(fwd) : fwd;
            ShieldWall.Place(parent != null ? parent : transform, world, localPos, localFwd);
            shields.SetValue(shields.Value() - 1.0);
            return true;
        }

        /// <summary>
        /// throw_grenade(target): the throw starts (the toss plays; the grenade leaves the hand THROW_RELEASE s later,
        /// aimed where the fighter aims then, or at `target` (Unity space) when one is given: the bots'); one grenade
        /// spent. Not without one, eliminated, healing, in the prep, throwing already, knocked or reviving.
        /// </summary>
        public bool ThrowGrenade(Vector3? target = null)
        {
            if (Grenades <= 0 || !motion.Alive || motion.Healing || HoldFire || throwing || motion.Knocked || motion.Reviving)
                return false;
            grenades.SetValue(grenades.Value() - 1.0);
            motion.Sprinting = false;
            throwing = true;
            throwLeft = FighterRules.THROW_RELEASE;
            throwAimed = target.HasValue;
            throwTarget = target ?? Vector3.zero;
            PlayThrow();
            return true;
        }

        /// <summary>
        /// grenade_launch(): where a grenade thrown along the aim now leaves the hand and how fast (GrenadeRules.Launch
        /// from the eyes, the aim, the body's right and its velocity). Unity space.
        /// </summary>
        public void GrenadeLaunch(out Vector3 position, out Vector3 velocity)
        {
            GVec3 eye = GodotSpace.ToGodot(EyePosition());
            double yaw = motion.AimYaw;
            var right = new GVec3((float)Math.Cos(yaw), 0f, (float)-Math.Sin(yaw));        // global_basis.x (rotation.y = aim_yaw)
            GrenadeRules.Launch(eye, AimForwardGodot(), right, motion.Velocity, out GVec3 p, out GVec3 v);
            position = GodotSpace.ToUnity(p);
            velocity = GodotSpace.ToUnity(v);
        }

        /// <summary>
        /// _release_grenade(): the grenade leaves the hand (Grenade.Spawn under the arena at grenade_launch, or thrown to
        /// land at the throw's target) with its sound; a fighter eliminated or knocked during the wind-up drops nothing.
        /// </summary>
        public Grenade ReleaseGrenade()
        {
            throwing = false;
            if (!motion.Alive || motion.Knocked || !gameObject.activeInHierarchy)
                return null;
            GrenadeLaunch(out Vector3 pos, out Vector3 vel);
            if (throwAimed)
            {
                GVec3 v = GrenadeRules.AimedVelocity(GodotSpace.ToGodot(pos), GodotSpace.ToGodot(throwTarget), GrenadeRules.GRAVITY);
                vel = GodotSpace.ToUnity(v);
            }
            throwAimed = false;
            Grenade g = Grenade.Spawn(transform.parent, this, pos, vel);
            PlayAt("grenade_throw", -4.0);
            return g;
        }

        /// <summary>
        /// aim_forward() in Godot space: Basis(UP, aim_yaw) x Basis(RIGHT, aim_pitch), its -Z.
        /// </summary>
        public GVec3 AimForwardGodot()
        {
            double yaw = motion.AimYaw, pitch = AimPitch;
            double cp = Math.Cos(pitch);
            return new GVec3((float)(-Math.Sin(yaw) * cp), (float)Math.Sin(pitch), (float)(-Math.Cos(yaw) * cp));
        }

        /// <summary>
        /// can_see(point, from): nothing of the map or the walls between `from` (default: the eyes) and `point`, short of
        /// 0.05 m. Unity space.
        /// </summary>
        public bool CanSee(Vector3 point, Vector3? from = null)
        {
            Vector3 origin = from ?? EyePosition();
            Vector3 dir = point - origin;
            float dist = dir.magnitude;
            if (dist < 0.01f)
                return true;
            return !Trace(origin, dir / dist, dist - 0.05f, SightMask, out _);
        }

        // ------------------------------------------------------------------ the tick

        /// <summary>
        /// fighter.gd _physics_process's combat part after _think: the weapon's timers (its reload's sound goes along), the
        /// heal, then what the movement reads of them (is_firing_recently, move_mult, fire_move).
        /// </summary>
        protected void CombatTick(double delta)
        {
            if (throwing)
            {
                // fighter.gd's create_timer(THROW_RELEASE): counted in the physics ticks (the same time at 60 FPS)
                throwLeft -= delta;
                if (throwLeft <= 0.0)
                    ReleaseGrenade();
            }
            if (!motion.Alive)
                return;
            Bleed(delta);
            if (Weapon().Tick(delta) && reloadCut)
                StopReloadSound();          // (rounds left: the magazine is in, and the bolt stays as it is)
            if (reloadSound.Valid)
                reloadSound.MoveTo(GodotSpace.ToGodot(transform.position));
            UpdateHeal(delta);
            SyncMotionFlags();
        }

        /// <summary>
        /// fighter.gd _physics_process's take-off, asked before the tick's step (after _think, the weapon's timers and the
        /// heal): a jump from the floor (CharacterLocomotion.TakesOff) is heard once, where the body leaves it, whoever
        /// jumps and whether a model draws it or not. True: the tick then tells the model (model.on_jump()).
        /// </summary>
        protected bool TakeOff()
        {
            if (!CharacterLocomotion.TakesOff(motion))
                return false;
            PlayAt("jump", -9.0);
            return true;
        }

        /// <summary>
        /// fighter.gd _land(), after the movement of a tick that came down on a floor (_was_air and now on the floor:
        /// FighterMotion's Landed, with the drop from the highest point since leaving the floor): the landing's sound
        /// where the body stands, and past FALL_SAFE the fall's damage, (drop - FALL_SAFE) x FALL_DMG_PER_M as "fall"
        /// (no armour, the fractions kept, nobody's), which can eliminate. Then, every tick, the steps (_footsteps).
        /// </summary>
        protected void Landing()
        {
            if (motion.Landed)
            {
                PlayAt("land", -9.0);
                double drop = motion.LandDrop;
                if (drop > FighterMotion.FALL_SAFE)
                    TakeDamage(FighterMotion.FallDamage(drop), "fall", null, transform.position, "fall");
            }
            StepTick();                             // fighter.gd: then _footsteps(delta, now_floor) (FighterBase.Steps.cs)
        }

        /// <summary>The weapon in hand's numbers the movement reads (FighterMotionState's CATCH-UP guns fields).</summary>
        protected void SyncMotionFlags()
        {
            WeaponDef d = Weapon().Def;
            motion.FiringRecently = IsFiringRecently();
            motion.MoveMult = Weapons.MoveMult(d);
            motion.FireMove = d.FireMove;
        }

        /// <summary>_now(): seconds (Clock).</summary>
        protected static double Now() => Clock();

        /// <summary>is_firing_recently(): a shot in the last FIRING_RECENTLY_S (the movement slows to fire_move).</summary>
        public bool IsFiringRecently() => Now() - LastShotTime < FighterRules.FIRING_RECENTLY_S;

        // ------------------------------------------------------------------ hit zones

        /// <summary>
        /// _build_hitboxes(): a trigger collider on Layers.Hitbox for each HITBOX_DEFS entry (a sphere on the head,
        /// capsules along the bones), under a "HitZones" child that turns with the drawn body.
        /// </summary>
        void BuildHitZones()
        {
            var root = new GameObject("HitZones") { layer = Layers.Hitbox };
            zoneRoot = root.transform;
            zoneRoot.SetParent(transform, false);
            for (int i = 0; i < FighterRules.HITBOX_DEFS.Count; i++)
            {
                HitboxDef h = FighterRules.HITBOX_DEFS[i];
                var go = new GameObject(h.Key) { layer = Layers.Hitbox };
                go.transform.SetParent(zoneRoot, false);
                Collider c;
                if (h.Sphere)
                {
                    var s = go.AddComponent<SphereCollider>();
                    s.radius = (float)h.Radius;
                    c = s;
                }
                else
                {
                    var cap = go.AddComponent<CapsuleCollider>();
                    cap.direction = 1;                  // capsules run along local Y
                    cap.radius = (float)h.Radius;
                    c = cap;
                }
                c.isTrigger = true;
                var z = go.AddComponent<HitZone>();
                z.Owner = this;
                z.Zone = h.Zone;
                z.Key = h.Key;
                zones[i] = z;
                zoneColliders[i] = c;
            }
            // [sp-zones] fighter.gd _build_hitboxes: each capsule sized once on the model's bones as they stand now (the
            // GLB's own pose: "bone lengths are constant"), then _update_hitboxes on the bones every frame
            // (PlaceZonesOnBones, from the model's first pose on)
            zonesModel = Drawn;
            if (zonesModel != null)
            {
                for (int i = 0; i < zones.Length; i++)
                    builtHeights[i] = HitZone.BuiltHeight(zonesModel, i);
                zonesModel.Posed += PlaceZonesOnBones;
            }
            PlaceHitZones(0.0);
        }

        /// <summary>
        /// [sp-zones] fighter.gd _process: _update_hitboxes() on the character model's bones (HitZone.OnModel: the head's
        /// sphere HEAD_LIFT along head_up() over the head bone, each capsule along its bones to its extension past bone
        /// B, at the height _build_hitboxes gave it), called by the model after each update of its skeleton (Posed), so
        /// the zones follow the body as it is drawn (the run's bob, a reload, a flinch, a lying or knocked body, every
        /// outfit). Until the model's first pose (the frame it comes in; the Editor's tests, where no Animator runs) the
        /// stand-in skeleton places them (PlaceHitZones). Between two frames they move with the fighter.
        /// </summary>
        void PlaceZonesOnBones()
        {
            CharacterModel m = zonesModel;
            if (m == null || zoneRoot == null)
                return;
            if (!zonesOnBones)
            {
                zonesOnBones = true;
                zoneRoot.localRotation = Quaternion.identity;      // (the body's turn is in the bones now)
                for (int i = 0; i < zones.Length; i++)
                    if (zoneColliders[i] is CapsuleCollider cap)
                        cap.height = builtHeights[i];
            }
            for (int i = 0; i < zones.Length; i++)
            {
                Transform t = zones[i].transform;
                if (HitZone.OnModel(m, i, out Vector3 centre, out Vector3 axis))
                    t.SetPositionAndRotation(centre, Quaternion.FromToRotation(Vector3.up, axis));     // capsules run along local Y
                else
                    t.position = centre;                // (a sphere, or bones on one point: the zone keeps its turn)
            }
        }

        /// <summary>
        /// [sp-zones] Whether the hit zones stand on the character model's bones (from its first pose on:
        /// PlaceZonesOnBones), false while the stand-in skeleton places them.
        /// </summary>
        public bool ZonesOnBones => zonesOnBones && zonesModel != null;

        /// <summary>
        /// _update_hitboxes() without a posed character model: the zones where the stance's skeleton has them
        /// (StandInSkeleton), turned by the drawn body's yaw off the aim (`bodyTurn`, Godot radians; the fighter's own
        /// transform faces the aim). Once the zones stand on the model's bones (ZonesOnBones) the model places them.
        /// </summary>
        protected void PlaceHitZones(double bodyTurn)
        {
            if (zoneRoot == null || ZonesOnBones)
                return;
            zoneRoot.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)bodyTurn), 0f);
            if (zonesStance == motion.Stance)
                return;
            zonesStance = motion.Stance;
            for (int i = 0; i < zones.Length; i++)
            {
                StandInSkeleton.Zone(zonesStance, i, out GVec3 centre, out GVec3 axis, out _, out float height);
                Transform t = zones[i].transform;
                t.localPosition = GodotSpace.ToUnity(centre);
                t.localRotation = Quaternion.FromToRotation(Vector3.up, GodotSpace.ToUnity(axis));
                if (zoneColliders[i] is CapsuleCollider cap)
                    cap.height = height;
            }
        }

        /// <summary>die()'s and reset_for_round's hitbox layers: the zones off (eliminated) or on.</summary>
        void SetHitZones(bool on)
        {
            for (int i = 0; i < zoneColliders.Length; i++)
                if (zoneColliders[i] != null)
                    zoneColliders[i].enabled = on;
        }

        /// <summary>The hit zone `i` of HITBOX_DEFS (tests, the aim assist).</summary>
        public HitZone ZoneAt(int i) => zones[i];

        /// <summary>head_position(): the head's hit zone (Unity space).</summary>
        public Vector3 HeadPosition() => zones[0].transform.position;

        /// <summary>chest_position(): the chest's hit zone (Unity space).</summary>
        public Vector3 ChestPosition() => zones[2].transform.position;

        // ------------------------------------------------------------------ IHudFighterView: what hud.gd reads of a fighter

        float IHudFighterView.HpMax => (float)HpMax;
        bool IHudFighterView.Healing => motion.Healing;
        float IHudFighterView.HealLeft => (float)HealLeft;
        Vector3 IHudFighterView.HeadPosition => HeadPosition();
        Vector3 IHudFighterView.ChestPosition => ChestPosition();
        float IHudFighterView.AimYawGodot => (float)motion.AimYaw;
        Vector3 IHudFighterView.Velocity => GodotSpace.ToUnity(motion.Velocity);
        bool IHudFighterView.InAir => !motion.OnFloor;

        /// <summary>
        /// model.muzzle_position() (Unity space): the character model's once the zones stand on its bones (ZonesOnBones),
        /// else the stance's muzzle, turned with the body.
        /// </summary>
        public Vector3 MuzzlePosition() =>
            ZonesOnBones ? zonesModel.MuzzlePosition()
                : zoneRoot.TransformPoint(GodotSpace.ToUnity(StandInSkeleton.Muzzle(motion.Stance)));

        /// <summary>
        /// model.head_up(): the head's up (Unity space): the character model's once the zones stand on its bones, else
        /// the stance's, turned with the body.
        /// </summary>
        public Vector3 HeadUp() =>
            ZonesOnBones ? zonesModel.HeadUp() : zoneRoot.rotation * GodotSpace.ToUnity(StandInSkeleton.HeadUp(motion.Stance));

        /// <summary>
        /// model.bone_position(bone) (Unity space) for a bone a hit zone runs from or to (HITBOX_DEFS: "head", "pelvis",
        /// "upperarm_l", "foot_r" ...): the character model's bone once the zones stand on its bones, else the zone's
        /// end, as _update_hitboxes put the zone on it.
        /// </summary>
        public Vector3 BonePosition(string bone)
        {
            if (ZonesOnBones && CharacterModel.RoleIndex(bone) >= 0)
                return zonesModel.BonePosition(bone);
            for (int i = 0; i < zones.Length; i++)
            {
                HitboxDef h = FighterRules.HITBOX_DEFS[i];
                if (h.BoneA != bone && h.BoneB != bone)
                    continue;
                Transform t = zones[i].transform;
                if (h.Sphere)
                    return t.position - (bone == "head" ? HeadUp() * (float)FighterRules.HEAD_LIFT : Vector3.zero);
                var cap = (CapsuleCollider)zoneColliders[i];
                float half = (cap.height - 2f * cap.radius) * 0.5f;    // (bone length + the extension) / 2
                Vector3 axis = t.up;
                if (h.BoneA == bone)
                    return t.position - axis * half;
                return t.position + axis * (half - (float)h.Extend);
            }
            throw new ArgumentException("WolfArena: no hit zone runs along the bone " + bone, nameof(bone));
        }

        /// <summary>eye_position(): the feet + the stance's eye height (Unity space).</summary>
        public Vector3 EyePosition() => transform.position + Vector3.up * (float)FighterMotion.EyeHeight(motion.Stance);

        /// <summary>aim_forward(): the aim's direction (yaw, then pitch; Unity space).</summary>
        public Vector3 AimForward() =>
            Quaternion.Euler(GodotSpace.PitchToUnityDeg((float)AimPitch), GodotSpace.YawToUnityDeg((float)motion.AimYaw), 0f) * Vector3.forward;

        // ------------------------------------------------------------------ shooting

        /// <summary>
        /// trace(from, dir, dist, mask): the nearest thing the ray meets (the hit zones too: they are triggers the
        /// query asks for), never the fighter's own zones (_exclude); false when nothing. `dir` is a unit vector. A ray
        /// that fills the buffer is cast again with one twice the size (a full buffer holds any of the hits, not the
        /// nearest ones), so the nearest hit is never lost, as Godot's intersect_ray always gives it.
        /// </summary>
        public bool Trace(Vector3 from, Vector3 dir, float dist, int mask, out RaycastHit hit)
        {
            hit = default;
            int n;
            while ((n = Physics.RaycastNonAlloc(from, dir, rayHits, dist, mask, QueryTriggerInteraction.Collide)) >= rayHits.Length)
                rayHits = new RaycastHit[rayHits.Length * 2];
            int at = -1;
            float best = float.PositiveInfinity;
            for (int i = 0; i < n; i++)
            {
                if (rayHits[i].distance >= best || Excludes(HitZone.OwnerOf(rayHits[i].collider)))
                    continue;
                best = rayHits[i].distance;
                at = i;
            }
            if (at < 0)
                return false;
            hit = rayHits[at];
            return true;
        }

        /// <summary>
        /// current_spread() (degrees): fighter.gd's (the sight's or the hip's cone, the run, the air, the stance, the
        /// bloom); the player's adds its own (Player.SpreadNow).
        /// </summary>
        public virtual double SpreadNow()
        {
            WeaponState w = Weapon();
            return FighterRules.CurrentSpread(w.Def, w.Bloom, motion.Ads, FighterRules.HorizontalSpeed(motion.Velocity), motion.OnFloor, motion.Stance);
        }

        bool IsPlayerSelf => this is Player;

        /// <summary>
        /// perform_shot(ray_origin, base_dir): fires the weapon in hand along `baseDir` from `rayOrigin` (Unity space:
        /// the camera's line for the player, the eyes for a bot). Each pellet goes within the spread (before this shot's
        /// bloom), the hit-scan from the ray's origin, then cover between the muzzle and that point stops it; a hit zone
        /// takes damage_at x zone_mult x pen_mult (land), a shield wall the bullet, anything else an impact. The tally
        /// reports the hits (_after_shot). Returns whether a shot went off.
        /// </summary>
        public bool PerformShot(Vector3 rayOrigin, Vector3 baseDir)
        {
            WeaponState w = Weapon();
            GVec3 focus = FocusDir;
            bool hasFocus = focus.x != 0f || focus.y != 0f || focus.z != 0f;
            int focused = hasFocus ? FocusPellets : 0;
            double focusK = FocusSpread;
            FocusDir = GVec3.ZERO;
            FocusPellets = 0;
            FocusSpread = 1.0;
            double stanceLock = thinkLock >= 0.0 ? thinkLock : motion.StanceLock;
            if (!w.CanFire() || motion.Healing || !motion.Alive || stanceLock > 0.0 || HoldFire || RoundOver || motion.Knocked
                || motion.Reviving)
                return false;
            // fighter.gd perform_shot (8246fdb1, for the player and the bots): lying, no shot until the lying body has
            // turned to within PRONE_FIRE_CONE of the aim (a turn the map or a fighter blocks: none)
            if (!ProneFacesAim())
                return false;
            if (motion.Sprinting)
                motion.Sprinting = false;
            if (Weapons.IsMelee(w.Def))
                return Melee(w, baseDir);
            double spread = SpreadNow();            // before this shot's own bloom: a first shot goes true
            w.OnFire();
            Stats.Shots++;
            LastShotTime = Now();
            WeaponDef d = w.Def;
            Physics.SyncTransforms();               // the fighters moved since the last physics step
            Vector3 muzzle = MuzzlePosition();
            var tally = new ShotTally();
            var blast = new Effects.Blast();
            float reach = (float)(d.Range * 1.6);
            GVec3 baseG = GodotSpace.ToGodot(baseDir);
            for (int i = 0; i < d.Pellets; i++)
            {
                GVec3 dirG = i >= focused ? Weapons.SpreadDir(baseG, spread, rng) : Weapons.SpreadDir(focus, spread * focusK, rng);
                Vector3 dir = GodotSpace.ToUnity(dirG);
                bool met = Trace(rayOrigin, dir, reach, Layers.HitscanMask, out RaycastHit res);
                Vector3 endPos = rayOrigin + dir * reach;
                if (met)
                {
                    endPos = res.point;
                    Vector3 toEnd = endPos - muzzle;
                    float md = toEnd.magnitude;
                    if (md > 0.3f)
                    {
                        // Cover between the gun and that point stops the shot: the map and the walls (CoverMask), no man who
                        // stands in the gun's own line beside the crosshair (the gun sits lower than it and to its side).
                        if (Trace(muzzle, toEnd / md, md - 0.12f, CoverMask, out RaycastHit res2) && res2.collider != res.collider)
                        {
                            FighterBase owner2 = HitZone.OwnerOf(res2.collider);
                            if (owner2 == null || owner2 != HitZone.OwnerOf(res.collider))
                            {
                                res = res2;
                                endPos = res2.point;
                            }
                        }
                    }
                }
                if (i == 0 || i % 3 == 0)
                    Effects.Tracer(this, muzzle, endPos, FoeOfPlayer);
                if (!met)
                    continue;
                Collider col = res.collider;
                HitZone zone = HitZone.Of(col);
                if (zone != null && zone.Owner != null)
                {
                    float dist = Vector3.Distance(rayOrigin, endPos);
                    double dmg = Weapons.DamageAt(d, d.Damage, dist) * Weapons.ZoneMult(d, zone.Zone, dist) * zone.Owner.PenMult(d, zone.Zone);
                    Land(ref tally, zone.Owner, zone.Zone, dmg, endPos);
                    Effects.HitSpark(this, endPos, -dir, zone.Zone == "head");
                }
                else if (col != null && col.GetComponentInParent<ShieldWall>() is ShieldWall wall)
                {
                    wall.TakeBullet(Weapons.DamageAt(d, d.Damage, Vector3.Distance(rayOrigin, endPos)), this as IFighterView);
                    Effects.ShieldHit(this, endPos, res.normal);
                }
                else
                {
                    Effects.Impact(this, endPos, res.normal, muzzle, d.Pellets > 1);
                    if (d.Pellets > 1)
                        blast.Add(endPos, res.normal);
                    if (i == 0)
                        Effects.ImpactSound(this, endPos, col);
                }
            }
            blast.Cloud(this);
            if (!IsPlayerSelf && ArenaPlayer() is FighterBase me)
                NearMiss(me, rayOrigin, baseDir, tally);
            AfterShot(w, ref tally);
            Drawn?.OnFire();                // model.on_fire(): the gun's kick
            if (!(this is Player self && self.LooksThrough))    // (through a scope one looks past the muzzle: no fire in the picture's middle)
                Effects.MuzzleFlash(this, muzzle, AimForward(), Effects.FlashOf(d.Class), Drawn, !IsPlayerSelf);
            if (IsPlayerSelf)
                Play(d.Sound, -1.0, d.Pitch * rng.RandfRange(0.96, 1.04));
            else
                PlayAt(d.Sound, muzzle, 2.0, d.Pitch * rng.RandfRange(0.95, 1.05), 120.0);
            Gunshot?.Invoke(this);
            return true;
        }

        /// <summary>
        /// arena.get("player"): the player of the arena this fighter is in (its parent's Arena, found once), or null.
        /// </summary>
        FighterBase ArenaPlayer()
        {
            if (arena == null)
                arena = GetComponentInParent<Arena>();
            return arena != null ? arena.Player : null;
        }

        /// <summary>Of the other side, as the phone's player sees it: not he himself and not his team.</summary>
        protected bool FoeOfPlayer => !IsPlayerSelf && !(ArenaPlayer() is FighterBase me && AllyOf(me));

        /// <summary>
        /// _near_miss(me, from, dir, tally): another fighter's shot from `from` along `dir` (the line before the spread;
        /// Unity space) that passed within 1.5 m of the player's head (FighterRules.WhizPoint) without hitting the
        /// player: the near-miss whiz there, -6 dB, heard within 30 m, its pitch drawn from the shooter's generator.
        /// </summary>
        void NearMiss(FighterBase me, Vector3 from, Vector3 dir, ShotTally tally)
        {
            if (!me.motion.Alive || !me.isActiveAndEnabled || tally.Target == me)
                return;
            if (FighterRules.WhizPoint(GodotSpace.ToGodot(me.HeadPosition()), GodotSpace.ToGodot(from), GodotSpace.ToGodot(dir), out GVec3 at))
                PlayAt("bullet_whiz", GodotSpace.ToUnity(at), -6.0, rng.RandfRange(0.92, 1.1), 30.0);
        }

        /// <summary>
        /// land(tally, target, zone, amount, pos): a pellet (bullet, punch) that met `target`; `amount` is its damage
        /// before the armour; the tally gets what the target's HP really lost. Returns that.
        /// </summary>
        public double Land(ref ShotTally tally, FighterBase target, string zone, double amount, Vector3 pos)
        {
            double dealt = target.TakeDamage(amount, zone, this, transform.position);
            if (dealt > 0.0)
            {
                tally.Target = target;
                if (zone == "head")
                {
                    tally.Head += dealt;
                    tally.HeadPos = pos;
                }
                else
                {
                    tally.Body += dealt;
                    tally.BodyPos = pos;
                }
                if (!target.motion.Alive)
                    tally.Killed = true;
            }
            return dealt;
        }

        /// <summary>
        /// _after_shot(w, tally): counts the shot and reports it: hit_landed once for its head part (the headshot
        /// marker) and once for its body part, each the HP really lost; the kill goes with the last report.
        /// </summary>
        protected void AfterShot(WeaponState w, ref ShotTally tally)
        {
            FighterBase target = tally.Target;
            if (target != null)
            {
                Stats.Hits++;
                Stats.Damage += tally.Body + tally.Head;
                if (tally.Head > 0.0)
                    Stats.Headshots++;
                if (tally.Killed && (this is IFighterView me ? me.Team : -1) < 0)
                    Stats.Kills++;              // (team modes: the referee counts the eliminations)
                var view = target as IFighterView;
                if (tally.Head > 0.0)
                    hitLanded?.Invoke(view, (float)tally.Head, true, tally.HeadPos, tally.Killed && tally.Body <= 0.0);
                if (tally.Body > 0.0)
                    hitLanded?.Invoke(view, (float)tally.Body, false, tally.BodyPos, tally.Killed);
            }
            Fired?.Invoke(w);
        }

        /// <summary>_melee(w, base_dir): a punch MELEE_RANGE m from the eyes along the aim.</summary>
        bool Melee(WeaponState w, Vector3 baseDir)
        {
            w.OnFire();
            LastShotTime = Now();
            Stats.Shots++;
            Physics.SyncTransforms();
            Vector3 origin = EyePosition();
            bool met = Trace(origin, baseDir, (float)FighterRules.MELEE_RANGE, Layers.HitscanMask, out RaycastHit res);
            var tally = new ShotTally();
            HitZone zone = met ? HitZone.Of(res.collider) : null;
            bool landed = zone != null && zone.Owner != null;
            if (landed)
            {
                WeaponDef d = w.Def;
                Land(ref tally, zone.Owner, zone.Zone, d.Damage * Weapons.ZoneMult(d, zone.Zone) * zone.Owner.PenMult(d, zone.Zone), res.point);
                Effects.HitSpark(this, res.point, -baseDir, zone.Zone == "head");
            }
            Drawn?.OnPunch();               // model.on_punch(): a jab, the right and the left hand in turn
            PlayAt("punch_swish", -8.0, rng.RandfRange(0.95, 1.08));
            if (landed)
                PlayAt("punch_hit", -4.0, rng.RandfRange(0.95, 1.05));
            AfterShot(w, ref tally);
            return true;
        }

        // ------------------------------------------------------------------ sounds (Audio)

        /// <summary>Audio.play(name, db, pitch): the own player's sounds (not placed).</summary>
        protected static void Play(string sound, double db, double pitch = 1.0)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.Play(sound, db, pitch);
        }

        /// <summary>Audio.play_at(name, global_position, db, pitch, max_distance).</summary>
        protected void PlayAt(string sound, double db, double pitch = 1.0, double maxDistance = 90.0) =>
            PlayAt(sound, transform.position, db, pitch, maxDistance);

        /// <summary>Audio.play_at(name, pos, ...) at `pos` (Unity space).</summary>
        protected static void PlayAt(string sound, Vector3 pos, double db, double pitch = 1.0, double maxDistance = 90.0)
        {
            if (Services.TryGet<IAudio>(out var audio))
                audio.PlayAt(sound, GodotSpace.ToGodot(pos), db, pitch, maxDistance);
        }
    }
}
