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
    /// The typing bar with a phone's keyboard under it, both of them stand-ins (Phone: what App's Platform answers;
    /// PhoneKeys: UI Toolkit's TouchScreenKeyboard, whose text the field takes over ten times a second): the bar sits where
    /// Android says the keyboard ends, Android is asked a few times a second and only while a field is typed in, what the
    /// game does to a field's text reaches the keyboard, which would bring the old text back, and the keyboard goes with
    /// its field.
    /// </summary>
    public class KeyboardLiftPhoneTests
    {
        const double FRAME = 1.0 / 60.0;
        static readonly Vector2 WINDOW = new Vector2(2142f, 960f);

        /// <summary>A phone whose window is WINDOW: its keyboard's height, and how often it was asked.</summary>
        sealed class Phone : IPlatform
        {
            public int Keyboard, Asked;

            public int VirtualKeyboardHeight
            {
                get
                {
                    Asked++;
                    return Keyboard;
                }
            }

            public string OsName => "Android";
            public string UniqueId => "";
            public string Model => "";
            public bool HasFeature(string tag) => string.Equals(tag, "mobile", StringComparison.Ordinal);
            public void Vibrate(int ms) { }
            public string ClipboardGet() => "";
            public void ClipboardSet(string text) { }
            public void OpenUrl(string url) { }
            public float ScreenRefreshRate => 60f;
            public float[] SafeAreaInsets => new float[4];
            public bool MicGranted => false;
            public void RequestMic(Action<bool> done) => done?.Invoke(false);
            public string SigningCheck(IList<byte[]> acceptedCertSha256) => "ok";
            public string ArchitectureName => "arm64";
            public bool PerAppIds() => true;
        }

        /// <summary>The phone's keyboard, which a field opens with its text when it gets the focus.</summary>
        sealed class PhoneKeys : IPhoneKeys
        {
            readonly UiLineEdit field;
            public int Opened, Closed;

            public PhoneKeys(UiLineEdit field)
            {
                this.field = field;
                field.FakeKeys = this;
                field.RegisterCallback<FocusInEvent>(_ =>
                {
                    Opened++;
                    Text = field.Text;
                }, TrickleDown.TrickleDown);
            }

            public string Text { get; set; } = "";
            public int Limit { get; set; }
            public void Close() => Closed++;

            /// <summary>The player types: the keyboard has it at once, the field after its next look (Poll).</summary>
            public void Type(string text) => Text += text;

            /// <summary>UI Toolkit's look at the keyboard, ten times a second (TouchScreenTextEditorEventHandler): the
            /// field takes its text over, as typed.</summary>
            public void Poll()
            {
                if (string.Equals(Text, field.Text, StringComparison.Ordinal))
                    return;
                field.SetValueWithoutNotify(Text);
                field.EmitTextChanged();
            }
        }

        UiFonts fonts;
        FakeClock clock;
        Phone phone;
        GameObject host;
        VisualElement page;
        KeyboardLift kb;
        readonly List<string> submitted = new List<string>();

        [SetUp]
        public void SetUp()
        {
            Services.Reset();
            KeyboardLift.ResetForTests();
            fonts = new UiFonts();
            clock = new FakeClock { Ms = 1000 };
            phone = new Phone();
            Services.Register<IUiFonts>(fonts);
            Services.Register<IAudio>(new FakeAudio());
            Services.Register<IClock>(clock);
            Services.Register<IPlatform>(phone);
            submitted.Clear();
            host = new GameObject("Page");
            page = UiRoot.Create(host.transform, fonts).rootVisualElement;
            kb = KeyboardLift.Ensure(fonts);
            kb.WindowSize = () => WINDOW;
        }

        [TearDown]
        public void TearDown()
        {
            KeyboardLift.ResetForTests();
            UnityEngine.Object.DestroyImmediate(host);
            Services.Reset();
            fonts.Dispose();
        }

        UiLineEdit Field(string name, bool keep = false)
        {
            var f = new UiLineEdit { name = name };
            if (keep)
                UiLayout.SetMeta(f, "kb_keep", true);
            f.TextSubmitted += t => submitted.Add(t);
            f.style.position = Position.Absolute;
            f.style.left = 200f + 500f * page.childCount;
            f.style.top = 600f;
            f.style.width = 400f;
            f.style.height = 56f;
            page.Add(f);
            ScreenTree.LayOut(page);
            return f;
        }

        void Frames(int n)
        {
            for (int i = 0; i < n; i++)
            {
                clock.Us += 16667;
                KeyboardLift.Step(FRAME);
            }
        }

        bool Shown => UiLayout.IsVisible(kb.Bar);

        // ------------------------------------------------------------------ the keyboard's height

        [Test]
        public void TheBarSitsOnThePhonesKeyboard()
        {
            var f = Field("NameField");
            f.Focus();
            Frames(1);
            Assert.That(Shown, Is.False, "no keyboard yet: no bar");
            phone.Keyboard = 645;
            Frames(60);
            Assert.That(Shown, Is.True, "the keyboard is up: the bar");
            ScreenTree.LayOut(kb);
            float top = 720f - 645f * 720f / 960f;           // the canvas is 720 high, the window 960
            Assert.That(kb.Bar.worldBound.yMax, Is.EqualTo(top).Within(1f), "right on the keyboard");
            Assert.That(kb.Ok.worldBound.yMax, Is.LessThanOrEqualTo(top), "OK over it");
            f.Text = "NEO";
            phone.Keyboard = 0;                              // the phone's back
            Frames(20);
            Assert.That(Shown || f.HasFocus, Is.False, "the keyboard closed: the typing ends");
            Assert.That(submitted, Is.Empty, "and submits nothing");
        }

        [Test]
        public void ThePhoneIsAskedAFewTimesASecondAndOnlyWhileAFieldIsTypedIn()
        {
            var f = Field("NameField");
            Frames(60);
            Assert.That(phone.Asked, Is.Zero, "no field has the focus: not asked");
            phone.Keyboard = 645;
            f.Focus();
            Frames(1);
            Assert.That(phone.Asked, Is.EqualTo(1), "at once");
            Assert.That(Shown, Is.True);
            Frames(59);
            Assert.That(phone.Asked, Is.InRange(4, 6), "a second of typing");
            int asked = phone.Asked;
            var g = Field("RoomCode");
            g.Focus();
            Frames(1);
            Assert.That(phone.Asked, Is.EqualTo(asked + 1), "another field: at once");
            Assert.That(kb.Field == g && Shown, Is.True);
            g.ReleaseFocus();
            Frames(1);
            asked = phone.Asked;
            Frames(60);
            Assert.That(phone.Asked, Is.EqualTo(asked), "the typing is over: not asked");
        }

        [Test]
        public void AFrameOfTypingAllocatesNothing()
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO WOLF");
            keys.Poll();
            kb.TextBox.Size = new Vector2(1388f, 56f);
            Frames(1);
            kb.TextBox.Rebuild();                            // the first frame: the bar placed, the mirror drawn
            Assert.That(Shown, Is.True);
            int asked = phone.Asked;
            Assert.That(() =>
            {
                for (int k = 0; k < 120; k++)
                {
                    clock.Us += 16667;
                    KeyboardLift.Step(FRAME);
                    kb.TextBox.Rebuild();
                }
            }, Is.Not.AllocatingGCMemory());
            Assert.That(phone.Asked, Is.GreaterThan(asked + 6), "the phone was asked on the way");
        }

        // ------------------------------------------------------------------ the keyboard's own text

        [Test]
        public void AChatsLineIsGoneAfterSend()
        {
            var chat = Field("ChatField", true);
            chat.TextSubmitted += _ => chat.Text = "";       // lobby_net.gd send(): _field.text = ""
            var keys = new PhoneKeys(chat);
            phone.Keyboard = 645;
            chat.Focus();
            keys.Type("SEE YOU THERE");
            keys.Poll();
            Frames(1);
            Assert.That(kb.Ok.text, Is.EqualTo("SEND"));
            kb.Ok.EmitPressed();
            Assert.That(submitted, Is.EqualTo(new[] { "SEE YOU THERE" }));
            keys.Poll();
            Assert.That(chat.Text, Is.EqualTo(""), "the keyboard does not bring the line back");
            Assert.That(chat.HasFocus && Shown, Is.True, "a chat goes on (kb_keep)");
            keys.Type("OK");
            keys.Poll();
            kb.Ok.EmitPressed();
            Assert.That(submitted, Is.EqualTo(new[] { "SEE YOU THERE", "OK" }), "the next line is the next line");
        }

        [Test]
        public void AFieldOfDigitsKeepsItsDigits()
        {
            // the room's number and the code of the local games: the handler of text_changed takes other letters out
            var code = Field("RoomCode");
            int changes = 0;
            code.TextChanged += t =>
            {
                changes++;
                string digits = "";
                foreach (char c in t)
                    if (c >= '0' && c <= '9')
                        digits += c.ToString(CultureInfo.InvariantCulture);
                if (digits != t)
                    code.Text = digits;
            };
            var keys = new PhoneKeys(code);
            code.Focus();
            keys.Type("12A");
            keys.Poll();
            Assert.That(code.Text, Is.EqualTo("12"));
            Assert.That(keys.Text, Is.EqualTo("12"), "the keyboard's text is the field's");
            int n = changes;
            keys.Poll();
            keys.Poll();
            Assert.That(changes, Is.EqualTo(n), "nothing more to change");
            keys.Type("3");
            keys.Poll();
            Assert.That(code.Text, Is.EqualTo("123"));
        }

        [Test]
        public void AFieldWithoutTheFocusHasNoKeyboard()
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f) { Text = "OTHER" };
            Assert.That(f.Keys, Is.Null);
            f.Text = "NEO";                                  // RANDOM on the page
            Assert.That(keys.Text, Is.EqualTo("OTHER"), "it types into another field");
            f.Focus();
            Assert.That(f.Keys, Is.SameAs(keys));
            Assert.That(keys.Text, Is.EqualTo("NEO"));
            f.Text = "WOLF";
            Assert.That(keys.Text, Is.EqualTo("WOLF"), "RANDOM while it is typed in");
            f.ReleaseFocus();
            Assert.That(f.Keys, Is.Null);
        }

        [Test]
        public void TheKeyboardTakesNoMoreLettersThanItsField()
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            f.MaxLength = 14;
            f.Focus();
            Assert.That(keys.Limit, Is.EqualTo(14), "virtual_keyboard_show(..., max_length): the letters after it would lie in the keyboard alone");
            f.ReleaseFocus();
            f.MaxLength = 0;
            f.Focus();
            Assert.That(keys.Limit, Is.Zero, "no limit");
        }

        // ------------------------------------------------------------------ the end of the typing

        [Test]
        public void OkClosesTheKeyboard()
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            Frames(1);
            kb.Ok.EmitPressed();
            Assert.That(submitted.Count, Is.EqualTo(1));
            Assert.That(f.HasFocus || Shown, Is.False);
            Assert.That(keys.Closed, Is.EqualTo(1));
            Assert.That(f.Keys, Is.Null);
        }

        /// <summary>The page or popup of the field goes while it is typed in: by its X, or by what OK does (the name popup's
        /// OK closes it).</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void AFieldThatLeavesItsPageTakesTheKeyboardWithIt(bool byOk)
        {
            var popup = new VisualElement();
            page.Add(popup);
            var f = Field("NameField");
            popup.Add(f);
            var keys = new PhoneKeys(f);
            var close = new UiButton();
            close.Pressed += () => popup.RemoveFromHierarchy();
            page.Add(close);
            f.TextSubmitted += _ => popup.RemoveFromHierarchy();
            phone.Keyboard = 645;
            f.Focus();
            Frames(1);
            Assert.That(f.HasFocus && Shown, Is.True);
            if (byOk)
                kb.Ok.EmitPressed();
            else
                close.EmitPressed();
            Assert.That(f.HasFocus, Is.False);
            Assert.That(keys.Closed, Is.EqualTo(1), "the keyboard is closed");
            Frames(1);
            Assert.That(Shown || kb.Processing, Is.False);
            Assert.That(submitted.Count, Is.EqualTo(byOk ? 1 : 0));
        }
    }
}
