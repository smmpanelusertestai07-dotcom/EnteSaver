// The halls as the pages show them: each map's picture and its name (Core.Rules.Map.Maps), and the tile that picks one, the
// same on a custom room's form and on the practice page.
using UnityEngine;
using WolfArena.Core.Rules.Map;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.UI
{
    public static class Halls
    {
        const string COACH_SHED = UiKit.MAP_DIR + "coach_shed/hall.jpg";
        const string CARGO_CAGE = "mode_lonewolf.jpg";

        /// <summary>The hall's picture (the first one's: two players in it).</summary>
        public static Texture2D Picture(int map) => UiKit.Texture(map == Maps.CoachShed ? COACH_SHED : CARGO_CAGE);

        /// <summary>Its name, in capitals.</summary>
        public static string Name(int map) => Maps.OrFirst(map).Name;

        /// <summary>The hall picked for TRAINING GROUND as the lobby's card writes it, "Cargo Cage".</summary>
        public static string PracticeWord(GameState game) => LobbyRules.HallWord(Name(GameMaps.OfPractice(game)));

        /// <summary>room_create.gd _map_tile: the hall as a picture with its name on a dark strip; the chosen one with a teal frame
        /// and a tick, another a little darker.</summary>
        public static void DrawTile(ICanvas2D ci, int map, Texture pic, bool chosen, bool held)
        {
            var r = new Rect(Vector2.zero, ci.Size);
            RoomsScreen.DrawMap(ci, pic, r);
            if (!chosen || held)
                ci.DrawRect(r, new Color(0f, 0f, 0f, held ? 0.72f : 0.3f));
            ci.DrawRect(new Rect(0f, r.yMax - 24f, r.width, 24f), UiColor.WithAlpha(UiKit.GLASS, 0.62f));
            HudDraw.Text(ci, Name(map), new Vector2(r.center.x, r.yMax - 12f), 17, chosen ? UiKit.TEXT : UiKit.TEXT_DIM, 1, 0, "heavy");
            if (chosen)
            {
                ci.DrawRect(new Rect(1.5f, 1.5f, r.width - 3f, r.height - 3f), UiKit.ACCENT, false, 3f);
                LobbyDialogs.DrawTickCorner(ci, r.size, 26f);
            }
            else
            {
                ci.DrawRect(new Rect(0.5f, 0.5f, r.width - 1f, r.height - 1f), UiColor.WithAlpha(UiKit.LINE, 0.18f), false, 1f);
            }
        }
    }
}
