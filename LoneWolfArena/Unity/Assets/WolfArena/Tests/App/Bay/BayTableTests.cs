// Many whole matches on MONSOON BAY, one after the other, with a beginner's hands for the player's man: how long, who is left when,
// how many the water takes, whether anybody is stuck. Asked for by its name only: it takes minutes and prints a table.
using System.Collections;
using System.Globalization;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Game;
using WolfArena.Game.Bay;
using WolfArena.Save;

namespace WolfArena.App.Tests
{
    [TestFixture, Explicit("prints the table of many whole matches (minutes)")]
    public class BayTableTests
    {
        static readonly CultureInfo C = CultureInfo.InvariantCulture;

        [UnityTest, Timeout(1500000)]
        public IEnumerator Easy() => Matches(0, 4, 100);

        [UnityTest, Timeout(1500000)]
        public IEnumerator Normal() => Matches(1, 3, 200);

        [UnityTest, Timeout(1500000)]
        public IEnumerator Hard() => Matches(2, 3, 300);

        static IEnumerator Matches(int level, int many, ulong from)
        {
            var log = new StringBuilder("level seed | end | 15 10 5 2 left at | by water, by the player, seen | you: place kills damage how | armed at 60 / 100 s | stuck you, bots | ms a tick, worst frame\n");
            for (int k = 0; k < many; k++)
            {
                var root = new GameObject("Bay table");
                var camera = new GameObject("Camera", typeof(Camera)) { tag = "MainCamera" }.GetComponent<Camera>();
                camera.transform.SetParent(root.transform, false);
                BayMatch match = BayMatch.Create(root.transform, camera, null, from + (ulong)k, BayTown.MEN - 1, level);
                BayHands hands = BayHands.On(match, from + (ulong)k);
                BayTown town = match.Town;
                var left = new double[21];
                int water = 0, seen = 0, stuck = 0, armed60 = 0, armed100 = 0;
                town.Out += (m, by, cause) =>
                {
                    left[town.Alive] = town.Clock;
                    water += cause == "zone" ? 1 : 0;
                    seen += by != null && by.Real ? 1 : 0;
                };
                var was = new int[BayTown.MEN];
                float t = Time.realtimeSinceStartup, worst = 0f;
                Time.timeScale = 20f;
                Time.maximumDeltaTime = 0.34f;
                while (town.Winner == null && town.Clock < 640.0)
                {
                    float f = Time.realtimeSinceStartup;
                    double before = town.Clock;
                    yield return null;
                    worst = Mathf.Max(worst, (Time.realtimeSinceStartup - f) / Mathf.Max(1f, (float)((town.Clock - before) * 60.0)));
                    for (int i = 1; i < BayTown.MEN; i++)
                    {
                        int now = ((Bot)match.Fighters[i]).BayTries;
                        stuck += now > 4 && was[i] <= 4 ? 1 : 0;
                        was[i] = now;
                    }
                    if (before < 60.0 && town.Clock >= 60.0)
                        armed60 = Armed(town);
                    if (before < 100.0 && town.Clock >= 100.0)
                        armed100 = Armed(town);
                }
                Time.timeScale = 1f;
                BayMan me = match.Me;
                t = Time.realtimeSinceStartup - t;
                log.AppendLine(level + " " + (from + (ulong)k) + " | " + town.Clock.ToString("0", C) + " | " + left[15].ToString("0", C) + " " + left[10].ToString("0", C) + " " + left[5].ToString("0", C) + " "
                    + left[2].ToString("0", C) + " | " + water + " " + me.Kills + " " + seen + " | #" + me.Place + " k" + me.Kills + " d" + match.YourDamage + " " + (me.OutBy != null ? me.OutBy.Name + " at " + me.OutAt.ToString("0", C) : me.OutCause)
                    + " | " + armed60 + " " + armed100 + " | " + hands.Stuck + " " + stuck + " | " + (t * 1000.0 / (town.Clock * 60.0)).ToString("0.00", C) + " " + (worst * 1000f).ToString("0.0", C));
                Object.DestroyImmediate(root);
                yield return null;
                Debug.Log(log.ToString());
            }
            Time.maximumDeltaTime = 1f / 3f;
        }

        static int Armed(BayTown town)
        {
            int n = 0;
            foreach (BayMan m in town.Men)
                n += m.Alive && (m.GunA != "" || m.GunB != "") ? 1 : 0;
            return n;
        }
    }
}
