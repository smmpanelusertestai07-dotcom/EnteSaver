// The Godot game's own values as a map's row (MapStyle): what the goldens in Goldens/World were made with. A test against
// such a golden builds the map with it (Use), so the port is still compared with the game value by value; the row the game
// ships with is MapStyleTests'. The numbers are scripts/map_builder.gd's and scripts/map_kit.gd's at the pin.
using System;
using UnityEngine;
using WolfArena.Game.World;

namespace WolfArena.Game.Tests.World
{
    internal static class GodotRow
    {
        public static readonly MapStyle Row = new MapStyle
        {
            BoxRiver = Hex("67b2e6"),
            BoxRiver2 = Hex("7dc3ec"),
            BoxBottle = Hex("2c5aa6"),
            BoxBrick = Hex("a63f2c"),
            BoxClay = Hex("e27a24"),
            BoxClay2 = Hex("e8892e"),
            BoxCream = Hex("e4d5aa"),
            Barrels = new[] { Hex("2f63b0"), Hex("c0362c"), Hex("e6b422"), Hex("2f63b0"), Hex("3d8a52") },
            Floor = new Color(0.74f, 0.74f, 0.75f),
            WallLower = Hex("eb9a32"),
            WallUpper = Hex("e6eaf0"),
            Header = Hex("e6eaf0"),
            Truss = Hex("5e3a26"),
            Purlin = Hex("4f3122"),
            Crate = new Color(1.0f, 0.97f, 0.93f),
            CrateDark = new Color(0.66f, 0.6f, 0.55f),
            Pallet = new Color(1.15f, 1.05f, 0.9f),
            PalletDark = new Color(0.75f, 0.68f, 0.6f),
            WoodFloor = new Color(0.78f, 0.6f, 0.42f),
            WoodOpen = new Color(0.78f, 0.6f, 0.42f),
            FloorLine = Hex("e8b71a"),
            Pipe = Hex("b8221c"),
            FireBox = Hex("c81e1e"),
            Forklift = Hex("f0a818"),
            Post = Hex("f2c200"),
            DoorBand = "yellow",
            GateBeam = "hazard",
            RampSidePicture = "hazard_stripes",
            RampSideTile = new Vector2(4f, 1f),
            RampSide = new Color(1f, 1f, 1f),
            CrateBraces = true,
            HatchPart = Vector2.one,
            GateCurtain = new Color(1f, 0.13f, 0.07f),
            GateCurtainAmount = new Vector4(0.12f, 0.16f, 0.5f, 1.3f),
            GateDrift = 0f,
            GateLine = new Color(1f, 0.16f, 0.08f),
            GateLineAmount = new Vector4(0.6f, 1.6f, 0.2f, 0f),
            GateAir = new Color(1f, 0.12f, 0.08f, 0.2f),
            Saturation = 1.18f,
        };

        /// The golden's row for the maps built until the returned object is disposed; then the row that was there.
        public static IDisposable Use() => new Turn(Row);

        /// Another row for the maps built until the returned object is disposed.
        public static IDisposable Use(MapStyle row) => new Turn(row);

        sealed class Turn : IDisposable
        {
            readonly MapStyle before = MapStyle.Current;

            public Turn(MapStyle row) => MapStyle.Current = row;

            public void Dispose() => MapStyle.Current = before;
        }

        static Color Hex(string rrggbb) => new Color(Convert.ToInt32(rrggbb.Substring(0, 2), 16) / 255f,
            Convert.ToInt32(rrggbb.Substring(2, 2), 16) / 255f, Convert.ToInt32(rrggbb.Substring(4, 2), 16) / 255f, 1f);
    }
}
