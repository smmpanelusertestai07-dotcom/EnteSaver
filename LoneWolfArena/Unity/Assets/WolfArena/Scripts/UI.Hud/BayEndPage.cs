// The end of a match on MONSOON BAY on the screen: out, the place and who did it, with WATCH; the last man standing, LAST ONE
// DRY over the camera's turn round him; then for both the match in four numbers, what it gave (XP, the level's bar, how far today's
// task came), PLAY AGAIN and LOBBY. And the question the pause button asks before it leaves a running match.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Bay;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game.Bay;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed class BayEndPage
    {
        /// <summary>s from the end to the page: a man falls first, the winner has his moment.</summary>
        public const float OUT_AFTER_S = 1.7f, WON_AFTER_S = 5.2f;
        /// <summary>The level's bar begins so long after the page and fills in so long (s).</summary>
        public const float FILL_AFTER_S = 0.35f, FILL_S = 0.8f;
        static readonly Color Ink = new Color32(0x0E, 0x23, 0x29, 236), Soft = new Color32(0x0E, 0x23, 0x29, 0), Cream = new Color32(0xF3, 0xEB, 0xD8, 255), Teal = new Color32(0x4F, 0xD8, 0xCC, 255);
        static readonly Color Marigold = new Color32(0xF0, 0xA2, 0x1C, 255), Quiet = new Color32(0xF3, 0xEB, 0xD8, 176), Line = new Color32(0xF3, 0xEB, 0xD8, 40);
        static readonly string[] Heads = { "KILLS", "DAMAGE", "BEST HIT", "TIME" };

        readonly HUD hud;
        readonly BayMatch match;
        readonly Canvas2D page, won, ask;
        readonly VisualElement bar;
        readonly UiButton watch, again, lobby, next, away, stay, leave;
        readonly string[] numbers = new string[4];
        readonly Vector2[] beam = new Vector2[3], plate = new Vector2[4];
        readonly Color[] shade = { Ink, Soft, Soft, Ink };
        bool watching, counted, over;
        string gain = "", task = "", far = "";
        float gainAt, levelFrom, levelTo;
        int levelWas;
        bool taskDone, levelTold;

        /// <summary>The page with the place and the numbers is on.</summary>
        public bool Open => page.style.display == DisplayStyle.Flex;
        public bool Asking => ask.style.display == DisplayStyle.Flex;
        public bool Watching => watching;

        BayEndPage(HUD hud, BayMatch match)
        {
            this.hud = hud;
            this.match = match;
            VisualElement root = hud.Minimap.Element.parent;
            won = Layer(root, "BayWon", DrawWon, PickingMode.Ignore);
            page = Layer(root, "BayEnd", DrawPage, PickingMode.Position);
            bar = new VisualElement { name = "BayWatch", pickingMode = PickingMode.Ignore };
            bar.style.position = Position.Absolute;
            bar.style.left = bar.style.right = bar.style.top = bar.style.bottom = 0f;
            root.Add(bar);
            ask = Layer(root, "BayAsk", DrawAsk, PickingMode.Position);
            watch = Put(page, "WATCH", "primary", Watch);
            again = Put(page, "PLAY AGAIN", "dark", match.Again);
            lobby = Put(page, "LOBBY", "dark", match.ToLobby);
            next = Put(bar, "NEXT", "dark", () => match.WatchNext(true));
            away = Put(bar, "RESULT", "dark", () => Page(true));
            stay = Put(ask, "STAY", "primary", () => Ask(false));
            leave = Put(ask, "LEAVE", "danger", match.ToLobby);
            Show(page, false);
            Show(won, false);
            Show(bar, false);
            Show(ask, false);
            root.RegisterCallback<GeometryChangedEvent>(_ => Lay());
            root.schedule.Execute(Look).Every(33);
        }

        public static BayEndPage Attach(HUD hud, BayMatch match) => hud == null || hud.Minimap == null ? null : new BayEndPage(hud, match);

        static Canvas2D Layer(VisualElement root, string name, Action<ICanvas2D> draw, PickingMode picks)
        {
            var c = new Canvas2D { name = name, pickingMode = picks };
            c.style.position = Position.Absolute;
            c.style.left = c.style.top = c.style.right = c.style.bottom = 0f;
            c.Draw += draw;
            root.Add(c);
            return c;
        }

        static UiButton Put(VisualElement on, string text, string style, Action tapped)
        {
            UiButton b = UiKit.Button(text, 26, style);
            b.name = "Bay" + text.Replace(" ", "");
            b.style.position = Position.Absolute;
            UiKit.OnTap(b, tapped);
            on.Add(b);
            return b;
        }

        static void Show(VisualElement e, bool on) => e.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;

        static bool On(VisualElement e) => e.style.display == DisplayStyle.Flex;

        void Look()
        {
            if (match == null || match.You == null || match.Ended == BayEnd.None)
                return;
            float since = Time.unscaledTime - match.EndedAt;
            if (match.Ended == BayEnd.Won && !On(won) && since < WON_AFTER_S + 60f)
            {
                if (Asking)
                    Ask(false);
                hud.ReleaseAll();
                hud.SetProcessInput(false);
                Rest(true);
                Show(won, true);
            }
            if (On(won) && (since < WON_AFTER_S + 1.5f))
                won.QueueRedraw();
            if (!counted && since > (match.Ended == BayEnd.Won ? WON_AFTER_S : OUT_AFTER_S))
                Page(true);
            if (Open && gain != "" && Time.unscaledTime < gainAt + FILL_S + 0.1f)
            {
                page.QueueRedraw();
                if (!levelTold && BarAt(levelWas, levelFrom, levelTo, Time.unscaledTime - gainAt).Level > levelWas)
                {
                    levelTold = true;
                    UiKit.Play(ResultsScreen.LEVEL_SOUND, -6.0);
                }
            }
            if (over || match.Ended == BayEnd.Won || match.OverAt <= 0f || Time.unscaledTime - match.OverAt < 3.6f)
                return;
            over = true;                                        // (nobody left to watch)
            Page(true);
        }

        /// <summary>The page on (true), or away so that one sees whom one watches.</summary>
        public void Page(bool on)
        {
            if (!counted)
            {
                counted = true;
                numbers[0] = HUD.Num(match.YourKills);
                numbers[1] = HUD.Num(match.YourDamage);
                numbers[2] = HUD.Num(match.BestHit);
                numbers[3] = match.YourTime / 60 + ":" + (match.YourTime % 60).ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                ReadGains();
            }
            watching = !on;
            page.BringToFront();
            bar.BringToFront();
            ask.BringToFront();
            if (Asking)
                Ask(false);
            Show(page, on);
            Show(bar, !on);
            Rest(on);
            hud.ReleaseAll();
            hud.SetProcessInput(false);
            Lay();
            page.QueueRedraw();
        }

        // what the match gave, as the profile has it by now: the words once, for they are drawn in every step of the bar
        void ReadGains()
        {
            GDict r = match.Result;
            if (r == null || !Services.TryGet<GameState>(out var game))
                return;
            const int PER = GameState.XP_PER_LEVEL;
            long xp = Of(r, "xp") + Of(r, "day_xp") + Of(r, "week_xp"), before = Math.Max(Of(game.Profile, "xp") - xp, 0L);
            gain = "+" + HUD.Num((int)xp) + " XP";
            gainAt = Time.unscaledTime + FILL_AFTER_S;
            levelWas = (int)(1 + before / PER);
            levelFrom = (float)(before % PER) / PER;
            levelTo = levelFrom + (float)xp / PER;
            if (!(r.Get("today") is GDict t) || Of(t, "before") >= Of(t, "goal"))
                return;                                          // (done in an earlier match: no news)
            task = GV.Str(t.Get("words", ""));
            taskDone = Of(t, "have") >= Of(t, "goal");
            far = taskDone ? "DONE" : HUD.Num((int)Of(t, "have")) + " / " + HUD.Num((int)Of(t, "goal"));
        }

        static long Of(GDict d, string key) => GV.Int(d.Get(key, 0L));

        /// <summary>The level the bar stands in and how full it is, `t` s after its start.</summary>
        public static (int Level, float Part) BarAt(int level, float from, float to, float t)
        {
            float k = Mathf.Clamp01(t / FILL_S), v = Mathf.Lerp(from, to, k * k * (3f - 2f * k));
            return (level + (int)v, v - (int)v);
        }

        // he is out: the fight's buttons and signs go; what tells of the one he watches (his health, his name, the small map) stays while
        // no page lies over it
        void Rest(bool all)
        {
            VisualElement root = page.parent;
            for (int i = 0; i < root.childCount; i++)
            {
                VisualElement e = root[i];
                if (e == page || e == won || e == bar || e == ask || e.name == "BayMapPage")
                    continue;
                bool tells = e == hud.Minimap.Element || e.name == "Hud Info" || e.name == "Hud Over" || e.name == "BayTop";
                e.style.visibility = tells && !all ? Visibility.Visible : Visibility.Hidden;
            }
        }

        /// <summary>WATCH: the page goes, the camera stands behind the one who beat the player.</summary>
        public void Watch()
        {
            if (match.Seen == null || !match.Seen.Alive)
                match.WatchNext(false);
            Page(false);
        }

        /// <summary>The question before a running match is left.</summary>
        public void Ask(bool on)
        {
            Show(ask, on);
            BayMatch.Hold(on);
            hud.ReleaseAll();
            if (on)
            {
                ask.BringToFront();
                hud.SetProcessInput(false);
                Lay();
                ask.QueueRedraw();
            }
            else if (match.Ended == BayEnd.None)
                ask.schedule.Execute(() => hud.SetProcessInput(true)).StartingIn(60);
        }

        void Lay()
        {
            Vector2 vs = hud.Minimap.Element.parent.layout.size;
            if (vs.x < 10f || float.IsNaN(vs.x))
                return;
            float u = BayHud.Unit(vs), h = 0.105f * u, w = 0.30f * u, gap = 0.022f * u, x = Left(vs), y = vs.y - h - 0.075f * vs.y;
            bool can = match.Ended == BayEnd.Out && match.Town.Winner == null;
            Show(watch, can);
            if (can)
            {
                At(watch, x, y, w, h, u);
                x += w + gap;
            }
            At(again, x, y, w, h, u);
            At(lobby, x + w + gap, y, w * 0.72f, h, u);
            float b = vs.x - Left(vs) - w * 0.75f;              // (at the right, over the line of the watched man)
            At(away, b, vs.y * 0.68f, w * 0.75f, h, u);
            At(next, b - w * 0.75f - gap, vs.y * 0.68f, w * 0.75f, h, u);
            Vector2 c = vs * 0.5f;
            At(stay, c.x - w - gap * 0.5f, c.y + 0.045f * u, w, h, u);
            At(leave, c.x + gap * 0.5f, c.y + 0.045f * u, w, h, u);
        }

        static void At(UiButton b, float x, float y, float w, float h, float u)
        {
            b.style.left = x;
            b.style.top = y;
            b.style.width = w;
            b.style.height = h;
            b.style.fontSize = 0.036f * u;
        }

        static float Left(Vector2 vs) => vs.x * 0.065f;

        void DrawPage(ICanvas2D ci)
        {
            Vector2 vs = ci.Size;
            float u = BayHud.Unit(vs), x = Left(vs), wide = vs.x * 0.62f;
            plate[0] = Vector2.zero;
            plate[1] = new Vector2(wide, 0f);
            plate[2] = new Vector2(wide, vs.y);
            plate[3] = new Vector2(0f, vs.y);
            ci.DrawRect(new Rect(0f, 0f, wide * 0.55f, vs.y), Ink);
            plate[0].x = plate[3].x = wide * 0.55f;
            ci.DrawPolygon(plate, shade);
            BayMan me = match.Me;
            bool first = match.Ended == BayEnd.Won;
            float y = vs.y * 0.13f;
            HudDraw.Text(ci, first ? "LAST ONE DRY" : match.Town.Winner != null ? match.Town.Winner.Name + " WON" : "YOU ARE OUT", new Vector2(x, y), (int)(0.05f * u), first ? Marigold : Quiet, 0, 0, "heavy");
            y += 0.15f * u;
            string place = "#" + HUD.Num(me.Place);
            int huge = (int)(0.2f * u);
            HudDraw.Text(ci, place, new Vector2(x, y), huge, Cream, 0, 0, "heavy");
            HudDraw.Text(ci, "OF " + HUD.Num(BayTown.MEN), new Vector2(x + (float)HudDraw.TextWidth(ci, place, huge, "heavy") + 0.025f * u, y + 0.055f * u), (int)(0.055f * u), Quiet, 0, 0, "heavy");
            y += 0.145f * u;
            WhoLine(ci, me, first, new Vector2(x, y), u);
            y += 0.085f * u;
            float cell = 0.235f * u;
            ci.DrawRect(new Rect(x, y, cell * 4f, 2f), Line);
            for (int i = 0; i < 4; i++)
            {
                var at = new Vector2(x + i * cell, y + 0.045f * u);
                HudDraw.Text(ci, Heads[i], at, (int)(0.026f * u), Quiet, 0, 0, "bold");
                HudDraw.Text(ci, numbers[i], at + new Vector2(0f, 0.06f * u), (int)(0.062f * u), i == 0 && me.Kills > 0 ? Teal : Cream, 0, 0, "heavy");
            }
            ci.DrawRect(new Rect(x, y + 0.155f * u, cell * 4f, 2f), Line);
            if (gain != "")
                DrawGains(ci, x, y + 0.2f * u, cell * 4f, u);
        }

        // "+186 XP", the level and its bar; under it today's task
        void DrawGains(ICanvas2D ci, float x, float y, float wide, float u)
        {
            int size = (int)(0.027f * u);
            (int level, float part) = BarAt(levelWas, levelFrom, levelTo, Time.unscaledTime - gainAt);
            float at = x + (float)HudDraw.Text(ci, gain, new Vector2(x, y), (int)(0.045f * u), Marigold, 0, 0, "heavy") + 0.03f * u;
            at += (float)HudDraw.Text(ci, "LV ", new Vector2(at, y), size, Quiet, 0, 0, "bold");
            HudDraw.Text(ci, HUD.Num(level), new Vector2(at, y), size, Cream, 0, 0, "heavy");
            at += 0.06f * u;
            var bar = new Rect(at, y - 0.0055f * u, Mathf.Min(0.39f * u, x + wide - at), 0.011f * u);
            ci.DrawRect(bar, Line);
            bar.width *= part;
            ci.DrawRect(bar, Teal);
            if (level > levelWas)
                HudDraw.Text(ci, "NEW LEVEL", new Vector2(x + wide, y), size, Marigold, 2, 0, "heavy");
            if (task == "")
                return;
            y += 0.055f * u;
            float w = (float)HudDraw.Text(ci, "TODAY", new Vector2(x, y), size, Marigold, 0, 0, "bold") + 0.022f * u;
            w += (float)HudDraw.Text(ci, task, new Vector2(x + w, y), size, Cream, 0, 0, "bold") + 0.022f * u;
            HudDraw.Text(ci, far, new Vector2(x + w, y), size, taskDone ? Teal : Quiet, 0, 0, "heavy");
        }

        void WhoLine(ICanvas2D ci, BayMan me, bool first, Vector2 at, float u)
        {
            int size = (int)(0.036f * u);
            if (first)
            {
                HudDraw.Text(ci, "TWENTY LANDED. YOU STAND.", at, size, Cream, 0, 0, "bold");
                return;
            }
            if (me.OutBy == null)
            {
                HudDraw.Text(ci, me.OutCause == "self" ? "YOUR OWN GRENADE" : me.OutCause == "zone" ? "THE WATER TOOK YOU" : "A LONG FALL", at, size, Cream, 0, 0, "bold");
                return;
            }
            float w = (float)HudDraw.Text(ci, "PUT OUT BY", at, size, Quiet, 0, 0, "bold") + size * 0.4f;
            HudDraw.Text(ci, me.OutBy.Name, at + new Vector2(w, 0f), size, Cream, 0, 0, "heavy");
            w += (float)HudDraw.TextWidth(ci, me.OutBy.Name, size, "heavy") + size * 0.5f;
            WeaponDef d = match.OutGun;
            if (d != null)
                HudDraw.Icon(ci, HudDraw.Tex(d.Icon, "weapon_ar"), at + new Vector2(w + size * 1.4f, 0f), new Vector2(size * 2.8f, size * 1.2f), Cream);
        }

        // the winner's moment: beams of light behind the words, a wave under them
        void DrawWon(ICanvas2D ci)
        {
            float t = Time.unscaledTime - match.EndedAt - 0.35f;
            if (t < 0f)
                return;
            Vector2 vs = ci.Size;
            float u = BayHud.Unit(vs), come = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.45f), 3f), go = Mathf.Clamp01((WON_AFTER_S - 0.35f - t) / 0.35f), there = come * go;
            if (there <= 0f)
                return;
            var c = new Vector2(vs.x * 0.5f, vs.y * 0.2f);
            Color light = Marigold;
            for (int i = 0; i < 12; i++)
            {
                float a = i * Mathf.PI / 6f + t * 0.12f, r = 1.15f * u * come;
                light.a = (i % 2 == 0 ? 0.13f : 0.07f) * there;
                beam[0] = c;
                beam[1] = c + new Vector2(Mathf.Cos(a - 0.09f), Mathf.Sin(a - 0.09f)) * r;
                beam[2] = c + new Vector2(Mathf.Cos(a + 0.09f), Mathf.Sin(a + 0.09f)) * r;
                ci.DrawColoredPolygon(beam, light);
            }
            Color cream = Cream, gold = Marigold, ink = new Color32(0x0E, 0x23, 0x29, 255);
            cream.a = gold.a = there;
            int size = (int)((0.15f + 0.05f * (1f - come)) * u);
            HudDraw.Text(ci, "LAST ONE DRY", c, size, cream, 1, 10, "heavy");
            float w = (float)HudDraw.TextWidth(ci, "LAST ONE DRY", size, "heavy") * 0.5f, y = c.y + size * 0.62f, step = w / 14f;
            for (int i = 0; i < 28; i++)
            {
                float x0 = c.x - w + i * step, x1 = x0 + step;
                if ((x0 - c.x + w) / (2f * w) > t * 1.6f)
                    break;
                ci.DrawLine(new Vector2(x0, y + Mathf.Sin(i * 0.9f + t * 4f) * 0.007f * u), new Vector2(x1, y + Mathf.Sin((i + 1) * 0.9f + t * 4f) * 0.007f * u), gold, 0.009f * u, true);
            }
            if (t > 0.7f)
                HudDraw.Text(ci, "TWENTY LANDED. YOU STAND.", new Vector2(c.x, y + 0.06f * u), (int)(0.04f * u), gold, 1, 6, "heavy");
        }

        void DrawAsk(ICanvas2D ci)
        {
            Vector2 vs = ci.Size;
            float u = BayHud.Unit(vs);
            ci.DrawRect(new Rect(Vector2.zero, vs), new Color(0f, 0f, 0f, 0.45f));
            Vector2 c = vs * 0.5f;
            var box = new Rect(c.x - 0.42f * u, c.y - 0.17f * u, 0.84f * u, 0.36f * u);
            ci.DrawRect(box, new Color32(0x0E, 0x23, 0x29, 250));
            ci.DrawRect(new Rect(box.x, box.y, box.width, 0.008f * u), Teal);
            HudDraw.Text(ci, "LEAVE THE MATCH?", new Vector2(c.x, c.y - 0.095f * u), (int)(0.055f * u), Cream, 1, 0, "heavy");
            HudDraw.Text(ci, "YOU ARE STILL IN IT. IF YOU LEAVE, IT IS OVER.", new Vector2(c.x, c.y - 0.025f * u), (int)(0.028f * u), Quiet, 1, 0, "bold");
        }
    }
}
