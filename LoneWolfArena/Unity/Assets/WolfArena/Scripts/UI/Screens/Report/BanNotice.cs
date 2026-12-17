// The ban notice, new in Unity (no Godot source: OWNER CHANGE 15 Dec): a search the match server refused because this
// account may not play online (MatchSearch's 403 "banned": BanUntil, BanLevel, BanReason) says so in the lobby's popup
// look (the screen blurred and darkened behind, ui.gd's popup_header with its X over popup_body): ONLINE MATCHES ARE
// OFF FOR YOUR ACCOUNT, why in plain words, until when in India's clock (or FOR GOOD), TRAINING STILL WORKS. and one
// OK. No HELP and no APPEAL (OWNER CHANGE 15 Dec: not now). Words: Server/BanWords.cs.
// Where (sp-fixnow): every search the lobby runs on the match server shows it for its ban, over the lobby's UI document
// (ShowOver: the lobby keeps its own layers on top of its children, never over the notice): LobbyOnline's QUICK MATCH
// and group searches (OnFailed) and room tickets (OnRoomFailed: the room's page still hears the short line,
// RoomTickets.Ended) and the DUO / SQUAD popup (TeamMatchPopup.OnFailed: NO MATCH with the short line under the
// notice). The lobby's Android back closes it first (Lobby.GoBack: Back()).
// Node names: BanNotice, Frame, Close (the X), BanWhy, BanUntil, BanTraining, BanOk.
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class BanNotice : VisualElement
    {
        /// <summary>The frame's width; the lines wrap inside it.</summary>
        public const float WIDTH = 760f;
        public const float TEXT_W = 680f;
        /// <summary>open_modal's fade in.</summary>
        public const float FADE_S = 0.15f;

        /// <summary>Where Show puts the notice when it is given no screen (a screen that is open may set it; the scene's
        /// UI document's root else, never the keyboard lift's: ReportHooks.SceneRoot).</summary>
        public static Func<VisualElement> Layer;

        /// <summary>The notice shown now (null: none).</summary>
        public static BanNotice Current { get; private set; }

        /// <summary>The notice has gone (OK, the X, Android back, or the screen under it went).</summary>
        public event Action Closed;

        /// <summary>The ban as the server sent it: until when (unix s; 0 for good), its level, its reason code.</summary>
        public long UntilS { get; }
        public long Level { get; }
        public string Reason { get; }
        public bool IsClosed { get; private set; }

        /// <summary>The header's X (node "Close").</summary>
        public UiButton X { get; }
        public Label TitleLabel { get; }
        public Label Why { get; }
        public Label Until { get; }
        public Label Training { get; }
        public UiButton Ok { get; }

        public BanNotice(long untilS, long level, string reason)
        {
            UntilS = untilS;
            Level = level;
            Reason = reason ?? "";
            name = "BanNotice";
            UiKit.FullRect(this);
            pickingMode = PickingMode.Position;                  // mouse_filter STOP: the screen under it takes no touch
            Add(UiKit.FullRect(UiKit.BlurShade(0.72f)));
            var frame = new UiBox(true) { name = "Frame" };
            frame.Separation = 0;
            frame.style.position = Position.Absolute;
            frame.style.left = Length.Percent(50f);
            frame.style.top = Length.Percent(50f);
            frame.style.width = WIDTH;
            frame.style.marginLeft = -WIDTH * 0.5f;
            frame.style.translate = new Translate(0f, Length.Percent(-50f));
            Add(frame);
            var head = UiKit.PopupHeader(BanWords.TITLE, 24, 56f);
            X = (UiButton)UiKit.Child(head, "Close");
            X.Pressed += Close;
            TitleLabel = (Label)UiKit.Child(UiKit.Child(head, "Strip"), "Title");
            frame.AddChild(head);
            var panel = UiKit.PopupBody();
            frame.AddChild(panel);
            var v = new UiBox(true);
            v.Separation = 12;
            panel.AddChild(v);
            Why = Wrapped(UiKit.Label(BanWords.Why(Reason), 22, UiKit.TEXT, "bold"), "BanWhy");
            v.AddChild(Why);
            Until = Wrapped(UiKit.Label(BanWords.Until(untilS), 21, UiKit.ACCENT, "bold"), "BanUntil");
            v.AddChild(Until);
            Training = Wrapped(UiKit.Label(BanWords.TRAINING, 18, UiKit.TEXT_DIM, "semi"), "BanTraining");
            v.AddChild(Training);
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            v.AddChild(row);
            Ok = UiKit.Button(BanWords.OK, 22, "primary", new Vector2(190f, UiKit.TOUCH_MIN));
            Ok.name = "BanOk";
            Ok.Pressed += Close;
            row.AddChild(Ok);
            RegisterCallback<DetachFromPanelEvent>(_ => Gone());
            UiKit.FadeIn(this, FADE_S);
        }

        static Label Wrapped(Label l, string nodeName)
        {
            l.name = nodeName;
            l.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetCustomMinimumSize(l, new Vector2(TEXT_W, 0f));
            return l;
        }

        /// <summary>The notice for a ban (MatchSearch's BanUntil, BanLevel, BanReason) over Layer's screen (the scene's
        /// root while none is set); the one shown before goes. Logs "[LoneWolf] ban notice: ...".</summary>
        public static BanNotice Show(long untilS, long level, string reason) =>
            Show(untilS, level, reason, Layer?.Invoke() ?? ReportHooks.SceneRoot());

        /// <summary>The notice over `over` (a full-screen element, as its last child); null and nothing shown without one.</summary>
        public static BanNotice Show(long untilS, long level, string reason, VisualElement over)
        {
            if (over == null)
                return null;
            Current?.Close();
            var notice = new BanNotice(untilS, level, reason);
            Current = notice;
            notice.Closed += () =>
            {
                if (Current == notice)
                    Current = null;
            };
            over.Add(notice);
            string line = GStr.Format("[LoneWolf] ban notice: %s, %s, level %d", notice.Reason != "" ? notice.Reason : "-",
                BanWords.Until(untilS), level);
            if (Services.TryGet<ILog>(out var log))
                log.Print(line);
            else
                Debug.Log(line);
            return notice;
        }

        /// <summary>The notice over the UI `screen` is in: over its parent (the UI document's root: a screen that keeps
        /// its own layers on top of its children keeps them under the notice), over `screen` itself when it has none;
        /// null, and nothing shown, without a screen.</summary>
        public static BanNotice ShowOver(VisualElement screen, long untilS, long level, string reason) =>
            Show(untilS, level, reason, screen == null ? null : screen.parent ?? screen);

        /// <summary>Android back: closes the notice shown (true), else false (the screen's own back goes on).</summary>
        public static bool Back()
        {
            if (Current == null)
                return false;
            Current.Close();
            return true;
        }

        /// <summary>OK, the X: the notice goes.</summary>
        public void Close()
        {
            if (IsClosed)
                return;
            IsClosed = true;
            RemoveFromHierarchy();
            Closed?.Invoke();
        }

        /// <summary>The screen under it went (the notice left the panel with it): closed as well.</summary>
        void Gone()
        {
            if (IsClosed)
                return;
            IsClosed = true;
            Closed?.Invoke();
        }

        /// <summary>Tests: no notice, no layer.</summary>
        public static void ResetForTests()
        {
            Current = null;
            Layer = null;
        }
    }
}
