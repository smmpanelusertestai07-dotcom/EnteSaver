using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    /// <summary>
    /// The bot: scripts/bot.gd (a Fighter, fighter.gd) at the pin 19eeff1. unity/arena STEP 1f: the TRAINING GROUND's
    /// target dummy, which is the bot of a practice match (arena.gd _spawn_fighters: frozen, hold_fire, endless HP, named
    /// Arena.DUMMY_NAME; arena.gd _place_dummy stands it in plain sight of the player when the fight starts). Its body
    /// steps through fighter.gd's movement every physics tick as any fighter's does (frozen: the stick held at rest), so
    /// it stands on its floor, faces its aim (rotation.y = aim_yaw) and is drawn as the character model in a bot's
    /// outfit with the round's gun (chars lane; without the model's GLB: the capsule of its stance in the other side's
    /// colour, map_builder.gd's ORANGE). Godot draws it where its last tick left it (only the player is drawn between
    /// ticks), as Unity draws a body its FixedUpdate moves. It runs after the arena and the player in each tick (Godot's
    /// tree: the arena, then its children in order). Its brain (bot.gd's _think: the navigation, the cover, the aim, the
    /// shots) comes with STEP 3 (bot_check.gd). Places are the arena's own space, Unity's (the motion state's in Godot
    /// space). The combat lane (unity/combat STEP 1): its fight is FighterBase's (fighter.gd on main 041233d): the kit,
    /// the HP (endless for the dummy: hits land and show, HP never drops), the hit zones the shots meet, the damage and
    /// the death; each tick runs its weapon's timers before the movement.
    /// </summary>
    [DefaultExecutionOrder(1)]
    public partial class Bot : FighterBase, IFighterView
    {
        // The capsule's colour without the character model: map_builder.gd's ORANGE (the HUD's colour of the other side).
        static readonly Color BodyColor = new Color32(0xe2, 0x7a, 0x24, 0xff);

        MotionStance shownStance = (MotionStance)(-1);
        CharacterModel model;          // model (character_model.gd): the drawn body

        /// <summary>fighter.gd display_name ("PLAYER" until the arena names it).</summary>
        public string DisplayName { get; set; } = "PLAYER";

        /// <summary>bot.gd nav_ready: the arena's navigation has baked (arena.gd _on_nav_baked; its brain walks it: STEP 3).</summary>
        public bool NavReady { get; set; }

        /// <summary>fighter.gd frozen: the stick is held at rest (its brain does not run: STEP 3).</summary>
        public bool Frozen
        {
            get => motion.Frozen;
            set => motion.Frozen = value;
        }

        /// <summary>aim_yaw: Godot radians about +Y (0 faces Godot's -Z), a GDScript float.</summary>
        public double AimYaw
        {
            get => motion.AimYaw;
            set
            {
                motion.AimYaw = value;
                FaceAim();
            }
        }

        /// <summary>The movement state after the last tick (or the last placing).</summary>
        public FighterMotionState Motion => motion;

        /// <summary>The drawn body: the character model (fighter.gd's model), or the capsule of the stance without it.</summary>
        public Transform Body { get; private set; }

        /// <summary>The character model (character_model.gd), or null when the capsule stands in for it.</summary>
        public override CharacterModel Model => model;

        /// <summary>
        /// A bot under `parent` (arena.gd _spawn_fighters: Bot.new(), named "Bot") moving through `world`, drawn as the
        /// character wearing `bundle` with `gunModel` in its hands (setup_fighter(bot_bundle, pick)).
        /// </summary>
        public static Bot Create(Transform parent, MotionWorld world, string bundle = "default",
            string gunModel = CharacterModel.FallbackGunModel)
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            var go = new GameObject("Bot") { layer = Layers.Body };
            go.transform.SetParent(parent, false);
            var bot = go.AddComponent<Bot>();
            bot.world = world;
            bot.motion = FighterMotion.Spawn(GodotSpace.ToGodot(go.transform.localPosition), 0.0, world);
            bot.model = CharacterModel.Create(go.transform, bundle);
            if (bot.model != null)
            {
                bot.Body = bot.model.transform;
                bot.model.SetLoadout(gunModel);
            }
            else
            {
                bot.Body = FighterCapsule.Add(go.transform, "Greybox bot", BodyColor);
            }
            bot.InitCombat();
            bot.ShowStance();
            return bot;
        }

        /// <summary>
        /// fighter.gd reset_for_round, as far as the movement goes: alive and standing at `pos` (Unity space, the arena's
        /// own) facing `yaw` (Godot radians), still (bot.gd's own part, its brain's state, comes with STEP 3).
        /// </summary>
        public virtual void ResetForRound(Vector3 pos, double yaw)
        {
            FighterMotion.ResetForRound(ref motion, GodotSpace.ToGodot(pos), yaw, world);
            ResetCombat();
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            FaceAim();
            ShowStance();
            ResetBrain();                           // bot.gd's own part (Bot.Brain.cs)
        }

        /// <summary>
        /// global_position = `pos` and velocity = Vector3.ZERO (arena.gd _place_dummy): the body moved outside a tick
        /// (Unity space, the arena's own); its floor state carries on, as a CharacterBody3D's does.
        /// </summary>
        public void Place(Vector3 pos)
        {
            motion.Position = GodotSpace.ToGodot(pos);
            motion.Velocity = default;
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
        }

        void FixedUpdate()
        {
            Tick();
        }

        /// <summary>
        /// One physics tick (fighter.gd _physics_process's movement; frozen: the stick at rest): the body steps through
        /// the map's boxes and stands where the step leaves it, facing the aim.
        /// </summary>
        public void Tick()
        {
            // (fighter.gd: a dead body's tick only falls: no take-off, update_locomotion or _set_model_aim)
            bool alive = motion.Alive;
            BrainTick(FighterMotion.Dt);            // stance_lock, then _think unless frozen (Bot.Brain.cs)
            CombatTick(FighterMotion.Dt);           // (its _think, the brain: STEP 3)
            // the take-off (the brain's want_jump: bot.gd's jump-strafe, STEP 3), after the weapon's timers and the heal
            bool takeOff = CharacterLocomotion.TakesOff(motion);
            motion = FighterMotion.Step(motion, world);
            transform.localPosition = GodotSpace.ToUnity(motion.Position);
            Landing();                              // fighter.gd: if _was_air and now_floor: _land(); then _footsteps
            FaceAim();
            ShowStance();
            PlaceHitZones(0.0);
            if (model != null && alive)
            {
                if (takeOff)
                    model.OnJump();
                // the end of _physics_process: update_locomotion, then _set_model_aim (a bot's body never turns off
                // its aim: body_turn 0)
                GVec2 v = CharacterGait.LocalVelocity(motion.Velocity, motion.AimYaw);
                model.Tick(v, motion.Stance, motion.OnFloor, motion.Sprinting, motion.Ads, FighterMotion.Dt);
                model.SetAim((float)AimPitch, CharacterModel.AimForward(motion.AimYaw, AimPitch));
            }
        }

        void FaceAim()
        {
            transform.localRotation = Quaternion.Euler(0f, GodotSpace.YawToUnityDeg((float)motion.AimYaw), 0f);
        }

        void ShowStance()
        {
            if (model != null || shownStance == motion.Stance)
                return;
            shownStance = motion.Stance;
            FighterCapsule.Shape(Body, shownStance);
        }

        // ------------------------------------------------------------------ IFighterView (fighter.gd's public state)

        public bool IsPlayer => false;
        public bool Alive => motion.Alive;
        public string PlayerId => "";                // a bot has none
        public Vector3 Position => transform.position;

        /// <summary>fighter.gd drawn_yaw(): aim_yaw + body_turn (0 for a bot that stands still; its turns: STEP 3).</summary>
        public float DrawnYawGodot => (float)motion.AimYaw;
    }
}
