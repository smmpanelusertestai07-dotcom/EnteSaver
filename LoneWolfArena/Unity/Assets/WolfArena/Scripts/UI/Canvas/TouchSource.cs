// Touch sources (hud lane): where the TouchRouter's fingers come from, and the space it hands them over in.
// A source only says which fingers are on the screen this frame and in which phase, in Unity's screen pixels; the
// router (TouchRouter.cs) turns that into Godot's touch events in the canvas, so every source gives the same events:
//   - InputTouchSource: UnityEngine.Input's touches (Active Input Handling is "Both"; the default for now),
//   - EnhancedTouchSource (WolfArena.UI.Hud): the Input System's EnhancedTouch (the default once it is proven on the
//     phone, PLAN 2.4; it sits in UI.Hud because WolfArena.UI does not reference Unity.InputSystem),
//   - ScriptedTouchSource: fingers moved by code (tests).
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace WolfArena.UI
{
    /// A finger's phase in one frame, as a source reports it (UnityEngine.TouchPhase and the Input System's TouchPhase
    /// both map to it).
    public enum FingerPhase : byte
    {
        Began = 0,       // it touched the screen this frame
        Moved = 1,       // it moved this frame
        Stationary = 2,  // it is on the screen and did not move this frame
        Ended = 3,       // it lifted this frame
        Canceled = 4,    // the system took it away this frame (an app switch, the notification shade)
    }

    /// One finger as a source reports it in one poll: `Id` tells the fingers on the screen apart (it becomes Godot's
    /// touch index), `Position` is in screen pixels as Unity gives them (origin at the bottom left, y up).
    public readonly struct FingerSample : IEquatable<FingerSample>
    {
        public readonly int Id;
        public readonly FingerPhase Phase;
        public readonly Vector2 Position;

        public FingerSample(int id, FingerPhase phase, Vector2 position)
        {
            Id = id;
            Phase = phase;
            Position = position;
        }

        public bool Equals(FingerSample other) => Id == other.Id && Phase == other.Phase && Position == other.Position;
        public override bool Equals(object obj) => obj is FingerSample other && Equals(other);
        public override int GetHashCode() => (Id * 397) ^ ((int)Phase * 31) ^ Position.GetHashCode();
        public override string ToString() =>
            "finger " + Id.ToString(CultureInfo.InvariantCulture) + " " + Phase + " (" +
            Position.x.ToString("0.###", CultureInfo.InvariantCulture) + ", " +
            Position.y.ToString("0.###", CultureInfo.InvariantCulture) + ")";
    }

    /// Where the fingers come from. Poll runs once a frame (TouchRouter.Update) and adds, in the source's order, every
    /// finger on the screen (Stationary ones too) and every finger that lifted since the last poll (Ended, Canceled):
    /// a finger that was on the screen and is left out has gone without a word (the app lost the focus), and the
    /// router lifts it as canceled. Dispose lets go of what the source holds (EnhancedTouch's enable count).
    public interface ITouchSource : IDisposable
    {
        void Poll(List<FingerSample> into);
    }

    /// Screen pixels (Unity's: origin at the bottom left, y up) to the canvas the HUD draws and hit-tests in, which is
    /// Godot's viewport space: origin at the top left, y down, a full-screen Control's own space (hud.gd's _input gets
    /// its events there). project.godot stretches canvas_items with aspect expand over a 1280 x 720 base
    /// (window/size/viewport_width and _height, window/stretch/mode and aspect): one canvas unit is
    /// min(width / 1280, height / 720) screen pixels, as UI Toolkit's PanelSettings (reference 1280 x 720, Expand)
    /// scales the panel Canvas2D fills. On a 2400 x 1080 phone that is 1.5 px: a 1600 x 720 canvas.
    public readonly struct CanvasSpace
    {
        public const float BASE_WIDTH = 1280f;
        public const float BASE_HEIGHT = 720f;

        /// Screen pixels per canvas unit.
        public readonly float Scale;
        /// The screen's height in pixels (y turns over around it).
        public readonly float ScreenHeight;

        public CanvasSpace(float scale, float screenHeight)
        {
            if (!(scale > 0f) || float.IsInfinity(scale))
                throw new ArgumentOutOfRangeException(nameof(scale), "screen pixels per canvas unit must be above 0");
            Scale = scale;
            ScreenHeight = screenHeight;
        }

        /// Godot's stretch of a `width` x `height` pixel screen (canvas_items, aspect expand, base 1280 x 720). No
        /// screen (a size of 0: batch mode) maps 1 to 1.
        public static CanvasSpace OfScreen(float width, float height)
        {
            if (!(width > 0f) || !(height > 0f))
                return new CanvasSpace(1f, Mathf.Max(height, 0f));
            return new CanvasSpace(Mathf.Min(width / BASE_WIDTH, height / BASE_HEIGHT), height);
        }

        /// The canvas point at a screen pixel.
        public Vector2 ToCanvas(Vector2 screen) => new Vector2(screen.x / Scale, (ScreenHeight - screen.y) / Scale);

        /// The screen pixel at a canvas point (tests put scripted fingers on canvas points with it).
        public Vector2 ToScreen(Vector2 canvas) => new Vector2(canvas.x * Scale, ScreenHeight - canvas.y * Scale);
    }
}
