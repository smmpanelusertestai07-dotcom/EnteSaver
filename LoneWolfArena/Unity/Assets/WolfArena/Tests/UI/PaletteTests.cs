using NUnit.Framework;
using UnityEngine;
using WolfArena.UI;

namespace WolfArena.UI.Tests
{
    public class PaletteTests
    {
        static string Hex(Color c) => ColorUtility.ToHtmlStringRGB(c);

        [Test]
        public void TokensMatchTheStyleSpec()
        {
            // design/STYLE_SPEC.txt section 6 (hex) and scripts/ui.gd (the numbers).
            Assert.That(Hex(Palette.Accent), Is.EqualTo("F9BF06"));
            Assert.That(Hex(Palette.AccentEdge), Is.EqualTo("BC8200"));
            Assert.That(Hex(Palette.Light), Is.EqualTo("D8D8D8"));
            Assert.That(Hex(Palette.PageTop), Is.EqualTo("1F1820"));
            // The spec and ui.gd's comment say #33264A, but the game draws ui.gd's number,
            // Color(0.2, 0.15, 0.27) = #332645: the port keeps what the game shows.
            Assert.That(Hex(Palette.PageBottom), Is.EqualTo("332645"));
            Assert.That(Hex(Palette.Panel), Is.EqualTo("110F12"));
            Assert.That(Hex(Palette.Row), Is.EqualTo("21181D"));
            Assert.That(Hex(Palette.TabDark), Is.EqualTo("0F0810"));
            Assert.That(Hex(Palette.ChatBg), Is.EqualTo("160E19"));
            Assert.That(Hex(Palette.Bubble), Is.EqualTo("141215"));
            Assert.That(Hex(Palette.Text), Is.EqualTo("F7F7F5"));
            Assert.That(Hex(Palette.TextDim), Is.EqualTo("A3A3A8"));
            // ui.gd gives BAD no hex; 0.30 * 255 is 76.5, which Unity's hex rounds down (4C) and
            // Godot's up (4D): the numbers are the same, and those are what both engines draw.
            Assert.That(Palette.Bad, Is.EqualTo(new Color(0.95f, 0.30f, 0.24f)));
            Assert.That(Palette.Panel.a, Is.EqualTo(0.9f));
            Assert.That(Palette.Row.a, Is.EqualTo(0.62f));
        }
    }
}
