// Brain lane: WolfArena.Core.Rules.BotNavAgent beyond the golden's walks (BotNavAgentGoldenTests): a new node, one
// update a frame, the stray test's edge (5 m from the segment ahead, never from the first point), an empty path asked
// again each frame, a new target after the end, the last waypoint of a reachable target and of one off the mesh, and
// Geometry3D's closest point on a segment.
using System.Collections.Generic;
using NUnit.Framework;
using WolfArena.Core;

namespace WolfArena.Core.Rules.Tests
{
    [TestFixture]
    [Category("Golden")]
    public sealed class BotNavAgentTests
    {
        static GVec3 V(float x, float y, float z) => new GVec3(x, y, z);

        // a query that gives `points` (copied) and counts what it was asked
        sealed class Fixed
        {
            public readonly List<GVec3> Points = new List<GVec3>();
            public int Asked;
            public GVec3 From, To;

            public void Query(GVec3 from, GVec3 to, List<GVec3> into)
            {
                Asked++;
                From = from;
                To = to;
                into.AddRange(Points);
            }
        }

        [Test]
        public void ANewNodeIsFinishedAndAsksNothing()
        {
            var q = new Fixed();
            var agent = new BotNavAgent(q.Query);
            Assert.That(agent.TargetPosition, Is.EqualTo(GVec3.ZERO));
            Assert.That(agent.IsNavigationFinished(V(1, 0, 1), 1), Is.True);
            Assert.That(agent.NextPathPosition(V(1, 0, 1), 2), Is.EqualTo(V(1, 0, 1)));
            Assert.That(q.Asked, Is.EqualTo(0));
            Assert.That(agent.TargetReached, Is.False);
            Assert.That(agent.PathIndex, Is.EqualTo(0));
        }

        [Test]
        public void ItUpdatesOnceAFrameFromWhereTheParentStands()
        {
            var q = new Fixed();
            q.Points.AddRange(new[] { V(0, 0.5f, 0), V(10, 0.5f, 0) });
            var agent = new BotNavAgent(q.Query);
            agent.SetTarget(V(10, 0.5f, 0));
            Assert.That(agent.IsNavigationFinished(V(0, 0, 0), 7), Is.False);
            Assert.That(q.Asked, Is.EqualTo(1));
            Assert.That(q.From, Is.EqualTo(V(0, 0, 0)));
            Assert.That(q.To, Is.EqualTo(V(10, 0.5f, 0)));
            Assert.That(agent.PathIndex, Is.EqualTo(1), "the first point, 0.5 m over the feet, is passed at once");
            // the same frame again: nothing moves on, even from somewhere else
            Assert.That(agent.IsNavigationFinished(V(9.5f, 0, 0), 7), Is.False);
            Assert.That(agent.NextPathPosition(V(9.5f, 0, 0), 7), Is.EqualTo(V(10, 0.5f, 0)));
            // the next frame finishes there (0.71 m from the target)
            Assert.That(agent.IsNavigationFinished(V(9.5f, 0, 0), 8), Is.True);
            Assert.That(agent.TargetReached, Is.True);
            Assert.That(q.Asked, Is.EqualTo(1));
        }

        [Test]
        public void ItAsksAgainFiveMetresFromTheSegmentAheadButNotFromTheFirstPoint()
        {
            var q = new Fixed();
            q.Points.AddRange(new[] { V(0, 0, 0), V(20, 0, 0), V(40, 0, 0) });
            var agent = new BotNavAgent(q.Query);
            agent.SetTarget(V(40, 0, 0));
            agent.IsNavigationFinished(V(0, 0, 0), 1);
            Assert.That(agent.PathIndex, Is.EqualTo(1));
            agent.IsNavigationFinished(V(10, 0, 4.99f), 2);
            Assert.That(q.Asked, Is.EqualTo(1), "4.99 m off the segment");
            agent.IsNavigationFinished(V(10, 0, 5f), 3);
            Assert.That(q.Asked, Is.EqualTo(2), "5 m off it (the test is >=)");
            // after a new query the index is 0 until a point is passed: then no stray test at all
            q.Points.Clear();
            q.Points.AddRange(new[] { V(0, 0, 50), V(40, 0, 0) });
            agent.SetTarget(V(40, 0, 0));
            agent.IsNavigationFinished(V(0, 0, 0), 4);
            Assert.That(agent.PathIndex, Is.EqualTo(0));
            agent.IsNavigationFinished(V(-30, 0, -30), 5);
            Assert.That(q.Asked, Is.EqualTo(3), "index 0: the only query is the target's");
        }

        [Test]
        public void AnEmptyPathIsAskedAgainEachFrameAndNeverFinishes()
        {
            var q = new Fixed();
            var agent = new BotNavAgent(q.Query);
            agent.SetTarget(V(5, 0, 5));
            for (long f = 1; f <= 3; f++)
            {
                Assert.That(agent.IsNavigationFinished(V(0, 0, 0), f), Is.False);
                Assert.That(agent.NextPathPosition(V(0, 0, 0), f), Is.EqualTo(V(0, 0, 0)));
            }
            Assert.That(q.Asked, Is.EqualTo(3));
            Assert.That(agent.FinalPosition(), Is.EqualTo(GVec3.ZERO));
            Assert.That(agent.IsTargetReachable(), Is.False);
        }

        [Test]
        public void ANewTargetAfterTheEndStartsOver()
        {
            var q = new Fixed();
            q.Points.AddRange(new[] { V(0, 0, 0), V(0.5f, 0, 0) });
            var agent = new BotNavAgent(q.Query);
            agent.SetTarget(V(0.5f, 0, 0));
            Assert.That(agent.IsNavigationFinished(V(0, 0, 0), 1), Is.True);
            // finished: later frames ask nothing more
            Assert.That(agent.IsNavigationFinished(V(30, 0, 30), 2), Is.True);
            Assert.That(q.Asked, Is.EqualTo(1));
            q.Points.Clear();
            q.Points.AddRange(new[] { V(30, 0, 30), V(40, 0, 30) });
            agent.SetTarget(V(40, 0, 30));
            Assert.That(agent.TargetReached, Is.False);
            Assert.That(agent.IsNavigationFinished(V(30, 0, 30), 3), Is.False);
            Assert.That(q.Asked, Is.EqualTo(2));
            Assert.That(agent.NextPathPosition(V(30, 0, 30), 3), Is.EqualTo(V(40, 0, 30)));
        }

        [Test]
        public void AReachableTargetIsWalkedPastTheLastWaypoint()
        {
            // the last point 0.85 m short of the target: within the target distance of it, so reachable
            var q = new Fixed();
            q.Points.AddRange(new[] { V(0, 0, 0), V(10, 0, 0) });
            var agent = new BotNavAgent(q.Query);
            agent.SetTarget(V(10.85f, 0, 0));
            agent.IsNavigationFinished(V(0, 0, 0), 1);
            Assert.That(agent.IsTargetReachable(), Is.True);
            Assert.That(agent.IsNavigationFinished(V(9.6f, 0, 0), 2), Is.False, "the last waypoint passed, 1.25 m short");
            Assert.That(agent.NextPathPosition(V(9.6f, 0, 0), 3), Is.EqualTo(V(10, 0, 0)));
            Assert.That(agent.IsNavigationFinished(V(10f, 0, 0), 4), Is.True, "0.85 m from the target");
            Assert.That(agent.TargetReached, Is.True);
        }

        [Test]
        public void AnUnreachableTargetFinishesAtTheLastWaypointUnreached()
        {
            var q = new Fixed();
            q.Points.AddRange(new[] { V(0, 0, 0), V(10, 0, 0) });
            var agent = new BotNavAgent(q.Query);
            agent.SetTarget(V(10, 0, 3));
            Assert.That(agent.IsNavigationFinished(V(0, 0, 0), 1), Is.False);
            Assert.That(agent.IsTargetReachable(), Is.False);
            Assert.That(agent.IsNavigationFinished(V(9.29f, 0, 0), 2), Is.False, "0.71 m short of the last point");
            Assert.That(agent.IsNavigationFinished(V(9.31f, 0, 0), 3), Is.True, "0.69 m short of it: passed, and the end");
            Assert.That(agent.TargetReached, Is.False);
            Assert.That(agent.NextPathPosition(V(9.31f, 0, 0), 4), Is.EqualTo(V(10, 0, 0)));
        }

        [Test]
        public void TheRetargetDistanceComparesAsADouble()
        {
            Assert.That(BotNavAgent.RETARGET_M, Is.EqualTo(0.6));
            Assert.That(BotNavAgent.PATH_DESIRED_DISTANCE, Is.EqualTo(0.7f));
            Assert.That(BotNavAgent.TARGET_DESIRED_DISTANCE, Is.EqualTo(0.9f));
            Assert.That(BotNavAgent.PATH_MAX_DISTANCE, Is.EqualTo(5f));
        }

        [Test]
        public void TheClosestPointOnASegmentIsGodots()
        {
            GVec3 a = V(0, 0, 0), b = V(4, 0, 0);
            Assert.That(BotNavAgent.ClosestPointToSegment(V(-1, 0, 2), a, b), Is.EqualTo(a));
            Assert.That(BotNavAgent.ClosestPointToSegment(V(5, 1, 0), a, b), Is.EqualTo(b));
            Assert.That(BotNavAgent.ClosestPointToSegment(V(1, 3, 0), a, b), Is.EqualTo(V(1, 0, 0)));
            Assert.That(BotNavAgent.ClosestPointToSegment(V(1, 3, 0), a, a), Is.EqualTo(a), "a point for a segment");
        }
    }
}
