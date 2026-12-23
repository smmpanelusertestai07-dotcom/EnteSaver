// The look of each map, one row a map: what its boxes, walls and floor are painted with and how its picture is coloured.
// Every value stands here once: MapBuilder paints the containers and barrels from the row, MapMaterials the materials of
// the hall, MapLook the picture; so a value is put back in one place, and another map brings a row of its own (Of).
// THE GAME'S OWN STYLE is working India in the monsoon: nine tenths of a picture are quiet (clay 8F8069, river green 6B7F70,
// old cream CFC4AB, slate 6E787C, brick 96685A, bottle green 55695C), so the loudest thing in it is a fighter. Loud are only
// flood teal 0FA69B (one's own side), vermilion E8452C (danger) and marigold F0A21C (rewards). Those are the colours the
// PICTURE shows; a paint here is lighter than the colour it gives, because the hall's light takes some of it
// (Tests/Game/World/MapStyleTests.cs works out what each paint shows, on LOW and with the sun's own pass, and holds it).
// Unity only: the Godot game's values and the reasons for the others are in Tools/ported_from/own_look.txt; the tests against
// Godot's goldens build the map with the golden's own values as the row (Current).
using System;
using UnityEngine;

namespace WolfArena.Game.World
{
    public sealed class MapStyle
    {
        /// The first map's number (CARGO CAGE).
        public const int CARGO_CAGE = 1;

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
        public Color Truss, Purlin;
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
        /// Whether a plank lies slantwise across each side of a crate.
        public bool CrateBraces;
        /// The hall's number, painted on its shutters and walls: the colour of the paint, times the old cream of the floor marks'
        /// picture, whose right half it is (floor_hatch.png); null: no number. And how much of that picture a frame on the floor
        /// is: its left half (all of it in the Godot game's, which has no number).
        public Color? NumberPaint;
        public Vector2 HatchPart = new Vector2(0.5f, 1f);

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

        // ---- the picture (MapLook)
        /// The strength of the picture's colours (1: as the light makes them).
        public float Saturation;

        /// CARGO CAGE.
        static readonly MapStyle CargoCage = new MapStyle
        {
            BoxRiver = Hex("89a290"),
            BoxRiver2 = Hex("95ab98"),
            BoxBottle = Hex("738e7d"),
            BoxBrick = Hex("bd8473"),
            BoxClay = Hex("ac9a7f"),
            BoxClay2 = Hex("b4a289"),
            BoxCream = Hex("c5bba3"),
            Barrels = new[] { Hex("8c989d"), Hex("bd8473"), Hex("c5bba3"), Hex("8c989d"), Hex("738e7d") },
            Floor = new Color(0.80f, 0.76f, 0.70f),
            WallLower = Hex("a9c7b0"),
            WallUpper = Hex("f6e9cb"),
            Header = Hex("f6e9cb"),
            Truss = Hex("6e5a4c"),
            Purlin = Hex("5c4b40"),
            Crate = new Color(1.27f, 1.42f, 1.57f),
            CrateDark = new Color(1.09f, 1.19f, 1.28f),
            Pallet = new Color(1.32f, 1.48f, 1.64f),
            PalletDark = new Color(1.13f, 1.24f, 1.34f),
            WoodFloor = new Color(0.83f, 0.97f, 1.24f),
            WoodOpen = new Color(0.83f, 0.97f, 1.24f),
            FloorLine = Hex("e9e0c8"),
            Pipe = Hex("96685a"),
            FireBox = Hex("a4574a"),
            Forklift = Hex("89a290"),
            Post = Hex("d9cfb6"),
            DoorBand = "black",
            GateBeam = "hazard_box",
            RampSidePicture = "metal_painted",
            RampSideTile = new Vector2(2f, 2f),
            RampSide = Hex("ece1c6"),
            CrateBraces = false,
            NumberPaint = new Color(0.40f, 0.525f, 0.53f),       // bottle green
            GateCurtain = Hex("e3efe8"),
            GateCurtainAmount = new Vector4(0.10f, 0f, 0f, 0.42f),
            GateDrift = 0.12f,
            GateLine = Hex("0fa69b"),
            GateLineAmount = new Vector4(0.25f, 0.75f, 0.12f, 0f),
            GateAir = new Color(0.84f, 0.90f, 0.86f, 0.06f),
            Saturation = 1.05f,
        };

        static MapStyle current;

        /// The row of a map by its number. A map without a row of its own is painted as the first one.
        public static MapStyle Of(int map)
        {
            switch (map)
            {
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
