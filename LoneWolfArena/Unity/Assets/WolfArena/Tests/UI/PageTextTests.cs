// tests only: Assets/WolfArena/Tests/UI/PageTextTests.cs (EditMode, WolfArena.UI.Tests).
// A player must be able to read what he agrees to. The four pages that tell him: an invite to a paid room (its entry fee and
// its prize, before JOIN), a withdrawal that was sent, the rules a room is made with and the rules of the room he is in, each
// line in its own place. Then every page of the app (EveryPage) on a 16:9, a 4:3 and a 22:9 screen: no two texts lie on each
// other, none goes under a plate, leaves the plate it stands on or is cut without a "..." (PageTexts reads them), and what is
// typed in a field moves nothing. A page that has such a fault for a known reason is named in KNOWN, with the reason.
using System;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI.Tests
{
    public class PageTextTests
    {
        static readonly string[] SCREENS = { "1280x720", "1280x960", "1760x720" };

        static (int w, int h) Size(string screen)
        {
            string[] s = screen.Split('x');
            return (int.Parse(s[0], CultureInfo.InvariantCulture), int.Parse(s[1], CultureInfo.InvariantCulture));
        }

        // ------------------------------------------------------------------------- the pages he says yes to

        /// The pages of `all` whose name begins with `name`, each handed to `look`; at least one.
        static void Open(Action<int, int, EveryPage.Look> all, string screen, string name, Action<string, PageTexts, VisualElement> look)
        {
            int n = 0;
            (int w, int h) = Size(screen);
            all(w, h, (page, root) =>
            {
                if (!page.StartsWith(name, StringComparison.Ordinal)) return;
                n++;
                look(screen + " " + page, new PageTexts(root), root);
            });
            Assert.That(n, Is.GreaterThan(0), name);
        }

        /// The lines `caption`, `value` of a page, from the top: both texts whole and to be seen now, side by side on one line,
        /// and no line on the one before it. Returns where the last one ends.
        static float Lines(string page, PageTexts texts, params (string caption, string value)[] lines)
        {
            float end = 0f;
            foreach (var (caption, value) in lines)
            {
                PageTexts.Shown c = texts.Find(caption), v = texts.Find(value);
                string line = page + ": " + caption + " " + value;
                Assert.That(c, Is.Not.Null, line + ": its caption is there once");
                Assert.That(v, Is.Not.Null, line + ": its value is there once");
                foreach (PageTexts.Shown t in new[] { c, v })
                {
                    Assert.That(t.Fault, Is.Null, line + ": " + t);
                    Assert.That(t.Seen, Is.EqualTo(t.Box), line + ": all of it is on the screen");
                    Assert.That(t.Box.y, Is.GreaterThan(end), line + ": " + t + " is under the line before");
                }
                Assert.That(v.Box.x, Is.GreaterThan(c.Box.xMax + 4f), line + ": the value stands beside its caption");
                Assert.That(v.Box.center.y, Is.EqualTo(c.Box.center.y).Within(3f), line + ": on one line");
                end = Mathf.Max(c.Box.yMax, v.Box.yMax);
            }
            return end;
        }

        /// lobby_coins.gd show_invite: what a paid room costs and pays is read before JOIN is tapped.
        [Test]
        public void AnInviteToAPaidRoomSaysItsFeeAndItsPrizeAboveJoin([ValueSource(nameof(SCREENS))] string screen)
        {
            Open(EveryPage.LobbyAndCoins, screen, "PAID CHALLENGE INVITE", (page, texts, root) =>
            {
                string room = root.Q<Label>("InviteRoom").text;
                float end = Lines(page, texts, ("ROOM", room), ("TEAM SIZE", "SQUAD (4 VS 4)"), ("ENTRY", "1000 COINS"), ("PRIZE POOL", "UP TO 8000 DIAMONDS"));
                PageTexts.Shown join = texts.Find("JOIN");
                Assert.That(join, Is.Not.Null, page + ": JOIN");
                Assert.That(root.Q("InviteJoin").worldBound.y, Is.GreaterThan(end), page + ": JOIN stands under what it agrees to");
                Assert.That(texts.Faults(), Is.Empty, page);
            });
        }

        /// lobby_coins.gd withdraw_done: the request's id, the UPI ID it is paid to, the amount and its state, on a plate as large
        /// as they need in the middle of the page.
        [Test]
        public void AWithdrawalThatWasSentSaysWhatGoesWhere([ValueSource(nameof(SCREENS))] string screen)
        {
            Open(EveryPage.LobbyAndCoins, screen, "REQUEST SENT", (page, texts, root) =>
            {
                string upi = root.Q<Label>("WithdrawTo").text;
                float end = Lines(page, texts, ("REQUEST ID", "W1234567890"), ("UPI ID", upi), ("AMOUNT", "100000 DIAMONDS  =  ₹100000"), ("STATE", "REQUESTED"));
                Assert.That(texts.Find(root.Q<Label>("WithdrawNext").text).Box.y, Is.GreaterThan(end), page + ": what comes next stands under them");
                Assert.That(texts.Faults(), Is.Empty, page);
                // Godot's plate on 1280x720: 616x364 at 332,208 (UI Toolkit's texts are up to a pixel lower than Godot's)
                Rect plate = root.Q("WithdrawDone").worldBound, body = root.Q("PageBody").worldBound;
                Assert.That(plate.width, Is.EqualTo(616f), page + ": as wide as its text wraps");
                Assert.That(plate.height, Is.EqualTo(364f).Within(4f), page + ": as high as its lines");
                Assert.That(plate.center.x, Is.EqualTo(body.center.x).Within(1f), page + ": in the middle");
                Assert.That(plate.center.y, Is.EqualTo(body.center.y).Within(1f), page + ": in the middle");
            });
        }

        /// room_create.gd's GAME page: the six YES / NO rules, two in a row.
        [Test]
        public void EveryYesAndNoOfARoomsRulesHasItsOwnPlace([ValueSource(nameof(SCREENS))] string screen)
        {
            Open(EveryPage.Rooms, screen, "CREATE ROOM game", (page, texts, root) =>
            {
                var rows = new List<Rect>();
                foreach (string[] rule in RoomTexts.YES_NO)
                {
                    string line = page + ": " + rule[1];
                    VisualElement row = root.Q("Rule_" + rule[0]);
                    var read = new List<PageTexts.Shown>();
                    foreach (PageTexts.Shown t in texts.All)
                        if (row.Contains(t.On)) read.Add(t);
                    // (YES and NO after the mark of the one that is on)
                    Assert.That(read.ConvertAll(t => t.Text.Substring(t.Text.StartsWith("(", StringComparison.Ordinal) ? t.Text.IndexOf(')') + 2 : 0)),
                        Is.EqualTo(new[] { rule[1], "?", "YES", "NO" }), line);
                    Rect place = row.worldBound;
                    for (int i = 0; i < read.Count; i++)
                    {
                        Assert.That(read[i].Box.y >= place.y && read[i].Box.yMax <= place.yMax, Is.True, line + ": " + read[i] + " in its row");
                        if (i > 0) Assert.That(read[i].Box.x, Is.GreaterThan(read[i - 1].Box.xMax), line + ": " + read[i] + " after the one before");
                    }
                    Assert.That(place.height, Is.GreaterThanOrEqualTo(48f), line + ": high enough for a finger");
                    foreach (Rect other in rows) Assert.That(place.Overlaps(other), Is.False, line + ": its row stands on another one");
                    rows.Add(place);
                }
            });
        }

        /// room_page.gd's rule table: every rule it shows with its value, for the host and for a player who joined.
        [Test]
        public void ARoomsRulesAreReadOnItsPage([ValueSource(nameof(SCREENS))] string screen)
        {
            Open(EveryPage.Rooms, screen, "ROOM of", (page, texts, root) =>
            {
                int shown = 0;
                foreach (VisualElement key in root.Query<Label>().Where(l => l.name != null && l.name.StartsWith("RuleKey_", StringComparison.Ordinal)).ToList())
                {
                    string rule = key.name.Substring("RuleKey_".Length);
                    var value = root.Q<Label>("RuleValue_" + rule);
                    Assert.That(value, Is.Not.Null, page + ": " + rule);
                    PageTexts.Shown k = texts.All.Find(t => t.On == key), v = texts.All.Find(t => t.On == value);
                    Assert.That(k, Is.Not.Null, page + ": " + rule + ": its name is shown");
                    Assert.That(v, Is.Not.Null, page + ": " + rule + ": its value is shown");
                    Assert.That(v.Box.x, Is.GreaterThan(k.Box.xMax), page + ": " + v + " beside " + k);
                    // (as in Godot a Label stands in the middle of its cell with its text at its top: a value beside a name that keeps
                    // 28 px is 4 px lower)
                    Assert.That(v.Box.center.y, Is.EqualTo(k.Box.center.y).Within(6f), page + ": " + v + " on the line of " + k);
                    shown++;
                }
                Assert.That(shown, Is.GreaterThanOrEqualTo(4), page + ": the rules a player reads without a tap");
            });
        }

        // ------------------------------------------------------------------------------------- every page

        /// What a page may still show, one by one: the page (its name begins so), what the reader says of it (it holds this),
        /// and why.
        static readonly (string page, string fault, string why)[] KNOWN =
        {
            ("CHAT", "\"MESSAGE (100 CHARACTERS)\"", CHAT_HINT), ("GROUP CHAT", "\"MESSAGE (100 CHARACTERS)\"", CHAT_HINT),
        };

        const string CHAT_HINT = "the hint of the chat's field is 279 px long in a room of 255 in Godot too (lobby_net.gd)";

        /// Godot's LineEdit is as wide as its place whatever is typed: the longest text a field takes moves nothing on its page.
        static void Type(string page, VisualElement root, List<string> faults)
        {
            List<VisualElement> others = root.Query<VisualElement>().Where(e => e.GetFirstAncestorOfType<UiLineEdit>() == null).ToList();
            foreach (UiLineEdit field in root.Query<UiLineEdit>().ToList())
            {
                if (!(field.worldBound.width > 0f)) continue;           // (it is not shown)
                List<Rect> With(string typed)
                {
                    field.Text = typed;
                    EveryPage.Settle(root);
                    return others.ConvertAll(e => e.worldBound);
                }
                string was = field.Text;
                List<Rect> empty = With(""), full = With(new string('W', field.MaxLength > 0 ? field.MaxLength : 200));
                for (int i = 0; i < others.Count; i++)
                {
                    Rect a = empty[i], b = full[i];
                    if (!(Mathf.Max(Mathf.Abs(a.x - b.x), Mathf.Abs(a.y - b.y), Mathf.Abs(a.width - b.width), Mathf.Abs(a.height - b.height)) > 0.6f)) continue;
                    faults.Add(page + ": typing in " + field.name + " moves " + others[i].name + " " + others[i].GetType().Name + " from " + a + " to " + b);
                    break;
                }
                With(was);
            }
        }

        static void Read(Action<int, int, EveryPage.Look> all, string screen)
        {
            int pages = 0, texts = 0;
            var faults = new List<string>();
            (int w, int h) = Size(screen);
            all(w, h, (page, root) =>
            {
                pages++;
                var read = new PageTexts(root);
                texts += read.All.Count;
                if (read.All.Count == 0) faults.Add(page + ": no text is seen on it");
                foreach (string f in read.Faults())
                    if (!Array.Exists(KNOWN, k => page.StartsWith(k.page, StringComparison.Ordinal) && f.Contains(k.fault)))
                        faults.Add(page + ": " + f);
                if (screen == SCREENS[0]) Type(page, root, faults);
            });
            Assert.That(texts, Is.GreaterThan(4 * pages), "the pages' texts were read");
            Assert.That(faults, Is.Empty, screen + ": " + faults.Count + " faults on " + pages + " pages\n" + string.Join("\n", faults) + "\n");
        }

        [Test]
        public void TheLobbysAndTheCoinsPagesAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.LobbyAndCoins, screen);

        [Test]
        public void TheSettingsPagesAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.Settings, screen);

        [Test]
        public void TheInboxsPagesAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.Inbox, screen);

        [Test]
        public void TheCupsPagesAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.Cups, screen);

        [Test]
        public void TheFriendsPagesAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.Social, screen);

        [Test]
        public void TheMatchsPagesAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.MatchScreens, screen);

        [Test]
        public void TheRoomsPagesAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.Rooms, screen);

        [Test]
        public void TheLoginAndTheWardrobeAreReadable([ValueSource(nameof(SCREENS))] string screen) => Read(EveryPage.LoginAndWardrobe, screen);

        // ------------------------------------------------------------------------------------- the reader

        UiFonts fonts;
        GodotWindow window;

        /// A page with `fill`'s texts, read.
        List<string> Faults(Action<VisualElement> fill)
        {
            var page = new VisualElement { name = "Page" };
            fill(page);
            window.Root.Clear();
            window.Show(page);
            return new PageTexts(page).Faults();
        }

        static Label At(VisualElement on, string text, float x, float y, int size = 20)
        {
            Label l = UiKit.Label(text, size, Color.white, "bold");
            l.style.position = Position.Absolute;
            l.style.left = x;
            l.style.top = y;
            on.Add(l);
            return l;
        }

        static void Field(VisualElement on, string typed, string placeholder, float x = 0f)
        {
            var f = new UiLineEdit { name = "Field", Text = typed, PlaceholderText = placeholder };
            f.style.position = Position.Absolute;
            f.style.left = x;
            f.style.width = 100f;
            f.style.height = 40f;
            on.Add(f);
        }

        static UiPanel Plate(VisualElement on, string name, float x, float y, float w, float h)
        {
            var p = new UiPanel { name = name, Panel = UiKit.Box(new Color(0.1f, 0.1f, 0.1f, 1f), 0, 0, Color.clear, 0f) };
            p.style.position = Position.Absolute;
            p.style.left = x;
            p.style.top = y;
            p.style.width = w;
            p.style.height = h;
            on.Add(p);
            return p;
        }

        [Test]
        public void TheReaderSeesEachKindOfFault()
        {
            Services.Reset();
            fonts = new UiFonts();
            Services.Register<IUiFonts>(fonts);
            window = new GodotWindow(fonts);
            try
            {
                Assert.That(Faults(p =>
                {
                    At(p, "ENTRY 20", 10, 10);
                    At(p, "PRIZE 80", 10, 40);
                    At(Plate(p, "Plate", 150, 10, 200, 60), "READY", 20, 10);
                }), Is.Empty, "a page in order");
                Assert.That(Faults(p =>
                {
                    At(p, "ENTRY 20", 10, 10);
                    At(p, "PRIZE 80", 60, 16);
                }), Has.Count.EqualTo(1).And.Some.Contains("\"ENTRY 20\"").And.Some.Contains("lie on each other"), "two texts on each other");
                Assert.That(Faults(p =>
                {
                    At(p, "ENTRY 20", 10, 10);
                    Plate(p, "Plate", 50, 0, 200, 60);
                }), Has.Count.EqualTo(1).And.Some.Contains("goes under Plate"), "a text half under a plate");
                Assert.That(Faults(p =>
                {
                    At(p, "ENTRY 20", 10, 10);
                    Plate(p, "Plate", 0, 0, 200, 60);
                }), Has.Count.EqualTo(1).And.Some.Contains("is hidden by Plate"), "a text wholly under a plate");
                Assert.That(Faults(p =>
                {
                    foreach (string word in new[] { "JOIN", "CLOSE" })
                    {
                        UiButton b = UiKit.Button(word, 20, "dark", new Vector2(160f, 56f));
                        b.name = word;
                        b.style.position = Position.Absolute;
                        b.style.top = p.childCount * 18f;
                        p.Add(b);
                    }
                }), Has.Count.EqualTo(1).And.Some.StartsWith("\"JOIN\"").And.Some.Contains("is hidden by CLOSE"), "a button on another one");
                Assert.That(Faults(p => At(Plate(p, "Plate", 10, 10, 60, 40), "A LONG WORD", 5, 5)),
                    Has.Count.EqualTo(1).And.Some.Contains("leaves its plate Plate"), "a text wider than its plate");
                Assert.That(Faults(p => At(p, "A LONG WORD", UiRoot.VIEWPORT_WIDTH - 70, 10)), Has.Count.EqualTo(1).And.Some.Contains("is cut"), "a text beyond the screen");
                Assert.That(Faults(p =>
                {
                    Label l = At(p, "A LONG WORD", 10, 10);
                    l.style.width = 60f;
                    l.style.overflow = Overflow.Hidden;
                }), Has.Count.EqualTo(1).And.Some.Contains("is cut"), "a text cut by its own box");
                Assert.That(Faults(p => UiKit.Ellipsis(At(p, "A LONG WORD", 10, 10)).style.width = 60f), Is.Empty, "a text that ends in ...");
                Assert.That(Faults(p =>
                {
                    UiPanel popup = Plate(p, "Popup", 10, 10, 220, 60);
                    Field(popup, "WHAT A PLAYER TYPES", "");
                    At(popup, "SEND", 110, 10);
                }), Is.Empty, "a field scrolls what is typed in it");
                Assert.That(Faults(p => Field(Plate(p, "Popup", 10, 10, 220, 60), "WHAT A PLAYER TYPES", "", 180f)), Has.Count.EqualTo(1).And.Some.Contains("leaves its plate"), "a field too far right");
                Assert.That(Faults(p => Field(p, "", "YOUR NAME")), Is.Empty, "a placeholder that fits");
                Assert.That(Faults(p => Field(p, "", "WHAT A PLAYER MAY TYPE")), Has.Count.EqualTo(1).And.Some.Contains("is cut"), "a placeholder too long for its field");
                Assert.That(Faults(p =>
                {
                    At(p, "UNDER", 10, 10);
                    var popup = new UiColorRect { name = "Popup", Color = new Color(0f, 0f, 0f, 0.4f) };
                    UiKit.FullRect(popup);
                    p.Add(popup);
                    At(popup, "OVER", 10, 10);
                }), Is.Empty, "a popup is read by itself");
                Assert.That(Faults(p =>
                {
                    At(p, "ENTRY 20", 10, 10);
                    var notice = new VisualElement();
                    UiLayout.MarkCanvasLayer(notice);
                    p.Add(notice);
                    At(Plate(notice, "Notice", 0, 0, 200, 60), "ANN IS ONLINE", 5, 5);
                }), Is.Empty, "a notice comes over the page");
                Assert.That(Faults(p =>
                {
                    var notice = new VisualElement();
                    UiLayout.MarkCanvasLayer(notice);
                    p.Add(notice);
                    At(notice, "ANN IS ONLINE", 10, 10);
                    Plate(notice, "Accept", 0, 0, 200, 60);
                }), Has.Count.EqualTo(1).And.Some.Contains("is hidden by Accept"), "a notice's own text under its button");
                Assert.That(Faults(p =>
                {
                    var c = new Canvas2D(fonts);
                    c.Draw += ci => ci.DrawString("bold", new Vector2(20f, 30f), "DRAWN", HAlign.Left, -1f, 20, Color.white);
                    p.Add(c);
                    At(p, "ENTRY 20", 30, 12);
                }), Has.Count.EqualTo(1).And.Some.Contains("\"DRAWN\""), "a canvas's text and a label");
            }
            finally
            {
                window.Dispose();
                Services.Reset();
                fonts.Dispose();
            }
        }
    }
}
