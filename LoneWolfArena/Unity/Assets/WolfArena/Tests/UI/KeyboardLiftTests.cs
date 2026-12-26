using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using WolfArena.Core;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace WolfArena.UI.Tests
{
    /// <summary>
    /// The typing bar on the phone's keyboard (scripts/keyboard_lift.gd, pin 19eeff1, the autoload Keyboard) against
    /// Goldens/UI/keyboard_lift.json: its constants; the layer and the bar _ready builds (KbOk tapped once for its
    /// sound); bar_top, action_for, types_text and shown_text for given fields; every golden scene replayed step for
    /// step on the one autoload, in order (focus, release, the keyboard's height, frames, typing, submit, OK, the
    /// field taken out, a field that is not editable), its fields in a page of their own in the app's panel, the
    /// focus seen as the game sees it; _draw_text call for call with Godot's font sizes, and the game's own sizes
    /// next to Godot's. Then the game's own checks: tests/ui3_unit.gd _keyboard, and on a laid-out panel
    /// tests/shots_ui3.gd's (the UPI ID typed over a fake keyboard: OK right on it; the chat's SEND) and
    /// shots_lobby.gd's (typing in the chat: the bar on the keyboard, the page stays); their screenshots
    /// (u11_keyboard_lift, u12b_chat_keyboard, l08c_chat_typing) come with the lobby's screens. A real tap on OK and
    /// SEND (a finger's and the mouse's events through the panel) submits the field, which keeps its focus through the
    /// press as in Godot (UiFocus). A frame of typing allocates nothing; a secret field masks with Godot's dot, and its
    /// text_submitted can be raised by code (OK).
    /// </summary>
    public class KeyboardLiftTests
    {
        UiFonts fonts;
        FakeAudio audio;
        FakeClock clock;

        [SetUp]
        public void RegisterTheServices()
        {
            Services.Reset();
            KeyboardLift.ResetForTests();
            fonts = new UiFonts();
            audio = new FakeAudio();
            clock = new FakeClock { Ms = 1000 };
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(audio);
            Services.Register<IClock>(clock);
        }

        [TearDown]
        public void DropTheServices()
        {
            KeyboardLift.ResetForTests();
            Services.Reset();
            fonts.Dispose();
        }

        static Dictionary<string, object> golden;

        static Dictionary<string, object> K() => golden ??= OurLook.Of(Golden.Load("keyboard_lift.json"));

        static Vector2 Vec(object o)
        {
            var v = Golden.List(o);
            return new Vector2(Golden.F(v[0]), Golden.F(v[1]));
        }

        /// <summary>A page of a scene under the keyboard's layer: a UIDocument of its own in the app's panel (as a
        /// scene's UI is), a frame of the canvas's size with `field`, a LineEdit ChatField and a Button Other that
        /// takes the focus (make_ui.gd's KbHost), laid out.</summary>
        sealed class Page : IDisposable
        {
            readonly GameObject host = new GameObject("KbHost");
            public readonly VisualElement Frame = new VisualElement { name = "KbHost" };
            public readonly UiLineEdit Field;
            public readonly UiLineEdit Chat = new UiLineEdit { name = "ChatField" };
            public readonly UiButton Other = new UiButton { name = "Other", focusable = true };
            public readonly List<string> Submitted = new List<string>();

            public Page(UiFonts fonts, Vector2 canvas, UiLineEdit field)
            {
                var root = UiRoot.Create(host.transform, fonts).rootVisualElement;
                Frame.style.position = Position.Absolute;
                Frame.style.left = 0f;
                Frame.style.top = 0f;
                Frame.style.width = canvas.x;
                Frame.style.height = canvas.y;
                root.Add(Frame);
                Field = field;
                Field.TextSubmitted += t => Submitted.Add(t);
                Frame.Add(Field);
                Frame.Add(Chat);
                Frame.Add(Other);
                ScreenTree.LayOut(Frame);
            }

            public void Dispose() => UnityEngine.Object.DestroyImmediate(host);
        }

        static UiLineEdit FieldOf(string name, Dictionary<string, object> metas)
        {
            var le = new UiLineEdit { name = name };
            foreach (var m in metas)
                UiLayout.SetMeta(le, m.Key, m.Value);
            return le;
        }

        /// <summary>Godot's typing: the text set, the caret at its end (as the tests type).</summary>
        static void Type(UiLineEdit le, string text)
        {
            le.Text = text;
            le.CaretColumn = GStr.Length(le.Text);
        }

        static bool Shown(KeyboardLift kb) => UiLayout.IsVisible(kb.Bar);

        // ------------------------------------------------------------------ the file's own parts

        [Test]
        public void TheConstantsAreTheFiles()
        {
            var c = Golden.Obj(K()["constants"]);
            Assert.That((double)KeyboardLift.BAR_H, Is.EqualTo(Golden.Num(c["BAR_H"])), "BAR_H");
            Assert.That(KeyboardLift.LAYER, Is.EqualTo(Golden.I(c["LAYER"])), "LAYER");
            Assert.That(KeyboardLift.FakeHeight, Is.EqualTo(Golden.I(c["fake_height"])), "fake_height: the real keyboard's");
        }

        [Test]
        public void TheAutoloadIsALayerOverEverySceneWithTheBar()
        {
            var kb = KeyboardLift.Ensure(fonts);
            Assert.That(KeyboardLift.Ensure(fonts), Is.SameAs(kb), "made once, kept for the app's life");
            Assert.That(KeyboardLift.Instance, Is.SameAs(kb));
            var a = Golden.Obj(K()["autoload"]);
            var tree = Golden.Obj(a["tree"]);
            Assert.That((string)tree["class"], Is.EqualTo("CanvasLayer"));
            Assert.That(kb.name, Is.EqualTo((string)tree["name"]), "the autoload's name");
            var props = Golden.Obj(tree["props"]);
            Assert.That(props.Keys, Is.EquivalentTo(new[] { "layer", "process_mode" }), "what _ready sets on the layer");
            var doc = KeyboardLift.Document;
            Assert.That(doc, Is.Not.Null, "its own document");
            Assert.That(doc.gameObject.name, Is.EqualTo(KeyboardLift.NAME));
            Assert.That(doc.panelSettings, Is.SameAs(UiRoot.Settings), "in the app's panel, with every scene's UI");
            Assert.That(doc.sortingOrder, Is.EqualTo((float)Golden.I(props["layer"])), "layer 120: over every scene's UI");
            // process_mode ALWAYS: its _process is the app's Pump (AppRoot: RegisterUi), run paused or not
            Assert.That((string)props["process_mode"], Is.EqualTo("Always"));
            Assert.That(kb.hierarchy.parent, Is.SameAs(doc.rootVisualElement));
            Assert.That(kb.panel, Is.Not.Null);
            Assert.That(doc.rootVisualElement.pickingMode, Is.EqualTo(PickingMode.Ignore), "the layer takes no touch");
            Assert.That(kb.pickingMode, Is.EqualTo(PickingMode.Ignore), "only the bar does");
            UiKitTests.AssertFullRect(kb, "the layer");
            Assert.That(kb.Processing, Is.EqualTo((bool)a["processing"]), "not processing until a field has the focus");
            // KbBar: no anchors of its own, placed by _place (position and size) in the layer's canvas pixels
            var kids = Golden.List(tree["children"]);
            Assert.That(kb.childCount, Is.EqualTo(kids.Count), "the layer's children");
            Assert.That(kb[0], Is.SameAs(kb.Bar));
            var bg = Golden.Obj(kids[0]);
            Assert.That(UiKitTests.GodotClassOf(kb.Bar), Is.EqualTo((string)bg["class"]), "KbBar");
            Assert.That(kb.Bar.name, Is.EqualTo((string)bg["name"]));
            var bp = Golden.Obj(bg["props"]);
            Assert.That(bp.Keys, Is.EquivalentTo(new[] { "theme_override_styles/panel", "visible" }), "what _build sets on KbBar");
            UiKitTests.AssertStyleBox(kb.Bar.Panel, Golden.Obj(bp["theme_override_styles/panel"]), "KbBar panel");
            Assert.That(UiLayout.IsVisible(kb.Bar), Is.EqualTo((bool)bp["visible"]), "KbBar: hidden until the keyboard is up");
            Assert.That(kb.Bar.style.position.value, Is.EqualTo(Position.Absolute), "KbBar: placed by _place");
            // mouse_filter STOP, the class's own (a tap on the bar never reaches the page under it)
            UiKitTests.ControlDefaults(kb.Bar, "Panel", bp, "KbBar");
            var bk = Golden.List(bg["children"]);
            Assert.That(kb.Bar.childCount, Is.EqualTo(bk.Count), "KbBar's children");
            Assert.That(kb.Bar[0], Is.SameAs(kb.TextBox));
            Assert.That(kb.Bar[1], Is.SameAs(kb.Ok));
            ScreenTree.AssertNode(kb.TextBox, Golden.Obj(bk[0]), "KbText");
            ScreenTree.AssertNode(kb.Ok, Golden.Obj(bk[1]), "KbOk");
            // KbOk tapped once, with no field: its sound, and submit drops
            var tap = Golden.List(Golden.Obj(bk[1])["tap_sound"]);
            audio.Played.Clear();
            kb.Ok.EmitPressed();
            Assert.That(audio.Played.Count, Is.EqualTo(1), "a tap plays one sound");
            Assert.That(audio.Played[0].name, Is.EqualTo((string)tap[0]), "KbOk's tap sound");
            Assert.That(audio.Played[0].volumeDb, Is.EqualTo(Golden.Num(tap[1])), "KbOk's tap volume");
            Assert.That(kb.Field, Is.Null);
            Assert.That(kb.Processing, Is.False);
            Assert.That(Shown(kb), Is.False);
        }

        [Test]
        public void TheBarSitsRightOnTheKeyboard()
        {
            foreach (var o in Golden.List(K()["bar_top"]))
            {
                var c = Golden.List(o);
                Assert.That(KeyboardLift.BarTop(Golden.I(c[0]), Golden.Num(c[1]), Golden.Num(c[2])), Is.EqualTo(Golden.Num(c[3])),
                    "bar_top(" + Golden.I(c[0]).ToString(CultureInfo.InvariantCulture) + ", " + Golden.Num(c[1]).ToString("R", CultureInfo.InvariantCulture)
                    + ", " + Golden.Num(c[2]).ToString("R", CultureInfo.InvariantCulture) + ")");
            }
        }

        [Test]
        public void AFieldGetsItsCaptionAndTheBarOnlyWhereItTypes()
        {
            foreach (var o in Golden.List(K()["action_for"]))
            {
                var c = Golden.List(o);
                var le = new UiLineEdit { name = (string)c[0] };
                if (c[1] != null)
                    UiLayout.SetMeta(le, "kb_action", (string)c[1]);
                Assert.That(KeyboardLift.ActionFor(le), Is.EqualTo((string)c[2]), "action_for " + c[0] + " (kb_action " + (c[1] ?? "none") + ")");
            }
            foreach (var o in Golden.List(K()["types_text"]))
            {
                var c = Golden.List(o);
                VisualElement n;
                switch ((string)c[0])
                {
                    case null: n = null; break;
                    case "LineEdit": n = new UiLineEdit { Editable = (bool)c[1] }; break;
                    case "Button": n = new UiButton(); break;
                    case "Control": n = new VisualElement(); break;
                    default: Assert.Fail("types_text: a class the test does not know: " + c[0]); return;
                }
                if ((bool)c[2])
                    UiLayout.SetMeta(n, "no_kb_bar", true);
                Assert.That(KeyboardLift.TypesText(n), Is.EqualTo((bool)c[3]),
                    "types_text " + (c[0] ?? "null") + " editable " + c[1] + " no_kb_bar " + c[2]);
            }
            foreach (var o in Golden.List(K()["shown_text"]))
            {
                var c = Golden.List(o);
                var le = new UiLineEdit { Text = (string)c[0], Secret = (bool)c[1] };
                Assert.That(KeyboardLift.ShownText(le), Is.EqualTo((string)c[2]), "shown_text \"" + c[0] + "\" secret " + c[1]);
            }
            Assert.That(KeyboardLift.ShownText(new UiButton()), Is.EqualTo(""), "a control that is no field shows nothing");
        }

        // ------------------------------------------------------------------ the scenes

        [Test]
        public void TheScenesPlayAsInGodot()
        {
            var kb = KeyboardLift.Ensure(fonts);
            foreach (var o in Golden.List(K()["scenes"]))
            {
                var sc = Golden.Obj(o);
                string name = (string)sc["name"];
                var window = Vec(sc["window"]);
                kb.WindowSize = () => window;
                KeyboardLift.FakeHeight = -1;
                kb.Drop();
                using (var page = new Page(fonts, UiRoot.CanvasSize(window), FieldOf((string)sc["field"], Golden.Obj(sc["metas"]))))
                {
                    int i = 0;
                    foreach (var s in Golden.List(sc["steps"]))
                    {
                        var step = Golden.List(s);
                        var st = Golden.List(step[0]);
                        string what = name + ", step " + i.ToString(CultureInfo.InvariantCulture) + " (" + Describe(st) + ")";
                        Do(kb, page, st, what);
                        AssertLeft(kb, page, Golden.Obj(step[1]), what);
                        i++;
                    }
                }
                KeyboardLift.FakeHeight = -1;
                kb.Drop();
            }
        }

        static string Describe(List<object> st)
        {
            string s = (string)st[0];
            for (int i = 1; i < st.Count; i++)
                s += " " + Convert.ToString(st[i], CultureInfo.InvariantCulture);
            return s;
        }

        /// <summary>make_ui.gd _kb_scene's steps.</summary>
        static void Do(KeyboardLift kb, Page page, List<object> st, string what)
        {
            switch ((string)st[0])
            {
                case "focus": page.Field.Focus(); break;
                case "field2": page.Chat.Focus(); break;
                case "other": page.Other.Focus(); break;
                case "release": page.Field.ReleaseFocus(); break;
                case "kb": KeyboardLift.FakeHeight = Golden.I(st[1]); break;
                case "process": kb.Process(0.0); break;
                case "text": Type(page.Field, (string)st[1]); break;
                case "submit": kb.Submit(); break;
                case "ok": kb.Ok.EmitPressed(); break;
                case "remove": page.Field.RemoveFromHierarchy(); break;
                case "editable": page.Field.Editable = (bool)st[1]; break;
                default: Assert.Fail(what + ": a step the test does not know"); break;
            }
        }

        /// <summary>make_ui.gd _kb_state: what a step left.</summary>
        static void AssertLeft(KeyboardLift kb, Page page, Dictionary<string, object> g, string what)
        {
            Assert.That(Shown(kb), Is.EqualTo((bool)g["visible"]), what + ": the bar's visible");
            Assert.That(kb.BarPosition, Is.EqualTo(Vec(g["position"])), what + ": the bar's position");
            Assert.That(kb.BarSize, Is.EqualTo(Vec(g["size"])), what + ": the bar's size");
            Assert.That(kb.Ok.text, Is.EqualTo((string)g["ok"]), what + ": OK's text");
            Assert.That(page.Field.panel != null && page.Field.HasFocus, Is.EqualTo((bool)g["focus"]), what + ": the field's focus");
            string which = kb.Field == null ? "none" : kb.Field == page.Field ? "field" : kb.Field == page.Chat ? "field2" : "other";
            Assert.That(which, Is.EqualTo((string)g["field"]), what + ": the field the bar serves");
            Assert.That(kb.Seen, Is.EqualTo((bool)g["seen"]), what + ": _seen");
            Assert.That(kb.Processing, Is.EqualTo((bool)g["processing"]), what + ": processing");
            Assert.That(page.Submitted, Is.EqualTo(Golden.List(g["submitted"]).ConvertAll(x => (string)x)), what + ": what the field submitted");
        }

        // ------------------------------------------------------------------ the mirror

        /// <summary>Godot's font sizes as the golden has them: get_string_size of the text before the caret.</summary>
        sealed class GodotWidths : ITextMetrics
        {
            public float Width;
            public readonly List<string> Asked = new List<string>();
            public readonly List<string> Kinds = new List<string>();
            public readonly List<int> Sizes = new List<int>();

            public float StringWidth(string fontKind, string text, int fontSize)
            {
                Asked.Add(text);
                Kinds.Add(fontKind);
                Sizes.Add(fontSize);
                return Width;
            }

            // Heights: the real fonts' (UiKit), as Godot's get_ascent / get_descent give them.
            public float Ascent(string fontKind, int fontSize) => UiKit.Ascent(fontKind, fontSize);
            public float Descent(string fontKind, int fontSize) => UiKit.Descent(fontKind, fontSize);
        }

        /// <summary>
        /// _draw_text call for call, with Godot's font sizes: for each golden field (its text, secret and
        /// placeholder; its caret_column as Godot keeps it, within the text) what the mirror draws (DrawMirror, given
        /// what the field shows, its caret and its hint), and through the field itself (DrawText) where its caret is
        /// at the start (a caret set on a field off the panel reads back once UI Toolkit lays its text out: the scenes
        /// and the laid-out checks type on the panel) and with no field.
        /// </summary>
        [Test]
        public void TheMirrorDrawsAsTheFilesDrawText()
        {
            var kb = new KeyboardLift();          // the layer alone: _draw_text draws on whatever canvas it is given
            var d = Golden.Obj(K()["draw_text"]);
            var font = Golden.Obj(d["font"]);
            Assert.That((string)font["kind"], Is.EqualTo("bold"));
            Assert.That(Golden.I(font["size"]), Is.EqualTo(26));
            float ascent = Golden.F(font["ascent"]), descent = Golden.F(font["descent"]);
            int n = 0, throughTheField = 0;
            foreach (var o in Golden.List(d["cases"]))
            {
                var c = Golden.Obj(o);
                var ops = Golden.List(c["ops"]);
                string what = "case " + n.ToString(CultureInfo.InvariantCulture);
                n++;
                if (!c.ContainsKey("text"))
                {
                    Assert.That(c["field"], Is.Null);
                    kb.Field = null;
                    var none = new RecordingCanvas(new GodotWidths()) { Size = Vec(c["size"]) };
                    kb.DrawText(none, 0, ascent, descent);
                    AssertOps(none, ops, what + " (no field)");
                    continue;
                }
                var le = new UiLineEdit { Text = (string)c["text"], Secret = (bool)c["secret"], PlaceholderText = (string)c["placeholder"] };
                int column = Golden.I(c["caret_column"]);
                long ms = (long)Golden.Num(c["ms"]);
                string t = KeyboardLift.ShownText(le);
                int caret = Mathf.Clamp(column, 0, GStr.Length(t));
                what += " (\"" + le.Text + "\", caret " + column.ToString(CultureInfo.InvariantCulture) + (le.Secret ? ", secret" : "")
                    + ", at " + ms.ToString(CultureInfo.InvariantCulture) + " ms, " + Golden.F(Golden.List(c["size"])[0]).ToString(CultureInfo.InvariantCulture) + " px)";
                var widths = new GodotWidths { Width = Golden.F(c["before"]) };
                var rec = new RecordingCanvas(widths) { Size = Vec(c["size"]) };
                kb.DrawMirror(rec, t, caret, le.PlaceholderText, ms, ascent, descent);
                AssertOps(rec, ops, what);
                // the width it measured: the shown text before the caret (Godot's t.substr(0, caret), in code points)
                string before = GStr.Substr(t, 0, caret);
                if (before.Length == 0)
                    Assert.That(widths.Asked, Is.Empty, what + ": nothing before the caret is 0 wide");
                else
                {
                    Assert.That(widths.Asked, Is.EqualTo(new[] { before }), what + ": the text before the caret");
                    Assert.That(widths.Kinds, Is.EqualTo(new[] { "bold" }), what + ": in the bold font");
                    Assert.That(widths.Sizes, Is.EqualTo(new[] { 26 }), what + ": at 26 px");
                }
                if (column != 0)
                    continue;
                le.CaretColumn = column;
                kb.Field = le;
                var field = new RecordingCanvas(new GodotWidths { Width = Golden.F(c["before"]) }) { Size = Vec(c["size"]) };
                kb.DrawText(field, ms, ascent, descent);
                AssertOps(field, ops, what + " through the field");
                throughTheField++;
            }
            Assert.That(throughTheField, Is.EqualTo(6), "the cases drawn through the field (HELLO, an empty field with a hint and without, at two sizes)");
        }

        static void AssertOps(RecordingCanvas rec, List<object> ops, string what)
        {
            Assert.That(rec.Calls.Count, Is.EqualTo(ops.Count), what + ": the calls");
            for (int i = 0; i < ops.Count; i++)
                AssertOp(rec.Calls[i], Golden.List(ops[i]), what + " call " + i.ToString(CultureInfo.InvariantCulture));
        }

        static void AssertOp(CanvasCall call, List<object> op, string what)
        {
            string kind = (string)op[0];
            Assert.That(call.Op, Is.EqualTo("draw_" + kind), what);
            what += " " + kind;
            switch (kind)
            {
                case "rect":
                    var r = (Rect)call["rect"];
                    var g = Golden.List(op[1]);
                    Assert.That(new[] { r.x, r.y, r.width, r.height },
                        Is.EqualTo(new[] { Golden.F(g[0]), Golden.F(g[1]), Golden.F(g[2]), Golden.F(g[3]) }), what + " rect");
                    AssertColorExact((Color)call["color"], op[2], what);
                    Assert.That((bool)call["filled"], Is.EqualTo((bool)op[3]), what + " filled");
                    Assert.That((float)call["width"], Is.EqualTo(Golden.F(op[4])), what + " width");
                    Assert.That((bool)call["antialiased"], Is.EqualTo((bool)op[5]), what + " antialiased");
                    break;
                case "string":
                    Assert.That((string)call["font"], Is.EqualTo((string)Golden.Obj(op[1])["kind"]), what + " font");
                    Assert.That((Vector2)call["pos"], Is.EqualTo(Vec(op[2])), what + " pos");
                    Assert.That((string)call["text"], Is.EqualTo((string)op[3]), what + " text");
                    Assert.That((int)call["alignment"], Is.EqualTo(Golden.I(op[4])), what + " alignment");
                    Assert.That((float)call["width"], Is.EqualTo(Golden.F(op[5])), what + " width");
                    Assert.That((int)call["font_size"], Is.EqualTo(Golden.I(op[6])), what + " font_size");
                    AssertColorExact((Color)call["modulate"], op[7], what);
                    break;
                default:
                    Assert.Fail(what + ": a call _draw_text does not make");
                    break;
            }
        }

        static void AssertColorExact(Color actual, object golden, string what)
        {
            var c = Golden.List(golden);
            Assert.That(new[] { actual.r, actual.g, actual.b, actual.a },
                Is.EqualTo(new[] { Golden.F(c[0]), Golden.F(c[1]), Golden.F(c[2]), Golden.F(c[3]) }), what + " color");
        }

        /// <summary>
        /// The game draws the mirror with its own sizes (UiKit's ascent and descent, the canvas's widths). Of the first
        /// game's letters they are within a pixel or two of Godot's (FreeType's hinting and rounding next to TextCore's
        /// advances), so the text and the caret sit where Godot's do to within 2 px. (The bold font has no emoji: Godot
        /// draws its fallback where the port draws nothing; those widths are left out.)
        /// </summary>
        [Test]
        public void TheGamesFontSizesAreGodotsToAPixelOrTwo()
        {
            var d = Golden.Obj(K()["draw_text"]);
            var font = Golden.Obj(d["font"]);
            using var his = GodotLetters.InPlace();
            Assert.That(UiKit.Ascent("bold", 26), Is.EqualTo(Golden.F(font["ascent"])).Within(1f), "the bold font's ascent at 26 px");
            Assert.That(UiKit.Descent("bold", 26), Is.EqualTo(Golden.F(font["descent"])).Within(1f), "its descent");
            var canvas = new Canvas2D(his);
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var o in Golden.List(d["cases"]))
            {
                var c = Golden.Obj(o);
                if (!c.ContainsKey("text"))
                    continue;
                var le = new UiLineEdit { Text = (string)c["text"], Secret = (bool)c["secret"] };
                string t = KeyboardLift.ShownText(le);
                string before = GStr.Substr(t, 0, Mathf.Clamp(Golden.I(c["caret_column"]), 0, GStr.Length(t)));
                if (GStr.Length(before) != before.Length || !seen.Add(before))
                    continue;   // an emoji (two UTF-16 halves), or measured already
                Assert.That(canvas.StringWidth("bold", before, 26), Is.EqualTo(Golden.F(c["before"])).Within(2f),
                    "the width of \"" + before + "\" at 26 px");
            }
            Assert.That(seen.Count, Is.GreaterThanOrEqualTo(6), "the widths compared");
        }

        // ------------------------------------------------------------------ the game's own checks

        /// <summary>tests/ui3_unit.gd _keyboard, check for check (its host a page of 1280 x 720).</summary>
        [Test]
        public void Ui3UnitKeyboard()
        {
            Assert.That(Math.Abs(KeyboardLift.BarTop(300, 720.0, 720.0) - (720.0 - 300.0 - KeyboardLift.BAR_H)) < 1e-5
                && Math.Abs(KeyboardLift.BarTop(1080, 720.0, 1440.0) - (720.0 - 540.0 - KeyboardLift.BAR_H)) < 1e-5, Is.True,
                "keyboard: the bar sits right on the keyboard");
            var le = new UiLineEdit { name = "ChatField" };
            Assert.That(KeyboardLift.ActionFor(le) == "SEND" && KeyboardLift.TypesText(le), Is.True, "keyboard: a chat's bar says SEND");
            le.name = "RoomName";
            UiLayout.SetMeta(le, "kb_action", "DONE");
            Assert.That(KeyboardLift.ActionFor(le), Is.EqualTo("DONE"), "keyboard: a field names its action");
            le.Secret = true;
            le.Text = "1234";
            Assert.That(KeyboardLift.ShownText(le), Is.EqualTo("••••"), "keyboard: a password shows dots");
            le.Secret = false;
            le.Editable = false;
            Assert.That(KeyboardLift.TypesText(le), Is.False, "keyboard: a field that cannot be typed in has no bar");
            le.Editable = true;
            var kb = KeyboardLift.Ensure(fonts);
            Assert.That(KeyboardLift.Instance, Is.SameAs(kb), "keyboard: the autoload Keyboard");
            kb.WindowSize = () => new Vector2(1280f, 720f);
            using (var page = new Page(fonts, new Vector2(1280f, 720f), le))
            {
                le.Focus();
                kb.OnFocus(le);
                KeyboardLift.FakeHeight = 0;
                kb.Process(0.0);
                Assert.That(Shown(kb), Is.False, "keyboard: no keyboard, no bar");
                KeyboardLift.FakeHeight = 300;
                kb.Process(0.0);
                float vh = UiRoot.CanvasSize(kb.WindowSize()).y;
                Assert.That(Shown(kb) && Mathf.Approximately(kb.BarPosition.y, Mathf.Round(vh - 300f - KeyboardLift.BAR_H)) && kb.Ok.text == "DONE", Is.True,
                    "keyboard: a fake 300 px keyboard: the bar right on top of it (" + kb.BarPosition.y.ToString(CultureInfo.InvariantCulture) + ")");
                le.Text = "HELLO";
                kb.Submit();
                Assert.That(page.Submitted.Count == 1 && page.Submitted[0] == "HELLO" && !le.HasFocus && !Shown(kb), Is.True,
                    "keyboard: OK is the field's ENTER, the typing ends");
                le.Focus();
                kb.OnFocus(le);
                kb.Process(0.0);
                KeyboardLift.FakeHeight = 0;
                kb.Process(0.0);
                Assert.That(!le.HasFocus && !Shown(kb), Is.True, "keyboard: the keyboard closed (the phone's back): the typing ends");
                KeyboardLift.FakeHeight = -1;
            }
        }

        /// <summary>
        /// tests/shots_ui3.gd's UPI ID typed over a fake 330 px keyboard (the bar with OK right on it, OK at least
        /// 56 px tall; the keyboard closed: the bar goes, the typing ends) and the chat's SEND, and shots_lobby.gd's
        /// typing in the chat (the bar right on the keyboard, the page stays where it is), on the laid-out panel at
        /// the game's canvas and a phone's, the frames run by the Pump's step (at.wait(0.4), at.wait(0.2)). The
        /// fields are the screens' (lobby_coins.gd's UPI ID: kb_action OK; lobby_net.gd's chat: kb_keep), low on a
        /// page where the keyboard covers them; the lobby's screens themselves come with their lanes.
        /// </summary>
        [TestCase(1280f, 720f)]
        [TestCase(2400f, 1080f)]
        public void TheBarSitsOnTheKeyboardAndThePageStays(float w, float h)
        {
            const int KB = 330;                  // the fake keyboard's height (canvas px)
            var kb = KeyboardLift.Ensure(fonts);
            var window = new Vector2(w, h);
            kb.WindowSize = () => window;
            var vs = UiRoot.CanvasSize(window);
            var upi = new UiLineEdit { name = "WithdrawUpi" };
            UiLayout.SetMeta(upi, "kb_action", "OK");
            using (var page = new Page(fonts, vs, upi))
            {
                PlaceLow(page);
                var at = page.Field.worldBound;
                page.Field.Focus();
                Type(page.Field, "wolf.player@okbank");
                KeyboardLift.FakeHeight = KB;
                Frames(0.4);
                ScreenTree.LayOut(kb);
                var bar = kb.Bar.worldBound;
                var ok = kb.Ok.worldBound;
                Assert.That(Shown(kb) && Mathf.Abs(bar.yMax - (vs.y - KB)) < 1f && kb.Ok.text == "OK" && ok.height >= 56f, Is.True,
                    "typing: the bar with OK sits right on the keyboard (" + bar.y.ToString(CultureInfo.InvariantCulture) + ")");
                Assert.That(bar.x, Is.EqualTo(0f).Within(0.01f), "the bar spans the screen");
                Assert.That(bar.width, Is.EqualTo(vs.x).Within(0.01f), "the bar spans the screen");
                Assert.That(bar.Contains(ok.min) && bar.Contains(ok.max), Is.True, "OK on the bar");
                var box = kb.TextBox.worldBound;
                Assert.That(box.xMin, Is.EqualTo(bar.xMin + 16f).Within(0.01f), "the mirror: 16 px in");
                Assert.That(box.xMax, Is.EqualTo(bar.xMax - 196f).Within(0.01f), "the mirror: up to OK");
                Assert.That(box.height, Is.EqualTo(KeyboardLift.BAR_H - 20f).Within(0.01f), "the mirror: 10 px above and below");
                Assert.That(page.Field.worldBound, Is.EqualTo(at), "the page stays where it is");
                KeyboardLift.FakeHeight = 0;
                Frames(0.2);
                Assert.That(!Shown(kb) && !page.Field.HasFocus, Is.True, "the keyboard closed: the bar goes, the typing ends");
                KeyboardLift.FakeHeight = -1;
            }
            var chat = new UiLineEdit { name = "ChatField" };
            UiLayout.SetMeta(chat, "kb_keep", true);
            using (var page = new Page(fonts, vs, chat))
            {
                PlaceLow(page);
                var at = page.Field.worldBound;
                page.Field.Focus();
                Type(page.Field, "SEE YOU IN THE ROOM");
                KeyboardLift.FakeHeight = KB;
                Frames(0.3);
                ScreenTree.LayOut(kb);
                var bar = kb.Bar.worldBound;
                Assert.That(page.Field.worldBound, Is.EqualTo(at), "typing in the chat: the page stays");
                Assert.That(Shown(kb) && Mathf.Abs(bar.yMax - (vs.y - KB)) < 1f && kb.Ok.text == "SEND", Is.True,
                    "typing in the chat: the bar with SEND right on the keyboard (bar " + bar.y.ToString(CultureInfo.InvariantCulture) + ")");
                kb.Ok.EmitPressed();
                Assert.That(page.Submitted, Is.EqualTo(new[] { "SEE YOU IN THE ROOM" }), "SEND: the chat's ENTER");
                Assert.That(Shown(kb) && page.Field.HasFocus, Is.True, "a chat goes on (kb_keep)");
                KeyboardLift.FakeHeight = 0;
                Frames(0.2);
                Assert.That(!Shown(kb) && !page.Field.HasFocus, Is.True, "the keyboard closed: the bar goes, the typing ends");
                KeyboardLift.FakeHeight = -1;
            }
        }

        /// <summary>The field low on the page, where the keyboard covers it (a dialog's field, the chat's line).</summary>
        static void PlaceLow(Page page)
        {
            var s = page.Field.style;
            s.position = Position.Absolute;
            s.left = 240f;
            s.top = page.Frame.style.height.value.value - 120f;
            s.width = 520f;
            s.height = 56f;
            ScreenTree.LayOut(page.Frame);
        }

        /// <summary>`seconds` of frames at 60 fps, as the app's Pump runs the autoload.</summary>
        void Frames(double seconds)
        {
            for (int i = 0, n = (int)Math.Round(seconds * 60.0); i < n; i++)
            {
                clock.Us += 16667;
                KeyboardLift.Step(1.0 / 60.0);
            }
        }

        /// <summary>
        /// A real tap on OK and on SEND (a finger's and the mouse's events, through the panel by position, the finger
        /// held for six frames of the app's loop) and on the bar beside OK. In Godot KbOk is FOCUS_NONE and KbBar stops
        /// the mouse, so the field keeps its focus through the press (UiFocus: measured on Godot 4.7.2) and the release
        /// submits it: OK ends the typing, SEND (kb_keep, the chat) goes on; the bar itself changes nothing.
        /// </summary>
        [TestCase(false, true)]
        [TestCase(false, false)]
        [TestCase(true, true)]
        [TestCase(true, false)]
        public void ARealTapOnOkSubmitsTheField(bool keep, bool touch)
        {
            var kb = KeyboardLift.Ensure(fonts);
            kb.WindowSize = () => new Vector2(1280f, 720f);
            var field = new UiLineEdit { name = keep ? "ChatField" : "WithdrawUpi" };
            if (keep)
                UiLayout.SetMeta(field, "kb_keep", true);
            using (var page = new Page(fonts, new Vector2(1280f, 720f), field))
            {
                PlaceLow(page);
                field.Focus();
                Type(field, "HELLO");
                KeyboardLift.FakeHeight = 330;
                Frames(0.2);
                ScreenTree.LayOut(kb);
                Assert.That(Shown(kb) && kb.Field == field && kb.Ok.text == (keep ? "SEND" : "OK"), Is.True, "typing, the bar on the keyboard");
                var ok = kb.Ok.worldBound;
                var beside = new Vector2(ok.xMin - 8f, ok.center.y);   // between the mirror and OK: the bar itself
                Assert.That(Press.Picked(kb, beside), Is.SameAs(kb.Bar), "the press beside OK lands on the bar");
                Press.Tap(kb, beside, touch, () => Frames(0.1));
                Assert.That(field.HasFocus && kb.Field == field && Shown(kb), Is.True, "a tap on the bar leaves the typing as it is");
                Assert.That(page.Submitted, Is.Empty, "and submits nothing");
                Press.TapOn(kb.Ok, touch, () =>
                {
                    Assert.That(field.HasFocus, Is.True, "OK held: the field keeps the focus (FOCUS_NONE)");
                    Frames(0.1);
                    Assert.That(kb.Field == field && Shown(kb), Is.True, "OK held for six frames: still typing");
                });
                Assert.That(page.Submitted, Is.EqualTo(new[] { "HELLO" }), (keep ? "SEND" : "OK") + ": the field's ENTER");
                if (keep)
                    Assert.That(field.HasFocus && kb.Field == field && Shown(kb), Is.True, "SEND: a chat goes on (kb_keep)");
                else
                    Assert.That(!field.HasFocus && kb.Field == null && !Shown(kb), Is.True, "OK: the typing ends");
                KeyboardLift.FakeHeight = -1;
            }
        }

        [Test]
        public void ThePumpsStepIsTheAutoloadsProcess()
        {
            KeyboardLift.Step(1.0 / 60.0);       // no autoload yet: nothing to run
            var kb = KeyboardLift.Ensure(fonts);
            kb.WindowSize = () => new Vector2(1280f, 720f);
            using (var page = new Page(fonts, new Vector2(1280f, 720f), new UiLineEdit { name = "NameField" }))
            {
                KeyboardLift.FakeHeight = 300;
                KeyboardLift.Step(1.0 / 60.0);
                Assert.That(kb.Processing || Shown(kb), Is.False, "no field: it does not process");
                page.Field.Focus();
                Assert.That(kb.Field, Is.SameAs(page.Field), "the field's focus, seen on the panel");
                Assert.That(kb.Processing, Is.True);
                KeyboardLift.Step(1.0 / 60.0);
                Assert.That(Shown(kb) && kb.Seen, Is.True, "a frame: the bar on the keyboard");
                Assert.That(kb.BarPosition, Is.EqualTo(new Vector2(0f, 344f)));
                page.Field.ReleaseFocus();
                KeyboardLift.Step(1.0 / 60.0);
                Assert.That(kb.Processing || Shown(kb) || kb.Field != null, Is.False, "the page released the field: dropped");
            }
        }

        [Test]
        public void AFrameOfTypingAllocatesNothing()
        {
            var kb = KeyboardLift.Ensure(fonts);
            kb.WindowSize = () => new Vector2(2400f, 1080f);
            foreach (bool secret in new[] { false, true })
            {
                using (var page = new Page(fonts, UiRoot.CanvasSize(new Vector2(2400f, 1080f)), new UiLineEdit { name = "Field", Secret = secret }))
                {
                    page.Field.Focus();
                    Type(page.Field, "SEE YOU IN THE ROOM");
                    KeyboardLift.FakeHeight = 330;
                    kb.TextBox.Size = new Vector2(1388f, 56f);
                    KeyboardLift.Step(1.0 / 60.0);
                    kb.TextBox.Rebuild();            // the first frame: the bar placed, the mirror drawn (its glyphs added)
                    Assert.That(Shown(kb), Is.True);
                    Assert.That(() =>
                    {
                        for (int k = 0; k < 120; k++)    // two seconds: the caret blinks on and off
                        {
                            clock.Us += 16667;
                            KeyboardLift.Step(1.0 / 60.0);
                            kb.TextBox.Rebuild();
                        }
                    }, Is.Not.AllocatingGCMemory(), secret ? "a password" : "a text");
                    Assert.That(kb.TextBox.Errors, Is.EqualTo(0), "drawn");
                    KeyboardLift.FakeHeight = -1;
                }
                kb.Drop();
            }
        }

        // ------------------------------------------------------------------ the field (UiLineEdit) the bar reads

        [Test]
        public void ASecretFieldShowsGodotsDotsAndItsEnterCanBeRaised()
        {
            var le = new UiLineEdit { Text = "a\U0001F600b" };
            Assert.That(le.Secret, Is.False, "LineEdit.secret's default");
            le.Secret = true;
            Assert.That(le.isPasswordField, Is.True, "the field shows its mask");
            Assert.That(le.maskChar, Is.EqualTo(UiLineEdit.SECRET_CHARACTER), "secret_character");
            Assert.That(UiLineEdit.SECRET_CHARACTER, Is.EqualTo('•'), "Godot's default");
            Assert.That(le.Text, Is.EqualTo("a\U0001F600b"), "the text kept as typed");
            Assert.That(KeyboardLift.ShownText(le), Is.EqualTo("•••"), "the bar: a dot per character as Godot counts");
            le.Secret = false;
            Assert.That(le.isPasswordField, Is.False);
            var subs = new List<string>();
            int changed = 0;
            le.TextSubmitted += t => subs.Add(t);
            le.TextChanged += _ => changed++;
            le.EmitTextSubmitted();
            Assert.That(subs, Is.EqualTo(new[] { "a\U0001F600b" }), "text_submitted.emit(text): the text as typed");
            Assert.That(changed, Is.EqualTo(0), "only text_submitted");
        }
    }
}
