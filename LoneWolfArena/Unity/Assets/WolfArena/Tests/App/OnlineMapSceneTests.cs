// mapslot lane, tests only: Assets/WolfArena/Tests/App/OnlineMapSceneTests.cs (PlayMode, WolfArena.App.Tests).
// The online match's scene stands on the map its room plays (TeamArenaNetEntry): the seat's, from the first frame when the
// lobby found the seat (Searches.SeatMatch), a frame after the seat when the scene searched itself, and the one the room's
// WELCOME names, which has the last word. The sockets stay connecting and nothing is sent; the seats are handed by the test,
// and the WELCOMEs put into the match's view.
using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using WolfArena.Core;
using WolfArena.Core.Rules.Map;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Game.World;
using WolfArena.Net.Protocol.Match;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    public class OnlineMapSceneTests
    {
        const string Room = "q-0123456789abcdef01234567";

        GameState game;
        IDisposable yard;
        Func<Transform, Rect, Action<Texture2D>, IEnumerator> drawBefore;
        readonly List<Rect> drawn = new List<Rect>();

        sealed class StillCloud : ICloudLink
        {
            public string MyId => "0123456789abcdef0123456789abcdef";
            public bool HasIdentity() => true;
            public bool InMatchNow() => false;
            public void ProgressBack() { }
            public string PublicKeyPem() => "";
            public string SignText(string text) => "";
            public string RoomTid => "";
            public string JoinState => "";
            public string JoiningCode() => "";
            public string RoomStartedCode() => "";
            public bool InSession() => false;
            public bool SessionMulti => false;
            public GDict Group => null;
        }

        [SetUp]
        public void TheAppsServicesSendingNothing()
        {
            Services.Reset();
            Searches.TakeSeated();
            var log = new NetarenaHooksTests.LinesLog();
            var files = new NetarenaHooksTests.MemoryStore();
            game = new GameState(files, new NetarenaHooksTests.StillClock(), null, log);
            game.LoadAll();
            Services.Register<GameState>(game);
            Services.Register<IFileStore>(files);
            Services.Register(new ServerApi(null, new NetarenaHooksTests.StillClock(), files, game, log) { Cloud = new StillCloud() });
            Services.Register<INetFactory>(new NetarenaHooksTests.ConnectingNet());
            NetarenaHooks.NewHud = _ => new NetarenaHooksTests.MatchHud();
            yard = YardMap.Make();
            drawn.Clear();
            drawBefore = ArenaMinimap.Draw;
            ArenaMinimap.Draw = Drawn;
        }

        [UnityTearDown]
        public IEnumerator LeaveAnEmptyScene()
        {
            Scene s = SceneManager.GetSceneByName(SceneNames.TeamArenaNet);
            if (s.IsValid() && s.isLoaded)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("OnlineMapSceneTests.Empty"));
                yield return SceneManager.UnloadSceneAsync(s);
            }
            ArenaMinimap.Draw = drawBefore;
            NetarenaHooks.NewHud = null;
            yard.Dispose();
            Searches.TakeSeated();
            Services.Reset();
        }

        // the minimap's picture of each map that asked for one, a frame after it did
        IEnumerator Drawn(Transform ground, Rect rect, Action<Texture2D> done)
        {
            yield return null;
            if (ground == null)
                yield break;
            drawn.Add(rect);
            done(new Texture2D(4, 4) { name = "Minimap (test)" });
        }

        // a DUO seat on `map` (0: wa-api names none), as the lobby's search or the scene's own gets it, handed to the scene
        static MatchSearch Seated(int map)
        {
            var search = new MatchSearch((body, done) =>
            {
                if (GV.Truthy(body.Get("leave", false)))
                    return;
                var data = new GDict();
                data["ok"] = true;
                data["room"] = Room;
                data["slot"] = 1.0;
                data["team"] = 0.0;
                data["mode"] = (double)MatchMode.Duo;
                data["url"] = "wss://wa-match.example/v1/match/" + Room;
                data["ticket"] = "t.t";
                if (map != 0)
                    data["map"] = (double)map;
                done(new ServerReply { Ok = true, Data = data, Err = "", Code = 200 });
            });
            search.Quick((int)MatchMode.Duo, MatchProtocol.Proto, MatchProtocol.Numbers);
            Assert.That(search.State, Is.EqualTo(MatchSearchState.Seated));
            Searches.Hand(search);
            return search;
        }

        static void Welcome(OnlineMatch match, int map)
        {
            var w = new MatchWelcome
            {
                Proto = MatchProtocol.Proto, Numbers = MatchProtocol.Numbers, You = 1, Team = 0, Mode = (byte)MatchMode.Duo,
                Map = (byte)map, TickHz = MatchProtocol.TickHz, SnapEvery = 2, InputBatch = 2, MaxPlayers = 4, Rounds = 5,
                RuleFlags = RuleFlags.Throw | RuleFlags.Zone, Hp = 200, Speed = 100, Jump = 100, GunMode = (byte)GunMode.Pick,
                Gun = MatchProtocol.None,
            };
            Assert.That(match.Session.Client.View.OnWelcome(in w, 0), Is.True);
        }

        static IEnumerator Until(Func<bool> done, string what, float seconds = 60f)
        {
            float until = Time.realtimeSinceStartup + seconds;
            while (!done())
            {
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), what);
                yield return null;
            }
        }

        static TeamArenaNetEntry Entry => Object.FindAnyObjectByType<TeamArenaNetEntry>();

        static IEnumerator Opened()
        {
            new SceneFlow().GotoArena();
            yield return Until(() => Entry != null && Entry.Match != null, "TeamArenaNetEntry begins the match");
        }

        [UnityTest]
        public IEnumerator TheSceneOpensOnTheSeatsMapAndTheRoomsWelcomeHasTheLastWord()
        {
            MatchSearch seated = Seated(YardMap.ID);
            game.TeamMatch = Searches.SeatMatch(seated.Seat);
            Assert.That(Maps.OfMatch(game.TeamMatch), Is.EqualTo(YardMap.ID), "the seat's map goes with the match");
            yield return Opened();
            TeamArenaNetEntry entry = Entry;
            var first = entry.Map as YardMap;
            Assert.That(first, Is.Not.Null, "built once, as the scene opens: the seat's map");
            var arena = entry.Match.GetComponent<OnlineArenaView>();
            Assert.That(arena.Map, Is.SameAs(first));
            Assert.That(arena.MapRect, Is.EqualTo(first.MapRect), "the minimap's ground");
            for (int i = 0; i < 4; i++)
                yield return null;
            Assert.That(entry.Map, Is.SameAs(first), "and it stays");
            Assert.That(drawn, Is.EqualTo(new[] { first.MapRect }));
            ZoneWall flood = arena.Flood;
            Assert.That(flood.Root != null, Is.True, "the flood is made with the map");

            // the room says it plays the same: nothing to do; it plays the first arena: the scene goes over to that
            Welcome(entry.Match, YardMap.ID);
            yield return null;
            Assert.That(entry.Map, Is.SameAs(first));
            Welcome(entry.Match, Maps.CargoCage);
            yield return null;
            var cargo = entry.Map as MapBuilder;
            Assert.That(cargo, Is.Not.Null, "the room's map");
            Assert.That(first.Gone, Is.True, "the map before is taken down");
            Assert.That(arena.Map, Is.SameAs(cargo), "the match's view goes over to it");
            Assert.That(arena.MapRect, Is.EqualTo(cargo.MapRect));
            for (int i = 0; i < 4; i++)
                yield return null;
            Assert.That(first.Root == null, Is.True, "nothing of it is left in the scene");
            Assert.That(drawn, Is.EqualTo(new[] { first.MapRect, cargo.MapRect }), "the minimap's picture anew");
            Assert.That(arena.MinimapTexture, Is.Not.Null);
            Assert.That(flood.Root == null, Is.True, "the flood over the map before goes with it");
            Assert.That(arena.Flood.Root != null, Is.True, "and one over this map's own floors is there");

            // a room on a map this game has not got (it never seats a phone there): the scene stands as it is
            Welcome(entry.Match, 199);
            yield return null;
            Assert.That(entry.Map, Is.SameAs(cargo));
        }

        [UnityTest]
        public IEnumerator ASearchOfTheScenesOwnGoesOverToItsSeatsMap()
        {
            // PLAY AGAIN: the last match's team_match, on the first arena; the new seat's room plays the yard
            MatchSearch last = Seated(0);
            Assert.That(last.Seat.Map, Is.EqualTo(Maps.First));
            game.TeamMatch = Searches.SeatMatch(last.Seat);
            Seated(YardMap.ID);
            yield return Opened();
            TeamArenaNetEntry entry = Entry;
            yield return Until(() => entry.Map is YardMap, "the seat's map");
            Assert.That(entry.Match.GetComponent<OnlineArenaView>().Map, Is.SameAs(entry.Map));
            Assert.That(Object.FindObjectsByType<MapNavMesh>(FindObjectsSortMode.None), Is.Empty, "the first arena is gone (the yard has no navigation)");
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
