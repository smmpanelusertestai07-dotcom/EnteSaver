// WHERE DO YOU LAND? The map of MONSOON BAY before the boats start: a disc at every landing, a tap takes the nearest one, GO (or
// the end of the seconds) sends the boats off. The guns under a place's name say how good the guns are that lie there. Nothing on it
// says where the others land.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.Bay;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed class BayLandPage
    {
        static readonly Color Ink = new Color32(0x0E, 0x23, 0x29, 255), Cream = new Color32(0xF3, 0xEB, 0xD8, 255), Teal = new Color32(0x0F, 0xA6, 0x9B, 255);
        static readonly Color Marigold = new Color32(0xF0, 0xA2, 0x1C, 255), Quiet = new Color32(0xF3, 0xEB, 0xD8, 190), Line = new Color32(0xF3, 0xEB, 0xD8, 40);
        const float DISC = 22f / 720f, TOUCH = 40f / 720f;      // half of a disc and of its touch, of the page's height

        readonly HUD hud;
        readonly BayMatch match;
        readonly Canvas2D page;
        readonly UiButton go;
        int shown = -1;

        public bool Open => page.style.display == DisplayStyle.Flex;

        BayLandPage(HUD hud, BayMatch match)
        {
            this.hud = hud;
            this.match = match;
            VisualElement root = hud.Minimap.Element.parent;
            page = new Canvas2D { name = "BayLand", pickingMode = PickingMode.Position };
            page.style.position = Position.Absolute;
            page.style.left = page.style.top = page.style.right = page.style.bottom = 0f;
            page.Draw += Draw;
            page.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target == page)
                    Tap(e.localPosition);
            });
            root.Add(page);
            go = UiKit.Button("GO", 34, "primary");
            go.name = "BayGo";
            go.style.position = Position.Absolute;
            UiKit.OnTap(go, match.Chosen);
            page.Add(go);
            page.style.display = match.Choosing ? DisplayStyle.Flex : DisplayStyle.None;
            if (!match.Choosing)
                return;
            hud.ReleaseAll();
            hud.SetProcessInput(false);
            page.BringToFront();
            page.RegisterCallback<GeometryChangedEvent>(_ => Lay());
            page.schedule.Execute(Look).Every(50).Until(() => !Open);
        }

        /// <summary>The page over a match that waits for the choice (BayMatch.Choose), else a page that stays away.</summary>
        public static BayLandPage Attach(HUD hud, BayMatch match) => hud == null || hud.Minimap == null ? null : new BayLandPage(hud, match);

        void Look()
        {
            if (!match.Choosing)
            {
                page.style.display = DisplayStyle.None;
                hud.ReleaseAll();
                hud.Minimap.Element.schedule.Execute(() => hud.SetProcessInput(match.Ended == BayEnd.None)).StartingIn(60);   // (the tap on GO is not the HUD's)
                return;
            }
            hud.SetProcessInput(false);                         // (the menu that lay over it gave the HUD its fingers back)
            if (shown == Seconds)
                return;
            shown = Seconds;
            page.QueueRedraw();
        }

        int Seconds => Mathf.Clamp(Mathf.CeilToInt((float)match.ChoiceLeft), 0, 99);

        /// <summary>The map's square on a page of this size: at the left, clear of the camera's hole, and no larger than leaves the words
        /// and GO their room beside it.</summary>
        public static Rect MapRect(Vector2 page)
        {
            float left = (float)HudLayout.Inset.x + page.y * EDGE;
            float side = Mathf.Min(page.y * 0.94f, page.x - (float)HudLayout.Inset.y - left - page.y * (2f * GAP + LEAST));
            return new Rect(left, (page.y - side) * 0.5f, side, side);
        }

        // shares of the page's height: the room left of the map, on each side of what stands beside it, and the least that is wide
        const float EDGE = 0.045f, GAP = 0.03f, LEAST = 0.26f;

        /// <summary>Where a landing's disc stands.</summary>
        public static Vector2 Spot(BaySpot l, Rect map) => map.center + new Vector2(l.X, l.Z) * (map.width / (2f * BayMap.HALF));

        /// <summary>The landing a touch means: the nearest one within its touch, or -1.</summary>
        public static int Touched(Vector2 at, BaySpot[] landings, Vector2 page)
        {
            Rect map = MapRect(page);
            float near = TOUCH * page.y;
            int best = -1;
            for (int i = 0; i < landings.Length; i++)
            {
                float d = Vector2.Distance(at, Spot(landings[i], map));
                if (d > near)
                    continue;
                near = d;
                best = i;
            }
            return best;
        }

        /// <summary>A tap on the page.</summary>
        public void Tap(Vector2 at)
        {
            int landing = Touched(at, match.World.Map.Landings, page.layout.size);
            if (landing < 0 || landing == match.Landing)
                return;
            match.LandAt(landing);
            HUD.Play("ui_click", -6.0);
            page.QueueRedraw();
        }

        // the room at the right of the map
        static Rect Side(Vector2 s)
        {
            float x = MapRect(s).xMax + s.y * GAP;
            return new Rect(x, 0f, s.x - (float)HudLayout.Inset.y - s.y * GAP - x, s.y);
        }

        /// <summary>Where GO lies on a page of this size.</summary>
        public static Rect GoRect(Vector2 page)
        {
            Rect side = Side(page);
            float w = Mathf.Min(side.width, page.y * 0.42f), h = page.y * 0.133f;
            return new Rect(side.center.x - w * 0.5f, page.y * 0.94f - h, w, h);
        }

        void Lay()
        {
            Vector2 s = page.layout.size;
            if (s.x < 10f || float.IsNaN(s.x))
                return;
            Rect r = GoRect(s);
            go.style.left = r.x;
            go.style.top = r.y;
            go.style.width = r.width;
            go.style.height = r.height;
            go.style.fontSize = r.height * 0.46f;
        }

        void Draw(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            Rect map = MapRect(s), side = Side(s);
            float h = s.y, k = map.width / (2f * BayMap.HALF);
            ci.DrawRect(new Rect(Vector2.zero, s), Ink);
            Texture picture = match.World.MapPicture;
            ci.DrawTextureRectRegion(picture, map, new Rect(0f, 0f, picture.width, picture.height), Color.white);
            BayMapPage.Names(ci, match, map.center, k);
            Texture gun = HudDraw.Tex(Weapons.DEFS["ar"].Icon);
            for (int f = 0; f < BayPlaces.FIELDS; f++)
            {
                BayPlace p = BayPlaces.Of(match.World.Map, f);
                Guns(ci, gun, map.center + new Vector2(p.X, p.Z) * k + new Vector2(0f, h * 0.034f), BayLoot.Riches(f), h * 0.043f, Cream);
            }
            BaySpot[] landings = match.World.Map.Landings;
            for (int i = 0; i < landings.Length; i++)
                if (i != match.Landing)
                    Disc(ci, Spot(landings[i], map), DISC * h, Cream, Teal);
            Disc(ci, Spot(landings[match.Landing], map), DISC * h * 1.32f, Marigold, Ink);

            int by = match.PlaceBy(match.Landing), title = (int)(h * 0.061f);
            float wide = (float)HudDraw.TextWidth(ci, "WHERE DO YOU LAND?", title, "heavy");
            if (wide > side.width)
                title = (int)(title * side.width / wide);
            float x = side.center.x;
            HudDraw.Text(ci, "WHERE DO YOU LAND?", new Vector2(x, h * 0.095f), title, Cream, 1, 0, "heavy");
            HudDraw.Text(ci, "TAP A LANDING ON THE MAP", new Vector2(x, h * 0.16f), (int)(h * 0.03f), Quiet, 1, 0, "semi");
            ci.DrawRect(new Rect(x - side.width * 0.42f, h * 0.215f, side.width * 0.84f, h * 0.003f), Line);
            HudDraw.Text(ci, "NEAR", new Vector2(x, h * 0.29f), (int)(h * 0.032f), Quiet, 1, 0, "semi");
            HudDraw.Text(ci, BayPlaces.Of(match.World.Map, by).Name, new Vector2(x, h * 0.355f), (int)(h * 0.056f), Marigold, 1, 0, "heavy");
            Guns(ci, gun, new Vector2(x, h * 0.435f), BayLoot.Riches(by), h * 0.075f, Cream);
            HudDraw.Text(ci, WORDS[BayLoot.Riches(by) - 1], new Vector2(x, h * 0.505f), (int)(h * 0.032f), Quiet, 1, 0, "semi");
            HudDraw.Text(ci, "THE BOATS LEAVE IN", new Vector2(x, h * 0.625f), (int)(h * 0.03f), Quiet, 1, 0, "semi");
            HudDraw.Text(ci, HUD.Num(Seconds), new Vector2(x, h * 0.705f), (int)(h * 0.1f), Cream, 1, 0, "heavy");
        }

        static readonly string[] WORDS = { "PLAIN GUNS", "GOOD GUNS", "THE BEST GUNS" };

        // so many small guns side by side, as wide as `w` each
        static void Guns(ICanvas2D ci, Texture gun, Vector2 at, int n, float w, Color color)
        {
            float step = w * 1.12f;
            for (int i = 0; i < n; i++)
                HudDraw.Icon(ci, gun, at + new Vector2((i - (n - 1) * 0.5f) * step, 0f), new Vector2(w, w * 0.45f), color);
        }

        static void Disc(ICanvas2D ci, Vector2 at, float r, Color color, Color middle)
        {
            ci.DrawCircle(at, r * 1.14f, Ink);
            ci.DrawCircle(at, r, color);
            ci.DrawCircle(at, r * 0.42f, middle);
        }
    }
}
