// HUD's drawing (hud.gd main: _draw, _draw_away, _draw_controls, zoom_label, _draw_button, fire_scale,
// _draw_cycle_arrows, _draw_joystick, _draw_weapon_panel, ammo_bar, _panel_bar, _fist_tile, _slot_cell,
// _draw_picking_slots, _infinity, _draw_editor) on the HUD's Canvas2D, with HudDraw's button language; the info widgets
// in HUD.Info.cs and HUD.Bands.cs. Per frame nothing is allocated (the numbers' texts are made once).
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Game.Online;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        const double PI = Math.PI;
        const double TAU = Math.PI * 2.0;

        readonly Vector2[] tri = new Vector2[3];
        readonly Vector2[] chevron = new Vector2[3];
        static readonly string[] Nums = new string[1000];
        static readonly string[] PickingDots = { "Picking.", "Picking..", "Picking..." };

        /// A piece of hud.gd's _draw that changes by itself, on a canvas of its own (AddParts): so a round fired paints the gun's
        /// panel anew and the stick the stick, and not the whole HUD.
        readonly struct Part
        {
            public readonly string Name;
            public readonly Action<ICanvas2D> Draw;

            public Part(string name, Action<ICanvas2D> draw)
            {
                Name = name;
                Draw = draw;
            }
        }

        Part[] parts;

        /// The pieces in the order they are drawn, the first one lowest. The gun's panel comes before the buttons: a button the
        /// player put over it stays in sight (and takes the taps there, see WidgetAt); the gear, the last of them, sits on the
        /// panel's corner.
        Part[] Parts
        {
            get
            {
                if (parts != null)
                    return parts;
                var list = new List<Part> { new Part("Aim", DrawAim), new Part("Gun", DrawGun), new Part("Stick", DrawStick) };
                foreach (string id in BUTTONS)
                    list.Add(new Part(id, ci => DrawControl(ci, id)));
                list.Add(new Part("Info", DrawInfo));
                list.Add(new Part("Over", DrawOver));
                return parts = list.ToArray();
            }
        }

        /// hud.gd _draw on `ci` (a test's RecordingCanvas, the HUD editor's canvas): the feedback and the crosshair under the
        /// controls, the HP block, the kill feed, the score bar, the zone, the prep, the break, the result, the banners, the
        /// cards, the centre text and the tips over them. In a match each piece of it is on a canvas of its own (Parts). (The
        /// minimap draws on its own element over the HUD, as Godot's child control.)
        public void DrawOn(ICanvas2D ci)
        {
            if (editorMode)
            {
                DrawEditor(ci, Vs, HudLayout.Unit(Vs));
                return;
            }
            Part[] all = Parts;
            for (int i = 0; i < all.Length; i++)
                all[i].Draw(ci);
        }

        /// Under the controls: the red edges, the scope, where hits and shots came from, who is away, the crosshair or the aim of
        /// the item in hand (a knocked player has neither: he fires and throws nothing), the hit's marks and numbers.
        void DrawAim(ICanvas2D ci)
        {
            if (player == null)
                return;
            double u = HudLayout.Unit(Vs);
            Vector2 v = size;
            Vector2 c = v * 0.5f;
            bool alive = player.Alive && !matchOver;
            bool scoped = alive && player.IsScoped();
            DrawVignette(ci, v);
            if (scoped)
                DrawScope(ci, c, v);
            else if (alive && Sighted)
                DrawSight(ci, c);
            DrawDamageDirs(ci, c, u);
            DrawAway(ci, v, u);
            if (alive)
            {
                bool knocked = HudTeam.Knocked(player.Fighter);
                if (!knocked && player.ReadyItem != "")
                    DrawItemAim(ci, c, u);
                else if (!knocked && !scoped && !player.IsFreeLooking())
                    DrawCrosshair(ci, c, u);
                else
                    ringR = 0.02 * u;
                DrawHitMarker(ci, c, u);
                DrawHeal(ci, c, u);
            }
            DrawKillX(ci, u);
            DrawDamageNumbers(ci, u);
        }

        /// Whether the gun's panel, the stick and the buttons are drawn. DUO / SQUAD: out of the round only the gear stays.
        bool FightControls() => player != null && ControlsShown() && (!HasTeam || player.Alive || matchOver);

        void DrawGun(ICanvas2D ci)
        {
            if (FightControls() && DownFade() > 0.0)
                DrawWeaponPanel(ci, Vs);
        }

        void DrawStick(ICanvas2D ci)
        {
            if (FightControls())
                DrawJoystick(ci, Vs);
        }

        void DrawControl(ICanvas2D ci, string id)
        {
            if (id == "sprint" && ItemInHand && FightControls())
                DrawItemButtons(ci, Vs);
            else if (id == "fire_r" && CallThere && FightControls())
                DrawCall(ci);
            else if (id == "settings" ? player != null && ControlsShown() : FightControls() && ButtonThere(id) && DownFade(id) > 0.0)
                DrawButton(ci, id, Vs);
        }

        /// The item in hand, on RUN's canvas: the button that throws it, with its picture, and the X that takes it back: an X in
        /// cream on a button's disc with a thin vermilion ring.
        void DrawItemButtons(ICanvas2D ci, GVec2 vs)
        {
            GDict run = W("sprint");
            double r = HudLayout.Radius(run, vs), o = Opacity(run), px = HudLayout.Unit(vs) / 960.0;
            string item = player.ReadyItem;
            Disc(ci, V(ItemCenter(ITEM_USE, vs)), r, Glyph(item), o, PressLevel(ITEM_USE), Refused(ITEM_USE), false, Works(ITEM_USE),
                GLYPH_SCALE.TryGetValue(item, out double gs) ? gs : 0.6, Vector2.zero, HudDraw.BTN_BG);
            Vector2 c = V(ItemCenter(ITEM_AWAY, vs));
            HudDraw.Disk(ci, c, r, A(HudDraw.BTN_BG, HudDraw.BTN_BG.a * o));
            HudDraw.Ring(ci, c, r - 1.5 * px, A(UiKit.DANGER, o), 3.0 * px);
            Color cream = A(UiKit.TEXT, o);
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 arm = P(r * 0.3, r * 0.3 * side);
                ci.DrawLine(c - arm, c + arm, cream, (float)(8.0 * px), true);
            }
        }

        /// Over the controls: the HP block, the kill feed, the score bar, the zone.
        void DrawInfo(ICanvas2D ci)
        {
            if (player == null)
                return;
            double u = HudLayout.Unit(Vs);
            Vector2 v = size;
            if (HpSubject(out IFighterView other))
                DrawHpBlock(ci, v, u, other);      // (out of the round: no HP 0/200; spectating: the watched fighter's)
            DrawBackUp(ci, v, u);
            DrawKillFeed(ci, v, u);
            DrawScoreBar(ci, v, u);
            if (HasTeam)
                DrawZoneStrip(ci, v);          // (DUO / SQUAD only: the 1 vs 1's minimap has no zone strip)
        }

        /// Over all of it, what comes and goes: the banners, the prep, the break, the result, the cards, the centre text, the tips.
        void DrawOver(ICanvas2D ci)
        {
            if (player == null)
                return;
            double u = HudLayout.Unit(Vs);
            Vector2 v = size;
            saidN = 0;
            saying = true;
            DrawZoneBanner(ci, v, u);
            DrawPlace(ci, v, u);
            DrawLastMan(ci, v, u);
            DrawPrep(ci, v, u);
            DrawBreak(ci, v, u);
            DrawMatchResult(ci, v, u);
            DrawRoundBanner(ci, v, u);
            DrawKillBanner(ci, v, u);
            DrawSpectating(ci, v, u);
            DrawEliminatedBy(ci, v, u);
            DrawCenterText(ci, v, u);
            DrawButtonWord(ci, u);
            DrawTips(ci, v, u);
            saying = false;
            if (SettingOn("show_fps", false))
                DrawFps(ci, v, u);
        }

        // ------------------------------------------------------------------ online: away players

        readonly List<string> awayLines = new List<string>(4);
        readonly Dictionary<string, string> awayTexts = new Dictionary<string, string>(StringComparer.Ordinal);
        int rejoinLeft;                 // the seconds in rejoinText
        string rejoinText;

        /// Online: "<NAME> RECONNECTING..." over every fighter whose player is AWAY (RemoteFighter.away: frozen until it
        /// is back), at the top of the screen while it is behind the camera; this phone's own "RECONNECTING..." while it
        /// rejoins its match (Cloud.rejoining), in the phase before a round with the seconds left (RejoinText). Such a line is
        /// away while words of the match stand in its place.
        void DrawAway(ICanvas2D ci, Vector2 vs, double u)
        {
            Camera cam = player?.Camera;
            IReadOnlyList<IFighterView> fighters = arena?.Fighters;
            if (fighters == null || cam == null)
                return;
            string f = HudDraw.Face("bold");
            int fs = (int)(0.034 * u);
            double top = vs.y * (arena.Phase == 0 ? 0.475 : 0.2);      // (before a round: under the seconds)
            awayLines.Clear();
            if (arena.Online && NetLink != null && NetLink.Rejoining())
                awayLines.Add(RejoinText(arena.Phase == 0 ? RejoinLeft(arena) : 0));
            for (int i = 0; i < fighters.Count; i++)
            {
                IFighterView x = fighters[i];
                if (!(x is IAwayFighterView r) || !r.Away || !x.Alive)
                    continue;
                string txt = AwayText(x.DisplayName);
                Vector3 head = x.Position + Vector3.up * 2.3f;
                if (Behind(cam, head))
                {
                    awayLines.Add(txt);
                    continue;
                }
                float w = ci.StringWidth(f, txt, fs);
                AwayString(ci, f, Project(cam, head, vs.y) - new Vector2(w * 0.5f, 0f), txt, fs, w, u);
            }
            for (int i = 0; i < awayLines.Count; i++)
            {
                float w = ci.StringWidth(f, awayLines[i], fs);
                AwayString(ci, f, P((vs.x - w) * 0.5, top), awayLines[i], fs, w, u);
                top += fs * 1.3;
            }
        }

        void AwayString(ICanvas2D ci, string f, Vector2 at, string txt, int fs, float w, double u)
        {
            double cx = at.x + w * 0.5, half = w * 0.5 + 0.004 * u, y = at.y - fs * 0.92, h = fs * 1.18;
            if (OnWords(Rc(cx - half, y, half * 2.0, h)))
                return;
            WordPlate(ci, cx, half, y, h, 0.015 * u, PLATE);
            ci.DrawStringOutline(f, at, txt, HAlign.Left, -1f, fs, Math.Max(3, fs / 6), new Color(0f, 0f, 0f, 0.8f));
            ci.DrawString(f, at, txt, HAlign.Left, -1f, fs, HudDraw.YELLOW);
        }

        /// "%s RECONNECTING..." % name, made once a name.
        string AwayText(string name)
        {
            name ??= "";
            if (!awayTexts.TryGetValue(name, out string t))
                awayTexts[name] = t = name + " RECONNECTING...";
            return t;
        }

        /// This phone's own line, with the `left` seconds it has to come back (0: without; Unity only, as the count itself).
        /// In a fight they stand in the middle of the screen (OnlineMatch.Reconnect.cs), where the phase before a round has
        /// its own block and ShowCenter says nothing: the player saw RECONNECTING... and not for how long. Made once a second.
        string RejoinText(int left)
        {
            if (left <= 0)
                return "RECONNECTING...";
            if (left != rejoinLeft || rejoinText == null)
            {
                rejoinLeft = left;
                rejoinText = "RECONNECTING... " + left.ToString(CultureInfo.InvariantCulture);
            }
            return rejoinText;
        }

        /// The whole seconds the way back into the match of the view `a` stays open: OnlineMatch.RejoinLeft, the match being
        /// on the view's own object; 0 for a match that counts none (Godot's relay match).
        public static int RejoinLeft(IArenaView a) =>
            a is Component view && view != null && view.TryGetComponent(out OnlineMatch match) ? match.RejoinLeft : 0;

        // ------------------------------------------------------------------ the HUD editor's preview

        static readonly Dictionary<string, string> SHORT_LABELS = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["settings"] = "MENU", ["fire_l"] = "L FIRE",
        };
        static readonly TextPart[] EditorFeed =
        {
            new TextPart("PLAYER  ", Color.white), new TextPart("Eliminated  ", HudDraw.FEED_ELIM), new TextPart("BOT", Color.white),
            new TextPart("  (" + HudKit.Name("ar") + ")", new Color(1f, 1f, 1f, 0.82f)),
        };
        static readonly FeedLine EditorLine = new FeedLine { Parts = EditorFeed };
        static readonly Dictionary<string, string> OffLabels = new Dictionary<string, string>(StringComparer.Ordinal);
        readonly List<Rect> editorTaken = new List<Rect>(32), editorWidgets = new List<Rect>(40);
        readonly Vector2[] editorSpots = new Vector2[6];

        /// _draw_editor: what the HUD editor shows: the crosshair, the score bar, the HP block, the zone strip, a sample
        /// feed line, the weapon panel, every control and the gear as in a match, and each widget's label (under it, or
        /// above, left, right: the first spot clear of the other labels and widgets), the selected one's in light teal with
        /// its ring. The network layer's buttons are drawn by its preview (AttachNetPreview); their labels only once
        /// one is picked up.
        void DrawEditor(ICanvas2D ci, GVec2 vs, double u)
        {
            Vector2 v = size;
            Vector2 c = v * 0.5f;
            HudCross.Draw(ci, c, u, HudCross.Kind.Nails, HudCross.OPEN_FIXED * GameState.CROSSHAIR_SCALE * u, false);
            DrawScoreBar(ci, v, u);
            DrawHpBlock(ci, v, u, null);
            DrawZoneStrip(ci, v);
            int fs = (int)(0.03 * u);
            Vector2 feedC = P(v.x * 0.5, v.y * FEED_Y_SOLO);
            double feedW = FeedText(ci, EditorLine, feedC, fs, 0.8);
            DrawWeaponPanel(ci, vs);                   // as in a match: the panel, the buttons, the gear
            DrawControls(ci, vs);
            DrawButton(ci, "settings", vs);
            // Labels under (or above) each widget, nudged so they never sit on top of each other or on another widget
            // (the small corner gear's label goes beside it, not onto the weapon panel).
            editorTaken.Clear();
            editorWidgets.Clear();
            editorTaken.Add(Rc(feedC.x - feedW * 0.5, feedC.y - fs * 0.6, feedW, fs * 1.2));
            for (int pass = 0; pass < 2; pass++)
            {
                IReadOnlyList<string> ids = pass == 0 ? HudLayout.ORDER : HudLayout.NET;
                for (int i = 0; i < ids.Count; i++)
                {
                    string wid = ids[i];
                    GDict ww = W(wid);
                    Rect wr = R(HudLayout.HitRect(wid, ww, vs));
                    if (wid == "minimap")
                        wr.height += (float)(wr.width * HudLayout.STRIP_H);
                    else if (wid == "fire_r")
                        wr = GrowR(wr, HudLayout.Radius(ww, vs) * FIRE_HALO);
                    editorWidgets.Add(wr);
                }
            }
            if (editorPanel.width > 0f && editorPanel.height > 0f)
                editorWidgets.Add(editorPanel);        // a label under the editor's panel could not be read
            if (netLayer != null)
            {
                // (the online buttons that follow SPEAKER and MIC: TALK, CHAT, MUTE)
                IReadOnlyList<HudNet.NetButton> nc = netLayer.ButtonCenters();
                for (int i = 0; i < nc.Count; i++)
                {
                    if (IsNetWidget(nc[i].Id))
                        continue;
                    float nr = netLayer.Reach(nc[i].Id);
                    editorWidgets.Add(new Rect(nc[i].C - new Vector2(nr, nr), new Vector2(nr, nr) * 2f));
                }
            }
            int lfs = (int)(0.022 * u);
            for (int pass = 0; pass < 2; pass++)
            {
                IReadOnlyList<string> ids = pass == 0 ? HudLayout.ORDER : HudLayout.NET;
                for (int i = 0; i < ids.Count; i++)
                    DrawEditorLabel(ci, ids[i], pass == 1, vs, v, lfs);
            }
        }

        void DrawEditorLabel(ICanvas2D ci, string id, bool netWidget, GVec2 vs, Vector2 v, int lfs)
        {
            GDict w = W(id);
            Rect r = R(HudLayout.HitRect(id, w, vs));
            bool sel = id == selectedId;
            if (netWidget && !sel)
                return;                    // (their glyphs say what they are; the name shows once one is picked up)
            string label = EditorLabel(id);
            string kind = HudLayout.Kind(id);
            bool round = kind == "button" || kind == "joy";
            // Labels keep clear of the selection ring (r + 5) and of the fire button's drag area.
            Rect lr0 = round ? GrowR(r, (id == "fire_r" ? HudLayout.Radius(w, vs) * FIRE_HALO : 0.0) + 6.0) : r;
            double lw = HudDraw.TextWidth(ci, label, lfs, "bold") + 8.0;
            double lh = lfs * 1.2;
            Vector2 below = P(lr0.center.x, lr0.yMax + (kind == "square" ? r.height * HudLayout.STRIP_H : 0.0) + lh * 0.5 + 2.0);
            Vector2 above = P(lr0.center.x, lr0.y - lh * 0.5 - 2.0);
            Vector2 left = P(lr0.x - lw * 0.5 - 2.0, lr0.center.y);
            Vector2 right = P(lr0.xMax + lw * 0.5 + 2.0, lr0.center.y);
            bool belowFirst = below.y < v.y - lh * 0.5;
            editorSpots[0] = belowFirst ? below : above;
            editorSpots[1] = belowFirst ? above : left;
            editorSpots[2] = belowFirst ? left : right;
            editorSpots[3] = belowFirst ? right : below;
            editorSpots[4] = below + P(0.0, lh);
            editorSpots[5] = above - P(0.0, lh);
            // First free spot, slid back on screen at the edges; when none is free (a widget dragged onto others) the
            // one that covers the least: other labels count ten times more than widgets, so a label never lands on
            // another label while a free-ish spot exists.
            Rect lr = default;
            double best = double.PositiveInfinity;
            double area = lw * lh;
            var ls = P(lw, lh);
            for (int k = 0; k < editorSpots.Length; k++)
            {
                Vector2 pos = editorSpots[k] - ls * 0.5f;
                Vector2 hi = Vector2.Max(v - ls, Vector2.zero);
                var cand = new Rect(new Vector2(Mathf.Clamp(pos.x, 0f, hi.x), Mathf.Clamp(pos.y, 0f, hi.y)), ls);
                Rect inner = GrowR(cand, -1.0);
                double score = 0.0;
                for (int t = 0; t < editorTaken.Count; t++)
                    score += 10.0 * Overlap(editorTaken[t], inner) / area;
                for (int t = 0; t < editorWidgets.Count; t++)
                    score += Overlap(editorWidgets[t], inner) / area;
                if (score < best - 0.0001)
                {
                    best = score;
                    lr = cand;
                }
                if (score <= 0.0)
                    break;
            }
            editorTaken.Add(lr);
            HudDraw.Text(ci, label, lr.center, lfs, sel ? A(HudDraw.YELLOW, 1.0) : new Color(1f, 1f, 1f, 0.8f), 1, 3, "bold");
            if (!sel)
                return;
            if (round)
                HudDraw.Ring(ci, r.center, r.width * 0.5 + 5.0, HudDraw.YELLOW, 2.5);
            else
                ci.DrawRect(GrowR(r, 5.0), HudDraw.YELLOW, false, 2.5f);
        }

        /// A widget's label in the editor: SHORT_LABELS, else HudLayout.LABELS; " (OFF)" when SETTINGS > CONTROLS turned
        /// it off (placed, not shown in a match).
        string EditorLabel(string id)
        {
            string label = SHORT_LABELS.TryGetValue(id, out string sl) ? sl : GV.Str(HudLayout.LABELS.Get(id, id));
            if (id == "repick" || ButtonEnabled(id, Game))
                return label;
            if (!OffLabels.TryGetValue(label, out string off))
                OffLabels[label] = off = label + " (OFF)";
            return off;
        }

        static bool IsNetWidget(string id)
        {
            for (int i = 0; i < HudLayout.NET.Count; i++)
            {
                if (HudLayout.NET[i] == id)
                    return true;
            }
            return false;
        }

        /// Rect2.grow(by).
        static Rect GrowR(Rect r, double by) =>
            new Rect((float)(r.x - by), (float)(r.y - by), (float)(r.width + by * 2.0), (float)(r.height + by * 2.0));

        /// Rect2.intersection(b).get_area().
        static double Overlap(Rect a, Rect b)
        {
            double w = Math.Min(a.xMax, b.xMax) - Math.Max(a.xMin, b.xMin);
            double h = Math.Min(a.yMax, b.yMax) - Math.Max(a.yMin, b.yMin);
            return w > 0.0 && h > 0.0 ? w * h : 0.0;
        }

        Texture2D Glyph(string id) => GlyphOf(id);

        static Texture2D GlyphOf(string id) =>
            HudDraw.Tex(GLYPHS.TryGetValue(id, out string g) ? g : "", GLYPH_FALLBACK.TryGetValue(id, out string f) ? f : "");

        /// <summary>
        /// settings_panel.gd draw_layout(ci, r): "The player's own HUD layout (HudLayout.current(): their saved places,
        /// sizes and see-through) drawn into `r` as if it were the screen, with the HUD's own drawing (HudDraw): the
        /// round buttons with their glyphs, the stick, the weapon panel's slots and the minimap's square; the buttons the
        /// settings turn off (HUD.button_enabled; SPRINT under the run mode DRAG) are left out." The first in ORDER is
        /// drawn last (on top); a picture has no camera cutout (HudLayout.Inset is ZERO while it draws, then back). SETTINGS'
        /// HUD page draws it in its MY HUD tile (SettingsPanel.DrawLayout, which App's SmalluiHooks sets to this).
        /// `game`: the registered GameState when null (its HudLayout and settings; none: the default layout, every button).
        /// Run at the tile's repaints only (the resolved layout is made then).
        /// </summary>
        public static void DrawLayout(ICanvas2D ci, Rect r, GameState game = null)
        {
            game ??= Services.TryGet<GameState>(out var g) ? g : null;
            var vs = new GVec2(r.width, r.height);
            var origin = new Vector2(r.x, r.y);
            GVec2 savedInset = HudLayout.Inset;
            HudLayout.Inset = GVec2.ZERO;
            try
            {
                GDict lay = HudLayout.Current(game != null ? game.HudLayout : new GDict());
                long runMode = TryGetSetting(game, "run_mode", out object rm) ? GV.Int(rm) : 2L;
                for (int i = HudLayout.ORDER.Count - 1; i >= 0; i--)
                {
                    string id = HudLayout.ORDER[i];
                    if (!ButtonEnabled(id, game) || (id == "sprint" && runMode == 1))
                        continue;
                    if (!(lay.Get(id) is GDict w))
                        continue;
                    double o = Opacity(w);
                    Vector2 c = origin + V(HudLayout.Center(w, vs));
                    double rad = HudLayout.Radius(w, vs);
                    switch (HudLayout.Kind(id))
                    {
                        case "panel":
                        {
                            Rect main = R(HudLayout.WeaponMain(w, vs));
                            main.position += origin;
                            double cut = SLOT_CUT * HudLayout.Unit(vs);
                            HudDraw.SlotRect(ci, main, cut, new Color(0f, 0f, 0f, (float)(0.5 * o)), true);
                            HudDraw.Icon(ci, HudDraw.Tex("weapon_ar"), main.center, new Vector2(main.width * 0.5f, main.height * 0.7f),
                                new Color(1f, 1f, 1f, (float)(0.9 * o)));
                            for (int k = 0; k < 3; k++)                 // HudLayout.weapon_slots(w, vs)
                            {
                                Rect sr = R(HudLayout.WeaponSlot(w, vs, k));
                                sr.position += origin;
                                HudDraw.SlotRect(ci, sr, cut, new Color(0f, 0f, 0f, (float)(0.42 * o)), true);
                            }
                            break;
                        }
                        case "square":
                        {
                            Rect m = R(HudLayout.MinimapRect(w, vs));
                            m.position += origin;
                            ci.DrawRect(m, new Color(0.05f, 0.06f, 0.07f, (float)(0.6 * o)));
                            ci.DrawRect(m, new Color(1f, 1f, 1f, (float)(0.45 * o)), false, 1.5f);
                            HudDraw.Icon(ci, HudDraw.Tex("v_chevron"), m.center, m.size * 0.2f, A(UiKit.ACCENT, o));
                            break;
                        }
                        case "joy":
                            HudDraw.Disk(ci, c, rad, new Color(0f, 0f, 0f, (float)(0.22 * o)));
                            HudDraw.Ring(ci, c, rad, new Color(1f, 1f, 1f, (float)(0.5 * o)), 2.0);
                            HudDraw.Disk(ci, c, rad * 0.4, new Color(1f, 1f, 1f, (float)(0.45 * o)));
                            break;
                        default:
                            if (id == "settings")
                                HudDraw.GlyphButton(ci, c, rad, GlyphOf(id), o);
                            else
                                HudDraw.Button(ci, c, rad, GlyphOf(id), o, false, false, true,
                                    GLYPH_SCALE.TryGetValue(id, out double gs) ? gs : 0.62);
                            if (OfTheBody(id))
                                Rim(ci, c, rad, o, HudLayout.Unit(vs));
                            break;
                    }
                }
            }
            finally
            {
                HudLayout.Inset = savedInset;
            }
        }

        /// The editor's stick and buttons (a match's: DrawStick, DrawControl).
        void DrawControls(ICanvas2D ci, GVec2 vs)
        {
            DrawJoystick(ci, vs);
            for (int i = 0; i < BUTTONS.Length; i++)
            {
                string id = BUTTONS[i];
                if (ButtonVisible(id) && id != "settings")
                    DrawButton(ci, id, vs);
            }
        }

        /// The scope button's small zoom label for a gun's sight (HudKit.Sight): red dot 1X, 2x scope 2X, sniper 8X;
        /// none without a sight (iron sights, fists).
        public static string ZoomLabel(string sight)
        {
            switch (sight)
            {
                case "reddot": return "1X";
                case "2x": return "2X";
                case "sniper": return "8X";
                default: return "";
            }
        }

        /// A control with nothing to do now (RELOAD with a full magazine, no medkit left): its glyph's white, of the button's
        /// opacity, on a thinner disc (HudDraw.OFF_DISC). It stands out from its disc less than half as much as one that works, and is
        /// still plain to see on a bright floor.
        public const double OFF_GLYPH = 0.42;
        /// FIRE's ring while it does nothing (before a round), of the button's opacity.
        const double OFF_RING = 0.3;
        /// The cream rim of the four buttons of the body (2 of 960 wide) and its light, of the button's opacity.
        const double RIM = 2.0 / 960.0, RIM_LIGHT = 0.5;

        /// In the air from his own jump: JUMP is on from the take-off to the landing, not when he steps off an edge. Only a jump goes up
        /// that fast (m/s).
        const double JUMP_RISE = 1.0;
        bool jumped;

        void TickJump() => jumped = player != null && player.Alive && player.InAir && (jumped || player.Rise > JUMP_RISE);

        /// What a button does can be done now; DrawButton shows one that cannot paler, and a press on it has a vermilion ring.
        bool Works(string id)
        {
            switch (id)
            {
                case "fire_r":
                case "fire_l":
                case ITEM_USE:
                    return !player.HoldFire;
                case "medkit":
                    return player.Medkits > 0 && (player.Healing || !player.InFlood);
                case "wall":
                    return player.Shields > 0;
                case "grenade":
                    return player.Grenades > 0;
                case "reload":
                    // _panel_weapon(): the weapon in hand; with the fists out the round's gun, which is not the
                    // hand's (grey: full, no reserve, fists out)
                    return !HudKit.IsMelee(player.CurrentId) && (player.Reloading || player.CanReload());
            }
            return true;
        }

        void DrawButton(ICanvas2D ci, string id, GVec2 vs)
        {
            GDict w = W(id);
            GVec2 c = HudLayout.Center(w, vs);
            double r = HudLayout.Radius(w, vs);
            double o = Opacity(w) * DownFade(id);
            double press = PressLevel(id);
            // act: under way, or on; ring: on with a ring of its own (what he is in, or has in hand)
            bool act = false, ring = false;
            bool en = player == null || editorMode || Works(id);
            long count = -1;
            if (player != null && !editorMode)
            {
                switch (id)
                {
                    case "scope":
                        act = ring = player.Ads;
                        break;
                    case "jump":
                        act = ring = jumped;
                        break;
                    case "crouch":
                        act = ring = player.Stance == HudPlayer.CROUCH;
                        break;
                    case "prone":
                        act = ring = player.Stance == HudPlayer.PRONE;
                        break;
                    case "sprint":
                        // (a stick pushed past its ring keeps the run ready in a crouch too: it runs once he stands)
                        act = player.Sprinting || autoSprint || (sprintLock && player.Stance == HudPlayer.STAND);
                        break;
                    case "medkit":
                        count = player.Medkits;
                        act = player.Healing;
                        break;
                    case "wall":
                        count = player.Shields;
                        act = ring = player.ReadyItem == "wall";
                        break;
                    case "grenade":
                        count = player.Grenades;
                        act = ring = player.ReadyItem == "grenade";
                        break;
                    case "reload":
                        act = en && player.Reloading;
                        break;
                }
                en |= act;
            }
            else if (editorMode)
            {
                switch (id)
                {
                    case "medkit":
                    case "wall":
                        count = 2;
                        break;
                    case "grenade":
                        count = 1;
                        break;
                }
            }
            if (id == "settings")
            {
                HudDraw.GlyphButton(ci, V(c), r, Glyph(id), o, press);
                return;
            }
            if (id == "repick")
            {
                // CHANGE GUN (the target dummy): a small utility button without text; opens the weapon pick again.
                HudDraw.GlyphButton(ci, V(c), r, Glyph(id), o, press, GLYPH_SCALE[id]);
                return;
            }
            Texture2D glyph = Glyph(id);
            if ((id == "fire_r" || id == "fire_l") && !editorMode)
            {
                if (id == "fire_r")
                    c = FireCenter(id, c, r, vs);
                if (player != null && player.ReadyItem != "")
                    glyph = Glyph(player.ReadyItem);           // a wall or grenade in hand: FIRE uses it
                else if (player != null && HudKit.IsMelee(player.CurrentId))
                    glyph = HudDraw.Tex("v_fist");             // fists out: the fire buttons punch
            }
            double gscale = GLYPH_SCALE.TryGetValue(id, out double gs) ? gs : 0.6;
            if (id == "swap" && player != null && !editorMode)
            {
                int next = player.NextWeapon();
                if (next != HudKit.FISTS)
                {
                    glyph = HudDraw.WeaponTex(HudKit.Def(player.WeaponId(next)));   // what it draws next
                    gscale = 0.62;
                }
            }
            // One button language (HudDraw's palette): the disc and its glyph, then what the button's kind adds: FIRE
            // its teal ring, an ITEM button its arc and count, SCOPE its zoom label (inside the disc, under
            // a smaller reticle).
            string zl = "";
            GVec2 goff = GVec2.ZERO;
            if (id == "scope" && player != null && !editorMode)
            {
                zl = ZoomLabel(HudKit.Sight(player.CurrentId));
                if (zl != "")
                {
                    gscale *= 0.84;
                    goff = new GVec2(0f, (float)(-r * 0.16));
                }
            }
            if (id == "fire_r")
            {
                // FIRE: held, it grows (HudDraw.FIRE_BAND) instead of lighting up; the colours stay.
                double k = !editorMode ? FireGrowth() : 1.0;
                Disc(ci, V(c), r * k, glyph, o, 0.0, false, act, en, gscale, V(goff), HudDraw.FIRE_BG);
                HudDraw.FireFrame(ci, V(c), r, en ? o : o * OFF_RING, k);
                if (press > 0.0 && Refused(id))
                    HudDraw.PressRing(ci, V(c), r * k, o * press, true);        // (before a round)
                return;
            }
            if (id == "scope" && act)
                glyph = HudDraw.Tex("v_scope_on", "v_scope");      // (its corner brackets turned into four small triangles pointing outward)
            bool run = id == "sprint" && player != null && !editorMode;
            Disc(ci, V(c), r, run && act ? null : glyph, o, press, Refused(id), act, en, gscale, V(goff), ring ? HudDraw.FIRE_BG : HudDraw.BTN_BG);
            bool rest = press < 0.5;
            if (ring && rest)
                HudDraw.OnRing(ci, V(c), r, o);
            else if (rest && OfTheBody(id) && !(run && RunRing(act) > 0.0))
                Rim(ci, V(c), r, o, HudLayout.Unit(vs));
            if (run)
                DrawRun(ci, V(c), r, glyph, o, gscale, act, press);
            if (count > 0 || (count == 0 && act))
            {
                // (a wall or a frag in hand has its ring instead; the last medkit is under way, not gone)
                if (id == "medkit" && KitInvites())
                    HudDraw.ItemArc(ci, V(c), r, o, HudDraw.HEAL_GREEN, KIT_ARC * HudLayout.Unit(vs));
                else if (!ring)
                    HudDraw.ItemArc(ci, V(c), r, o, act);
                HudDraw.CountBadge(ci, V(c), r, count, o, press);
            }
            else if (count == 0)
                HudDraw.NoneLeft(ci, V(c), r, o, press);
            if (zl != "")
                HudDraw.Text(ci, zl, V(c + new GVec2(0f, (float)(r * 0.6))), Math.Max((int)(r * 0.46), 11),
                    A(HudDraw.Under(act ? HudDraw.ON_INK : Color.white, press), 0.95 * o), 1, rest ? 2 : 0, "number");
            if (id == "medkit" && act && player != null)
                HudDraw.Ring(ci, V(c), r + 2.0, A(HudDraw.GOLD, 0.95 * o), 3.0, player.HealProgress());
            if (id == "reload" && act && player != null)
                HudDraw.Ring(ci, V(c), r + 2.0, A(HudDraw.YELLOW, 0.95 * o), 3.0, player.ReloadProgress());
            if (id == "swap" || (id == "reload" && !act))
            {
                // SWITCH: two arrows chasing each other (it trades the hand's slot); RELOAD: one round the magazine
                // (while it reloads, the progress ring takes its place), marigold while the magazine is nearly empty, as
                // the ticks of the gun's panel are
                bool low = id == "reload" && en && player != null && !editorMode && player.Ammo <= player.Mag * LOW_MAG;
                Color mark = A(HudDraw.Under(low ? UiKit.GOLD : Color.white, press), (low ? 1.0 : en ? 0.85 : OFF_GLYPH) * o);
                if (id == "swap")
                    DrawCycleArrows(ci, c, r, mark, 2, 80.0);
                else
                    DrawCycleArrows(ci, c, r, mark, 1, 285.0);
            }
        }

        /// The medkit invites from half the health down: its arc is green and as wide as this (of u). It stands still: a button
        /// that moves in a fight takes the eye off it, and would be painted anew in every frame.
        public const double KIT_LIFE = 0.5, KIT_ARC = 4.0 / 960.0;

        /// Whether a medkit would help now: on his feet, a kit left, half his health or more gone and none in use.
        bool KitInvites() => player != null && !editorMode && player.Alive && !Down() && !player.Healing && player.Medkits > 0 &&
            player.Hp <= player.HpMax * KIT_LIFE && !player.InFlood;

        /// A round button's disc and glyph (HudDraw.Ground and Sign), `press` of it under the thumb; paler where the control has nothing
        /// to do now.
        static void Disc(ICanvas2D ci, Vector2 c, double r, Texture glyph, double o, double press, bool refused, bool act, bool en, double scale,
            Vector2 off, Color fill)
        {
            HudDraw.Ground(ci, c, r, fill, o, press, refused, en);
            Color ink = act ? HudDraw.ON_INK : en ? HudDraw.GLYPH : A(Color.white, press < 0.5 ? OFF_GLYPH : 0.7);
            HudDraw.Sign(ci, c + off, r * 2.0 * scale, glyph, ink, o, press);
        }

        static bool OfTheBody(string id) => id == "jump" || id == "crouch" || id == "prone" || id == "sprint";

        static void Rim(ICanvas2D ci, Vector2 c, double r, double o, double u) =>
            HudDraw.Ring(ci, c, r - RIM * 0.5 * u, A(UiKit.TEXT, RIM_LIGHT * o), RIM * u);

        // fire_scale() as GDScript's float
        double FireGrowth() => 1.0 + (FIRE_GROW - 1.0) * GMath.Smoothstep(0.0, 1.0, fireK);

        /// `n` arrows evenly spread round a button's rim, each an arc of `span` degrees, clockwise.
        void DrawCycleArrows(ICanvas2D ci, GVec2 c, double r, Color col, int n, double span)
        {
            double rr = r * 0.78;
            double lw = Math.Max(1.5, r * 0.07);
            double hs = r * 0.17;
            for (int k = 0; k < n; k++)
            {
                double a0 = GMath.DegToRad(-150.0) + TAU * k / n;
                double a1 = a0 + GMath.DegToRad(span);
                ci.DrawArc(V(c), (float)rr, (float)a0, (float)a1, Math.Max(8, (int)(span / 8.0)), col, (float)lw, true);
                GVec2 tip = c + GVec2.FromAngle((float)a1) * (float)rr;
                GVec2 along = GVec2.FromAngle((float)(a1 + PI * 0.5));
                GVec2 outward = GVec2.FromAngle((float)a1);
                tri[0] = V(tip + along * (float)hs);
                tri[1] = V(tip - along * (float)hs * 0.3f + outward * (float)hs * 0.65f);
                tri[2] = V(tip - along * (float)hs * 0.3f - outward * (float)hs * 0.65f);
                ci.DrawColoredPolygon(tri, col);
            }
        }

        double RunRing(bool act) => act ? 1.0 : player.Stance == HudPlayer.STAND ? GMath.Clampf(joyOutT / SPRINT_HOLD, 0.0, 1.0) : 0.0;

        /// RUN's sign and the ring round it: the ring fills in cream while the thumb is past the stick's own, the sign is cream
        /// while the stick holds the sprint; the ring is marigold where letting go keeps him running, the sign too once he does.
        void DrawRun(ICanvas2D ci, Vector2 c, double r, Texture glyph, double o, double scale, bool act, double press)
        {
            double px = HudLayout.Unit(Vs) / 960.0;
            bool stays = autoSprint || keepRun;
            if (act)
                HudDraw.Sign(ci, c, r * 2.0 * scale, glyph, autoSprint ? UiKit.GOLD : UiKit.TEXT, o, press);
            double full = RunRing(act);
            if (full > 0.0)
                HudDraw.Ring(ci, c, r - 2.0 * px, A(stays ? UiKit.GOLD : UiKit.TEXT, o), (stays ? 4.0 : 3.0) * px, full);
        }

        /// The stick while a thumb holds it: its thumb's radius (of the ring's) and how solid it is, the ink ground under it, the
        /// dark spot at the middle.
        public const double STICK_THUMB = 0.3, STICK_THUMB_A = 0.95, STICK_GROUND = 0.38, STICK_SPOT = 0.34, STICK_SPOT_A = 0.35;

        void DrawJoystick(ICanvas2D ci, GVec2 vs)
        {
            GDict w = W("joystick");
            double r = HudLayout.Radius(w, vs);
            double o = Opacity(w);
            bool touching = joyTouch != NoFinger && !editorMode;
            GVec2 c = touching ? joyCenter : HudLayout.Center(w, vs);
            double a = o * (touching ? 1.0 : 0.8);
            // At rest a faint disc, a thin ring, thin chevrons and a grey thumb in a dark ring. Held, it says how far it is pushed:
            // the thumb is cream and goes out to the ring itself, a dark spot stays where the middle is, and the ground under all
            // of it is ink, so that it reads on a pale floor too.
            HudDraw.Disk(ci, V(c), r, touching ? A(UiKit.INK, STICK_GROUND * a) : new Color(1f, 1f, 1f, (float)(0.06 * a)));
            if (touching)
                HudDraw.Disk(ci, V(c), r * STICK_SPOT, A(UiKit.INK, STICK_SPOT_A * a));
            HudDraw.Ring(ci, V(c), r, new Color(1f, 1f, 1f, (float)((touching ? 0.45 : 0.24) * a)), touching ? 2.0 : 1.5);
            for (int k = 0; k < 4; k++)
            {
                GVec2 d = GVec2.UP.Rotated((float)(k * PI * 0.5));
                GVec2 tip = c + d * (float)r * 0.86f;
                GVec2 side = d.Orthogonal() * (float)r * 0.07f;
                chevron[0] = V(tip - d * (float)r * 0.07f + side);
                chevron[1] = V(tip);
                chevron[2] = V(tip - d * (float)r * 0.07f - side);
                ci.DrawPolyline(chevron, new Color(1f, 1f, 1f, (float)(0.42 * a)), 1.5f, true);
            }
            if (touching)
            {
                Vector2 kp = V(c + joyVec.LimitLength(1f) * (float)r);
                HudDraw.Disk(ci, kp, r * (STICK_THUMB + 0.04), A(UiKit.INK, 0.5 * a));
                HudDraw.Disk(ci, kp, r * STICK_THUMB, A(UiKit.TEXT, STICK_THUMB_A * o));
            }
            else
            {
                HudDraw.Disk(ci, V(c), r * 0.42, new Color(0.05f, 0.05f, 0.06f, (float)(0.34 * a)));
                HudDraw.Disk(ci, V(c), r * 0.34, new Color(0.74f, 0.75f, 0.77f, (float)(0.66 * a)));
            }
            // Sprint lock cue above the ring, where RUN's own sign is not shown (it tells the same: DrawRun).
            if (touching && SettingInt("run_mode", 2) != 0 && player != null && !ButtonVisible("sprint") && !Down())
            {
                GVec2 lc = c + new GVec2(0f, (float)(-r * 1.32));
                double prog = GMath.Clampf(joyOutT / SPRINT_HOLD, 0.0, 1.0);
                if (sprintLock || prog > 0.0)
                {
                    Color col = keepRun ? UiKit.GOLD : sprintLock ? UiKit.TEXT : new Color(1f, 1f, 1f, 0.8f);
                    HudDraw.Disk(ci, V(lc), r * 0.24, new Color(0f, 0f, 0f, (float)(0.45 * a)));
                    HudDraw.Ring(ci, V(lc), r * 0.24, A(col, a), 2.0, sprintLock ? 1.0 : prog);
                    HudDraw.Icon(ci, Glyph("sprint"), V(lc), V(new GVec2((float)r, (float)r) * 0.32f), A(col, a));
                }
            }
        }

        // ------------------------------------------------------------------ the weapon panel

        void DrawWeaponPanel(ICanvas2D ci, GVec2 vs)
        {
            GDict w = W("weapons");
            double o = Opacity(w) * DownFade();
            double s = HudLayout.SizePx(w, vs);
            GRect2 main = HudLayout.WeaponMain(w, vs);
            string id = HudKit.DEFAULT_PICK;
            int ammo = HudKit.Mag(id);
            int mag = ammo;
            int reserve = HudKit.Reserve(id);
            bool reloading = false;
            double progress = 0.0;
            int held = HudKit.GUN;
            if (player != null && !editorMode)
            {
                id = player.CurrentId;
                ammo = player.Ammo;
                mag = player.Mag;
                reserve = player.Reserve;
                reloading = player.Reloading;
                progress = player.ReloadProgress();
                held = player.Current;
            }
            bool pressed = IsPressed(WEAPONS_MAIN);
            double u = HudLayout.Unit(vs), cut = SLOT_CUT * u;
            // Dark slots, each with its lower left corner cut.
            HudDraw.SlotRect(ci, R(main), cut, SlotInk(pressed, o), true);
            HudDraw.Vband(ci, R(new GRect2(main.position, new GVec2(main.size.x, (float)(main.size.y * 0.4)))),
                new Color(1f, 1f, 1f, (float)(0.05 * o)), new Color(1f, 1f, 1f, 0f));
            string picking = WeaponPicking();
            if (picking != "")
            {
                DrawPickingSlots(ci, w, vs, main, s, o, picking);
                return;
            }
            // The main slot shows the weapon IN HAND: the rounds in the gun large at the left, those in the bag small under them, its
            // silhouette at the right and along the foot a tick for each round (Ticks); beside the bag's rounds a word when there is
            // something to say. The fists: the fist alone, in the middle.
            double ax = main.position.x + s * 0.13;
            GVec2 mainEnd = End(main);
            if (HudKit.IsMelee(id))
            {
                HudDraw.Icon(ci, HudDraw.Tex("v_fist"), V(Mid(main)), new Vector2((float)(main.size.x * 0.4), (float)(s * 0.62)), A(UiKit.TEXT, 0.97 * o));
            }
            else
            {
                bool empty = ammo <= 0 && mag > 0;
                HudDraw.Text(ci, Num(ammo), new Vector2((float)ax, (float)(main.position.y + s * 0.34)), (int)(s * 0.52),
                    A(empty ? UiKit.DANGER : UiKit.TEXT, 0.98 * o), 0, 2, ROUNDS_FACE);
                HudDraw.Text(ci, Num(reserve), new Vector2((float)ax, (float)(main.position.y + s * 0.71)), (int)(s * 0.28), A(UiKit.AMBER, o), 0, 2, ROUNDS_FACE);
                string says = reloading ? "RELOADING" : empty ? "EMPTY" : "";
                if (says != "")
                    HudDraw.Text(ci, says, new Vector2((float)(mainEnd.x - s * 0.13), (float)(main.position.y + s * 0.71)), (int)(s * 0.24),
                        A(reloading ? UiKit.GOLD : UiKit.DANGER, o), 2, 2, "bold");
                HudDraw.Icon(ci, HudDraw.WeaponTex(HudKit.Def(id)), new Vector2((float)(mainEnd.x - main.size.x * 0.3), (float)(main.position.y + s * 0.36)),
                    new Vector2((float)(main.size.x * 0.54), (float)(s * 0.62)), new Color(1f, 1f, 1f, (float)(0.97 * o)));
                Rect foot = PanelBar(main, s, u);
                ci.DrawRect(foot, new Color(0f, 0f, 0f, (float)(0.34 * o)));
                (int of, int left, bool low) = Ticks(reloading ? (int)(mag * GMath.Clampf(progress, 0.0, 1.0)) : ammo, mag);
                DrawTicks(ci, foot, of, left, TICK_GAP * u, A(reloading || low ? UiKit.GOLD : UiKit.TEXT, o));
            }
            // The small tiles in their order (HudKit.CYCLE: the gun, the sidearm, the fists), a tap takes that weapon.
            // Each shows its silhouette: a gun with its rounds left (magazine and reserve), the fists alone; the one in hand has its
            // rounds in the big panel, and here a teal line at its foot. Who came from the counter without a gun has the sidearm in
            // the gun's place too: it is shown once.
            bool twice = player != null && !editorMode && player.KitSize > HudKit.SIDE && player.WeaponId(HudKit.GUN) == HudKit.SIDEARM
                && player.WeaponId(HudKit.SIDE) == HudKit.SIDEARM;
            for (int i = 0; i < 3; i++)
            {
                GRect2 r = HudLayout.WeaponSlot(w, vs, i);
                int wi = HudKit.CYCLE[i];
                SlotCell(ci, r, IsPressed(WEAPON_SLOTS[i]), o, cut);
                if (wi == held)
                {
                    HeldTile(ci, r, s, id, o, cut);
                    continue;
                }
                if (wi == HudKit.FISTS)
                {
                    FistTile(ci, r, 0.92 * o);
                    continue;
                }
                if (twice && wi != (held == HudKit.SIDE ? HudKit.SIDE : HudKit.GUN))
                {
                    HudDraw.Text(ci, "--", V(Mid(r)), (int)(s * 0.34), new Color(1f, 1f, 1f, (float)(0.4 * o)), 1, 2, "number");
                    continue;
                }
                string sid = wi == HudKit.SIDE ? HudKit.SIDEARM : HudKit.DEFAULT_PICK;
                int left = HudKit.Mag(sid) + HudKit.Reserve(sid);
                if (player != null && !editorMode && player.KitSize > wi)
                {
                    sid = player.WeaponId(wi);
                    left = player.AmmoOf(wi) + player.ReserveOf(wi);
                }
                if (HudKit.IsMelee(sid))                         // (the big map: nothing in that hand yet)
                {
                    HudDraw.Text(ci, "--", V(Mid(r)), (int)(s * 0.34), new Color(1f, 1f, 1f, (float)(0.4 * o)), 1, 2, "number");
                    continue;
                }
                GVec2 rEnd = End(r);
                HudDraw.Icon(ci, HudDraw.WeaponTex(HudKit.Def(sid)), V(Mid(r) + new GVec2(0f, (float)(-s * 0.1))),
                    new Vector2((float)(r.size.x * (wi == HudKit.GUN ? 0.8 : 0.62)), (float)(r.size.y * 0.5)), new Color(1f, 1f, 1f, (float)(0.92 * o)));
                HudDraw.Text(ci, Num(left), new Vector2((float)(r.position.x + s * 0.09), (float)(rEnd.y - s * 0.24)), (int)(s * 0.3),
                    left > 0 ? A(UiKit.TEXT, 0.92 * o) : A(UiKit.DANGER, o), 0, 2, ROUNDS_FACE);
            }
        }

        /// The face of the rounds in the panel and its tiles: the number face itself. Its light cut is a hair on a dark plate; the
        /// clock keeps that.
        const string ROUNDS_FACE = "number";

        /// The magazine along the foot of the panel: a tick for each round, for every two of a magazine over TICKS_MOST; `left` of them
        /// are there, `low` (marigold) in the magazine's last quarter. A magless weapon has none.
        public static (int of, int left, bool low) Ticks(int ammo, int mag)
        {
            if (mag <= 0)
                return (0, 0, false);
            int each = mag <= TICKS_MOST ? 1 : 2, held = Math.Max(Math.Min(ammo, mag), 0);
            return ((mag + each - 1) / each, (held + each - 1) / each, held <= mag * LOW_MAG);
        }

        /// The cut of a slot's corner, the ticks' height and the gap between two (of u).
        const double SLOT_CUT = 12.0 / 960.0, TICK_H = 7.0 / 960.0, TICK_GAP = 2.0 / 960.0;
        public const int TICKS_MOST = 30;

        /// Where the magazine's ticks stand in the main slot.
        static Rect PanelBar(GRect2 main, double s, double u) =>
            Rc(main.position.x + s * 0.13, End(main).y - s * 0.13, main.size.x - s * 0.26, Math.Max(TICK_H * u, 2.0));

        static void DrawTicks(ICanvas2D ci, Rect foot, int of, int left, double gap, Color col)
        {
            if (of <= 0)
                return;
            double wide = (foot.width - gap * (of - 1)) / of;
            for (int i = 0; i < left; i++)
                ci.DrawRect(Rc(foot.x + i * (wide + gap), foot.y, wide, foot.height), col);
        }

        /// The tile of the weapon in hand (`id`): its silhouette in the middle, a teal line across its foot.
        static void HeldTile(ICanvas2D ci, GRect2 r, double s, string id, double o, double cut)
        {
            var white = new Color(1f, 1f, 1f, (float)(0.92 * o));
            if (HudKit.IsMelee(id))
                HudDraw.Icon(ci, HudDraw.Tex("v_fist"), V(Mid(r)), V(new GVec2(r.size.y, r.size.y) * 0.5f), white);
            else
                TileGun(ci, r, id, Mid(r), white);
            double lh = Math.Max(2.0, s * 0.045);
            ci.DrawRect(Rc(r.position.x + cut, End(r).y - lh, r.size.x - cut, lh), A(HudDraw.FIRE_LINE, o));      // (from beside the cut corner)
        }

        /// A gun's silhouette in a tile, round `at` (a sidearm smaller than a long gun).
        static void TileGun(ICanvas2D ci, GRect2 r, string id, GVec2 at, Color col)
        {
            double part = id == HudKit.SIDEARM ? 0.62 : 0.8;
            HudDraw.Icon(ci, HudDraw.WeaponTex(HudKit.Def(id)), V(at), new Vector2((float)(r.size.x * part), (float)(r.size.y * 0.5)), col);
        }

        /// The fists' tile: the fist alone, in the middle.
        static void FistTile(ICanvas2D ci, GRect2 r, double a) =>
            HudDraw.Icon(ci, HudDraw.Tex("v_fist"), V(Mid(r)), V(new GVec2(r.size.y, r.size.y) * 0.5f), new Color(1f, 1f, 1f, (float)a));

        /// A slot's ground, as solid as the layout lets the panel be (its numbers stay readable before a bright window), a
        /// little lighter under a finger.
        static Color SlotInk(bool pressed, double o) => A(pressed ? UiColor.Lerp(HudDraw.SLOT_BG, Color.white, 0.14f) : HudDraw.SLOT_BG, o);

        /// A small slot's cell: dark like the main slot and with the same cut corner.
        static void SlotCell(ICanvas2D ci, GRect2 r, bool pressed, double o, double cut) => HudDraw.SlotRect(ci, R(r), cut, SlotInk(pressed, o), true);

        /// The main slot in its picking state: no ammo, "Picking..." (the chosen gun's silhouette dimmed for the
        /// picker); the gun's small slot shows the same, or "--" until one is chosen, the sidearm's (it comes with the gun)
        /// its silhouette dimmed, the fists' is as ever.
        void DrawPickingSlots(ICanvas2D ci, GDict w, GVec2 vs, GRect2 main, double s, double o, string picking)
        {
            double ax = main.position.x + s * 0.13, u = HudLayout.Unit(vs);
            HudDraw.Text(ci, "--", new Vector2((float)ax, (float)(main.position.y + s * 0.34)), (int)(s * 0.5),
                new Color(1f, 1f, 1f, (float)(0.4 * o)), 0, 2, "number");
            HudDraw.Text(ci, Wears != null ? "NO GUN" : PickingDots[(int)(time * 2.0) % 3], new Vector2((float)ax, (float)(main.position.y + s * 0.68)), (int)(s * 0.24),
                A(HudDraw.YELLOW, o), 0, 2, "semi");
            if (picking != "picking")
            {
                GVec2 mainEnd = End(main);
                HudDraw.Icon(ci, HudDraw.WeaponTex(HudKit.Def(picking)), new Vector2((float)(mainEnd.x - main.size.x * 0.3), (float)(main.position.y + s * 0.4)),
                    new Vector2((float)(main.size.x * 0.54), (float)(s * 0.7)), new Color(1f, 1f, 1f, (float)(0.32 * o)));
            }
            ci.DrawRect(PanelBar(main, s, u), new Color(1f, 1f, 1f, (float)(0.22 * o)));
            for (int i = 0; i < 3; i++)
            {
                GRect2 r = HudLayout.WeaponSlot(w, vs, i);
                SlotCell(ci, r, false, o, SLOT_CUT * u);
                int wi = HudKit.CYCLE[i];
                var dim = new Color(1f, 1f, 1f, (float)(0.4 * o));
                if (wi == HudKit.FISTS)
                    FistTile(ci, r, o);
                else if ((wi == HudKit.SIDE && Wears == null) || picking != "picking")
                    TileGun(ci, r, wi == HudKit.SIDE ? HudKit.SIDEARM : picking, Mid(r), dim);
                else
                    HudDraw.Text(ci, "--", V(Mid(r)), (int)(s * 0.34), dim, 1, 2, "number");
            }
        }

        /// str(n) without a new string each frame.
        internal static string Num(int n)
        {
            if (n < 0 || n >= Nums.Length)
                return n.ToString(CultureInfo.InvariantCulture);
            return Nums[n] ??= n.ToString(CultureInfo.InvariantCulture);
        }
    }
}
