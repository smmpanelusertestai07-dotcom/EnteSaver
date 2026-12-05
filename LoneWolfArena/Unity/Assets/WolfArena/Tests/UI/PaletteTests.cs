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
            Assert.That(Hex(Palette.PageBottom), Is.EqualTo("33264A"));
            Assert.That(Hex(Palette.Text), Is.EqualTo("F7F7F5"));
            Assert.That(Hex(Palette.TextDim), Is.EqualTo("A3A3A8"));
            Assert.That(Hex(Palette.Bad), Is.EqualTo("F24D3D"));
            Assert.That(Palette.Panel.a, Is.EqualTo(0.9f));
            Assert.That(Palette.Row.a, Is.EqualTo(0.62f));
        }
    }
}
