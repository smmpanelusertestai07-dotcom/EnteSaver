// sp-voice lane (Unity only, no Godot source): the motion of the speaking indicator, engine-free. An owner change
// (17 Dec): whoever talks on voice must SHOW it, with a vibration-like look. The Godot game marks a talker by colour
// alone (voice_buttons.gd SpeakingMark's three bars and draw_mic's yellow while NetVoice.speaking(id): within
// SPEAKING_MS of their last frame); the views keep that mark as ported and add this on top:
// the talker's mic, plate or picture shakes lightly like a phone buzzing on a table, with sound rings pulsing out of
// it, both in time with the voice's level, and it settles SETTLE_S after the voice stops. Shape and motion carry it, not
// colour alone (colour-blind players). With Android's animation scale at 0 (`calm`) nothing moves: a steady glow ring
// shows instead. A muted player never shows it. Purely visual: nothing here ever asks the phone to vibrate.
// One TalkPulse per shown player; Step runs every frame while it shows and allocates nothing (TalkPulseTests). The views
// read the voice through IVoiceLevels (below): NetVoice.TalkLevel, TalkHeld and MutedThisSession.
using System;

namespace WolfArena.Core.Rules.Net
{
    /// <summary>
    /// The speaking indicator of one player: how strongly it shows (Strength, Show) from the voice's level frame by frame,
    /// and the look's numbers at this moment (Shake, Tilt, Ring, Glow) for the view to draw. Plain numbers, no engine.
    /// </summary>
    public sealed class TalkPulse
    {
        /// <summary>The voice threshold: NetVoice.GATE_OPEN (net_voice.gd), the RMS of a 100 ms frame that opens the
        /// open microphone. A level from it counts as talking.</summary>
        public const double THRESHOLD = 0.02;

        /// <summary>The level that shows at full strength: the MIC TEST meter's full scale (voice_buttons.gd LevelMeter:
        /// level / 0.25).</summary>
        public const double FULL = 0.25;

        /// <summary>The owner: the indicator settles this long after the voice stops (s).</summary>
        public const double SETTLE_S = 0.3;

        /// <summary>The strength rises to a louder level with this time constant (s): a word shows at once.</summary>
        public const double ATTACK_S = 0.04;

        /// <summary>... and falls to a quieter one with this one (s): syllables do not flicker.</summary>
        public const double RELEASE_S = 0.12;

        /// <summary>PUSH TO TALK held: at least this strength (the microphone sends, even while the player is silent).</summary>
        public const double HELD_FLOOR = 0.35;

        /// <summary>A view without the voice's level (a stand-in) shows a talker at this level while NetVoice.speaking.</summary>
        public const double FALLBACK_LEVEL = 0.1;

        /// <summary>The shake's reach at full strength (px at the view's base size): light, a phone buzzing.</summary>
        public const double SHAKE_PX = 2.5;

        /// <summary>The shake's tilt at full strength (degrees): views that can turn an element add it.</summary>
        public const double TILT_DEG = 4.0;

        /// <summary>The buzz: three sines at these rates (Hz; not multiples of each other, so it never looks like a
        /// slow swing).</summary>
        public const double BUZZ_X_HZ = 17.0;
        public const double BUZZ_Y_HZ = 23.0;
        public const double BUZZ_TILT_HZ = 13.0;

        /// <summary>Sound rings at once, evenly spaced in time, each living RING_S from the icon's edge outwards.</summary>
        public const int RINGS = 2;
        public const double RING_S = 0.8;

        /// <summary>A ring grows from the icon's radius to (1 + RING_GROW) times it.</summary>
        public const double RING_GROW = 0.9;

        /// <summary>Calm (Android's animation scale 0): the steady glow ring's place (times the icon's radius) and alpha.</summary>
        public const double CALM_RING = 1.35;
        public const double CALM_GLOW = 0.55;

        const double TAU = 6.2831853071795864769252867666;

        double strength;     // 0..1: the voice's level, smoothed (attack, release)
        double hold;         // s of SETTLE_S left after the voice stopped
        double show;         // 0..1: 1 while talking, then down to 0 over SETTLE_S
        double time;         // s the look has run (its sines and rings)
        bool talking;

        /// <summary>0..1: the voice's level as the look shows it (smoothed; 0 when muted).</summary>
        public double Strength => strength;

        /// <summary>0..1: how much the indicator shows: 1 while the player talks, then down to 0 over SETTLE_S.</summary>
        public double Show => show;

        /// <summary>The player talks this frame (the level at the threshold or more, or PUSH TO TALK held; never muted).</summary>
        public bool Talking => talking;

        /// <summary>The indicator shows (talking, or settling): the view draws it and runs it every frame.</summary>
        public bool Active => show > 0.0;

        /// <summary>The seconds the look has run (tests, and views that pace something of their own by it).</summary>
        public double Time => time;

        /// <summary>
        /// The level a view gives Step: the voice's level when it has one (`level` 0 or more), else, for a stand-in voice
        /// that only says who speaks (NetVoice.speaking), FALLBACK_LEVEL while `speaking`.
        /// </summary>
        public static double LevelOr(double level, bool speaking)
        {
            if (level >= 0.0)
                return level;
            return speaking ? FALLBACK_LEVEL : 0.0;
        }

        /// <summary>
        /// The strength a level shows at, before smoothing: the square root of level / FULL, 0 to 1 (an ordinary voice,
        /// RMS 0.05 to 0.1, shakes visibly: 0.45 to 0.63); 0 below THRESHOLD; HELD_FLOOR at least while TALK is held.
        /// </summary>
        public static double Target(double level, bool held)
        {
            double k = level >= THRESHOLD && !double.IsNaN(level) ? Math.Sqrt(Math.Min(level / FULL, 1.0)) : 0.0;
            return held ? Math.Max(k, HELD_FLOOR) : k;
        }

        /// <summary>
        /// One frame of `dt` seconds with the voice's `level` (0..1 RMS, 0: silent or not heard), PUSH TO TALK `held`
        /// (this phone's own TALK) and `muted` (muted here or blocked: shown at once as not talking, nothing settles).
        /// </summary>
        public void Step(double dt, double level, bool held, bool muted)
        {
            if (double.IsNaN(dt) || dt < 0.0)
                dt = 0.0;
            if (muted)
            {
                Reset();
                return;
            }
            talking = held || (level >= THRESHOLD && !double.IsNaN(level));
            double target = Target(level, held);
            double tau = target > strength ? ATTACK_S : RELEASE_S;
            strength += (target - strength) * (1.0 - Math.Exp(-dt / tau));
            if (strength < 0.0005)
                strength = 0.0;
            if (talking)
            {
                hold = SETTLE_S;
                show = 1.0;
            }
            else
            {
                hold -= dt;
                if (hold < 1e-9)
                    hold = 0.0;                   // (SETTLE_S of frame times summed: settled, whatever the rounding)
                show = hold / SETTLE_S;
            }
            if (show > 0.0)
                time += dt;
            else
                strength = 0.0;
        }

        /// <summary>Not talking, nothing showing (a player muted, a view shown afresh).</summary>
        public void Reset()
        {
            strength = 0.0;
            hold = 0.0;
            show = 0.0;
            talking = false;
        }

        /// <summary>How far the shake moves the view now (px at its base size; 0, 0 when calm or not showing).</summary>
        public void Shake(bool calm, out double x, out double y)
        {
            if (calm || show <= 0.0)
            {
                x = 0.0;
                y = 0.0;
                return;
            }
            double a = SHAKE_PX * strength * show;
            x = a * (0.75 * Math.Sin(TAU * BUZZ_X_HZ * time) + 0.25 * Math.Sin(TAU * BUZZ_Y_HZ * 1.7 * time + 0.9));
            y = a * 0.5 * Math.Sin(TAU * BUZZ_Y_HZ * time + 1.3);
        }

        /// <summary>The shake's tilt now (degrees; 0 when calm or not showing).</summary>
        public double Tilt(bool calm)
        {
            if (calm || show <= 0.0)
                return 0.0;
            return TILT_DEG * strength * show * Math.Sin(TAU * BUZZ_TILT_HZ * time + 0.4);
        }

        /// <summary>
        /// Sound ring `k` (0 to RINGS - 1) now: `grow` 0..1 (its radius is the icon's times 1 + RING_GROW * grow) and its
        /// `alpha` 0..1 (fading as it grows, brighter with a louder voice). Calm: ring 0 stands still at CALM_RING (grow
        /// fixed) with the steady CALM_GLOW while the indicator shows; the others are not drawn (alpha 0).
        /// </summary>
        public void Ring(int k, bool calm, out double grow, out double alpha)
        {
            if (show <= 0.0 || k < 0 || k >= RINGS)
            {
                grow = 0.0;
                alpha = 0.0;
                return;
            }
            if (calm)
            {
                grow = (CALM_RING - 1.0) / RING_GROW;
                alpha = k == 0 ? CALM_GLOW : 0.0;
                return;
            }
            double p = time / RING_S + (double)k / RINGS;
            p -= Math.Floor(p);
            grow = p;
            alpha = (1.0 - p) * (0.35 + 0.65 * strength) * show;
        }

        /// <summary>A soft disc behind the icon: calm, the steady CALM_GLOW * 0.5 while it shows; else it follows the
        /// voice (0.3 at full strength).</summary>
        public double Glow(bool calm)
        {
            if (show <= 0.0)
                return 0.0;
            return calm ? CALM_GLOW * 0.5 : 0.3 * strength * show;
        }
    }

    /// <summary>
    /// The voice as the speaking indicator reads it, besides who speaks (NetVoice.speaking): the level each player's voice
    /// plays at here and this phone's PUSH TO TALK. The views' voice links offer it (the screens' HubVoice, the HUD's hub
    /// view); a stand-in without it shows a talker at TalkPulse.FALLBACK_LEVEL. Asked every frame: nothing allocates.
    /// </summary>
    public interface IVoiceLevels
    {
        /// <summary>NetVoice.TalkLevel(id): 0..1 RMS; 0 when silent, not heard or muted (NetVoice.ME: this phone's own voice
        /// going out, or the MIC TEST).</summary>
        double TalkLevel(string id);

        /// <summary>NetVoice.TalkHeld: this phone's TALK (PUSH TO TALK) held while the microphone runs.</summary>
        bool TalkHeld { get; }

        /// <summary>NetVoice.MutedThisSession(id): muted here with a MUTE button (a blocked player's voice never plays; the
        /// screens show that from their own IsMuted).</summary>
        bool MutedHere(string id);
    }
}
