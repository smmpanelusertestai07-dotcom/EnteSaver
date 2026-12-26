// The voice on a CUSTOM ROOM's page, ported from scripts/room_page.gd (_action_row's RoomVoice, _voice_glyph): the speaker and the mic
// with a thin line between them, under the PLAYERS panel at its left. Each shows its mode (voice_buttons.gd's icons: a red slash for OFF,
// a people mark for GROUP), the mic in yellow while this phone's voice goes out; a tap opens that mode's popup over it: OFF / ALL / GROUP,
// PUSH TO TALK for the mic, and the room's other players with MUTE. The popup is the lobby's own (VoiceButtons.Tap, which stands it over
// the lobby's pill): here it is put over the mark that was tapped, and it goes with the page.
// New in Unity (Tools/ported_from/gap_pages.txt): while this phone's voice goes out the mic also buzzes with sound rings, as the lobby's
// pill does (TalkLook), and Android back closes the popup before it asks about the room.
// Node names: RoomVoice (RoomSpeaker, RoomMic); the popup's are VoiceButtons'.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Net;
using WolfArena.Net.Protocol;

namespace WolfArena.UI
{
    public sealed partial class RoomsScreen
    {
        VoiceButtons vPill;             // whose popup a tap on a mark opened (null: none)
        VisualElement vPopup;

        void VoiceRow(VisualElement root)
        {
            var row = new RoomVoiceMarks(TapVoice);
            const float y = PLAYERS_BOTTOM + 48f;
            UiKit.Anchor(row, INFO_W, 0f, INFO_W, 0f, 26f, y, 26f + UiKit.TOUCH_MIN * 2f + 14f, y + UiKit.TOUCH_MIN);
            root.Add(row);
        }

        /// <summary>room_page.gd _voice_glyph's tap: the popup of `kind` ("speaker", "mic"), its foot 10 px over the mark; one at a time.</summary>
        void TapVoice(UiButton mark, string kind)
        {
            VoiceButtons pill = env.Social?.Invoke()?.Voice;
            if (pill == null || pill.Popup != null)
                return;
            pill.Tap(kind);
            vPill = pill;
            vPopup = pill.Popup;
            VisualElement host = vPopup?.parent;
            VisualElement box = vPopup?.Q(kind == "mic" ? "MicModeBox" : "SpeakerBox");
            if (host == null || box == null)
                return;
            Vector2 at = host.WorldToLocal(new Vector2(mark.worldBound.center.x, mark.worldBound.yMin)) - new Vector2(0f, 10f);
            box.RegisterCallback<GeometryChangedEvent>(_ => PlaceOver(box, host.layout.size, at));      // (after its own, which put it over the pill)
        }

        /// <summary>voice_buttons.gd open_popup's place: the box's bottom centre at `at`, kept 8 px inside the screen.</summary>
        static void PlaceOver(VisualElement box, Vector2 screen, Vector2 at)
        {
            Vector2 sz = box.layout.size;
            if (float.IsNaN(sz.x) || float.IsNaN(sz.y) || float.IsNaN(screen.x) || float.IsNaN(screen.y))
                return;
            box.style.left = Mathf.Clamp(at.x - sz.x * 0.5f, 8f, screen.x - sz.x - 8f);
            box.style.top = Mathf.Clamp(at.y - sz.y, 8f, screen.y - sz.y - 8f);
        }

        /// <summary>The popup a mark of this page opened goes; false when none is open.</summary>
        bool CloseVoicePopup()
        {
            VoiceButtons pill = vPill;
            VisualElement pop = vPopup;
            vPill = null;
            vPopup = null;
            if (pill == null || pop == null || pill.Popup != pop)
                return false;
            pill.ClosePopup();
            return true;
        }
    }

    /// <summary>The speaker and the mic of a room's page. Drawn again when a mode or this phone's voice changed: looked at every frame while
    /// shown, nothing is allocated.</summary>
    public sealed class RoomVoiceMarks : UiBox
    {
        const float R = 19f;

        readonly Canvas2D speakerArt, micArt;
        readonly List<Vector2> cone = new List<Vector2>(new Vector2[6]);
        readonly TalkPulse talk = new TalkPulse();      // the own mic's speaking indicator (TalkLook)
        long lastUs = -1;
        int drawnSpeaker = -1, drawnMic = -1;
        bool drawnTalking, drawnTalk;

        /// <summary>`tapped`: a mark that was tapped, and its kind ("speaker", "mic").</summary>
        public RoomVoiceMarks(Action<UiButton, string> tapped) : base(false)
        {
            name = "RoomVoice";
            pickingMode = PickingMode.Ignore;
            Separation = 6;
            speakerArt = Mark("RoomSpeaker", "speaker", PaintSpeaker, tapped);
            var line = new UiColorRect { Color = UiColor.WithAlpha(UiKit.LINE, 0.2f), pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(line, new Vector2(1f, 28f));
            UiLayout.SetSizeFlagsVertical(line, UiLayout.SIZE_SHRINK_CENTER);
            AddChild(line);
            micArt = Mark("RoomMic", "mic", PaintMic, tapped);
            schedule.Execute(() => Tick(TalkVoice.Since(ref lastUs))).Every(0);
        }

        Canvas2D Mark(string nodeName, string kind, Action<ICanvas2D> paint, Action<UiButton, string> tapped)
        {
            var b = new UiButton { name = nodeName, focusable = false, Flat = true };
            b.CustomMinimumSize = new Vector2(UiKit.TOUCH_MIN, UiKit.TOUCH_MIN);
            var art = new Canvas2D { name = "Glyph" };
            art.Draw += paint;
            b.Add(art);
            b.Pressed += () => tapped(b, kind);
            AddChild(b);
            return art;
        }

        /// <summary>One frame of `dt` seconds.</summary>
        public void Tick(double dt)
        {
            IVoiceLink v = VoiceButtons.Voice;
            TalkVoice.Step(talk, dt, NetVoice.ME);
            if (v.SpeakerMode() != drawnSpeaker)
                speakerArt.QueueRedraw();
            if (v.MicMode() != drawnMic || v.Speaking(NetVoice.ME) != drawnTalking || talk.Active || drawnTalk)
                micArt.QueueRedraw();
        }

        /// <summary>The speaker (public for the tests, as PaintMic).</summary>
        public void PaintSpeaker(ICanvas2D ci)
        {
            drawnSpeaker = VoiceButtons.Voice.SpeakerMode();
            VoiceButtons.DrawSpeaker(ci, ci.Size * 0.5f, R, UiKit.TEXT, drawnSpeaker == NetVoice.OFF, drawnSpeaker == NetVoice.GROUP, cone);
        }

        /// <summary>The mic: yellow while this phone's voice goes out, and then buzzing with sound rings.</summary>
        public void PaintMic(ICanvas2D ci)
        {
            IVoiceLink v = VoiceButtons.Voice;
            drawnMic = v.MicMode();
            drawnTalking = v.Speaking(NetVoice.ME);
            drawnTalk = talk.Active;
            bool off = drawnMic == NetVoice.OFF, group = drawnMic == NetVoice.GROUP;
            Vector2 c = ci.Size * 0.5f;
            if (!drawnTalk)
            {
                VoiceButtons.DrawMic(ci, c, R, drawnTalking ? UiKit.ONLINE : UiKit.TEXT, off, group);
                return;
            }
            bool calm = CalmMotion.Calm;
            TalkLook.Rings(ci, c, 13f, talk, calm, UiKit.ONLINE);
            TalkLook.BeginShake(ci, c, talk, calm);
            VoiceButtons.DrawMic(ci, Vector2.zero, R, UiKit.ONLINE, off, group);
            ci.ResetTransform();
        }
    }
}
