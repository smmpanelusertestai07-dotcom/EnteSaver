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
        /// Bot.Create(parent, world) for a fighter that stands in for the bot (arena.gd: `RemoteFighter.new() if online
        /// else Bot.new()`): the same "Bot" object on Layers.Body under `parent` moving through `world`, the capsule in
        /// the other side's colour, the kit and the hit zones. (Whatever Bot.Create sets up for the bot's brain is not
        /// made here: the brain does not run for a T.) TODO(chars): main's Bot.Create draws the character model
        /// (CharacterModel.Create with the bundle, SetLoadout with the gun's model) where this draws the capsule; this
        /// follows it once the model is in this branch (arena.gd _spawn_fighters: the other phone's fighter wears its
        /// player's bundle, Game.session.opponent.bundle: STEP 2).
        /// </summary>
        protected static T CreateAs<T>(Transform parent, MotionWorld world) where T : Bot
        {
            if (world == null)
                throw new ArgumentNullException(nameof(world));
            var go = new GameObject("Bot") { layer = Layers.Body };
            go.transform.SetParent(parent, false);
            T made = go.AddComponent<T>();
            Bot bot = made;
            bot.world = world;
            bot.motion = FighterMotion.Spawn(GodotSpace.ToGodot(go.transform.localPosition), 0.0, world);
            bot.Body = FighterCapsule.Add(go.transform, "Greybox bot", BodyColor);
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
