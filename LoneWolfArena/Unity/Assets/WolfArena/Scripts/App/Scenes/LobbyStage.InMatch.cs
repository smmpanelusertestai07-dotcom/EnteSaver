// WARDROBE's eye, this game's own: how the others see the hero's outfit in a match. The hall gets dark, he turns round once, and
// what only the lobby shows of his outfit (the aura) is away meanwhile; then all is as before (UI/Screens/Wardrobe:
// Wardrobe.LookInMatch). The lights go down and not the picture's exposure, so that a light in his clothes stands out, on LOW too.
// Tests: Tests/App/WardrobeInMatchTests.cs.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>The hall goes dark, and light again, over this long (s).</summary>
        public const double DARK_S = 0.3;

        /// <summary>What is left of the light in the dark: the yard's (the sun, the ambient light, the haze, the sky, the painted card
        /// behind it) and the lamps' on him.</summary>
        public const float DARK_YARD = 0.2f, DARK_LAMPS = 0.4f;

        double turnT = WardrobeRules.EYE_S;     // how long he has been turning (s); EYE_S: he is not
        float turnFrom;
        double dark;                            // 0: the hall as it is, 1: dark
        float[] lampsWere;
        float sunWas;
        bool auraWas;

        // the pictures in the yard that no lamp lights: the painted card behind it with its clouds, and the wolf on the wall
        static readonly string[] PICTURES = { "Skyline", "YardEmblem" };
        readonly Material[] pictures = new Material[PICTURES.Length];
        readonly Vector4[] picturesWere = new Vector4[PICTURES.Length];

        /// <summary>He turns in the dark now (or the light is on its way back).</summary>
        public bool InMatchOn => turnT < WardrobeRules.EYE_S || dark > 0.0;

        /// <summary>How dark the hall is now (0: as it is, 1: dark).</summary>
        public double Darkness => dark;

        /// <summary>He turns round once in the dark from now on; not `on`: he stays as he is turned and all the light is back at
        /// once.</summary>
        public void ShowInMatch(bool on)
        {
            if (!on)
            {
                turnT = WardrobeRules.EYE_S;
                if (dark > 0.0)
                    Darken(0.0);
                return;
            }
            turnT = 0.0;
            turnFrom = HeroYaw;
        }

        /// <summary>`delta` s of it. Allocates nothing.</summary>
        public void StepInMatch(double delta)
        {
            if (!InMatchOn)
                return;
            StepShoes();
            bool turns = turnT < WardrobeRules.EYE_S;
            if (turns)
            {
                turnT = Math.Min(turnT + delta, WardrobeRules.EYE_S);
                double k = turnT / WardrobeRules.EYE_S;
                turns = k < 1.0;
                TurnHero(turns ? turnFrom + (float)(2.0 * Math.PI * k * k * (3.0 - 2.0 * k)) : turnFrom);      // (soft at both ends)
            }
            bool darkens = turns && turnT < WardrobeRules.EYE_S - DARK_S;
            Darken(darkens ? Math.Min(1.0, dark + delta / DARK_S) : Math.Max(0.0, dark - delta / DARK_S));
        }

        void Darken(double to)
        {
            if (to == dark)
                return;
            if (dark == 0.0)
            {
                lampsWere = lampsWere ?? new float[Lights.Length];
                for (int i = 0; i < Lights.Length; i++)
                    lampsWere[i] = Lights[i] != null ? Lights[i].intensity : 0f;
                sunWas = Sun != null ? Sun.intensity : 0f;
                for (int i = 0; i < PICTURES.Length; i++)
                {
                    Transform picture = Backdrop != null ? Backdrop.transform.Find(PICTURES[i]) : null;
                    pictures[i] = picture != null ? picture.GetComponent<Renderer>().sharedMaterial : null;
                    picturesWere[i] = pictures[i] != null ? pictures[i].GetVector(ColourId) : Vector4.zero;
                }
                auraWas = Aura != null && Aura.Shown;
                if (auraWas)
                    Aura.SetShown(false);
            }
            dark = to;
            float lamps = Mathf.Lerp(1f, DARK_LAMPS, (float)dark), yard = Mathf.Lerp(1f, DARK_YARD, (float)dark);
            for (int i = 0; i < Lights.Length; i++)
                if (Lights[i] != null)
                    Lights[i].intensity = lampsWere[i] * lamps;
            if (Sun != null)
                Sun.intensity = sunWas * yard;
            YardLight(yard);
            if (dark == 0.0 && auraWas && Aura != null)
                Aura.SetShown(true);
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
