using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Save;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/settings_panel.gd (pin 19eeff1), the preview pages' rows and picture (SENSITIVITY, CONTROLS, INFORMATION:
    /// PREVIEW_TABS): a row of such a page (_prow, node "Row_&lt;id&gt;") is selected by a tap on it or by its control
    /// (its yellow outline); the picture left of the rows ("Preview") is the player's own screen, drawn: an empty hall with
    /// the HUD as they have it (DrawLayout), the row's button ringed in dashed yellow (or a drag on the right side for the
    /// camera's turn); the crosshair's row shows today's crosshair, large, the outline's a man with or without his line. Under it stands the row's line ("PreviewText":
    /// the value in yellow, then what it does); no words on the picture. Godot's pictures were photographs of its own hall
    /// and buttons.
    /// </summary>
    public sealed partial class SettingsPanel
    {
        /// <summary>preview_info's dictionary: what the picture and its text show for a row's current value (Spot, Value and
        /// Text; Cross is this game's own). A field Godot's dictionary does not have is null.</summary>
        public sealed class PreviewInfo
        {
            /// <summary>What is ringed: a button of the HUD (HudLayout's id), "center" (the crosshair), "top" (where an elimination's
            /// badge stands), "score" (the score's strip) or "feed" (the kill messages); "swipe" or "": the drag on the right side.</summary>
            public string Spot;
            /// <summary>The crosshair's row: today's crosshair of the gun in hand (PaintCross), open as while its player walks
            /// (true) or as it stays (false); null: no crosshair.</summary>
            public bool? Cross;
            /// <summary>The outline's row: a man in sight with the line round him (true) or without (false); null: no man.</summary>
            public bool? Line;
            /// <summary>The value, in yellow before the text ("" or null: none).</summary>
            public string Value;
            /// <summary>What the row's value does.</summary>
            public string Text;

            /// <summary>preview_info()'s {} (no row selected).</summary>
            internal static readonly PreviewInfo None = new PreviewInfo();

            public static PreviewInfo At(string spot, string value, string text) => new PreviewInfo { Spot = spot, Value = value, Text = text };

            public static PreviewInfo Crosshair(bool widens, string value, string text) =>
                new PreviewInfo { Spot = "center", Cross = widens, Value = value, Text = text };

            public static PreviewInfo Man(bool line, string value, string text) =>
                new PreviewInfo { Spot = "center", Line = line, Value = value, Text = text };
        }

        /// <summary>UI.ACCENT.to_html(false): the value's colour in the BBCode under the picture.</summary>
        static readonly string ACCENT_HTML = UiKit.ToHtml(UiKit.ACCENT).Substring(0, 6);

        /// <summary>The dark plate under the picture; the hall on it: its wall, its floor and the line between them.</summary>
        static readonly Color PREVIEW_BG = new Color(0.03f, 0.025f, 0.035f, 0.85f);
        static readonly Color HALL_WALL = new Color32(0x5B, 0x6B, 0x69, 0xFF), HALL_FLOOR = new Color32(0x45, 0x50, 0x50, 0xFF),
            HALL_EDGE = new Color32(0x37, 0x41, 0x42, 0xFF);
        /// <summary>The man of the outline's row, and the line round an enemy as a phone shows it (CharacterModel.OUTLINE_COLOR).</summary>
        static readonly Color MAN = new Color32(0x1B, 0x2B, 0x31, 0xFF);
        public static readonly Color MAN_LINE = new Color32(0xF2, 0xD0, 0x60, 0xFF);
        /// <summary>His body, legs, arms and gun: boxes from his middle, in heights of the picture (his head is a disc).</summary>
        static readonly Rect[] MAN_PARTS =
        {
            new Rect(-0.052f, -0.15f, 0.104f, 0.19f), new Rect(-0.05f, 0.03f, 0.043f, 0.22f), new Rect(0.008f, 0.03f, 0.043f, 0.22f),
            new Rect(-0.085f, -0.13f, 0.17f, 0.045f), new Rect(-0.15f, -0.1f, 0.14f, 0.026f),
        };

        readonly Dictionary<string, (UiPanel row, Func<PreviewInfo> info)> prows =
            new Dictionary<string, (UiPanel, Func<PreviewInfo>)>(StringComparer.Ordinal);
        readonly List<string> prowOrder = new List<string>();     // _prows' keys in the order they were added
        string sel = "";

        /// <summary>The selected preview row's id ("" none).</summary>
        public string Selected => sel;

        /// <summary>The page's preview rows in order (the first is selected when the page opens).</summary>
        public IReadOnlyList<string> PreviewRows => prowOrder;

        /// <summary>The preview row `id` ("Row_&lt;id&gt;"), or null.</summary>
        public UiPanel PreviewRow(string id) => prows.TryGetValue(id, out var p) ? p.row : null;

        /// <summary>_pic_h: the picture's height in a pane of `size` (the rest is its text).</summary>
        public static float PicH(Vector2 size) => Mathf.Max(size.y - PREVIEW_TEXT_H, 120f);

        /// <summary>The text's room under the picture: three lines.</summary>
        const float PREVIEW_TEXT_H = 90f;

        /// <summary>The pane's height at a width: a screen of 16 : 9 inside its edge of 4, and its text.</summary>
        static float PaneH(float w) => (w - 8f) * 9f / 16f + 8f + PREVIEW_TEXT_H;

        /// <summary>
        /// _prow: "A row of a preview page: only the title and the control (the help is under the picture). `info`
        /// returns what the picture shows for the row's current value. Tapping the row or using its control selects
        /// it." A tap selects it when the finger lifts, only if it moved less than the list's scroll dead zone (a drag
        /// that scrolls the page leaves the selection and the picture alone).
        /// </summary>
        UiPanel Prow(string id, string title, VisualElement control, Func<PreviewInfo> info)
        {
            var row = UiKit.PlateRow(title, control, "", 170f);
            row.name = "Row_" + id;
            row.AddThemeStyleboxOverride("panel", RowStyle(false));
            DarkSegments(control);
            if (!prows.ContainsKey(id))
                prowOrder.Add(id);
            prows[id] = (row, info);
            UiKit.OnTap(row, () => Select(id), 0);
            foreach (var b in control.Query<UiButton>().ToList())
                b.Pressed += () => Select(id);
            foreach (var s in control.Query<UiSlider>().ToList())
                s.ValueChanged += _ => Select(id);
            body.AddChild(row);
            return row;
        }

        /// <summary>_select: "Selects a preview row: its yellow outline, its picture and text."</summary>
        public void Select(string id)
        {
            if (!prows.TryGetValue(id, out var picked)) return;
            if (sel != id && prows.TryGetValue(sel, out var was))
                was.row.AddThemeStyleboxOverride("panel", RowStyle(false));
            sel = id;
            picked.row.AddThemeStyleboxOverride("panel", RowStyle(true));
            RefreshPreview();
        }

        /// <summary>preview_info: "What the picture and its text show now (the selected row's info for its current
        /// value)"; null when no row is selected.</summary>
        public PreviewInfo Info() => prows.TryGetValue(sel, out var p) ? p.info() : null;

        void RefreshPreview()
        {
            var inf = Info();
            if (inf == null)
            {
                desc.Text = "";
            }
            else
            {
                string v = inf.Value ?? "";
                desc.Text = (v != "" ? "[color=#" + ACCENT_HTML + "]" + v + "[/color]  " : "") + (inf.Text ?? "");
            }
            pane.QueueRedraw();
        }

        /// <summary>The match's crosshair for the gun `gun` at `c` (App/SettingsHooks: the HUD's own painter, which this assembly does
        /// not see), `u` as high as its screen, opened as by walking or as FIXED keeps it.</summary>
        public delegate void CrossPainter(ICanvas2D ci, Vector2 c, double u, string gun, bool widens);
        public static CrossPainter PaintCross;
        /// <summary>How much larger than in a match the crosshair's row shows it.</summary>
        const double CROSS_SCALE = 2.4;

        /// <summary>An empty hall: a wall and a floor in the game's quiet colours.</summary>
        static void DrawHall(ICanvas2D ci, Rect r)
        {
            float wall = r.height * 0.56f;
            ci.DrawRect(new Rect(r.x, r.y, r.width, wall), HALL_WALL);
            ci.DrawRect(new Rect(r.x, r.y + wall, r.width, r.height - wall), HALL_FLOOR);
            ci.DrawRect(new Rect(r.x, r.y + wall - 1f, r.width, 2f), HALL_EDGE);
        }

        /// <summary>A man who stands in the middle of the screen `r`; with `line` a thin line runs round him, as the match draws it: he once
        /// more behind himself, 2 px larger.</summary>
        static void DrawMan(ICanvas2D ci, Rect r, bool line)
        {
            float h = r.height;
            var head = r.center + new Vector2(0f, -0.19f * h);
            for (int pass = line ? 0 : 1; pass < 2; pass++)
            {
                float grow = pass == 0 ? 2f : 0f;
                Color c = pass == 0 ? MAN_LINE : MAN;
                foreach (Rect part in MAN_PARTS)
                    ci.DrawRect(new Rect(r.center.x + part.x * h - grow, r.center.y + part.y * h - grow, part.width * h + 2f * grow, part.height * h + 2f * grow), c);
                ci.DrawCircle(head, 0.042f * h + grow, c);
            }
        }

        /// <summary>Where `spot` is on the screen `r`, and how large: a button of the player's own layout, or a place of the HUD's
        /// that never moves.</summary>
        public static (Vector2 at, float radius) SpotOn(Rect r, string spot)
        {
            if (spot == "center")
                return (r.center, r.height * 0.05f);
            if (spot == "top")
                return (new Vector2(r.center.x, r.y + r.height * 0.2f), r.height * 0.06f);
            if (spot == "score")
                return (new Vector2(r.center.x, r.y + r.height * 0.06f), r.height * 0.045f);
            if (spot == "feed")
                return (new Vector2(r.center.x, r.y + r.height * 0.77f), r.height * 0.05f);
            GVec2 inset = HudLayout.Inset;              // (a picture has no camera cutout: HUD.DrawLayout)
            HudLayout.Inset = GVec2.ZERO;
            try
            {
                var vs = new GVec2(r.width, r.height);
                var w = (GDict)HudLayout.Current(Game.HudLayout)[spot];
                GVec2 c = HudLayout.Center(w, vs);
                return (r.position + new Vector2((float)c.x, (float)c.y), (float)HudLayout.Radius(w, vs));
            }
            finally
            {
                HudLayout.Inset = inset;
            }
        }

        /// <summary>clampf: `v` below `lo` is `lo`, above `hi` is `hi` (in that order, as Godot's).</summary>
        static double Clampd(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>
        /// _draw_preview: the preview picture on the pane's dark plate: the player's screen (DrawHall, DrawLayout), what the row
        /// changes ringed in dashed yellow; "swipe" draws a drag on the right side with the camera's turn arrows instead; the
        /// crosshair's row shows the crosshair alone, the outline's a man. No words on it: the line under it says it. Public for the tests, which draw
        /// it on a RecordingCanvas.
        /// </summary>
        public void DrawPreview(ICanvas2D ci)
        {
            var size = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, size), PREVIEW_BG);
            var box = new Rect(4f, 4f, size.x - 8f, PicH(size) - 8f);
            DrawHall(ci, box);
            var inf = Info() ?? PreviewInfo.None;
            string gun = GV.Str(Game.Settings.Get("last_pick"));
            if (inf.Cross.HasValue)
            {
                PaintCross?.Invoke(ci, box.center, CROSS_SCALE * box.height, gun, inf.Cross.Value);
                return;
            }
            if (inf.Line.HasValue)
                DrawMan(ci, box, inf.Line.Value);
            DrawLayout?.Invoke(ci, box);
            if (inf.Line.HasValue)
                return;
            string spotId = inf.Spot ?? "";
            if (spotId == "swipe" || spotId == "")
            {
                DrawSwipe(ci, box);
                return;
            }
            PaintCross?.Invoke(ci, box.center, box.height, gun, false);
            var (p, radius) = SpotOn(box, spotId);
            double r = radius + 6.0;
            const int n = 18;
            for (int i = 0; i < n; i++)
            {
                double a0 = Math.PI * 2.0 * i / n;
                ci.DrawArc(p, (float)r, (float)a0, (float)(a0 + Math.PI * 2.0 / n * 0.55), 6, UiKit.ACCENT, 3f, true);
            }
        }

        /// <summary>_draw_swipe: "A finger's drag on the right side (a white trail) and the camera's turn (two yellow
        /// arrows)."</summary>
        static void DrawSwipe(ICanvas2D ci, Rect box)
        {
            var c = box.position + box.size * new Vector2(0.62f, 0.42f);
            var trail = new Vector2[13];
            for (int i = 0; i < trail.Length; i++)
            {
                double t = i / 12.0;
                trail[i] = box.position + box.size * new Vector2((float)(0.86 - 0.22 * t), (float)(0.62 - 0.22 * t + 0.25 * t * (1.0 - t)));
            }
            ci.DrawPolyline(trail, new Color(1f, 1f, 1f, 0.85f), 4f, true);
            ci.DrawCircle(trail[0], 9f, new Color(1f, 1f, 1f, 0.6f));
            double rr = box.height * 0.2;
            foreach (double side in new[] { -1.0, 1.0 })
            {
                double a0 = Math.PI * 0.5 + side * 0.35;
                double a1 = Math.PI * 0.5 + side * 1.25;
                ci.DrawArc(c, (float)rr, (float)a0, (float)a1, 12, UiKit.ACCENT, 5f, true);
                var tip = c + new Vector2((float)Math.Cos(a1), (float)Math.Sin(a1)) * (float)rr;
                var dir = new Vector2((float)-Math.Sin(a1), (float)Math.Cos(a1)) * (float)side;
                var nrm = new Vector2(-dir.y, dir.x);
                ci.DrawColoredPolygon(new[] { tip + dir * 14f, tip + nrm * 9f, tip - nrm * 9f }, UiKit.ACCENT);
            }
        }
    }
}
