// The speed test's match (App/SpeedTest: a test build's measuring of the phone; no Godot source, never in a release build):
// an offline match that nobody wins or loses, so that every step of the test sees the same fight. A match that does not
// call these is as it always was.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace WolfArena.Game
{
    public sealed partial class Arena
    {
        /// <summary>How far from the hall's middle the test looks for its place, and how far apart the places are that it
        /// tries (m).</summary>
        const float TEST_REACH = 9f, TEST_GRID = 1.5f;

        /// <summary>
        /// The match becomes the speed test's: it counts nowhere (neither played nor left, no result), its prep is over at the
        /// next tick (the player has the gun of the last match, as when nobody picks), and nobody's health goes down (as
        /// against the target dummy): everyone stays in the fight.
        /// </summary>
        public void BeginSpeedTest()
        {
            Counted = true;             // (StartFight counts no match; Invalid: none is recorded)
            Invalid = true;
            if (Phase == ArenaPhase.Prep)
                PrepLeft = 0.0;
            for (int i = 0; i < Fighters.Count; i++)
            {
                if (Fighters[i] is FighterBase f)
                    f.EndlessHp = true;
            }
        }

        /// <summary>The fight's clock never runs out while the test asks for this (each picture).</summary>
        public void HoldSpeedTestClock()
        {
            if (Phase == ArenaPhase.Fight)
                TimeLeft = Math.Max(TimeLeft, 60.0);
        }

        /// <summary>
        /// The way of the step that runs and fires: once round the hall's middle, from place to place as the bots walk, so round the crates
        /// (Unity space, the arena's own). The hall is always the same, so the way is. A place nobody can walk to is left out.
        /// </summary>
        public List<Vector3> SpeedTestWay(int places, double reach)
        {
            var way = new List<Vector3>();
            var path = new NavMeshPath();
            Vector3 middle = Map.ZoneCenter, from = Vector3.zero;
            bool begun = false;
            for (int k = 0; k <= places; k++)
            {
                double a = 2.0 * Math.PI * (k % places) / places;
                Vector3 at = transform.TransformPoint(new Vector3(middle.x + (float)(reach * Math.Sin(a)), 0f, middle.z + (float)(reach * Math.Cos(a))));
                if (!NavMesh.SamplePosition(at, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
                    continue;
                if (begun)
                {
                    if (!NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, path) || path.status != NavMeshPathStatus.PathComplete)
                        continue;
                    for (int i = 1; i < path.corners.Length; i++)
                        way.Add(transform.InverseTransformPoint(path.corners[i]));
                }
                from = hit.position;
                begun = true;
            }
            return way;
        }

        /// <summary>
        /// Where the test's player stands: the place near the hall's middle that sees the most of it (free sight added up over
        /// `views` directions at eye height). The hall is always the same, so the place is. Unity space, the arena's own.
        /// </summary>
        public Vector3 SpeedTestSpot(int views)
        {
            Vector3 best = Player.transform.localPosition;
            float most = -1f;
            Vector3 middle = Map.ZoneCenter;
            for (float x = -TEST_REACH; x <= TEST_REACH; x += TEST_GRID)
            {
                for (float z = -TEST_REACH; z <= TEST_REACH; z += TEST_GRID)
                {
                    Vector3 at = transform.TransformPoint(new Vector3(middle.x + x, Player.transform.localPosition.y, middle.z + z));
                    if (!NavMesh.SamplePosition(at, out NavMeshHit hit, 0.4f, NavMesh.AllAreas))
                        continue;
                    Vector3 eye = hit.position + 1.5f * Vector3.up;
                    float sees = 0f;
                    for (int k = 0; k < views; k++)
                    {
                        Vector3 way = Quaternion.Euler(0f, 360f * k / views, 0f) * Vector3.forward;
                        sees += Physics.Raycast(eye, way, out RaycastHit wall, 60f, Layers.CamMask) ? wall.distance : 60f;
                    }
                    if (sees <= most)
                        continue;
                    most = sees;
                    best = transform.InverseTransformPoint(hit.position);
                }
            }
            return best;
        }
    }
}
