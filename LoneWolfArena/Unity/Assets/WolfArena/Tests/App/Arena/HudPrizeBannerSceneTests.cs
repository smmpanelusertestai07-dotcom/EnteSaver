using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Save;
using WolfArena.Server;
using WolfArena.UI;
using WolfArena.UI.Hud;
using Object = UnityEngine.Object;

namespace WolfArena.App.Tests
{
    /// <summary>
    /// PlayMode (rooms lane): hud.gd _ready's PrizeBanner.attach(self) and prize_banner.gd _process in the Arena scene. The
    /// HUD's canvas carries the PAID CUSTOM match's prize banner right after the minimap (before the panels), and HUD.Process
    /// follows it every frame (PrizeBanner.Follow): hidden in the TRAINING GROUND, shown under the score bar only while the
    /// registered server's started paid challenge has this match bound to it (ServerApi.ResultDue, G1), hidden again once
    /// it has not. The server is a fake one without HTTP: nothing leaves the machine.
    /// </summary>
    public class HudPrizeBannerSceneTests
    {
        ArenaEntry entry;
        HUD hud;
        UiFonts fonts;
        ServerApi serverBefore;
        bool serverSwapped;

        [UnityTearDown]
        public IEnumerator Restore()
        {
            ArenaEntry.NewHud = ArenaEntry.MatchHud;
            // the arena and the HUD's canvas leave before the fonts they draw with
            if (entry != null)
            {
                SceneManager.SetActiveScene(SceneManager.CreateScene("HudPrizeBannerSceneTests"));
                yield return SceneManager.UnloadSceneAsync(entry.gameObject.scene);
            }
            fonts?.Dispose();
            fonts = null;
            entry = null;
            hud = null;
            if (!serverSwapped)
                yield break;
            serverSwapped = false;
            if (serverBefore != null)
            {
                Services.Register(serverBefore);
            }
            else
            {
                // Services has no single Unregister: the tests' reset, as ArenaPracticeSceneTests does; the next
                // AppRoot.Start registers again.
                Services.Reset();
                AppRoot.ResetForTests();
                Pump.ResetForTests();
            }
            serverBefore = null;
        }

        IEnumerator LoadTheArenaSceneWithTheHud()
        {
            fonts = new UiFonts();
            hud = null;
            ArenaEntry.NewHud = parent => hud = HUD.Create(parent, new ScriptedTouchSource(), true, fonts);
            yield return SceneManager.LoadSceneAsync(SceneNames.Arena, LoadSceneMode.Single);
            float until = Time.realtimeSinceStartup + 10f;
            while (true)
            {
                entry = Object.FindAnyObjectByType<ArenaEntry>();
                if (entry != null && entry.Arena != null)
                    break;
                Assert.That(Time.realtimeSinceStartup, Is.LessThan(until), "ArenaEntry builds the TRAINING GROUND");
                yield return null;
            }
        }

        /// A server holding a started DUO challenge of 20 COINS, no match bound to it yet (Paid's and PaidBound's setters
        /// are the server's own: reached by reflection, as RoomsTests and ResultsScreenTests do).
        static ServerApi PaidServer()
        {
            var api = new ServerApi(null, new StillClock(), null, null, null);
            var paid = new GDict { ["tid"] = "t1", ["role"] = "host", ["fee"] = 20L, ["size"] = 2L, ["started"] = true };
            typeof(ServerApi).GetProperty("Paid").GetSetMethod(true).Invoke(api, new object[] { paid });
            return api;
        }

        static void Bind(ServerApi api, bool bound) => typeof(ServerApi).GetProperty("PaidBound").GetSetMethod(true).Invoke(api, new object[] { bound });

        static IEnumerator Frames(int n)
        {
            for (int i = 0; i < n; i++)
                yield return null;
        }

        [UnityTest]
        public IEnumerator TheHudCarriesThePrizeBannerShownOnlyInItsPaidMatch()
        {
            yield return LoadTheArenaSceneWithTheHud();
            Assert.That(hud, Is.Not.Null, "the entry makes the HUD");
            Assert.That(hud.Minimap, Is.Not.Null, "the HUD draws (its fonts given): its minimap is on its canvas");
            VisualElement canvas = hud.Minimap.Element.parent;
            Assert.That(canvas, Is.Not.Null);
            PrizeBanner banner = canvas.Q<PrizeBanner>("PrizeBanner");
            Assert.That(banner, Is.Not.Null, "hud.gd _ready: PrizeBanner.attach(self)");
            Assert.That(banner.parent, Is.SameAs(canvas), "the HUD's own child");
            Assert.That(canvas.IndexOf(banner), Is.EqualTo(canvas.IndexOf(hud.Minimap.Element) + 1), "between the minimap and the panels");
            yield return Frames(2);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "the TRAINING GROUND is no paid challenge's match");

            Services.TryGet(out serverBefore);
            ServerApi api = PaidServer();
            Services.Register(api);
            serverSwapped = true;
            yield return Frames(2);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "a started challenge with no match bound to it: none (G1)");
            Bind(api, true);
            yield return Frames(2);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.Flex), "its own match: the banner");
            Assert.That(banner.Info.Fee, Is.EqualTo(20L), "ENTRY 20");
            Assert.That(banner.Info.Team, Is.True, "a DUO challenge: each winner's share");
            Vector2 at = PrizeBanner.PositionFor(hud.Size, (float)HudLayout.Unit(new GVec2(hud.Size.x, hud.Size.y)));
            Assert.That(banner.style.left.value.value, Is.EqualTo(at.x), "centred on the HUD");
            Assert.That(banner.style.top.value.value, Is.EqualTo(at.y), "under the score bar");
            api.UnbindPaid();
            yield return Frames(2);
            Assert.That(banner.style.display.value, Is.EqualTo(DisplayStyle.None), "no match bound to the challenge any more: hidden");
        }
    }
}
