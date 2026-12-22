// tests only: Assets/WolfArena/Tests/UI/WrappedLinesTests.cs (EditMode, WolfArena.UI.Tests).
// The lines of a wrapped text stand as far apart as in the Godot game: its Label gives each line the font's ascent and descent,
// both rounded up to a whole pixel, and puts 3 px (line_spacing) between two. Read from Godot 4.7.2 (Label.get_line_height() + 3)
// for the fonts of ui.gd at the sizes the game wraps texts in. A FontAsset has one line height for every size (UiFonts.LINE_ROOM),
// so UI Toolkit's lines are a pixel and a half off at most; they stood 19 px apart where Godot's stand 23 to 25.
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI.Tests
{
    public class WrappedLinesTests
    {
        static readonly (string kind, (int size, float apart)[] lines)[] GODOT =
        {
            ("bold", new[] { (13, 21f), (14, 22f), (15, 23f), (16, 24f), (17, 25f), (18, 27f), (19, 28f), (20, 29f), (21, 31f), (22, 32f), (24, 35f) }),
            ("semi", new[] { (13, 21f), (14, 22f), (15, 23f), (16, 24f), (17, 25f), (18, 27f), (19, 28f), (20, 29f), (21, 31f), (22, 32f), (24, 35f) }),
            ("heavy", new[] { (14, 21f), (15, 22f), (16, 23f), (17, 25f), (18, 26f), (19, 27f), (20, 27f), (21, 29f), (22, 30f), (24, 33f) }),
            ("title", new[] { (14, 21f), (15, 22f), (16, 23f), (17, 25f), (18, 26f), (19, 27f), (20, 27f), (21, 29f), (22, 30f), (24, 33f) }),
            ("number", new[] { (14, 24f), (15, 26f), (16, 27f), (17, 29f), (18, 30f), (20, 33f), (22, 36f) }),
        };

        UiFonts fonts;
        GodotWindow window;
        VisualElement page;

        [OneTimeSetUp]
        public void Open()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            window = new GodotWindow(fonts);
            page = window.Show(new VisualElement());
        }

        [OneTimeTearDown]
        public void Close()
        {
            window.Dispose();
            Services.Reset();
            fonts.Dispose();
        }

        float Height(string text, int size, string kind)
        {
            page.Clear();
            Label l = UiKit.Label(text, size, Color.white, kind);
            l.style.position = Position.Absolute;
            page.Add(l);
            window.LayOut();
            return l.layout.height;
        }

        [Test]
        public void TheLinesOfATextStandAsFarApartAsGodots()
        {
            var off = new List<string>();
            foreach (var (kind, lines) in GODOT)
                foreach (var (size, apart) in lines)
                {
                    // (ten times the distance: a label's height is rounded up to a whole pixel)
                    float d = (Height("A\nB\nC\nD\nE\nF\nG\nH\nI\nJ\nK", size, kind) - Height("A", size, kind)) / 10f;
                    if (Mathf.Abs(d - apart) > 1.6f) off.Add(string.Format(CultureInfo.InvariantCulture, "{0} {1}: {2:0.0}, Godot {3}", kind, size, d, apart));
                }
            Assert.That(off, Is.Empty, string.Join("\n", off));
        }

        /// The room is between the lines only: a text of one line, a button and a field keep the height of the font's own ascent and
        /// descent (what the pages are laid out with), and a text ends with its last line.
        [Test]
        public void ATextOfOneLineIsNoHigher()
        {
            foreach (var (kind, lines) in GODOT)
            {
                var face = fonts.FontAsset(kind).faceInfo;
                foreach (var (size, _) in lines)
                {
                    float own = (face.ascentLine - face.descentLine) * size / face.pointSize;
                    Assert.That(Height("READY", size, kind), Is.InRange(own - 0.1f, own + 1f), kind + " " + size);
                }
            }
        }

        /// The settings' text under a preview is a RichTextLabel in Godot, which puts nothing between its lines: 22 px at size 17.
        [Test]
        public void TheLinesOfARichTextFollowEachOtherAsGodots()
        {
            float RichHeight(string text)
            {
                page.Clear();
                var rich = new UiRichText();
                rich.SetNormalFont("semi");
                rich.SetNormalFontSize(17);
                rich.Text = text;
                rich.style.position = Position.Absolute;
                rich.style.flexShrink = 0f;
                page.Add(rich);
                window.LayOut();
                return rich.layout.height;
            }
            Assert.That((RichHeight("A\nB\nC\nD\nE\nF\nG\nH\nI\nJ\n[color=#f9bf06]K[/color]") - RichHeight("A")) / 10f, Is.EqualTo(22f).Within(0.5f));
        }

        /// A field without a text draws its caret from the font's line height: it stands where it stands beside a first letter.
        [Test]
        public void TheCaretOfAnEmptyFieldStandsAsBesideALetter()
        {
            Vector2 Caret(string text)
            {
                page.Clear();
                var field = new UiLineEdit { Text = text };
                field.AddThemeFontOverride("bold");
                field.AddThemeFontSizeOverride(20);
                field.style.position = Position.Absolute;
                field.style.width = 300f;
                page.Add(field);
                window.LayOut();
                field.Focus();
                window.LayOut();
                return field.textSelection.cursorPosition;
            }
            Assert.That(Caret("").y, Is.EqualTo(Caret("A").y).Within(1f));
        }
    }
}
