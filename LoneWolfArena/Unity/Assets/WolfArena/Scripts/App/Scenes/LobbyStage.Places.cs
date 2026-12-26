// The empty places in the lobby (Unity's own: alone, the Godot game's hero stands in an empty yard): two pale round platforms
// left and right behind him, half as bright as a friend's, each with a small cream plus over it, so one sees that somebody may
// come. The lobby lays a button over each (Lobby.Lineup.cs) that does what ADD does. They are gone while a friend stands beside
// him and under WARDROBE. One mesh a part for the two of them: three draws.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage : IPlacesStage
    {
        /// <summary>The place on his left hand (Godot's space); the other one lies across from it.</summary>
        public static readonly Vector3 PLACE_AT = new Vector3(1.9f, 0f, -3.6f);

        /// <summary>A place's ring and the faint light on its plate, half as strong as a friend's ring (RING_ALPHA).</summary>
        public static readonly Color PLACE_COLOR = UiColor.WithAlpha(UiKit.TEXT, RING_ALPHA * 0.5f);

        /// <summary>The plus: its colour, its middle's height, its size and how thick its bars are (m).</summary>
        public static readonly Color PLUS_COLOR = UiColor.WithAlpha(UiKit.TEXT_DIM, 0.85f);
        public const float PLUS_Y = 0.42f, PLUS_SIZE = 0.2f, PLUS_BAR = 0.05f;

        // the ring on the plate and the light inside it, from its middle out (as RING_OFFSETS)
        static readonly float[] PLACE_OFFSETS = { 0f, 0.8f, 0.85f, 0.89f, 0.94f, 1f };
        static readonly Color[] PLACE_COLORS =
        {
            new Color(1f, 1f, 1f, 0.3f), new Color(1f, 1f, 1f, 0.3f), Color.white, Color.white, new Color(1f, 1f, 1f, 0f), new Color(1f, 1f, 1f, 0f),
        };

        /// <summary>The two empty places.</summary>
        public GameObject Places { get; private set; }

        void BuildPlaces()
        {
            Places = new GameObject("Places");
            Places.transform.SetParent(Root.transform, false);
            const float r = LineupRules.PLATFORM_R_MEMBER, h = LineupRules.LINEUP_TOP;
            Part("PlaceDiscs", Places.transform, Both(Cylinder("PlaceDisc", r, r * 1.06f, h, true, true), h * 0.5f), plateMat, Vector3.zero, Vector3.one);
            Part("PlaceRings", Places.transform, Both(Quad("PlaceRing", new Vector2(r * 2f, r * 2f), true), h + 0.004f),
                Unshaded("PlaceRing", PLACE_COLOR, true, Gradient("PlaceRing", 64, 64, true, PLACE_OFFSETS, PLACE_COLORS)), Vector3.zero, Vector3.one);
            Part("PlacePluses", Places.transform, Both(Plus(), PLUS_Y), Unshaded("PlacePlus", PLUS_COLOR), Vector3.zero, Vector3.one);
        }

        // a plus that stands and faces the camera, round its own middle
        Mesh Plus()
        {
            const float s = PLUS_SIZE * 0.5f, b = PLUS_BAR * 0.5f;
            var parts = new CombineInstance[3];
            foreach (var (i, size, x) in new[] { (0, new Vector2(PLUS_BAR, PLUS_SIZE), 0f), (1, new Vector2(s - b, PLUS_BAR), -(s + b) * 0.5f), (2, new Vector2(s - b, PLUS_BAR), (s + b) * 0.5f) })
                parts[i] = new CombineInstance { mesh = Quad("PlacePlus" + i, size, false), transform = Matrix4x4.Translate(new Vector3(x, 0f, 0f)) };
            return Joined("PlacePlus", parts);
        }

        // `one` at both places, `y` up, as one mesh
        Mesh Both(Mesh one, float y)
        {
            Vector3 at = GodotVec.ToUnity(PLACE_AT);
            return Joined(one.name + "s", new CombineInstance { mesh = one, transform = Matrix4x4.Translate(new Vector3(-at.x, y, at.z)) },
                new CombineInstance { mesh = one, transform = Matrix4x4.Translate(new Vector3(at.x, y, at.z)) });
        }

        Mesh Joined(string name, params CombineInstance[] parts)
        {
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(parts, true, true, false);
            made.Add(mesh);
            return mesh;
        }

        /// <summary>Whether the empty places stand: he is alone, and no WARDROBE.</summary>
        void ShowPlaces(bool on)
        {
            if (Places != null && Places.activeSelf != on)
                Places.SetActive(on);
        }

        /// <summary>IPlacesStage: where place `i` (0 left, 1 right on the screen) is on `panel`, its plate and its plus; false while
        /// it does not stand. Allocates nothing.</summary>
        public bool PlaceBox(int i, IPanel panel, out Rect box)
        {
            box = default;
            Camera cam = Camera;
            if (Places == null || cam == null || panel == null || !Places.activeInHierarchy)
                return false;
            const float top = PLUS_Y + PLUS_SIZE * 0.5f, r = LineupRules.PLATFORM_R_MEMBER;
            Vector3 foot = GodotVec.ToUnity(PLACE_AT);
            foot.x = i == 0 ? -foot.x : foot.x;
            foot = Places.transform.TransformPoint(foot);
            Vector2 low = RuntimePanelUtils.CameraTransformWorldToPanel(panel, foot, cam);
            Vector2 high = RuntimePanelUtils.CameraTransformWorldToPanel(panel, foot + new Vector3(0f, top, 0f), cam);
            float metre = (low.y - high.y) / top;
            box = new Rect(low.x - r * metre, high.y - 0.1f * metre, 2f * r * metre, low.y - high.y + 0.2f * metre);
            return true;
        }
    }
}
