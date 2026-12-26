using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/keyboard_lift.gd (pin 19eeff1), class KeyboardLift, the autoload "Keyboard": "Typing on a phone: the
    /// on-screen keyboard covers about the lower half of a landscape screen and the immersive window is not resized for
    /// it, so a field low on a page would be typed into blind. While any LineEdit or TextEdit has the focus (chat, bio,
    /// name, room name, password, recovery code, UPI ID, the match's chat: every one, found by the viewport's focus,
    /// nothing to wire per field) and the keyboard is up, a compact INPUT BAR sits right on top of the keyboard: the text
    /// being typed (its caret, the field's hint while empty, dots for a password) and OK (SEND for a chat; meta
    /// "kb_action" on the field names it). The page behind stays where it is. OK sends the field's text_submitted (its
    /// own ENTER) and ends the typing unless the field keeps it (meta "kb_keep": a chat goes on); the keyboard closed by
    /// the phone's back ends it too. A field with meta "no_kb_bar" is left alone. The keyboard's height is polled every
    /// frame while a field is focused (DisplayServer.virtual_keyboard_get_height, window pixels; desktop: 0, no bar).
    /// Tests set `fake_height` (canvas pixels, -1 = the real keyboard's). Nodes: KbBar (KbText: the mirror, KbOk)."
    /// <para>In the port the autoload is this element, the layer (Godot's CanvasLayer 120): a full-screen element that
    /// takes no touch, in a UIDocument of its own in the app's panel (UiRoot.Settings) drawn over every scene's UI
    /// (sortingOrder LAYER), made once by AppRoot.Start (RegisterUi: Ensure) and kept for the app's life, as an
    /// autoload is. The viewport's gui_focus_changed is the panel's FocusInEvent, seen from the panel's root before
    /// any element (a field's focus goes to the text input inside the UiLineEdit: the field is its UiLineEdit), and a
    /// press on OK, SEND or the bar leaves the field its focus as in Godot (they are FOCUS_NONE: UiFocus); its
    /// _process is the app's Pump, which runs the autoloads every frame, paused or not (process_mode ALWAYS), and
    /// runs this one only while it processes (set_process); the keyboard's height is IPlatform.VirtualKeyboardHeight
    /// (screen pixels, asked of Android ASKS_PER_S times a second: Godot has it at hand every frame, here each ask costs
    /// calls into Java) and the window's height the screen's (Screen.height); the
    /// mirror is drawn on the hud lane's Canvas2D (KbText's draw signal), the clock Time.get_ticks_msec (UiTime).
    /// The done key of the phone's own keyboard is the field's ENTER as in Godot, whose Android code sends the engine that
    /// key (LineEdit's text_submitted), and the phone's back only puts the keyboard away. Unity's keyboard closes in the
    /// same way for both, so this step looks what closed it (DoneKey) before the field lets go of it, and waits a few
    /// frames for the back key (CloseByDoneKey) before it takes the text.
    /// The game's fields are UiLineEdits: Godot's TextEdit (a field of several lines) has no port, as no screen of the
    /// game has one (keyboard_lift.gd's TextEdit branches are left out).</para>
    /// </summary>
    public sealed class KeyboardLift : VisualElement
    {
        public const float BAR_H = 76f;
        /// <summary>How often the keyboard's height is asked of the phone while a field is typed in.</summary>
        public const int ASKS_PER_S = 5;
        /// <summary>How many frames after the keyboard's end its done key counts, if the phone's back did not come meanwhile.</summary>
        const int DONE_AFTER = 6;
        public const int LAYER = 120;          // over the lobby, its popups and toasts, the HUD; under nothing
        /// <summary>The autoload's name (Godot's node Keyboard, a child of the tree's root; here the layer's and its
        /// GameObject's).</summary>
        public const string NAME = "Keyboard";

        /// <summary>static var fake_height: the keyboard's height for tests, in canvas pixels; -1 = the real keyboard's.</summary>
        public static int FakeHeight = -1;

        const string FONT = "bold";            // _draw_text's UI.font("bold") at fs 26
        const int FS = 26;

        /// <summary>The autoload: the one AppRoot.Start made (Ensure), or null.</summary>
        public static KeyboardLift Instance { get; private set; }

        /// <summary>The UIDocument the autoload is drawn in (null before Ensure).</summary>
        public static UIDocument Document { get; private set; }

        /// <summary>var field: the field being typed in (null: none).</summary>
        public VisualElement Field { get; set; }

        /// <summary>var bar: KbBar, the bar on the keyboard.</summary>
        public UiPanelBox Bar { get; private set; }

        /// <summary>var text_box: KbText, the mirror of what is typed.</summary>
        public Canvas2D TextBox { get; private set; }

        /// <summary>var ok: KbOk.</summary>
        public UiButton Ok { get; private set; }

        /// <summary>var _seen: the keyboard was up for this field.</summary>
        public bool Seen { get; private set; }

        /// <summary>is_processing(): set_process(true) while a field it serves has the focus.</summary>
        public bool Processing { get; private set; }

        /// <summary>DisplayServer.window_get_size(): the window's size in pixels (the screen's on a phone). The canvas
        /// (get_viewport().get_visible_rect()) is what Godot's stretch makes of it (UiRoot.CanvasSize). Tests give their
        /// own window.</summary>
        public Func<Vector2> WindowSize = () => new Vector2(Screen.width, Screen.height);

        readonly EventCallback<FocusInEvent> onFocusIn;
        readonly EventCallback<KeyDownEvent> onKeyDown;
        readonly EventCallback<NavigationCancelEvent> onCancel;
        VisualElement focusRoot;               // the panel's root, where the focus and the phone's back are watched
        IPhoneKeys keys;                       // the keyboard the field opened, kept when the field lets go of it
        bool back;                             // this keyboard's end is not its done key's: the phone's back, or anything else
        int doneIn;                            // its done key closed it, as it seems: the frames until that counts (0: it did not)
        double askIn;                          // seconds until the keyboard's height is asked again
        int height;                            // what it was at the last ask
        // what the mirror shows, kept until the field's text, its secret or its caret changes: a frame of typing
        // builds no string (the caret blinks: the bar is drawn again every frame)
        string shownOf, shown, beforeOf, before;
        int beforeCaret = -1;

        public KeyboardLift()
        {
            name = NAME;
            pickingMode = PickingMode.Ignore;  // the layer takes no touch: only the bar does
            UiKit.FullRect(this);
            onFocusIn = e => OnFocus(ControlOf(e.target as VisualElement));
            // the phone's back as a key: the Input System has it at all times, and UI Toolkit makes this event of it; the
            // old Input Manager, where the key events come from, keeps every key to itself while the keyboard is up
            onCancel = _ => back = true;
            onKeyDown = e => back |= e.keyCode == KeyCode.Escape;
            RegisterCallback<AttachToPanelEvent>(_ => Watch(panel?.visualTree));
            RegisterCallback<DetachFromPanelEvent>(_ => Watch(null));
            Ready();
        }

        /// <summary>
        /// The autoload, made once (AppRoot.Start's ui step): this layer in a UIDocument of its own ("Keyboard", kept
        /// across scenes) in the app's panel, over every scene's UI (sortingOrder LAYER, as Godot's CanvasLayer 120 is
        /// over the scenes' controls), its root taking no touch. `fonts`: the registered IUiFonts when not given.
        /// (The panel is composited once a scene makes its UI: UiRoot.Create.)
        /// </summary>
        public static KeyboardLift Ensure(IUiFonts fonts = null)
        {
            if (Instance != null)
                return Instance;
            fonts ??= Services.Get<IUiFonts>();
            var go = new GameObject(NAME);
            go.SetActive(false);
            if (Application.isPlaying)
                UnityEngine.Object.DontDestroyOnLoad(go);
            var doc = go.AddComponent<UIDocument>();
            Document = doc;
            doc.panelSettings = UiRoot.Settings;
            doc.sortingOrder = LAYER;
            doc.position = Position.Absolute;
            go.SetActive(true);
            var root = doc.rootVisualElement;
            UiTheme.ApplyRoot(root, fonts);
            root.pickingMode = PickingMode.Ignore;
            UiFocus.Watch(root);               // OK and SEND (FOCUS_NONE) leave the field its focus, as Godot's press
            Instance = new KeyboardLift();
            root.Add(Instance);
            return Instance;
        }

        /// <summary>The Pump's step (AppRoot: Pump.Add): the autoload's _process, while it processes.</summary>
        public static void Step(double delta)
        {
            var k = Instance;
            if (k != null && k.Processing)
                k.Process(delta);
        }

        /// <summary>Tests: the autoload goes (its document with it) and fake_height is the real keyboard's again.</summary>
        public static void ResetForTests()
        {
            FakeHeight = -1;
            Instance?.RemoveFromHierarchy();
            Instance = null;
            var doc = Document;
            Document = null;
            if (doc == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(doc.gameObject);
            else
                UnityEngine.Object.DestroyImmediate(doc.gameObject);
        }

        /// <summary>_ready: the bar built, the viewport's focus watched (once the layer is on a panel), not
        /// processing. (layer = LAYER and process_mode ALWAYS: Ensure's document and the Pump.)</summary>
        void Ready()
        {
            Build();
            SetProcess(false);
        }

        void Watch(VisualElement root)
        {
            if (focusRoot == root)
                return;
            focusRoot?.UnregisterCallback(onFocusIn, TrickleDown.TrickleDown);
            focusRoot?.UnregisterCallback(onKeyDown, TrickleDown.TrickleDown);
            focusRoot?.UnregisterCallback(onCancel, TrickleDown.TrickleDown);
            focusRoot = root;
            focusRoot?.RegisterCallback(onFocusIn, TrickleDown.TrickleDown);
            focusRoot?.RegisterCallback(onKeyDown, TrickleDown.TrickleDown);
            focusRoot?.RegisterCallback(onCancel, TrickleDown.TrickleDown);
        }

        /// <summary>The control a focus event is about: the UiLineEdit around the text input that took it, else the
        /// element itself.</summary>
        static VisualElement ControlOf(VisualElement e)
        {
            for (var c = e; c != null; c = c.hierarchy.parent)
            {
                if (c is UiLineEdit)
                    return c;
            }
            return e;
        }

        /// <summary>keyboard_height(): the keyboard's height in window pixels (fake_height in tests).</summary>
        public static int KeyboardHeight()
        {
            if (FakeHeight >= 0)
                return FakeHeight;
            return Services.TryGet<IPlatform>(out var platform) ? platform.VirtualKeyboardHeight : 0;
        }

        /// <summary>keyboard_height() for a frame: the last answer while it is no older than an ask's time.</summary>
        int HeightNow(double delta)
        {
            if (FakeHeight >= 0)
                return FakeHeight;
            askIn -= delta;
            if (askIn <= 0.0)
            {
                askIn = 1.0 / ASKS_PER_S;
                height = KeyboardHeight();
            }
            return height;
        }

        /// <summary>types_text: whether a control is one this bar serves: an editable LineEdit, not marked off.</summary>
        public static bool TypesText(VisualElement c)
        {
            if (c == null || UiLayout.HasMeta(c, "no_kb_bar"))
                return false;
            return c is UiLineEdit le && le.Editable;
        }

        /// <summary>action_for: OK's caption for a field: its meta "kb_action", SEND for a chat field, else OK.</summary>
        public static string ActionFor(VisualElement c)
        {
            if (UiLayout.HasMeta(c, "kb_action"))
                return Convert.ToString(UiLayout.GetMeta(c, "kb_action"), System.Globalization.CultureInfo.InvariantCulture) ?? "";
            return string.Equals(c.name, "ChatField", StringComparison.Ordinal) ? "SEND" : "OK";
        }

        /// <summary>bar_top: the bar's top (canvas pixels) for a keyboard `kbPx` window pixels high: right on the
        /// keyboard.</summary>
        public static double BarTop(int kbPx, double canvasH, double windowH)
        {
            return canvasH - kbPx * canvasH / Math.Max(windowH, 1.0) - BAR_H;
        }

        /// <summary>shown_text: what the bar shows of a field's text: dots for a secret. (Each call of a secret field's
        /// builds its dots: the bar's own drawing keeps them between frames.)</summary>
        public static string ShownText(VisualElement c)
        {
            if (c is UiLineEdit le)
                return le.Secret ? new string('•', GStr.Length(le.Text)) : le.Text;
            return "";
        }

        /// <summary>_on_focus: the viewport's focus went to `c`: a field it serves gets the bar (its caption, the
        /// keyboard not seen yet), anything else ends it. A touch in the bar itself changes nothing.</summary>
        public void OnFocus(VisualElement c)
        {
            if (c == null || (Bar != null && Bar.Contains(c)))
                return;
            if (TypesText(c))
            {
                Field = c;
                Seen = false;
                askIn = 0.0;                   // asked in the next frame
                height = 0;
                keys = null;
                back = false;
                doneIn = 0;
                Ok.text = ActionFor(c);
                SetProcess(true);
            }
            else
            {
                Drop();
            }
        }

        /// <summary>_process: while the field has the focus, the bar sits on the keyboard when it is up; the keyboard
        /// gone after it was up (the phone's back) ends the typing; no keyboard yet: no bar.</summary>
        public void Process(double delta)
        {
            if (Field == null || Field.panel == null || (doneIn > 0 ? back : !HasFocus(Field)))
            {
                Drop();
                return;
            }
            if (doneIn > 0)
            {
                if (doneIn > 1)
                    doneIn--;
                else
                    Submit();
                return;
            }
            int kb = HeightNow(delta);
            if (DoneKey(Seen && kb <= 0))
            {
                CloseByDoneKey();
                return;
            }
            if (kb > 0)
            {
                Seen = true;
                Place(kb);
            }
            else if (Seen)
            {
                var f = Field;                 // (the keyboard went down: the phone's back) the typing ends
                Drop();
                ReleaseFocus(f);
            }
            else
            {
                UiLayout.SetVisible(Bar, false);
            }
        }

        /// <summary>The phone's keyboard is closed (by its own status, or `gone`: by its height), and by its done key, as far
        /// as is known in this frame. The status alone does not say so (whatever closes the keyboard gives the same one), so
        /// the platform is asked, once and at once: a moment later the field takes note that its keyboard is gone, lets go
        /// of it and of the focus, and what closed it is not to be told any more. In doubt it was not the done key.</summary>
        bool DoneKey(bool gone)
        {
            keys = (Field as UiLineEdit)?.Keys ?? keys;
            if (keys == null || back)
                return false;
            var status = keys.Status;
            if (status == TouchScreenKeyboard.Status.Visible && !gone)
                return false;
            back = status == TouchScreenKeyboard.Status.Canceled || status == TouchScreenKeyboard.Status.LostFocus
                || !(Services.TryGet<IPlatform>(out var platform) && platform is IKeyboardDoneKey phone && phone.KeyboardDoneKey);
            return !back;
        }

        /// <summary>The done key has closed the keyboard, as it seems: the typing is over, its last letters taken. But where
        /// the phone's back comes to the app as a key, Unity's part of the app hands the key on and then puts the keyboard
        /// away itself, by the same call as after the done key: the platform says "the done key" of both, and the key alone
        /// tells them apart. So the text is submitted DONE_AFTER frames later, if no such key came before or meanwhile (on
        /// the phones seen so far it comes first; no rule says so). No player sees that: the keyboard takes longer to
        /// slide away.</summary>
        void CloseByDoneKey()
        {
            var f = Field;
            (f as UiLineEdit)?.TakeTyped(keys);
            if (Field != f)
                return;                        // (its text_changed gave the focus to another one)
            doneIn = DONE_AFTER;
            UiLayout.SetVisible(Bar, false);
            ReleaseFocus(f);
        }

        void Place(int kb)
        {
            var window = WindowSize();
            var vs = UiRoot.CanvasSize(window);
            double wh = FakeHeight < 0 ? window.y : vs.y;
            SetBar(new Vector2(0f, (float)Math.Round(BarTop(kb, vs.y, wh), MidpointRounding.AwayFromZero)), new Vector2(vs.x, BAR_H));
            UiLayout.SetVisible(Bar, true);
            TextBox.QueueRedraw();
        }

        /// <summary>_drop: no field, the bar hidden, not processing.</summary>
        public void Drop()
        {
            Field = null;
            Seen = false;
            keys = null;
            doneIn = 0;
            if (Bar != null)
                UiLayout.SetVisible(Bar, false);
            SetProcess(false);
        }

        /// <summary>submit: OK, and the phone's done key: the field's own ENTER (text_submitted), then the typing ends
        /// unless the field keeps it (DisplayServer.virtual_keyboard_hide: the phone's keyboard the field opened is
        /// closed). A field that keeps it opens the keyboard again where the done key has put it away.</summary>
        public void Submit()
        {
            var f = Field;
            if (f == null)
            {
                Drop();
                return;
            }
            var open = (f as UiLineEdit)?.Keys ?? keys;
            bool done = doneIn > 0;            // CloseByDoneKey took what was typed and the focus
            bool closed = done || (open != null && open.Status != TouchScreenKeyboard.Status.Visible);
            doneIn = 0;
            if (f is UiLineEdit le)
            {
                if (!done)
                    le.TakeTyped(open);
                le.EmitTextSubmitted();
            }
            if (f.panel == null || (done ? Field != f : !HasFocus(f)))
                return;                        // (its ENTER closed the page or gave the focus to another field)
            if (!(UiLayout.GetMeta(f, "kb_keep", false) is bool keep && keep))
            {
                ReleaseFocus(f);
                open?.Close();
                Drop();
            }
            else if (closed)
            {
                ReleaseFocus(f);               // (a field opens the phone's keyboard when it gets the focus)
                f.Focus();
            }
        }

        /// <summary>bar.position (canvas pixels, in the layer).</summary>
        public Vector2 BarPosition => new Vector2(Bar.style.left.value.value, Bar.style.top.value.value);

        /// <summary>bar.size.</summary>
        public Vector2 BarSize => new Vector2(Bar.style.width.value.value, Bar.style.height.value.value);

        /// <summary>bar.position and bar.size = ...: set only where they change (a frame on the same keyboard asks the
        /// layout for nothing).</summary>
        void SetBar(Vector2 position, Vector2 size)
        {
            var s = Bar.style;
            if (s.left.keyword != StyleKeyword.Undefined || s.left.value.value != position.x) s.left = position.x;
            if (s.top.keyword != StyleKeyword.Undefined || s.top.value.value != position.y) s.top = position.y;
            if (s.width.keyword != StyleKeyword.Undefined || s.width.value.value != size.x) s.width = size.x;
            if (s.height.keyword != StyleKeyword.Undefined || s.height.value.value != size.y) s.height = size.y;
        }

        void SetProcess(bool on) => Processing = on;

        static bool HasFocus(VisualElement c)
        {
            if (c is UiLineEdit le)
                return le.HasFocus;
            return c.panel?.focusController?.focusedElement == c;
        }

        static void ReleaseFocus(VisualElement c)
        {
            if (c is UiLineEdit le)
                le.ReleaseFocus();
            else
                c.Blur();
        }

        void Build()
        {
            Bar = new UiPanelBox { name = "KbBar" };
            Bar.style.position = Position.Absolute;     // placed by _place, in the layer's canvas pixels
            UiLayout.SetVisible(Bar, false);
            UiLayout.SetMouseFilter(Bar, UiLayout.MOUSE_FILTER_STOP);   // (a tap on it never reaches the page under it)
            var st = new StyleBoxFlat
            {
                BgColor = UiColor.WithAlpha(UiKit.PAGE_TOP, 0.98f),
                BorderWidthTop = 2,
                BorderColor = UiKit.TEXT,
            };
            Bar.Panel = st;
            Add(Bar);
            TextBox = new Canvas2D { name = "KbText" };   // mouse_filter IGNORE (a Canvas2D takes no touch)
            UiKit.Anchor(TextBox, 0f, 0f, 1f, 1f, 16f, 10f, -196f, -10f);
            TextBox.style.overflow = Overflow.Hidden;     // clip_contents
            TextBox.Draw += ci => DrawText(ci, UiTime.TicksMs, UiKit.Ascent(FONT, FS), UiKit.Descent(FONT, FS));
            Bar.Add(TextBox);
            Ok = UiKit.Button("OK", 22, "primary", new Vector2(164f, 56f));
            Ok.name = "KbOk";
            UiKit.Anchor(Ok, 1f, 0f, 1f, 0f, -180f, 10f, -16f, 66f);
            Ok.Pressed += Submit;
            Bar.Add(Ok);
        }

        /// <summary>
        /// _draw_text: the mirror of the field being typed in: what it shows (shown_text), its caret (caret_column,
        /// kept within the text) and its hint, drawn by DrawMirror. On `ci` (KbText's canvas) at the clock `ms`
        /// (Time.get_ticks_msec()), with the bold font's ascent and descent at 26 px (font.get_ascent(fs),
        /// get_descent(fs); the game's: UiKit's).
        /// </summary>
        public void DrawText(ICanvas2D ci, long ms, float ascent, float descent)
        {
            if (Field == null)
            {
                DrawMirror(ci, null, 0, "", ms, ascent, descent);
                return;
            }
            string t = Shown(Field);
            int caret = GStr.Length(t);
            string hint = "";
            if (Field is UiLineEdit le)
            {
                caret = Mathf.Clamp(le.CaretColumn, 0, caret);
                hint = le.PlaceholderText;
            }
            DrawMirror(ci, t, caret, hint, ms, ascent, descent);
        }

        /// <summary>
        /// _draw_text's drawing: a dark field with an accent line under it; for a field (`t` not null) its text `t`
        /// (the tail when it is longer than the box), the hint `hint` while `t` is empty, and the caret blinking
        /// after the text's first `caret` characters (code points). Godot's arithmetic is in doubles, its positions
        /// and sizes floats.
        /// </summary>
        public void DrawMirror(ICanvas2D ci, string t, int caret, string hint, long ms, float ascent, float descent)
        {
            var s = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, s), UiColor.WithAlpha(UiKit.GLASS, 0.62f));
            ci.DrawRect(new Rect(0f, s.y - 2f, s.x, 2f), UiKit.TEXT);
            if (t == null)
                return;
            float y = (float)(s.y * 0.5 + ascent * 0.5 - descent * 0.5);
            if (t.Length == 0)
                ci.DrawString(FONT, new Vector2(14f, y), hint, HAlign.Left, -1f, FS, UiKit.TEXT_DIM);
            double width = ci.StringWidth(FONT, Before(t, caret), FS);
            double shift = Math.Max(width - (s.x - 40.0), 0.0);
            ci.DrawString(FONT, new Vector2((float)(14.0 - shift), y), t, HAlign.Left, -1f, FS, UiKit.TEXT);
            if ((ms / 1000.0) % 1.0 < 0.6)
                ci.DrawRect(new Rect((float)(14.0 - shift + width + 1.0), (float)(s.y * 0.2), 3f, (float)(s.y * 0.6)), UiKit.TEXT);
        }

        /// <summary>shown_text(field), kept while the field's text and secret stay as they were.</summary>
        string Shown(VisualElement c)
        {
            if (!(c is UiLineEdit le))
                return "";
            string text = le.Text;
            if (!le.Secret)
                return text;
            if (shown == null || !ReferenceEquals(text, shownOf))
            {
                shownOf = text;
                shown = ShownText(le);
            }
            return shown;
        }

        /// <summary>t.substr(0, caret), kept while the text and the caret stay as they were.</summary>
        string Before(string t, int caret)
        {
            if (before == null || caret != beforeCaret || !ReferenceEquals(t, beforeOf))
            {
                beforeOf = t;
                beforeCaret = caret;
                before = GStr.Substr(t, 0, caret);
            }
            return before;
        }
    }
}
