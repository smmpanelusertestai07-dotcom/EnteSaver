// The camera while its player makes an emote (not in the Godot game): it goes slowly round him to where his face is, and from
// the first touch on the view it is the thumb's, all the way round him. Only the view turns: his aim stays where it was, so a
// shot or a step finds everything as it left it. For the player here (Player.Emote.cs) and online (MatchControls) alike.
using System;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    public struct EmoteLook
    {
        /// <summary>How far round him it goes (radians; past his right side, over which the camera hangs), and how far down it looks.</summary>
        public const float ROUND = 2.62f, DOWN = 0.12f;

        /// <summary>How long it takes for most of the way (s), and how fast it comes back behind him (1/s) while he stands.</summary>
        public const float SLOW_S = 0.5f, BACK_RATE = 5f;

        bool on, back, held;
        float rateX, rateY;

        /// <summary>He makes one: a drag on the view turns the camera round him, not his aim.</summary>
        public bool On => on;

        /// <summary>0: behind the shoulder as ever, 1: round at his front. The camera's place goes to the middle with it.</summary>
        public static float Share(in EmoteLook look, Vector2 free) =>
            look.on || look.back ? Mathf.Clamp01(Mathf.Abs((float)GMath.Wrapf(free.x, -Math.PI, Math.PI)) / ROUND) : 0f;

        /// <summary>The thumb is on the view: from here on the camera is where it puts it.</summary>
        public void Take() => held = true;

        /// <summary>At once behind him (a shot, a sight: the free look is set to nothing with it).</summary>
        public void Drop() => on = back = held = false;

        /// <summary>
        /// One frame: `free` is the free look's turn off the aim (yaw to his left, pitch up), `aimPitch` the aim's own. True:
        /// it moved `free` here, and nothing else of the look does this frame.
        /// </summary>
        public bool Frame(ref Vector2 free, double aimPitch, bool emoting, bool moves, float delta)
        {
            if (emoting && !on)
            {
                on = true;
                back = held = false;
                rateX = rateY = 0f;
                free.x = (float)GMath.Wrapf(free.x, -Math.PI, Math.PI);
            }
            else if (!emoting && on)
            {
                on = held = false;
                back = true;
                free.x = (float)GMath.Wrapf(free.x, -Math.PI, Math.PI);
            }
            if (on)
            {
                if (!held && delta > 0f)
                {
                    free.x = Mathf.SmoothDamp(free.x, ROUND, ref rateX, SLOW_S, float.PositiveInfinity, delta);
                    free.y = Mathf.SmoothDamp(free.y, -DOWN - (float)aimPitch, ref rateY, SLOW_S, float.PositiveInfinity, delta);
                }
                return true;
            }
            back &= !moves && free.sqrMagnitude > 0.005f * 0.005f;      // (he goes somewhere: the free look's own quick way back)
            if (back)
                free *= Mathf.Exp(-BACK_RATE * delta);
            return back;
        }
    }
}
