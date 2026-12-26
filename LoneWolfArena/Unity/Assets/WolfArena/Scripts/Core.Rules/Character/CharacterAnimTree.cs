// Chars lane: character_model.gd _build_tree()'s AnimationTree, evaluated as Godot 4.7's AnimationTree evaluates it
// (scene/animation: AnimationNodeAnimation, Blend2, TimeScale, TimeSeek, OneShot, BlendSpace2D / 1D with sync, the
// filters), engine-free. Each frame Process() gives every clip of the tree its time and its weight, and every layer
// its weight; the Unity CharacterModel plays them through a Playables graph:
//   - layer 0, the base: the full-body clips (the stance spaces, the sprint, the jump, the full-body one-shots
//     jump_land and prone_up), their weights the products of the blends above them (summing to 1);
//   - layers 1.., each a filtered node of the chain over the base, in the tree's order: the carry, the fists, the
//     heal, then the one-shots reload, throw, pump, swap, punch_r, punch_l, hit_react; a filtered Blend2 or OneShot
//     of Godot (its filtered tracks lerp(main, input, amount), the rest main's) is an override layer with the
//     filter's bones as its mask, the node's amount as its weight.
// Times follow Godot exactly: a blend space with sync runs every point (weight 0 too); an input of a Blend2 or a
// OneShot's main input whose track weights are all zero is frozen (Godot processes it with delta 0); a TimeScale
// scales the delta below it; a OneShot fades in and out as AnimationNodeOneShot does.
// Ported from the Godot Engine (AnimationNodeAnimation::_process, AnimationNodeOneShot::_process,
// NodeTimeInfo::get_remain and the blend and filter rules of AnimationNode::_blend_node: scene/animation/
// animation_blend_tree.cpp, animation_tree.cpp and animation_tree.h), MIT: Copyright (c) 2014-present Godot Engine
// contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel Manzur. The notice ships with the game
// (Assets/WolfArena/Licences.txt, "Godot Engine").
using System;

namespace WolfArena.Core.Rules.Character
{
    public sealed class CharacterAnimTree
    {
        // ---------------------------------------------------------------- the clips (the tree's animation nodes)

        public const int Idle = 0, CarryIdle = 1, RunFwd = 2, RunBack = 3, RunLeft = 4, RunRight = 5, Sprint = 6,
            CrouchIdle = 7, CrouchMove = 8, ProneIdle = 9, ProneMove = 10, JumpAir = 11, JumpLand = 12, ProneUp = 13,
            CarryA = 14, CarryB = 15, FistsA = 16, FistsB = 17, FistsRest = 18, Heal = 19,
            Reload = 20, Throw = 21, Pump = 22, Swap = 23, PunchR = 24, PunchL = 25, HitReact = 26;
        public const int ClipCount = 27;

        /// The clip each animation node plays (character_model.gd names; the runs are the runx_* cycles, which the
        /// clips have). The crouch space's four moving points all play crouch_fwd, always at the same time: one clip
        /// here, with their summed weight.
        public static readonly string[] ClipNames =
        {
            "idle", "carry_idle", "runx_fwd", "runx_back", "runx_left", "runx_right", "sprint_fwd",
            "crouch_idle", "crouch_fwd", "prone_idle", "prone_fwd", "jump_air", "jump_land", "prone_up",
            "carry_run_a", "carry_run_b", "fists_run_a", "fists_run_b", "fists_idle", "heal",
            "reload", "throw", "pump", "swap", "punch_r", "punch_l", "hit_react",
        };

        /// The clip a node plays in the app: Godot's, but for the carry's arms, which are the aim's here: both hands round the
        /// gun and the fingers closed on it under every gait (CharacterModel.Moves.cs bends them to where the gun is).
        public static string Played(int clip) => clip == CarryA || clip == CarryB ? ClipNames[Idle] : ClipNames[clip];

        /// character_model.gd LOOP_ANIMS: these loop (LOOP_LINEAR); every other clip plays once and holds its end.
        public static readonly string[] LoopAnims =
        {
            "idle", "run_fwd", "run_back", "run_left", "run_right", "crouch_idle", "crouch_fwd", "lobby_idle",
            "victory", "heal", "prone_idle", "prone_fwd", "runx_fwd", "runx_back", "runx_left", "runx_right",
            "carry_idle", "sprint_fwd", "victory_pose", "lobby_stance",
        };

        /// The clips' lengths in the character's GLBs (30 frames a second), until SetClipLength gives the imported ones.
        public static readonly double[] DefaultLengths =
        {
            2.0, 2.0, 18 / 30.0, 18 / 30.0, 18 / 30.0, 18 / 30.0, 19 / 30.0,
            2.0, 1.0, 2.0, 1.2, 0.9, 0.4, 1.0,
            1 / 30.0, 1 / 30.0, 1 / 30.0, 1 / 30.0, 1 / 30.0, 1.2,
            2.0, 0.9, 14 / 30.0, 0.5, 13 / 30.0, 13 / 30.0, 10 / 30.0,
        };

        // ---------------------------------------------------------------- the layers

        public const int LayerBase = 0, LayerCarry = 1, LayerFists = 2, LayerHeal = 3, LayerReload = 4, LayerThrow = 5,
            LayerPump = 6, LayerSwap = 7, LayerPunchR = 8, LayerPunchL = 9, LayerHitReact = 10;
        public const int LayerCount = 11;

        /// The layer each clip plays on.
        public static readonly int[] ClipLayer =
        {
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            LayerCarry, LayerCarry, LayerFists, LayerFists, LayerFists, LayerHeal,
            LayerReload, LayerThrow, LayerPump, LayerSwap, LayerPunchR, LayerPunchL, LayerHitReact,
        };

        /// character_model.gd's filters.
        public static readonly string[] UpperBones =
        {
            "spine_01", "spine_02", "spine_03", "neck_01", "head", "clavicle_l", "clavicle_r",
            "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r", "hand_l", "hand_r",
        };
        public static readonly string[] ArmOnlyBones = { "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l" };
        public static readonly string[] FistBones = { "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r", "hand_l", "hand_r" };
        public static readonly string[] CarryBones =
        {
            "clavicle_l", "clavicle_r", "upperarm_l", "upperarm_r", "lowerarm_l", "lowerarm_r", "hand_l", "hand_r",
        };
        static readonly string[] Fingers = { "thumb", "index", "middle", "ring", "pinky" };

        /// The bones a layer's filter passes (its mask): character_model.gd _filter, the fingers of each hand in the
        /// list with it. The base has none (it plays every bone). Allocates: for setting up only.
        public static string[] LayerBones(int layer)
        {
            string[] bones;
            switch (layer)
            {
                case LayerBase: return new string[0];
                case LayerCarry: bones = CarryBones; break;
                case LayerFists: bones = FistBones; break;
                case LayerPump: bones = ArmOnlyBones; break;
                default: bones = UpperBones; break;
            }
            var list = new System.Collections.Generic.List<string>(bones);
            foreach (string side in new[] { "l", "r" })
            {
                if (Array.IndexOf(bones, "hand_" + side) < 0)
                    continue;
                foreach (string f in Fingers)
                    for (int k = 1; k <= 3; k++)
                        list.Add(f + "_0" + k.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_" + side);
            }
            return list.ToArray();
        }

        // ---------------------------------------------------------------- the one-shots

        public const int ShotJumpLand = 0, ShotProneUp = 1, ShotReload = 2, ShotThrow = 3, ShotPump = 4, ShotSwap = 5,
            ShotPunchR = 6, ShotPunchL = 7, ShotHitReact = 8;
        public const int ShotCount = 9;
        static readonly int[] ShotClip = { JumpLand, ProneUp, Reload, Throw, Pump, Swap, PunchR, PunchL, HitReact };
        // fadein_time / fadeout_time: the landing 0.05 / 0.15, the stand-up 0.12 / 0.25, the quick ones (hit_react,
        // punch_*) 0.04 / 0.12, the rest 0.12 / 0.18
        static readonly double[] ShotFadeIn = { 0.05, 0.12, 0.12, 0.12, 0.12, 0.12, 0.04, 0.04, 0.04 };
        static readonly double[] ShotFadeOut = { 0.15, 0.25, 0.18, 0.18, 0.18, 0.18, 0.12, 0.12, 0.12 };
        // filter groups (Tracks bits): none (full body) for the landing and the stand-up, the left arm for pump
        static readonly int[] ShotMask = { 0, 0, MaskUpper, MaskUpper, MaskArmOnly, MaskUpper, MaskUpper, MaskUpper, MaskUpper };

        const int RequestNone = 0, RequestFire = 1, RequestAbort = 2, RequestFadeOut = 3, RequestLeave = 4;

        // ---------------------------------------------------------------- parameters (the tree's, by Godot name)

        public GVec2 LocoPosition;        // parameters/loco/blend_position
        public GVec2 CrouchPosition;      // parameters/crouch/blend_position
        public double PronePosition;      // parameters/prone/blend_position
        public double CrouchBlend;        // parameters/crouch_blend/blend_amount
        public double ProneBlend;         // parameters/prone_blend/blend_amount
        public double AirBlend;           // parameters/air_blend/blend_amount
        public double IdleCarry;          // parameters/loco/idle/carry/blend_amount
        public double SprintBlend;        // parameters/sprint_blend/blend_amount
        public double CarryBlend;         // parameters/carry_blend/blend_amount
        public double CarrySwing;         // parameters/carry_swing/blend_amount
        public double FistsBlend;         // parameters/fists_blend/blend_amount
        public double FistsMove;          // parameters/fists_move/blend_amount
        public double FistsSwing;         // parameters/fists_swing/blend_amount
        public double HealBlend;          // parameters/heal_blend/blend_amount
        public double LocoScale = 1.0;    // parameters/loco_ts/scale
        public double CrouchScale = 1.0;  // parameters/crouch_ts/scale
        public double ProneScale = 1.0;   // parameters/prone_ts/scale
        public double SprintScale = 1.0;  // parameters/sprint_ts/scale
        public double JumpScale = 1.0;    // how fast the jump's clip goes (the Godot game's: as it is)
        /// parameters/<action>_ts/scale of the one-shots (by shot; the Godot game's landing and stand-up have none).
        public readonly double[] ShotScale = { 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0, 1.0 };

        // ---------------------------------------------------------------- state

        readonly double[] length = new double[ClipCount];
        readonly bool[] loops = new bool[ClipCount];
        readonly double[] time = new double[ClipCount];
        readonly double[] clipDelta = new double[ClipCount];   // the animation node's last NodeTimeInfo delta
        readonly float[] weight = new float[ClipCount];
        readonly float[] layerWeight = new float[LayerCount];
        readonly float[] points2 = new float[5];
        readonly float[] points1 = new float[2];
        static readonly float[] PronePoints = { 0f, 1f };

        readonly int[] request = new int[ShotCount];
        readonly bool[] active = new bool[ShotCount];
        readonly bool[] internalActive = new bool[ShotCount];
        readonly double[] fadeInRemaining = new double[ShotCount];
        readonly double[] fadeOutRemaining = new double[ShotCount];
        double jumpSeek = -1.0;
        bool started;

        public CharacterAnimTree()
        {
            for (int i = 0; i < ClipCount; i++)
            {
                length[i] = DefaultLengths[i];
                loops[i] = Array.IndexOf(LoopAnims, ClipNames[i]) >= 0;
            }
        }

        /// The length (s) of the clip a node plays (the imported clip's; with a clip missing, the idle's, which
        /// character_model.gd _anim_node plays instead).
        public void SetClipLength(int clip, double seconds) => length[clip] = seconds;

        public double ClipLength(int clip) => length[clip];

        /// Whether a clip loops (LOOP_ANIMS).
        public bool Loops(int clip) => loops[clip];

        /// Where the clip is (s), after the last Process().
        public double ClipTime(int clip) => time[clip];

        /// The run's legs, whichever way they go, go on from this share of their cycle (the left foot lands at 0, the right one at 0.5).
        public void LegsFrom(double share)
        {
            for (int clip = RunFwd; clip <= RunRight; clip++)
                time[clip] = share * length[clip];
        }

        /// The sprint's legs in step with the run's: the ones that are not seen take the others' place in the cycle, so that the
        /// first step of a sprint is the run's next one. (In the Godot game each went on from where it was left.)
        public void KeepStep()
        {
            if (weight[Sprint] <= 0f)
                time[Sprint] = time[RunFwd] / length[RunFwd] * length[Sprint];
            else if (SprintBlend >= 1.0)
                LegsFrom(time[Sprint] / length[Sprint]);
        }

        /// The clip's weight in its layer: in the base, its share of the whole pose (the base's sum to 1); in a layer,
        /// its share of the layer.
        public float ClipWeight(int clip) => weight[clip];

        /// The layer's weight over the layers below it, on its mask's bones (the base: 1).
        public float LayerWeight(int layer) => layerWeight[layer];

        /// parameters/<shot>_shot/request = ONE_SHOT_REQUEST_FIRE.
        public void Fire(int shot) => request[shot] = RequestFire;

        /// parameters/<shot>_shot/request = ONE_SHOT_REQUEST_FADE_OUT.
        public void FadeOut(int shot) => request[shot] = RequestFadeOut;

        /// FadeOut from as far in as the shot has come. (Godot's begins at the whole of it: one that was still coming in stood
        /// there whole in one picture.)
        public void Leave(int shot) => request[shot] = RequestLeave;

        /// parameters/jump_seek/seek_request.
        public void SeekJump(double seconds) => jumpSeek = seconds;

        /// tree.active = true after a clip outside the tree (revive): AnimationTree._set_active starts it again, so its
        /// next process seeks every clip to its start, as the first one does.
        public void Restart() => started = false;

        /// No one-shot plays or is asked for any more (a new round: one that a death broke off would start over with the tree).
        public void DropShots()
        {
            for (int s = 0; s < ShotCount; s++)
            {
                request[s] = RequestNone;
                active[s] = internalActive[s] = false;
                fadeInRemaining[s] = fadeOutRemaining[s] = 0.0;
            }
            jumpSeek = -1.0;
        }

        /// parameters/<shot>_shot/active: the shot plays (fading out too).
        public bool ShotActive(int shot) => active[shot];

        /// The one-shot's internal_active, fade_in_remaining and fade_out_remaining (Godot's parameters of the node).
        public bool ShotInternalActive(int shot) => internalActive[shot];
        public double ShotFadeInRemaining(int shot) => fadeInRemaining[shot];
        public double ShotFadeOutRemaining(int shot) => fadeOutRemaining[shot];

        /// One frame of the tree (AnimationTree's process, `delta` s). The first one seeks every clip to its start, as
        /// the tree's first process after it is activated does.
        public void Process(double delta)
        {
            bool seek = !started;
            started = true;
            Array.Clear(weight, 0, ClipCount);
            Array.Clear(layerWeight, 0, LayerCount);
            layerWeight[LayerBase] = 1f;
            Tracks w = Tracks.One;
            double d = delta;
            float share = 1f;
            // the chain from the output down: the upper-body one-shots (the last one added is the outermost) ...
            for (int s = ShotHitReact; s >= ShotReload; s--)
                OneShot(s, ref w, ref d, ref share, ref seek);
            // ... the heal, the fists and the carry (filtered Blend2s) ...
            Tracks side = Filtered(LayerHeal, MaskUpper, HealBlend, ref w, ref d, seek, out double sd);
            Leaf(Heal, sd, seek, 0.0);
            weight[Heal] = 1f;
            side = Filtered(LayerFists, MaskFists, FistsBlend, ref w, ref d, seek, out sd);
            FistsSide(side, sd, seek);
            side = Filtered(LayerCarry, MaskCarry, CarryBlend, ref w, ref d, seek, out sd);
            Blend2Leaves(CarryA, CarryB, CarrySwing, side, sd, seek, 1f);
            // ... the full-body one-shots, then the stance layers
            OneShot(ShotProneUp, ref w, ref d, ref share, ref seek);
            OneShot(ShotJumpLand, ref w, ref d, ref share, ref seek);
            Base(w, d, share, seek);
        }

        // ---------------------------------------------------------------- the nodes

        /// A filtered Blend2 (carry_blend, fists_blend, heal_blend): input 0 FILTER_BLEND with 1 - amount, input 1
        /// FILTER_PASS with amount, no sync. Gives the second input's tracks and delta; `w` and `d` become the first's.
        Tracks Filtered(int layer, int mask, double amount, ref Tracks w, ref double d, bool seek, out double sideDelta)
        {
            float a = (float)amount;
            Tracks side = w.Pass(mask, a);
            sideDelta = Frozen(side, seek) ? 0.0 : d;
            Tracks main = w.Blend(mask, 1f - a);
            d = Frozen(main, seek) ? 0.0 : d;
            w = main;
            layerWeight[layer] = a;
            return side;
        }

        /// fists_move (fists_rest | fists_swing (fists_a | fists_b)): Blend2s without sync.
        void FistsSide(Tracks w, double d, bool seek)
        {
            float m = (float)FistsMove;
            Tracks rest = w.Scaled(1f - m);
            Leaf(FistsRest, Frozen(rest, seek) ? 0.0 : d, seek, 0.0);
            weight[FistsRest] = 1f - m;
            Tracks swing = w.Scaled(m);
            Blend2Leaves(FistsA, FistsB, FistsSwing, swing, Frozen(swing, seek) ? 0.0 : d, seek, m);
        }

        /// An unfiltered Blend2 without sync of two clips; `scale` is the weight above it within the layer.
        void Blend2Leaves(int a, int b, double amount, Tracks w, double d, bool seek, float scale)
        {
            float k = (float)amount;
            Leaf(a, Frozen(w.Scaled(1f - k), seek) ? 0.0 : d, seek, 0.0);
            Leaf(b, Frozen(w.Scaled(k), seek) ? 0.0 : d, seek, 0.0);
            weight[a] += scale * (1f - k);
            weight[b] += scale * k;
        }

        /// AnimationNodeOneShot::_process (Godot 4.7; no auto restart, no abort on reset, MIX_MODE_BLEND, linear fades).
        /// `w`, `d` and `seek` become its main input's; a full-body shot also scales the base's `share` by its main
        /// input's weight.
        void OneShot(int s, ref Tracks w, ref double d, ref float share, ref bool seek)
        {
            int req = request[s];
            request[s] = RequestNone;
            bool curActive = active[s];
            bool curInternal = internalActive[s];
            double fadeInRem = fadeInRemaining[s];
            double fadeOutRem = fadeOutRemaining[s];
            double fadeIn = ShotFadeIn[s], fadeOut = ShotFadeOut[s];
            bool isShooting = true;
            bool isFadingOut = curActive && !curInternal;
            double absDelta = Math.Abs(d);
            bool doStart = req == RequestFire;
            bool isAbort = req == RequestAbort;
            if (seek)
            {
                // is_reset (the tree's seek to 0)
                if (!doStart && isFadingOut)
                    isAbort = true;
                if (curInternal)
                    doStart = true;
            }
            if (isAbort)
            {
                internalActive[s] = false;
                active[s] = false;
                fadeOutRemaining[s] = 0.0;
                isShooting = false;
            }
            else if ((req == RequestFadeOut || req == RequestLeave) && !isFadingOut)
            {
                if (curActive)
                {
                    isFadingOut = true;
                    fadeOutRem = req == RequestLeave ? fadeOut * (1.0 - fadeInRem / fadeIn) : fadeOut;
                    fadeInRem = 0.0;
                }
                else
                {
                    isShooting = false;
                }
                internalActive[s] = false;
            }
            else if (!doStart && !curActive)
            {
                isShooting = false;
            }
            int clip = ShotClip[s];
            int layer = ClipLayer[clip];
            if (!isShooting)
            {
                // the main input alone, with weight 1 (FILTER_IGNORE): the tracks pass as they are
                if (Frozen(w, seek))
                    d = 0.0;
                return;
            }
            if (doStart)
            {
                if (!curInternal)
                    fadeInRem = fadeIn;
                internalActive[s] = true;
                active[s] = true;
                isFadingOut = false;
                fadeOutRem = 0.0;
            }
            double blend = 1.0;
            bool useBlend = false;
            if (GreaterApprox(fadeInRem, 0.0))
            {
                useBlend = true;
                blend = GreaterApprox(fadeIn, 0.0) ? (fadeIn - fadeInRem) / fadeIn : 0.0;
            }
            if (isFadingOut)
            {
                useBlend = true;
                blend = GreaterApprox(fadeOut, 0.0) ? fadeOutRem / fadeOut : 0.0;
            }
            float b = (float)blend;
            int mask = ShotMask[s];
            Tracks main = mask == 0 ? w.Scaled(1f - b) : w.Blend(mask, 1f - b);
            // (pi.seeked &= use_blend: the main input seeks only while the shot blends with it)
            bool mainSeek = seek && useBlend;
            double mainDelta = Frozen(main, mainSeek) ? 0.0 : d;
            // the shot: weight `blend` (CMP_EPSILON at 0, so its first key counts), FILTER_PASS, sync
            float sw = IsZero(b) ? (float)GMath.CMP_EPSILON : b;
            double scale = ShotScale[s];
            if (doStart)
                Leaf(clip, d, true, 0.0);
            else if (seek)
                Leaf(clip, d, true, time[clip]);
            else
                Leaf(clip, d * scale, false, 0.0);
            double osRemain = Remain(clip);
            if (LessOrEqualApprox(fadeInRem, 0.0) && !doStart && !isFadingOut)
            {
                // (the shot's remaining time in this node's time scale)
                double absOs = Math.Abs(clipDelta[clip]);
                double tscl = GMath.IsZeroApprox(absDelta) || GMath.IsZeroApprox(absOs) || GMath.IsEqualApprox(absDelta, absOs)
                    ? 1.0 : absDelta / absOs;
                double osRem = osRemain * tscl;
                if (LessOrEqualApprox(osRem, fadeOut))
                {
                    isFadingOut = true;
                    fadeOutRem = osRem + absDelta;
                    fadeInRem = 0.0;
                    internalActive[s] = false;
                }
            }
            if (!seek)
            {
                if (LessOrEqualApprox(osRemain, 0.0) || (isFadingOut && LessOrEqualApprox(fadeOutRem, 0.0)))
                {
                    internalActive[s] = false;
                    active[s] = false;
                }
                if (!doStart)
                    fadeInRem = Math.Max(0.0, fadeInRem - absDelta);
                fadeOutRem = Math.Max(0.0, fadeOutRem - absDelta);
            }
            fadeInRemaining[s] = fadeInRem;
            fadeOutRemaining[s] = fadeOutRem;
            if (layer == LayerBase)
            {
                weight[clip] += share * sw;
                share *= 1f - b;
            }
            else
            {
                layerWeight[layer] = sw;
                weight[clip] = 1f;
            }
            w = main;
            d = mainDelta;
            seek = mainSeek;
        }

        /// air_blend (prone_blend (crouch_blend (sprint_blend (loco_ts, sprint_ts), crouch_ts), prone_ts), jump_seek):
        /// unfiltered Blend2s without sync, the spaces with sync.
        void Base(Tracks w, double d, float share, bool seek)
        {
            // air_blend: input 1 the jump (jump_seek)
            float air = (float)AirBlend;
            Tracks wJump = w.Scaled(air);
            double dJump = Frozen(wJump, seek) ? 0.0 : seek ? d : d * JumpScale;
            if (GreaterOrEqualApprox(jumpSeek, 0.0))
            {
                Leaf(JumpAir, time[JumpAir] - jumpSeek, true, jumpSeek);
                jumpSeek = -1.0;
            }
            else
            {
                Leaf(JumpAir, dJump, seek, 0.0);
            }
            weight[JumpAir] += share * air;
            Tracks wProneBlend = w.Scaled(1f - air);
            double dProneBlend = Frozen(wProneBlend, seek) ? 0.0 : d;
            float sProneBlend = share * (1f - air);

            // prone_blend: input 1 prone_ts -> the prone space (sync: both points run)
            float prone = (float)ProneBlend;
            Tracks wProne = wProneBlend.Scaled(prone);
            double dProne = Frozen(wProne, seek) ? 0.0 : dProneBlend;
            GodotBlendSpace.Weights1D(PronePosition, PronePoints, points1);
            double dProneTs = seek ? dProne : dProne * ProneScale;
            Leaf(ProneIdle, dProneTs, seek, 0.0);
            Leaf(ProneMove, dProneTs, seek, 0.0);
            weight[ProneIdle] += sProneBlend * prone * points1[0];
            weight[ProneMove] += sProneBlend * prone * points1[1];
            Tracks wCrouchBlend = wProneBlend.Scaled(1f - prone);
            double dCrouchBlend = Frozen(wCrouchBlend, seek) ? 0.0 : dProneBlend;
            float sCrouchBlend = sProneBlend * (1f - prone);

            // crouch_blend: input 1 crouch_ts -> the crouch space (sync)
            float crouch = (float)CrouchBlend;
            Tracks wCrouch = wCrouchBlend.Scaled(crouch);
            double dCrouch = Frozen(wCrouch, seek) ? 0.0 : dCrouchBlend;
            GodotBlendSpace.Weights2D(CrouchPosition, GodotBlendSpace.Diamond, GodotBlendSpace.DiamondTriangles, points2);
            double dCrouchTs = seek ? dCrouch : dCrouch * CrouchScale;
            Leaf(CrouchIdle, dCrouchTs, seek, 0.0);
            Leaf(CrouchMove, dCrouchTs, seek, 0.0);
            float sCrouch = sCrouchBlend * crouch;
            weight[CrouchIdle] += sCrouch * points2[0];
            weight[CrouchMove] += sCrouch * (points2[1] + points2[2] + points2[3] + points2[4]);
            Tracks wStand = wCrouchBlend.Scaled(1f - crouch);
            double dStand = Frozen(wStand, seek) ? 0.0 : dCrouchBlend;
            float sStand = sCrouchBlend * (1f - crouch);

            // sprint_blend: input 1 sprint_ts -> sprint_fwd
            float sprint = (float)SprintBlend;
            Tracks wSprint = wStand.Scaled(sprint);
            double dSprint = Frozen(wSprint, seek) ? 0.0 : dStand;
            Leaf(Sprint, seek ? dSprint : dSprint * SprintScale, seek, 0.0);
            weight[Sprint] += sStand * sprint;
            Tracks wLoco = wStand.Scaled(1f - sprint);
            double dLoco = Frozen(wLoco, seek) ? 0.0 : dStand;
            float sLoco = sStand * (1f - sprint);

            // loco_ts -> the loco space (sync): its idle point is _idle_mix's Blend2 (ready | relaxed, no sync)
            GodotBlendSpace.Weights2D(LocoPosition, GodotBlendSpace.Diamond, GodotBlendSpace.DiamondTriangles, points2);
            double dLocoTs = seek ? dLoco : dLoco * LocoScale;
            Tracks wIdle = wLoco.Scaled(points2[0]);
            Blend2Leaves(Idle, CarryIdle, IdleCarry, wIdle, dLocoTs, seek, sLoco * points2[0]);
            Leaf(RunFwd, dLocoTs, seek, 0.0);
            Leaf(RunBack, dLocoTs, seek, 0.0);
            Leaf(RunLeft, dLocoTs, seek, 0.0);
            Leaf(RunRight, dLocoTs, seek, 0.0);
            weight[RunFwd] += sLoco * points2[1];
            weight[RunBack] += sLoco * points2[2];
            weight[RunLeft] += sLoco * points2[3];
            weight[RunRight] += sLoco * points2[4];
        }

        /// AnimationNodeAnimation::_process: the clip's time advanced by `delta`, or seeked to `seekTime`; looping clips
        /// wrap, the others stop at their ends.
        void Leaf(int clip, double delta, bool seeked, double seekTime)
        {
            double len = length[clip];
            double prev = time[clip];
            double cur = seeked ? seekTime : prev + delta;
            double curDelta = delta;
            if (loops[clip])
            {
                if (!GMath.IsZeroApprox(len))
                    cur = GMath.Fposmod(cur, len);
            }
            else
            {
                if (LessApprox(cur, 0.0))
                {
                    curDelta += cur;
                    cur = 0.0;
                }
                else if (GreaterApprox(cur, len))
                {
                    curDelta += cur - len;
                    cur = len;
                }
                // (ended: no progress)
                if (!GMath.IsZeroApprox(curDelta) && GreaterOrEqualApprox(prev, len))
                    curDelta = 0.0;
            }
            time[clip] = cur;
            clipDelta[clip] = curDelta;
        }

        /// NodeTimeInfo::get_remain: a looping clip never ends.
        double Remain(int clip)
        {
            if (loops[clip])
                return 1e10;
            double r = length[clip] - time[clip];
            return GMath.IsZeroApprox(r) ? 0.0 : r;
        }

        /// _blend_node: an input without sync whose track weights are all zero gets delta 0 (unless seeking).
        static bool Frozen(Tracks w, bool seek) => !seek && !w.Any();

        static bool IsZero(float x) => Math.Abs(x) < (float)GMath.CMP_EPSILON;
        static bool LessApprox(double a, double b) => a < b && !GMath.IsEqualApprox(a, b);
        static bool GreaterApprox(double a, double b) => a > b && !GMath.IsEqualApprox(a, b);
        static bool LessOrEqualApprox(double a, double b) => a < b || GMath.IsEqualApprox(a, b);
        static bool GreaterOrEqualApprox(double a, double b) => a > b || GMath.IsEqualApprox(a, b);

        // ---------------------------------------------------------------- track weights

        // The filters' bone groups (bits): the left arm below the clavicle (with the fingers), the left clavicle, the
        // right arm, the right clavicle, the spine with the neck and the head, and the rest (root, pelvis, legs).
        const int MaskUpper = 0b011111, MaskCarry = 0b001111, MaskFists = 0b000101, MaskArmOnly = 0b000011;

        /// AnimationNode track_weights, one per bone group the filters treat alike: what Godot checks to freeze an
        /// input (all zero).
        struct Tracks
        {
            float t0, t1, t2, t3, t4, t5;

            public static Tracks One => new Tracks { t0 = 1f, t1 = 1f, t2 = 1f, t3 = 1f, t4 = 1f, t5 = 1f };

            /// Regular blend: every track times k.
            public Tracks Scaled(float k) => new Tracks
            {
                t0 = t0 * k, t1 = t1 * k, t2 = t2 * k, t3 = t3 * k, t4 = t4 * k, t5 = t5 * k,
            };

            /// FILTER_PASS: the filtered tracks times k, the rest 0.
            public Tracks Pass(int mask, float k) => new Tracks
            {
                t0 = (mask & 1) != 0 ? t0 * k : 0f,
                t1 = (mask & 2) != 0 ? t1 * k : 0f,
                t2 = (mask & 4) != 0 ? t2 * k : 0f,
                t3 = (mask & 8) != 0 ? t3 * k : 0f,
                t4 = (mask & 16) != 0 ? t4 * k : 0f,
                t5 = (mask & 32) != 0 ? t5 * k : 0f,
            };

            /// FILTER_BLEND: the filtered tracks times k, the rest as they are.
            public Tracks Blend(int mask, float k) => new Tracks
            {
                t0 = (mask & 1) != 0 ? t0 * k : t0,
                t1 = (mask & 2) != 0 ? t1 * k : t1,
                t2 = (mask & 4) != 0 ? t2 * k : t2,
                t3 = (mask & 8) != 0 ? t3 * k : t3,
                t4 = (mask & 16) != 0 ? t4 * k : t4,
                t5 = (mask & 32) != 0 ? t5 * k : t5,
            };

            /// any_valid: a track whose weight is not zero (is_zero_approx).
            public bool Any() => !IsZero(t0) || !IsZero(t1) || !IsZero(t2) || !IsZero(t3) || !IsZero(t4) || !IsZero(t5);
        }
    }
}
