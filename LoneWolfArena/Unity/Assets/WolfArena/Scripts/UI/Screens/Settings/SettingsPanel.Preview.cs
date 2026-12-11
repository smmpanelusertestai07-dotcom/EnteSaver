using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/settings_panel.gd (pin 19eeff1), the preview pages' rows and picture (SENSITIVITY, CONTROLS, INFORMATION:
    /// PREVIEW_TABS): a row of such a page (_prow, node "Row_&lt;id&gt;") is selected by a tap on it or by its control
    /// (its yellow outline); the picture left of the rows ("Preview") shows our HUD screenshot cropped round the row's
    /// button, ringed in dashed yellow with a callout (or a drag on the right side for the camera's turn), and under it
    /// the row's line ("PreviewText": the value in yellow, then what it does). The pin's live preview (HIT FEEDBACK's
    /// _draw_live, live_numbers and the outlined fighter's 3D view) went with that page (the owner's decision of 4 Dec,
    /// settings_panel.gd 1.14).
    /// </summary>
    public sealed partial class SettingsPanel
    {
        /// <summary>preview_info's dictionary: what the picture and its text show for a row's current value (Pic,
        /// Spot, Callout, Value and Text). A field Godot's dictionary does not have is null.</summary>
        public sealed class PreviewInfo
        {
            /// <summary>The screenshot under PIC_DIR ("hud.png" when null).</summary>
            public string Pic;
            /// <summary>The button ringed (a key of SPOTS; "swipe" or "": the drag on the right side).</summary>
            public string Spot;
            /// <summary>The yellow words by the ring.</summary>
            public string Callout;
            /// <summary>The value, in yellow before the text ("" or null: none).</summary>
            public string Value;
            /// <summary>What the row's value does.</summary>
            public string Text;

            /// <summary>preview_info()'s {} (no row selected).</summary>
            internal static readonly PreviewInfo None = new PreviewInfo();

            public static PreviewInfo Picture(string pic, string spot, string callout, string value, string text) =>
                new PreviewInfo { Pic = pic, Spot = spot, Callout = callout, Value = value, Text = text };
        }

        /// <summary>UI.ACCENT.to_html(false): the value's colour in the BBCode under the picture.</summary>
        static readonly string ACCENT_HTML = UiKit.ToHtml(UiKit.ACCENT).Substring(0, 6);

        /// <summary>The spot a row without one is cropped round (no ring: the drag on the right side).</summary>
        static readonly (double x, double y, double r) NO_SPOT = (0.62, 0.5, 0.0);

        /// <summary>The dark plate under the picture, and a picture that is missing.</summary>
        static readonly Color PREVIEW_BG = new Color(0.03f, 0.025f, 0.035f, 0.85f);
        static readonly Color NO_PICTURE = new Color(0.12f, 0.1f, 0.13f);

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
        public static float PicH(Vector2 size) => Mathf.Max(size.y - 90f, 120f);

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

        /// <summary>
        /// _draw_preview: "The preview picture: our screenshot cropped around the row's button, the button ringed in
        /// dashed yellow with a yellow callout; "swipe" draws a drag on the right side with the camera's turn arrows
        /// instead." On the pane's dark plate. Public for the tests, which draw it on a RecordingCanvas.
        /// </summary>
        public void DrawPreview(ICanvas2D ci)
        {
            var size = ci.Size;
            float w = size.x;
            float ph = PicH(size);
            ci.DrawRect(new Rect(Vector2.zero, size), PREVIEW_BG);
            var box = new Rect(4f, 4f, w - 8f, ph - 4f);
            var inf = Info() ?? PreviewInfo.None;
            var tex = UiKit.Texture(PIC_DIR + (inf.Pic ?? "hud.png"));
            string spotId = inf.Spot ?? "";
            var spot = SPOTS.TryGetValue(spotId, out var at) ? at : NO_SPOT;
            if (tex == null)
            {
                ci.DrawRect(box, NO_PICTURE);
                return;
            }
            var ts = new Vector2(tex.width, tex.height);
            var crop = new Rect(Vector2.zero, ts);
            if ((double)ts.x / ts.y > (double)box.width / box.height)
            {
                crop.width = (float)((double)ts.y * box.width / box.height);
                crop.x = (float)Clampd(spot.x * ts.x - crop.width * 0.5, 0.0, (double)ts.x - crop.width);
            }
            else
            {
                crop.height = (float)((double)ts.x * box.height / box.width);
                crop.y = (float)Clampd(spot.y * ts.y - crop.height * 0.5, 0.0, (double)ts.y - crop.height);
            }
            ci.DrawTextureRectRegion(tex, box, crop, Color.white);
            double k = (double)box.width / crop.width;
            var p = box.position + (new Vector2((float)spot.x, (float)spot.y) * ts - crop.position) * (float)k;
            string callout = inf.Callout ?? "";
            if (spotId == "swipe" || spotId == "")
            {
                DrawSwipe(ci, box);
                if (callout != "")
                {
                    double cw = ci.StringWidth("bold", callout, 18);
                    Callout(ci, callout, new Vector2((float)(box.center.x - cw * 0.5), (float)(box.yMax - 22.0)));
                }
                return;
            }
            double r = spot.r * ts.y * k + 8.0;
            const int n = 18;
            for (int i = 0; i < n; i++)
            {
                double a0 = Math.PI * 2.0 * i / n;
                ci.DrawArc(p, (float)r, (float)a0, (float)(a0 + Math.PI * 2.0 / n * 0.55), 6, UiKit.ACCENT, 3f, true);
            }
            if (callout == "") return;
            double cw2 = ci.StringWidth("bold", callout, 18);
            var to = p.x > box.center.x ? new Vector2((float)(p.x - r - 10.0 - cw2), (float)(p.y + 6.0)) : new Vector2((float)(p.x + r + 10.0), (float)(p.y + 6.0));
            to.x = (float)Clampd(to.x, box.x + 6.0, box.xMax - cw2 - 6.0);
            if (to.x < p.x + r && to.x + cw2 > p.x - r)
                to.y = (float)(p.y > box.center.y ? p.y - r - 10.0 : p.y + r + 24.0);     // no room beside it: above or below
            to.y = (float)Clampd(to.y, box.y + 22.0, box.yMax - 8.0);
            Callout(ci, callout, to);
        }

        /// <summary>clampf: `v` below `lo` is `lo`, above `hi` is `hi` (in that order, as Godot's).</summary>
        static double Clampd(double v, double lo, double hi) => v < lo ? lo : v > hi ? hi : v;

        /// <summary>_callout: the words on a dark band, with a dark shadow, in bold 18 yellow.</summary>
        static void Callout(ICanvas2D ci, string text, Vector2 at)
        {
            double tw = ci.StringWidth("bold", text, 18);
            ci.DrawRect(new Rect(at.x - 6f, at.y - 19f, (float)(tw + 12.0), 26f), new Color(0f, 0f, 0f, 0.55f));
            ci.DrawString("bold", at + new Vector2(1.5f, 1.5f), text, HAlign.Left, -1f, 18, new Color(0f, 0f, 0f, 0.85f));
            ci.DrawString("bold", at, text, HAlign.Left, -1f, 18, UiKit.ACCENT);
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
