// The mode page's pick of the hall: TRAINING GROUND is played in the one the player taps here, on this phone alone. Where a
// match with others is played the match server says (a custom room's host picks on its form: RoomsScreen.Create.cs).
using System;
using System.Globalization;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Map;
using WolfArena.Game.World;

namespace WolfArena.UI
{
    public sealed partial class ModePage
    {
        UiBox halls;

        /// <summary>The picture's name of the hall; and for TRAINING GROUND the halls as tiles at its lower right, the picked one with the
        /// tick.</summary>
        void FillHalls(string m)
        {
            Drop(halls);
            halls = null;
            bool training = string.Equals(m, "training", StringComparison.Ordinal);
            int played = training ? GameMaps.OfPractice(Game) : Maps.First;
            Arena.text = Halls.Name(played);
            if (!training)
                return;
            halls = new UiBox(false) { name = "HallTiles" };
            halls.Separation = 10;
            halls.style.position = Position.Absolute;
            halls.style.right = UiKit.TOUCH_MIN + 14f;           // (clear of the picture help's mark in the corner)
            halls.style.bottom = 16f;
            foreach (int map in Maps.Ids)
                halls.AddChild(HallTile(map, map == played));
            picture.Add(halls);
        }

        UiButton HallTile(int map, bool on)
        {
            Texture2D pic = Halls.Picture(map);
            var b = lobby.DrawnButton("HallTile_" + map.ToString(CultureInfo.InvariantCulture),
                (ci, btn) => Halls.DrawTile(ci, map, pic, on, btn.IsPressed()));
            b.CustomMinimumSize = new Vector2(158f, 88f);
            UiLayout.SetMeta(b, "on", on);
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                var game = Game;
                if (game == null)
                    return;
                game.TrainingMap = map;
                lobby.RefreshMode();
            };
            return b;
        }
    }
}
