// Guns lane: the page GUNS of the lobby: every gun of the game, one at a time, big and turning, and its name: nothing to
// study. MAKE IT MY GUN: the gun pick opens on it from then on; TRY IT: the training with that gun in hand, which
// shows what no table does, and back to it.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// GUNS, a page over the lobby (LobbyDialogs.Host: the X, Android back and a window that opens close it like every page). The
    /// names are the table's; nothing is locked and nothing is for sale here.
    /// </summary>
    public sealed class GunsPage : VisualElement
    {
        public const string NODE = "GunsPage", TITLE = "GUNS", TRY = "TRY IT", MAKE_MINE = "MAKE IT MY GUN", MINE = "MY GUN", ICON = "v_guns";

        /// <summary>The card of a gun that was just made one's own grows by so much and goes back, each way so long (s).</summary>
        public const float POP = 0.08f;
        public const double POP_S = 0.12;

        readonly Lobby lobby;
        readonly VisualElement inner;
        readonly GunWindow window;
        readonly Label gunName;
        readonly Canvas2D mine;
        readonly UiButton tryIt, makeMine;
        readonly List<UiButton> tabs = new List<UiButton>();
        readonly List<UiButton> cards = new List<UiButton>();
        List<string> guns = new List<string>();
        int group = -1;
        UiButton popping;
        double popped;

        /// <summary>The gun of the training that TRY IT started, "" for none: the next lobby opens the page on it, once (Lobby.Ready).
        /// </summary>
        public static string Tried = "";

        /// <summary>The gun on the page.</summary>
        public string Gun { get; private set; } = "";

        /// <summary>This player's own gun, the one the gun pick opens on: his last pick, or the one he made his own here.</summary>
        public string Own { get; private set; }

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
            return id != null && Weapons.PICKABLE.Contains(id) ? id : Weapons.DEFAULT_PICK;
        }

        GunsPage(Lobby lobby)
        {
            this.lobby = lobby;
            Own = LastPick();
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
                UiButton tab = UiKit.SideTab(GunWords.CLASSES[k].word, false, GunsLayout.TAB_TEXT, new Vector2(GunsLayout.TAB_W, GunsLayout.TAB_H));
                tab.name = "GunClass_" + GunWords.CLASSES[k].of;
                Put(tab, GunsLayout.Tab(k));
                tab.Pressed += () => ShowClass(at);
                tabs.Add(tab);
                inner.Add(tab);
            }
            window = new GunWindow(View);
            inner.Add(window);
            gunName = UiKit.Label("", 58, UiKit.TEXT, "heavy");
            gunName.name = "GunName";
            gunName.pickingMode = PickingMode.Ignore;
            gunName.style.unityTextAlign = TextAnchor.MiddleLeft;
            gunName.style.position = Position.Absolute;
            inner.Add(gunName);
            makeMine = UiKit.HeroButton(MAKE_MINE, 32, new Vector2(GunsLayout.MINE_W, GunsLayout.BUTTON_H), "light");
            makeMine.name = "GunMakeMine";
            makeMine.Pressed += MakeMine;
            inner.Add(makeMine);
            mine = new Canvas2D { name = "GunMine" };
            mine.Draw += DrawMine;
            inner.Add(mine);
            tryIt = UiKit.HeroButton(TRY, 38, new Vector2(GunsLayout.TRY_W, GunsLayout.BUTTON_H));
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
                    StyleTab(tabs[k], k == of);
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
            gunName.text = Weapons.DefOrDefault(id).Name;
            foreach (UiButton card in cards)
                lobby.RedrawOf(card);
            ShowMine();
            View.Show(id);
        }

        // (the one on the hip is everybody's: no button for it)
        void ShowMine()
        {
            bool own = string.Equals(Gun, Own, StringComparison.Ordinal);
            makeMine.style.display = !own && Weapons.PICKABLE.Contains(Gun) ? DisplayStyle.Flex : DisplayStyle.None;
            mine.style.display = own ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>A class's tab: its first gun, or the one that is there when it is of this class.</summary>
        public void ShowClass(int k)
        {
            if (k != group)
                Show(GunWords.GunsOf(k)[0]);
        }

        /// <summary>MAKE IT MY GUN: the gun pick opens on this gun from now on (the setting last_pick, as a pick of a match keeps it), written
        /// at once.</summary>
        public void MakeMine()
        {
            if (string.Equals(Gun, Own, StringComparison.Ordinal) || !Weapons.PICKABLE.Contains(Gun) || !Services.TryGet(out GameState game))
                return;
            game.Settings["last_pick"] = Own = Gun;
            game.PersistSettings();
            ShowMine();
            foreach (UiButton card in cards)
                lobby.RedrawOf(card);
            (popping, popped) = (cards[guns.IndexOf(Gun)], 0.0);
        }

        /// <summary>TRY IT: the training with this gun in hand (Lobby.StartPractice says why not, when it may not start).</summary>
        public void TryIt() => lobby.StartPractice(Gun);

        /// <summary>One frame of the page.</summary>
        public void Process(double delta)
        {
            tryIt.MarkDirtyRepaint();               // (its water moves)
            makeMine.MarkDirtyRepaint();
            if (popping != null)
                Pop(delta);
            window.Process(delta);
            RenderTexture was = View.Film;
            View.Step(delta);
            if (View.Film != was)
                window.MarkDirtyRepaint();
        }

        void Pop(double delta)
        {
            popped += delta;
            if (popped >= POP_S * 2.0)
            {
                popping.style.scale = StyleKeyword.Null;
                popping = null;
                return;
            }
            float k = 1f + POP * (float)Math.Min(popped / POP_S, 2.0 - popped / POP_S);
            popping.style.scale = new Scale(new Vector3(k, k, 1f));
        }

        // ------------------------------------------------------------------ its look

        // (a card stands out from the page, chosen or not; the chosen one is teal, as in the gun pick of a match)
        static readonly Color PLATE = UiColor.WithAlpha(UiKit.LINE, 0.13f), HELD = UiColor.WithAlpha(UiKit.LINE, 0.13f), CHOSEN = UiColor.Lerp(UiColor.WithAlpha(UiKit.LINE, 0.13f), UiKit.ACCENT, 0.3f);

        void DrawCard(ICanvas2D ci, UiButton b, string id)
        {
            var r = new Rect(Vector2.zero, GunsLayout.Card(0).size);
            bool on = string.Equals(id, Gun, StringComparison.Ordinal);
            HudDraw.CutPlate(ci, r, CARD_CUT, on ? CHOSEN : b.ButtonPressed ? HELD : PLATE);
            Picture(ci, id, GunsLayout.CardPicture, 1f);
            var foot = new Rect(r.x, r.yMax - GunsLayout.CARD_NAME_H, r.width, GunsLayout.CARD_NAME_H);
            if (on)
                ci.DrawRect(foot, UiKit.ACCENT);
            HudDraw.Text(ci, Weapons.DefOrDefault(id).Name, foot.center, GunsLayout.CARD_TEXT, on ? UiKit.INK : UiKit.TEXT, 1, 0, "bold");
            if (string.Equals(id, Own, StringComparison.Ordinal))
                DrawOwnCorner(ci);
        }

        // (a class that is not open stands on the same plate as a card: the page is too dark for the menus' quiet box)
        static void StyleTab(UiButton tab, bool on)
        {
            UiKit.StyleSideTab(tab, on);
            if (on)
                return;
            var plate = UiKit.Chamfer(PLATE, 10, 0, Color.clear, 0f);
            plate.ContentMarginLeft = 22f;
            plate.ContentMarginRight = 10f;
            tab.AddThemeStyleboxOverride("normal", plate);
        }

        /// <summary>One's own gun's card: a teal corner with a tick along the plate's cut, at the upper left: the muzzle of a long gun is at
        /// the upper right, its name at the foot.</summary>
        public const float OWN_CORNER = 38f, CARD_CUT = 10f;

        static readonly Vector2[] corner =
        {
            new Vector2(CARD_CUT, 0f), new Vector2(OWN_CORNER, 0f), new Vector2(0f, OWN_CORNER), new Vector2(0f, CARD_CUT),
        };
        static readonly Vector2[] tick = new Vector2[3];

        static void DrawOwnCorner(ICanvas2D ci)
        {
            ci.DrawColoredPolygon(corner, UiKit.ACCENT_FILL);
            LobbyPlate.DrawTick(ci, new Vector2(12.5f, 12.5f), 13f, UiKit.ON_ACCENT, tick);
        }

        // The place of MAKE IT MY GUN once it is: a dark plate that says so, and no button.
        static void DrawMine(ICanvas2D ci)
        {
            var r = new Rect(Vector2.zero, ci.Size);
            HudDraw.CutPlate(ci, r, 12.0, UiColor.WithAlpha(UiKit.TAB_DARK, 0.76f));
            HudDraw.CutEdge(ci, new Rect(r.x + 1f, r.y + 1f, r.width - 2f, r.height - 2f), 12.0, UiColor.WithAlpha(UiKit.ACCENT_TOP, 0.55f), 2.0);
            LobbyPlate.DrawTick(ci, r.center + new Vector2(-62f, 0f), 30f, UiKit.ACCENT_TOP, tick);
            HudDraw.Text(ci, MINE, r.center + new Vector2(20f, 0f), 32, UiKit.TEXT, 1, 0, "heavy");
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
            Put(gunName, at.Name);
            Put(window, at.Window);
            Put(makeMine, at.Mine);
            Put(mine, at.Mine);
            Put(tryIt, at.Try);
        }
    }
}
