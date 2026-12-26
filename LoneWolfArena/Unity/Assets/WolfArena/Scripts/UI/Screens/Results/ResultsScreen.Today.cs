// The strip TODAY over the level's bar on page 1 (not in the Godot game; Tools/ported_from/growth.txt): how far this match brought the
// day's task. The part that was there before is pale, what the match added grows on once the level's bar stands; done: the chalk
// tick and the points it gave by itself. A match that was left says nothing here, nor one after the task is done.
using System.Globalization;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.UI
{
    public sealed partial class ResultsScreen
    {
        /// <summary>The added part grows for so long.</summary>
        public const float TODAY_S = 0.5f;

        Canvas2D todayRow;
        string todayWords = "", todayFar = "";
        float todayFrom, todayTo, todayAt = 1f;
        bool todayDone;

        void BuildToday(bool overHonour)
        {
            if (!(result.Get("today") is GDict t))
                return;
            long before = GV.Int(t.Get("before", 0L)), have = GV.Int(t.Get("have", 0L)), goal = GV.Int(t.Get("goal", 0L));
            if (goal <= 0 || before >= goal)
                return;
            todayWords = GV.Str(t.Get("words", ""));
            todayDone = have >= goal;
            todayFar = todayDone ? "+" + Number(DayBoard.TASK_XP) + " XP" : Number(have) + " / " + Number(goal);
            todayFrom = (float)before / goal;
            todayTo = (float)have / goal;
            todayRow = new Canvas2D { name = "TodayRow", pickingMode = UnityEngine.UIElements.PickingMode.Ignore };
            todayRow.Draw += DrawToday;
            float top = overHonour ? 0.755f : 0.8f;
            UiKit.Anchor(todayRow, 0.026f, top, 0.37f, top + 0.065f);
            page1.Add(todayRow);
        }

        static string Number(long n) => n.ToString(CultureInfo.InvariantCulture);

        // the page comes in: the strip with the pale part; the rest once everything stands
        void TodayWaits() => todayAt = 0f;

        void TodayGrows()
        {
            if (todayRow == null || todayAt > 0f)
                return;
            if (CalmMotion.Calm || todayTo <= todayFrom)
            {
                todayAt = 1f;
                todayRow.QueueRedraw();
                return;
            }
            tweens.Create().Property(() => 0f, k =>
            {
                todayAt = k;
                todayRow.QueueRedraw();
            }, 1f, TODAY_S);
        }

        void DrawToday(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            const float PAD = 12f, BAR = 6f;
            HudDraw.CutPlate(ci, new Rect(Vector2.zero, s), 8.0, UiColor.WithAlpha(UiKit.INK, 0.8f));
            float y = (s.y - BAR) * 0.5f - 1f, x = PAD;
            x += (float)HudDraw.Text(ci, LobbyToday.TITLE, new Vector2(x, y), 17, UiKit.GOLD, 0, 0, "heavy") + 12f;
            if (todayDone)
            {
                LobbyToday.Tick(ci, new Vector2(x + 8f, y), 8f, todayAt, UiKit.TEXT, 3f);
                x += 24f;
            }
            HudDraw.Text(ci, todayWords, new Vector2(x, y), 18, UiKit.TEXT, 0, 0, "bold");
            HudDraw.Text(ci, todayFar, new Vector2(s.x - PAD, y), 17, todayDone ? UiKit.ACCENT_LINE : UiKit.TEXT, 2, 0, "heavy");
            var bar = new Rect(PAD, s.y - BAR - 7f, s.x - 2f * PAD, BAR);
            ci.DrawRect(bar, UiColor.WithAlpha(UiKit.TEXT, 0.16f));
            float old = bar.width * todayFrom, now = bar.width * Mathf.Lerp(todayFrom, todayTo, todayAt);
            if (old > 0f)
                ci.DrawRect(new Rect(bar.x, bar.y, old, BAR), UiColor.WithAlpha(UiKit.ACCENT, 0.5f));
            if (now > old)
                ci.DrawRect(new Rect(bar.x + old, bar.y, now - old, BAR), UiKit.ACCENT);
        }
    }
}
