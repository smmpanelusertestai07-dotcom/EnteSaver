// The vault's hall (this game's own, not in the Godot game): while WARDROBE is open the yard behind him is dark, without its rain, and
// the lamps on him stay as they are, so that the eye goes to him and to his clothes. It gets dark on the camera's way there and light
// again on the way home.
using System;
using UnityEngine;
using WolfArena.Core.Rules;
using WolfArena.Game.World;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>What is left of the evening's light in the dark hall: the low sun, the light from all sides, the haze, the sky and the
        /// painted yard (a share).</summary>
        public const float DARK_YARD = 0.08f;

        double dark;                            // 0: the yard as it is, 1: dark
        float sunWas;
        // the pictures in the yard that no lamp lights: the painted card behind it with its clouds, and the sign on the wall
        static readonly string[] PICTURES = { "Skyline", "YardEmblem" };
        readonly Material[] pictures = new Material[PICTURES.Length];
        readonly Vector4[] picturesWere = new Vector4[PICTURES.Length];
        Renderer rainFar, rainNear;

        /// <summary>How dark the hall is: 0 the yard as it is, 1 the vault's hall.</summary>
        public double Darkness => dark;

        /// <summary>`delta` seconds further with the camera (StepCamera): towards dark while its way leads to the wardrobe, else back.
        /// Allocates nothing once it is there.</summary>
        void StepHall(double delta)
        {
            double to = CameraOnWardrobe ? 1.0 : 0.0;
            if (dark == to)
                return;
            double step = delta / CAM_MOVE_S;
            Darken(to > dark ? Math.Min(to, dark + step) : Math.Max(to, dark - step));
        }

        void Darken(double to)
        {
            if (dark == 0.0)
            {
                sunWas = Sun != null ? Sun.intensity : 0f;
                for (int i = 0; i < PICTURES.Length; i++)
                {
                    Transform picture = Backdrop != null ? Backdrop.transform.Find(PICTURES[i]) : null;
                    pictures[i] = picture != null ? picture.GetComponent<Renderer>().sharedMaterial : null;
                    picturesWere[i] = pictures[i] != null ? pictures[i].GetVector(ColourId) : Vector4.zero;
                }
                rainFar = RainFar != null ? RainFar.GetComponent<Renderer>() : null;
                rainNear = RainNear != null ? RainNear.GetComponent<Renderer>() : null;
            }
            dark = to;
            float yard = Mathf.Lerp(1f, DARK_YARD, (float)dark);
            if (Sun != null)
                Sun.intensity = sunWas * yard;
            YardLight(yard);
            if (rainFar != null)
                rainFar.enabled = dark < 0.5;
            if (rainNear != null)
                rainNear.enabled = dark < 0.5;
        }

        // the ambient light and the haze, which are no lamps (the lobby's look has them: LobbyLook.Write), the sky and the yard's
        // pictures: `share` of each
        void YardLight(float share)
        {
            Color a = LobbyLook.Ambient * share;
            Vector3 fog = LobbyLook.FogColor * share;
            Shader.SetGlobalVector(MapLook.AmbientHorizonId, new Vector4(a.r, a.g, a.b, 0f));
            Shader.SetGlobalVector(MapLook.FogColorId, new Vector4(fog.x, fog.y, fog.z, LobbyLookRules.FOG_DENSITY));
            float painted = Mathf.Pow(share, 1f / 2.2f);        // (their colours are not yet linear)
            if (Sky != null)
            {
                Vector4 curves = Sky.GetVector(SkyCurvesId);
                curves.z = painted;                             // (the sky's energy, 1 in the lobby's own sky)
                Sky.SetVector(SkyCurvesId, curves);
            }
            for (int i = 0; i < pictures.Length; i++)
                if (pictures[i] != null)
                {
                    Vector4 c = picturesWere[i];
                    pictures[i].SetVector(ColourId, new Vector4(c.x * painted, c.y * painted, c.z * painted, c.w));
                }
        }

        static readonly int SkyCurvesId = Shader.PropertyToID("_Curves"), ColourId = Shader.PropertyToID("_BaseColor");
    }
}
