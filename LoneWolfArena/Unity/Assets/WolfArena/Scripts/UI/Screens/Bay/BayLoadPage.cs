// The way onto MONSOON BAY: this page stands from the moment the match's scene is there until the match can be played, while the map is
// made part after part under it (App's BayEntry). The map as it will lie on the map page, what the match is about in three lines, and
// at the foot the water of the other loading pages, which rises with what is done. It takes every tap.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    public sealed class BayLoadPage
    {
        public const string NAME = "BayLoading";
        /// <summary>Over the fight's buttons, over the pages of the match, under the speed test's own page.</summary>
        public const float LAYER = 150f;
        public static readonly string[] LINES = { "20 FIGHTERS, ONE LIFE EACH", "NINE PLACES FLOOD, ONE AFTER THE OTHER", "THE LAST ONE DRY WINS" };
        /// <summary>One of them at the foot, the next match another.</summary>
        public static readonly string[] TIPS =
        {
            "YOU LAND WITH EMPTY HANDS: THE FIRST GUN COUNTS", "A PLACE THAT FLOODS IS TOLD 45 SECONDS BEFORE", "TAP THE SMALL MAP TO SEE WHERE IT IS DRY",
            "DEEP WATER COSTS HEALTH, SHALLOW WATER ONLY TIME", "EACH KEEP HOLDS A CRATE WITH A BETTER GUN",
        };
        const double RATE = 9.0;                                 // how fast the shown part follows the real one (1/s)
        const float EDGE = 48f, FOOT = 54f;

        static int turn;
        readonly UIDocument document;
        readonly Canvas2D water;
        readonly Label percent;
        double done, shown;

        public VisualElement Root { get; }
        /// <summary>How much the page says is done (0..1): it never goes back.</summary>
        public double Shown => shown;

        BayLoadPage(UIDocument document)
        {
            this.document = document;
            document.sortingOrder = LAYER;
            Root = UiKit.FullRect(new UiColorRect { name = NAME, Color = UiKit.PAGE_BOTTOM });
            document.rootVisualElement.Add(Root);
            var map = new VisualElement { name = "BayLoadingMap", pickingMode = PickingMode.Ignore };
            Vector2 page = UiRoot.CanvasSize(new Vector2(Screen.width, Screen.height));
            float side = page.y * 0.72f;
            UiKit.Anchor(map, 1f, 0f, 1f, 0f, -EDGE - side, 40f, -EDGE, 40f + side);
            map.style.backgroundImage = new StyleBackground(Resources.Load<Texture2D>("Art/map/bay/bay_map"));
            Border(map, UiColor.WithAlpha(UiKit.TEXT, 0.5f));
            Root.Add(map);
            var words = new UiBox(true) { name = "BayLoadingWords", pickingMode = PickingMode.Ignore, Separation = 8 };
            words.style.position = Position.Absolute;
            words.style.left = EDGE;
            words.style.top = 40f;
            Root.Add(words);
            Label title = UiKit.Label("MONSOON BAY", 52, UiKit.TEXT, "heavy");
            title.name = "BayLoadingTitle";
            words.AddChild(title);
            foreach (string line in LINES)
                words.AddChild(UiKit.Label(line, 21, UiKit.TEXT_DIM, "semi"));
            water = new Canvas2D { name = "BayLoadingWater", pickingMode = PickingMode.Ignore };
            UiKit.Anchor(water, 0f, (float)(1.0 - Loading.WATER_H), 1f, 1f, 0f, 0f, 0f, 0f);
            water.Draw += ci => Loading.DrawWater(ci, ci.Size, shown);
            Root.Add(water);
            percent = Low(Loading.PctText(0.0), 38, "heavy", EDGE, float.NaN);
            percent.name = "BayLoadingPercent";
            Low(Loading.LOADING_TEXT, 17, "bold", EDGE + 100f, float.NaN);
            Low(TIPS[turn++ % TIPS.Length], 17, "bold", float.NaN, EDGE).name = "BayLoadingTip";
        }

        // a line over the water, from the left or from the right
        Label Low(string text, int size, string kind, float left, float right)
        {
            Label l = UiKit.Label(text, size, UiKit.TEXT, kind);
            l.style.position = Position.Absolute;
            l.style.height = FOOT;
            l.style.bottom = 4f;
            l.style.unityTextAlign = TextAnchor.MiddleLeft;
            if (!float.IsNaN(left))
                l.style.left = left;
            if (!float.IsNaN(right))
                l.style.right = right;
            Root.Add(l);
            return l;
        }

        static void Border(VisualElement e, Color c)
        {
            e.style.borderLeftWidth = e.style.borderRightWidth = e.style.borderTopWidth = e.style.borderBottomWidth = 2f;
            e.style.borderLeftColor = e.style.borderRightColor = e.style.borderTopColor = e.style.borderBottomColor = c;
        }

        /// <summary>The page over everything of the scene `owner` belongs to; null where nothing is drawn (a run without the app's
        /// fonts).</summary>
        public static BayLoadPage Open(Component owner) =>
            Services.TryGet(out IUiFonts _) ? new BayLoadPage(UiRoot.Create(owner, null, NAME)) : null;

        /// <summary>So much is done (0..1).</summary>
        public void Say(double part) => done = System.Math.Max(done, System.Math.Min(part, 1.0));

        /// <summary>One picture on: the water rises toward what is done.</summary>
        public void Process(double delta)
        {
            double to = Loading.StepProgress(shown, done, delta, RATE);
            if (to <= shown)
                return;
            shown = to;
            string p = Loading.PctText(shown);
            if (!string.Equals(percent.text, p, System.StringComparison.Ordinal))
                percent.text = p;
            water.QueueRedraw();
        }

        public void Close()
        {
            if (document != null)
                Object.Destroy(document.gameObject);
        }
    }
}
