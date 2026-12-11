// scripts/lobby_buy.gd qr_texture (the coins lane's): the QR of a UPI order (POST /v1/buy's qr_svg, a base64 SVG the
// payment service's own page holds: server/src/pay.js) as pixels. Godot draws it with Image.load_svg_from_buffer
// (ThorVG, Godot 4.7.2); Unity has no SVG, so this draws the parts of SVG QR generators write the way that ThorVG
// does (checked against Godot's own pixels: Goldens/Coins, Tests/Server/Coins):
//   - the size: width and height (px, in, cm, mm, pt, pc; a percentage of the viewBox), else the viewBox's, else
//     the drawing's own bounds; the viewBox fitted by preserveAspectRatio (default xMidYMid meet); the picture
//     then stretched to its whole pixels (round(size x scale), at least 1, each way on its own);
//   - <svg> (a nested one as a group), <g>, <a>, <switch>, <defs>, <use> (href or xlink:href, x, y; a <symbol>'s
//     children), <rect> (rx, ry), <circle>, <ellipse>, <line>, <polyline>, <polygon>, <path> (every command);
//   - fill, stroke (butt ends, miter joins, stroke-miterlimit), stroke-width, fill-rule, fill-opacity,
//     stroke-opacity and opacity (a byte, as ThorVG keeps it; a group's in a layer of its own), color and
//     currentColor, display none, transform; colours #rgb, #rrggbb, rgb(), hsl(), the 147 SVG names, none,
//     currentColor, url() (no gradients: drawn as none); any other colour is black;
//   - presentation attributes, then a <style> sheet's rules (tag, .class, tag.class; a, b lists) in the sheet's
//     order, then the style attribute;
//   - edges anti-aliased (exact cover across, SUB samples down a pixel), except a shape that is one axis-aligned
//     rectangle (a <rect>, a 4-point <polygon>, a path of one closed 4-point subpath): its edges are rounded to
//     whole pixels, as ThorVG's fast track draws it (each module of a QR made of rects is sharp).
// Not drawn (no QR generator needs them): text, images, gradients, patterns, clips, masks, filters, markers, dashes.
// What the real generators' QRs need (their samples: Tests/Server/Coins and Goldens/Coins q_*): node-qrcode a
// viewBox alone and stroked paths; BaconQrCode nested <g> transforms and an evenodd <path>; chillerlan php-qrcode
// a viewBox, preserveAspectRatio, class, fill-opacity and relative h / v; endroid <defs> and <use xlink:href> at x,
// y; Godot's own sample <rect>s. The rest is here because the payment page's QR comes from a third party's
// generator, which may change: what ThorVG draws of it, the port draws too.
// Engine-free: Unity's Texture2D takes the pixels (UI/Screens/Coins).
// The ThorVG rules named below are ported from ThorVG (MIT, Copyright (c) 2020-2026 The ThorVG Project), as
// the Godot Engine 4.7.2 bundles it: Licences.txt holds the entry and its NOTICE.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace WolfArena.Server
{
    /// <summary>An SVG drawn: Width x Height pixels, RGBA8 (straight alpha, as Godot's Image FORMAT_RGBA8), the
    /// top row first.</summary>
    public sealed class QrImage
    {
        public int Width, Height;
        public byte[] Rgba;

        /// <summary>The pixel at (x, y) as 0xRRGGBBAA.</summary>
        public uint At(int x, int y)
        {
            int i = (y * Width + x) * 4;
            return ((uint)Rgba[i] << 24) | ((uint)Rgba[i + 1] << 16) | ((uint)Rgba[i + 2] << 8) | Rgba[i + 3];
        }
    }

    /// <summary>lobby_buy.gd qr_texture's pictures: QrSvg.FromBase64.</summary>
    public static class QrSvg
    {
        /// <summary>lobby_buy.gd QR_PX: the QR's side on the PAY page.</summary>
        public const double QR_PX = 300.0;
        /// <summary>Godot's ImageLoaderSVG: no side over this (the picture is fitted into it).</summary>
        public const int MAX_DIMENSION = 16384;
        /// <summary>The port's own limit: a picture of more pixels than this is not made (null), where Godot would
        /// try (a 0.1 scale of a huge SVG): a phone must not run out of memory over a broken answer.</summary>
        public const long MAX_PIXELS = 4096L * 4096L;
        /// <summary>Samples down each pixel row (the cover across a row is exact).</summary>
        public const int SUB = 4;

        /// <summary>
        /// qr_texture(svg_b64, side): the order's QR as a picture about `side` px wide, null when it does not load
        /// ("" or not base64, no &lt;svg&gt;): Marshalls.base64_to_raw, a probe at scale 1 for its width (the SVG's
        /// own width, rounded, at least 1), then the picture at clampf(side / that width, 0.1, 16.0).
        /// </summary>
        public static QrImage FromBase64(string svgB64, double side = QR_PX)
        {
            if (string.IsNullOrEmpty(svgB64))
                return null;
            byte[] raw;
            try
            {
                raw = Convert.FromBase64String(svgB64);
            }
            catch (FormatException)
            {
                return null;
            }
            Doc doc = raw.Length == 0 ? null : Parse(raw);
            if (doc == null)
                return null;
            double scale = Math.Min(Math.Max(side / Side(doc.W, 1f), 0.1), 16.0);
            return Draw(doc, (float)scale);
        }

        /// <summary>The picture's own size (ThorVG's picture size, before Godot rounds it); false when the bytes
        /// hold no &lt;svg&gt;.</summary>
        public static bool Size(byte[] svg, out double width, out double height)
        {
            width = height = 0.0;
            Doc doc = svg == null || svg.Length == 0 ? null : Parse(svg);
            if (doc == null)
                return false;
            width = doc.W;
            height = doc.H;
            return true;
        }

        /// <summary>Image.load_svg_from_buffer(svg, scale): the picture round(size x scale) px each way (at least 1),
        /// null when it does not load, the scale is 0 or less, or it would be too big (MAX_PIXELS).</summary>
        public static QrImage Render(byte[] svg, double scale)
        {
            if (!(scale >= 0.00001) || svg == null || svg.Length == 0)
                return null;
            Doc doc = Parse(svg);
            return doc == null ? null : Draw(doc, (float)scale);
        }

        /// <summary>Godot's side of a picture: MAX(1, round(size * scale)) in floats (C's round: halves away from
        /// zero), at most MAX_DIMENSION.</summary>
        static long Side(double size, float scale)
        {
            float v = (float)((float)size * scale);
            double r = Math.Round((double)v, MidpointRounding.AwayFromZero);
            if (!(r >= 1.0))
                return 1;
            return (long)Math.Min(r, MAX_DIMENSION);
        }

        static QrImage Draw(Doc doc, float scale)
        {
            long w = Side(doc.W, scale), h = Side(doc.H, scale);
            if (w * h > MAX_PIXELS)
                return null;
            var raster = new Raster((int)w, (int)h);
            if (!doc.Blank && doc.W > 0.0 && doc.H > 0.0)
            {
                // ThorVG's picture->size(w, h): the document stretched to the whole pixels, each way on its own
                var paint = new Painter(doc, raster);
                paint.Element(doc.Root, Matrix.Scale(w / doc.W, h / doc.H).Times(doc.View), Style.Initial, 0);
            }
            return raster.ToImage();
        }

        // ------------------------------------------------------------------ the document

        sealed class Node
        {
            public string Tag = "";
            public readonly Dictionary<string, string> Attr = new Dictionary<string, string>(StringComparer.Ordinal);
            public readonly List<Node> Kids = new List<Node>();
            public string Text = "";                 // a <style>'s sheet

            public string Get(string name) => Attr.TryGetValue(name, out string v) ? v : null;
        }

        sealed class Doc
        {
            public Node Root;
            public double W, H;                       // the picture's size
            public Matrix View = Matrix.Identity;     // the drawing onto (0, 0, W, H)
            public bool Blank;                        // a viewBox of no size: nothing is drawn
            public double GlobalW = 1.0, GlobalH = 1.0;   // what a percentage is of (the viewBox, else the size)
            public readonly Dictionary<string, Node> Ids = new Dictionary<string, Node>(StringComparer.Ordinal);
            public readonly List<KeyValuePair<string, string>> Rules = new List<KeyValuePair<string, string>>();   // selector -> declarations
        }

        const double FLOAT_EPSILON = 1.1920929e-7;

        static Doc Parse(byte[] svg)
        {
            // (bytes that are not UTF-8 stay in, as ThorVG reads them)
            Node root = Find(Xml.Read(Encoding.UTF8.GetString(svg)), "svg");
            if (root == null)
                return null;
            var doc = new Doc { Root = root };
            Collect(doc, root);
            double[] vb = Numbers(root.Get("viewBox"));
            bool hasVb = vb.Length >= 4 && vb[2] >= 0.0 && vb[3] >= 0.0;
            Dim(root.Get("width"), out int wKind, out double wv);
            Dim(root.Get("height"), out int hKind, out double hv);
            double vx, vy, vw, vh;
            if (hasVb)
            {
                vx = vb[0];
                vy = vb[1];
                vw = vb[2];
                vh = vb[3];
                doc.GlobalW = vw;
                doc.GlobalH = vh;
                doc.W = wKind == 1 ? wv : wKind == 2 ? vw * wv : vw;
                doc.H = hKind == 1 ? hv : hKind == 2 ? vh * hv : vh;
                doc.Blank = vw <= FLOAT_EPSILON || vh <= FLOAT_EPSILON;
            }
            else
            {
                if (wKind == 1)
                    doc.GlobalW = wv;
                if (hKind == 1)
                    doc.GlobalH = hv;
                // no viewBox: the drawing's bounds stand for it (and for the size it does not give)
                Box b = new Painter(doc, null).Bounds();
                if (wKind != 1 && hKind != 1)
                {
                    vx = b.X;
                    vy = b.Y;
                    vw = b.W;
                    vh = b.H;
                }
                else
                {
                    vx = vy = 0.0;
                    vw = wKind == 1 ? wv : b.W;
                    vh = hKind == 1 ? hv : b.H;
                }
                doc.W = wKind == 1 ? wv : (wKind == 2 ? wv : 1.0) * vw;
                doc.H = hKind == 1 ? hv : (hKind == 2 ? hv : 1.0) * vh;
            }
            if (doc.Blank)
                return doc;
            if (Math.Abs((float)doc.W - (float)vw) >= FLOAT_EPSILON || Math.Abs((float)doc.H - (float)vh) >= FLOAT_EPSILON)
            {
                if (!(vw > 0.0) || !(vh > 0.0))
                    doc.Blank = true;
                else
                    doc.View = Aspect(root.Get("preserveAspectRatio"), doc.W, doc.H, vx, vy, vw, vh);
            }
            else
            {
                // (the svg's own transform stays when no fitting takes its place; a viewBox's corner moves it)
                doc.View = Transform(root.Get("transform"));
                if (Math.Abs(vx) > FLOAT_EPSILON || Math.Abs(vy) > FLOAT_EPSILON)
                {
                    doc.View.E = -vx;
                    doc.View.F = -vy;
                }
            }
            return doc;
        }

        /// <summary>The first element named `tag` (depth first, in the document's order): ThorVG reads from the first
        /// &lt;svg&gt;. A loop, not a recursion: however deep a broken document nests, no stack runs out.</summary>
        static Node Find(Node n, string tag)
        {
            if (n == null)
                return null;
            var todo = new Stack<Node>();
            todo.Push(n);
            while (todo.Count > 0)
            {
                Node at = todo.Pop();
                if (LocalName(at.Tag) == tag)
                    return at;
                for (int i = at.Kids.Count - 1; i >= 0; i--)
                    todo.Push(at.Kids[i]);
            }
            return null;
        }

        /// <summary>The ids (for use) and the style sheets' rules, in the document's order (a loop, as Find).</summary>
        static void Collect(Doc doc, Node n)
        {
            var todo = new Stack<Node>();
            todo.Push(n);
            while (todo.Count > 0)
            {
                Node at = todo.Pop();
                string id = at.Get("id");
                if (!string.IsNullOrEmpty(id) && !doc.Ids.ContainsKey(id))
                    doc.Ids[id] = at;
                if (LocalName(at.Tag) == "style")
                    Css.Rules(at.Text, doc.Rules);
                for (int i = at.Kids.Count - 1; i >= 0; i--)
                    todo.Push(at.Kids[i]);
            }
        }

        /// <summary>The svg's width or height: kind 0 none, 1 a length (v px), 2 a percentage (v the fraction).</summary>
        static void Dim(string s, out int kind, out double v)
        {
            kind = 0;
            v = 0.0;
            if (s == null)
                return;
            v = Strtof(s);
            if (s.IndexOf('%') >= 0 && Unit(s) == 1.0)
            {
                kind = 2;
                v /= 100.0;
                return;
            }
            kind = 1;
            v *= Unit(s);
        }

        /// <summary>ThorVG's _calculateAspectRatioMatrix: the box (x, y, w, h) onto width x height as
        /// preserveAspectRatio says (none, xMinYMin .. xMaxYMax, then meet or slice).</summary>
        static Matrix Aspect(string par, double width, double height, double x, double y, double w, double h)
        {
            double sx = width / w, sy = height / h;
            string p = (par ?? "").Trim();
            if (p == "none")
                return new Matrix { A = sx, D = sy, E = -x * sx, F = -y * sy };
            string align = "xMidYMid";
            if (p.Length >= 8 && p[0] == 'x' && p[4] == 'Y')
            {
                align = p.Substring(0, 8);
                p = p.Substring(8).Trim();
            }
            double s = p == "slice" ? Math.Max(sx, sy) : Math.Min(sx, sy);
            double tx = x * s, ty = y * s, tw = w * s, th = h * s;
            if (align.StartsWith("xMid", StringComparison.Ordinal))
                tx -= (width - tw) * 0.5;
            else if (align.StartsWith("xMax", StringComparison.Ordinal))
                tx -= width - tw;
            if (align.EndsWith("YMid", StringComparison.Ordinal))
                ty -= (height - th) * 0.5;
            else if (align.EndsWith("YMax", StringComparison.Ordinal))
                ty -= height - th;
            return new Matrix { A = s, D = s, E = -tx, F = -ty };
        }

        static string LocalName(string tag)
        {
            int colon = tag.LastIndexOf(':');
            return colon >= 0 ? tag.Substring(colon + 1) : tag;
        }

        // ------------------------------------------------------------------ painting

        /// <summary>What an element is painted with (the inherited properties; opacity is not one of them).</summary>
        struct Style
        {
            public Paint Fill, Stroke, Color;
            public int FillA, StrokeA;           // fill-opacity and stroke-opacity, bytes
            public double StrokeWidth, MiterLimit;
            public bool EvenOdd;

            public static readonly Style Initial = new Style
            {
                Fill = Paint.Black, Stroke = Paint.None, Color = Paint.Black, FillA = 255, StrokeA = 255,
                StrokeWidth = 1.0, MiterLimit = 4.0,
            };
        }

        struct Paint
        {
            public bool On, Current;             // Current: currentColor
            public double R, G, B;

            public static readonly Paint None = new Paint();
            public static readonly Paint Black = new Paint { On = true };
        }

        struct Box
        {
            public double X, Y, W, H;
        }

        const int MAX_DEPTH = 32;                // nested groups and uses (a use of itself ends here)

        enum Axis
        {
            Across,
            Down,
            Other,
        }

        sealed class Painter
        {
            readonly Doc doc;
            Raster target;                       // null: measuring the bounds
            readonly List<List<Pt>> contours = new List<List<Pt>>();
            readonly HashSet<List<Pt>> open = new HashSet<List<Pt>>();      // contours a stroke leaves open
            double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;

            public Painter(Doc doc, Raster target)
            {
                this.doc = doc;
                this.target = target;
            }

            /// <summary>The bounds of every shape (their points, under their transforms; not the svg's own, no
            /// strokes): ThorVG's scene bounds, the size of an SVG that gives none.</summary>
            public Box Bounds()
            {
                Element(doc.Root, Matrix.Identity, Style.Initial, 0);
                if (minX > maxX)
                    return new Box();
                return new Box { X = minX, Y = minY, W = maxX - minX, H = maxY - minY };
            }

            public void Element(Node n, Matrix m, Style inherited, int depth)
            {
                if (depth > MAX_DEPTH)
                    return;
                string tag = LocalName(n.Tag);
                var props = Props(n);
                if (props.TryGetValue("display", out string display) && display.Trim() == "none")
                    return;
                Style st = Apply(inherited, props);
                int op = props.TryGetValue("opacity", out string ops) ? OpacityByte(ops) : 255;
                if (op == 0 && target != null)
                    return;
                if (depth > 0)
                    m = m.Times(Transform(props.TryGetValue("transform", out string tf) ? tf : null));
                switch (tag)
                {
                    case "svg":
                    case "g":
                    case "a":
                    case "switch":
                    {
                        Raster under = Begin(op);
                        foreach (Node k in n.Kids)
                            Element(k, m, st, depth + 1);
                        End(under, op);
                        return;
                    }
                    case "use":
                    {
                        string href = n.Get("href") ?? n.Get("xlink:href");
                        if (href == null || href.Length < 2 || href[0] != '#' || !doc.Ids.TryGetValue(href.Substring(1), out Node used))
                            return;
                        m = m.Times(Matrix.Translate(Len(n.Get("x"), Axis.Across), Len(n.Get("y"), Axis.Down)));
                        Raster under = Begin(op);
                        if (LocalName(used.Tag) == "symbol")
                        {
                            foreach (Node k in used.Kids)
                                Element(k, m, st, depth + 1);
                        }
                        else
                            Element(used, m, st, depth + 1);
                        End(under, op);
                        return;
                    }
                }
                contours.Clear();
                open.Clear();
                bool filled = Shape(tag, n);
                if (contours.Count == 0)
                    return;
                if (target == null)
                {
                    foreach (var c in contours)
                    {
                        foreach (Pt p in c)
                        {
                            Pt q = m.Apply(p);
                            minX = Math.Min(minX, q.X);
                            minY = Math.Min(minY, q.Y);
                            maxX = Math.Max(maxX, q.X);
                            maxY = Math.Max(maxY, q.Y);
                        }
                    }
                    return;
                }
                Paint fill = st.Fill.Current ? st.Color : st.Fill;
                Paint stroke = st.Stroke.Current ? st.Color : st.Stroke;
                bool hasFill = fill.On && filled && st.FillA > 0;
                bool hasStroke = stroke.On && st.StrokeWidth > 0.0 && st.StrokeA > 0;
                if (!hasFill && !hasStroke)
                    return;
                // a translucent shape with a fill and a stroke is drawn whole, then made translucent (a layer)
                bool both = op < 255 && hasFill && hasStroke;
                Raster below = both ? Begin(op) : null;
                double k2 = both ? 1.0 : op / 255.0;
                if (hasFill)
                {
                    var px = Moved(m);
                    if (contours.Count == 1 && contours[0].Count == 4 && !open.Contains(contours[0]) && Raster.AxisAligned(px[0]))
                        target.FillRect(px[0], fill, st.FillA / 255.0 * k2);
                    else
                        target.Fill(px, st.EvenOdd, fill, st.FillA / 255.0 * k2);
                }
                if (hasStroke)
                    target.Fill(Strokes(m, st.StrokeWidth, st.MiterLimit), false, stroke, st.StrokeA / 255.0 * k2);
                if (both)
                    End(below, op);
            }

            /// <summary>A translucent group (or shape) is drawn into a layer of its own: what is under the layer, or
            /// null when no layer is needed.</summary>
            Raster Begin(int op)
            {
                if (target == null || op >= 255)
                    return null;
                Raster under = target;
                target = new Raster(under.W, under.H);
                return under;
            }

            /// <summary>The layer Begin made, onto what was under it at opacity op.</summary>
            void End(Raster under, int op)
            {
                if (under == null)
                    return;
                under.Composite(target, op / 255.0);
                target = under;
            }

            /// <summary>The element's properties: its presentation attributes, then the sheet's rules that match
            /// it (in the sheet's order), then its style attribute.</summary>
            Dictionary<string, string> Props(Node n)
            {
                var p = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var kv in n.Attr)
                {
                    if (kv.Key != "style")
                        p[kv.Key] = kv.Value;
                }
                if (doc.Rules.Count > 0)
                {
                    string tag = LocalName(n.Tag);
                    string cls = n.Get("class");
                    var classes = new HashSet<string>(StringComparer.Ordinal);
                    if (cls != null)
                    {
                        foreach (string c in cls.Split(new[] { ' ', '\t', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
                            classes.Add(c);
                    }
                    foreach (var rule in doc.Rules)
                    {
                        if (Css.Matches(rule.Key, tag, classes))
                            Css.Declarations(rule.Value, p);
                    }
                }
                string style = n.Get("style");
                if (style != null)
                    Css.Declarations(style, p);
                return p;
            }

            Style Apply(Style st, Dictionary<string, string> p)
            {
                if (p.TryGetValue("color", out string c))
                    st.Color = TryColor(c.Trim(), out Paint pc) ? pc : Paint.Black;
                if (p.TryGetValue("fill", out string f))
                    st.Fill = ParsePaint(f);
                if (p.TryGetValue("stroke", out string s))
                    st.Stroke = ParsePaint(s);
                if (p.TryGetValue("fill-opacity", out string fo))
                    st.FillA = OpacityByte(fo);
                if (p.TryGetValue("stroke-opacity", out string so))
                    st.StrokeA = OpacityByte(so);
                if (p.TryGetValue("stroke-width", out string sw))
                    st.StrokeWidth = Len(sw, Axis.Across);
                if (p.TryGetValue("stroke-miterlimit", out string ml))
                {
                    double v = Strtof(ml);
                    if (v >= 0.0)
                        st.MiterLimit = v;
                }
                if (p.TryGetValue("fill-rule", out string fr))
                    st.EvenOdd = fr.Trim() == "evenodd";
                return st;
            }

            /// <summary>ThorVG's _toFloat: a length in user units, a percentage of the viewBox's width (Across),
            /// height (Down) or the larger of the two (Other); 0 when there is none.</summary>
            double Len(string s, Axis axis)
            {
                if (s == null)
                    return 0.0;
                double v = Strtof(s);
                double unit = Unit(s);
                if (unit != 1.0 || s.IndexOf('%') < 0)
                    return v * unit;
                double of = axis == Axis.Across ? doc.GlobalW : axis == Axis.Down ? doc.GlobalH : Math.Max(doc.GlobalW, doc.GlobalH);
                return v / 100.0 * of;
            }

            /// <summary>An element's outline into `contours` (user units), its open ones in `open` too; true when it
            /// is filled (a line is not; a polyline and an open subpath are filled as if closed, as SVG says).</summary>
            bool Shape(string tag, Node n)
            {
                switch (tag)
                {
                    case "rect":
                    {
                        double x = Len(n.Get("x"), Axis.Across), y = Len(n.Get("y"), Axis.Down);
                        double w = Len(n.Get("width"), Axis.Across), h = Len(n.Get("height"), Axis.Down);
                        if (!(w > 0.0) || !(h > 0.0))
                            return false;
                        double rx = Len(n.Get("rx"), Axis.Across), ry = Len(n.Get("ry"), Axis.Down);
                        if (n.Get("rx") == null)
                            rx = ry;
                        if (n.Get("ry") == null)
                            ry = rx;
                        rx = Math.Min(Math.Max(rx, 0.0), w * 0.5);
                        ry = Math.Min(Math.Max(ry, 0.0), h * 0.5);
                        var c = new List<Pt>();
                        if (rx > 0.0 && ry > 0.0)
                        {
                            Corner(c, x + w - rx, y + ry, rx, ry, -90.0);
                            Corner(c, x + w - rx, y + h - ry, rx, ry, 0.0);
                            Corner(c, x + rx, y + h - ry, rx, ry, 90.0);
                            Corner(c, x + rx, y + ry, rx, ry, 180.0);
                        }
                        else
                        {
                            c.Add(new Pt(x, y));
                            c.Add(new Pt(x + w, y));
                            c.Add(new Pt(x + w, y + h));
                            c.Add(new Pt(x, y + h));
                        }
                        contours.Add(c);
                        return true;
                    }
                    case "circle":
                    case "ellipse":
                    {
                        double cx = Len(n.Get("cx"), Axis.Across), cy = Len(n.Get("cy"), Axis.Down);
                        double rx = tag == "circle" ? Len(n.Get("r"), Axis.Other) : Len(n.Get("rx"), Axis.Across);
                        double ry = tag == "circle" ? rx : Len(n.Get("ry"), Axis.Down);
                        if (!(rx > 0.0) || !(ry > 0.0))
                            return false;
                        var c = new List<Pt>();
                        const int steps = 64;
                        for (int i = 0; i < steps; i++)
                        {
                            double a = Math.PI * 2.0 * i / steps;
                            c.Add(new Pt(cx + rx * Math.Cos(a), cy + ry * Math.Sin(a)));
                        }
                        contours.Add(c);
                        return true;
                    }
                    case "line":
                    {
                        var c = new List<Pt>
                        {
                            new Pt(Len(n.Get("x1"), Axis.Across), Len(n.Get("y1"), Axis.Down)),
                            new Pt(Len(n.Get("x2"), Axis.Across), Len(n.Get("y2"), Axis.Down)),
                        };
                        contours.Add(c);
                        open.Add(c);
                        return false;
                    }
                    case "polyline":
                    case "polygon":
                    {
                        double[] v = Numbers(n.Get("points"));
                        var c = new List<Pt>();
                        for (int i = 0; i + 1 < v.Length; i += 2)
                            c.Add(new Pt(v[i], v[i + 1]));
                        if (c.Count < 2)
                            return false;
                        contours.Add(c);
                        if (tag == "polyline")
                            open.Add(c);
                        return true;
                    }
                    case "path":
                        PathData.Read(n.Get("d") ?? "", contours, open);
                        return true;
                }
                return false;
            }

            static void Corner(List<Pt> c, double cx, double cy, double rx, double ry, double fromDeg)
            {
                const int steps = 8;
                for (int i = 0; i <= steps; i++)
                {
                    double a = (fromDeg + 90.0 * i / steps) * Math.PI / 180.0;
                    c.Add(new Pt(cx + rx * Math.Cos(a), cy + ry * Math.Sin(a)));
                }
            }

            List<List<Pt>> Moved(Matrix m)
            {
                var output = new List<List<Pt>>(contours.Count);
                foreach (var c in contours)
                {
                    var o = new List<Pt>(c.Count);
                    foreach (Pt p in c)
                        o.Add(m.Apply(p));
                    output.Add(o);
                }
                return output;
            }

            /// <summary>A stroke `w` wide along each contour, in pixels: each segment a quad (butt ends, SVG's
            /// default), each joint its miter (a bevel past the miter limit), all turned one way so that nonzero
            /// filling makes their union.</summary>
            List<List<Pt>> Strokes(Matrix m, double w, double miterLimit)
            {
                var output = new List<List<Pt>>();
                double h = w * 0.5;
                foreach (var raw in contours)
                {
                    // (a point that repeats the one before has no direction)
                    var c = new List<Pt>(raw.Count);
                    foreach (Pt p in raw)
                    {
                        if (c.Count == 0 || p.X != c[c.Count - 1].X || p.Y != c[c.Count - 1].Y)
                            c.Add(p);
                    }
                    bool closed = !open.Contains(raw);
                    if (closed && c.Count > 1 && c[0].X == c[c.Count - 1].X && c[0].Y == c[c.Count - 1].Y)
                        c.RemoveAt(c.Count - 1);
                    int n = c.Count;
                    if (n < 2)
                        continue;
                    int segs = closed ? n : n - 1;
                    for (int i = 0; i < segs; i++)
                    {
                        Pt a = c[i], b = c[(i + 1) % n];
                        Pt d = Direction(a, b);
                        double nx = -d.Y * h, ny = d.X * h;
                        output.Add(OneWay(new List<Pt>
                        {
                            m.Apply(new Pt(a.X + nx, a.Y + ny)), m.Apply(new Pt(b.X + nx, b.Y + ny)),
                            m.Apply(new Pt(b.X - nx, b.Y - ny)), m.Apply(new Pt(a.X - nx, a.Y - ny)),
                        }));
                    }
                    for (int i = closed ? 0 : 1; i < (closed ? n : n - 1); i++)
                    {
                        Pt p = c[i];
                        Pt d1 = Direction(c[(i - 1 + n) % n], p), d2 = Direction(p, c[(i + 1) % n]);
                        double cross = d1.X * d2.Y - d1.Y * d2.X, dot = d1.X * d2.X + d1.Y * d2.Y;
                        if (Math.Abs(cross) < 1e-12)
                            continue;                                  // straight on, or straight back
                        double s = cross > 0.0 ? -h : h;               // the outer side
                        var join = new List<Pt> { m.Apply(p), m.Apply(new Pt(p.X - d1.Y * s, p.Y + d1.X * s)) };
                        if (1.0 / Math.Sqrt((1.0 + dot) * 0.5) <= miterLimit)
                        {
                            // the outer edges meet at p + s (n1 + n2) / (1 + d1.d2)
                            double k = s / (1.0 + dot);
                            join.Add(m.Apply(new Pt(p.X - (d1.Y + d2.Y) * k, p.Y + (d1.X + d2.X) * k)));
                        }
                        join.Add(m.Apply(new Pt(p.X - d2.Y * s, p.Y + d2.X * s)));
                        output.Add(OneWay(join));
                    }
                }
                return output;
            }

            static Pt Direction(Pt a, Pt b)
            {
                double dx = b.X - a.X, dy = b.Y - a.Y, len = Math.Sqrt(dx * dx + dy * dy);
                return len > 0.0 ? new Pt(dx / len, dy / len) : new Pt(0.0, 0.0);
            }

            /// <summary>The contour turned so its area is positive (the union of a stroke's parts under nonzero).</summary>
            static List<Pt> OneWay(List<Pt> c)
            {
                double area = 0.0;
                for (int i = 0; i < c.Count; i++)
                {
                    Pt a = c[i], b = c[(i + 1) % c.Count];
                    area += a.X * b.Y - b.X * a.Y;
                }
                if (area < 0.0)
                    c.Reverse();
                return c;
            }
        }

        // ------------------------------------------------------------------ the raster

        /// <summary>The picture being drawn: premultiplied RGBA floats; each shape's cover is worked out row by row
        /// (exact across, SUB samples down), then painted over what is there ("source over").</summary>
        sealed class Raster
        {
            public readonly int W, H;
            readonly float[] px;                 // premultiplied r, g, b, a
            float[] cover = new float[0];

            public Raster(int w, int h)
            {
                W = w;
                H = h;
                px = new float[w * h * 4];
            }

            struct Edge
            {
                public double X0, Y0, X1, Y1;
                public int Dir;
            }

            readonly List<Edge> edges = new List<Edge>();
            readonly List<KeyValuePair<double, int>> hits = new List<KeyValuePair<double, int>>();
            static readonly Comparison<KeyValuePair<double, int>> ByX = (a, b) => a.Key.CompareTo(b.Key);

            /// <summary>ThorVG's coordinates: 26.6 fixed point, cut toward zero from floats.</summary>
            static long Fixed(double v) => (long)(float)((float)v * 64f);

            /// <summary>ThorVG's fast track: the 4 points (in pixels) make a rectangle with sides along the axes.</summary>
            public static bool AxisAligned(List<Pt> c)
            {
                long x1 = Fixed(c[0].X), y1 = Fixed(c[0].Y), x2 = Fixed(c[1].X), y2 = Fixed(c[1].Y);
                long x3 = Fixed(c[2].X), y3 = Fixed(c[2].Y), x4 = Fixed(c[3].X), y4 = Fixed(c[3].Y);
                // a = (x1, y3), b = (x3, y1): pt2 == a and pt4 == b, or pt2 == b and pt4 == a
                return (x2 == x1 && y2 == y3 && x4 == x3 && y4 == y1) || (x2 == x3 && y2 == y1 && x4 == x1 && y4 == y3);
            }

            /// <summary>round(v / 64.0f): a fixed point coordinate to a whole pixel, halves away from zero.</summary>
            static int Whole(long fixedV)
            {
                double r = Math.Round((double)(float)(fixedV / 64f), MidpointRounding.AwayFromZero);
                return (int)Math.Max(-1e9, Math.Min(1e9, r));
            }

            /// <summary>An axis-aligned rectangle as ThorVG's fast track draws it: no anti-aliasing, its edges rounded
            /// to whole pixels.</summary>
            public void FillRect(List<Pt> c, Paint paint, double alpha)
            {
                long fx0 = long.MaxValue, fy0 = long.MaxValue, fx1 = long.MinValue, fy1 = long.MinValue;
                foreach (Pt p in c)
                {
                    long fx = Fixed(p.X), fy = Fixed(p.Y);
                    fx0 = Math.Min(fx0, fx);
                    fx1 = Math.Max(fx1, fx);
                    fy0 = Math.Min(fy0, fy);
                    fy1 = Math.Max(fy1, fy);
                }
                int x0 = Math.Max(0, Whole(fx0)), x1 = Math.Min(W, Whole(fx1));
                int y0 = Math.Max(0, Whole(fy0)), y1 = Math.Min(H, Whole(fy1));
                float a = (float)Math.Min(Math.Max(alpha, 0.0), 1.0);
                for (int y = y0; y < y1; y++)
                {
                    for (int x = x0; x < x1; x++)
                        Over(y * W + x, paint, a);
                }
            }

            void Over(int at, Paint paint, float sa)
            {
                int i = at * 4;
                float keep = 1f - sa;
                px[i] = (float)paint.R * sa + px[i] * keep;
                px[i + 1] = (float)paint.G * sa + px[i + 1] * keep;
                px[i + 2] = (float)paint.B * sa + px[i + 2] * keep;
                px[i + 3] = sa + px[i + 3] * keep;
            }

            /// <summary>A layer onto this one at an opacity.</summary>
            public void Composite(Raster layer, double opacity)
            {
                float k = (float)opacity;
                for (int i = 0; i < px.Length; i += 4)
                {
                    float sa = layer.px[i + 3] * k;
                    if (sa <= 0f)
                        continue;
                    float keep = 1f - sa;
                    px[i] = layer.px[i] * k + px[i] * keep;
                    px[i + 1] = layer.px[i + 1] * k + px[i + 1] * keep;
                    px[i + 2] = layer.px[i + 2] * k + px[i + 2] * keep;
                    px[i + 3] = sa + px[i + 3] * keep;
                }
            }

            public void Fill(List<List<Pt>> contours, bool evenOdd, Paint paint, double alpha)
            {
                if (!(alpha > 0.0))
                    return;
                edges.Clear();
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                foreach (var c in contours)
                {
                    for (int i = 0; i < c.Count; i++)
                    {
                        Pt p = c[i], q = c[(i + 1) % c.Count];
                        if (double.IsNaN(p.X) || double.IsNaN(p.Y) || double.IsInfinity(p.X) || double.IsInfinity(p.Y))
                            return;
                        minX = Math.Min(minX, p.X);
                        maxX = Math.Max(maxX, p.X);
                        minY = Math.Min(minY, p.Y);
                        maxY = Math.Max(maxY, p.Y);
                        if (p.Y == q.Y)
                            continue;
                        edges.Add(p.Y < q.Y ? new Edge { X0 = p.X, Y0 = p.Y, X1 = q.X, Y1 = q.Y, Dir = 1 }
                            : new Edge { X0 = q.X, Y0 = q.Y, X1 = p.X, Y1 = p.Y, Dir = -1 });
                    }
                }
                if (edges.Count == 0)
                    return;
                int y0 = (int)Math.Max(0.0, Math.Floor(minY)), y1 = (int)Math.Min(H, Math.Ceiling(maxY));
                int x0 = (int)Math.Max(0.0, Math.Floor(minX)), x1 = (int)Math.Min(W, Math.Ceiling(maxX));
                if (y0 >= y1 || x0 >= x1)
                    return;
                // the edges of each row (by their rows)
                var rows = new List<int>[y1 - y0];
                for (int e = 0; e < edges.Count; e++)
                {
                    int from = Math.Max(y0, (int)Math.Floor(edges[e].Y0)), to = Math.Min(y1, (int)Math.Ceiling(edges[e].Y1));
                    for (int y = from; y < to; y++)
                        (rows[y - y0] ??= new List<int>()).Add(e);
                }
                if (cover.Length < W + 2)
                    cover = new float[W + 2];
                float a = (float)Math.Min(alpha, 1.0);
                for (int y = y0; y < y1; y++)
                {
                    var list = rows[y - y0];
                    if (list == null)
                        continue;
                    Array.Clear(cover, 0, W + 2);
                    for (int s = 0; s < SUB; s++)
                    {
                        double sy = y + (s + 0.5) / SUB;
                        hits.Clear();
                        foreach (int e in list)
                        {
                            Edge ed = edges[e];
                            if (sy < ed.Y0 || sy >= ed.Y1)
                                continue;
                            hits.Add(new KeyValuePair<double, int>(ed.X0 + (sy - ed.Y0) * (ed.X1 - ed.X0) / (ed.Y1 - ed.Y0), ed.Dir));
                        }
                        if (hits.Count < 2)
                            continue;
                        hits.Sort(ByX);
                        int wind = 0;
                        for (int i = 0; i + 1 < hits.Count; i++)
                        {
                            wind += hits[i].Value;
                            bool inside = evenOdd ? (wind & 1) != 0 : wind != 0;
                            if (inside)
                                Span(hits[i].Key, hits[i + 1].Key, x0, x1);
                        }
                    }
                    for (int x = x0; x < x1; x++)
                    {
                        float c = cover[x];
                        if (c > 0f)
                            Over(y * W + x, paint, a * Math.Min(c, 1f));
                    }
                }
            }

            /// <summary>One sample row's inside from xa to xb: each pixel gets the part of it covered, over SUB.</summary>
            void Span(double xa, double xb, int x0, int x1)
            {
                if (xa < x0)
                    xa = x0;
                if (xb > x1)
                    xb = x1;
                if (!(xb > xa))
                    return;
                int first = (int)Math.Floor(xa), last = (int)Math.Ceiling(xb) - 1;
                for (int x = first; x <= last; x++)
                {
                    double part = Math.Min(xb, x + 1.0) - Math.Max(xa, x);
                    if (part > 0.0)
                        cover[x] += (float)(part / SUB);
                }
            }

            public QrImage ToImage()
            {
                var rgba = new byte[W * H * 4];
                for (int i = 0; i < W * H; i++)
                {
                    float a = px[i * 4 + 3];
                    if (a <= 0f)
                        continue;
                    rgba[i * 4] = Byte(px[i * 4] / a);
                    rgba[i * 4 + 1] = Byte(px[i * 4 + 1] / a);
                    rgba[i * 4 + 2] = Byte(px[i * 4 + 2] / a);
                    rgba[i * 4 + 3] = Byte(a);
                }
                return new QrImage { Width = W, Height = H, Rgba = rgba };
            }

            static byte Byte(float v) => (byte)Math.Round(Math.Min(Math.Max(v, 0f), 1f) * 255f, MidpointRounding.AwayFromZero);
        }

        // ------------------------------------------------------------------ geometry

        struct Pt
        {
            public double X, Y;

            public Pt(double x, double y)
            {
                X = x;
                Y = y;
            }
        }

        /// <summary>An affine transform: x' = A x + C y + E, y' = B x + D y + F (SVG's matrix(a b c d e f)).</summary>
        struct Matrix
        {
            public double A, B, C, D, E, F;

            public static readonly Matrix Identity = new Matrix { A = 1.0, D = 1.0 };

            public static Matrix Translate(double x, double y) => new Matrix { A = 1.0, D = 1.0, E = x, F = y };

            public static Matrix Scale(double x, double y) => new Matrix { A = x, D = y };

            public static Matrix Rotate(double deg)
            {
                double r = deg * Math.PI / 180.0, c = Math.Cos(r), s = Math.Sin(r);
                return new Matrix { A = c, B = s, C = -s, D = c };
            }

            /// <summary>This transform after `o` (o's points are moved by o first).</summary>
            public Matrix Times(Matrix o) => new Matrix
            {
                A = A * o.A + C * o.B, B = B * o.A + D * o.B,
                C = A * o.C + C * o.D, D = B * o.C + D * o.D,
                E = A * o.E + C * o.F + E, F = B * o.E + D * o.F + F,
            };

            public Pt Apply(Pt p) => new Pt(A * p.X + C * p.Y + E, B * p.X + D * p.Y + F);
        }

        /// <summary>A transform attribute: matrix, translate, scale, rotate, skewX, skewY, in order (a part it cannot
        /// read ends it).</summary>
        static Matrix Transform(string t)
        {
            var m = Matrix.Identity;
            if (string.IsNullOrEmpty(t))
                return m;
            int i = 0;
            while (i < t.Length)
            {
                while (i < t.Length && (char.IsWhiteSpace(t[i]) || t[i] == ','))
                    i++;
                int nameStart = i;
                while (i < t.Length && char.IsLetter(t[i]))
                    i++;
                string name = t.Substring(nameStart, i - nameStart);
                while (i < t.Length && char.IsWhiteSpace(t[i]))
                    i++;
                if (name.Length == 0 || i >= t.Length || t[i] != '(')
                    break;
                int close = t.IndexOf(')', i);
                if (close < 0)
                    break;
                double[] v = Numbers(t.Substring(i + 1, close - i - 1));
                i = close + 1;
                switch (name)
                {
                    case "matrix":
                        if (v.Length == 6)
                            m = m.Times(new Matrix { A = v[0], B = v[1], C = v[2], D = v[3], E = v[4], F = v[5] });
                        break;
                    case "translate":
                        if (v.Length >= 1)
                            m = m.Times(Matrix.Translate(v[0], v.Length >= 2 ? v[1] : 0.0));
                        break;
                    case "scale":
                        if (v.Length >= 1)
                            m = m.Times(Matrix.Scale(v[0], v.Length >= 2 ? v[1] : v[0]));
                        break;
                    case "rotate":
                        if (v.Length == 1)
                            m = m.Times(Matrix.Rotate(v[0]));
                        else if (v.Length == 3)
                            m = m.Times(Matrix.Translate(v[1], v[2])).Times(Matrix.Rotate(v[0])).Times(Matrix.Translate(-v[1], -v[2]));
                        break;
                    case "skewX":
                        if (v.Length == 1)
                            m = m.Times(new Matrix { A = 1.0, D = 1.0, C = Math.Tan(v[0] * Math.PI / 180.0) });
                        break;
                    case "skewY":
                        if (v.Length == 1)
                            m = m.Times(new Matrix { A = 1.0, D = 1.0, B = Math.Tan(v[0] * Math.PI / 180.0) });
                        break;
                }
            }
            return m;
        }

        // ------------------------------------------------------------------ numbers, lengths, opacities, colours

        /// <summary>The numbers in a list ("0 0 29 29", "1,2 3-4", "1e2.5"), as SVG writes them.</summary>
        static double[] Numbers(string s)
        {
            var output = new List<double>();
            if (s == null)
                return output.ToArray();
            int i = 0;
            while (true)
            {
                while (i < s.Length && (char.IsWhiteSpace(s[i]) || s[i] == ','))
                    i++;
                if (i >= s.Length || !NumberAt(s, ref i, out double v))
                    break;
                output.Add(v);
            }
            return output.ToArray();
        }

        /// <summary>The number at s[i] (sign, digits, a point, an exponent), i moved past it; false when none.</summary>
        static bool NumberAt(string s, ref int i, out double v)
        {
            v = 0.0;
            int start = i;
            if (i < s.Length && (s[i] == '+' || s[i] == '-'))
                i++;
            int digits = 0;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9')
            {
                i++;
                digits++;
            }
            if (i < s.Length && s[i] == '.')
            {
                i++;
                while (i < s.Length && s[i] >= '0' && s[i] <= '9')
                {
                    i++;
                    digits++;
                }
            }
            if (digits == 0)
            {
                i = start;
                return false;
            }
            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                int e = i + 1;
                if (e < s.Length && (s[e] == '+' || s[e] == '-'))
                    e++;
                if (e < s.Length && s[e] >= '0' && s[e] <= '9')
                {
                    while (e < s.Length && s[e] >= '0' && s[e] <= '9')
                        e++;
                    i = e;
                }
            }
            if (!double.TryParse(s.Substring(start, i - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsInfinity(v))
            {
                v = 0.0;
                return false;
            }
            return true;
        }

        /// <summary>strtof: the number a value starts with (after spaces), 0 when none.</summary>
        static double Strtof(string s)
        {
            int i = 0;
            while (i < s.Length && char.IsWhiteSpace(s[i]))
                i++;
            return NumberAt(s, ref i, out double v) ? v : 0.0;
        }

        /// <summary>ThorVG's units (the first it finds in the value: cm, mm, pt, pc, in; 96 px an inch); 1 for px,
        /// none and the rest.</summary>
        static double Unit(string s)
        {
            if (s.IndexOf("cm", StringComparison.Ordinal) >= 0)
                return 37.79528;
            if (s.IndexOf("mm", StringComparison.Ordinal) >= 0)
                return 3.779528;
            if (s.IndexOf("pt", StringComparison.Ordinal) >= 0)
                return 1.333333;
            if (s.IndexOf("pc", StringComparison.Ordinal) >= 0)
                return 16.0;
            if (s.IndexOf("in", StringComparison.Ordinal) >= 0)
                return 96.0;
            return 1.0;
        }

        /// <summary>ThorVG's _toOpacity: a number (0..1) or a percentage as a byte, wrapped as C wraps it into a
        /// uint8_t (2 is 254); 255 for anything else.</summary>
        static int OpacityByte(string s)
        {
            string t = s.Trim();
            int i = 0;
            if (!NumberAt(t, ref i, out double v))
                return 255;
            float f;
            if (i == t.Length)
                f = (float)((float)v * 255f);
            else if (t[i] == '%' && i + 1 == t.Length)
                f = (float)((float)v * 2.55f);
            else
                return 255;
            return (int)((long)Math.Round((double)f, MidpointRounding.ToEven) & 0xff);
        }

        /// <summary>A fill or stroke: none, currentColor, a colour; url() is none (no gradients here); anything else
        /// is black (as ThorVG paints a colour it cannot read).</summary>
        static Paint ParsePaint(string v)
        {
            string t = v.Trim();
            if (t == "none")
                return Paint.None;
            if (t == "currentColor")
                return new Paint { On = true, Current = true };
            if (TryColor(t, out Paint p))
                return p;
            if (t.StartsWith("url", StringComparison.Ordinal))
                return Paint.None;
            return Paint.Black;
        }

        /// <summary>ThorVG's _toColor: #rgb, #rrggbb, rgb(r, g, b) (numbers or percentages, commas), hsl(h, s%, l%),
        /// the SVG colour names (any case).</summary>
        static bool TryColor(string t, out Paint p)
        {
            p = Paint.Black;
            if (t.Length == 4 && t[0] == '#' && IsHex(t, 1, 3))
            {
                p = Rgb(HexDigit(t[1]) * 17, HexDigit(t[2]) * 17, HexDigit(t[3]) * 17);
                return true;
            }
            if (t.Length == 7 && t[0] == '#' && IsHex(t, 1, 6))
            {
                p = Rgb(HexDigit(t[1]) * 16 + HexDigit(t[2]), HexDigit(t[3]) * 16 + HexDigit(t[4]), HexDigit(t[5]) * 16 + HexDigit(t[6]));
                return true;
            }
            string low = AsciiLower(t);
            if (low.Length >= 10 && low.StartsWith("rgb(", StringComparison.Ordinal) && low[low.Length - 1] == ')')
            {
                string[] parts = low.Substring(4, low.Length - 5).Split(',');
                if (parts.Length != 3)
                    return false;
                var c = new int[3];
                for (int k = 0; k < 3; k++)
                {
                    string part = parts[k].Trim();
                    bool pct = part.EndsWith("%", StringComparison.Ordinal);
                    if (pct)
                        part = part.Substring(0, part.Length - 1).Trim();
                    int i = 0;
                    if (!NumberAt(part, ref i, out double n) || i != part.Length)
                        return false;
                    double r = pct ? 255.0 * n / 100.0 : n;
                    if (r < 0.0 || r > 255.0)
                        return false;
                    c[k] = (int)Math.Round(r, MidpointRounding.ToEven);
                }
                p = Rgb(c[0], c[1], c[2]);
                return true;
            }
            if (low.Length >= 10 && low.StartsWith("hsl(", StringComparison.Ordinal) && low[low.Length - 1] == ')')
            {
                string[] parts = low.Substring(4, low.Length - 5).Split(',');
                if (parts.Length != 3 || !parts[1].Trim().EndsWith("%", StringComparison.Ordinal) || !parts[2].Trim().EndsWith("%", StringComparison.Ordinal))
                    return false;
                double h = (long)Strtof(parts[0]) % 360, s = Strtof(parts[1]) / 100.0, l = Strtof(parts[2]) / 100.0;
                p = Hsl(h, s, l);
                return true;
            }
            if (Named.TryGetValue(low, out uint rgb))
            {
                p = Rgb((int)(rgb >> 16 & 255), (int)(rgb >> 8 & 255), (int)(rgb & 255));
                return true;
            }
            return false;
        }

        static Paint Rgb(int r, int g, int b) => new Paint { On = true, R = r / 255.0, G = g / 255.0, B = b / 255.0 };

        static Paint Hsl(double h, double s, double l)
        {
            if (Math.Abs(s) < FLOAT_EPSILON)
                return Rgb((int)Math.Round(l * 255.0), (int)Math.Round(l * 255.0), (int)Math.Round(l * 255.0));
            double v = l <= 0.5 ? l * (1.0 + s) : l + s - l * s;
            double p = l + l - v;
            double sv = Math.Abs(v) < FLOAT_EPSILON ? 0.0 : (v - p) / v;
            double hh = h / 60.0;
            int i = (int)hh;
            double f = hh - i, vsf = v * sv * f, t = p + vsf, q = v - vsf;
            double r, g, b;
            switch (i)
            {
                case 0:
                    r = v;
                    g = t;
                    b = p;
                    break;
                case 1:
                    r = q;
                    g = v;
                    b = p;
                    break;
                case 2:
                    r = p;
                    g = v;
                    b = t;
                    break;
                case 3:
                    r = p;
                    g = q;
                    b = v;
                    break;
                case 4:
                    r = t;
                    g = p;
                    b = v;
                    break;
                default:
                    r = v;
                    g = p;
                    b = q;
                    break;
            }
            return Rgb((int)Math.Round(r * 255.0), (int)Math.Round(g * 255.0), (int)Math.Round(b * 255.0));
        }

        /// <summary>Lower case of ASCII letters only (colour words; never a culture's rules).</summary>
        static string AsciiLower(string s)
        {
            var b = new StringBuilder(s.Length);
            foreach (char ch in s)
                b.Append(ch >= 'A' && ch <= 'Z' ? (char)(ch + 32) : ch);
            return b.ToString();
        }

        /// <summary>Upper case of an ASCII letter (path commands).</summary>
        static char AsciiUpper(char c) => c >= 'a' && c <= 'z' ? (char)(c - 32) : c;

        static bool IsHex(string s, int from, int count)
        {
            for (int i = from; i < from + count; i++)
            {
                char ch = s[i];
                if (!((ch >= '0' && ch <= '9') || (ch >= 'a' && ch <= 'f') || (ch >= 'A' && ch <= 'F')))
                    return false;
            }
            return true;
        }

        static int HexDigit(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

        /// <summary>SVG 1.1's 147 colour names.</summary>
        static readonly Dictionary<string, uint> Named = NamedColours(
            "aliceblue f0f8ff antiquewhite faebd7 aqua 00ffff aquamarine 7fffd4 azure f0ffff beige f5f5dc bisque ffe4c4 "
            + "black 000000 blanchedalmond ffebcd blue 0000ff blueviolet 8a2be2 brown a52a2a burlywood deb887 cadetblue 5f9ea0 "
            + "chartreuse 7fff00 chocolate d2691e coral ff7f50 cornflowerblue 6495ed cornsilk fff8dc crimson dc143c cyan 00ffff "
            + "darkblue 00008b darkcyan 008b8b darkgoldenrod b8860b darkgray a9a9a9 darkgreen 006400 darkgrey a9a9a9 "
            + "darkkhaki bdb76b darkmagenta 8b008b darkolivegreen 556b2f darkorange ff8c00 darkorchid 9932cc darkred 8b0000 "
            + "darksalmon e9967a darkseagreen 8fbc8f darkslateblue 483d8b darkslategray 2f4f4f darkslategrey 2f4f4f "
            + "darkturquoise 00ced1 darkviolet 9400d3 deeppink ff1493 deepskyblue 00bfff dimgray 696969 dimgrey 696969 "
            + "dodgerblue 1e90ff firebrick b22222 floralwhite fffaf0 forestgreen 228b22 fuchsia ff00ff gainsboro dcdcdc "
            + "ghostwhite f8f8ff gold ffd700 goldenrod daa520 gray 808080 green 008000 greenyellow adff2f grey 808080 "
            + "honeydew f0fff0 hotpink ff69b4 indianred cd5c5c indigo 4b0082 ivory fffff0 khaki f0e68c lavender e6e6fa "
            + "lavenderblush fff0f5 lawngreen 7cfc00 lemonchiffon fffacd lightblue add8e6 lightcoral f08080 lightcyan e0ffff "
            + "lightgoldenrodyellow fafad2 lightgray d3d3d3 lightgreen 90ee90 lightgrey d3d3d3 lightpink ffb6c1 "
            + "lightsalmon ffa07a lightseagreen 20b2aa lightskyblue 87cefa lightslategray 778899 lightslategrey 778899 "
            + "lightsteelblue b0c4de lightyellow ffffe0 lime 00ff00 limegreen 32cd32 linen faf0e6 magenta ff00ff maroon 800000 "
            + "mediumaquamarine 66cdaa mediumblue 0000cd mediumorchid ba55d3 mediumpurple 9370db mediumseagreen 3cb371 "
            + "mediumslateblue 7b68ee mediumspringgreen 00fa9a mediumturquoise 48d1cc mediumvioletred c71585 "
            + "midnightblue 191970 mintcream f5fffa mistyrose ffe4e1 moccasin ffe4b5 navajowhite ffdead navy 000080 "
            + "oldlace fdf5e6 olive 808000 olivedrab 6b8e23 orange ffa500 orangered ff4500 orchid da70d6 palegoldenrod eee8aa "
            + "palegreen 98fb98 paleturquoise afeeee palevioletred db7093 papayawhip ffefd5 peachpuff ffdab9 peru cd853f "
            + "pink ffc0cb plum dda0dd powderblue b0e0e6 purple 800080 red ff0000 rosybrown bc8f8f royalblue 4169e1 "
            + "saddlebrown 8b4513 salmon fa8072 sandybrown f4a460 seagreen 2e8b57 seashell fff5ee sienna a0522d silver c0c0c0 "
            + "skyblue 87ceeb slateblue 6a5acd slategray 708090 slategrey 708090 snow fffafa springgreen 00ff7f "
            + "steelblue 4682b4 tan d2b48c teal 008080 thistle d8bfd8 tomato ff6347 turquoise 40e0d0 violet ee82ee "
            + "wheat f5deb3 white ffffff whitesmoke f5f5f5 yellow ffff00 yellowgreen 9acd32");

        static Dictionary<string, uint> NamedColours(string list)
        {
            var d = new Dictionary<string, uint>(StringComparer.Ordinal);
            string[] w = list.Split(' ');
            for (int i = 0; i + 1 < w.Length; i += 2)
            {
                uint v = 0;
                foreach (char ch in w[i + 1])
                    v = v << 4 | (uint)HexDigit(ch);
                d[w[i]] = v;
            }
            return d;
        }

        // ------------------------------------------------------------------ path data

        /// <summary>A path's d: its subpaths as contours (curves and arcs in short straight steps); one left open
        /// (no Z) is also in `open` (a stroke has no closing segment there; a fill closes it all the same). A
        /// mistake ends the path; what came before it stays.</summary>
        static class PathData
        {
            const int CURVE_STEPS = 16;

            public static void Read(string d, List<List<Pt>> into, HashSet<List<Pt>> open)
            {
                int i = 0;
                char cmd = ' ';
                double cx = 0.0, cy = 0.0, sx = 0.0, sy = 0.0;       // the current point, the subpath's start
                double lcx = 0.0, lcy = 0.0;                          // the last control point (S, T)
                char last = ' ';
                List<Pt> cur = null;
                var args = new double[7];
                while (true)
                {
                    while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ','))
                        i++;
                    if (i >= d.Length)
                        break;
                    char ch = d[i];
                    if (char.IsLetter(ch))
                    {
                        cmd = ch;
                        i++;
                        if (cmd == 'Z' || cmd == 'z')
                        {
                            if (cur != null)
                            {
                                open.Remove(cur);
                                cx = sx;
                                cy = sy;
                            }
                            cur = null;
                            last = cmd;
                            continue;
                        }
                    }
                    else if (cmd == ' ' || cmd == 'Z' || cmd == 'z')
                        break;
                    int n = ArgCount(cmd);
                    if (n < 0)
                        break;
                    for (int k = 0; k < n; k++)
                    {
                        while (i < d.Length && (char.IsWhiteSpace(d[i]) || d[i] == ','))
                            i++;
                        if ((cmd == 'A' || cmd == 'a') && (k == 3 || k == 4))
                        {
                            if (i < d.Length && (d[i] == '0' || d[i] == '1'))
                            {
                                args[k] = d[i] - '0';
                                i++;
                                continue;
                            }
                            return;
                        }
                        if (!NumberAt(d, ref i, out args[k]))
                            return;
                    }
                    bool rel = cmd >= 'a' && cmd <= 'z';
                    double bx = rel ? cx : 0.0, by = rel ? cy : 0.0;
                    switch (AsciiUpper(cmd))
                    {
                        case 'M':
                            cx = bx + args[0];
                            cy = by + args[1];
                            sx = cx;
                            sy = cy;
                            cur = new List<Pt> { new Pt(cx, cy) };
                            into.Add(cur);
                            open.Add(cur);
                            cmd = rel ? 'l' : 'L';                    // (more pairs after a moveto are linetos)
                            last = 'M';
                            lcx = cx;
                            lcy = cy;
                            continue;
                        case 'L':
                            cx = bx + args[0];
                            cy = by + args[1];
                            break;
                        case 'H':
                            cx = bx + args[0];
                            break;
                        case 'V':
                            cy = by + args[0];
                            break;
                        case 'C':
                        {
                            cur = Start(cur, cx, cy, ref sx, ref sy, into, open);
                            Cubic(cur, cx, cy, bx + args[0], by + args[1], bx + args[2], by + args[3], bx + args[4], by + args[5]);
                            lcx = bx + args[2];
                            lcy = by + args[3];
                            cx = bx + args[4];
                            cy = by + args[5];
                            last = 'C';
                            continue;
                        }
                        case 'S':
                        {
                            cur = Start(cur, cx, cy, ref sx, ref sy, into, open);
                            double c1x = last == 'C' || last == 'S' ? 2.0 * cx - lcx : cx;
                            double c1y = last == 'C' || last == 'S' ? 2.0 * cy - lcy : cy;
                            Cubic(cur, cx, cy, c1x, c1y, bx + args[0], by + args[1], bx + args[2], by + args[3]);
                            lcx = bx + args[0];
                            lcy = by + args[1];
                            cx = bx + args[2];
                            cy = by + args[3];
                            last = 'S';
                            continue;
                        }
                        case 'Q':
                        {
                            cur = Start(cur, cx, cy, ref sx, ref sy, into, open);
                            Quad(cur, cx, cy, bx + args[0], by + args[1], bx + args[2], by + args[3]);
                            lcx = bx + args[0];
                            lcy = by + args[1];
                            cx = bx + args[2];
                            cy = by + args[3];
                            last = 'Q';
                            continue;
                        }
                        case 'T':
                        {
                            cur = Start(cur, cx, cy, ref sx, ref sy, into, open);
                            double qx = last == 'Q' || last == 'T' ? 2.0 * cx - lcx : cx;
                            double qy = last == 'Q' || last == 'T' ? 2.0 * cy - lcy : cy;
                            Quad(cur, cx, cy, qx, qy, bx + args[0], by + args[1]);
                            lcx = qx;
                            lcy = qy;
                            cx = bx + args[0];
                            cy = by + args[1];
                            last = 'T';
                            continue;
                        }
                        case 'A':
                        {
                            cur = Start(cur, cx, cy, ref sx, ref sy, into, open);
                            double ex = bx + args[5], ey = by + args[6];
                            Arc(cur, cx, cy, args[0], args[1], args[2], args[3] != 0.0, args[4] != 0.0, ex, ey);
                            cx = ex;
                            cy = ey;
                            last = 'A';
                            lcx = cx;
                            lcy = cy;
                            continue;
                        }
                    }
                    // L, H, V: a straight line to (cx, cy), from where the pen was (after a Z: the subpath's start)
                    cur = Start(cur, sx, sy, ref sx, ref sy, into, open);
                    cur.Add(new Pt(cx, cy));
                    last = 'L';
                    lcx = cx;
                    lcy = cy;
                }
            }

            /// <summary>The subpath a drawing command goes on: the current one, or a new one from (px, py) (after a Z,
            /// the pen is at the closed subpath's start).</summary>
            static List<Pt> Start(List<Pt> cur, double px, double py, ref double sx, ref double sy, List<List<Pt>> into, HashSet<List<Pt>> open)
            {
                if (cur != null)
                    return cur;
                cur = new List<Pt> { new Pt(px, py) };
                sx = px;
                sy = py;
                into.Add(cur);
                open.Add(cur);
                return cur;
            }

            static int ArgCount(char cmd)
            {
                switch (AsciiUpper(cmd))
                {
                    case 'M':
                    case 'L':
                    case 'T':
                        return 2;
                    case 'H':
                    case 'V':
                        return 1;
                    case 'C':
                        return 6;
                    case 'S':
                    case 'Q':
                        return 4;
                    case 'A':
                        return 7;
                }
                return -1;
            }

            static void Cubic(List<Pt> c, double x0, double y0, double x1, double y1, double x2, double y2, double x3, double y3)
            {
                for (int k = 1; k <= CURVE_STEPS; k++)
                {
                    double t = (double)k / CURVE_STEPS, u = 1.0 - t;
                    c.Add(new Pt(u * u * u * x0 + 3.0 * u * u * t * x1 + 3.0 * u * t * t * x2 + t * t * t * x3,
                        u * u * u * y0 + 3.0 * u * u * t * y1 + 3.0 * u * t * t * y2 + t * t * t * y3));
                }
            }

            static void Quad(List<Pt> c, double x0, double y0, double x1, double y1, double x2, double y2)
            {
                for (int k = 1; k <= CURVE_STEPS; k++)
                {
                    double t = (double)k / CURVE_STEPS, u = 1.0 - t;
                    c.Add(new Pt(u * u * x0 + 2.0 * u * t * x1 + t * t * x2, u * u * y0 + 2.0 * u * t * y1 + t * t * y2));
                }
            }

            /// <summary>An elliptical arc (SVG's endpoint form, F.6 of the SVG spec) in short straight steps.</summary>
            static void Arc(List<Pt> c, double x1, double y1, double rx, double ry, double phiDeg, bool large, bool sweep, double x2, double y2)
            {
                rx = Math.Abs(rx);
                ry = Math.Abs(ry);
                if (rx == 0.0 || ry == 0.0 || (x1 == x2 && y1 == y2))
                {
                    c.Add(new Pt(x2, y2));
                    return;
                }
                double phi = phiDeg * Math.PI / 180.0, cos = Math.Cos(phi), sin = Math.Sin(phi);
                double dx = (x1 - x2) * 0.5, dy = (y1 - y2) * 0.5;
                double x1p = cos * dx + sin * dy, y1p = -sin * dx + cos * dy;
                double lambda = x1p * x1p / (rx * rx) + y1p * y1p / (ry * ry);
                if (lambda > 1.0)
                {
                    double sq = Math.Sqrt(lambda);
                    rx *= sq;
                    ry *= sq;
                }
                double num = rx * rx * ry * ry - rx * rx * y1p * y1p - ry * ry * x1p * x1p;
                double den = rx * rx * y1p * y1p + ry * ry * x1p * x1p;
                double coef = den > 0.0 ? Math.Sqrt(Math.Max(0.0, num / den)) : 0.0;
                if (large == sweep)
                    coef = -coef;
                double cxp = coef * rx * y1p / ry, cyp = -coef * ry * x1p / rx;
                double ccx = cos * cxp - sin * cyp + (x1 + x2) * 0.5, ccy = sin * cxp + cos * cyp + (y1 + y2) * 0.5;
                double t1 = Angle(1.0, 0.0, (x1p - cxp) / rx, (y1p - cyp) / ry);
                double dt = Angle((x1p - cxp) / rx, (y1p - cyp) / ry, (-x1p - cxp) / rx, (-y1p - cyp) / ry);
                if (!sweep && dt > 0.0)
                    dt -= 2.0 * Math.PI;
                else if (sweep && dt < 0.0)
                    dt += 2.0 * Math.PI;
                int steps = Math.Max(4, (int)Math.Ceiling(Math.Abs(dt) / (Math.PI / 16.0)));
                for (int k = 1; k <= steps; k++)
                {
                    double t = t1 + dt * k / steps;
                    double ex = rx * Math.Cos(t), ey = ry * Math.Sin(t);
                    c.Add(new Pt(cos * ex - sin * ey + ccx, sin * ex + cos * ey + ccy));
                }
            }

            static double Angle(double ux, double uy, double vx, double vy) => Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
        }

        // ------------------------------------------------------------------ CSS (a style attribute, a <style> sheet)

        static class Css
        {
            /// <summary>"fill:#000; stroke : none" into `into` (later ones win; !important dropped).</summary>
            public static void Declarations(string s, Dictionary<string, string> into)
            {
                foreach (string part in s.Split(';'))
                {
                    int colon = part.IndexOf(':');
                    if (colon <= 0)
                        continue;
                    string name = AsciiLower(part.Substring(0, colon).Trim());
                    string value = part.Substring(colon + 1).Trim();
                    int bang = value.IndexOf('!');
                    if (bang >= 0)
                        value = value.Substring(0, bang).Trim();
                    if (name.Length > 0)
                        into[name] = value;
                }
            }

            /// <summary>A sheet's rules ("a, .b { ... }"), each selector with its declarations, in order. (Comments
            /// are not taken out: a selector with one matches nothing, as in ThorVG.)</summary>
            public static void Rules(string sheet, List<KeyValuePair<string, string>> into)
            {
                string s = sheet ?? "";
                int i = 0;
                while (i < s.Length)
                {
                    int open = s.IndexOf('{', i);
                    if (open < 0)
                        break;
                    int close = s.IndexOf('}', open);
                    if (close < 0)
                        break;
                    string selectors = s.Substring(i, open - i);
                    string body = s.Substring(open + 1, close - open - 1);
                    i = close + 1;
                    foreach (string sel in selectors.Split(','))
                    {
                        string t = sel.Trim();
                        if (t.Length > 0)
                            into.Add(new KeyValuePair<string, string>(t, body));
                    }
                }
            }

            /// <summary>ThorVG's selectors: tag, .class, tag.class (anything else matches nothing).</summary>
            public static bool Matches(string sel, string tag, HashSet<string> classes)
            {
                foreach (char ch in sel)
                {
                    if (!(char.IsLetterOrDigit(ch) || ch == '.' || ch == '-' || ch == '_'))
                        return false;
                }
                int dot = sel.IndexOf('.');
                string wantTag = dot < 0 ? sel : sel.Substring(0, dot);
                if (wantTag.Length > 0 && wantTag != tag)
                    return false;
                if (dot < 0)
                    return wantTag.Length > 0;
                string wantClass = sel.Substring(dot + 1);
                return wantClass.Length > 0 && classes.Contains(wantClass);
            }
        }

        // ------------------------------------------------------------------ XML

        /// <summary>A forgiving XML reader, as ThorVG's: elements and their attributes (as written: no entities),
        /// the text of a style sheet (CDATA too); declarations, processing instructions, comments and a DOCTYPE
        /// skipped. A tag left open is closed at the end, a closing tag with no open one is passed over, and a
        /// broken tag ends the reading (what came before stays). Null when there is no element.</summary>
        static class Xml
        {
            public static Node Read(string s)
            {
                var stack = new List<Node>();
                Node root = null;
                int i = 0;
                while (i < s.Length)
                {
                    int lt = s.IndexOf('<', i);
                    if (lt < 0)
                        break;
                    if (stack.Count > 0 && lt > i)
                        stack[stack.Count - 1].Text += s.Substring(i, lt - i);
                    i = lt;
                    if (Starts(s, i, "<!--"))
                    {
                        int end = s.IndexOf("-->", i + 4, StringComparison.Ordinal);
                        if (end < 0)
                            break;
                        i = end + 3;
                        continue;
                    }
                    if (Starts(s, i, "<![CDATA["))
                    {
                        int end = s.IndexOf("]]>", i + 9, StringComparison.Ordinal);
                        if (end < 0)
                            break;
                        if (stack.Count > 0)
                            stack[stack.Count - 1].Text += s.Substring(i + 9, end - i - 9);
                        i = end + 3;
                        continue;
                    }
                    if (Starts(s, i, "<?"))
                    {
                        int end = s.IndexOf("?>", i + 2, StringComparison.Ordinal);
                        if (end < 0)
                            break;
                        i = end + 2;
                        continue;
                    }
                    if (Starts(s, i, "<!"))
                    {
                        // <!DOCTYPE ...> (an internal subset in [ ] too)
                        int depth = 0;
                        int j = i + 2;
                        while (j < s.Length && !(s[j] == '>' && depth == 0))
                        {
                            if (s[j] == '[')
                                depth++;
                            else if (s[j] == ']')
                                depth--;
                            j++;
                        }
                        if (j >= s.Length)
                            break;
                        i = j + 1;
                        continue;
                    }
                    if (Starts(s, i, "</"))
                    {
                        int end = s.IndexOf('>', i);
                        if (end < 0)
                            break;
                        string name = s.Substring(i + 2, end - i - 2).Trim();
                        i = end + 1;
                        int at = stack.Count - 1;
                        while (at >= 0 && stack[at].Tag != name)
                            at--;
                        if (at >= 0)
                            stack.RemoveRange(at, stack.Count - at);
                        if (stack.Count == 0 && root != null)
                            break;
                        continue;
                    }
                    // a start tag
                    int k = i + 1;
                    int nameStart = k;
                    while (k < s.Length && !char.IsWhiteSpace(s[k]) && s[k] != '>' && s[k] != '/' && s[k] != '<')
                        k++;
                    if (k == nameStart)
                    {
                        i = k;
                        continue;                        // a "<" that starts no tag
                    }
                    var node = new Node { Tag = s.Substring(nameStart, k - nameStart) };
                    bool selfClose = false, done = false;
                    while (!done)
                    {
                        while (k < s.Length && char.IsWhiteSpace(s[k]))
                            k++;
                        if (k >= s.Length)
                            break;
                        if (s[k] == '>')
                        {
                            k++;
                            done = true;
                            break;
                        }
                        if (s[k] == '/')
                        {
                            k++;
                            if (k < s.Length && s[k] == '>')
                            {
                                selfClose = true;
                                k++;
                                done = true;
                            }
                            continue;
                        }
                        int an = k;
                        while (k < s.Length && !char.IsWhiteSpace(s[k]) && s[k] != '=' && s[k] != '>' && s[k] != '/')
                            k++;
                        string attr = s.Substring(an, k - an);
                        while (k < s.Length && char.IsWhiteSpace(s[k]))
                            k++;
                        if (k >= s.Length || s[k] != '=')
                            continue;                    // an attribute with no value
                        k++;
                        while (k < s.Length && char.IsWhiteSpace(s[k]))
                            k++;
                        if (k >= s.Length)
                            break;
                        string value;
                        if (s[k] == '"' || s[k] == '\'')
                        {
                            int vEnd = s.IndexOf(s[k], k + 1);
                            if (vEnd < 0)
                                break;
                            value = s.Substring(k + 1, vEnd - k - 1);
                            k = vEnd + 1;
                        }
                        else
                        {
                            int vs = k;
                            while (k < s.Length && !char.IsWhiteSpace(s[k]) && s[k] != '>')
                                k++;
                            value = s.Substring(vs, k - vs);
                        }
                        if (attr.Length > 0 && !node.Attr.ContainsKey(attr))
                            node.Attr[attr] = value;
                    }
                    if (!done)
                    {
                        // a tag cut off at the end: what came before stays
                        if (root == null)
                            root = node;
                        else if (stack.Count > 0)
                            stack[stack.Count - 1].Kids.Add(node);
                        break;
                    }
                    i = k;
                    if (stack.Count > 0)
                        stack[stack.Count - 1].Kids.Add(node);
                    else if (root == null)
                        root = node;
                    else
                        break;                           // a second top element: the first is the document
                    if (!selfClose)
                        stack.Add(node);
                    else if (stack.Count == 0)
                        break;                           // <svg .../>
                }
                return root;
            }

            static bool Starts(string s, int at, string what) => string.CompareOrdinal(s, at, what, 0, what.Length) == 0;
        }
    }
}
