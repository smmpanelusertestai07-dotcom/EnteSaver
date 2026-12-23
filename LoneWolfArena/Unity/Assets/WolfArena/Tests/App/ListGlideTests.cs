// The small-ui lane, STEP 3: a list on a live panel goes on by the time of each frame (UiScroll's own Tick), as Godot's
// ScrollContainer does in its process. What a finger's speed makes of it is Tests/UI/UiKitControlsTests' (Step by Step).
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using WolfArena.UI;

namespace WolfArena.App.Tests
{
    public class ListGlideTests
    {
        /// <summary>UiScroll.LONGEST_FRAME: a frame counts for no more (s).</summary>
        const float LONGEST_FRAME = 0.1f;

        GameObject host;
        int target;

        [SetUp]
        public void ASteadyScreen()
        {
            target = Application.targetFrameRate;
            Application.targetFrameRate = 45;      // (no whole number of 60ths of a second in a frame, nor of milliseconds)
        }

        [TearDown]
        public void Forget()
        {
            Application.targetFrameRate = target;
            if (host != null)
                Object.Destroy(host);
            host = null;
        }

        [UnityTest]
        public IEnumerator AListGlidesByEachFramesOwnTime()
        {
            yield return OwnScene.Only("ListGlide");       // (no camera that the test before left draws in its frames)
            host = new GameObject("ListGlideTests");
            host.SetActive(false);
            var doc = host.AddComponent<UIDocument>();
            doc.panelSettings = UiRoot.Settings;       // (the app's: a new PanelSettings in the Editor writes a theme asset)
            host.SetActive(true);
            yield return null;
            var list = new UiScroll();
            list.style.width = 600f;
            list.style.height = 300f;
            var rows = new VisualElement();
            rows.style.height = 60000f;
            rows.style.flexShrink = 0f;
            list.Add(rows);
            doc.rootVisualElement.Add(list);
            for (int i = 0; i < 4; i++)
                yield return null;
            UiScrollBar bar = list.GetVScrollBar();
            Assert.That(bar.MaxValue - bar.Page, Is.GreaterThan(50000.0), "a long list");

            // a finger goes down and is 30 px up in the same frame: what it did in the time of that frame is its speed
            list.Press(1, new Vector2(300f, 280f));
            list.Move(new Vector2(300f, 250f));
            Assert.That(bar.Value, Is.EqualTo(30.0), "it follows the finger");
            float speed = 30f / Mathf.Min(Time.unscaledDeltaTime, LONGEST_FRAME);
            yield return null;
            list.Release();
            Assert.That(list.Dragging, Is.True, "it glides on");
            float at = 30f;
            for (int i = 0; i < 12; i++)
            {
                float frame = Mathf.Min(Time.unscaledDeltaTime, LONGEST_FRAME);
                at += speed * frame;
                speed -= UiScroll.DECELERATION * frame;
                yield return null;
                Assert.That(bar.Value, Is.EqualTo(at).Within(0.01), "frame " + (i + 1) + " of the glide");
                if (speed < 0f)
                    break;
            }
        }
    }
}
