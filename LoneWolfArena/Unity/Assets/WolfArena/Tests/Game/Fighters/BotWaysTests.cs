// How the bots of a team go together (Bot.Team.cs, the game's own part): each by a way of its own as a round starts, then beside their
// human teammate, each at its own place; and not all of them at one enemy.
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    public sealed class BotWaysTests : ArenaFightFixture
    {
        const double Dt = FighterMotion.Dt;

        GVec3 G(Vector3 world) => GodotSpace.ToGodot(arena.transform.InverseTransformPoint(world));
        Vector3 W(GVec3 godot) => arena.transform.TransformPoint(GodotSpace.ToUnity(godot));

        /// One team (`mates`, in their order) against `foes`.
        sealed class Team : IBotTeam
        {
            public readonly List<FighterBase> Mates, Foes = new List<FighterBase>();
            public int Slot;
            public Team(params FighterBase[] mates) => Mates = new List<FighterBase>(mates);
            public int TeamOf(FighterBase f) => Mates.Contains(f) ? 0 : 1;
            public bool Ally(FighterBase f) => Mates.Contains(f);
            public IReadOnlyList<FighterBase> Members(int team) => team == 0 ? Mates : Foes;
            public FighterBase TeamLeader(int team) => null;
            public FighterBase ReviveCandidate(FighterBase f) => null;
            public bool StartRevive(FighterBase f, FighterBase target) => false;
            public void CancelRevive(FighterBase f) { }
            public bool Knocked(FighterBase f) => false;
            public FighterBase RevivedBy(FighterBase f) => null;
            public FighterBase HelperOf(FighterBase down) => null;
            public int SlotOf(FighterBase f) => Slot;
        }

        static readonly GVec3[] WAYS = { new GVec3(0f, 0f, -9f), new GVec3(0f, 0f, 0f), new GVec3(0f, 0f, 9f) };

        void InAHallWithWays()
        {
            foreach (Renderer r in arena.GetComponentsInChildren<Renderer>())
                if (r.sharedMaterial != null && r.sharedMaterial != ShieldWall.GhostMaterial())
                    Object.DestroyImmediate(r.sharedMaterial);
            Object.DestroyImmediate(arena.gameObject);
            MapData m = Maps.Of(Maps.First);
            var hall = new HallWithCovers
            {
                Data = new MapData(250, "HALL", m.HX, m.HZ, m.SpawnA, m.SpawnAYaw, m.SpawnB, m.SpawnBYaw, m.ZoneCenter, m.ZoneStartRadius, m.Rect,
                    m.Boxes, ways: WAYS),
            };
            arena = Arena.Create(parent.transform, hall, Arena.WorldFor(hall), camera, null, false);
            arena.OnWeaponPicked(Weapons.DEFAULT_PICK);
        }

        [Test]
        public void BothHallsHaveThreeWaysThroughTheirMiddleAtLeast()
        {
            foreach (int id in new[] { Maps.CargoCage, Maps.CoachShed })
            {
                MapData m = Maps.Of(id);
                Assert.That(m.Ways.Length, Is.GreaterThanOrEqualTo(3), m.Name);
                for (int i = 0; i < m.Ways.Length; i++)
                {
                    GVec3 at = m.Ways[i];
                    Assert.That(at.x, Is.EqualTo(0f), m.Name + ": as far from one start as from the other");
                    Assert.That(System.Math.Abs(at.z), Is.LessThan(m.HZ - 2f), m.Name + ": inside the hall");
                    if (i > 0)
                        Assert.That(at.z - m.Ways[i - 1].z, Is.GreaterThan(6f), m.Name + ": apart from the one before it");
                    // nothing stands where it leads through, nor half a metre beside it
                    foreach (MapBox b in m.Boxes)
                        if (!b.Tilted)
                            Assert.That(System.Math.Abs(at.x - b.Cx) < b.Hx + 0.5 && System.Math.Abs(at.z - b.Cz) < b.Hz + 0.5 && at.y + 1.0 > b.Cy - b.Hy
                                && at.y + 0.3 < b.Cy + b.Hy, Is.False, m.Name + ": way " + i + " leads into box " + b.Index);
                }
            }
        }

        [Test]
        public void EachOfATeamGoesItsOwnWayAsARoundStarts_AndAnotherOneTheNextRound()
        {
            InAHallWithWays();
            Bot b = arena.Bot;
            var team = new Team(arena.Player, null, null, null);
            var places = new List<GVec3>();
            for (int i = 1; i < 4; i++)
            {
                for (int k = 1; k < 4; k++)
                    team.Mates[k] = k == i ? b : null;
                b.ResetForRound(arena.Player.transform.position, 0.0);
                b.JoinTeam(team);
                b.Search(Dt);
                Assert.That(WAYS, Does.Contain(b.WanderPoint), "mate " + i + " goes one of the ways");
                Assert.That(b.OnItsWay, Is.True);
                places.Add(b.WanderPoint);
            }
            Assert.That(places, Is.Unique, "each another one");
            b.JoinTeam(null);
            b.ResetForRound(arena.Player.transform.position, 0.0);
            b.Search(Dt);
            Assert.That(b.OnItsWay, Is.False, "one alone goes as it likes");
        }

        [Test]
        public void OnItsWayItFollowsNobody_ForSixSeconds_OrUntilItKnowsOfSomebody()
        {
            InAHallWithWays();
            Bot b = arena.Bot;
            var team = new Team(arena.Player, b) { Slot = 1 };
            foreach (bool hears in new[] { false, true })
            {
                b.ResetForRound(arena.Player.transform.position + Vector3.right * 12f, 0.0);
                b.JoinTeam(team);
                b.Target = null;
                b.Frozen = false;
                b.Search(Dt);
                Assert.That(b.OnItsWay, Is.True);
                Assert.That(b.RunTeamErrand(Dt, true), Is.False, "12 m from him: it goes on");
                double t = 0.0;
                for (; b.OnItsWay && t < 10.0; t += Dt)
                {
                    now += Dt;
                    if (hears && t > 1.0)
                        b.HasInfo = true;
                    b.Think(Dt);
                }
                Assert.That(t, Is.EqualTo(hears ? 1.0 : BotRules.WAY_S).Within(0.1));
                b.HasInfo = false;
                b.Place(arena.Player.transform.position + Vector3.right * 12f);
                Assert.That(b.RunTeamErrand(Dt, true), Is.True, "then it comes to him");
            }
        }

        [Test]
        public void EachWalksAtItsOwnPlaceBesideHim_ButNotBehindAWall()
        {
            Player p = arena.Player;
            Bot b = arena.Bot;
            var team = new Team(p, b);
            b.JoinTeam(team);
            // in the middle of the hall, looking along +X: left of him is -Z
            p.Place(W(new GVec3(0f, 0f, 0f)));
            Physics.SyncTransforms();
            GVec3 At(int slot)
            {
                team.Slot = slot;
                return b.Beside(p) - G(p.transform.position);
            }
            Assert.That(At(1).z, Is.EqualTo(-3.5f).Within(0.05f), "the second: to his left");
            Assert.That(At(1).x, Is.EqualTo(-1f).Within(0.05f), "and a step behind him");
            Assert.That(At(2).z, Is.EqualTo(3.5f).Within(0.05f), "the third: to his right");
            Assert.That(At(3).x, Is.EqualTo(-6f).Within(0.05f), "the fourth: well behind him");
            Assert.That(At(3).z, Is.EqualTo(0f).Within(0.05f));

            // 2 m from the hall's side wall on his left: the second walks to his right
            p.Place(W(new GVec3(0f, 0f, -GreyboxMap.HZ + 2f)));
            Physics.SyncTransforms();
            Assert.That(At(1).z, Is.EqualTo(3.5f).Within(0.05f), "a wall on his left: across");
            // in the start room no side has room: close behind him
            p.Place(arena.Map.SpawnA);
            Physics.SyncTransforms();
            Assert.That(At(1).x, Is.EqualTo(-3f).Within(0.05f));
            Assert.That(System.Math.Abs(At(1).z), Is.EqualTo(1.2f).Within(0.05f), "in the start room: close behind him");
        }

        [Test]
        public void AnEnemyWhomTwoMatesFightCountsFartherToIt()
        {
            Player near = arena.Player;                                   // the enemy next to it
            Bot b = arena.Bot;
            Bot far = Bot.Create(arena.transform, arena.World, "default", null), m1 = Bot.Create(arena.transform, arena.World, "default", null),
                m2 = Bot.Create(arena.transform, arena.World, "default", null);
            near.Place(W(new GVec3(0f, 0f, 0f)));
            b.Place(W(new GVec3(10f, 0f, 0f)));
            far.Place(W(new GVec3(-3f, 0f, 6f)));                         // 14.3 m off
            m1.Place(W(new GVec3(12f, 0f, 3f)));
            m2.Place(W(new GVec3(12f, 0f, -3f)));
            Physics.SyncTransforms();
            var team = new Team(b, m1, m2);
            team.Foes.Add(near);
            team.Foes.Add(far);
            b.JoinTeam(team);
            b.Retarget();
            Assert.That(b.Target, Is.SameAs(near), "the nearest");
            m1.Target = near;
            m1.SeeTarget = true;
            b.Retarget();
            Assert.That(b.Target, Is.SameAs(near), "one mate fights him");
            m2.Target = near;
            m2.SeeTarget = true;
            b.Retarget();
            Assert.That(b.Target, Is.SameAs(far), "two do: the other one");
            m2.SeeTarget = false;
            b.Retarget();
            Assert.That(b.Target, Is.SameAs(near), "one of them has lost him");
        }
    }
}
