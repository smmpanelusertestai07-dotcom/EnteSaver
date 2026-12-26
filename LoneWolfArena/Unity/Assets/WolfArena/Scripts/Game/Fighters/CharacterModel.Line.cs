// Settings lane: THE LINE ROUND AN ENEMY (SETTINGS > IN-MATCH > INFORMATION > ENEMIES > Enemy outline; Unity's own look of the Godot
// game's red outline). SetOutline only says whose side a fighter is on. The line is drawn while all of this is true (LineNow): the
// setting is on; he is on the other side; he is up (one who is out or knocked down has none); the camera does not follow him (after
// one's own death it looks over the killer's shoulder); and he is near. It is whole up to LINE_WHOLE_M, thins out from there and is
// gone at LINE_GONE_M (CharacterOutline.shader's vertex stage), and a little further off the hull is not drawn at all. The metres
// are counted by his size on the screen: a sight that shows him twice as large brings him to half the way.
// It never shows through a wall (the hull's own depth test), nor over smoke, sparks or water: they are drawn after it
// (OUTLINE_QUEUE). There is no light on the body of an enemy: the line is all that marks him, the setting off nothing does.
// THE COST: each model asks once a frame (UpdateDetail), nothing is allocated, and its materials change only when the answer does.
// Both sets, with the line and without, are made when he is told his side: before the fight, not in it.
using UnityEngine;
using UnityEngine.Rendering;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.Online;
using WolfArena.Net.Protocol.Match;

namespace WolfArena.Game
{
    public sealed partial class CharacterModel
    {
        /// <summary>The setting: true, every enemy who can be seen and is near has the line; false, nobody has.</summary>
        public const string LINE_SETTING = "enemy_outline";

        public const float OUTLINE_PX = 0.9f;           // the line's width on screen (pixels of a 720 high view)
        public const float OUTLINE_LOW_PX = 1.2f;       // the same on LOW, whose picture is drawn smaller and has no smooth edges
        /// <summary>The line's colour (sRGB, over 1 where the game's tone takes the light back): a light warm yellow on the screen.</summary>
        public static readonly Color OUTLINE_COLOR = new Color(1.25f, 1.05f, 0.45f);
        /// <summary>After every opaque surface, before all that is seen through (smoke, sparks, water, the zone's wall).</summary>
        public const int OUTLINE_QUEUE = (int)RenderQueue.Transparent - 50;
        /// <summary>Whole up to here, nothing left of it there (m ahead of the camera, by his size on the screen).</summary>
        public const float LINE_WHOLE_M = 10f, LINE_GONE_M = 20f;
        /// <summary>Beyond this the hull is not drawn, and nearer than this it is again: no flicker for one who walks along the edge.</summary>
        public const float LINE_OFF_M = 22f, LINE_ON_M = 20.5f;

        static bool lineWanted = true;                  // LINE_SETTING, read with the frame's view (OpenEye)
        static Vector3 eyeAhead;                        // that view's way ahead, and how much larger than at 60 degrees it draws
        static float eyeZoom = 1f;

        bool line, lineKept;
        int seat = -1;                                  // online: the roster slot whose place this model stands under

        /// <summary>outlined: the line round him is drawn now.</summary>
        public bool Outlined => line;

        /// <summary>The warm-up's: the line is drawn whatever the setting says, so its program is ready before it is switched on.</summary>
        public void KeepLine()
        {
            lineKept = true;
            UpdateLine();
        }

        // the frame's view, for all models at once: the setting, the way ahead and the zoom (the shader counts the same)
        static void OpenLine(Camera cam)
        {
            lineWanted = Player.Setting(LINE_SETTING, 1.0) > 0.5;
            if (cam == null)
                return;
            eyeAhead = cam.transform.forward;
            eyeZoom = 1f / (Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.7320508f);
        }

        // the line put on or taken off, when the answer is another one than in the frame before
        void UpdateLine()
        {
            bool now = LineNow();
            if (now == line)
                return;
            line = now;
            ApplyMaterials();
        }

        bool LineNow()
        {
            if (Side != FighterSide.Enemy)
                return false;
            if (lineKept)
                return true;
            bool eye = OpenEye();
            if (!lineWanted)
                return false;
            AnotherFighters();                          // (whose model it is, looked up when that changed)
            if (fighter != null)
            {
                if (!fighter.IsAlive || fighter.Knocked)
                    return false;
                Arena arena = fighter.ArenaOf();
                if (arena != null && arena.Player != null && ReferenceEquals(arena.Player.SpectatingNow(), fighter))
                    return false;
            }
            else if (online != null && online.Arena != null)
            {
                OnlineFighterView who = SeatOf();
                if (who != null && (!who.Alive || who.Knocked || ReferenceEquals(online.Arena.SpectatingNow(), who)))
                    return false;
            }
            return !eye || Vector3.Dot(transform.position - eyeAt, eyeAhead) / eyeZoom < (line ? LINE_OFF_M : LINE_ON_M);
        }

        // online: the fighter whose place this model stands under (null: not known yet)
        OnlineFighterView SeatOf()
        {
            if (seat < 0 || !ReferenceEquals(online.PlaceOf(seat), holder))
            {
                seat = -1;
                for (int s = 0; s < MatchProtocol.None && seat < 0; s++)
                    if (ReferenceEquals(online.PlaceOf(s), holder))
                        seat = s;
            }
            return seat >= 0 ? online.Arena.FighterAt(seat) : null;
        }
    }
}
