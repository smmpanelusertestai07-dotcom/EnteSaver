using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// autoload/game.gd (pin 19eeff1) mark and mark_ui, the log markers the screens leave for the automated runs
    /// (the CI emulator test reads them from the log and taps where mark_ui says). GameState.Mark is the data lane's
    /// and not in yet; until it is, the UI's marks (the boot screen's, the studio mark's, the login's) go out here,
    /// through the registered ILog (Debug.Log without one). As game.gd's, only in the builds that log the markers
    /// (Guard.MarksLogged: the Editor and every test build, never a player's release build, where nothing is marked).
    /// </summary>
    public static class GameMarks
    {
        static readonly HashSet<string> marks = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>game.gd mark(): "[LoneWolf] &lt;what&gt;" once per run.</summary>
        public static void Mark(string what)
        {
            if (!Guard.MarksLogged() || !marks.Add(what))
                return;
            Print("[LoneWolf] " + what);
        }

        /// <summary>
        /// game.gd mark_ui: "Logs where a control is on screen, once per name and session: "[LoneWolf] ui &lt;name&gt;
        /// &lt;x&gt; &lt;y&gt;" in screen pixels (local_point is in the item's own coordinates). The emulator test taps
        /// there." Nothing for an item that is not on a panel. The screen pixels are the canvas point times the
        /// stretch scale (UiRoot.Scale: Godot's screen transform; the canvas and the screen share their top-left
        /// corner), counted from the top-left corner as Godot's and adb's are.
        /// </summary>
        public static void MarkUi(string what, VisualElement item, Vector2 localPoint)
        {
            if (!Guard.MarksLogged())
                return;
            string key = "ui " + what;
            if (marks.Contains(key) || item == null || item.panel == null)
                return;
            marks.Add(key);
            var p = UiPoint(item, localPoint, UiRoot.Scale(new Vector2(Screen.width, Screen.height)));
            Print(GStr.Format("[LoneWolf] ui %s %d %d", what, (long)Math.Round(p.x, MidpointRounding.AwayFromZero),
                (long)Math.Round(p.y, MidpointRounding.AwayFromZero)));
        }

        /// <summary>Where `localPoint` of `item` is in screen pixels for a stretch scale of `scale` screen pixels per
        /// canvas pixel (item.LocalToWorld: the point on the canvas).</summary>
        public static Vector2 UiPoint(VisualElement item, Vector2 localPoint, float scale)
        {
            return item.LocalToWorld(localPoint) * scale;
        }

        /// <summary>Whether `what` has been marked in this run (a mark_ui name is "ui &lt;name&gt;").</summary>
        public static bool Marked(string what) => marks.Contains(what);

        /// <summary>Tests only: the marks already logged are forgotten (game.gd's _marks of a new run).</summary>
        public static void ResetForTests() => marks.Clear();

        static void Print(string line)
        {
            if (Services.TryGet<ILog>(out var log))
                log.Print(line);
            else
                Debug.Log(line);
        }
    }
}
