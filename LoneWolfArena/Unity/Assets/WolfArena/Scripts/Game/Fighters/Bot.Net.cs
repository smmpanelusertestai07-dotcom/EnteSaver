// duelnet lane (STEP 1): what a fighter that stands in for the bot needs of Bot.cs (remote_fighter.gd extends Bot, so
// the arena, the HUD and the results treat the other phone's player as their bot: RemoteFighter.cs): Bot.Create's build
// for a subclass, and the drawn body (the character model) as the movement state and the other phone's states have it.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public partial class Bot
    {
        /// <summary>
        /// Bot.Create(parent, world, bundle, gunModel) for a fighter that stands in for the bot (arena.gd:
        /// `RemoteFighter.new() if online else Bot.new()`, then setup_fighter(bot_bundle, pick)): the same "Bot" object on
        /// Layers.Body under `parent` moving through `world`, the kit and the hit zones. (Whatever Bot.Create sets up for
        /// the bot's brain is not made here: the brain does not run for a T.) Drawn as Bot.Create draws the bot: the
        /// character model wearing `bundle` with `gunModel` in its hands (CharacterModel.Create, SetLoadout), the capsule
        /// of its stance in the other side's colour without the model's GLB (keep it in step with Bot.Create).
        /// </summary>
        protected static T CreateAs<T>(Transform parent, MotionWorld world, string bundle, string gunModel) where T : Bot
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            var go = new GameObject("Bot") { layer = Layers.Body };
            go.transform.SetParent(parent, false);
            T made = go.AddComponent<T>();
            Bot bot = made;
            bot.world = world;
            bot.motion = FighterMotion.Spawn(GodotSpace.ToGodot(go.transform.localPosition), 0.0, world);
            bot.model = CharacterModel.Create(go.transform, bundle);
            if (bot.model != null)
            {
                bot.Body = bot.model.transform;
                bot.model.SetLoadout(gunModel);
                FighterFootShade.Add(bot.model);
            }
            else
            {
                bot.Body = FighterCapsule.Add(go.transform, "Greybox bot", BodyColor);
            }
            bot.InitCombat();
            bot.ShowStance();
            return made;
        }

        /// <summary>
        /// The drawn body as the movement state has it now: facing the aim (rotation.y = aim_yaw) and turned off it
        /// (model.rotation.y = body_turn, leaning as its frames ease it: DrawBody), the stance's shape.
        /// </summary>
        protected void ShowBodyNow()
        {
            FaceAim();
            ShowStance();
            drawnTurn = motion.BodyTurn;
            Body.localRotation = DrawnBodyRotation(drawnTurn);
        }

        /// <summary>
        /// The end of remote_fighter.gd _physics_process: model.sprint, model.aiming, model.update_locomotion(`v`, stance,
        /// on_floor, delta) with `v` the velocity in the drawn body's frame (m/s, x right, y forward), then _set_model_aim().
        /// </summary>
        protected void DriveModel(GVec2 v, bool onFloor, double delta)
        {
            if (model == null)
                return;
            model.Tick(v, motion.Stance, onFloor, motion.Sprinting, motion.Ads, delta);
            SetModelAim();
        }

        /// <summary>Its player away: model.update_locomotion(Vector2.ZERO, stance, on_floor, delta) alone, the rest as it was.</summary>
        protected void StandModel(bool onFloor, double delta)
        {
            if (model != null)
                model.UpdateLocomotion(Vector2.zero, (int)motion.Stance, onFloor, (float)delta);
        }

        /// <summary>
        /// remote_shot: the gun up and on the aim before its muzzle is read: the body turned to it, model.set_aim(aim_pitch,
        /// aim_forward()) and place_gun(); lying, the chest and the gun turned to it (_set_model_aim(), place_gun()).
        /// </summary>
        protected void AimModelForShot()
        {
            if (model == null)
                return;
            if (motion.Stance == MotionStance.Prone)
                SetModelAim();
            else
                model.SetAim((float)AimPitch, CharacterModel.AimForward(motion.AimYaw, AimPitch));
            model.PlaceGun();
        }
    }
}
