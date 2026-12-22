// The coins lane's: QrSvg (lobby_buy.gd qr_texture: the order's QR from its base64 SVG). Pictures checked pixel by
// pixel: hand-made SVGs with known pixels (anti-aliased edges included), Godot's own test sample
// (tests/server_unit.gd QR_B64), and a real QR (a UPI link, error correction M, 37 modules) as node-qrcode writes it
// (stroked paths), then the same modules as other generators write them (BaconQrCode: one even-odd path in scaled
// groups; chillerlan: relative subpaths; endroid: <use> of a <defs> block): every module's centre is dark or light
// as the QR says.
using System;
using System.Text;
using NUnit.Framework;

namespace WolfArena.Server.Tests
{
    [Category("Golden")]
    public class QrSvgTests
    {
        /// <summary>tests/server_unit.gd QR_B64: 29 x 29, white, three 7 x 7 finder squares.</summary>
        const string GODOT_QR_B64 = "PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHdpZHRoPSIyOSIgaGVpZ2h0PSIyOSIgdmlld0JveD0iMCAwIDI5IDI5Ij48cmVjdCB3aWR0aD0iMjkiIGhlaWdodD0iMjkiIGZpbGw9IiNmZmYiLz48cmVjdCB4PSIyIiB5PSIyIiB3aWR0aD0iNyIgaGVpZ2h0PSI3IiBmaWxsPSIjMDAwIi8+PHJlY3QgeD0iMjAiIHk9IjIiIHdpZHRoPSI3IiBoZWlnaHQ9IjciIGZpbGw9IiMwMDAiLz48cmVjdCB4PSIyIiB5PSIyMCIgd2lkdGg9IjciIGhlaWdodD0iNyIgZmlsbD0iIzAwMCIvPjwvc3ZnPg==";

        /// <summary>A UPI link's QR (error correction M) as node-qrcode 1.5 writes it: QRCode.toString(text, {type:
        /// "svg", errorCorrectionLevel: "M", margin: 4}).</summary>
        const string NODE_SVG =
            @"<svg xmlns=""http://www.w3.org/2000/svg"" viewBox=""0 0 45 45"" shape-rendering=""crispEdges""><path fill=""#f" +
            @"fffff"" d=""M0 0h45v45H0z""/><path stroke=""#000000"" d=""M4 4.5h7m1 0h1m1 0h1m3 0h1m1 0h1m2 0h5m1 0h1m2 0h1m1" +
            @" 0h7M4 5.5h1m5 0h1m3 0h4m1 0h5m2 0h1m1 0h1m1 0h1m1 0h1m1 0h1m5 0h1M4 6.5h1m1 0h3m1 0h1m2 0h1m2 0h1m3 0h2m1 0h1" +
            @"m1 0h1m1 0h1m2 0h2m2 0h1m1 0h3m1 0h1M4 7.5h1m1 0h3m1 0h1m1 0h1m1 0h4m4 0h4m1 0h4m3 0h1m1 0h3m1 0h1M4 8.5h1m1 0" +
            @"h3m1 0h1m1 0h2m1 0h1m3 0h1m1 0h2m3 0h4m1 0h2m1 0h1m1 0h3m1 0h1M4 9.5h1m5 0h1m1 0h1m1 0h2m4 0h2m1 0h1m4 0h1m3 0" +
            @"h1m1 0h1m5 0h1M4 10.5h7m1 0h1m1 0h1m1 0h1m1 0h1m1 0h1m1 0h1m1 0h1m1 0h1m1 0h1m1 0h1m1 0h1m1 0h7M12 11.5h1m3 0h" +
            @"1m2 0h1m2 0h1m5 0h1m1 0h2M4 12.5h1m3 0h1m1 0h3m4 0h1m2 0h1m2 0h2m1 0h4m2 0h6m2 0h1M4 13.5h1m2 0h1m1 0h1m2 0h1m" +
            @"1 0h3m5 0h1m4 0h5m2 0h1m1 0h3M4 14.5h3m1 0h3m2 0h1m2 0h4m1 0h4m2 0h2m1 0h6m1 0h1M4 15.5h3m2 0h1m1 0h1m2 0h1m2 " +
            @"0h9m1 0h1m7 0h5M4 16.5h2m2 0h1m1 0h2m1 0h3m4 0h2m1 0h7m1 0h1m2 0h1m2 0h2m1 0h1M5 17.5h1m6 0h6m1 0h1m2 0h2m1 0h" +
            @"1m1 0h1m1 0h5m2 0h1m1 0h1M5 18.5h1m4 0h1m2 0h1m3 0h3m1 0h1m3 0h1m1 0h1m3 0h5m2 0h2M6 19.5h1m1 0h1m2 0h1m2 0h1m" +
            @"2 0h3m1 0h1m3 0h1m1 0h1m2 0h2m5 0h3M5 20.5h1m1 0h1m1 0h2m4 0h1m1 0h1m1 0h1m2 0h2m2 0h1m1 0h3m2 0h2m2 0h2m1 0h1" +
            @"M6 21.5h4m1 0h1m1 0h1m1 0h4m1 0h3m1 0h2m1 0h1m1 0h1m1 0h2m1 0h3m2 0h1M4 22.5h1m3 0h1m1 0h3m1 0h2m1 0h2m1 0h1m1" +
            @" 0h2m3 0h1m3 0h2m1 0h2m1 0h2M7 23.5h1m1 0h1m1 0h4m1 0h1m4 0h1m1 0h3m5 0h1m2 0h2m1 0h2M4 24.5h1m1 0h1m1 0h1m1 0" +
            @"h2m1 0h2m1 0h1m2 0h3m1 0h1m1 0h3m4 0h4m1 0h4M4 25.5h2m1 0h1m4 0h1m2 0h1m1 0h3m1 0h2m1 0h1m2 0h1m1 0h1m1 0h3m2 " +
            @"0h1m1 0h2M5 26.5h1m3 0h2m3 0h1m1 0h1m1 0h2m2 0h1m2 0h1m1 0h1m3 0h1m2 0h1m2 0h1m1 0h1M4 27.5h2m1 0h1m5 0h3m1 0h" +
            @"1m1 0h1m3 0h1m1 0h1m2 0h1m2 0h1m1 0h2m2 0h3M4 28.5h2m3 0h3m3 0h1m2 0h3m2 0h1m1 0h1m2 0h1m1 0h5m3 0h1m1 0h1M4 2" +
            @"9.5h1m1 0h2m5 0h2m1 0h1m1 0h1m3 0h1m1 0h2m1 0h1m1 0h6m1 0h1m2 0h1M10 30.5h1m1 0h2m2 0h4m1 0h1m1 0h1m1 0h1m1 0h" +
            @"1m2 0h4m1 0h4M12 31.5h3m4 0h4m2 0h2m1 0h1m1 0h1m2 0h1m3 0h3M4 32.5h4m2 0h1m2 0h1m2 0h1m1 0h1m2 0h3m1 0h2m1 0h1" +
            @"m3 0h5m1 0h2M12 33.5h1m1 0h1m2 0h4m1 0h1m1 0h2m1 0h2m2 0h2m3 0h4M4 34.5h7m1 0h4m3 0h1m1 0h1m2 0h1m1 0h3m3 0h1m" +
            @"1 0h1m1 0h1m2 0h1M4 35.5h1m5 0h1m2 0h3m1 0h1m1 0h4m1 0h4m3 0h2m3 0h3M4 36.5h1m1 0h3m1 0h1m1 0h1m2 0h3m4 0h2m3 " +
            @"0h1m1 0h2m1 0h5m1 0h1m1 0h1M4 37.5h1m1 0h3m1 0h1m3 0h1m5 0h1m5 0h1m2 0h3m1 0h2m2 0h1m1 0h1M4 38.5h1m1 0h3m1 0h" +
            @"1m3 0h1m3 0h1m1 0h1m1 0h1m1 0h1m2 0h1m3 0h5m1 0h1m1 0h1M4 39.5h1m5 0h1m2 0h1m2 0h3m2 0h1m2 0h5m2 0h1m1 0h1m1 0" +
            @"h2m1 0h2M4 40.5h7m1 0h2m1 0h1m2 0h2m1 0h1m1 0h3m1 0h2m9 0h3""/></svg>
";

        /// <summary>NODE_SVG's modules (1 dark), the top row first.</summary>
        static readonly string[] Rows =
        {
            "1111111010100010100111110100101111111",
            "1000001000111101111100101010101000001",
            "1011101001001000110101010011001011101",
            "1011101010111100001111011110001011101",
            "1011101011010001011000111101101011101",
            "1000001010110000110100001000101000001",
            "1111111010101010101010101010101111111",
            "0000000010001001001000001011000000000",
            "1000101110000100100110111100111111001",
            "1001010010111000001000011111001011100",
            "1110111001001111011110011011111101000",
            "1110010100100111111111010000000111110",
            "1100101101110000110111111101001001101",
            "0100000011111101001101010111110010100",
            "0100001001000111010001010001111100110",
            "0010100100100111010001010011000001110",
            "0101011000010101001100101110011001101",
            "0011110101011110111011010101101110010",
            "1000101110110110101100010001101101100",
            "0001010111101000010111000001001101100",
            "1010101101101001110101110000111101111",
            "1101000010010111011010010101110010110",
            "0100011000101011001001010001001001010",
            "1101000001110101000101001001011001110",
            "1100011100010011100101001011111000101",
            "1011000001101010001011010111111010010",
            "0000001011001111010101010011110111100",
            "0000000011100001111001101010010001110",
            "1111001001001010011101101000111110110",
            "0000000010100111101011011001100011110",
            "1111111011110001010010111000101010010",
            "1000001001110101111011110001100011100",
            "1011101010011100001100010110111110101",
            "1011101000100000100000100111011001010",
            "1011101000100010101010010001111101010",
            "1000001001001110010011111001010110110",
            "1111111011010011010111011000000000111",
        };

        const int MARGIN = 4;

        static string B64(string svg) => Convert.ToBase64String(Encoding.UTF8.GetBytes(svg));

        static QrImage Draw(string svg, double scale = 1.0) => QrSvg.Render(Encoding.UTF8.GetBytes(svg), scale);

        static uint Px(QrImage img, int x, int y) => img.At(x, y);

        const uint CLEAR = 0x00000000, BLACK = 0x000000ff, WHITE = 0xffffffff;

        /// <summary>Each module's centre (a QR `origin` px from the picture's corner, `module` px a module): black
        /// when it is dark, white when it is light; the quiet zone's corners white.</summary>
        static void AssertModules(QrImage img, double origin, double module)
        {
            int n = Rows.Length;
            for (int my = 0; my < n; my++)
            {
                for (int mx = 0; mx < n; mx++)
                {
                    int x = (int)Math.Floor(origin + (mx + 0.5) * module), y = (int)Math.Floor(origin + (my + 0.5) * module);
                    uint want = Rows[my][mx] == '1' ? BLACK : WHITE;
                    Assert.That(Px(img, x, y).ToString("x8"), Is.EqualTo(want.ToString("x8")), "module " + mx + "," + my);
                }
            }
            Assert.That(Px(img, 1, 1), Is.EqualTo(WHITE), "the quiet zone");
            Assert.That(Px(img, img.Width - 2, img.Height - 2), Is.EqualTo(WHITE), "the quiet zone");
        }

        [Test]
        public void GodotsSampleIsAPictureOfQrPx()
        {
            // tests/server_unit.gd _buy: qr_texture(QR_B64) is QR_PX wide; "" and "not an svg" are no texture
            QrImage img = QrSvg.FromBase64(GODOT_QR_B64);
            Assert.That(img, Is.Not.Null);
            Assert.That(img.Width, Is.EqualTo(300));
            Assert.That(img.Height, Is.EqualTo(300));
            Assert.That(QrSvg.QR_PX, Is.EqualTo(300.0));
            Assert.That(img.Rgba.Length, Is.EqualTo(300 * 300 * 4));
            double k = 300.0 / 29.0;
            foreach (var at in new[] { (2, 2), (20, 2), (2, 20) })
            {
                Assert.That(Px(img, (int)((at.Item1 + 3.5) * k), (int)((at.Item2 + 3.5) * k)), Is.EqualTo(BLACK), "a finder square");
                Assert.That(Px(img, (int)((at.Item1 + 7.5) * k), (int)((at.Item2 + 7.5) * k)), Is.EqualTo(WHITE), "beside it");
            }
            Assert.That(Px(img, 150, 150), Is.EqualTo(WHITE));
            Assert.That(QrSvg.FromBase64(""), Is.Null);
            Assert.That(QrSvg.FromBase64(null), Is.Null);
            Assert.That(QrSvg.FromBase64("bm90IGFuIHN2Zw=="), Is.Null, "not an svg");
        }

        [Test]
        public void WhatIsNoSvgIsNoPicture()
        {
            Assert.That(QrSvg.FromBase64("%%not base64%%"), Is.Null);
            Assert.That(QrSvg.FromBase64(B64("<html><body>no</body></html>")), Is.Null);
            Assert.That(QrSvg.Render(Encoding.UTF8.GetBytes("<svg width=\"10\" height=\"10\"/>"), 0.0), Is.Null, "no scale");
            Assert.That(QrSvg.Render(Encoding.UTF8.GetBytes("<svg width=\"100000\" height=\"100000\"/>"), 1.0), Is.Null, "too big for a phone");
            Assert.That(QrSvg.Render(new byte[] { 0xff, 0xfe, 0x3c }, 1.0), Is.Null, "no svg in it");
            QrImage empty = Draw("<svg width=\"3\" height=\"2\"/>");
            Assert.That(empty.Width, Is.EqualTo(3));
            Assert.That(empty.Height, Is.EqualTo(2));
            Assert.That(Px(empty, 2, 1), Is.EqualTo(CLEAR));
        }

        [Test]
        public void ADeepNestIsNoCrash()
        {
            // a broken answer nested far deeper than any QR: read with loops, not recursions (no stack runs out)
            const int DEEP = 100000;
            var sb = new StringBuilder("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\">");
            for (int i = 0; i < DEEP; i++)
                sb.Append("<g id=\"g\">");
            sb.Append("<rect width=\"5\" height=\"5\"/>");
            for (int i = 0; i < DEEP; i++)
                sb.Append("</g>");
            sb.Append("</svg>");
            QrImage deep = Draw(sb.ToString());
            Assert.That(deep, Is.Not.Null);
            Assert.That(deep.Width, Is.EqualTo(10));
            Assert.That(deep.Height, Is.EqualTo(10));
            // the first <svg>, found deep down
            sb.Clear();
            for (int i = 0; i < DEEP; i++)
                sb.Append("<g>");
            sb.Append("<svg width=\"3\" height=\"2\"/>");
            for (int i = 0; i < DEEP; i++)
                sb.Append("</g>");
            QrImage found = Draw(sb.ToString());
            Assert.That(found, Is.Not.Null);
            Assert.That(found.Width, Is.EqualTo(3));
            Assert.That(found.Height, Is.EqualTo(2));
        }

        [Test]
        public void ItReadsWhatThorVgReads()
        {
            // ThorVG (Godot's SVG reader) is lenient: a tag left open is closed at its parent's end
            QrImage open = QrSvg.FromBase64(B64("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"><rect width=\"5\" height=\"5\"></svg>"));
            Assert.That(open.Width, Is.EqualTo(160), "QR_PX / 10 is more than 16: 16");
            Assert.That(Px(open, 40, 40), Is.EqualTo(BLACK));
            Assert.That(Px(open, 100, 100), Is.EqualTo(CLEAR));
            // no width, height or viewBox: the size of what is drawn
            QrImage bounds = QrSvg.FromBase64(B64("<svg xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"5\" height=\"5\"/></svg>"));
            Assert.That(bounds.Width, Is.EqualTo(80));
            Assert.That(bounds.Height, Is.EqualTo(80));
            Assert.That(Px(bounds, 79, 79), Is.EqualTo(BLACK));
            // nothing at all: one clear pixel (Godot's own size of it is not set: it differs run to run)
            QrImage nothing = Draw("<svg></svg>");
            Assert.That(nothing.Width, Is.EqualTo(1));
            Assert.That(nothing.Height, Is.EqualTo(1));
            Assert.That(Px(nothing, 0, 0), Is.EqualTo(CLEAR));
        }

        [Test]
        public void ARectsPixelsAndItsEdges()
        {
            QrImage img = Draw("<?xml version=\"1.0\"?><!-- a comment --><svg xmlns=\"http://www.w3.org/2000/svg\" width=\"6\" height=\"4\">"
                + "<rect x=\"1\" y=\"1\" width=\"2\" height=\"1\" fill=\"#ff0000\"/>"
                + "<rect x=\"3.5\" y=\"2.5\" width=\"1\" height=\"1\" fill=\"blue\"/></svg>");
            Assert.That(img.Width, Is.EqualTo(6));
            Assert.That(img.Height, Is.EqualTo(4));
            Assert.That(Px(img, 1, 1), Is.EqualTo(0xff0000ffu));
            Assert.That(Px(img, 2, 1), Is.EqualTo(0xff0000ffu));
            Assert.That(Px(img, 0, 1), Is.EqualTo(CLEAR));
            Assert.That(Px(img, 3, 1), Is.EqualTo(CLEAR));
            Assert.That(Px(img, 1, 0), Is.EqualTo(CLEAR));
            Assert.That(Px(img, 1, 2), Is.EqualTo(CLEAR));
            // a square on the pixels' corners: ThorVG draws an upright rectangle with no anti-aliasing, its edges
            // rounded half away from zero (3.5 .. 4.5 is pixel 4)
            Assert.That(Px(img, 4, 3), Is.EqualTo(0x0000ffffu));
            foreach (var at in new[] { (3, 2), (4, 2), (3, 3), (5, 3) })
                Assert.That(Px(img, at.Item1, at.Item2), Is.EqualTo(CLEAR), at.ToString());
            // a rectangle that is not upright, or a path of more than one: anti-aliased edges
            QrImage two = Draw("<svg width=\"10\" height=\"1\"><path d=\"M0.4 0h2.2v1h-2.2z M5.4 0h2.2v1h-2.2z\"/></svg>");
            Assert.That(Px(two, 1, 0), Is.EqualTo(BLACK));
            Assert.That(Px(two, 0, 0) & 0xff, Is.InRange(0x90u, 0xa0u), "six tenths of a pixel");
            Assert.That(Px(two, 3, 0), Is.EqualTo(CLEAR));
        }

        [Test]
        public void SizeScaleAndViewBox()
        {
            byte[] svg = Encoding.UTF8.GetBytes("<svg viewBox=\"0 0 10 10\" width=\"20\" height=\"10\"><rect width=\"10\" height=\"10\"/></svg>");
            Assert.That(QrSvg.Size(svg, out double w, out double h), Is.True);
            Assert.That(w, Is.EqualTo(20.0));
            Assert.That(h, Is.EqualTo(10.0));
            QrImage img = QrSvg.Render(svg, 1.0);
            Assert.That(img.Width, Is.EqualTo(20));
            Assert.That(img.Height, Is.EqualTo(10));
            // the viewBox fits the middle (xMidYMid meet)
            Assert.That(Px(img, 4, 5), Is.EqualTo(CLEAR));
            Assert.That(Px(img, 5, 5), Is.EqualTo(BLACK));
            Assert.That(Px(img, 14, 5), Is.EqualTo(BLACK));
            Assert.That(Px(img, 15, 5), Is.EqualTo(CLEAR));
            // the size from the viewBox alone, and in other units
            Assert.That(QrSvg.Size(Encoding.UTF8.GetBytes("<svg viewBox=\"0 0 45 45\"/>"), out w, out h) && w == 45.0 && h == 45.0, Is.True);
            Assert.That(QrSvg.Size(Encoding.UTF8.GetBytes("<svg width=\"1in\" height=\"30px\"/>"), out w, out h) && w == 96.0 && h == 30.0, Is.True);
            Assert.That(QrSvg.Size(Encoding.UTF8.GetBytes("<svg width=\"100%\" height=\"100%\" viewBox=\"0 0 7 8\"/>"), out w, out h) && w == 7.0 && h == 8.0, Is.True);
            // qr_texture's scale: QR_PX over the width (rounded), within 0.1 .. 16
            Assert.That(QrSvg.FromBase64(B64("<svg width=\"10\" height=\"10\"/>")).Width, Is.EqualTo(160), "16 at most");
            Assert.That(QrSvg.FromBase64(B64("<svg width=\"6000\" height=\"10\"/>")).Width, Is.EqualTo(600), "0.1 at least");
            Assert.That(QrSvg.FromBase64(B64("<svg width=\"1000\" height=\"500\"/>")).Height, Is.EqualTo(150));
            Assert.That(QrSvg.FromBase64(B64("<svg width=\"200\" height=\"200\"/>"), 150.0).Width, Is.EqualTo(150));
        }

        [Test]
        public void StylesClassesAndCurrentColor()
        {
            QrImage img = Draw("<svg width=\"4\" height=\"1\"><style><![CDATA[ /* dark */ .d { fill: #000 } #g { fill:rgb(0, 255, 0) } ]]></style>"
                + "<rect class=\"x d\" width=\"1\" height=\"1\" fill=\"#f00\"/>"
                + "<rect id=\"g\" x=\"1\" width=\"1\" height=\"1\"/>"
                + "<g color=\"#0000ff\"><rect x=\"2\" width=\"1\" height=\"1\" style=\"fill: currentColor\"/></g>"
                + "<rect x=\"3\" width=\"1\" height=\"1\" fill=\"#000\" fill-opacity=\"0.5\"/></svg>");
            // ThorVG's: a comment stays in the rule's selector (which then matches nothing), and no #id rules
            Assert.That(Px(img, 0, 0), Is.EqualTo(0xff0000ffu), "the attribute: the rule is after a comment");
            Assert.That(Px(img, 1, 0), Is.EqualTo(BLACK), "no #id rule: the default fill");
            Assert.That(Px(img, 2, 0), Is.EqualTo(0x0000ffffu), "currentColor");
            Assert.That(Px(img, 3, 0), Is.EqualTo(0x00000080u), "fill-opacity");
            QrImage sheet = Draw("<svg width=\"4\" height=\"1\"><style>.e{fill:#f00} rect.e{fill:#00f}</style><rect class=\"e\" width=\"1\" height=\"1\" fill=\"#0f0\"/>"
                + "<rect class=\"e\" x=\"1\" width=\"1\" height=\"1\" style=\"fill:#0f0\"/><g class=\"e\"><rect x=\"2\" width=\"1\" height=\"1\"/></g>"
                + "<path class=\"e\" d=\"M3 0h1v1h-1z\"/></svg>");
            Assert.That(Px(sheet, 0, 0), Is.EqualTo(0x0000ffffu), "the sheet over the attribute, its last rule that matches");
            Assert.That(Px(sheet, 1, 0), Is.EqualTo(0x00ff00ffu), "the style attribute over the sheet");
            Assert.That(Px(sheet, 2, 0), Is.EqualTo(0xff0000ffu), "from the group");
            Assert.That(Px(sheet, 3, 0), Is.EqualTo(0xff0000ffu), "rect.e is not a path's");
        }

        [Test]
        public void StrokesHaveButtEndsAndMiterJoins()
        {
            QrImage line = Draw("<svg width=\"10\" height=\"3\"><path stroke=\"#000\" d=\"M2 1.5h5\"/></svg>");
            for (int x = 0; x < 10; x++)
                Assert.That(Px(line, x, 1), Is.EqualTo(x >= 2 && x <= 6 ? BLACK : CLEAR), "x " + x);
            Assert.That(Px(line, 4, 0), Is.EqualTo(CLEAR));
            Assert.That(Px(line, 4, 2), Is.EqualTo(CLEAR));
            // a right-angle turn: the outer corner is square (half of pixel (5, 1) is inside: the vertical
            // stroke's quarter and the miter's)
            QrImage turn = Draw("<svg width=\"8\" height=\"6\"><path fill=\"none\" stroke=\"#000\" d=\"M1 1.5h4v3\"/></svg>");
            Assert.That(Px(turn, 5, 1), Is.EqualTo(0x00000080u));
            Assert.That(Px(turn, 4, 1), Is.EqualTo(BLACK));
            Assert.That(Px(turn, 4, 3), Is.EqualTo(0x00000080u));
            Assert.That(Px(turn, 3, 3), Is.EqualTo(CLEAR), "no fill");
        }

        [Test]
        public void CirclesArcsCurvesAndTransforms()
        {
            QrImage img = Draw("<svg width=\"20\" height=\"10\"><circle cx=\"5\" cy=\"5\" r=\"4\"/>"
                + "<path d=\"M11 5 A4 4 0 0 1 19 5 Z\"/></svg>");
            Assert.That(Px(img, 5, 5), Is.EqualTo(BLACK));
            Assert.That(Px(img, 0, 0), Is.EqualTo(CLEAR));
            Assert.That(Px(img, 15, 2), Is.EqualTo(BLACK), "the arc's half");
            Assert.That(Px(img, 15, 7), Is.EqualTo(CLEAR), "not the other half");
            QrImage curve = Draw("<svg width=\"10\" height=\"10\"><path d=\"M0 10 Q5 -10 10 10 Z\"/></svg>");
            Assert.That(Px(curve, 5, 5), Is.EqualTo(BLACK));
            Assert.That(Px(curve, 1, 1), Is.EqualTo(CLEAR));
            QrImage moved = Draw("<svg width=\"10\" height=\"10\"><g transform=\"translate(2 3) scale(2)\"><rect width=\"1\" height=\"1\"/></g></svg>");
            Assert.That(Px(moved, 2, 3), Is.EqualTo(BLACK));
            Assert.That(Px(moved, 3, 4), Is.EqualTo(BLACK));
            Assert.That(Px(moved, 4, 3), Is.EqualTo(CLEAR));
            Assert.That(Px(moved, 1, 3), Is.EqualTo(CLEAR));
        }

        [Test]
        public void EvenOddAndNonzero()
        {
            const string ring = "M0 0h6v6h-6z M2 2h2v2h-2z";
            QrImage nonzero = Draw("<svg width=\"6\" height=\"6\"><path d=\"" + ring + "\"/></svg>");
            QrImage evenodd = Draw("<svg width=\"6\" height=\"6\"><path fill-rule=\"evenodd\" d=\"" + ring + "\"/></svg>");
            Assert.That(Px(nonzero, 3, 3), Is.EqualTo(BLACK), "same turn: filled");
            Assert.That(Px(evenodd, 3, 3), Is.EqualTo(CLEAR), "even-odd: a hole");
            Assert.That(Px(evenodd, 1, 1), Is.EqualTo(BLACK));
        }

        [Test]
        public void NodeQrcodesQr()
        {
            // QRCode.toString's SVG: viewBox 0 0 45 45 (37 modules and a margin of 4), one row a line 1 wide
            QrImage img = QrSvg.FromBase64(B64(NODE_SVG));
            Assert.That(img, Is.Not.Null);
            Assert.That(img.Width, Is.EqualTo(300));
            Assert.That(img.Height, Is.EqualTo(300));
            AssertModules(img, MARGIN * 300.0 / 45.0, 300.0 / 45.0);
        }

        [Test]
        public void BaconQrCodesQr()
        {
            // one even-odd path of each row's dark runs, in scale and translate groups, on a white rect
            int n = Rows.Length;
            const int side = 200;
            double scale = Math.Round((double)side / (n + 2 * MARGIN), 3);
            var d = new StringBuilder();
            for (int y = 0; y < n; y++)
            {
                int x = 0;
                while (x < n)
                {
                    if (Rows[y][x] != '1')
                    {
                        x++;
                        continue;
                    }
                    int e = x;
                    while (e < n && Rows[y][e] == '1')
                        e++;
                    d.Append("M").Append(x).Append(' ').Append(y).Append("L").Append(e).Append(' ').Append(y)
                        .Append("L").Append(e).Append(' ').Append(y + 1).Append("L").Append(x).Append(' ').Append(y + 1).Append("Z");
                    x = e;
                }
            }
            string svg = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" version=\"1.1\" width=\"200\" height=\"200\" viewBox=\"0 0 200 200\">"
                + "<rect x=\"0\" y=\"0\" width=\"200\" height=\"200\" fill=\"#ffffff\"/><g transform=\"scale(" + scale.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + ")\">"
                + "<g transform=\"translate(4,4)\"><path fill-rule=\"evenodd\" d=\"" + d + "\" fill=\"#000000\"/></g></g></svg>\n";
            QrImage img = QrSvg.FromBase64(B64(svg));
            Assert.That(img.Width, Is.EqualTo(300));
            AssertModules(img, MARGIN * scale * 1.5, scale * 1.5);
        }

        [Test]
        public void ChillerlansQr()
        {
            // relative subpaths, a viewBox and no size
            int n = Rows.Length;
            var d = new StringBuilder();
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (Rows[y][x] == '1')
                        d.Append('M').Append(x + MARGIN).Append(' ').Append(y + MARGIN).Append(" h1 v1 h-1Z ");
                }
            }
            string svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" class=\"qr-svg \" viewBox=\"0 0 45 45\" preserveAspectRatio=\"xMidYMid\">\n"
                + "<path class=\"dark\" fill=\"#000\" fill-opacity=\"1\" d=\"" + d.ToString().Trim() + "\"/>\n</svg>";
            QrImage img = QrSvg.FromBase64(B64(svg));
            Assert.That(img.Width, Is.EqualTo(300));
            // (no background: the light modules are clear)
            int k = 0;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    uint px = Px(img, (int)((x + MARGIN + 0.5) * 300.0 / 45.0), (int)((y + MARGIN + 0.5) * 300.0 / 45.0));
                    Assert.That(px, Is.EqualTo(Rows[y][x] == '1' ? BLACK : CLEAR), "module " + x + "," + y);
                    k++;
                }
            }
            Assert.That(k, Is.EqualTo(37 * 37));
        }

        [Test]
        public void EndroidsQr()
        {
            // a <defs> block, one <use xlink:href> a dark module, on a white rect
            int n = Rows.Length;
            var uses = new StringBuilder();
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    if (Rows[y][x] == '1')
                        uses.Append("<use x=\"").Append((x + MARGIN) * 8).Append("\" y=\"").Append((y + MARGIN) * 8).Append("\" xlink:href=\"#block\"/>");
                }
            }
            int s = (n + 2 * MARGIN) * 8;
            string svg = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\" width=\"" + s + "\" height=\"" + s
                + "\" viewBox=\"0 0 " + s + " " + s + "\"><defs><rect id=\"block\" width=\"8\" height=\"8\" fill=\"#000000\"/></defs>"
                + "<rect x=\"0\" y=\"0\" width=\"" + s + "\" height=\"" + s + "\" fill=\"#ffffff\"/>" + uses + "</svg>";
            QrImage img = QrSvg.FromBase64(B64(svg));
            Assert.That(img.Width, Is.EqualTo(300));
            AssertModules(img, MARGIN * 300.0 / 45.0, 300.0 / 45.0);
        }
    }
}
