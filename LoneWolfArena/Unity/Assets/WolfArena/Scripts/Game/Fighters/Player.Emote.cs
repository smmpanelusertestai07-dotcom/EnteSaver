// The player's own emotes (not in the Godot game): he asks for one (the HUD's wheel) and makes it as soon as he stands still
// with nothing in the way; whatever he does next ends it at once (CharacterModel.EmoteFits for what his body does, here for
// what his thumbs do). His body stays where it is, faces where it faced and can be hit as it could.
using System;
using WolfArena.Core.Rules.Character;
using MotionStance = WolfArena.Core.Rules.Motion.Stance;

namespace WolfArena.Game
{
    public sealed partial class Player
    {
        EmoteLook emoteLook;
        int emoteNext = Emotes.None;                // asked for, not begun yet
        double emoteAsked = double.NegativeInfinity, emoteBegan = double.NegativeInfinity;

        /// <summary>One of his has begun (Emotes.Wave ...).</summary>
        public event Action<int> EmoteBegan;

        /// <summary>Whether he has any: his body and the keys of the moves are there.</summary>
        public bool EmotesOn => model != null && CharacterModel.EmoteKeys() != null;

        /// <summary>The emote he makes, Emotes.None without one.</summary>
        public int Emote => model != null ? model.Emote : Emotes.None;

        /// <summary>
        /// He makes emote `e`: at once, or within EMOTE_WAIT once his last step is done and his last one is Emotes.GAP old. From a
        /// crouch he stands up for it. False: not now (he runs, shoots, reloads, heals, lies, is in the air or down).
        /// </summary>
        public bool PlayEmote(int e)
        {
            if (!Emotes.Known(e) || model == null || !HandsFree() || motion.Stance == MotionStance.Prone)
                return false;
            if (motion.Stance == MotionStance.Crouch && !ToggleCrouch())
                return false;                       // (no room to stand)
            stay.Drop();
            emoteNext = e;
            emoteAsked = Clock();
            EmoteTick();
            return true;
        }

        /// <summary>His emote is over, and none is waited for.</summary>
        public void EndEmote()
        {
            emoteNext = Emotes.None;
            model?.EndEmote();
        }

        // no thumb and no hand of his does anything else
        bool HandsFree() => motion.Alive && !motion.Knocked && !motion.Reviving && motion.OnFloor && !StickMoves() && !ActsAlongAim()
            && !motion.Healing && !Reloading && !VictoryCam;

        // each physics tick, after his body's: the one asked for begins, the one he makes ends with what he does
        void EmoteTick()
        {
            if (model == null || (emoteNext == Emotes.None && model.Emote == Emotes.None))
                return;
            bool free = HandsFree() && motion.Stance == MotionStance.Stand;
            if (!free)
            {
                EndEmote();
                return;
            }
            if (emoteNext == Emotes.None)
                return;
            double now = Clock();
            if (now - emoteBegan >= Emotes.GAP && model.PlayEmote(emoteNext))
            {
                emoteBegan = now;
                int e = emoteNext;
                emoteNext = Emotes.None;
                EmoteBegan?.Invoke(e);
            }
            else if (now - Math.Max(emoteAsked, emoteBegan + Emotes.GAP) > Emotes.WAIT)
                emoteNext = Emotes.None;
        }
    }
}
