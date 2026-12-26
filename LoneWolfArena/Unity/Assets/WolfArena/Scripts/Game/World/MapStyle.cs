// The look of each map, one row a map: what its boxes, walls and floor are painted with, its light and its air, and how its
// picture is coloured. Every value stands here once: MapBuilder paints the containers and barrels from the row and hangs its
// lights, MapMaterials paints the hall, MapLook draws the sky's light, the haze and the picture; so a value is put back in one
// place, and another map brings a row of its own (Of).
// THE GAME'S OWN STYLE is working India in the monsoon: nine tenths of a picture are quiet (clay 8F8069, river green 6B7F70,
// old cream CFC4AB, slate 6E787C, brick 96685A, bottle green 55695C), so the loudest thing in it is a fighter. Loud are only
// flood teal 0FA69B (one's own side), vermilion E8452C (danger) and marigold F0A21C (rewards). Those are the colours the
// PICTURE shows: one low warm sun stands under slate clouds, its side of a thing is warmer and lighter than the paint, the
// other cooler and darker, and between the two the paint is what it is called (Tests/Game/World/MapStyleTests.cs works out
// what each paint shows, on LOW and with the sun's own pass, and holds it).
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
        /// River green, and the second half's lighter shade of it: the two containers at the centre, and one by the wall.
        public Color BoxRiver, BoxRiver2;
        public Color BoxBottle;
        public Color BoxBrick;
        /// Clay, and the second half's lighter shade of it: the walk-through containers.
        public Color BoxClay, BoxClay2;
        public Color BoxCream;
        /// The barrels' paints, by the number the layout gives each.
        public Color[] Barrels;

        // ---- the hall (MapMaterials' library: the texture times this)
        public Color Floor;
        /// The walls in two tones: the lower part to a man's height, the upper part and the flat sheets over the doors.
        public Color WallLower, WallUpper, Header;
        /// The lower part at the second start: brick, lighter than a brick container by what the wall's dirt takes (as WallLower is
        /// lighter than a green one), so that a man before it is seen as well as before the others.
        public Color WallFar;
        public Color Truss, Purlin;
        /// The columns, the doors' rails and the walls' ironwork; the windows' frames; the dark iron of the containers, the
        /// forklift and the tank; the plates one walks up the ramps on.
        public Color Steel, Frame, Iron, RampPlate;
        /// The seals of the containers' doors and the tyres; the small dark things (a forklift's seat, the feet of the posts): dark, never
        /// a black hole.
        public Color Rubber, Black;
        /// The roof's sheets from below, and the light of their own that keeps them from being a dark lid.
        public Color Roof, RoofGlow;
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

        /// CARGO CAGE.
        static readonly MapStyle CargoCage = new MapStyle
        {
            BoxRiver = Hex("6b7f70"),
            BoxRiver2 = Hex("56788c"),                           // river blue: the one cool box
            BoxBottle = Hex("5f7466"),
            BoxBrick = Hex("96685a"),
            BoxClay = Hex("8f8069"),
            BoxClay2 = Hex("998a73"),
            BoxCream = Hex("a89e88"),
            Barrels = new[] { Hex("6e787c"), Hex("96685a"), Hex("a89e88"), Hex("6e787c"), Hex("5f7466") },
            Floor = new Color(0.74f, 0.73f, 0.71f),
            WallLower = Hex("728777"),
            WallFar = Hex("9d6d5e"),
            WallUpper = Hex("b5ab95"),
            Header = Hex("b5ab95"),
            Truss = Hex("6e5a4c"),
            Purlin = Hex("5c4b40"),
            Steel = Hex("6e7d76"),
            Frame = Hex("5f6e67"),
            Iron = Hex("6e7d76"),
            RampPlate = new Color(1.23f, 1.28f, 1.26f),          // slate, 8a9396
            Rubber = Hex("2e3533"),
            Black = Hex("2a302f"),
            Roof = new Color(0.62f, 0.66f, 0.66f),
            RoofGlow = new Color(0.24f, 0.26f, 0.26f),
            Shutter = new Color(0.50f, 0.66f, 0.78f),            // the river's blue
            Lamp = new Color(1f, 0.93f, 0.80f),
            LampEnergy = 1.6f,
            WindowPicture = "window_view",
            WindowLight = new Color(1.1f, 1.1f, 1.1f),
            Crate = new Color(1.05f, 1.20f, 1.40f),
            CrateDark = new Color(0.63f, 0.72f, 0.83f),          // the panels inside the crates' light frames
            Pallet = new Color(1.11f, 1.29f, 1.52f),
            PalletDark = new Color(0.96f, 1.11f, 1.30f),
            WoodFloor = new Color(0.83f, 0.97f, 1.24f),
            WoodOpen = new Color(0.83f, 0.97f, 1.24f),
            FloorLine = Hex("d8cdb4"),
            Pipe = Hex("7f574b"),
            FireBox = Hex("985446"),
            Forklift = Hex("5f7164"),
            Post = Hex("c4b9a1"),
            DoorBand = "frame",
            GateBeam = "hazard_box",
            RampSidePicture = "metal_painted",
            RampSideTile = new Vector2(2f, 2f),
            RampSide = Hex("b9ae97"),
            RampTile = 0.7f,
            RampBump = 0.5f,
            RampTread = new Color(0.39f, 0.51f, 0.51f),          // bottle green, 55695c
            RampLine = new Color(1f, 0.78f, 0.155f),             // marigold, f0a21c
            CrateBraces = false,
            NumberPaint = new Color(0.40f, 0.525f, 0.53f),       // bottle green
            SignsOnLow = true,
            GateCurtain = Hex("9fe3db"),                         // (thin: a player looks at the hall through it, and plans)
            GateCurtainAmount = new Vector4(0.02f, 0f, 0f, 0.42f),
            GateDrift = 0.03f,
            GateLine = Hex("0fa69b"),
            GateLineAmount = new Vector4(0.25f, 0.75f, 0.12f, 0f),
            GateAir = new Color(0.84f, 0.90f, 0.86f, 0.02f),
            SunDegrees = new Vector3(-35f, -36f, 0f),
            SunColor = new Color(1f, 0.86f, 0.68f),
            SunEnergy = 0.5f,
            SunLow = 2.5f,
            WallsLit = true,
            FillDegrees = new Vector3(-22f, 144f, 0f),
            FillColor = new Color(0.80f, 0.90f, 1f),
            FillEnergy = 0.30f,
            FillSpecular = 0f,
            Sky = SkyLight.From(new Vector3(0.72f, 0.79f, 0.84f), new Vector3(0.60f, 0.65f, 0.65f), new Vector3(0.43f, 0.40f, 0.34f)),
            SkyLow = 1.2f,
            Haze = Hex("b4c4c8"),
            HazeBegin = 20f,
            HazeEnd = 60f,
            HazeMost = 0.35f,
            SkyTop = Hex("6690ae"),
            SkyHorizon = Hex("d6ded8"),
            GroundHorizon = Hex("8f8b7c"),
            GroundBottom = Hex("6b675b"),
            Saturation = 0.95f,          // (the depth makes every colour stronger than this)
        };

        /// COACH SHED: the first hall's row but for its light, its air and its grey doors. The coaches bring their own paint
        /// (CoachShedArt); late in the day, the sun warmer and from the other side, gold in the air and over the river, and the hall a
        /// little darker, so nobody takes one for the other.
        static readonly MapStyle CoachShed = CargoCage.With(s =>
        {
            s.SunDegrees = new Vector3(-33f, 38f, 0f);
            s.SunColor = new Color(1f, 0.80f, 0.55f);
            s.SunEnergy = 0.5f;
            s.FillDegrees = new Vector3(-22f, -140f, 0f);
            s.FillColor = new Color(0.90f, 0.90f, 0.92f);
            s.FillEnergy = 0.26f;
            s.Sky = SkyLight.From(new Vector3(0.68f, 0.69f, 0.67f), new Vector3(0.58f, 0.57f, 0.51f), new Vector3(0.43f, 0.37f, 0.29f));
            s.Shutter = new Color(0.64f, 0.67f, 0.66f);
            s.WindowLight = new Color(1.25f, 1.10f, 0.85f);
            s.Haze = Hex("d2bc92");
            s.HazeMost = 0.34f;
            s.SkyTop = Hex("7f9cb0");
            s.SkyHorizon = Hex("f2d7a0");
            s.GroundHorizon = Hex("94866f");
            s.GroundBottom = Hex("6f6352");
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
