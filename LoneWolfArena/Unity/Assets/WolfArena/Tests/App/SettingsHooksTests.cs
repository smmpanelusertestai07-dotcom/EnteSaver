// The picture beside SETTINGS > IN-MATCH > INFORMATION > Crosshair is drawn by the match's own painter (App/SettingsHooks.cs).
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core.Rules.Combat;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App.Tests
{
    public sealed class SettingsHooksTests
    {
        static readonly Vector2 AT = new Vector2(200f, 100f);
        const double U = 500.0;

        static string Picture(string gun, bool widens)
        {
            var rec = new RecordingCanvas();
            SettingsPanel.PaintCross(rec, AT, U, gun, widens);
            return string.Join("\n", rec.Calls);
        }

        /// <summary>FIXED is the crosshair as the match keeps it, DYNAMIC the same one opened as by walking; the sniper's never opens.</summary>
        [Test]
        public void EveryGunsPictureIsItsCrosshairOfTheMatch()
        {
            SettingsPanel.CrossPainter keep = SettingsPanel.PaintCross;
            try
            {
                SettingsHooks.Install();
                var kinds = new HashSet<HudCross.Kind>();
                foreach (string gun in Weapons.PICKABLE)
                {
                    HudCross.Kind kind = HudCross.Of(HudKit.Crosshair(gun));
                    kinds.Add(kind);
                    var match = new RecordingCanvas();
                    double open = kind == HudCross.Kind.Drop ? HudCross.OPEN_DROP : HudCross.OPEN_FIXED;
                    HudCross.Draw(match, AT, U, kind, GameState.CROSSHAIR_SCALE * open * U, false);
                    Assert.That(match.Calls, Is.Not.Empty);
                    Assert.That(Picture(gun, false), Is.EqualTo(string.Join("\n", match.Calls)), gun + " FIXED");
                    Assert.That(Picture(gun, true) != Picture(gun, false), Is.EqualTo(kind != HudCross.Kind.Drop), gun + " DYNAMIC");
                }
                Assert.That(kinds, Has.Count.GreaterThan(1), "guns of more than one crosshair");
            }
            finally
            {
                SettingsPanel.PaintCross = keep;
            }
        }
    }
}
