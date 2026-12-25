// Guns lane: the page GUNS of the lobby: every gun of the game, one at a time, big and turning, with what it does in a fight, and
// TRY IT: the training with that gun in hand, and back to it.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// GUNS, a page over the lobby (LobbyDialogs.Host: the X, Android back and a window that opens close it like every page). The
    /// numbers are the fight's own (GunFacts), the names the table's; nothing is locked and nothing is for sale here.
    /// </summary>
    public sealed class GunsPage : VisualElement
    {
        public const string NODE = "GunsPage", TITLE = "GUNS", TRY = "TRY IT", ROUNDS = "ROUNDS", ICON = "v_guns";

        readonly Lobby lobby;
        readonly VisualElement inner;
        readonly GunWindow window;
        readonly Label gunName, advice, magazine, rounds;
        readonly Canvas2D bars, facts;
        readonly UiButton tryIt;
        readonly List<UiButton> tabs = new List<UiButton>();
        readonly List<UiButton> cards = new List<UiButton>();
        List<string> guns = new List<string>();
        int columns = 2, group = -1;

        /// <summary>The gun of the training that TRY IT started, "" for none: the next lobby opens the page on it, once (Lobby.Ready).
        /// </summary>
        public static string Tried = "";

        /// <summary>The gun on the page.</summary>
        public string Gun { get; private set; } = "";

        public GunView View { get; } = new GunView();

        /// <summary>The page over `lobby`, null when another one or none is open. Allocates nothing.</summary>
        public static GunsPage Of(Lobby lobby)
        {
            VisualElement m = lobby?.Dialogs?.Modal;
            return m != null && m.childCount > 0 ? m[0] as GunsPage : null;
        }

        /// <summary>Opens it on `gun` (one the table does not know: on this player's last pick).</summary>
        public static GunsPage Open(Lobby lobby, string gun = "")
        {
            var page = new GunsPage(lobby);
            VisualElement m = lobby.Dialogs.Host(page);
            page.Show(Weapons.GunIds().Contains(gun) ? gun : LastPick());
            UiKit.FadeIn(m, LobbyDialogs.PAGE_FADE_S);
            return page;
        }

        static string LastPick()
        {
            string id = Services.TryGet<GameState>(out var game) ? game.Settings.Get("last_pick") as string : null;
            return id != null && Weapons.GunIds().Contains(id) ? id : Weapons.DEFAULT_PICK;
        }

        GunsPage(Lobby lobby)
        {
            this.lobby = lobby;
            name = NODE;
            UiKit.FullRect(this);
            var ground = new VisualElement { name = "PageBg", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(ground);
            var paint = new PolyCanvas();
            ground.generateVisualContent += mgc =>
            {
                paint.Clear();
                UiKit.DrawPageBg(paint, ground.layout.size);
                paint.Paint(mgc);
            };
            Add(ground);
            inner = new VisualElement { name = "PageInner", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(inner);
            UiKit.KeepClearOfCutout(inner);
            Add(inner);

            for (int k = 0; k < GunWords.CLASSES.Count; k++)
            {
                int at = k;
                UiButton tab = UiKit.SideTab(GunWords.CLASSES[k].word, false, 20, new Vector2(GunsLayout.TAB_W, GunsLayout.TAB_H));
                tab.name = "GunClass_" + GunWords.CLASSES[k].of;
                Put(tab, GunsLayout.Tab(k));
                tab.Pressed += () => ShowClass(at);
                tabs.Add(tab);
                inner.Add(tab);
            }
            window = new GunWindow(View);
            inner.Add(window);
            gunName = Word("GunName", 42, UiKit.TEXT, "heavy", TextAnchor.MiddleLeft);
            advice = Word("GunAdvice", 21, UiKit.AMBER, "bold", TextAnchor.MiddleLeft);
            magazine = Word("GunMagazine", 38, UiKit.TEXT, "heavy", TextAnchor.MiddleRight);
            rounds = Word("GunRounds", 16, UiKit.TEXT_DIM, "bold", TextAnchor.MiddleRight);
            rounds.text = ROUNDS;
            bars = Drawing("GunBars", ci => GunBars.Draw(ci, new Rect(Vector2.zero, bars.Size), GunFacts.For(Gun), columns, GunsLayout.BAR_ROW, 18));
            facts = Drawing("GunFacts", ci => GunFactsDraw.Draw(ci, new Rect(Vector2.zero, facts.Size), GunFacts.For(Gun)));
            tryIt = UiKit.HeroButton(TRY, 30, new Vector2(GunsLayout.TRY_W, GunsLayout.TRY_H));
            tryIt.name = "GunTry";
            tryIt.Pressed += TryIt;
            inner.Add(tryIt);
            LobbyDialogs.PageCorner(inner, TITLE, lobby.Dialogs.Back);
            inner.RegisterCallback<GeometryChangedEvent>(e => Lay(e.newRect.size));
            Lay(new Vector2(1600f, 720f));
            RegisterCallback<DetachFromPanelEvent>(_ => View.Dispose());
        }

        // ------------------------------------------------------------------ what it shows

        /// <summary>`id`'s class, its guns beside it, and `id` itself.</summary>
        public void Show(string id)
        {
            int of = GunWords.ClassOf(id);
            if (of != group)
            {
                group = of;
                guns = GunWords.GunsOf(of);
                for (int k = 0; k < tabs.Count; k++)
                    UiKit.StyleSideTab(tabs[k], k == of);
                foreach (UiButton card in cards)
                {
                    lobby.ForgetDrawn(card);
                    card.RemoveFromHierarchy();
                }
                cards.Clear();
                for (int k = 0; k < guns.Count; k++)
                {
                    string gun = guns[k];
                    UiButton card = lobby.DrawnButton("GunCard_" + gun, (ci, b) => DrawCard(ci, b, gun));
                    Put(card, GunsLayout.Card(k));
                    card.Pressed += () =>
                    {
                        UiKit.Play("ui_select", -6.0);
                        Show(gun);
                    };
                    cards.Add(card);
                    inner.Add(card);
                }
            }
            if (string.Equals(id, Gun, StringComparison.Ordinal))
                return;
            Gun = id;
            WeaponDef gunDef = Weapons.DefOrDefault(id);
            gunName.text = gunDef.Name;
            advice.text = GunWords.Advice(id);
            magazine.text = UiKit.IntText(gunDef.Mag);
            foreach (UiButton card in cards)
                lobby.RedrawOf(card);
            bars.QueueRedraw();
            facts.QueueRedraw();
            View.Show(id);
        }

        /// <summary>A class's tab: its first gun, or the one that is there when it is of this class.</summary>
        public void ShowClass(int k)
        {
            if (k != group)
                Show(GunWords.GunsOf(k)[0]);
        }

        /// <summary>TRY IT: the training with this gun in hand (Lobby.StartPractice says why not, when it may not start).</summary>
        public void TryIt() => lobby.StartPractice(Gun);

        /// <summary>One frame of the page.</summary>
        public void Process(double delta)
        {
            tryIt.MarkDirtyRepaint();               // (its water moves)
            window.Process(delta);
            RenderTexture was = View.Film;
            View.Step(delta);
            if (View.Film != was)
                window.MarkDirtyRepaint();
        }

        // ------------------------------------------------------------------ its look

        static readonly Color PLATE = UiColor.WithAlpha(UiKit.TAB_DARK, 0.55f), CHOSEN = UiColor.WithAlpha(UiKit.CARD, 0.95f),
            HELD = UiColor.WithAlpha(UiKit.CARD, 0.7f);

        void DrawCard(ICanvas2D ci, UiButton b, string id)
        {
            var r = new Rect(Vector2.zero, GunsLayout.Card(0).size);
            bool on = string.Equals(id, Gun, StringComparison.Ordinal);
            HudDraw.CutPlate(ci, r, 10.0, on ? CHOSEN : b.ButtonPressed ? HELD : PLATE);
            Picture(ci, id, new Rect(r.x + 8f, r.y + 14f, r.width - 16f, (r.width - 16f) * 0.375f), 1f);
            HudDraw.Text(ci, Weapons.DefOrDefault(id).Name, new Vector2(r.center.x, r.yMax - 18f), 18, on ? UiKit.TEXT : UiKit.TEXT_DIM, 1, 0, "heavy");
            if (on)
                ci.DrawRect(new Rect(r.x, r.yMax - 3f, r.width, 3f), UiKit.ACCENT_TOP);
        }

        static readonly Dictionary<string, Texture2D> pictures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);

        /// <summary>The gun `id`'s picture in `r` (Art/guns/pick_&lt;id&gt;; a gun without one: its outline as in the match). It is looked up
        /// once: the gun pick draws its cards in every frame.</summary>
        public static void Picture(ICanvas2D ci, string id, Rect r, float alpha)
        {
            if (!pictures.TryGetValue(id, out Texture2D t) || t == null)
            {
                t = Resources.Load<Texture2D>("Art/guns/pick_" + id);
                pictures[id] = t = t != null ? t : UiKit.IconTexture(Weapons.DefOrDefault(id).Icon);
                if (t == null)
                    return;
            }
            float k = Mathf.Min(r.width / t.width, r.height / t.height);
            var size = new Vector2(t.width * k, t.height * k);
            ci.DrawTextureRect(t, new Rect(r.center - size * 0.5f, size), new Color(1f, 1f, 1f, alpha));
        }

        Label Word(string node, int size, Color color, string kind, TextAnchor at)
        {
            Label l = UiKit.Label("", size, color, kind);
            l.name = node;
            l.pickingMode = PickingMode.Ignore;
            l.style.unityTextAlign = at;
            l.style.position = Position.Absolute;
            inner.Add(l);
            return l;
        }

        Canvas2D Drawing(string node, Action<ICanvas2D> draw)
        {
            var c = new Canvas2D { name = node };
            c.Draw += draw;
            inner.Add(c);
            return c;
        }

        static void Put(VisualElement e, Rect r)
        {
            Lobby.Place(e, r.x, r.y, r.width, r.height);
            e.style.right = StyleKeyword.Auto;
            e.style.bottom = StyleKeyword.Auto;
        }

        void Lay(Vector2 size)
        {
            if (!(size.x > 0f && size.y > 0f))
                return;
            GunsLayout at = GunsLayout.For(size.x, size.y);
            columns = at.Columns;
            Put(gunName, at.Name);
            Put(advice, at.Advice);
            advice.style.fontSize = columns > 1 ? 21 : 20;
            Put(window, at.Window);
            Put(magazine, new Rect(at.Window.xMax - 200f, at.Name.y, 122f, 46f));
            Put(rounds, new Rect(at.Window.xMax - 74f, at.Name.y + 13f, 64f, 26f));
            Put(bars, at.Bars);
            Put(facts, at.Facts);
            Put(tryIt, at.Try);
        }
    }
}
