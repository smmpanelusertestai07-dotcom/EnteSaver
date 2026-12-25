// The frame round a player's picture by his level (Core.Rules/LevelFrames.cs; Tools/art/level_frames.py paints them), wherever his
// picture and his level are drawn: the picture lies in the frame's opening. The app alone shows them (LobbyHooks.LevelFrames).
using UnityEngine;
using WolfArena.Core.Rules;

namespace WolfArena.UI
{
    public static class LevelFrame
    {
        public const string SHEET = UiKit.LOOK_DIR + "level_frames.png";

        static int Of(long level, out Texture2D sheet)
        {
            int frame = LobbyHooks.LevelFrames ? LevelFrames.Of(level) : -1;
            sheet = frame >= 0 ? UiKit.Texture(SHEET) : null;
            return sheet != null ? frame : -1;
        }

        public static bool Has(long level) => Of(level, out _) >= 0;

        /// Where the picture lies when the frame fills `room`: its opening.
        public static Rect Opening(Rect room)
        {
            float w = room.width * LevelFrames.OPENING, h = room.height * LevelFrames.OPENING;
            return new Rect(room.x + (room.width - w) * 0.5f, room.y + (room.height - h) * 0.5f, w, h);
        }

        public static void Draw(ICanvas2D ci, long level, Rect room)
        {
            int i = Of(level, out Texture2D sheet);
            if (i < 0)
                return;
            float w = (float)sheet.width / LevelFrames.COLUMNS, h = (float)sheet.height / LevelFrames.ROWS;
            ci.DrawTextureRectRegion(sheet, room, new Rect(i % LevelFrames.COLUMNS * w, i / LevelFrames.COLUMNS * h, w, h), Color.white);
        }

        /// (the part of the sheet as a mesh wants it: shares, from the bottom left)
        public static void Draw(PolyCanvas ci, long level, Rect room)
        {
            int i = Of(level, out Texture2D sheet);
            if (i < 0)
                return;
            const float W = 1f / LevelFrames.COLUMNS, H = 1f / LevelFrames.ROWS;
            ci.DrawTextureRectRegion(sheet, room, new Rect(i % LevelFrames.COLUMNS * W, 1f - (i / LevelFrames.COLUMNS + 1) * H, W, H), Color.white);
        }
    }
}
