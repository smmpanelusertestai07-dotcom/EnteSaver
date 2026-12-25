// The loot of MONSOON BAY on the screen: at the right the guns within reach (three at most, one tap takes one), over the
// health what was taken last, and the vest and the helmet he wears.
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;

namespace WolfArena.UI.Hud
{
    public sealed partial class BayHud
    {
        const int ROWS = 3;
        Canvas2D guns, took, gear;
        readonly VisualElement[] rows = new VisualElement[ROWS];
        readonly string[] shownGun = new string[ROWS];
        readonly int[] shownRounds = new int[ROWS];
        int shownGuns, shownVest = -1, shownHelmet = -1;
        string shownTook = "";

        partial void LookMore()
        {
            if (!match.Many)
                return;
            if (guns == null)
            {
                guns = Layer("BayGuns", DrawGuns);
                took = Layer("BayTook", DrawTook);
                gear = Layer("BayGear", DrawGear);
                for (int i = 0; i < ROWS; i++)
                {
                    int row = i;
                    var r = rows[i] = new VisualElement { name = "BayGun" + i, pickingMode = PickingMode.Position };
                    r.style.position = Position.Absolute;
                    r.RegisterCallback<PointerDownEvent>(e =>
                    {
                        match.TakeListed(row);
                        e.StopPropagation();
                    });
                    guns.Add(r);
                }
                Show(guns, false);
                Show(took, false);
            }
            int n = match.InBoats || match.Over ? 0 : match.ListCount;
            bool news = n != shownGuns;
            for (int i = 0; i < n; i++)
            {
                BayItem t = match.Listed(i);
                news |= shownGun[i] != t.Gun || shownRounds[i] != t.Ammo + t.Reserve;
                shownGun[i] = t.Gun;
                shownRounds[i] = t.Ammo + t.Reserve;
            }
            if (news)
            {
                shownGuns = n;
                Show(guns, n > 0);
                guns.QueueRedraw();
                Vector2 vs = root.layout.size;                   // (the list's own layer has no size yet when it comes)
                for (int i = 0; i < ROWS; i++)
                {
                    Show(rows[i], i < n);
                    Rect r = RowRect(vs, i);
                    rows[i].style.left = r.x;
                    rows[i].style.top = r.y;
                    rows[i].style.width = r.width;
                    rows[i].style.height = r.height;
                }
            }
            string now = match.Clock - match.TookAt < 1.4 ? match.Took : "";
            if (now != shownTook)
            {
                shownTook = now;
                Show(took, now.Length > 0);
                took.QueueRedraw();
            }
            BayMan me = match.Me;
            if (me.Vest != shownVest || me.Helmet != shownHelmet)
            {
                shownVest = me.Vest;
                shownHelmet = me.Helmet;
                gear.QueueRedraw();
            }
        }

        static Rect RowRect(Vector2 vs, int i)
        {
            float u = Unit(vs), h = 0.064f * u, w = 0.33f * u, gap = 0.007f * u;
            return new Rect(vs.x * 0.935f - w, vs.y * 0.225f + i * (h + gap), w, h);
        }

        void DrawGuns(ICanvas2D ci)
        {
            Vector2 vs = ci.Size;
            for (int i = 0; i < shownGuns; i++)
            {
                Rect r = RowRect(vs, i);
                int worth = BayLoot.GunWorth(shownGun[i]);
                Color edge = worth >= 3 ? Marigold : worth == 2 ? Teal : Cream;
                WeaponDef d = Weapons.DEFS[shownGun[i]];
                ci.DrawRect(r, Ink);
                ci.DrawRect(new Rect(r.x, r.y, r.height * 0.09f, r.height), edge);
                HudDraw.Icon(ci, HudDraw.Tex(d.Icon, "weapon_ar"), new Vector2(r.x + r.height * 0.98f, r.center.y), new Vector2(r.height * 1.6f, r.height * 0.7f), edge);
                int size = (int)(r.height * 0.42f);
                HudDraw.Text(ci, d.Name, new Vector2(r.x + r.height * 1.95f, r.center.y), size, Cream, 0, 0, "heavy");
                HudDraw.Text(ci, HUD.Num(shownRounds[i]), new Vector2(r.xMax - r.height * 0.22f, r.center.y), size, Quiet, 2, 0, "bold");
            }
        }

        /// Over the lines of the kills (HUD.FEED_Y, FEED_Y_SOLO), under the crosshair.
        public const float TOOK_Y = 0.69f;

        void DrawTook(ICanvas2D ci)
        {
            if (shownTook.Length == 0)
                return;
            Vector2 vs = ci.Size;
            int size = (int)(0.032f * Unit(vs));
            float w = (float)HudDraw.TextWidth(ci, shownTook, size, "heavy") + size * 1.4f, h = size * 1.7f;
            var at = new Vector2(vs.x * 0.5f, vs.y * TOOK_Y);
            ci.DrawRect(new Rect(at.x - w * 0.5f, at.y - h * 0.5f, w, h), Ink);
            HudDraw.Text(ci, shownTook, at, size, Teal, 1, 0, "heavy");
        }

        void DrawGear(ICanvas2D ci)
        {
            Vector2 vs = ci.Size;
            float s = 0.042f * Unit(vs);
            Vector2 at = new Vector2(vs.x * 0.345f, vs.y * 0.945f);
            Piece(ci, "v_helmet", shownHelmet, at, s);
            Piece(ci, "v_vest", shownVest, at + new Vector2(s * 1.35f, 0f), s);
        }

        static void Piece(ICanvas2D ci, string icon, int level, Vector2 at, float s)
        {
            Color c = level >= 2 ? Marigold : level == 1 ? Teal : new Color(1f, 1f, 1f, 0.22f);
            HudDraw.Icon(ci, HudDraw.Tex(icon), at, new Vector2(s, s), c);
            if (level > 0)
                HudDraw.Text(ci, HUD.Num(level), at + new Vector2(s * 0.42f, s * 0.36f), (int)(s * 0.5f), Cream, 1, 3, "heavy");
        }
    }
}
