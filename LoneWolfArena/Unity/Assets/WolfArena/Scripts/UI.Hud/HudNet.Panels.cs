// HudNet's panels and drawings (hud lane): hud_net.gd's chat panel (open_panel, set_channel, _restyle, close_panel),
// quick bubble (open_bubble, _fill_bubble, close_bubble) and MIC MODE (open_voice_popup with voice_buttons.gd's
// open_popup in a match, _item, _mute_row, ModeIcon, SpeakingMark), built with the UI kit as children of the layer's
// element (UI Toolkit takes their taps while the HUD's own input is off); voice_buttons.gd's draw_mic, draw_speaker,
// _people and _slash; net_ping.gd's draw and wifi (the match HUD's ping); hud_net.gd's draw_sticker. Godot's CheckBox
// (PUSH TO TALK) is a toggle button with a drawn tick box.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Net;
using WolfArena.Game;

namespace WolfArena.UI.Hud
{
    public sealed partial class HudNet
    {
        /// VoiceButtons.ITEM: a MIC MODE item.
        public static readonly Vector2 ITEM = new Vector2(78f, 70f);
        /// VoiceButtons.OPEN_GRACE_MS: a popup ignores the rest of the tap that opened it (phones send a tap twice).
        public const double OPEN_GRACE_MS = 300.0;

        UiPanel panel;                 // the chat panel while it is open
        UiLineEdit field;
        Label panelNote;
        UiButton tabTeam, tabAll;      // _tabs: the panel's TEAM / ALL while it has them
        Rect panelGuess;               // the panel's rect before it is laid out (no UI panel: the tests)
        UiPanel bubble;                // the quick-chat bubble's panel while it is open
        VisualElement voicePopup;      // MIC MODE's full-screen catcher while it is open
        double popupOpened;
        readonly List<Canvas2D> marks = new List<Canvas2D>(4);
        readonly Vector2[] speakerPoly = new Vector2[6];
        static readonly Vector2[] StickerTri = new Vector2[3];     // (drawn on the main thread only)

        /// The chat panel, the quick bubble and MIC MODE while they are open (null: closed).
        public VisualElement ChatPanel => panel;
        public VisualElement QuickBubble => bubble;
        public VisualElement VoicePopup => voicePopup;

        /// The open chat panel's rect on the canvas.
        public Rect PanelRect()
        {
            if (panel == null)
                return default;
            Rect wb = panel.worldBound;
            return wb.width > 0f && wb.height > 0f ? wb : panelGuess;
        }

        /// The open bubble's rect on the canvas (x 0.405 - 0.61, y 0.32 - 0.81 of the screen).
        public Rect BubbleRect()
        {
            if (bubble == null)
                return default;
            Rect wb = bubble.worldBound;
            if (wb.width > 0f && wb.height > 0f)
                return wb;
            Vector2 vs = Size;
            return new Rect(vs.x * 0.405f, vs.y * 0.32f, vs.x * 0.205f, vs.y * 0.49f);
        }

        // ------------------------------------------------------------------ the chat panel

        public void OpenPanel()
        {
            if (panel != null || !ChatOn)
                return;
            hud.ReleaseAll();
            hud.SetProcessInput(false);          // the panel's buttons and text field get the touches
            panel = new UiPanel { name = "ChatPanel" };
            panel.Panel = UiKit.Box(UiColor.WithAlpha(UiKit.GLASS, 0.9f), 10, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 12f);
            ButtonCenters();
            Vector2 at = CenterOf("talk", out Vector2 t) ? t : CenterOf("chat", out Vector2 ch) ? ch : new Vector2(240f, 40f);
            var pos = new Vector2(Mathf.Clamp(at.x - R * 1.2f, 8f, Math.Max(hud.Size.x - 560f, 8f)), at.y + R + 26f);
            Place(panel, pos);
            Host.Add(panel);
            var v = new UiBox(true) { Separation = 8 };
            panel.AddChild(v);
            tabTeam = tabAll = null;
            KeepTeamChannel();                   // [sp-talk] TEAM while ALL is hidden (HudNet.Talk.cs)
            bool tabs = TeamTabs() && AllTab();  // [sp-talk] (no ALL tab while talk with strangers is off)
            if (tabs)
            {
                // TEAM first (the default), then ALL: where the next line goes.
                var row = new UiBox(false) { name = "ChatTabs", Separation = 6 };
                v.AddChild(row);
                tabTeam = TabButton(row, "team");
                tabAll = TabButton(row, "all");
            }
            var top = new UiBox(false) { Separation = 8 };
            v.AddChild(top);
            field = new UiLineEdit { name = "ChatField" };
            field.MaxLength = (int)HudNetRules.MATCH_MAX;
            field.PlaceholderText = !tabs ? LoneHint() : channel == "team" ? "MESSAGE TO YOUR TEAM" : "MESSAGE TO EVERYONE";   // [sp-talk] LoneHint
            UiLayout.SetCustomMinimumSize(field, new Vector2(300f, 52f));
            field.AddThemeFontOverride("bold");
            field.AddThemeFontSizeOverride(20);
            field.TextSubmitted += s => Send(s);
            top.AddChild(field);
            UiButton send = UiKit.Button("SEND", 18, "primary", new Vector2(96f, 52f));
            send.name = "ChatSend";
            send.Pressed += () => Send(field != null ? field.Text : "");
            top.AddChild(send);
            UiButton x = UiKit.Button("X", 18, "dark", new Vector2(56f, 52f));
            x.name = "ChatClose";
            x.Pressed += ClosePanel;
            top.AddChild(x);
            panelNote = UiKit.Label("QUICK MESSAGES", 15, UiKit.TEXT_DIM, "bold");
            v.AddChild(panelNote);
            var grid = new UiGrid { Columns = 2, HSeparation = 8, VSeparation = 8 };
            v.AddChild(grid);
            IReadOnlyList<string> quick = HudNetRules.QUICK;
            for (int i = 0; i < quick.Count; i++)
            {
                string q = quick[i];
                UiButton b = UiKit.Button(q, 17, "dark", new Vector2(226f, 48f));
                b.name = "Quick_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                b.Pressed += () => Send(q);
                grid.Add(b);
            }
            grid.Sort();
            int rows = (quick.Count + 1) / 2;
            panelGuess = new Rect(pos, new Vector2(24f + 468f, 14.4f + (tabs ? 48f : 0f) + 60f + 28f + rows * 56f - 8f));
        }

        UiButton TabButton(UiBox row, string ch)
        {
            UiButton tb = UiKit.Button(GStr.ToUpper(ch), 17, channel == ch ? "primary" : "dark", new Vector2(110f, 40f));
            tb.name = "Tab_" + ch;
            tb.Pressed += () => SetChannel(ch);
            row.AddChild(tb);
            return tb;
        }

        /// _restyle(b, style): a button takes another UiKit.Button style (its boxes and text colours).
        static void Restyle(UiButton b, string style)
        {
            UiButton tmp = UiKit.Button(b.text, 17, style, b.CustomMinimumSize);
            foreach (string st in new[] { "normal", "hover", "pressed", "hover_pressed", "disabled" })
            {
                StyleBox box = tmp.GetThemeStyleboxOverride(st);
                if (box != null)
                    b.AddThemeStyleboxOverride(st, box);
            }
            foreach (KeyValuePair<string, Color> kv in tmp.ColorOverrides)
                b.AddThemeColorOverride(kv.Key, kv.Value);
            b.AddThemeFontOverride(tmp.FontKind);
            b.style.fontSize = tmp.style.fontSize;
            b.MarkDirtyRepaint();
        }

        public void ClosePanel()
        {
            if (panel == null)
                return;
            field?.ReleaseFocus();               // (DisplayServer.virtual_keyboard_hide)
            panel.RemoveFromHierarchy();
            panel = null;
            field = null;
            panelNote = null;
            tabTeam = tabAll = null;
            if (bubble == null && voicePopup == null)
                hud.SetProcessInput(true);
        }

        // ------------------------------------------------------------------ the quick bubble

        /// The bubble's panel (x 0.405 - 0.61, y 0.32 - 0.81 of the screen): a tab column (QUICK, STICKERS and, with
        /// teammates, TEAM / ALL) and the tab's big rows.
        public void OpenBubble()
        {
            if (bubble != null || !ChatOn)
                return;
            if (panel != null)
                ClosePanel();                   // (the stick and FIRE stay under their thumbs: a phrase is no reason to stand still)
            Vector2 vs = Size;
            bubble = new UiPanel { name = "QuickBubble" };
            bubble.Panel = UiKit.Box(UiColor.WithAlpha(UiKit.GLASS, 0.92f), 10, 1, UiColor.WithAlpha(UiKit.LINE, 0.16f), 8f);
            Place(bubble, new Vector2(vs.x * 0.405f, vs.y * 0.32f));
            UiLayout.SetCustomMinimumSize(bubble, new Vector2(vs.x * 0.205f, vs.y * 0.49f));
            bubble.style.height = vs.y * 0.49f;
            Host.Add(bubble);
            FillBubble();
        }

        void FillBubble()
        {
            bubble.Clear();
            var h = new UiBox(false) { Separation = 6 };
            bubble.AddChild(h);
            var tabs = new UiBox(true) { Separation = 6 };
            h.AddChild(tabs);
            bool toAll = AllTab();               // [sp-talk] stickers and ALL reach everyone: hidden while talk with strangers is off
            if (!toAll && bubbleTab == "stickers")
                bubbleTab = "quick";
            KeepTeamChannel();
            BubbleTabButton(tabs, "quick", "QUICK");
            if (toAll)
                BubbleTabButton(tabs, "stickers", "STICK");
            if (TeamTabs() && toAll)
            {
                UiButton sw = UiKit.Button(channel == "team" ? "TEAM" : "ALL", 12, "light", new Vector2(64f, 52f));
                sw.name = "BubbleChannel";
                sw.Pressed += () =>
                {
                    SetChannel(channel == "team" ? "all" : "team");
                    FillBubble();
                };
                tabs.AddChild(sw);
            }
            var sc = new UiScroll();
            UiLayout.SetSizeFlagsHorizontal(sc, UiLayout.SIZE_EXPAND_FILL);
            UiKit.StyleScroll(sc);
            h.AddChild(sc);
            var rows = new UiBox(true) { Separation = 6 };
            UiLayout.SetSizeFlagsHorizontal(rows, UiLayout.SIZE_EXPAND_FILL);
            sc.Add(rows);
            if (bubbleTab == "stickers")
            {
                var grid = new UiGrid { Columns = 2, HSeparation = 6, VSeparation = 6 };
                rows.AddChild(grid);
                IReadOnlyList<string> stickers = HudNetRules.STICKERS;
                for (int i = 0; i < stickers.Count; i++)
                {
                    long id = i;
                    var b = new UiButton { name = "Sticker_" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), focusable = false };
                    b.CustomMinimumSize = new Vector2(76f, 76f);
                    b.AddThemeStyleboxOverride("normal", UiKit.Box(UiColor.WithAlpha(UiKit.LINE, 0.06f), 8, 0, Color.clear, 0f));
                    b.AddThemeStyleboxOverride("pressed", UiKit.Box(UiColor.WithAlpha(UiKit.LINE, 0.3f), 8, 0, Color.clear, 0f));
                    b.AddThemeStyleboxOverride("hover", UiKit.Box(UiColor.WithAlpha(UiKit.LINE, 0.1f), 8, 0, Color.clear, 0f));
                    var art = new Canvas2D(fonts);
                    art.Draw += ci => DrawSticker(ci, ci.Size * 0.5f, 28f, id);
                    b.Add(art);
                    b.Pressed += () => SendSticker(id);
                    grid.Add(b);
                }
                grid.Sort();
                UiKit.DragScroll(sc, rows);
                return;
            }
            if (TeamTabs())
            {
                foreach (long id in TEAM_FIRST)
                    QuickRow(rows, id);
                for (int i = 0; i < HudNetRules.TEAM_QUICK.Count; i++)
                    if (Array.IndexOf(TEAM_FIRST, HudNetRules.TEAM_BASE + i) < 0)
                        QuickRow(rows, HudNetRules.TEAM_BASE + i);
            }
            for (int i = 0; i < HudNetRules.QUICK.Count; i++)
                QuickRow(rows, i);
            UiKit.DragScroll(sc, rows);
        }

        void BubbleTabButton(UiBox tabs, string key, string caption)
        {
            UiButton b = UiKit.Button(caption, 12, bubbleTab == key ? "primary" : "dark", new Vector2(64f, 52f));
            b.name = "BubbleTab_" + key;
            b.Pressed += () =>
            {
                bubbleTab = key;
                FillBubble();
            };
            tabs.AddChild(b);
        }

        /// The bubble's first rows with team-mates (NetChat.TEAM_QUICK's ids): ENEMY HERE, PUSH NOW, FALL BACK, NEED BACKUP, COVER ME,
        /// ON MY WAY, HOLD, THANKS. The team's other phrases and everyone's come after them.
        static readonly long[] TEAM_FIRST = { ENEMY_HERE, 107, 103, NEED_BACKUP, 104, 102, 106, THANKS };
        /// A phrase's row (pixels of the canvas, 720 high) and its letters.
        const float ROW_H = 64f;
        const int ROW_FS = 18;

        void QuickRow(UiBox rows, long id)
        {
            UiButton b = UiKit.Button(HudNetRules.QuickText(id), ROW_FS, "dark", new Vector2(0f, ROW_H));
            b.name = "BubbleQuick_" + id.ToString(System.Globalization.CultureInfo.InvariantCulture);
            b.style.unityTextAlign = TextAnchor.MiddleLeft;     // (alignment LEFT)
            b.Pressed += () => SendQuick(id);
            rows.AddChild(b);
        }

        void ToggleBubble()
        {
            if (bubble != null)
                CloseBubble();
            else
                OpenBubble();
        }

        public void CloseBubble()
        {
            if (bubble == null)
                return;
            bubble.RemoveFromHierarchy();
            bubble = null;
            if (panel == null && voicePopup == null)
                hud.SetProcessInput(true);
        }

        // ------------------------------------------------------------------ MIC MODE

        /// MIC MODE beside the column; the HUD's own touches are off while it is open (a tap outside closes it).
        public void OpenVoicePopup()
        {
            if (voicePopup != null || voice == null)
                return;
            if (panel != null)
                ClosePanel();
            CloseBubble();
            hud.ReleaseAll();
            hud.SetProcessInput(false);
            ButtonCenters();
            Vector2 at = CenterOf("mic", out Vector2 mc) ? mc : new Vector2(260f, 120f);
            voicePopup = OpenPopup(at + new Vector2(R + 12f, -R));
        }

        /// VoiceButtons.open_popup(host, "mic", at, true): MIC MODE with its top-left at `at`: OFF / ALL (GROUP too with
        /// teammates), PUSH TO TALK and the channel's players with their MUTE. Returns its full-screen catcher: a tap
        /// beside the box closes it (not the rest of the tap that opened it).
        VisualElement OpenPopup(Vector2 at)
        {
            var catcher = new VisualElement { name = "VoicePopup", pickingMode = PickingMode.Position };
            catcher.style.position = Position.Absolute;
            catcher.style.left = 0f;
            catcher.style.top = 0f;
            catcher.style.right = 0f;
            catcher.style.bottom = 0f;
            popupOpened = time;
            catcher.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target != catcher)
                    return;                // (a tap on the box or one of its tiles)
                e.StopPropagation();
                TapBeside();
            });
            Host.Add(catcher);
            var box = new UiPanel { name = "MicModeBox" };
            box.Panel = UiKit.Box(UiColor.WithAlpha(UiKit.GLASS, 0.95f), 6, 0, new Color(0f, 0f, 0f, 0f), 10f);
            Place(box, at);
            box.RegisterCallback<GeometryChangedEvent>(_ => KeepOnScreen(box, at));
            catcher.Add(box);
            var v = new UiBox(true) { Separation = 6 };
            box.AddChild(v);
            v.AddChild(UiKit.Label("MIC MODE", 15, UiKit.TEXT, "bold"));
            var row = new UiBox(false) { Separation = 4 };
            v.AddChild(row);
            int current = MicMode();
            long mates = link != null && link.InSession ? link.VoiceMates() : 0;     // (NetVoice.mates() in a match)
            int modes = mates == 0 ? 2 : 3;          // (the reference: no GROUP without teammates)
            bool toAll = TalkToAll();                // [sp-talk] voice to everyone: hidden while talk with strangers is off,
            for (int m = 0; m < modes; m++)          // where the mic's ALL reaches the teammates as GROUP does (NetVoice.SendMode)
            {
                int mode = m;              // OFF, ALL, GROUP
                if (mode == HudNetRules.ALL && !toAll)
                    continue;
                UiButton b = Item(mode, mode == current || (!toAll && mode == HudNetRules.GROUP && current == HudNetRules.ALL));
                b.Pressed += () =>
                {
                    HUD.Play("ui_click", -6.0);
                    voice.SetMicMode(mode);
                    CloseVoicePopup();
                };
                row.AddChild(b);
            }
            v.AddChild(PushToTalkBox());
            ChannelPlayers(players);
            if (players.Count > 0)
            {
                v.AddChild(UiKit.Label("PLAYERS", 13, UiKit.TEXT_DIM, "bold"));
                for (int i = 0; i < players.Count; i++)
                    v.AddChild(MuteRow(players[i].Id, players[i].Name));
            }
            return catcher;
        }

        /// The catcher's tap (beside the box): closes MIC MODE, unless it is the rest of the tap that opened it.
        public void TapBeside()
        {
            if (voicePopup == null || (time - popupOpened) * 1000.0 < OPEN_GRACE_MS)
                return;
            CloseVoicePopup();
        }

        void KeepOnScreen(VisualElement box, Vector2 at)
        {
            Vector2 vs = Size;
            Vector2 s = box.layout.size;
            if (float.IsNaN(s.x) || float.IsNaN(s.y))
                return;
            var p = new Vector2(Mathf.Clamp(at.x, 8f, Math.Max(vs.x - s.x - 8f, 8f)), Mathf.Clamp(at.y, 8f, Math.Max(vs.y - s.y - 8f, 8f)));
            if (box.style.left.value.value != p.x || box.style.top.value.value != p.y)
                Place(box, p);
        }

        public void CloseVoicePopup()
        {
            if (voicePopup == null)
                return;
            voicePopup.RemoveFromHierarchy();
            voicePopup = null;
            marks.Clear();
            if (panel == null && bubble == null)
                hud.SetProcessInput(true);
        }

        /// One mode: its icon over its name; the chosen one yellow.
        UiButton Item(int m, bool chosen)
        {
            var b = new UiButton { name = "Mic_" + HudNetRules.MODE_NAMES[m], focusable = false };
            b.CustomMinimumSize = ITEM;
            b.Flat = true;
            Color ink = chosen ? UiKit.TEXT : UiKit.TEXT_DIM;
            VisualElement icon = Drawn(new Vector2(36f, 36f), ci =>
                DrawMic(ci, ci.Size * 0.5f, 17f, ink, m == HudNetRules.OFF, m == HudNetRules.GROUP), out _);
            icon.style.position = Position.Absolute;
            icon.style.left = ITEM.x * 0.5f - 18f;
            icon.style.top = 6f;
            b.Add(icon);
            Label l = UiKit.Label(HudNetRules.MODE_WORDS[m], 15, ink, "bold");
            l.pickingMode = PickingMode.Ignore;
            l.style.unityTextAlign = TextAnchor.MiddleCenter;
            l.style.position = Position.Absolute;
            l.style.left = 0f;
            l.style.top = 44f;
            l.style.width = ITEM.x;
            l.style.height = 22f;
            b.Add(l);
            return b;
        }

        /// PUSH TO TALK (Godot's CheckBox: the tick box, then the text; TEXT_DIM, ACCENT while ticked).
        UiButton PushToTalkBox()
        {
            var ptt = new UiButton { name = "PushToTalk", text = "PUSH TO TALK", focusable = false, ToggleMode = true };
            foreach (string st in UiButton.STYLE_NAMES)
                ptt.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            ptt.ButtonPressed = PushToTalk();
            ptt.AddThemeFontOverride("bold");
            ptt.AddThemeFontSizeOverride(15);
            ptt.AddThemeColorOverride("font_color", UiKit.TEXT_DIM);
            ptt.AddThemeColorOverride("font_hover_color", UiKit.TEXT_DIM);
            ptt.AddThemeColorOverride("font_pressed_color", UiKit.TEXT);
            ptt.AddThemeColorOverride("font_hover_pressed_color", UiKit.TEXT);
            ptt.style.unityTextAlign = TextAnchor.MiddleLeft;
            ptt.style.paddingLeft = 26f;
            ptt.CustomMinimumSize = new Vector2(0f, 32f);
            VisualElement tick = Drawn(new Vector2(18f, 18f), ci =>
            {
                var r = new Rect(1f, 1f, 16f, 16f);
                ci.DrawRect(r, UiColor.WithAlpha(UiKit.LINE, 0.08f));
                ci.DrawRect(r, ptt.ButtonPressed ? UiKit.ACCENT : UiColor.WithAlpha(UiKit.LINE, 0.4f), false, 1.5f);
                if (ptt.ButtonPressed)
                    ci.DrawRect(new Rect(4.5f, 4.5f, 9f, 9f), UiKit.ACCENT);
            }, out Canvas2D tickCanvas);
            tick.style.position = Position.Absolute;
            tick.style.left = 2f;
            tick.style.top = 7f;
            ptt.Add(tick);
            ptt.Toggled += on =>
            {
                voice?.SetPushToTalk(on);
                tickCanvas.QueueRedraw();
            };
            return ptt;
        }

        /// A player of the channel: the speaking mark, the name, MUTE / MUTED (a blocked one stays MUTED).
        UiBox MuteRow(string id, string who)
        {
            var h = new UiBox(false) { name = "Voice_" + (id.Length > 8 ? id.Substring(0, 8) : id), Separation = 8 };
            VisualElement mark = Drawn(new Vector2(18f, 30f), ci => DrawSpeakingMark(ci, id), out Canvas2D markCanvas);
            marks.Add(markCanvas);
            h.AddChild(mark);
            Label l = UiKit.Label(who, 15, UiKit.TEXT, "semi");
            UiLayout.SetCustomMinimumSize(l, new Vector2(150f, 30f));
            l.style.width = 150f;
            l.style.overflow = Overflow.Hidden;  // (clip_text)
            h.AddChild(l);
            bool blocked = id != "" && Blocked(id);
            UiButton b = UiKit.Button(IsMuted(id) ? "MUTED" : "MUTE", 14, "dark", new Vector2(86f, 34f));
            b.name = "Mute";
            b.Disabled = blocked;
            b.Pressed += () =>
            {
                HudNetRules.SetMuted(id, !IsMuted(id));
                b.text = IsMuted(id) ? "MUTED" : "MUTE";
            };
            h.AddChild(b);
            return h;
        }

        /// SpeakingMark: a small sound mark that lights while that player speaks. [sp-voice, Unity only] While they talk
        /// (their speaking indicator shows: TalkOf, stepped by Tick) it buzzes in a sound ring, the bars as loud as the
        /// voice, as the lobby popup's rows do (SpeakingMark.DrawBuzzing; calm: the lit bars standing still in a steady
        /// ring); else Godot's bars as ported. Public for the tests.
        public void DrawSpeakingMark(ICanvas2D ci, string id)
        {
            TalkPulse tp = pulses.Showing(id);
            if (tp != null && !preview)
            {
                SpeakingMark.DrawBuzzing(ci, ci.Size, tp, CalmMotion.Calm);
                return;
            }
            bool on = Speaking(id);
            Color col = on ? UiKit.ONLINE : UiColor.WithAlpha(UiKit.LINE, 0.25f);
            Vector2 c = ci.Size * 0.5f;
            for (int i = 0; i < 3; i++)
            {
                float h = on ? 6f + 5f * (i % 2 + 1) : 4f;
                ci.DrawRect(new Rect(c.x - 7f + i * 5f, c.y - h * 0.5f, 3f, h), col);
            }
        }

        /// A box `size` big (it takes its room in a row) with a canvas over it that `draw` draws on.
        VisualElement Drawn(Vector2 size, Action<ICanvas2D> draw, out Canvas2D cv)
        {
            var box = new VisualElement { pickingMode = PickingMode.Ignore };
            box.style.flexShrink = 0f;
            box.style.width = size.x;
            box.style.height = size.y;
            UiLayout.SetCustomMinimumSize(box, size);
            cv = Canvas2D.ForMatch(fonts, "NetPanelArt", draw);
            box.Add(cv);
            return box;
        }

        static void Place(VisualElement e, Vector2 pos)
        {
            e.style.position = Position.Absolute;
            e.style.left = pos.x;
            e.style.top = pos.y;
        }

        // ------------------------------------------------------------------ voice_buttons.gd's icons

        /// A microphone (outline head, stand), a red slash when `off`, a people mark for `group`.
        public static void DrawMic(ICanvas2D ci, Vector2 c, float r, Color ink, bool off = false, bool group = false)
        {
            float w = r * 0.36f;
            float top = c.y - r * 0.55f;
            RoundOutline(ci, new Rect(c.x - w * 0.5f, top, w, r * 0.62f), (int)(w * 0.5f), ink, 2f);
            ci.DrawArc(new Vector2(c.x, top + r * 0.36f), r * 0.34f, 0.1f, Mathf.PI - 0.1f, 14, ink, 2f, true);
            ci.DrawLine(new Vector2(c.x, top + r * 0.7f), new Vector2(c.x, c.y + r * 0.42f), ink, 2f);
            ci.DrawLine(new Vector2(c.x - r * 0.2f, c.y + r * 0.42f), new Vector2(c.x + r * 0.2f, c.y + r * 0.42f), ink, 2f);
            if (group)
                People(ci, c + new Vector2(r * 0.5f, r * 0.18f), r * 0.3f, ink);
            if (off)
                Slash(ci, c, r);
        }

        /// A speaker with two waves, a red slash when `off`, a people mark for `group`.
        public void DrawSpeaker(ICanvas2D ci, Vector2 c, float r, Color ink, bool off = false, bool group = false)
        {
            float x = c.x - r * 0.48f;
            speakerPoly[0] = new Vector2(x, c.y - r * 0.16f);
            speakerPoly[1] = new Vector2(x + r * 0.22f, c.y - r * 0.16f);
            speakerPoly[2] = new Vector2(x + r * 0.5f, c.y - r * 0.42f);
            speakerPoly[3] = new Vector2(x + r * 0.5f, c.y + r * 0.42f);
            speakerPoly[4] = new Vector2(x + r * 0.22f, c.y + r * 0.16f);
            speakerPoly[5] = new Vector2(x, c.y + r * 0.16f);
            ci.DrawColoredPolygon(speakerPoly, ink);
            if (!off)
            {
                for (int i = 0; i < (group ? 1 : 2); i++)
                    ci.DrawArc(new Vector2(x + r * 0.5f, c.y), r * (0.24f + 0.2f * i), -0.9f, 0.9f, 12, ink, 2f, true);
            }
            if (group)
                People(ci, c + new Vector2(r * 0.42f, r * 0.2f), r * 0.3f, ink);
            if (off)
                Slash(ci, c, r);
        }

        static void People(ICanvas2D ci, Vector2 c, float s, Color ink)
        {
            ci.DrawCircle(c + new Vector2(0f, -s * 0.55f), s * 0.38f, ink, true, -1f, true);
            ci.DrawArc(c + new Vector2(0f, s * 0.55f), s * 0.7f, Mathf.PI, Mathf.PI * 2f, 10, ink, 2f, true);
        }

        static void Slash(ICanvas2D ci, Vector2 c, float r)
        {
            ci.DrawLine(c + new Vector2(-r * 0.55f, -r * 0.55f), c + new Vector2(r * 0.55f, r * 0.55f), new Color(0f, 0f, 0f, 0.7f), 5f, true);
            ci.DrawLine(c + new Vector2(-r * 0.55f, -r * 0.55f), c + new Vector2(r * 0.55f, r * 0.55f), UiKit.BAD, 2.5f, true);
        }

        /// draw_style_box(UI.box(clear, radius, border, ink, 0), rect): a rounded rect's border, `width` wide inside it.
        static void RoundOutline(ICanvas2D ci, Rect rect, int radius, Color ink, float width)
        {
            float half = width * 0.5f;
            var r = new Rect(rect.x + half, rect.y + half, rect.width - width, rect.height - width);
            float k = Math.Max(Math.Min(radius, Math.Min(rect.width, rect.height) * 0.5f) - half, 0f);
            float pi = Mathf.PI;
            ci.DrawArc(new Vector2(r.xMin + k, r.yMin + k), k, pi, pi * 1.5f, 6, ink, width, true);
            ci.DrawArc(new Vector2(r.xMax - k, r.yMin + k), k, pi * 1.5f, pi * 2f, 6, ink, width, true);
            ci.DrawArc(new Vector2(r.xMax - k, r.yMax - k), k, 0f, pi * 0.5f, 6, ink, width, true);
            ci.DrawArc(new Vector2(r.xMin + k, r.yMax - k), k, pi * 0.5f, pi, 6, ink, width, true);
            ci.DrawLine(new Vector2(r.xMin + k, r.yMin), new Vector2(r.xMax - k, r.yMin), ink, width, true);
            ci.DrawLine(new Vector2(r.xMax, r.yMin + k), new Vector2(r.xMax, r.yMax - k), ink, width, true);
            ci.DrawLine(new Vector2(r.xMax - k, r.yMax), new Vector2(r.xMin + k, r.yMax), ink, width, true);
            ci.DrawLine(new Vector2(r.xMin, r.yMax - k), new Vector2(r.xMin, r.yMin + k), ink, width, true);
        }

        // ------------------------------------------------------------------ net_ping.gd's drawing

        /// NetPing.draw(ci, pos, h, ms, font_size, alpha, bars_only): the wifi mark and the number (`label`) from `pos`
        /// (left end, vertical centre), the mark `h` px tall; returns the width.
        public static double DrawPingMark(ICanvas2D ci, Vector2 pos, float h, long ms, int fontSize, string label, float alpha = 1f,
            bool barsOnly = false)
        {
            Color col = C(HudNetRules.PingColor(ms));
            double w = Wifi(ci, new Vector2(pos.x + h * 0.6f, pos.y + h * 0.42f), h, (int)HudNetRules.PingBars(ms) - 1, col, alpha);
            double x = pos.x + w + h * 0.22;
            if (barsOnly)
                return x - pos.x;
            double tw = HudDraw.Text(ci, label, new Vector2((float)x, pos.y + h * 0.04f), fontSize, A(col, alpha), 0, 3, "bold");
            return x - pos.x + tw;
        }

        /// NetPing.wifi: a dot at `bas` (its bottom centre) and three arcs over it, `h` px tall; the first `lit` arcs in
        /// `col`, the others dim. Returns its width.
        public static double Wifi(ICanvas2D ci, Vector2 bas, float h, int lit, Color col, float alpha = 1f)
        {
            Color on = A(col, col.a * alpha);
            GColor unlit = HudNetRules.PING_UNLIT;
            var off = new Color(unlit.r, unlit.g, unlit.b, unlit.a * alpha);
            float dot = Math.Max(h * 0.09f, 1.5f);
            Vector2 c = bas - new Vector2(0f, dot);
            float lw = Math.Max(h * 0.12f, 1.6f);
            var shade = new Color(0f, 0f, 0f, 0.45f * alpha);       // (readable on a bright sky)
            ci.DrawCircle(c, dot + 1f, shade);
            ci.DrawCircle(c, dot, lit >= 0 ? on : off);
            for (int i = 0; i < 3; i++)
                ci.DrawArc(c, h * (0.34f + 0.29f * i), -Mathf.PI * 0.75f, -Mathf.PI * 0.25f, 14, shade, lw + 2f, true);
            for (int i = 0; i < 3; i++)
                ci.DrawArc(c, h * (0.34f + 0.29f * i), -Mathf.PI * 0.75f, -Mathf.PI * 0.25f, 14, i < lit ? on : off, lw, true);
            return h * 1.2;
        }

        // ------------------------------------------------------------------ stickers

        /// draw_sticker: one of our own stickers (NetChat.STICKERS) drawn at `c`, radius `r`: a round face or a hand.
        public static void DrawSticker(ICanvas2D ci, Vector2 c, float r, long id)
        {
            var face = new Color(1.0f, 0.8f, 0.22f);
            var ink = new Color(0.12f, 0.08f, 0.05f);
            float pi = Mathf.PI;
            switch (id)
            {
                case 0:      // thumbs up: a fist with the thumb raised
                    ci.DrawRect(new Rect(c + new Vector2(-r * 0.55f, -r * 0.05f), new Vector2(r * 1.0f, r * 0.75f)), face);
                    ci.DrawRect(new Rect(c + new Vector2(-r * 0.2f, -r * 0.8f), new Vector2(r * 0.32f, r * 0.8f)), face);
                    ci.DrawRect(new Rect(c + new Vector2(-r * 0.85f, 0f), new Vector2(r * 0.25f, r * 0.65f)), new Color(0.3f, 0.6f, 1.0f));
                    return;
                case 4:      // wave: an open hand
                    ci.DrawCircle(c + new Vector2(0f, r * 0.25f), r * 0.5f, face);
                    for (int i = 0; i < 4; i++)
                        ci.DrawRect(new Rect(c + new Vector2(-r * 0.48f + i * r * 0.26f, -r * 0.75f), new Vector2(r * 0.2f, r * 0.75f)), face);
                    ci.DrawArc(c + new Vector2(r * 0.2f, -r * 0.2f), r * 1.0f, -1.2f, -0.4f, 8, UiColor.WithAlpha(UiKit.LINE, 0.7f), 2f);
                    return;
                case 5:      // GG on a round badge
                    ci.DrawCircle(c, r, new Color(0.3f, 0.75f, 0.45f));
                    HudDraw.Text(ci, "GG", c + new Vector2(0f, 1f), (int)(r * 0.9f), Color.white, 1, 2, "heavy");
                    return;
            }
            ci.DrawCircle(c, r, face);
            float eyeY = c.y - r * 0.2f;
            switch (id)
            {
                case 1:      // laugh: closed eyes, a wide open mouth
                    for (int s = -1; s <= 1; s += 2)
                        ci.DrawArc(new Vector2(c.x + s * r * 0.35f, eyeY + 2f), r * 0.16f, pi, pi * 2f, 8, ink, 2.5f);
                    StickerTri[0] = c + new Vector2(-r * 0.5f, r * 0.1f);
                    StickerTri[1] = c + new Vector2(r * 0.5f, r * 0.1f);
                    StickerTri[2] = c + new Vector2(0f, r * 0.62f);
                    ci.DrawColoredPolygon(StickerTri, ink);
                    break;
                case 2:      // angry: slanted brows, a flat mouth, red cheeks
                    ci.DrawCircle(c, r, new Color(0.95f, 0.45f, 0.25f));
                    ci.DrawLine(new Vector2(c.x - r * 0.55f, eyeY - r * 0.2f), new Vector2(c.x - r * 0.15f, eyeY), ink, 3f);
                    ci.DrawLine(new Vector2(c.x + r * 0.55f, eyeY - r * 0.2f), new Vector2(c.x + r * 0.15f, eyeY), ink, 3f);
                    ci.DrawLine(c + new Vector2(-r * 0.35f, r * 0.4f), c + new Vector2(r * 0.35f, r * 0.4f), ink, 3f);
                    break;
                case 3:      // cry: tears under the eyes, a sad mouth
                    for (int s = -1; s <= 1; s += 2)
                    {
                        ci.DrawCircle(new Vector2(c.x + s * r * 0.35f, eyeY), r * 0.1f, ink);
                        ci.DrawRect(new Rect(c.x + s * r * 0.35f - r * 0.07f, eyeY + r * 0.12f, r * 0.14f, r * 0.45f), new Color(0.35f, 0.65f, 1.0f));
                    }
                    ci.DrawArc(c + new Vector2(0f, r * 0.62f), r * 0.32f, pi + 0.4f, pi * 2f - 0.4f, 10, ink, 3f);
                    break;
            }
        }
    }
}
