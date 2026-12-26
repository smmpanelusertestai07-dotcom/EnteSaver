// Wardrobe lane: lobby.gd on main (63d87e2), _input's drag and _in_drag_zone, as one routine for the lobby and WARDROBE
// (the Lobby scene's LobbyEntry runs it each frame and turns the hero by what it gives: LobbyRules.TurnYaw). Fed with a
// pointer's positions (Down, Move, Up) it is what tests drive; Poll feeds it Unity's input.
using UnityEngine;

namespace WolfArena.UI
{
    /// <summary>
    /// lobby.gd _input: "a touch that starts in the drag zone (_in_drag_zone) with nothing open over the lobby
    /// (_modal_open)" turns the hero as it moves across ("a full turn in about one screen width of drag"), until it
    /// lifts; one at a time. The zone is the lobby's round the hero (Lobby.InDragZone), or WARDROBE's right of the items
    /// while it is open (WardrobeRules.InDragZone); [sp-lineup] in the group's line-up a narrow band round the hero
    /// (Lobby.InDragZoneNow: "not over the members beside him"); on PROFILE the room between its words and the name card, this
    /// game's own (ProfileFigure). The
    /// mouse does the same in the editor (pointer MOUSE). Positions are Unity's (Input: y up from the bottom); the zone
    /// reads them as Godot's (y down from the top). Allocates nothing.
    /// </summary>
    public sealed class HeroDrag
    {
        /// <summary>No pointer turns the hero (_drag_index -1).</summary>
        public const int NONE = -1;

        /// <summary>The mouse's pointer (the editor; a touch is its fingerId).</summary>
        public const int MOUSE = 1000;

        /// <summary>A pointer that lifts again within TAP_S (s) and has gone no further than TAP_REACH (of the screen's height) from
        /// where it came down is a tap on him.</summary>
        public const double TAP_S = 0.35;
        public const float TAP_REACH = 12f / 720f;

        int pointer = NONE;
        Vector2 last, from;
        float reach;                    // (pixels)
        double held;
        bool strayed;                   // it was further away than `reach` once
        Touch[] touches = new Touch[10];   // the frame's (kept: Poll allocates nothing)

        /// <summary>_drag_index: the pointer that turns the hero now, NONE when none.</summary>
        public int Pointer => pointer;

        /// <summary>_in_drag_zone(p) on `lobby` now: WARDROBE's zone while it is open, else the lobby's. `p` in canvas
        /// pixels of a `vs` canvas, y down from the top.</summary>
        public static bool InZone(Lobby lobby, Vector2 p, Vector2 vs) =>
            Wardrobe.IsOpenOn(lobby) ? Wardrobe.Find(lobby).InDragZone(p, vs)
            : ProfileFigure.Seen(lobby) ? ProfileFigure.InZone(p, vs)
            : lobby != null ? lobby.InDragZoneNow(p, vs) : Lobby.InDragZone(p, vs);     // [sp-lineup] the row's band

        /// <summary>
        /// A pointer went down at `screenPos` (Unity's, y up) on a `vs` screen: it turns the hero from now on when none
        /// does, nothing is open over the lobby (Lobby.ModalOpen) and it is in the zone (InZone). Returns whether it took
        /// the drag.
        /// </summary>
        public bool Down(Lobby lobby, int id, Vector2 screenPos, Vector2 vs)
        {
            if (pointer != NONE || lobby == null || lobby.ModalOpen() && !ProfileFigure.Seen(lobby))
                return false;
            // (Input's y goes up from the bottom; Godot's touch positions go down from the top)
            if (!InZone(lobby, new Vector2(screenPos.x, vs.y - screenPos.y), vs))
                return false;
            pointer = id;
            last = from = screenPos;
            reach = TAP_REACH * vs.y;
            held = 0.0;
            strayed = false;
            Wardrobe.Find(lobby)?.Touched();
            return true;
        }

        /// <summary>A pointer moved to `screenPos`: how far across it went since the last time (d.relative.x, pixels)
        /// when it is the one turning the hero, else 0.</summary>
        public float Move(int id, Vector2 screenPos)
        {
            if (pointer == NONE || id != pointer)
                return 0f;
            float dx = screenPos.x - last.x;
            last = screenPos;
            strayed |= (screenPos - from).sqrMagnitude > reach * reach;
            return dx;
        }

        /// <summary>`delta` s later: how long the pointer has been down.</summary>
        public void Hold(double delta) => held += delta;

        /// <summary>A pointer lifted (or was cancelled): the drag ends when it was the one turning the hero. Returns whether it was a
        /// tap on him.</summary>
        public bool Up(int id)
        {
            if (id != pointer || pointer == NONE)
                return false;
            pointer = NONE;
            return !strayed && held <= TAP_S;
        }

        static void Tapped(Lobby lobby) => Wardrobe.Find(lobby)?.TapHero();

        /// <summary>
        /// One frame of Unity's input on `lobby`: the touches (began: Down, moved: Move, ended or cancelled: Up), else the
        /// mouse's left button. Returns how far across the drag went this frame (0: no drag, or it did not move).
        /// </summary>
        public float Poll(Lobby lobby)
        {
            var vs = new Vector2(Screen.width, Screen.height);
            Hold(Time.unscaledDeltaTime);
            int count = Input.touchCount;
            if (count > touches.Length)
                touches = new Touch[count];
            for (int i = 0; i < count; i++)
                touches[i] = Input.GetTouch(i);
            float dx = Touches(lobby, touches, count, vs);
            if (count == 0)
            {
                if (Input.GetMouseButtonDown(0))
                    Down(lobby, MOUSE, Input.mousePosition, vs);
                else if (pointer == MOUSE && !Input.GetMouseButton(0))
                {
                    if (Up(MOUSE))
                        Tapped(lobby);
                }
                else if (pointer == MOUSE)
                    dx = Move(MOUSE, Input.mousePosition);
            }
            if (pointer != NONE)
                Wardrobe.Find(lobby)?.Touched();        // (he waits with what he does by himself until the finger is gone)
            return dx;
        }

        /// <summary>One frame of the screen's touches, the first `count` of `now` (began: Down, moved: Move, ended or cancelled:
        /// Up). A finger that is not among them has gone without a lift (the app in the background, the screen off, a call): it
        /// is up, as in the match's controls (TouchRouter). Returns how far across the drag went.</summary>
        public float Touches(Lobby lobby, Touch[] now, int count, Vector2 vs)
        {
            bool gone = pointer != NONE && pointer != MOUSE;
            for (int i = 0; gone && i < count; i++)
                gone = now[i].fingerId != pointer;
            if (gone)
                pointer = NONE;
            float dx = 0f;
            for (int i = 0; i < count; i++)
            {
                Touch t = now[i];
                if (t.phase == TouchPhase.Began)
                {
                    Up(t.fingerId);         // (gone and there again between two frames)
                    Down(lobby, t.fingerId, t.position, vs);
                }
                else if (t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled)
                {
                    if (Up(t.fingerId) && t.phase == TouchPhase.Ended)
                        Tapped(lobby);
                }
                else if (t.phase == TouchPhase.Moved)
                    dx += Move(t.fingerId, t.position);
            }
            return dx;
        }
    }
}
