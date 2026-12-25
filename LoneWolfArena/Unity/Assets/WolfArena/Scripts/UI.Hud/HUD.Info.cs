// HUD's info widgets, under and over the controls (hud.gd main's _draw: _draw_vignette, _draw_zone_splats,
// _edge_glow, _draw_scope, _make_lens_texture, _draw_damage_dirs, _draw_item_aim, _draw_crosshair, _spread_px,
// _draw_red_dot, _draw_hit_marker, _draw_heal, _draw_kill_x, _draw_damage_numbers, _bottom_limits, hp_subject,
// _hp_full, hp_label, hp_geometry, _draw_hp_block, _armor_icon, _draw_kill_feed, _draw_feed_line,
// _draw_score_bar, _draw_zone_strip, _draw_zone_banner and the FPS line). Texts drawn every frame are made once.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD
    {
        /// The first crosshair (Feel.OldCross) over a target or after a hit, and at rest.
        static readonly Color CROSS_RED = new Color(1.0f, 0.16f, 0.13f);
        static readonly Color CROSSHAIR_COLOR = Color.white;
        /// Zone damage, like the reference: red splats round the four screen edges (x, y share of the screen, size in
        /// u, turn), over a faint red edge glow; they fade in the 0.6 s after the last zone hit.
        static readonly double[,] ZONE_SPLATS =
        {
            { 0.06, 0.1, 0.2, 0.3 }, { 0.32, 0.02, 0.14, 1.9 }, { 0.7, 0.03, 0.16, 4.0 }, { 0.95, 0.12, 0.19, 2.6 },
            { 0.02, 0.5, 0.17, 5.1 }, { 0.98, 0.55, 0.16, 0.9 }, { 0.08, 0.93, 0.19, 3.3 }, { 0.4, 0.99, 0.13, 5.8 },
            { 0.63, 0.98, 0.15, 1.2 }, { 0.93, 0.92, 0.2, 2.2 },
        };
        static readonly string[] BottomIds = { "medkit", "grenade", "crouch", "prone", "wall" };

        static GradientTexture2D lens;
        readonly Vector2[] quad = new Vector2[4];
        readonly Color[] quadCols = new Color[4];
        readonly Vector2[] ring33 = new Vector2[33];
        readonly List<TextPart> zoneParts = new List<TextPart>(3);
        string hpText, hpWideText;
        long hpTextA = -1, hpTextB = -1, hpWideB = -1;
        static readonly string[] HealTexts = new string[1000];
        static readonly string[] FpsTexts = new string[1000];
        static readonly string[] ZoneClocks = new string[6000];

        static Vector2 P(double x, double y) => new Vector2((float)x, (float)y);

        static Rect Rc(double x, double y, double w, double h) => new Rect((float)x, (float)y, (float)w, (float)h);

        void Quad(ICanvas2D ci, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color ca, Color cb, Color cc, Color cd)
        {
            quad[0] = a;
            quad[1] = b;
            quad[2] = c;
            quad[3] = d;
            quadCols[0] = ca;
            quadCols[1] = cb;
            quadCols[2] = cc;
            quadCols[3] = cd;
            ci.DrawPolygon(quad, quadCols);
        }

        // ------------------------------------------------------------------ feedback

        void DrawVignette(ICanvas2D ci, Vector2 vs)
        {
            double low = 0.0;
            if (player.Alive && !matchOver)
                low = GMath.Clampf(1.0 - player.Hp / (player.HpMax * 0.35), 0.0, 1.0);
            double pulse = low * (0.26 + 0.12 * Math.Sin(time * 6.5));
            double vig = Math.Max(flash, pulse);
            if (vig > 0.01)
                EdgeGlow(ci, vs, new Color(0.85f, 0.04f, 0.04f, (float)vig), vs.y * 0.24);
            if (zoneHurt > 0.0)
                DrawZoneSplats(ci, vs, GMath.Clampf(zoneHurt / 0.6, 0.0, 1.0));
        }

        void DrawZoneSplats(ICanvas2D ci, Vector2 vs, double a)
        {
            EdgeGlow(ci, vs, new Color(0.8f, 0.05f, 0.04f, (float)(0.16 * a)), vs.y * 0.12);
            Texture2D t = HudDraw.Tex("v_splat");
            if (t == null)
                return;
            double u = HudLayout.Unit(Vs);
            for (int i = 0; i < ZONE_SPLATS.GetLength(0); i++)
            {
                Vector2 c = P(ZONE_SPLATS[i, 0] * vs.x, ZONE_SPLATS[i, 1] * vs.y);
                double sz = ZONE_SPLATS[i, 2] * u * (1.0 + 0.06 * Math.Sin(time * 3.0 + ZONE_SPLATS[i, 3]));
                ci.DrawSetTransform(c, (float)ZONE_SPLATS[i, 3]);
                HudDraw.Icon(ci, t, Vector2.zero, P(sz, sz), new Color(0.78f, 0.04f, 0.03f, (float)(0.62 * a)));
            }
            ci.DrawSetTransform(Vector2.zero);
        }

        internal void EdgeGlow(ICanvas2D ci, Vector2 vs, Color col, double t)
        {
            Color clear = A(col, 0.0);
            float k = (float)t;
            Quad(ci, new Vector2(0f, 0f), new Vector2(vs.x, 0f), new Vector2(vs.x, k), new Vector2(0f, k), col, col, clear, clear);
            Quad(ci, new Vector2(0f, vs.y - k), new Vector2(vs.x, vs.y - k), new Vector2(vs.x, vs.y), new Vector2(0f, vs.y),
                clear, clear, col, col);
            Quad(ci, new Vector2(0f, 0f), new Vector2(k, 0f), new Vector2(k, vs.y), new Vector2(0f, vs.y), col, clear, clear, col);
            Quad(ci, new Vector2(vs.x - k, 0f), new Vector2(vs.x, 0f), new Vector2(vs.x, vs.y), new Vector2(vs.x - k, vs.y),
                clear, col, col, clear);
        }

        /// The sniper scope's lens (its radius of the screen's height) and tube (of 960), and how dark the picture is outside it: at the
        /// tube and at the screen's edge. It is seen there, so that a man who comes from the side is noticed.
        const double SCOPE_LENS = 0.42, SCOPE_TUBE = 44.0 / 960.0;
        const float SCOPE_NEAR = 0.55f, SCOPE_FAR = 0.80f;

        /// Sniper scope: a round lens with edge shading in a solid tube, a stadia reticle, and the darkened picture round it.
        void DrawScope(ICanvas2D ci, Vector2 c, Vector2 vs)
        {
            double rad = vs.y * SCOPE_LENS, px = vs.y / 960.0, tube = vs.y * SCOPE_TUBE;
            float inner = (float)(rad + tube * 0.5), outer = vs.magnitude * 0.5f + 2f;
            Color near = A(UiKit.INK, SCOPE_NEAR), far = A(UiKit.INK, SCOPE_FAR);
            const int PARTS = 48;
            for (int i = 0; i < PARTS; i++)
            {
                Vector2 a = P(Math.Cos(TAU * i / PARTS), Math.Sin(TAU * i / PARTS)), b = P(Math.Cos(TAU * (i + 1) / PARTS), Math.Sin(TAU * (i + 1) / PARTS));
                Quad(ci, c + a * inner, c + b * inner, c + b * outer, c + a * outer, near, near, far, far);
            }
            Texture2D t = LensTexture();
            if (t != null)
                ci.DrawTextureRect(t, Rc(c.x - rad, c.y - rad, rad * 2.0, rad * 2.0), Color.white);
            HudDraw.Ring(ci, c, rad + tube * 0.5, new Color(0.07f, 0.075f, 0.08f), tube);
            HudDraw.Ring(ci, c, rad + 1.0 * px, new Color(0f, 0f, 0f, 0.85f), 3.0 * px);
            HudDraw.Ring(ci, c, rad + tube - 1.5 * px, new Color(1f, 1f, 1f, 0.10f), 2.0 * px);
            var ink = new Color(0.02f, 0.02f, 0.02f, 0.92f);
            double gap = rad * 0.05;
            Hair(ci, c + P(-rad * 0.58, 0.0), c + P(-gap, 0.0), ink, 1.6f, px);
            Hair(ci, c + P(gap, 0.0), c + P(rad * 0.58, 0.0), ink, 1.6f, px);
            Hair(ci, c + P(0.0, -rad), c + P(0.0, -gap), ink, 1.4f, px);
            Hair(ci, c + P(0.0, gap), c + P(0.0, rad * SCOPE_POST), ink, 1.4f, px);
            ci.DrawRect(Rc(c.x - rad, c.y - 3.0, rad * 0.42, 6.0), ink);
            ci.DrawRect(Rc(c.x + rad * 0.58, c.y - 3.0, rad * 0.42, 6.0), ink);
            ci.DrawRect(Rc(c.x - 3.5, c.y + rad * SCOPE_POST, 7.0, rad * (1.0 - SCOPE_POST)), ink);
            for (int i = 1; i < 6; i++)
            {
                double x = gap + (rad * 0.58 - gap) * i / 6.0;
                double h = i % 2 == 0 ? 7.0 : 4.5;
                ci.DrawLine(c + P(x, -h), c + P(x, h), ink, 1.3f, true);
                ci.DrawLine(c + P(-x, -h), c + P(-x, h), ink, 1.3f, true);
            }
            // (as the crosshair's: a hit has marks of its own. A bolt gun is aimed by hand, so this sign is all that is said of him)
            HudCross.DrawSight(ci, c, HudLayout.Unit(Vs), player.CrosshairOnTarget || (Feel.OldCross && hitT > 0.0));
        }

        /// Where the reticle's thick lower post begins (of the lens's radius): a man is seen between it and the middle.
        const double SCOPE_POST = 0.45;

        /// A thin line of the reticle with a pale edge of one pixel, so that it is found on a dark wall too.
        static void Hair(ICanvas2D ci, Vector2 a, Vector2 b, Color ink, float wide, double px)
        {
            ci.DrawLine(a, b, A(UiKit.TEXT, 0.35), (float)(wide + 2.0 * px), true);
            ci.DrawLine(a, b, ink, wide, true);
        }

        /// hud.gd _make_lens_texture: a GradientTexture2D (the ui kit's port of Godot's), 256 px, radial from the centre
        /// to the edge's middle, black at alphas 0, 0.04, 0.42, 0.85 at offsets 0, 0.72, 0.93, 1 (made once).
        public static Texture2D LensTexture()
        {
            lens ??= new GradientTexture2D(new[] { 0f, 0.72f, 0.93f, 1f },
                new[] { new Color(0f, 0f, 0f, 0f), new Color(0f, 0f, 0f, 0.04f), new Color(0f, 0f, 0f, 0.42f), new Color(0f, 0f, 0f, 0.85f) },
                256, 256, new Vector2(0.5f, 0.5f), new Vector2(1f, 0.5f), true);
            return lens.Texture;
        }

        void DrawDamageDirs(ICanvas2D ci, Vector2 c, double u)
        {
            Camera cam = player.Camera;
            if (cam == null || (dmgDirs.Count == 0 && gunAlerts.Count == 0))
                return;
            Transform ct = cam.transform;
            Vector3 fwd = ct.forward;
            fwd.y = 0f;
            fwd = fwd.normalized;
            Vector3 right = ct.right;
            right.y = 0f;
            right = right.normalized;
            Vector3 me = player.Position;
            for (int i = 0; i < dmgDirs.Count; i++)
            {
                DmgDir d = dmgDirs[i];
                double ang = HudHits.DirAngle(me, d.Pos, fwd, right);
                double a = GMath.Clampf(d.T / 0.5, 0.0, 1.0);
                HudHits.DrawDir(ci, c, u, ang, a, d.Dmg / 100.0);
            }
            // Gunshot alerts: a paler orange arc further out with a small muzzle-flash glyph on it.
            for (int i = 0; i < gunAlerts.Count; i++)
            {
                GunAlertMark g = gunAlerts[i];
                Vector3 to = g.Pos - me;
                to.y = 0f;
                if (to.magnitude < 0.1f)
                    continue;
                to = to.normalized;
                double ang = Math.Atan2(Vector3.Dot(to, right), Vector3.Dot(to, fwd)) - PI * 0.5;
                double a = GMath.Clampf(g.T / 0.3, 0.0, 1.0) * GunAlertAlpha(g.Dist);
                double r = 0.26 * u;
                var col = new Color(1.0f, 0.62f, 0.35f);
                ci.DrawArc(c, (float)r, (float)(ang - 0.22), (float)(ang + 0.22), 16, A(col, 0.75 * a), (float)(0.008 * u), true);
                var dir = P(Math.Cos(ang), Math.Sin(ang));
                Vector2 m = c + dir * (float)(r + 0.03 * u);
                var sd = new Vector2(dir.y, -dir.x);
                float k = (float)(0.016 * u);
                quad[0] = m + dir * k * 1.3f;
                quad[1] = m + sd * k * 0.55f;
                quad[2] = m - dir * k * 0.5f;
                quad[3] = m - sd * k * 0.55f;
                ci.DrawColoredPolygon(quad, A(col, 0.9 * a));
                ci.DrawCircle(m - dir * k * 0.2f, k * 0.3f, new Color(1f, 0.95f, 0.8f, (float)a), true, -1f, true);
            }
        }

        /// A throw's way (of u): its dots and the ink under them, the line of the ring where it lands and that of the blast's.
        const double WAY_DOT = 6.0 / 960.0, WAY_INK = 8.0 / 960.0, LAND_LINE = 5.0 / 960.0, BLAST_LINE = 3.0 / 960.0;
        const double LAND_R = 0.9;
        readonly Vector2[] ring49 = new Vector2[49];

        /// A wall or grenade in hand: a small centre dot instead of the crosshair; for the grenade a dotted arc to where
        /// it would land and a ring there (the wall's preview stands in the world). The dots are marigold on ink, the ring vermilion
        /// on ink, so that they read on a pale floor; on level ground a thin ring shows how far its blast reaches.
        void DrawItemAim(ICanvas2D ci, Vector2 c, double u)
        {
            ci.DrawCircle(c, (float)Math.Max(0.0045 * u, 1.5), new Color(1f, 1f, 1f, 0.9f));
            if (player.ReadyItem != "grenade")
                return;
            Camera cam = player.Camera;
            Vector3[] arc = player.GrenadeArc();
            if (cam == null || arc.Length == 0)
                return;
            for (int layer = 0; layer < 2; layer++)          // (all of the ink first: far off the dots stand close)
                for (int i = 2; i < arc.Length - 1; i += 2)
                {
                    if (Behind(cam, arc[i]))
                        continue;
                    double a = 0.8 + 0.2 * i / arc.Length;
                    ci.DrawCircle(Unproject(cam, arc[i]), (float)((layer == 0 ? WAY_INK : WAY_DOT) * u), layer == 0 ? A(UiKit.INK, 0.6 * a) : A(UiKit.GOLD, a));
                }
            Vector3 land = arc[arc.Length - 1];
            Vector3 nrm = player.ArcNormal;
            Vector3 t1 = Vector3.Cross(nrm, Math.Abs(nrm.x) < 0.9f ? Vector3.right : Vector3.back).normalized;
            Vector3 t2 = Vector3.Cross(nrm, t1);
            for (int k = 0; k < 33; k++)
            {
                double an = TAU * k / 32.0;
                Vector3 q = land + nrm * 0.04f + (t1 * (float)Math.Cos(an) + t2 * (float)Math.Sin(an)) * (float)LAND_R;
                if (Behind(cam, q))
                    return;
                ring33[k] = Unproject(cam, q);
            }
            if (nrm.y > 0.9f)
                DrawBlastRing(ci, cam, land + nrm * 0.04f, t1, t2, BLAST_LINE * u);
            ci.DrawPolyline(ring33, A(UiKit.INK, 0.6), (float)((LAND_LINE + 2.0 * (WAY_INK - WAY_DOT)) * u), true);
            ci.DrawPolyline(ring33, UiKit.DANGER, (float)(LAND_LINE * u), true);
            Vector2 at = Unproject(cam, land);
            ci.DrawCircle(at, (float)(WAY_INK * 1.3 * u), A(UiKit.INK, 0.6));
            ci.DrawCircle(at, (float)(WAY_DOT * 1.3 * u), UiKit.DANGER);
        }

        /// Whom the frag would reach (GrenadeRules.RADIUS), and whether that is oneself: a thin pale ring on the ground. What of it
        /// lies behind the camera, or so close before it that it would be miles beside the screen, is left out.
        void DrawBlastRing(ICanvas2D ci, Camera cam, Vector3 land, Vector3 t1, Vector3 t2, double width)
        {
            Color col = A(UiKit.DANGER, 0.35);
            Vector3 eye = cam.transform.position, ahead = cam.transform.forward;
            int run = 0;
            for (int k = 0; k < ring49.Length; k++)
            {
                double an = TAU * k / (ring49.Length - 1);
                Vector3 q = land + (t1 * (float)Math.Cos(an) + t2 * (float)Math.Sin(an)) * (float)GrenadeRules.RADIUS;
                if (Vector3.Dot(q - eye, ahead) < 0.5f)
                {
                    DrawRun(ci, run, col, width);
                    run = 0;
                    continue;
                }
                ring49[run++] = Unproject(cam, q);
            }
            if (run == ring49.Length)
                ci.DrawPolyline(ring49, col, (float)width, true);
            else
                DrawRun(ci, run, col, width);
        }

        /// The first `n` points of ring49 as lines, one by one.
        void DrawRun(ICanvas2D ci, int n, Color col, double width)
        {
            for (int i = 1; i < n; i++)
                ci.DrawLine(ring49[i - 1], ring49[i], col, (float)width, true);
        }

        /// The spread's ring radius on screen, in canvas units (the camera's vertical field of view).
        double SpreadPx()
        {
            Camera cam = player.Camera;
            double fov = cam != null ? cam.fieldOfView : PlayerCamera.HipFov;
            return Math.Tan(GMath.DegToRad(player.CurrentSpread())) / Math.Tan(GMath.DegToRad(fov) * 0.5) * size.y * 0.5;
        }

        /// The crosshair's opening as it is drawn, a share of HudLayout.Unit (below 0: none drawn yet).
        double crossOpen = -1.0;

        /// The opening the weapon in hand asks for now: as far as its next shot can go, a shotgun's too; the setting FIXED and a
        /// drop (HudCross) keep theirs.
        double CrossWanted()
        {
            double sc = Game != null ? Game.CrosshairScale() : GameState.CROSSHAIR_SCALE;
            if (HudCross.Of(HudKit.Crosshair(player.CurrentId)) == HudCross.Kind.Drop)
                return HudCross.OPEN_DROP * sc;
            if (!SettingOn("dynamic_crosshair", true))
                return HudCross.OPEN_FIXED * sc;
            return HudCross.Opening(SpreadPx() / HudLayout.Unit(Vs)) * sc;
        }

        /// A frame of `delta` real seconds: the drawn opening goes after the wanted one (HudCross.Follow), here and never in the
        /// drawing. A frame that takes no time (the game stands still) and the first one show the wanted one.
        void TickCross(double delta)
        {
            if (player == null)
                return;
            double wanted = CrossWanted();
            crossOpen = crossOpen < 0.0 || delta <= 0.0 ? wanted : HudCross.Follow(crossOpen, wanted, delta);
        }

        void DrawCrosshair(ICanvas2D ci, Vector2 c, double u)
        {
            double sc = Game != null ? Game.CrosshairScale() : GameState.CROSSHAIR_SCALE;
            bool blocked = player.CrosshairBlocked, on = player.CrosshairOnTarget && !blocked;      // (red: this shot can hit him)
            bool reloadRing = player.Reloading && SettingOn("reload_on_crosshair", true);
            double r0;
            if (Sighted)
            {
                HudCross.DrawSightNail(ci, c, u, on);
                r0 = 12.0 * sc;
            }
            else if (player.Ads && player.ScopeType() == "reddot")
                r0 = DrawRedDot(ci, c, u, sc, on);
            else if (Feel.OldCross)
                r0 = DrawCrossOld(ci, c, u, sc, on || hitT > 0.0 || killMarkT > 0.0, reloadRing);
            else
            {
                r0 = (crossOpen < 0.0 ? CrossWanted() : crossOpen) * u;
                HudCross.Draw(ci, c, u, HudCross.Of(HudKit.Crosshair(player.CurrentId)), r0, on, !reloadRing);
            }
            // Reload progress on the crosshair (setting): one ring for every gun, what is done in cream on ink, so that it reads on
            // a pale floor and before a dark container, with the magazine at its upper right.
            if (reloadRing)
            {
                double k = u / HudCross.UNIT, rr = RELOAD_R * u, mag = RELOAD_MAG * u;
                HudDraw.Ring(ci, c, rr, HudCross.EDGE, 7.0 * k);
                HudDraw.Ring(ci, c, rr, HudCross.REST, 4.5 * k, player.ReloadProgress());
                Vector2 mp = c + new Vector2(1f, -1f).normalized * (float)(rr + 0.026 * u);
                Texture2D t = HudDraw.Tex("v_mag");
                HudDraw.Icon(ci, t, mp, P(mag + 3.0 * k, mag + 3.0 * k), HudCross.EDGE);
                HudDraw.Icon(ci, t, mp, P(mag, mag), HudCross.REST);
                r0 = Math.Max(r0, rr + 3.5 * k);        // (the marks of a hit stand outside it)
            }
            ringR = r0;
            if (!blocked)
                return;
            Camera cam = player.Camera;
            Vector3 at = player.CrosshairBlockedAt;
            if (cam != null && !Behind(cam, at))
                HudCross.DrawBlocked(ci, Unproject(cam, at), u);
        }

        /// The reload's ring and the magazine beside it (of u).
        public const double RELOAD_R = 0.03, RELOAD_MAG = 0.034;

        /// The first crosshair (Feel.OldCross): a thin circle about 7 % of the screen high with a small dot (the shotgun's
        /// is fixed with four short ticks outside it, the rifles' widen with the spray), a small circle for the fists. Returns
        /// its radius.
        double DrawCrossOld(ICanvas2D ci, Vector2 c, double u, double sc, bool red, bool reloadRing)
        {
            string id = player.CurrentId;
            Color col = red ? CROSS_RED : CROSSHAIR_COLOR;
            bool dyn = SettingOn("dynamic_crosshair", true);
            var outline = new Color(0f, 0f, 0f, 0.45f);
            var shade = new Color(0f, 0f, 0f, 0.3f);      // soft shadow under the thin lines
            Color ringCol = A(col, col.a * 0.92);
            double r0;
            switch (HudKit.Crosshair(id))
            {
                case "dot":
                    HudDraw.Disk(ci, c, 2.8 * sc, outline);
                    HudDraw.Disk(ci, c, 1.9 * sc, col);
                    r0 = 0.0175 * u * sc;
                    if (HudKit.IsMelee(id))
                    {
                        HudDraw.Ring(ci, c, r0, shade, 2.8);
                        HudDraw.Ring(ci, c, r0, ringCol, 1.3);
                    }
                    break;
                case "wide":
                    r0 = 0.035 * u * sc;
                    if (!reloadRing)
                    {
                        HudDraw.Ring(ci, c, r0, shade, 3.0);
                        HudDraw.Ring(ci, c, r0, ringCol, 1.4);
                        for (int k = 0; k < 4; k++)
                        {
                            double an = k * PI * 0.5;
                            var d = P(Math.Sin(an), -Math.Cos(an));      // Vector2.UP.rotated(an)
                            Vector2 p0 = c + d * (float)(r0 + 2.0), p1 = c + d * (float)(r0 + 2.0 + 0.009 * u * sc);
                            ci.DrawLine(p0, p1, shade, 3f, true);
                            ci.DrawLine(p0, p1, ringCol, 1.4f, true);
                        }
                    }
                    HudDraw.Disk(ci, c, 2.6 * sc, outline);
                    HudDraw.Disk(ci, c, 1.7 * sc, col);
                    break;
                default:
                    // widens with the real spread (moving, jumping, a long spray)
                    r0 = GMath.Clampf(Math.Max(0.028 * u, dyn ? SpreadPx() : 0.0), 0.026 * u, 0.06 * u) * sc;
                    if (!reloadRing)
                    {
                        HudDraw.Ring(ci, c, r0, shade, 3.0);
                        HudDraw.Ring(ci, c, r0, ringCol, 1.4);
                    }
                    HudDraw.Disk(ci, c, 2.6 * sc, outline);
                    HudDraw.Disk(ci, c, 1.7 * sc, col);
                    break;
            }
            return r0;
        }

        /// The hit marker at the crosshair: HudHits.DrawMarker for the newest of a kill, a headshot or a hit (the fixed
        /// look: no ring bloom); none for a kill whose red X stands there.
        void DrawHitMarker(ICanvas2D ci, Vector2 c, double u)
        {
            string kind = HitKind();
            if (kind == "" || (kind == "kill" && !Feel.OldCross && KillXAtCross(u)))
                return;
            double age = HudHits.Life(kind) - (kind == "kill" ? killMarkT : hitT);
            HudHits.DrawMarker(ci, c, u, kind, age, ringR);
        }

        /// Red-dot sight while aiming: a faint sight frame and a glowing red dot. Returns its radius.
        double DrawRedDot(ICanvas2D ci, Vector2 c, double u, double sc, bool hot)
        {
            double fr = 0.11 * u;
            HudDraw.Ring(ci, c, fr, new Color(0f, 0f, 0f, 0.32f), 6.0);
            HudDraw.Ring(ci, c, fr, new Color(1f, 1f, 1f, 0.3f), 1.4);
            HudDraw.Ring(ci, c, fr * 0.97, new Color(0.4f, 0.9f, 1.0f, 0.08f), 3.0);
            HudCross.DrawSightDot(ci, c, u / HudCross.UNIT * sc, hot);
            return 12.0 * sc;
        }

        /// Heal in progress: medkit icon with a progress ring and the seconds left, under the crosshair.
        void DrawHeal(ICanvas2D ci, Vector2 c, double u)
        {
            if (!player.Healing)
                return;
            var p = new Vector2(c.x, size.y * 0.635f);
            double r = 0.036 * u;
            HudDraw.Disk(ci, p, r, new Color(0f, 0f, 0f, 0.5f));
            HudDraw.Ring(ci, p, r, new Color(1f, 1f, 1f, 0.2f), 3.0);
            HudDraw.Ring(ci, p, r, HudDraw.GOLD, 3.0, player.HealProgress());
            HudDraw.Icon(ci, HudDraw.Tex("v_medkit"), p, P(r * 1.05, r * 1.05), new Color(1f, 1f, 1f, 0.95f));
            string left = HealText(player.HealLeft);
            int fs = (int)(0.025 * u);
            double y = p.y + r + 0.026 * u;
            WordPlate(ci, p.x, HudDraw.TextWidth(ci, left, fs, "bold") * 0.5 + 0.004 * u, y - 0.015 * u, 0.03 * u, 0.01 * u, PLATE);
            HudDraw.Text(ci, left, P(p.x, y), fs, Color.white, 1, 2, "bold");
        }

        /// "%.1fs" % maxf(left, 0.0)
        public static string HealText(double left)
        {
            double v = Math.Max(left, 0.0);
            long tenths = (long)Math.Round(v * 10.0, MidpointRounding.AwayFromZero);
            if (tenths < 0 || tenths >= HealTexts.Length)
                return GStr.Format("%.1fs", v);
            return HealTexts[tenths] ??= GStr.Format("%.1fs", tenths / 10.0);
        }

        /// Whether the red X of the last kill stands where the crosshair's marks would.
        bool KillXAtCross(double u)
        {
            Camera cam = player.Camera;
            return killXT > 0.0 && cam != null && !Behind(cam, killXPos) &&
                Vector2.Distance(Unproject(cam, killXPos), size * 0.5f) < 0.09 * u;
        }

        /// The red X on an eliminated enemy (a kill marker, short and small), from the picture of the kill on. Where it stands
        /// at the crosshair it is the only mark there (DrawHitMarker leaves the kill's out).
        void DrawKillX(ICanvas2D ci, double u)
        {
            Camera cam = player.Camera;
            if (killXT < 0.001 || cam == null || Behind(cam, killXPos))
                return;
            Vector2 p = Unproject(cam, killXPos);
            if (Feel.OldCross && killMarkT > 0.0 && KillXAtCross(u))
                return;             // (the first marker of a kill was an X itself: one X, not two)
            double age = KILL_X_TIME - killXT;
            double a = GMath.Clampf(killXT / 0.25, 0.0, 1.0);
            double k = 0.055 * u * (1.0 + 0.2 * GMath.Clampf(1.0 - age / 0.1, 0.0, 1.0));
            double wd = 0.012 * u;
            for (int i = 0; i < 2; i++)
            {
                Vector2 v = (i == 0 ? new Vector2(1f, 1f) : new Vector2(1f, -1f)).normalized * (float)k;
                ci.DrawLine(p - v, p + v, new Color(0f, 0f, 0f, (float)(0.55 * a)), (float)(wd + 4.0), true);
                ci.DrawLine(p - v, p + v, A(HudDraw.KILL_RED, a), (float)wd, true);
            }
        }

        /// The sign beside a headshot's damage number (of u).
        const double HEAD_SIGN = 20.0 / 960.0;

        /// The damage numbers (FLOAT): each over the man it stands for, in its lane, rising; it pops as it appears and a
        /// little with every hit that is added to it.
        void DrawDamageNumbers(ICanvas2D ci, double u)
        {
            Camera cam = player.Camera;
            if (cam == null)
                return;
            for (int i = 0; i < dmgNumbers.Count; i++)
            {
                DmgNumber n = dmgNumbers[i];
                if (Behind(cam, n.Pos))
                    continue;
                double a = HudHits.FloatAlpha(n.T);
                double pop = 1.0 + GMath.Clampf(0.08 - n.T, 0.0, 0.08) * (n.Hits > 1 ? FLOAT_GROW : 4.0);
                Vector2 sp = Unproject(cam, n.Pos) + DmgOffset(n, u);
                int fs = HudHits.NumberSize(n.Amount, n.Head, u);
                HudHits.DrawNumber(ci, sp, n.Amount, n.Head, fs, a, pop);
                if (n.Head)
                {
                    // A headshot's number has its sign at its left and takes it along: nothing of it stands at the crosshair.
                    double sign = HEAD_SIGN * u;
                    Vector2 at = sp - P((HudDraw.TextWidth(ci, HudHits.NumberText(n.Amount), fs, "number") * 0.5 + sign * 0.7) * pop, 0.0);
                    Texture2D t = HudDraw.Tex("v_headshot");
                    HudDraw.Icon(ci, t, at, P(sign * pop + 3.0, sign * pop + 3.0), A(HudCross.EDGE, a));
                    HudDraw.Icon(ci, t, at, P(sign * pop, sign * pop), A(HudCross.HOT, a));
                }
            }
        }

        // ------------------------------------------------------------------ HP, kill feed

        /// The bottom row's limits for the HP block: right of the bottom buttons on the left half, left of those on
        /// the right half (x lo, x hi).
        Vector2 BottomLimits(Vector2 vs, double u)
        {
            double lo = 0.0, hi = vs.x;
            GVec2 g = Vs;
            for (int i = 0; i < BottomIds.Length; i++)
            {
                string id = BottomIds[i];
                if (!(layout.Get(id) is GDict w) || !ButtonVisible(id))
                    continue;
                GVec2 c = HudLayout.Center(w, g);
                double r = HudLayout.Radius(w, g);
                if (c.y + r < vs.y * 0.94)
                    continue;
                if (c.x < vs.x * 0.5)
                    lo = Math.Max(lo, c.x + r + 0.012 * u);
                else
                    hi = Math.Min(hi, c.x - r - 0.012 * u);
            }
            return P(lo, hi);
        }

        /// hud.gd hp_subject(): whose health the HP block shows: the player while alive (`other` null); out of the
        /// 1 vs 1 round, the fighter the camera follows (`other`); else nobody (false: no HP 0/200 over the ELIMINATED
        /// BY card, also not in the round break).
        public bool HpSubject(out IFighterView other)
        {
            other = null;
            if (player == null)
                return false;
            if (editorMode || player.Alive)
                return true;
            if (HasTeam)
                return false;
            other = player.SpectatingNow();
            return other != null;
        }

        /// The full health of the HP block's subject: a room's HP rule (hp_max), else Fighter.MAX_HP.
        double HpFull()
        {
            if (HpSubject(out IFighterView other))
                return other != null ? HudFighters.HpMax(other) : player.HpMax;
            return player != null ? player.HpMax : HudPlayer.MAX_HP;
        }

        /// The HP block's label, "HP 200/200" (a room's HP 100: "HP 100/100").
        public string HpLabel()
        {
            if (!editorMode && player != null && player.Alive && Down())
            {
                int left = (int)Math.Ceiling(HudTeam.KnockHp(player.Fighter));
                if (downText == null || left != downLeft)
                {
                    downLeft = left;
                    downText = "DOWN " + GV.Str(left);
                }
                return downText;
            }
            double full = HpFull();
            double hp = full;
            if (HpSubject(out IFighterView other) && !editorMode)
                hp = other != null ? HudFighters.Hp(other) : player.Hp;
            long a = (long)Math.Ceiling(hp), b = (long)full;
            if (hpText == null || a != hpTextA || b != hpTextB)
            {
                hpTextA = a;
                hpTextB = b;
                hpText = "HP " + GV.Str(a) + "/" + GV.Str(b);
            }
            return hpText;
        }

        string downText;
        int downLeft;

        // The widest label, "HP 200/200" at the full health: the bar does not shift while the number changes.
        string HpWideLabel(double full)
        {
            long b = (long)full;
            if (hpWideText == null || b != hpWideB)
            {
                hpWideB = b;
                hpWideText = "HP " + GV.Str(b) + "/" + GV.Str(b);
            }
            return hpWideText;
        }

        /// hp_geometry's dictionary: font size, icon size, the first armour icon's left edge, icons + label width, the
        /// bar's width, the label over the bar.
        public struct HpGeom
        {
            public int Fs;
            public double Isz, X0, Fixed, BarW;
            public bool Stacked;
        }

        /// The HP block's geometry on `vs`. Inline: [helmet][vest] HP 200/200 [bar], measured on the
        /// widest label. Short of room (16:9 between the medkit and grenade buttons) the block shifts between the bottom
        /// buttons; only a very narrow gap puts the label above the bar.
        public HpGeom HpGeometry(ICanvas2D ci, Vector2 vs, double u)
        {
            double mx = HpFull();
            Vector2 lim = BottomLimits(vs, u);
            double avail = lim.y - lim.x;
            int fs = (int)(0.023 * u);
            double isz = 0.04 * u;
            double lw = HudDraw.TextWidth(ci, HpWideLabel(mx), fs, "semi");
            double iconsW = isz * 2.0 + 0.008 * u;
            double fixedW = iconsW + 0.014 * u + lw + 0.012 * u;
            double barW = Math.Min(0.38 * u, avail - fixedW);
            bool stacked = barW < 0.13 * u;
            if (stacked)
            {
                fixedW = iconsW + 0.014 * u;
                barW = GMath.Clampf(avail - fixedW, 0.14 * u, 0.38 * u);
            }
            // The bar sits on the screen centre when there is room, else the block shifts between limits.
            double x0 = GMath.Clampf(vs.x * 0.5 - barW * 0.5 - fixedW, lim.x, Math.Max(lim.y - fixedW - barW, lim.x));
            return new HpGeom { Fs = fs, Isz = isz, X0 = x0, Fixed = fixedW, BarW = barW, Stacked = stacked };
        }

        /// The health line is made of blocks: this much HP each (ten in a match, fewer where a room has less).
        public const double HP_BLOCK = 20.0;
        /// How dark the plate under the line and its label is.
        const double HP_PLATE = 0.87;
        /// The gap after a block and the line's height (of u).
        const double HP_GAP = 0.0035, HP_H = 0.0125;
        /// The helmet's and the vest's sign: its share of its place, and the two strokes of its level (as wide and as thick, of
        /// that place), a lighter teal with a dark edge, so that they stand out from the cream sign under them.
        const double ARMOR_SIGN = 0.8, ARMOR_STROKE = 0.3, ARMOR_LINE = 0.09;
        public static readonly Color ARMOR_LEVEL = UiColor.Lightened(UiKit.ACCENT, 0.25f);
        /// The place of a block, what a hit just took, and what is left when it is under 30 % (else HudDraw.HP_WHITE).
        public static readonly Color HP_TRACK = new Color(1f, 1f, 1f, 0.14f), HP_LOST = UiColor.WithAlpha(UiKit.BAD, 0.9f), HP_LOW = UiKit.BAD;

        /// `from` .. `to` HP of `full` on the health line `bar`, block by block.
        public static void HpBlocks(ICanvas2D ci, Rect bar, double gap, double full, double from, double to, Color color)
        {
            for (double at = 0.0; at < full - 0.001; at += HP_BLOCK)
            {
                bool last = at + HP_BLOCK > full - 0.001;
                double end = last ? full : at + HP_BLOCK;
                double x0 = bar.x + bar.width * Math.Max(from, at) / full;
                double x1 = Math.Min(bar.x + bar.width * to / full, bar.x + bar.width * end / full - (last ? 0.0 : gap));
                if (x1 - x0 > 0.01)
                    ci.DrawRect(Rc(x0, bar.y, x1 - x0, bar.height), color);
            }
        }

        void DrawHpBlock(ICanvas2D ci, Vector2 vs, double u, IFighterView other)
        {
            double mx = HpFull();
            double hp = mx;
            double healingRem = 0.0;
            double lagHp = hpLag;
            if (!editorMode)
            {
                bool healing;
                double healLeft;
                if (other != null)
                {
                    hp = HudFighters.Hp(other);
                    lagHp = hp;
                    healing = HudFighters.Healing(other);
                    healLeft = HudFighters.HealLeft(other);
                }
                else
                {
                    hp = player.Hp;
                    healing = player.Healing;
                    healLeft = player.HealLeft;
                }
                if (healing)
                    healingRem = Math.Min(HudPlayer.HEAL_RATE * Math.Min(healLeft, HudPlayer.HEAL_AMOUNT / HudPlayer.HEAL_RATE), mx - hp);
            }
            HpGeom g = HpGeometry(ci, vs, u);
            double by = vs.y * 0.948;            // (a little over the bottom edge)
            double bh = Math.Max(4.0, HP_H * u);
            string label = HpLabel();
            double x0 = g.X0, barW = g.BarW;
            Rect bar = Rc(x0 + g.Fixed, by - bh * 0.5, barW, bh);
            // Ten blocks on their dark places: what was just lost stands in light red for a moment, green is what a medkit will give.
            double gap = Math.Max(1.5, HP_GAP * u);
            hp = GMath.Clampf(hp, 0.0, mx);
            // (a white line, small letters and two small signs on a pale floor: the whole block stands on ONE dark plate, from the
            // helmet to the line's end; with the label over the line the signs have a plate of their own beside it)
            double edge = 0.006 * u, foot = by + 0.018 * u;
            double px = g.Stacked ? bar.x : x0;
            double py = g.Stacked ? by - bh - 0.036 * u : by - 0.018 * u;
            ci.DrawRect(Rc(px - edge, py, bar.xMax - px + edge * 2.0, foot - py), A(PLATE_INK, HP_PLATE));
            if (g.Stacked)
                ci.DrawRect(Rc(x0 - edge, by - 0.018 * u, g.Isz * 2.0 + 0.008 * u + edge, 0.036 * u), A(PLATE_INK, HP_PLATE));
            if (other == null && !editorMode && player.Alive && Down())
            {
                // Down: one unbroken line for what is left of the knock's life, and no armour: it saves nobody now.
                ci.DrawRect(bar, HP_TRACK);
                ci.DrawRect(Rc(bar.x, bar.y, bar.width * GMath.Clampf(HudTeam.KnockHp(player.Fighter) / HudTeam.KNOCK_HP, 0.0, 1.0), bar.height), UiKit.DANGER);
                if (g.Stacked)
                    HudDraw.Text(ci, label, P(bar.x, by - bh - 0.02 * u), (int)(g.Fs * 0.9), new Color(1f, 1f, 1f, 0.95f), 0, 3, "semi");
                else
                    HudDraw.Text(ci, label, P(bar.x - 0.012 * u, by), g.Fs, new Color(1f, 1f, 1f, 0.95f), 2, 3, "semi");
                return;
            }
            HpBlocks(ci, bar, gap, mx, 0.0, mx, HP_TRACK);
            HpBlocks(ci, bar, gap, mx, hp, GMath.Clampf(lagHp, 0.0, mx), HP_LOST);
            HpBlocks(ci, bar, gap, mx, 0.0, hp, hp > 0.3 * mx ? HudDraw.HP_WHITE : HP_LOW);
            if (healingRem > 0.0)
                HpBlocks(ci, bar, gap, mx, hp, hp + healingRem, A(HudDraw.HEAL_GREEN, 0.85 + 0.15 * Math.Sin(time * 8.0)));
            if (g.Stacked)
                HudDraw.Text(ci, label, P(bar.x, by - bh - 0.02 * u), (int)(g.Fs * 0.9), new Color(1f, 1f, 1f, 0.95f), 0, 3, "semi");
            else
                HudDraw.Text(ci, label, P(bar.x - 0.012 * u, by), g.Fs, new Color(1f, 1f, 1f, 0.95f), 2, 3, "semi");
            // Helmet + vest (level 2) at the left end of the block.
            for (int k = 0; k < 2; k++)
                ArmorIcon(ci, P(x0 + g.Isz * 0.5 + k * (g.Isz + 0.008 * u), by), g.Isz, k == 0 ? "v_helmet" : "v_vest", 2);
        }

        /// A helmet or a vest on the block's plate: its sign in cream, level with the line, its level's strokes at its lower right.
        static void ArmorIcon(ICanvas2D ci, Vector2 c, double sz, string iconName, int level)
        {
            HudDraw.Icon(ci, HudDraw.Tex(iconName), c + P(-sz * 0.05, 0.0), P(sz * ARMOR_SIGN, sz * ARMOR_SIGN), UiKit.TEXT);
            double wd = Math.Max(1.6, sz * ARMOR_LINE);
            for (int i = 0; i < level; i++)
            {
                double y = c.y + sz * (0.14 + i * 0.17);
                Vector2 a = P(c.x + sz * (0.48 - ARMOR_STROKE), y), b = P(c.x + sz * 0.48, y - sz * 0.06);
                Vector2 more = (b - a).normalized * (float)(wd * 0.45);
                ci.DrawLine(a - more, b + more, PLATE_INK, (float)(wd * 1.9), true);
                ci.DrawLine(a, b, ARMOR_LEVEL, (float)wd, true);
            }
        }

        /// What a line of the feed leaves free at each side of the screen (of u): the wall's button and what is right of it (two
        /// long names stand in smaller letters at 16:9).
        const double FEED_SIDES = 0.52;
        /// The 1 vs 1's line: its gun's picture with the gap after it, the plate whole beyond its ends, and the fading (in letters).
        const double FEED_GUN = 2.95, FEED_PAD = 0.35, FEED_FADE = 2.0;
        /// Its plate, a little darker than the others': its letters may be small, its verb is red.
        const double FEED_PLATE = 0.97;
        /// The teal bar at the left end of a line about the player's own kill (of u).
        const double FEED_MINE = 4.0 / 960.0;

        void DrawKillFeed(ICanvas2D ci, Vector2 vs, double u)
        {
            int large = (int)(0.03 * u);
            double most = vs.x * 0.5 - FEED_SIDES * u;       // (from the middle to the end of the widest line's plate)
            int n = Math.Min(killFeed.Count, FEED_Y.Length);
            for (int i = 0; i < n; i++)
            {
                FeedLine k = killFeed[i];
                double t = k.T;
                double a = GMath.Clampf(t / 0.5, 0.0, 1.0) * GMath.Clampf((k.Life - t) / 0.15, 0.0, 1.0);
                if (DrawKill(ci, k, vs, vs.y * (feedLines <= 2 ? SoloFeedY(i, Math.Min(killFeed.Count, feedLines)) : FEED_Y[i]), u, most, a))
                    continue;                           // (HUD.Feed.cs: two names and the gun's picture)
                bool solo = feedLines <= 2;
                int fs = large;
                double tw = FeedWidth(ci, k, fs);
                double half = tw * 0.5 + fs * (solo ? (string.IsNullOrEmpty(k.Icon) ? 0.0 : FEED_GUN * 0.5) + FEED_PAD + FEED_FADE : 0.6);
                if (half > most)
                {
                    fs = (int)(fs * most / half);
                    tw = FeedWidth(ci, k, fs);
                }
                double y = vs.y * (solo ? SoloFeedY(i, Math.Min(killFeed.Count, feedLines)) : FEED_Y[i]);
                if (solo)
                {
                    DrawFeedLine(ci, k, tw, y, fs, a);
                    continue;
                }
                // A dark plate keeps the line readable over the white shirt, the pads and the floor.
                double left = vs.x * 0.5 - tw * 0.5 - fs * 0.6;
                ci.DrawRect(Rc(left, y - fs * 0.72, tw + fs * 1.2, fs * 1.44), A(PLATE_INK, FEED_PLATE * a));
                if (k.Mine)
                    ci.DrawRect(Rc(left - FEED_MINE * u, y - fs * 0.72, FEED_MINE * u, fs * 1.44), A(UiKit.ACCENT, a));
                FeedText(ci, k, P(vs.x * 0.5, y), fs, a);
            }
        }

        /// The 1 vs 1's kill feed line, centred: the gun's (or the frag's) silhouette, then the text, on a soft
        /// highlight that fades out to both sides (darkest under the line, none at its ends).
        void DrawFeedLine(ICanvas2D ci, FeedLine k, double tw, double y, int fs, double a)
        {
            Texture2D t = !string.IsNullOrEmpty(k.Icon) ? HudDraw.Tex(k.Icon) : null;
            Vector2 isz = P(fs * 2.4, fs * 1.05);
            double iw = t != null ? fs * FEED_GUN : 0.0;
            double cx = size.x * 0.5;
            double x0 = cx - (tw + iw) * 0.5;
            double whole = (tw + iw) * 0.5 + fs * FEED_PAD, half = whole + fs * FEED_FADE;
            double top = y - fs * 0.85, bot = y + fs * 0.85;
            Color mid = A(PLATE_INK, FEED_PLATE * a);
            Color edge = A(mid, 0.0);
            for (int side = -1; side <= 1; side += 2)
            {
                double outer = cx + side * half;
                double inner = cx + side * whole;
                Quad(ci, P(inner, top), P(outer, top), P(outer, bot), P(inner, bot), mid, edge, edge, mid);
            }
            ci.DrawRect(Rc(cx - whole, top, whole * 2.0, bot - top), mid);
            ci.DrawLine(P(cx - half * 0.8, top), P(cx + half * 0.8, top), new Color(1f, 1f, 1f, (float)(0.12 * a)), 1f);
            if (t != null)      // (a dark shadow under the white silhouette: readable over the white shirt too)
            {
                HudDraw.Icon(ci, t, P(x0 + isz.x * 0.5 + 1.5, y + 1.5), isz, new Color(0f, 0f, 0f, (float)(0.7 * a)));
                HudDraw.Icon(ci, t, P(x0 + isz.x * 0.5, y), isz, new Color(1f, 1f, 1f, (float)(0.92 * a)));
            }
            if (k.Mine)
            {
                double bar = FEED_MINE * HudLayout.Unit(Vs);
                ci.DrawRect(Rc(cx - whole - bar, top, bar, bot - top), A(UiKit.ACCENT, a));
            }
            FeedText(ci, k, P(x0 + iw + tw * 0.5, y), fs, a);
        }

        /// A line of the feed is the names in FEED_FONT with the verb (its second part) in FEED_VERB_FONT between them.
        static string FeedFont(int part) => part == 1 ? FEED_VERB_FONT : FEED_FONT;

        /// The box with a mate's number before his name in the feed, and the gap after it (in letters).
        const double FEED_BOX = 0.86, FEED_BOX_GAP = 0.28;

        static double FeedWidth(ICanvas2D ci, FeedLine k, int fs)
        {
            TextPart[] parts = k.Parts;
            double w = ((k.KillerN > 0 ? 1 : 0) + (k.VictimN > 0 ? 1 : 0)) * (FEED_BOX + FEED_BOX_GAP) * fs;
            for (int i = 0; i < parts.Length; i++)
                w += HudDraw.TextWidth(ci, parts[i].Text, fs, FeedFont(i));
            return w;
        }

        /// ... drawn with its middle at `at`. Returns its width.
        static double FeedText(ICanvas2D ci, FeedLine k, Vector2 at, int fs, double a)
        {
            TextPart[] parts = k.Parts;
            double w = FeedWidth(ci, k, fs), x = at.x - w * 0.5;
            for (int i = 0; i < parts.Length; i++)
            {
                int n = i == 0 ? k.KillerN : i == 2 ? k.VictimN : 0;
                if (n > 0)
                {
                    HudTeam.NumberBox(ci, n, P(x + FEED_BOX * 0.5 * fs, at.y), FEED_BOX * fs, a);
                    x += (FEED_BOX + FEED_BOX_GAP) * fs;
                }
                x += HudDraw.Text(ci, parts[i].Text, P(x, at.y), fs, A(parts[i].Color, parts[i].Color.a * a), 0, 3, FeedFont(i));
            }
            return w;
        }

        // ------------------------------------------------------------------ top: score bar, zone

        /// The score strip: SCORE_W of the canvas's width (within SCORE_MIN and SCORE_MAX of the HUD's unit), from SCORE_TOP
        /// down, SCORE_H high; the clock takes SCORE_CLOCK of the unit in its middle, beside it each side's number stands on a tab.
        public const double SCORE_W = 0.236, SCORE_MIN = 0.42, SCORE_MAX = 0.58, SCORE_TOP = 0.004, SCORE_H = 0.066, SCORE_CLOCK = 0.135;
        /// A side's tab, its number's letters, the gap to what stands outside it (of the unit).
        const double TAB_W = 46.0 / 960.0, TAB_H = 46.0 / 960.0, TAB_FS = 0.046, TAB_GAP = 0.009;
        /// The word under the clock (of the unit), and how much darker than its side's colour a tab is: its number is cream.
        const double WORD_FS = 0.019;
        const float TAB_DEEP = 0.8f;
        /// DUO / SQUAD: the row of a side's men, a piece for each, at most this wide; a piece's height, the gap between two, the
        /// line round one who is down; and the drops over it.
        const double MEN_W = 0.15, MEN_H = 14.0 / 960.0, MEN_GAP = 4.0 / 960.0, MEN_LINE = 2.0 / 960.0, MEN_DROP = 21.0 / 960.0;
        /// Who is out, on the dark plate.
        static readonly Color MAN_OUT = UiColor.WithAlpha(UiKit.TEXT, 0.25f);
        static readonly Color BLUE_TAB = Deep(HudDraw.BLUE), ORANGE_TAB = Deep(HudDraw.ORANGE);

        static Color Deep(Color c) => new Color(c.r * TAB_DEEP, c.g * TAB_DEEP, c.b * TAB_DEEP);

        readonly SidePieces ourMen = new SidePieces(), theirMen = new SidePieces();
        readonly LastMan lastMan = new LastMan();
        LastMan.Say lastSaid;
        double lastT;                                  // (s the line about a side's last man still stands)

        /// A round won fills its drop from below in this time (s), from the round's end on.
        public const double DROP_FILL_S = 0.5;

        /// Where the score strip's plate stands on a canvas `vs` (inside ScoreRect, the tap area of the scoreboard).
        public static Rect ScoreStrip(Vector2 vs, double u)
        {
            double w = GMath.Clampf(vs.x * SCORE_W, SCORE_MIN * u, SCORE_MAX * u);
            return Rc(vs.x * 0.5 - w * 0.5, SCORE_TOP * u, w, SCORE_H * u);
        }

        /// DUO / SQUAD: how each side stands now (Process, once a picture).
        void TickMen(double delta)
        {
            if (team == null || arena == null)
                return;
            TakeMen(ourMen, team.MyTeam(), delta);
            TakeMen(theirMen, 1 - team.MyTeam(), delta);
            bool fight = arena.Phase == 1;
            LastMan.Say say = lastMan.Look(arena.RoundIndex, fight, ourMen.Standing, ourMen.Count, theirMen.Standing, theirMen.Count);
            if (say != LastMan.Say.Nothing)
            {
                lastSaid = say;
                lastT = ScorePlate.LAST_MAN_S;
            }
            else if (!fight || ourMen.Standing < 1 || theirMen.Standing < 1 || (lastSaid == LastMan.Say.Alone ? ourMen.Standing : theirMen.Standing) > 1)
            {
                lastT = 0.0;                           // (helped up, or it is over)
            }
            else if (killBanner.T <= 0.0)
            {
                lastT = Math.Max(lastT - delta, 0.0);          // (it waits for a kill's badge, which stands in its place)
            }
        }

        void TakeMen(SidePieces men, int side, double delta)
        {
            IReadOnlyList<IFighterView> list = team.Members(side);
            int up = 0, down = 0;
            for (int i = 0; i < list.Count; i++)
            {
                string st = team.Status(list[i]);
                if (st == "up")
                    up++;
                else if (st == "knocked")
                    down++;
            }
            men.Take(up, down, list.Count, delta);
        }

        /// One straight dark plate: in its middle the clock and under it what it counts, beside it on our side (left) and theirs
        /// the rounds won as a number on a tab, outside it a drop for each round the match needs, filled from the clock outwards.
        /// At the plate's foot the 1 vs 1 has a thin line for each side's HP, DUO / SQUAD a row of pieces, one for each man.
        void DrawScoreBar(ICanvas2D ci, Vector2 vs, double u)
        {
            if (arena is Game.Bay.BayMatch)
                return;                                 // (no rounds and no two sides on the big map: BayHud)
            double cx = vs.x * 0.5;
            int mine = 0, theirs = 0, goal = GameState.ROUNDS_TO_WIN;
            double t = 90.0;
            bool red = false;
            bool counted = true;                        // (the target dummy's practice counts no rounds)
            double fresh = 1.0;                         // (how full the drop of the round just won is)
            double hpMe = 1.0, hpBot = 1.0;
            string word = ScorePlate.RUN_IN;
            if (arena != null && !editorMode)
            {
                mine = arena.ScorePlayer;
                theirs = arena.ScoreBot;
                goal = arena.RoundsToWin;
                counted = !arena.Practice;
                int phase = arena.Phase;
                string step = BreakStep();
                word = arena.Practice || phase == 0 && !(arena.PrepLeft > 0f) ? "" : ScorePlate.Word(phase, arena.Stage(), arena.ZoneState, goal);
                // The fight's clock counts each stage down on its own (RoundRules).
                if (step != "")
                {
                    mine = breakState.Mine;            // (a round counts from its end on; the break's own plates tick later)
                    theirs = breakState.Theirs;
                    fresh = Math.Min(breakState.Age / DROP_FILL_S, 1.0);
                    // The time to the next prep; it never goes up: a round that ended with less on the clock keeps that.
                    t = Math.Max(RoundRules.BREAK_S - breakState.Age, 0.0);
                    if (roundClock >= 0.0)
                        t = Math.Min(t, roundClock);
                }
                else if (phase == 0)
                {
                    t = arena.PrepLeft;
                }
                else if (arena.Practice)
                {
                    t = arena.TimeLeft;
                }
                else
                {
                    t = phase != 1 && roundClock >= 0.0 ? roundClock : arena.StageLeft();     // (over: it stands still)
                }
                red = ScorePlate.Red(phase, t) && !(arena.Practice && phase != 0);
                if (player != null)
                    hpMe = GMath.Clampf(player.Hp / player.HpMax, 0.0, 1.0);
                IFighterView b = arena.Bot;
                if (b != null)
                    hpBot = GMath.Clampf(HudFighters.Hp(b) / HudFighters.HpMax(b), 0.0, 1.0);
            }
            bool men = HasTeam && !editorMode;
            Rect r = ScoreStrip(vs, u);
            HudDraw.CutPlate(ci, r, 0.014 * u, A(UiKit.INK, 0.93));      // (the hall's light comes through: a bright sky would grey a thinner one)
            HudDraw.Text(ci, HudDraw.TimeText(t), P(cx, r.y + r.height * (word != "" ? 0.36 : 0.5)), (int)(0.044 * u), red ? UiKit.BAD : UiKit.TEXT, 1, 2,
                "semi");
            if (word != "")
                HudDraw.Text(ci, word, P(cx, r.y + r.height * 0.8), (int)(WORD_FS * u), WordColor(word), 1, 1, "semi");
            double tab = SCORE_CLOCK * 0.5 * u, outside = tab + (TAB_W + TAB_GAP) * u;
            double side = r.width * 0.5 - outside - 0.008 * u;
            if (counted && goal > 0)
            {
                double ty = r.y + (men ? (r.height - TAB_H * u) * 0.5 : 0.006 * u);
                ScoreTab(ci, Rc(cx - tab - TAB_W * u, ty, TAB_W * u, TAB_H * u), u, mine, BLUE_TAB);
                ScoreTab(ci, Rc(cx + tab, ty, TAB_W * u, TAB_H * u), u, theirs, ORANGE_TAB);
                double pitch = Math.Min(0.028 * u, side / goal);
                double h = Math.Min((men ? MEN_DROP : 0.031) * u, pitch * 1.25);
                double y = men ? r.y + 0.022 * u : ty + TAB_H * u * 0.5;
                bool weWon = breakState.On && breakState.Won == 1, theyWon = breakState.On && breakState.Won == -1;
                for (int k = 0; k < goal; k++)
                {
                    double dx = outside + pitch * (k + 0.5);
                    ScoreDrop(ci, P(cx - dx, y), h, k >= mine ? 0.0 : weWon && k == mine - 1 ? fresh : 1.0, HudDraw.BLUE);
                    ScoreDrop(ci, P(cx + dx, y), h, k >= theirs ? 0.0 : theyWon && k == theirs - 1 ? fresh : 1.0, HudDraw.ORANGE);
                }
            }
            if (men)
            {
                double y = r.yMax - 0.011 * u - MEN_H * u, wide = Math.Min(MEN_W * u, side);
                DrawMen(ci, cx - outside, -1.0, y, wide, u, ourMen, HudDraw.BLUE);
                DrawMen(ci, cx + outside, 1.0, y, wide, u, theirMen, HudDraw.ORANGE);
                return;
            }
            double lh = Math.Max(3.0, 0.006 * u), ly = r.yMax - lh - 0.004 * u;
            double li = tab, lw = r.width * 0.5 - li - 0.014 * u;        // (from beside the word under the clock to the plate's end)
            var track = new Color(1f, 1f, 1f, 0.14f);
            ci.DrawRect(Rc(cx - li - lw, ly, lw, lh), track);
            ci.DrawRect(Rc(cx + li, ly, lw, lh), track);
            if (hpMe > 0.0)
                ci.DrawRect(Rc(cx - li - lw * hpMe, ly, lw * hpMe, lh), HudDraw.BLUE);
            if (hpBot > 0.0)
                ci.DrawRect(Rc(cx + li, ly, lw * hpBot, lh), HudDraw.ORANGE);
        }

        /// The colour of the word under the clock: teal while the ground is dry, marigold once the water rises.
        static Color WordColor(string word)
        {
            if (ReferenceEquals(word, ScorePlate.RUN_IN))
                return UiKit.ACCENT_LINE;
            if (ReferenceEquals(word, ScorePlate.RISING) || ReferenceEquals(word, ScorePlate.FULL))
                return UiKit.GOLD;
            return UiColor.WithAlpha(UiKit.TEXT, 0.85f);
        }

        /// A side's rounds as a number on a tab of its colour.
        static void ScoreTab(ICanvas2D ci, Rect r, double u, int n, Color col)
        {
            HudDraw.CutPlate(ci, r, 0.008 * u, col);
            HudDraw.Text(ci, Num(n), r.center, (int)(TAB_FS * u), UiKit.TEXT, 1, 2, "number", PLATE_INK);
        }

        /// A side's men from `x0` outwards (`way` -1: to the left), `wide` in all: full while he stands, a marigold line round a
        /// piece while he is down, a shade of it once he is out; cream for a moment when he falls.
        static void DrawMen(ICanvas2D ci, double x0, double way, double y, double wide, double u, SidePieces men, Color col)
        {
            int n = men.Count;
            if (n == 0)
                return;
            double gap = MEN_GAP * u, w = (wide - gap * (n - 1)) / n, h = MEN_H * u, cut = h * 0.4, line = Math.Max(1.5, MEN_LINE * u);
            for (int i = 0; i < n; i++)
            {
                double at = x0 + way * i * (w + gap);
                Rect r = Rc(way < 0.0 ? at - w : at, y, w, h);
                if (men.Lit(i))
                    HudDraw.CutPlate(ci, r, cut, UiKit.TEXT);
                else if (men.Of(i) == SidePieces.DOWN)
                    HudDraw.CutEdge(ci, Rc(r.x + line * 0.5, r.y + line * 0.5, r.width - line, r.height - line), cut, UiKit.GOLD, line);
                else
                    HudDraw.CutPlate(ci, r, cut, men.Of(i) == SidePieces.UP ? col : MAN_OUT);
            }
        }

        /// One round's drop: an outline while it is to be won, full of its side's colour once it is.
        static void ScoreDrop(ICanvas2D ci, Vector2 c, double h, double level, Color col)
        {
            double line = Math.Max(1.2, h * 0.07);
            HudDraw.Drop(ci, c, h, level, col, level >= 1.0 ? col : A(UiKit.TEXT, 0.6), line);
        }

        /// The zone strip under the minimap (FLOOD IN m:ss / FLOOD RISING m:ss / FLOOD FULL): drawn in a DUO / SQUAD
        /// and in the HUD editor's preview; the 1 vs 1 shows none (its space stays reserved, the FPS line sits under it).
        void DrawZoneStrip(ICanvas2D ci, Vector2 vs)
        {
            GDict w = W("minimap");
            double o = Opacity(w);
            GRect2 mr = HudLayout.MinimapRect(w, Vs);
            double h = mr.size.x * HudLayout.STRIP_H;
            Rect r = Rc(mr.position.x, mr.position.y + mr.size.y + 2.0, mr.size.x, h);
            ci.DrawRect(r, A(PLATE_INK, o));
            string state = "FLOOD IN";
            Color said = Color.white;
            double left = 25.0;
            bool closed = false;
            if (arena != null && !editorMode)
            {
                string zs = arena.ZoneState;
                left = arena.ZoneNext();
                if (zs == "shrinking")
                {
                    state = ScorePlate.RISING;
                    said = UiKit.GOLD;
                }
                else if (zs == "closed")
                {
                    state = ScorePlate.FULL;
                    said = UiKit.BAD;
                    closed = true;
                }
                else if (arena.Stage() > 1)
                {
                    state = "NO FLOOD";                 // (a room without it: its time is on the strip above)
                    closed = true;
                }
            }
            HudDraw.Icon(ci, HudDraw.Tex("v_zone"), P(r.x + h * 0.55, r.center.y), P(h * 0.62, h * 0.62), new Color(1f, 1f, 1f, (float)(0.9 * o)));
            zoneParts.Clear();
            if (arena != null && !editorMode && arena.Practice)
            {
                zoneParts.Add(new TextPart("TRAINING", HudDraw.YELLOW));
                zoneParts.Add(new TextPart("  NO FLOOD", Color.white));
                closed = true;
            }
            else
            {
                zoneParts.Add(new TextPart(state, said));
            }
            if (!closed)
                zoneParts.Add(new TextPart(ZoneClock((long)Math.Ceiling(Math.Max(left, 0.0))), HudDraw.YELLOW));
            int fs = (int)(h * 0.56);
            double avail = r.width - h * 1.25;
            double tw = HudDraw.PartsWidth(ci, zoneParts, fs);
            if (tw > avail)
                fs = Math.Max(8, (int)(fs * avail / tw));
            HudDraw.TextParts(ci, zoneParts, P(r.x + h * 1.1, r.center.y), fs, 0, 0, "bold", o);
        }

        /// "  %d:%02d" % [s / 60, s % 60]
        static string ZoneClock(long s)
        {
            if (s < 0 || s >= ZoneClocks.Length)
                return GStr.Format("  %d:%02d", s / 60, s % 60);
            return ZoneClocks[s] ??= GStr.Format("  %d:%02d", s / 60, s % 60);
        }

        /// What the zone's warning says now, "" for nothing; `danger` = the player stands outside it.
        string ZoneWords(out bool danger)
        {
            danger = false;
            if (arena == null || editorMode || matchOver)
                return "";
            if (player != null && player.Alive && arena.Phase == 1 && arena.ZoneRadius < 200f && !arena.InZone(player.Position))
            {
                danger = true;
                return "GET OUT OF THE WATER!";
            }
            return arena.ZoneWarning ?? "";
        }

        /// The zone's warnings under the score bar ("FLOOD IN 7s" / "GET OUT OF THE WATER!").
        void DrawZoneBanner(ICanvas2D ci, Vector2 vs, double u)
        {
            string msg = ZoneWords(out bool danger);
            if (msg == "")
                return;
            int fs = (int)(0.028 * u);
            double tw = HudDraw.TextWidth(ci, msg, fs, "bold");
            double h = 0.05 * u;
            Rect r = Rc(vs.x * 0.5 - tw * 0.5 - h * 1.1, 0.105 * vs.y, tw + h * 1.6, h);
            WordPlate(ci, r.center.x, r.width * 0.5, r.y, h, 0.04 * u, PLATE);
            Vector2 ic = P(r.x + h * 0.75, r.center.y);
            tri[0] = ic + P(0.0, -h * 0.32);
            tri[1] = ic + P(h * 0.32, h * 0.26);
            tri[2] = ic + P(-h * 0.32, h * 0.26);
            // (outside it the sign blinks, on and off: its canvas rests in between)
            ci.DrawColoredPolygon(tri, !danger ? HudDraw.YELLOW : A(HudDraw.RED, Math.Sin(time * 9.0) >= 0.0 ? 1.0 : 0.55));
            HudDraw.Text(ci, "!", ic + P(0.0, h * 0.04), (int)(h * 0.42), new Color(0.1f, 0.07f, 0.02f), 1, 0, "bold");
            Color col = danger ? UiKit.BAD : Color.white;
            HudDraw.Text(ci, msg, P(ic.x + h * 0.6, r.center.y), fs, col, 0, 2, "bold");
        }

        /// The FPS line under the minimap's zone strip (setting show_fps).
        void DrawFps(ICanvas2D ci, Vector2 vs, double u)
        {
            GRect2 mr = HudLayout.MinimapRect(W("minimap"), Vs);
            long n = (long)Math.Round(fpsSmooth, MidpointRounding.AwayFromZero);
            string s = n >= 0 && n < FpsTexts.Length ? FpsTexts[n] ??= GV.Str(n) + " FPS" : GV.Str(n) + " FPS";
            HudDraw.Text(ci, s, P(mr.position.x, mr.position.y + mr.size.y + mr.size.x * HudLayout.STRIP_H + 0.035 * u),
                (int)(0.026 * u), new Color(0.6f, 1f, 0.6f), 0, 3, "bold");
        }
    }
}
