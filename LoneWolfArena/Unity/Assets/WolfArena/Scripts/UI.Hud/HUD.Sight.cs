// The picture of a 2x sight (GROZA, SKS), as the match's screen shows it while one aims: a worn ring of metal with a clear window
// (Resources/Art/Look/sight_2x.png, drawn by Tools/look/make_sight.py), round it the world as it is, and in its middle a marigold nail
// whose point is where the shot goes, with an enemy there the crosshair's vermilion diamond. The man himself is not in the picture
// meanwhile (PlayerCamera.Sighted). Unity's own: in the Godot game these two guns had the red dot's ring.
using System;
using UnityEngine;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        /// Its picture, half of what that shows (of the screen's height; make_sight.py's HALF), and how it comes: there at once, a little
        /// small, whole after SIGHT_S seconds.
        static readonly UiKit.Picture SightPicture = UiKit.PictureOf(UiKit.LOOK_DIR + "sight_2x.png");
        const double SIGHT_HALF = 290.0 / 960.0, SIGHT_FROM = 0.92, SIGHT_S = 0.10;

        double sightT;                         // how long one has looked through it (s)

        bool Has2x => HudKit.Sight(player.CurrentId) == "2x";

        /// One looks through a 2x sight now.
        bool Sighted => player.Alive && !matchOver && player.Ads && Has2x;

        void StepSight(double delta)
        {
            bool has = player != null && Has2x;
            if (has)
                SightPicture.Get();            // (read from the disk with the gun, not with the first aim)
            sightT = has && Sighted ? Math.Min(sightT + delta, SIGHT_S) : 0.0;
        }

        void DrawSight(ICanvas2D ci, Vector2 c)
        {
            Texture2D t = SightPicture.Get();
            if (t == null)
                return;
            double to = 1.0 - sightT / SIGHT_S, half = size.y * SIGHT_HALF * (1.0 - (1.0 - SIGHT_FROM) * to * to);
            ci.DrawTextureRect(t, Rc(c.x - half, c.y - half, half * 2.0, half * 2.0), Color.white);
        }
    }
}
