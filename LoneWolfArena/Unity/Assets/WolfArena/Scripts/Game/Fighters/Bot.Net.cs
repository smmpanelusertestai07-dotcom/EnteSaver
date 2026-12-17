// duelnet lane (STEP 1): what a fighter that stands in for the bot needs of Bot.cs (remote_fighter.gd extends Bot, so
// the arena, the HUD and the results treat the other phone's player as their bot: RemoteFighter.cs): Bot.Create's build
// for a subclass, and the drawn body as the movement state has it.
using System;
using UnityEngine;
using WolfArena.Core.Rules.Motion;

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
            }
            else
            {
                bot.Body = FighterCapsule.Add(go.transform, "Greybox bot", BodyColor);
            }
            bot.InitCombat();
            bot.ShowStance();
            return made;
        }

        /// <summary>The drawn body as the movement state has it now: facing the aim (rotation.y = aim_yaw), the stance's shape.</summary>
        protected void ShowBodyNow()
        {
            FaceAim();
            ShowStance();
        }
    }
}
