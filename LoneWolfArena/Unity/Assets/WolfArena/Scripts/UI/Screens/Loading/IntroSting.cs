using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/intro_sting.gd (pin 19eeff1), class IntroSting: "The studio mark at launch, over the boot screen, in the
    /// reference's convention for the start: on black our emblem (assets/ui/emblem.png: the logo's own emblem, nothing
    /// redrawn) comes in with a plain fade (FADE_IN), holds (until HOLD_END: under a second), is cut to black, and after
    /// a short black gap (LENGTH) the layer goes, so the boot screen (the key art, the logo, the progress line) comes in
    /// with a cut. No sound, no other animation. A tap or Android back after SKIP_AFTER cuts to the boot screen at once.
    /// The boot preloads keep loading on their threads underneath (loading.gd adds the mark before it starts them); the
    /// boot screen counts its own time from when the mark is gone (IntroSting.playing). The timeline is a function of
    /// the time since the first frame (the wall clock), so a slow frame skips ahead instead of making the mark longer.
    /// Automated runs skip it unless a screenshot tour sets `show_for_test`; hold_at() freezes it."
    /// In the port the mark's layer (Godot's CanvasLayer 90 over the host) is a full-screen element at the end of the
    /// host's children, over everything on the host; its frame is the host's (Loading.Process runs it after its own,
    /// as Godot processes a parent before its children); the wall clock is Time.get_ticks_usec (UiTime.TicksUs); a
    /// press is a PointerDownEvent on it (it covers the screen on top: every press lands on it), or a WheelEvent
    /// (Godot's wheel is a mouse button press), Android back the host's GoBack.
    /// </summary>
    public sealed class IntroSting : VisualElement
    {
        public const double FADE_IN = 0.3;            // the plain fade in (s)
        public const double HOLD_END = 1.0;           // the mark is cut to black here (a hold of 0.7 s)
        public const double LENGTH = 1.3;             // the natural end (s), after the black gap: the boot screen is cut in
        public const double SKIP_AFTER = 0.4;         // a tap skips the mark only after this
        public const string LAYER_NAME = "IntroLayer";
        public const string MARK = "emblem.png";
        public const double MARK_H = 0.36;            // the emblem's height, a share of the screen height
        public const double MARK_Y = 0.46;            // its centre (a little above the middle, as the reference's)

        /// <summary>static var show_for_test: screenshot tours set this to see the mark in an automated run.</summary>
        public static bool ShowForTest;

        /// <summary>Game.autotest != "": an automated run, which skips the mark unless ShowForTest. The Unity game has no
        /// automated runs of its own (game.gd's --autotest has no counterpart), so the app always plays the mark; the
        /// UI tests are the port's automated runs and set this while they build screens the mark should not cover.</summary>
        public static bool AutomatedRun;

        /// <summary>signal finished: the mark is done (it ran to its end, or a tap or back cut it short).</summary>
        public event Action Finished;

        /// <summary>var done</summary>
        public bool Done { get; private set; }

        // (intro_sting.gd's _host is kept by play_over and never read: not ported)
        VisualElement layer;
        long t0 = -1;                 // ticks (usec) of the first frame; -1 = not yet
        double hold = -1.0;           // a frozen time (tours), or -1
        UiTextureRect mark;

        /// <summary>The emblem ("Mark").</summary>
        public UiTextureRect Mark => mark;

        /// <summary>The layer over the host ("IntroLayer") the mark is in.</summary>
        public VisualElement Layer => layer;

        /// <summary>
        /// play_over: puts the mark over the boot screen `host`, in its own layer on top, unless this is an automated run
        /// (see ShowForTest); returns it, or null. (Godot's CanvasLayer 90 draws over every control of the host's: here
        /// the layer is the host's last child, full screen. _ready runs as the mark enters the tree with it.)
        /// </summary>
        public static IntroSting PlayOver(VisualElement host)
        {
            if (AutomatedRun && !ShowForTest)
                return null;
            var layer = new VisualElement { name = LAYER_NAME, pickingMode = PickingMode.Ignore };
            UiKit.FullRect(layer);
            var s = new IntroSting { layer = layer };
            layer.Add(s);
            host.hierarchy.Add(layer);
            s.Ready();
            return s;
        }

        /// <summary>playing: whether a mark still covers `host` (the boot screen shows its loading text only after it).
        /// (Godot frees the layer at the end of the frame and reads it as gone from the moment it is queued; the port
        /// takes it away at once.) Allocates nothing: the boot screen asks every frame.</summary>
        public static bool Playing(VisualElement host)
        {
            var kids = host.hierarchy;
            for (int i = kids.childCount - 1; i >= 0; i--)
            {
                if (string.Equals(kids[i].name, LAYER_NAME, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>mark_alpha: the mark's opacity at `t` s: the plain fade in, the hold, then black (a cut, no fade
        /// out).</summary>
        public static double MarkAlpha(double t)
        {
            if (t >= HOLD_END)
                return 0.0;
            double a = t / FADE_IN;
            return a < 0.0 ? 0.0 : a > 1.0 ? 1.0 : a;   // clampf(a, 0.0, 1.0)
        }

        /// <summary>
        /// _ready: the whole screen, taking the touches (mouse_filter STOP), black, the emblem MARK_H of the screen's
        /// height about MARK_Y of it, at its own aspect in the middle of the width (expand_mode IGNORE_SIZE,
        /// STRETCH_KEEP_ASPECT_CENTERED; texture_filter LINEAR_WITH_MIPMAPS: the copy's mipmaps, UiImport), clear at the
        /// start; "[LoneWolf] intro sting". (process_mode ALWAYS, which runs it while the tree is paused: its host runs
        /// its frame, and nothing pauses the boot screen.)
        /// </summary>
        void Ready()
        {
            UiKit.FullRect(this);
            pickingMode = PickingMode.Position;
            var bg = new UiColorRect { name = "Black", Color = Color.black, pickingMode = PickingMode.Ignore };
            UiKit.FullRect(bg);
            Add(bg);
            mark = new UiTextureRect { name = "Mark" };
            mark.Texture = UiKit.Texture(MARK);
            mark.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT_CENTERED;
            UiKit.Anchor(mark, 0f, (float)(MARK_Y - MARK_H * 0.5), 1f, (float)(MARK_Y + MARK_H * 0.5));
            mark.pickingMode = PickingMode.Ignore;
            Add(mark);
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            RegisterCallback<WheelEvent>(OnWheel);
            Loading.Mark("intro sting");
            Apply(0.0);
        }

        /// <summary>now: the timeline's time in seconds since the first frame (or the frozen time).</summary>
        public double Now()
        {
            if (hold >= 0.0)
                return hold;
            if (t0 < 0)
                return 0.0;
            return (UiTime.TicksUs - t0) / 1000000.0;
        }

        /// <summary>skip: cuts to the boot screen at once (a tap or back); false before SKIP_AFTER and once the mark is
        /// already cut to black (it ends by itself a moment later).</summary>
        public bool Skip()
        {
            double t = Now();
            if (Done || t < SKIP_AFTER || t >= HOLD_END)
                return false;
            Finish();
            return true;
        }

        /// <summary>hold_at: tours freeze the mark at `t` seconds; a negative `t` lets it run on from the frozen
        /// time.</summary>
        public void HoldAt(double t)
        {
            if (t >= 0.0)
            {
                hold = t;
                Apply(t);
            }
            else if (hold >= 0.0)
            {
                t0 = UiTime.TicksUs - (long)(hold * 1000000.0);
                hold = -1.0;
            }
        }

        /// <summary>_process: one frame. The clock starts on the first frame (after the boot screen's build); the
        /// emblem's opacity follows the timeline, and the mark ends once its time passes LENGTH (not while held). The
        /// frame's delta is not used: the timeline is the wall clock's. Allocates nothing.</summary>
        public void Process(double delta)
        {
            if (Done)
                return;
            if (t0 < 0)
                t0 = UiTime.TicksUs;
            double t = Now();
            Apply(t);
            if (hold < 0.0 && t >= LENGTH)
                Finish();
        }

        /// <summary>_apply: the emblem's modulate.a (a float, as Godot keeps it); the style is set only when it
        /// changes.</summary>
        void Apply(double t)
        {
            float a = (float)MarkAlpha(t);
            if (mark.Modulate.a != a)
                mark.Modulate = new Color(1f, 1f, 1f, a);
        }

        /// <summary>_input: a press (a finger down, a mouse button down) is the mark's: nothing under it gets it
        /// (set_input_as_handled), and it skips the mark after SKIP_AFTER. A release or a key does nothing.</summary>
        void OnPointerDown(PointerDownEvent e)
        {
            if (Done)
                return;
            e.StopPropagation();
            Skip();
        }

        /// <summary>_input for the mouse wheel: Godot sends a turn of it as a mouse button press (MOUSE_BUTTON_WHEEL_UP
        /// and the like), so it is a press here too.</summary>
        void OnWheel(WheelEvent e)
        {
            if (Done)
                return;
            e.StopPropagation();
            Skip();
        }

        /// <summary>_notification(NOTIFICATION_WM_GO_BACK_REQUEST): Android back skips it as a tap does.</summary>
        public void GoBack()
        {
            Skip();
        }

        /// <summary>_finish: done, "[LoneWolf] intro done", finished, and the layer goes (queue_free: here at
        /// once).</summary>
        void Finish()
        {
            Done = true;
            Loading.Mark("intro done");
            Finished?.Invoke();
            if (layer != null)
                layer.RemoveFromHierarchy();
            else
                RemoveFromHierarchy();
        }
    }
}
