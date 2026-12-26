// READY in the lobby (not in the Godot game, where a member's phone only said for whom it waited). A member's plate in PLAY's place
// says whether he is ready, and a tap changes it; every plate of the row shows it (a tick, or an empty ring); the bell stands at the
// plate of whoever the team waits for; and PLAY asks its leader once when somebody is not ready. WARDROBE, PROFILE and SETTINGS
// over the lobby pause this player's READY. Who is ready is the Cloud's (Cloud.Ready.cs); what the words are, and whom the team
// waits for, is LobbyRules'. It never holds a match up: the leader may start all the same.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    public sealed partial class Lobby
    {
        /// <summary>A member's plate in PLAY's place (over GroupWaitLeader; WaitLabel is its small line).</summary>
        public UiButton ReadyButton { get; private set; }

        /// <summary>READY's words, and how much of their light a bell has that rang a moment ago.</summary>
        const float BELL_RESTS = 0.4f;
        const int READY_SIZE = 40, READY_LEAST = 22;

        readonly List<string> waitedFor = new List<string>(), notReady = new List<string>();
        readonly Vector2[] readyPts = new Vector2[5];
        string askedFor = "";           // those PLAY has asked about already
        int readyDrawn = -1;

        bool SaysReady() => groupLink == null || groupLink.ReadyWord();

        void BuildReady()
        {
            ReadyButton = DrawnButton("GroupReady", DrawReady);
            UiKit.FullRect(ReadyButton);
            ReadyButton.Pressed += () =>
            {
                if (groupLink == null)
                    return;
                UiKit.Play("ui_click", -4.0);
                groupLink.SetReady(!groupLink.ReadyWord());
                UpdateStartGate();
            };
            WaitLeader.Insert(0, ReadyButton);
        }

        void DrawReady(ICanvas2D ci, UiButton b)
        {
            bool on = SaysReady();
            var r = new Rect(Vector2.zero, ci.Size);
            UiKit.HeroPoints(r, UiKit.HeroCut(r.height), readyPts);
            Color c = on ? UiKit.ACCENT : UiKit.TEXT;
            ci.DrawColoredPolygon(readyPts, b.IsPressed() ? Color.Lerp(c, UiKit.INK, 0.18f) : c);
            string word = LobbyRules.ReadyWord(on);
            int size = READY_SIZE;
            while (size > READY_LEAST && ci.StringWidth("heavy", word, size) > r.width - 84f)
                size -= 2;
            float w = ci.StringWidth("heavy", word, size), y = r.height * 0.42f, x = (r.width - w) * 0.5f + 14f;
            HudDraw.Text(ci, word, new Vector2(x + w * 0.5f, y), size, UiKit.INK, 1, 0, "heavy");
            LobbyPlate.DrawReady(ci, new Vector2(x - 20f, y), 26f, on, UiKit.INK, UiKit.INK);
        }

        /// <summary>The member's plate as it is drawn on `ci` (tests read it from a recording canvas).</summary>
        public void PaintReady(ICanvas2D ci) => DrawReady(ci, ReadyButton);

        // 4 times a second, with START's gate
        void StepReady()
        {
            if (groupLink == null)
                return;
            groupLink.PauseReady(Wardrobe.IsOpenOn(this) || ProfileOpen() || FindSettings() != null);
            int now = SaysReady() ? 1 : 0;
            if (now != readyDrawn)
            {
                readyDrawn = now;
                RedrawOf(ReadyButton);
            }
            if (waitedFor.Count == 0)
                return;
            float light = groupLink.BellIn() > 0.0 ? BELL_RESTS : 1f;
            foreach (var kv in memberPlates)
                kv.Value.BellLight = light;
        }

        // the row's marks, after the group has changed
        void MarkReady(IReadOnlyList<object> list)
        {
            LobbyRules.WaitedFor(groupLink != null && !groupLink.InRoom() && SearchKind().Length == 0 ? list : null, waitedFor);
            bool own = true;
            if (list != null)
            {
                foreach (object o in list)
                {
                    if (!(o is GDict m))
                        continue;
                    if (GV.Truthy(m.Get("me", false)))
                        own = LobbyRules.IsReady(m);
                    else if (memberPlates.TryGetValue(GV.Str(m.Get("id", "")), out LobbyPlate plate))
                    {
                        plate.Ready = LobbyRules.IsReady(m);
                        plate.Waited = waitedFor.Contains(plate.MemberId);
                    }
                }
            }
            if (HeroPlate != null)
                HeroPlate.Ready = own;
        }

        void RingFor(LobbyPlate plate)
        {
            if (groupLink == null || groupLink.RingBell(new[] { plate.MemberId }).Length != 0)
                return;                         // (it rang less than ten seconds ago, or he has just left)
            UiKit.Play("ui_click", -4.0);
            plate.Swing();
            StepReady();
        }

        /// <summary>PLAY of a team with somebody who is not ready: asked once for the same ones, START ANYWAY or RING THE BELL; the
        /// next press starts. True: the question is open, `start` waits for its answer.</summary>
        bool AsksAboutReady(int groupN, Action start)
        {
            string text = groupN > 1 ? LobbyRules.NotReadyText(groupLink?.GroupMembers(), notReady) : "";
            string who = text.Length != 0 ? string.Join("|", notReady) : "";
            if (who.Length == 0 || string.Equals(who, askedFor, StringComparison.Ordinal))
            {
                askedFor = "";
                return false;
            }
            askedFor = who;
            UiBox v = Dialogs.OpenModal(LobbyRules.NOT_READY_TITLE, 680f);
            var t = UiKit.Label(text, 20, UiKit.TEXT, "semi");
            t.name = "ReadyText";
            t.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(t, new Vector2(600f, 0f));
            v.AddChild(t);
            v.AddChild(UiKit.Spacer(4f));
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            row.Separation = 12;
            v.AddChild(row);
            var ring = UiKit.Button("RING THE BELL", 20, "light", new Vector2(230f, 56f));
            ring.name = "ReadyRing";
            ring.Disabled = groupLink.BellIn() > 0.0;
            ring.Pressed += () =>
            {
                UiKit.Play("ui_click", -4.0);
                groupLink?.RingBell(notReady);
                Dialogs.CloseModal();
            };
            row.AddChild(ring);
            var go = UiKit.Button("START ANYWAY", 22, "primary", new Vector2(230f, 56f));
            go.name = "ReadyStart";
            go.Pressed += () =>
            {
                Dialogs.CloseModal();
                askedFor = "";
                start();
            };
            row.AddChild(go);
            return true;
        }
    }
}
