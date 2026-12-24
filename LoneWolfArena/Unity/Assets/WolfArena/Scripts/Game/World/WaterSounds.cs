// How the flood sounds (Tools/ported_from/flood_ring.txt: new in Unity, no Godot source):
//  - whoever runs in it splashes: with every step his feet take on the floor one of four splashes, as loud, as far and as quiet at a
//    walk as the floor's own steps (Core.Rules FighterSteps): the water gives nobody away who would not be heard on dry ground;
//  - the water laps, softly, where its line is nearest to the phone's player (one source; none on LOW);
//  - a horn, once, when the flood starts to come (the arenas play it: Arena.UpdateZone, OnlineArenaView.UpdateZone).
// The files are Resources/Audio/Water/water_*.ogg (Licences.txt says what they were made from; the horn is our own:
// tools/media/make_water_horn.py). The steps have two channels, both the same: a sound that starts close by needs them, and with one
// channel Audio would make that copy at the first such step, in the middle of a fight.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game.World
{
    public sealed class WaterSounds : IDisposable
    {
        /// The sounds' names for IAudio (under Resources/Audio).
        public const string DIR = "Water/", LOOP = DIR + "water_loop", HORN = DIR + "water_horn";
        public static readonly IReadOnlyList<string> STEPS = Array.AsReadOnly(new[] { DIR + "water_step_1", DIR + "water_step_2", DIR + "water_step_3", DIR + "water_step_4" });

        /// dB: the horn (its loudest moment is a third of a rifle's shot), and a splash against the floor's step it goes with (the
        /// recordings are that much louder).
        public const double HORN_DB = -12.0, STEP_DB = -5.0;

        /// A step's pitch: anywhere between these two.
        public const double PITCH_MIN = 1.0, PITCH_MAX = 1.16;

        /// dB: the lapping at the line itself, about as loud as the hall's own air; m: from there on it is not heard; s from silence to all of it.
        public const double LOOP_DB = -15.0;
        public const float LOOP_REACH = 14f, LOOP_FADE = 0.8f;

        const int AROUND = 24;

        // one fighter's count toward his next step, and where the room showed him the picture before
        struct Pace
        {
            public double Count, X, Y, Z;
            public bool Seen;
        }

        static readonly Vector2[] Ways = MakeWays();

        readonly GameObject root;
        readonly AudioSource loop;
        readonly System.Random dice = new System.Random();
        readonly Pace[] paces = new Pace[WaterSurface.PEOPLE];
        AudioClip lapping;
        float share, side;
        int take;

        /// The flood's sounds under `parent`, silent, the steps and the horn ready to play: made while the match loads.
        public WaterSounds(Transform parent)
        {
            root = new GameObject("WaterSounds");
            root.transform.SetParent(parent, false);
            loop = root.AddComponent<AudioSource>();
            loop.playOnAwake = false;
            loop.spatialBlend = 0f;
            loop.dopplerLevel = 0f;
            loop.loop = true;
            loop.volume = 0f;
            Ready(HORN);
            for (int i = 0; i < STEPS.Count; i++)
                Ready(STEPS[i]);
        }

        static void Ready(string name)
        {
            AudioClip clip = Services.TryGet(out Audio audio) ? audio.Stream(name) : Resources.Load<AudioClip>(Audio.DIR + name);
            if (clip != null && clip.loadState != AudioDataLoadState.Loaded)
                clip.LoadAudioData();
        }

        static Vector2[] MakeWays()
        {
            var ways = new Vector2[AROUND];
            for (int i = 0; i < AROUND; i++)
                ways[i] = new Vector2(Mathf.Cos(i * Mathf.PI * 2f / AROUND), Mathf.Sin(i * Mathf.PI * 2f / AROUND));
            return ways;
        }

        /// The lapping's source.
        public AudioSource Loop => loop;

        // ---------------------------------------------------------------- steps

        /// Whether a step of the fighter `who` falls in this picture, the one his feet make on the floor, and whether it is a quiet one.
        /// Asked for everybody in every picture, on dry ground too, with the numbers his own steps go by: so a step and its splash are
        /// one sound, also after a jump or a run over a box, and nobody sounds like two. `f` null: he is out. `room`: an online match's.
        public bool Falls(int who, IFighterView f, MatchClient room, float dt, out bool quiet)
        {
            ref Pace p = ref paces[who];
            quiet = false;
            if (f is FighterBase own)
            {
                // on this phone (FighterBase.Footsteps): his own count, which goes back to nothing as a step sounds, and when he stops
                Vector3 run = ((IHudFighterView)own).Velocity;
                double speed = Math.Sqrt((double)run.x * run.x + (double)run.z * run.z), was = p.Count;
                p.Count = own.StepTimer;
                quiet = own.EyeHeightNow < FighterMotion.EYE_HEIGHT || speed < FighterMotion.WALK_SPEED + FighterSteps.WALK_MARGIN;
                return p.Count < was && speed >= FighterSteps.MIN_SPEED;
            }
            if (f is OnlineFighterView shown && room != null)
            {
                if (shown.IsPlayer)
                {
                    MatchOwnFighter me = room.Own;                                                  // OnlineFighters.OwnSteps
                    return Online(ref p.Count, dt, me.OnFloor, Math.Sqrt(me.Vx * me.Vx + me.Vz * me.Vz), me.Stance, out quiet);
                }
                if (!shown.Away && room.Others.TryGet(shown.Slot, out MatchShownFighter s))         // OnlineFighters.Steps
                {
                    double speed = 0.0;
                    if (p.Seen && dt > 0f && (s.Flags & OtherFlags.MovedByRoom) == 0)
                    {
                        double x = s.X - p.X, y = s.Y - p.Y, z = s.Z - p.Z;
                        if (x * x + y * y + z * z <= OnlineFighters.JUMP_M * OnlineFighters.JUMP_M)
                            speed = Math.Sqrt(x * x + z * z) / dt;
                    }
                    p.Seen = true;
                    p.X = s.X;
                    p.Y = s.Y;
                    p.Z = s.Z;
                    return Online(ref p.Count, dt, (s.Flags & OtherFlags.OnFloor) != 0, speed, s.Stance, out quiet);
                }
            }
            p.Seen = false;
            return false;
        }

        // one picture of an online fighter's count, as OnlineFighters counts: in the air the pace is kept, too slow it starts again
        static bool Online(ref double count, float dt, bool onFloor, double speed, MatchStance stance, out bool quiet)
        {
            bool stands = stance == MatchStance.Stand;
            quiet = !stands || speed < OnlineFighters.WALK_SPEED + FighterSteps.WALK_MARGIN;
            if (!onFloor)
                return false;
            count = speed < OnlineFighters.STEP_SPEED ? 0.0 : count + dt * (speed / OnlineFighters.RUN_SPEED);
            if (count < (stands ? OnlineFighters.STEP_STAND_S : OnlineFighters.STEP_LOW_S))
                return false;
            count = 0.0;
            return true;
        }

        /// A step in the water at `feet`: this phone's player's (`mine`) or another's, `quiet` at a walk or lower. Never the same twice.
        public void Step(Vector3 feet, bool mine, bool quiet)
        {
            take = (take + 1 + dice.Next(STEPS.Count - 1)) % STEPS.Count;
            if (Services.TryGet(out IAudio audio))
                audio.PlayAt(STEPS[take], GodotSpace.ToGodot(feet), FighterSteps.Volume(mine, quiet) + STEP_DB,
                    PITCH_MIN + (PITCH_MAX - PITCH_MIN) * dice.NextDouble(), FighterSteps.Reach(mine, quiet));
        }

        // ---------------------------------------------------------------- the line

        /// Whether the water laps at all: not on LOW (its 12 s are read, once, where it does).
        public bool Laps
        {
            get => lapping != null;
            set
            {
                if (value == Laps)
                    return;
                if (value)
                {
                    lapping = Resources.Load<AudioClip>(Audio.DIR + LOOP);
                    if (lapping != null && lapping.loadState != AudioDataLoadState.Loaded)
                        lapping.LoadAudioData();
                    loop.clip = lapping;
                    return;
                }
                loop.Stop();
                loop.clip = null;
                lapping.UnloadAudioData();
                lapping = null;
                share = 0f;
            }
        }

        /// One picture's: the lapping, from where the line round the dry circle is nearest to `ears` (null: nobody hears) and within
        /// the `hall` (x and z). `any`: there is water. Allocates nothing.
        public void Frame(bool any, Vector3 middle, float radius, Rect hall, Transform ears, float dt)
        {
            if (!Laps)
                return;
            float to = 0f, turn = side;
            if (any && ears != null && Nearest(ears.position, middle, radius, hall, out Vector3 at))
            {
                Vector3 there = Quaternion.Inverse(ears.rotation) * (at - ears.position);
                to = Mathf.Clamp01(1f - there.magnitude / LOOP_REACH);
                to *= to;
                turn = (float)Audio.Azimuth(there.x, there.z);
            }
            bool silent = share <= 0f;
            share = Mathf.MoveTowards(share, to, dt / LOOP_FADE);
            side = silent ? turn : Mathf.MoveTowards(side, turn, dt * 4f);
            if (share <= 0f)
            {
                if (Audio.IsPlaying(loop))
                    loop.Stop();
                return;
            }
            double bus = Services.TryGet(out Audio audio) ? audio.BusGain(Audio.SFX) : 1.0;
            loop.volume = (float)Math.Min(1.0, Audio.DbToLinear(LOOP_DB) * share * bus / Audio.UNITY_MONO_CENTRE);
            loop.panStereo = (float)Audio.PAN_DEPTH * side;
            if (!Audio.IsPlaying(loop))
                loop.Play();                        // (also after the phone's sound went to another device: that stops every source)
        }

        /// The place on the circle nearest to `ears` that lies in the hall: straight out from the middle, or, with a wall before that,
        /// the nearest of AROUND. False: none of it does.
        static bool Nearest(Vector3 ears, Vector3 middle, float radius, Rect hall, out Vector3 at)
        {
            float x = ears.x - middle.x, z = ears.z - middle.z, far = Mathf.Sqrt(x * x + z * z);
            at = far < 0.01f ? new Vector3(middle.x + radius, middle.y, middle.z) : new Vector3(middle.x + x / far * radius, middle.y, middle.z + z / far * radius);
            if (hall.Contains(new Vector2(at.x, at.z)))
                return true;
            float best = float.MaxValue;
            for (int i = 0; i < AROUND; i++)
            {
                float px = middle.x + Ways[i].x * radius, pz = middle.z + Ways[i].y * radius;
                float d = (px - ears.x) * (px - ears.x) + (pz - ears.z) * (pz - ears.z);
                if (d >= best || !hall.Contains(new Vector2(px, pz)))
                    continue;
                best = d;
                at = new Vector3(px, middle.y, pz);
            }
            return best < float.MaxValue;
        }

        /// Silence, and the lapping's source and its sound are gone.
        public void Dispose()
        {
            if (root == null)
                return;
            Laps = false;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(root);
            else
                UnityEngine.Object.DestroyImmediate(root);
        }
    }
}
