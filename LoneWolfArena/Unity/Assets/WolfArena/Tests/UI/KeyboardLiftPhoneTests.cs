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
    /// game does to a field's text reaches the keyboard, which would bring the old text back, the keyboard goes with its
    /// field, and its done key is the field's ENTER, while the phone's back only puts the keyboard away, in whatever order
    /// its key and the keyboard's end come.
    /// </summary>
    public class KeyboardLiftPhoneTests
    {
        const double FRAME = 1.0 / 60.0;
        const int SOON = 8;                                  // frames: the done key has counted by then
        static readonly Vector2 WINDOW = new Vector2(2142f, 960f);

        /// <summary>A phone whose window is WINDOW: its keyboard's height, what closed it, and how often it was asked.</summary>
        sealed class Phone : SilentPhone, IKeyboardDoneKey
        {
            public int AskedWhatClosedIt;
            public bool ByItsDoneKey;

            public bool KeyboardDoneKey
            {
                get
                {
                    AskedWhatClosedIt++;
                    return ByItsDoneKey;
                }
            }
        }

        /// <summary>One that does not say what closed its keyboard.</summary>
        class SilentPhone : IPlatform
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
                    Status = TouchScreenKeyboard.Status.Visible;
                    Text = field.Text;
                }, TrickleDown.TrickleDown);
            }

            public string Text { get; set; } = "";
            public int Limit { get; set; }
            public TouchScreenKeyboard.Status Status { get; set; }

            public void Close()
            {
                Closed++;
                Status = TouchScreenKeyboard.Status.Done;
            }

            /// <summary>The player types: the keyboard has it at once, the field after its next look (Poll).</summary>
            public void Type(string text) => Text += text;

            /// <summary>UI Toolkit's look at the keyboard, ten times a second while the field has the focus
            /// (TouchScreenTextEditorEventHandler): the field takes its text over, as typed; of a keyboard that is closed
            /// it lets go, and of the focus.</summary>
            public void Poll()
            {
                if (!field.HasFocus)
                    return;
                if (!string.Equals(Text, field.Text, StringComparison.Ordinal))
                {
                    field.SetValueWithoutNotify(Text);
                    field.EmitTextChanged();
                }
                if (Status != TouchScreenKeyboard.Status.Visible)
                    field.ReleaseFocus();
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

        // ------------------------------------------------------------------ the keyboard's done key

        /// <summary>The player's done key: the keyboard's status turns to Done between two frames; its height is still
        /// what it was at the last ask.</summary>
        void PressDone(PhoneKeys keys)
        {
            phone.ByItsDoneKey = true;
            keys.Status = TouchScreenKeyboard.Status.Done;
        }

        [Test]
        public void TheDoneKeyIsTheFieldsEnter()
        {
            var f = Field("NameField");
            f.MaxLength = 8;
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO WOL");
            keys.Poll();
            Frames(30);
            Assert.That(submitted, Is.Empty);
            keys.Type("FX");                                 // the field has not looked since
            PressDone(keys);
            Frames(SOON);
            Assert.That(submitted, Is.EqualTo(new[] { "NEO WOLF" }), "text_submitted, with the last letter the field takes");
            Assert.That(f.HasFocus || Shown || kb.Processing, Is.False, "and the typing is over");
            keys.Poll();
            Frames(60);
            Assert.That(submitted.Count, Is.EqualTo(1), "once");
            f.Focus();
            Frames(60);
            Assert.That(submitted.Count, Is.EqualTo(1), "a new keyboard: nothing is done yet");
        }

        /// <summary>What else closes a keyboard ends the typing and submits nothing.</summary>
        [TestCase(TouchScreenKeyboard.Status.Done, false)]       // the phone's back; the keyboard's own hide key
        [TestCase(TouchScreenKeyboard.Status.Canceled, true)]
        [TestCase(TouchScreenKeyboard.Status.LostFocus, true)]   // the app went to the background
        public void AKeyboardClosedOtherwiseSubmitsNothing(TouchScreenKeyboard.Status how, bool done)
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            keys.Poll();
            Frames(2);
            phone.ByItsDoneKey = done;
            keys.Status = how;
            Frames(3);
            Assert.That(submitted, Is.Empty);
            phone.ByItsDoneKey = true;                       // (what is not to be told any more a moment later)
            Frames(3);
            keys.Poll();
            phone.Keyboard = 0;
            Frames(20);
            Assert.That(submitted, Is.Empty);
            Assert.That(phone.AskedWhatClosedIt, Is.LessThanOrEqualTo(1), "asked once, at once");
            Assert.That(f.HasFocus || Shown, Is.False, "the typing is over");
            Assert.That(f.Text, Is.EqualTo("NEO"));
        }

        [Test]
        public void ABackKeyThatComesToTheAppSubmitsNothing()
        {
            // the phone's back, where the app gets it as a key: Unity closes the keyboard for it as the done key does
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            Frames(1);
            using (var e = KeyDownEvent.GetPooled('\0', KeyCode.Escape, EventModifiers.None))
            {
                e.target = f;
                f.SendEvent(e);
            }
            PressDone(keys);
            Frames(3);
            Assert.That(submitted, Is.Empty);
            keys.Poll();
            f.Focus();
            Frames(1);
            PressDone(keys);
            Frames(SOON);
            Assert.That(submitted.Count, Is.EqualTo(1), "the next keyboard's done key counts");
        }

        [Test]
        public void AChatStaysOpenAfterTheDoneKey()
        {
            var chat = Field("ChatField", true);
            chat.TextSubmitted += _ => chat.Text = "";
            var keys = new PhoneKeys(chat);
            phone.Keyboard = 645;
            chat.Focus();
            keys.Type("SEE YOU THERE");
            PressDone(keys);
            Frames(SOON);
            Assert.That(submitted, Is.EqualTo(new[] { "SEE YOU THERE" }));
            Assert.That(chat.HasFocus, Is.True, "a chat goes on (kb_keep)");
            Assert.That(keys.Opened, Is.EqualTo(2), "its keyboard opened again");
            Assert.That(keys.Status, Is.EqualTo(TouchScreenKeyboard.Status.Visible));
            Assert.That(keys.Text, Is.EqualTo(""), "with the next line, which is empty");
            Frames(2);
            Assert.That(kb.Field == chat && Shown, Is.True, "the bar on it");
            Assert.That(kb.Ok.text, Is.EqualTo("SEND"));
            keys.Type("OK");
            PressDone(keys);
            Frames(SOON);
            Assert.That(submitted, Is.EqualTo(new[] { "SEE YOU THERE", "OK" }));
        }

        [TestCase(false, false)]
        [TestCase(false, true)]
        [TestCase(true, false)]
        [TestCase(true, true)]
        public void OkAndTheDoneKeySubmitOnce(bool keep, bool doneFirst)
        {
            var f = Field(keep ? "ChatField" : "NameField", keep);
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            Frames(1);
            PressDone(keys);                                 // both in one frame
            if (doneFirst)
                Frames(1);
            kb.Ok.EmitPressed();
            Frames(5);
            keys.Poll();
            Frames(5);
            Assert.That(submitted, Is.EqualTo(new[] { "NEO" }));
            Assert.That(f.HasFocus, Is.EqualTo(keep));
        }

        /// <summary>UI Toolkit lets go of a closed keyboard and of the focus in whatever frame it looks: the done key counts
        /// all the same, and once.</summary>
        [Test]
        public void TheDoneKeyCountsWheneverTheFieldLetsGo([Values(false, true)] bool chat, [NUnit.Framework.Range(1, SOON)] int look)
        {
            var f = Field(chat ? "ChatField" : "NameField", chat);
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            Frames(30);
            PressDone(keys);
            Frames(look);
            keys.Poll();
            Frames(SOON - look);
            Assert.That(submitted, Is.EqualTo(new[] { "NEO" }));
            Assert.That(f.HasFocus, Is.EqualTo(chat), "a chat goes on (kb_keep)");
            Assert.That(keys.Opened, Is.EqualTo(chat ? 2 : 1));
            Frames(60);
            Assert.That(submitted.Count, Is.EqualTo(1), "once");
        }

        /// <summary>The window says that the keyboard is gone before the keyboard's own status does.</summary>
        [TestCase(true)]
        [TestCase(false)]
        public void TheKeyboardsHeightGoesFirst(bool doneKey)
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            Frames(30);
            phone.ByItsDoneKey = doneKey;
            phone.Keyboard = 0;
            Frames(15);                                      // (the height is asked a few times a second)
            keys.Status = TouchScreenKeyboard.Status.Done;
            keys.Poll();
            Frames(SOON);
            Assert.That(submitted, Is.EqualTo(doneKey ? new[] { "NEO" } : Array.Empty<string>()));
            Assert.That(f.HasFocus || Shown || kb.Processing, Is.False, "the typing is over");
        }

        /// <summary>The page goes, or another field is typed in, before the done key has counted: nothing is taken.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void AFieldThatIsLeftBeforeTheDoneKeyCounts(bool forAnother)
        {
            var f = Field("NameField");
            var g = Field("RoomCode");
            var keys = new PhoneKeys(f);
            var next = new PhoneKeys(g);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            Frames(30);
            PressDone(keys);
            Frames(2);
            if (forAnother)
                g.Focus();
            else
                page.Clear();
            Frames(60);
            Assert.That(submitted, Is.Empty);
            Assert.That(kb.Field, Is.EqualTo(forAnother ? g : null));
            Assert.That(Shown, Is.EqualTo(forAnother), "the bar is the next field's");
            Assert.That(next.Opened, Is.EqualTo(forAnother ? 1 : 0));
        }

        // ------------------------------------------------------------------ the phone's back

        /// <summary>The phone's back, where it comes to the app as a key: the Input System has it as Escape, and UI Toolkit
        /// sends the page its event of it (TheBackKeysWholeWay): to the field that is typed in, to the panel when none is.</summary>
        void BackKey()
        {
            var panel = page.panel;
            using var e = NavigationCancelEvent.GetPooled();
            e.target = panel.focusController.focusedElement as VisualElement ?? panel.visualTree;
            panel.visualTree.SendEvent(e);
        }

        /// <summary>That key puts the keyboard away as well: the app's Android part does it itself, by the very call it makes
        /// for the done key, so the phone says "by its done key" of both.</summary>
        void ClosedByTheApp(PhoneKeys keys) => PressDone(keys);

        /// <summary>Whatever is half-written stays unsent: only the key tells the phone's back from the done key. `key`: the
        /// frames from the keyboard's end to the key's event: before it (as the phones of the test runs do: the keyboard is
        /// still going when its key is here), in the same frame (0: before the app's look at the keyboard, 1: after it), and
        /// up to five frames later.</summary>
        [Test]
        public void ThePhonesBackTakesNothing([Values(false, true)] bool chat, [Values(-10, -3, -1, 0, 1, 2, 3, 4, 5, 6)] int key)
        {
            var f = Field(chat ? "ChatField" : "NameField", chat);
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            Frames(30);
            if (key <= 0)
            {
                BackKey();
                Frames(-key);
            }
            ClosedByTheApp(keys);
            Frames(Math.Max(key, 1));
            if (key > 0)
                BackKey();
            Frames(2);
            keys.Poll();
            phone.Keyboard = 0;
            Frames(60);
            Assert.That(submitted, Is.Empty);
            Assert.That(f.Text, Is.EqualTo("NEO"), "it stays in its field");
            Assert.That(f.HasFocus || Shown || kb.Processing, Is.False, "the typing is over");
            Assert.That(keys.Opened, Is.EqualTo(1), "and the keyboard stays away");
            phone.Keyboard = 645;
            f.Focus();
            Frames(30);
            PressDone(keys);
            Frames(SOON);
            Assert.That(submitted, Is.EqualTo(new[] { "NEO" }), "the next keyboard's done key counts");
        }

        /// <summary>The keyboard's height goes before its status, and the key is there before both or after them.</summary>
        [Test]
        public void ThePhonesBackWhereTheHeightGoesFirst([Values(-3, 0, 3)] int key)
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            Frames(30);
            if (key <= 0)
            {
                BackKey();
                Frames(-key);
            }
            phone.ByItsDoneKey = true;
            phone.Keyboard = 0;
            for (int i = 0; i < 20 && f.HasFocus; i++)
                Frames(1);                                   // (the height is asked a few times a second)
            keys.Status = TouchScreenKeyboard.Status.Done;
            if (key > 0)
            {
                Frames(key);
                BackKey();
            }
            Frames(60);
            Assert.That(submitted, Is.Empty);
            Assert.That(f.HasFocus || Shown || kb.Processing, Is.False, "the typing is over");
        }

        [Test]
        public void APhoneThatDoesNotSayWhatClosedItsKeyboardTakesNothing()
        {
            Services.Register<IPlatform>(new SilentPhone { Keyboard = 645 });
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            f.Focus();
            keys.Type("NEO");
            Frames(30);
            keys.Status = TouchScreenKeyboard.Status.Done;
            Frames(3);
            keys.Poll();
            Frames(60);
            Assert.That(submitted, Is.Empty);
            Assert.That(f.Text, Is.EqualTo("NEO"));
            Assert.That(f.HasFocus || Shown, Is.False, "the typing is over");
        }

        /// <summary>The key itself, the whole way it takes in the app (PhoneTouch): pressed and let go between two frames, as
        /// a phone's is; a few frames before the keyboard is gone, or after it, when no field has the focus any more.</summary>
        [TestCase(false)]
        [TestCase(true)]
        public void TheBackKeysWholeWay(bool afterTheEnd)
        {
            var f = Field("NameField");
            var keys = new PhoneKeys(f);
            phone.Keyboard = 645;
            using var screen = new PhoneTouch(page) { EveryFrame = () => Frames(1) };
            screen.TapOn(f);
            Assert.That(f.HasFocus, Is.True, "typed in");
            keys.Type("NEO");
            screen.Frames(30);
            keys.Poll();
            if (!afterTheEnd)
            {
                screen.Back();
                screen.Frames(2);
            }
            ClosedByTheApp(keys);
            screen.Frames(2);
            if (afterTheEnd)
            {
                Assert.That(f.HasFocus, Is.False, "it has no keyboard any more");
                screen.Back();
            }
            phone.Keyboard = 0;
            screen.Frames(30);
            Assert.That(submitted, Is.Empty);
            Assert.That(f.HasFocus || Shown || kb.Processing, Is.False, "the typing is over");
            phone.Keyboard = 645;
            screen.TapOn(f);
            screen.Frames(30);
            PressDone(keys);
            screen.Frames(SOON);
            Assert.That(submitted, Is.EqualTo(new[] { "NEO" }), "the next keyboard's done key counts");
        }

        // ------------------------------------------------------------------ what ENTER does

        /// <summary>What a field's ENTER does may take the field away or give the focus to another one.</summary>
        [TestCase("closes the page")]
        [TestCase("goes to the next field")]
        public void TheDoneKeysHandler(string does)
        {
            var f = Field("NameField");
            var g = Field("RoomCode");
            var keys = new PhoneKeys(f);
            var next = new PhoneKeys(g);
            f.TextSubmitted += _ =>
            {
                if (does == "closes the page")
                    page.Clear();
                else
                    g.Focus();
            };
            phone.Keyboard = 645;
            f.Focus();
            keys.Type("NEO");
            Frames(1);
            PressDone(keys);
            Frames(30);
            Assert.That(submitted, Is.EqualTo(new[] { "NEO" }));
            Assert.That(f.HasFocus, Is.False);
            Assert.That(g.HasFocus, Is.EqualTo(does == "goes to the next field"));
            Assert.That(kb.Field == g && Shown, Is.EqualTo(g.HasFocus), "the bar is the next field's");
            Assert.That(next.Status, Is.EqualTo(TouchScreenKeyboard.Status.Visible));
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
