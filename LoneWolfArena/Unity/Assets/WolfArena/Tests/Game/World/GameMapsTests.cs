using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.AI;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game.World;
using Object = UnityEngine.Object;

namespace WolfArena.Game.Tests
{
    /// <summary>
    /// The map slot in the engine (GameMaps, mapslot lane): every map of the game is made by its number and is, once built,
    /// what its data says (Core.Rules.Map.Maps: the numbers the match server has too), and a match asks its own map for
    /// everything: the boxes its fighters move through and the hall its last circle stays in.
    /// </summary>
    public class GameMapsTests
    {
        GameObject parent;
        Camera camera;
        Arena arena;
        float scale3D;
        int qualityLevel;

        [SetUp]
        public void MakeTheScene()
        {
            Services.Reset();
            NavMesh.RemoveAllNavMeshData();
            scale3D = GraphicsLevels.Scale3D;
            qualityLevel = QualitySettings.GetQualityLevel();
            parent = new GameObject("GameMapsTests");
            camera = new GameObject("GameMapsTests camera", typeof(Camera)).GetComponent<Camera>();
        }

        [TearDown]
        public void RemoveTheScene()
        {
            if (arena != null && arena.Map is IDisposable map)
                map.Dispose();
            arena = null;
            foreach (CharacterModel m in parent.GetComponentsInChildren<CharacterModel>(true))
                m.ReleaseGraph();
            Object.DestroyImmediate(parent);
            Object.DestroyImmediate(camera.gameObject);
            Physics.SyncTransforms();
            NavMesh.RemoveAllNavMeshData();
            Services.Reset();
            GraphicsLevels.Scale3D = scale3D;
            if (QualitySettings.GetQualityLevel() != qualityLevel)
                QualitySettings.SetQualityLevel(qualityLevel, true);
        }

        static void Near(Vector3 unity, GVec3 godot, string what)
        {
            GVec3 at = GodotSpace.ToGodot(unity);
            Assert.That(at.x, Is.EqualTo(godot.x).Within(1e-4), what + ": x");
            Assert.That(at.y, Is.EqualTo(godot.y).Within(1e-4), what + ": y");
            Assert.That(at.z, Is.EqualTo(godot.z).Within(1e-4), what + ": z");
        }

        [Test]
        public void EveryMapIsBuiltAsItsDataSays()
        {
            foreach (int id in Maps.Ids)
            {
                IGameMap map = GameMaps.Create(id);
                try
                {
                    MapData data = Maps.Of(id);
                    Assert.That(map.Data, Is.SameAs(data), "map " + id);
                    Assert.That(GameMaps.DataOf(map), Is.SameAs(data));
                    map.Build(parent.transform);
                    Assert.That(map.MapName, Is.EqualTo(data.Name));
                    Near(map.SpawnA, data.SpawnA, data.Name + ": side A's start");
                    Near(map.SpawnB, data.SpawnB, data.Name + ": side B's start");
                    Assert.That(map.SpawnAYaw, Is.EqualTo((float)data.SpawnAYaw), data.Name);
                    Assert.That(map.SpawnBYaw, Is.EqualTo((float)data.SpawnBYaw), data.Name);
                    Near(map.ZoneCenter, data.ZoneCenter, data.Name + ": the zone's middle");
                    Assert.That(map.ZoneStartRadius, Is.EqualTo(data.ZoneStartRadius), data.Name);
                    Rect rect = map.MapRect;
                    Assert.That(new[] { rect.x, rect.y, rect.width, rect.height },
                        Is.EqualTo(new[] { data.Rect.position.x, data.Rect.position.y, data.Rect.size.x, data.Rect.size.y }).Within(1e-4f), data.Name + ": its ground");

                    // the barriers in the engine are the data's, up only while a match says so
                    IReadOnlyList<Collider> barriers = map.BarrierBodies();
                    Assert.That(barriers.Count, Is.EqualTo(data.Barriers.Length), data.Name);
                    for (int i = 0; i < barriers.Count; i++)
                    {
                        MapBox b = data.Boxes[data.Barriers[i]];
                        Near(barriers[i].transform.position, new GVec3((float)b.Cx, (float)b.Cy, (float)b.Cz), data.Name + ": barrier " + i);
                    }
                    map.SetBarriers(true);
                    Assert.That(barriers.All(c => c.enabled), Is.True, data.Name);
                    map.SetBarriers(false);
                    Assert.That(barriers.Any(c => c.enabled), Is.False, data.Name);
                    Assert.That(Arena.WorldFor(map).Count, Is.EqualTo(data.Boxes.Length + data.Steps.Length), data.Name + ": the fighters' boxes and the pallets' steps");
                    Assert.That(Arena.WorldFor(map).Map, Is.EqualTo(id));
                }
                finally
                {
                    map.Dispose();
                }
            }
        }

        [Test]
        public void ANumberThisGameHasNotGotIsTheFirstArena()
        {
            foreach (int id in new[] { 0, -1, YardMap.ID, 255 })
                Assert.That(GameMaps.Create(id).Data.Id, Is.EqualTo(Maps.First), "map " + id);
            Assert.That(GameMaps.DataOf(new GreyboxMap()), Is.Null, "a map of no number");
            Assert.That(GameMaps.DataOf(null), Is.Null);
        }

        [Test]
        public void AMatchIsPlayedThroughItsOwnMapsBoxesAndEndsInItsOwnHall()
        {
            using (YardMap.Make())
            {
                IGameMap yard = GameMaps.Create(YardMap.ID);
                Assert.That(yard, Is.InstanceOf<YardMap>());
                Assert.Throws<ArgumentException>(() => Arena.Create(parent.transform, yard, MapWorld.Build(), camera),
                    "the first arena's boxes on another map");
                Assert.That(parent.transform.childCount, Is.Zero, "nothing built for a refused world");

                arena = Arena.Create(parent.transform, yard, camera);
                Assert.That(arena.World.Map, Is.EqualTo(YardMap.ID));
                Assert.That(arena.World.Count, Is.EqualTo(4));
                Assert.That(MapWorld.BarriersOn(arena.World), Is.False);
                arena.Tick(FighterMotion.Dt);
                Assert.That(MapWorld.BarriersOn(arena.World), Is.True, "its own barriers, up in the prep");
                Near(arena.Player.transform.localPosition, yard.Data.SpawnA, "the player at its start");

                // 400 last circles: all over its hall (30 by 12 m to a side, less ZONE_EDGE and a metre), none past it
                double x = 0, z = 0;
                for (int i = 0; i < 400; i++)
                {
                    GVec3 c = arena.ZoneFinalFor(1);
                    x = Math.Max(x, Math.Abs(c.x));
                    z = Math.Max(z, Math.Abs(c.z));
                }
                Assert.That(x, Is.GreaterThan(MapBuilder.HX - Arena.ZONE_EDGE - 1.0).And.LessThanOrEqualTo(25.0), "wider than the first arena's");
                Assert.That(z, Is.GreaterThan(5.0).And.LessThanOrEqualTo(7.0), "and narrower");
            }
        }
    }

    /// <summary>
    /// A stand-in map of its own number, hall and boxes (Yard: no map of the game), drawn as the greybox: what a scene does
    /// with "the map of that number" shows on it whatever maps the game has. Make: the game has it until disposed.
    /// </summary>
    sealed class YardMap : IGameMap
    {
        public const int ID = 250;
        static readonly IReadOnlyDictionary<string, MeshRenderer[]> NoProps = new Dictionary<string, MeshRenderer[]>();
        readonly GreyboxMap drawn = new GreyboxMap();
        public bool Gone;

        /// A longer and narrower hall than the first arena's: a floor, two barriers, a wall.
        public static MapData Yard()
        {
            MapBox Box(int i, double x, double y, double z, double hx, double hy, double hz, bool barrier = false) =>
                new MapBox(i, x, y, z, hx, hy, hz, 1, 0, 0, 0, 1, 0, 0, 0, 1, 0, false, barrier);
            return new MapData(ID, "YARD", 30f, 12f, new GVec3(-28f, 0f, 1f), -1f, new GVec3(28f, 0f, -1f), 2.1415927f,
                new GVec3(0f, 0f, 2f), 40f, new GRect2(-31f, -13f, 62f, 26f), new[]
                {
                    Box(0, 0, -0.5, 0, 40, 0.5, 40), Box(1, -26, 2, 0, 0.15, 2, 3, true), Box(2, 26, 2, 0, 0.15, 2, 3, true),
                    Box(3, 0, 1.5, 0, 2, 1.5, 2),
                });
        }

        public static IDisposable Make() => GameMaps.WithForTests(Yard(), () => new YardMap());

        public MapData Data => Maps.Of(ID);
        public IReadOnlyList<BoxCollider> Colliders => drawn.Root.GetComponentsInChildren<BoxCollider>(true);
        public IReadOnlyDictionary<string, MeshRenderer[]> Props => NoProps;
        public GameObject Root => drawn.Root;
        public Light Sun => drawn.Sun;
        public string MapName => Data.Name;
        public Rect MapRect => new Rect(Data.Rect.position.x, Data.Rect.position.y, Data.Rect.size.x, Data.Rect.size.y);
        public Vector3 SpawnA => GodotSpace.ToUnity(Data.SpawnA);
        public float SpawnAYaw => (float)Data.SpawnAYaw;
        public Vector3 SpawnB => GodotSpace.ToUnity(Data.SpawnB);
        public float SpawnBYaw => (float)Data.SpawnBYaw;
        public Vector3 ZoneCenter => GodotSpace.ToUnity(Data.ZoneCenter);
        public float ZoneStartRadius => Data.ZoneStartRadius;
        public IReadOnlyList<Rect> Obstacles => drawn.Obstacles;
        public IReadOnlyList<Vector3> CoverPoints => drawn.CoverPoints;
        public void Build(Transform parent) => drawn.Build(parent);
        public void SetBarriers(bool on) => drawn.SetBarriers(on);
        public IReadOnlyList<Collider> BarrierBodies() => drawn.BarrierBodies();
        public void ApplyQuality(int g) => drawn.ApplyQuality(g);
        public void Dispose() => Dispose(null);

        public void Dispose(ICollection<Material> keep)
        {
            Gone = true;
            if (Root == null)
                return;
            if (Application.isPlaying)
                Object.Destroy(Root);
            else
                Object.DestroyImmediate(Root);
        }
    }
}
