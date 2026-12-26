// The look of each map, one row a map: what its boxes, walls and floor are painted with, its light and its air, and how its
// picture is coloured. Every value stands here once: MapBuilder paints the containers and barrels from the row and hangs its
// lights, MapMaterials paints the hall, MapLook draws the sky's light, the haze and the picture; so a value is put back in one
// place, and another map brings a row of its own (Of).
// THE GAME'S OWN STYLE is a harbour town on a sunny day, washed clean by the night's rain: warm white and pale blue walls, a light
// grey floor, boxes in clear paint (harbour blue, sky blue, brick, orange, white), warm wood, blue steel, a glass roof with the sky
// over it. Nothing large is green or teal. The light is one warm sun and a cool, light shade; the air is clear. Two things stand
// over the beauty: a fighter is told from the ground at forty metres by his lightness alone, and nothing that is large has the
// yellow of the line round an enemy. The strongest colours are kept small: teal 0FA69B (one's own side), vermilion E8452C (danger),
// marigold F0A21C (rewards, and the lines along the ramps). The colours a row names are paints; what each SHOWS in the picture, on
// LOW and with the sun's own pass, is worked out and held by Tests/Game/World/MapStyleTests.cs.
// Unity only: the Godot game's values and the reasons for the others are in Tools/ported_from/own_look.txt; the tests against
// Godot's goldens build the map with the golden's own values as the row (Current).
using System;
using UnityEngine;

namespace WolfArena.Game.World
{
    /// The sky's light (linear) on a surface, by how far up it looks: Side is what one that looks sideways gets, then the
    /// terms of the height n.y of its normal and of its square, below the horizon and above it (WorldLighting.hlsl's
    /// WorldAmbient, MapLook.Ambient).
    public readonly struct SkyLight
    {
        public readonly Vector3 Side, Below1, Below2, Above1, Above2;

        public SkyLight(Vector3 side, Vector3 below1, Vector3 below2, Vector3 above1, Vector3 above2)
        {
            Side = side;
            Below1 = below1;
            Below2 = below2;
            Above1 = above1;
            Above2 = above2;
        }

        /// The sky's light from what a surface gets that looks straight up, sideways and straight down, bent between them as a
        /// sky bends it (most of the change is near the horizon).
        public static SkyLight From(Vector3 up, Vector3 side, Vector3 down)
        {
            Vector3 above = (up - side) / 0.55f, below = (side - down) / 0.66f;
            return new SkyLight(side, below, below * 0.34f, above, above * -0.45f);
        }
    }

    public sealed class MapStyle
    {
        /// The first map's number (CARGO CAGE).
        public const int CARGO_CAGE = 1;
        /// COACH SHED's (Core.Rules.Map.Maps).
        public const int COACH_SHED = 2;

        // ---- the containers (MapBuilder.LayoutHalf says which stands where; the paint is the placement's colour)
        /// Harbour blue, and the second half's sky blue: the two containers at the centre, and one by the wall.
        public Color BoxBlue, BoxSky;
        public Color BoxOrange;
        public Color BoxBrick;
        /// The walk-through containers: white, and the second half's pale blue.
        public Color BoxOpen, BoxOpen2;
        public Color BoxWhite;
        /// The barrels' paints, by the number the layout gives each.
        public Color[] Barrels;

        // ---- the hall (MapMaterials' library: the texture times this)
        public Color Floor;
        /// The walls in two tones: the lower part to a man's height, the upper part and the flat sheets over the doors.
        /// (the second start's end of the hall has a lower part of its own: MapBuilder.WallRun)
        public Color WallLower, WallLower2, WallUpper, Header;
        public Color Truss, Purlin;
        /// The columns, the doors' rails and the walls' ironwork; the windows' frames; the dark iron of the containers, the
        /// forklift and the tank; the plates one walks up the ramps on.
        public Color Steel, Frame, Iron, RampPlate;
        /// The seals of the containers' doors and the tyres; the small dark things (a forklift's seat, the feet of the posts): dark, never
        /// a black hole.
        public Color Rubber, Black;
        /// The roof's sheets from below, and the light of their own that keeps them from being a dark lid.
        public Color Roof, RoofGlow;
        /// What the roof shows from below by its own daylight (a picture in Art/Textures: a glass roof, 24 m along the hall and 12 m up
        /// its slope) and how light it is; null: sheets of metal in the two paints above, as in the Godot game.
        public string RoofPicture;
        public Color RoofLight = Color.white;
        /// The roll-up doors; the tubes under the roof: their colour and how strong they shine.
        public Color Shutter, Lamp;
        public float LampEnergy;
        /// What lies outside the windows (a picture in Art/Textures, MapMaterials.Window) and how light it is there; null: a white
        /// glow, as in the Godot game.
        public string WindowPicture;
        public Color WindowLight = Color.white;
        public Color Crate, CrateDark, Pallet, PalletDark, WoodFloor, WoodOpen;
        /// The lines painted on the floor, the pipe along the walls, the fire cabinets, the forklift.
        public Color FloorLine, Pipe, FireBox, Forklift;
        /// The posts' light bands (the bollards', the tank's), and which of MapMaterials' paints the light bands at the foot of the
        /// roll-up doors' rails have.
        public Color Post;
        public string DoorBand;
        /// Which of them the beam over a start's mouth has.
        public string GateBeam;
        /// The plates beside the ramps: their picture, the metres one tile of it covers, and the paint over it.
        public string RampSidePicture;
        public Vector2 RampSideTile;
        public Color RampSide;
        /// The plate one walks up the ramps on (its paint: RampPlate): how many of its picture lie on a metre, and how deep the pattern
        /// seems (1: as the picture says).
        public float RampTile, RampBump;
        /// The paint of the bars across the ramps, one for each step up, and of the line along each of their long sides. They are drawn
        /// with the floor's marks, so each is a paint over the old cream of that picture (as NumberPaint); null: neither, as in the
        /// Godot game.
        public Color? RampTread, RampLine;
        /// Whether a plank lies slantwise across each side of a crate.
        public bool CrateBraces;
        /// The hall's number, painted on its shutters and walls: the colour of the paint, times the old cream of the floor marks'
        /// picture, whose right half it is (floor_hatch.png); null: no number. And how much of that picture a frame on the floor
        /// is: its left half (all of it in the Godot game's, which has no number).
        public Color? NumberPaint;
        public Vector2 HatchPart = new Vector2(0.5f, 1f);
        /// Whether that picture takes paints: the hall's number has one, or the ramps have.
        public bool MarksArePainted => NumberPaint.HasValue || RampTread.HasValue || RampLine.HasValue;
        /// Whether the signs (whose start it is, the arrows to the way out) stay on LOW, which leaves the small detail on the roof
        /// and the walls out. (The Godot game takes them away with it.)
        public bool SignsOnLow;

        // ---- the two starts while they are closed (WorldBarrier.shader; colours in sRGB, light added to what is behind)
        /// The curtain across a start's mouth; how strong it is: everywhere, in level bands, in an upright grid, at its foot; and
        /// how strong it drifts about.
        public Color GateCurtain;
        public Vector4 GateCurtainAmount;
        public float GateDrift;
        /// The line on the floor under it; how strong it is: all of it, its middle; and how much of that comes and goes.
        public Color GateLine;
        public Vector4 GateLineAmount;
        /// The air inside a start: its colour, and how thick it is (alpha).
        public Color GateAir;

        // ---- the light (MapBuilder; the rotations in degrees as the Godot game writes a DirectionalLight3D's, colours in sRGB)
        /// The sun: x how far down it shines, y its way round; its colour; its strength; and how many times as strong it is on
        /// LOW, which adds it to the rest of the light before the picture is made. (From MEDIUM up it is drawn in a pass of its
        /// own, which shows the same strength much brighter, and it casts shadows.)
        public Vector3 SunDegrees;
        public Color SunColor;
        public float SunEnergy, SunLow;
        /// Whether the sun reaches the walls.
        public bool WallsLit;
        /// The weak light from the other side: what the far wall throws back.
        public Vector3 FillDegrees;
        public Color FillColor;
        public float FillEnergy;
        /// How much of its highlight the fill gives (Godot's light_specular). 0: none, and the shaders leave the sum out.
        public float FillSpecular;
        /// The sky's light, and how many times as strong it is on LOW.
        public SkyLight Sky;
        public float SkyLow;

        // ---- the air and what is behind everything (MapLook; sRGB)
        /// The haze: its colour, the metres from the camera where it begins and where it is thickest, and how much of the
        /// picture it is there (0..1). The top-down map has none (WorldLook.hlsl).
        public Color Haze;
        public float HazeBegin, HazeEnd, HazeMost;
        public Color SkyTop, SkyHorizon, GroundHorizon, GroundBottom;

        // ---- the picture (MapLook)
        /// The strength of the picture's colours (1: as the light makes them).
        public float Saturation;
        /// How deep its dark parts are (MapLook.DEPTH). One number for every map: the phones' short programs are fitted to it
        /// (WorldShort.HALL, WorldLook.hlsl WorldOutputLow). 0: as in the Godot game.
        public float Depth = 1.2f;

        /// CARGO CAGE: a goods hall by the harbour before noon.
        static readonly MapStyle CargoCage = new MapStyle
        {
            BoxBlue = Hex("4a80b4"),
            BoxSky = Hex("74a8d0"),
            BoxOrange = Hex("dc7a52"),
            BoxBrick = Hex("c0614c"),
            BoxOpen = Hex("cbcac1"),
            BoxOpen2 = Hex("93bbd8"),
            BoxWhite = Hex("d2d0c8"),
            Barrels = new[] { Hex("4a80b4"), Hex("b9594a"), Hex("d2d0c8"), Hex("4a80b4"), Hex("dc7a52") },
            Floor = new Color(0.85f, 0.86f, 0.86f),
            WallLower = Hex("8fb9d8"),
            WallLower2 = Hex("c4785f"),
            WallUpper = Hex("e8e2d2"),
            Header = Hex("e8e2d2"),
            Truss = Hex("b4c1cc"),
            Purlin = Hex("a9b9c6"),
            Steel = Hex("6b93b6"),
            Frame = Hex("4f7a9f"),
            Iron = Hex("6f8699"),
            RampPlate = new Color(1.55f, 1.62f, 1.66f),
            Rubber = Hex("2e3338"),
            Black = Hex("2a2f34"),
            Roof = new Color(0.86f, 0.92f, 0.97f),
            RoofGlow = new Color(0.42f, 0.47f, 0.52f),
            RoofPicture = "roof_sky",
            RoofLight = new Color(1f, 1f, 1f),
            Shutter = new Color(0.50f, 0.70f, 0.90f),
            Lamp = new Color(1f, 0.98f, 0.94f),
            LampEnergy = 1.6f,
            WindowPicture = "window_view",
            WindowLight = new Color(1.1f, 1.1f, 1.1f),
            Crate = new Color(1.20f, 1.28f, 1.32f),
            CrateDark = new Color(0.80f, 0.84f, 0.86f),
            Pallet = new Color(1.22f, 1.34f, 1.44f),
            PalletDark = new Color(1.02f, 1.12f, 1.20f),
            WoodFloor = new Color(0.96f, 1.06f, 1.22f),
            WoodOpen = new Color(0.96f, 1.06f, 1.22f),
            FloorLine = Hex("f4f3ec"),
            Pipe = Hex("b9594a"),
            FireBox = Hex("c4432f"),
            Forklift = Hex("d8754c"),
            Post = Hex("f0eee6"),
            DoorBand = "frame",
            GateBeam = "hazard_box",
            RampSidePicture = "metal_painted",
            RampSideTile = new Vector2(2f, 2f),
            RampSide = Hex("dddcd6"),
            RampTile = 0.7f,
            RampBump = 0.5f,
            RampTread = new Color(0.22f, 0.42f, 0.70f),
            RampLine = new Color(1f, 0.78f, 0.155f),             // marigold, f0a21c
            CrateBraces = false,
            NumberPaint = new Color(0.17f, 0.31f, 0.54f),
            SignsOnLow = true,
            GateCurtain = Hex("a6d8f5"),
            GateCurtainAmount = new Vector4(0.02f, 0f, 0f, 0.52f),
            GateDrift = 0.03f,
            GateLine = Hex("1f9be0"),
            GateLineAmount = new Vector4(0.25f, 0.75f, 0.12f, 0f),
            GateAir = new Color(0.86f, 0.92f, 0.97f, 0.02f),
            SunDegrees = new Vector3(-35f, -36f, 0f),
            SunColor = new Color(1f, 0.93f, 0.80f),
            SunEnergy = 0.58f,
            SunLow = 2.5f,
            WallsLit = true,
            FillDegrees = new Vector3(-22f, 144f, 0f),
            FillColor = new Color(0.80f, 0.90f, 1f),
            FillEnergy = 0.30f,
            FillSpecular = 0f,
            Sky = SkyLight.From(new Vector3(0.74f, 0.82f, 0.92f), new Vector3(0.60f, 0.655f, 0.73f), new Vector3(0.47f, 0.455f, 0.43f)),
            SkyLow = 1.2f,
            Haze = Hex("cfe3f2"),
            HazeBegin = 20f,
            HazeEnd = 60f,
            HazeMost = 0.15f,
            SkyTop = Hex("2f86d2"),
            SkyHorizon = Hex("cfe8f8"),
            GroundHorizon = Hex("b9c0c4"),
            GroundBottom = Hex("8d9499"),
            Saturation = 1f,
        };

        /// COACH SHED: the first hall's row but for its light, its air and its paler blue doors. The coaches and the hall bring their own
        /// paint (CoachShedArt: apricot and warm white walls, a brick coach and a blue one); the same day in the afternoon, the sun
        /// warmer and from the other side, a warm breath in the air, so nobody takes one hall for the other.
        static readonly MapStyle CoachShed = CargoCage.With(s =>
        {
            s.SunDegrees = new Vector3(-33f, 38f, 0f);
            s.SunColor = new Color(1f, 0.90f, 0.70f);
            s.SunEnergy = 0.56f;
            s.FillDegrees = new Vector3(-22f, -140f, 0f);
            s.FillColor = new Color(0.88f, 0.92f, 1f);
            s.FillEnergy = 0.30f;
            s.Sky = SkyLight.From(new Vector3(0.76f, 0.80f, 0.84f), new Vector3(0.64f, 0.655f, 0.67f), new Vector3(0.49f, 0.45f, 0.39f));
            s.Shutter = new Color(0.56f, 0.72f, 0.88f);
            s.WindowLight = new Color(1.10f, 1.04f, 0.96f);
            s.Haze = Hex("e9e2d2");
            s.HazeMost = 0.16f;
            s.SkyTop = Hex("3f8fd4");
            s.SkyHorizon = Hex("fbe9c8");
            s.GroundHorizon = Hex("c0b8a8");
            s.GroundBottom = Hex("948b7d");
        });

        /// This row with a few values of its own.
        MapStyle With(Action<MapStyle> own)
        {
            var row = (MapStyle)MemberwiseClone();
            own(row);
            return row;
        }

        static MapStyle current;

        /// The row of a map by its number. A map without a row of its own is painted as the first one.
        public static MapStyle Of(int map)
        {
            switch (map)
            {
                case COACH_SHED: return CoachShed;
                default: return CargoCage;
            }
        }

        /// The row the next map is built with: set it to Of(the map's number) before the map is built (MapBuilder and
        /// MapMaterials read it as they make the map, MapLook as the map turns its look on). The first map's until then.
        public static MapStyle Current
        {
            get => current ?? (current = Of(CARGO_CAGE));
            set => current = value;
        }

        static Color Hex(string rrggbb) => new Color(Convert.ToInt32(rrggbb.Substring(0, 2), 16) / 255f,
            Convert.ToInt32(rrggbb.Substring(2, 2), 16) / 255f, Convert.ToInt32(rrggbb.Substring(4, 2), 16) / 255f, 1f);
    }
}
