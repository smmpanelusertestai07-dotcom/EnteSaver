// EditMode tests of where things stand on the big map's two pages: every landing's disc means itself under a thumb, two discs that
// lie close share the room between them, and the button lies clear of the map on every shape of screen.
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Save;

namespace WolfArena.UI.Hud.Tests
{
    public class BayMapPagesTests
    {
        static readonly Vector2[] PAGES = { new Vector2(1280f, 576f), new Vector2(1600f, 720f), new Vector2(1280f, 720f), new Vector2(1280f, 800f), new Vector2(1280f, 960f) };

        BaySpot[] landings;

        [SetUp]
        public void SetUp()
        {
            HudLayout.Inset = GVec2.ZERO;
            landings = new BayMap(Resources.Load<TextAsset>("Art/map/bay/bay").bytes).Landings;
        }

        [Test]
        public void ADiscMeansItselfAndTheRoomBetweenTwoIsShared()
        {
            foreach (Vector2 page in PAGES)
            {
                Rect map = BayLandPage.MapRect(page);
                for (int i = 0; i < landings.Length; i++)
                {
                    Vector2 at = BayLandPage.Spot(landings[i], map);
                    Assert.IsTrue(map.Contains(at), "landing " + i + " lies beside the map");
                    Assert.AreEqual(i, BayLandPage.Touched(at, landings, page), "landing " + i + " at " + page);
                    for (int k = 0; k < landings.Length; k++)
                    {
                        if (k == i)
                            continue;
                        Vector2 other = BayLandPage.Spot(landings[k], map);
                        Assert.AreEqual(i, BayLandPage.Touched(Vector2.Lerp(at, other, Mathf.Min(0.45f, 30f / 720f * page.y / Vector2.Distance(at, other))), landings, page),
                            "a thumb nearer to landing " + i + " than to " + k + " at " + page);
                        Assert.Greater(Vector2.Distance(at, other), 44f / 720f * page.y, "the discs " + i + " and " + k + " lie over each other at " + page);
                    }
                }
                Assert.AreEqual(-1, BayLandPage.Touched(map.center, landings, page), "the middle of the map is no landing");
            }
        }

        [Test]
        public void GoLiesClearOfTheMapAndInsideThePage()
        {
            foreach (var inset in new[] { new GVec2(0f, 0f), new GVec2(44f, 0f), new GVec2(0f, 44f) })
                foreach (Vector2 page in PAGES)
                {
                    HudLayout.Inset = inset;
                    Rect go = BayLandPage.GoRect(page), map = BayLandPage.MapRect(page);
                    Assert.IsFalse(go.Overlaps(map), "GO lies over the map at " + page);
                    Assert.IsTrue(go.xMax <= page.x - inset.y && go.yMax <= page.y && map.xMin >= inset.x, "GO " + go + " at " + page);
                    Assert.GreaterOrEqual(go.width, 0.25f * page.y, "GO is no wider than a thumb at " + page);
                    Assert.GreaterOrEqual(go.height, 0.12f * page.y);
                }
            HudLayout.Inset = GVec2.ZERO;
        }

        [Test]
        public void TheSignOfTheMarkStandsOverItsSpotOrPointsThereFromTheSide()
        {
            foreach (Vector2 page in PAGES)
            {
                Vector2 at = BayHud.SignAt(new Vector3(0.5f, 0.55f, 80f), page, out float way);
                Assert.IsTrue(float.IsNaN(way), "it lies before him");
                Assert.AreEqual(page.y * 0.45f, at.y, 0.01f);
                at = BayHud.SignAt(new Vector3(1.4f, 0.5f, 80f), page, out way);
                Assert.AreEqual(0f, way, 0.001f, "it lies to the right");
                Assert.That(at.x, Is.InRange(page.x * 0.6f, page.x - page.y * 0.12f));
                at = BayHud.SignAt(new Vector3(-0.4f, 0.5f, 80f), page, out way);
                Assert.AreEqual(Mathf.PI, Mathf.Abs(way), 0.001f, "it lies to the left");
                Assert.That(at.x, Is.InRange(page.y * 0.12f, page.x * 0.4f));
                // (behind him the camera's picture is turned round: what lies behind and to the right comes with x under the middle)
                Vector2 before = BayHud.SignAt(new Vector3(400f, 0.4f, 0.01f), page, out _), behind = BayHud.SignAt(new Vector3(-400f, 0.6f, -0.01f), page, out way);
                Assert.Less(Vector2.Distance(before, behind), page.y * 0.02f, "the sign jumps as it goes out of his side");
                Assert.AreEqual(0f, way, 0.001f);
            }
        }

        [Test]
        public void OnesPinStandsOnTheSmallMapAndAtItsFrameWhenItLiesFartherOff()
        {
            HUD hud = HUD.Create(null, new ScriptedTouchSource(), false);
            try
            {
                hud.Size = new Vector2(1280f, 720f);
                hud.ReloadLayout();
                var arena = new FakeArena { MapRectNow = new Rect(-BayMap.HALF, -BayMap.HALF, 2f * BayMap.HALF, 2f * BayMap.HALF) };
                hud.Bind(new FakeKitControls(), arena);
                var map = new HudMinimap();
                map.Bind(hud, arena);
                map.Place(new Rect(0f, 0f, 170f, 170f), 1.0);
                var places = new Pinned();
                Assert.AreEqual(0, Heads(map), "a pin in a match without one");
                map.Places = places;
                Assert.AreEqual(0, Heads(map));
                places.Mark = new Vector2(10f, -12f);
                Assert.AreEqual(1, Heads(map), "the pin near by");
                places.Mark = new Vector2(190f, -12f);
                Assert.AreEqual(1, Heads(map), "the pin far off");
                map.Dispose();
            }
            finally
            {
                Object.DestroyImmediate(hud.gameObject);
            }
        }

        [Test]
        public void TheLightLevelKeepsTheMapsPictureWhole() =>
            Assert.IsTrue(Resources.Load<Texture2D>("Art/map/bay/bay_map").ignoreMipmapLimit, "the small map shows a third of it: half its size would be a blur");

        // the marigold discs on the small map
        static int Heads(HudMinimap map)
        {
            var canvas = new RecordingCanvas(new Letters());
            map.DrawOn(canvas);
            int n = 0;
            foreach (CanvasCall c in canvas.Calls)
                if (c.Op == "draw_circle" && c["color"] is Color color && color == (Color)new Color32(0xF0, 0xA2, 0x1C, 255))
                {
                    var at = (Vector2)c["position"];
                    Assert.That(at.x, Is.InRange(4f, 166f));
                    Assert.That(at.y, Is.InRange(-30f, 166f));
                    n++;
                }
            return n;
        }

        sealed class Pinned : IMapPlaces
        {
            public Vector2? Mark { get; set; }
            public int Count => 0;
            public int Yours => -1;
            public double Told(int i) => -1.0;
            public bool Broken(int i) => false;
            public void Corners(int i, Vector2[] four) { }
        }

        sealed class Letters : ITextMetrics
        {
            public float StringWidth(string fontKind, string text, int fontSize) => 0.5f * fontSize * text.Length;
            public float Ascent(string fontKind, int fontSize) => 0.75f * fontSize;
            public float Descent(string fontKind, int fontSize) => 0.25f * fontSize;
        }
    }
}
