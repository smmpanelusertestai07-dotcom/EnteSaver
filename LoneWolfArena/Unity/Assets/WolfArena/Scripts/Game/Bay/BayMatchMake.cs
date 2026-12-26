// MONSOON BAY's match is made part after part (BayMatch.Begin), so that the page over it goes on moving: a phone needs seconds for
// the map, its bodies and the twenty. Make does so much of it as fits into a picture's time; the whole of it at once is Create.
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game.World;

namespace WolfArena.Game.Bay
{
    public sealed partial class BayMatch
    {
        IEnumerator<float> parts;

        /// <summary>How much of the match is there (0..1); 1: it can be played.</summary>
        public float Made { get; private set; }
        /// <summary>The longest part so far (ms) and how many there were: what no page can hide.</summary>
        public double LongestPart { get; private set; }
        public int PartsMade { get; private set; }

        /// <summary>Goes on making it for about so many ms (a part is never cut); true once all is there.</summary>
        public bool Make(double ms = double.MaxValue)
        {
            double spent = 0.0;
            while (parts != null && spent < ms)
            {
                long from = Stopwatch.GetTimestamp();
                bool more = parts.MoveNext();
                double took = (Stopwatch.GetTimestamp() - from) * 1000.0 / Stopwatch.Frequency;
                spent += took;
                LongestPart = System.Math.Max(LongestPart, took);
                PartsMade++;
                if (more)
                {
                    Made = Mathf.Max(Made, parts.Current);
                    continue;
                }
                parts.Dispose();
                parts = null;
                Made = 1f;
                enabled = true;
            }
            return parts == null;
        }

        /// <summary>The whole map drawn once from above into a picture of a hand's size, in the formats the match's camera draws with: its
        /// shaders are made now, under the page, and not when somebody first looks that way.</summary>
        public void DrawOnce(Camera camera)
        {
            if (camera == null || !ShaderWarmup.CanRun)
                return;
            var go = new GameObject("Bay first look");
            go.transform.SetParent(transform, false);
            var eyeOver = go.AddComponent<Camera>();
            eyeOver.CopyFrom(camera);
            eyeOver.enabled = false;
            eyeOver.farClipPlane = BayWorld.SIGHT;
            go.transform.SetPositionAndRotation(new Vector3(0f, 70f, -190f), Quaternion.Euler(24f, 0f, 0f));
            var small = new RenderTexture(ShaderWarmup.TargetAt((int)GV.Int(Arena.Setting("graphics"))));
            ShaderWarmup.Render(eyeOver, small);
            eyeOver.targetTexture = null;
            small.Release();
            Destroy(small);
            Destroy(go);
        }
    }
}
