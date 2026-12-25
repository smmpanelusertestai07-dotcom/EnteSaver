// sp-lineup lane: scripts/lobby_plate.gd, class LobbyPlate, the name plate under a character in the lobby (the 2D half
// of the group's line-up; the lobby places it every frame: Lobby.Lineup.cs). Its sizes, places and the name's cut are
// Core.Rules' LineupRules (dotnet-tested); here it is drawn as Godot draws it (_draw, _draw_row, draw_crown, draw_tick,
// _draw_leave, VoiceButtons.draw_mic) on a Canvas2D, redrawn only when what it shows changed (and every frame while a
// member's speaking indicator moves: sp-voice's TalkPulse and TalkLook). Unity only (the brief's ask, not Godot's): a
// tap on a line-up plate away from the leave glyph opens the TEAM panel (SocialHooks.OpenTeam), for the player who looks
// for the group's controls on the row itself; Godot's plates take no tap but the leave glyph's. And a member in another app
// has AWAY where his mic is (Tools/ported_from/gap_away.txt).
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Core.Rules.Net;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// lobby_plate.gd: "A small name plate under a character in the lobby [...] placed every frame where the character's
    /// feet are on screen [...], as wide as its name needs, so it stays small and sharp at every screen size". Two looks:
    /// ALONE (the dark chamfered box with the level square, the leader's flag, the name and in a group the leave glyph;
    /// since 1.14 the hero's own is not shown alone) and THE LINE-UP (`Lineup`: on the front rim of its character's round
    /// platform: a status box with the leader's crown or a member's tick, a divider, the name, the player's leave glyph
    /// or a member's mic, a thin underline in the platform's ring colour). Node names: HeroPlate, MemberPlate_&lt;n&gt;.
    /// </summary>
    public sealed class LobbyPlate : VisualElement
    {
        /// <summary>The leave glyph's colour and the mic's when quiet: Color(UI.TEXT, 0.92) and Color(UI.TEXT, 0.88).</summary>
        static Color Text(float a) => new Color(UiKit.TEXT.r, UiKit.TEXT.g, UiKit.TEXT.b, a);

        /// <summary>The word AWAY at a member's plate's end, in his mic's place, with the space before it.</summary>
        const float AWAY_W = 44f;

        readonly Canvas2D cv;
        readonly TalkPulse pulse = new TalkPulse();
        bool lineup, isAway;
        Vector2 size;
        Vector2 at = new Vector2(float.NaN, float.NaN);
        bool speaking, muted, drawnPulse;
        string cutFor;              // the name, room and size the cut name was made for
        double cutRoom = -1.0;
        int cutPx;
        string cutName = "";
        string levelText = "-";
        // the drawing's points (made once: a speaking member's plate is drawn every frame)
        readonly Vector2[] box5 = new Vector2[5];
        readonly Vector2[] edge6 = new Vector2[6];
        readonly Vector2[] crown7 = new Vector2[7];
        readonly Vector2[] tips3 = new Vector2[3];
        readonly Vector2[] door4 = new Vector2[4];
        readonly Vector2[] arrow3 = new Vector2[3];

        LobbyPlate(bool own)
        {
            Hero = own;
            style.position = Position.Absolute;
            style.left = 0f;
            style.top = 0f;
            pickingMode = PickingMode.Ignore;           // MOUSE_FILTER_IGNORE until it has a tap (ShowMember, Lineup)
            cv = new Canvas2D();
            cv.Draw += Paint;
            Add(cv);
            SetSize(new Vector2(LineupRules.SIZE.x, LineupRules.SIZE.y));
            RegisterCallback<PointerDownEvent>(OnPointerDown);
            UiLayout.SetVisible(this, false);
        }

        /// <summary>make(l, follow, own): a plate for this player's own hero (`own`) or a member, hidden until placed.</summary>
        public static LobbyPlate Make(bool own) => new LobbyPlate(own);

        /// <summary>hero: this player's own plate (beside the voice pill in the line-up).</summary>
        public bool Hero { get; }

        public string PlayerName { get; private set; } = "";
        public int Level { get; private set; }
        public bool Leader { get; private set; }

        /// <summary>can_leave: this player's plate in a group (not a room's): the leave glyph.</summary>
        public bool CanLeave { get; private set; }

        /// <summary>member_id: a member's id in the line-up (its mic: the voice's speaking and muted-here state).</summary>
        public string MemberId { get; set; } = "";

        /// <summary>The member is in another app now (Cloud.GroupMembers' "away"; not in Godot).</summary>
        public bool Away
        {
            get => isAway;
            set
            {
                if (value == isAway)
                    return;
                isAway = value;
                Fit();
                cv.QueueRedraw();
            }
        }

        /// <summary>He is ready to play (not in Godot, whose tick stood at everyone's): a teal tick, else an empty marigold ring.</summary>
        public bool Ready
        {
            get => ready;
            set
            {
                if (value == ready)
                    return;
                ready = value;
                cv.QueueRedraw();
            }
        }

        /// <summary>The team waits for him: in the row the bell stands at the end of his plate (not in Godot), BELL_W more of its
        /// width; a tap on it is Rung.</summary>
        public bool Waited
        {
            get => waited;
            set
            {
                if (value == waited)
                    return;
                waited = value;
                Fit();
            }
        }

        /// <summary>The bell's light: 1 it can be rung, less: it rang a moment ago.</summary>
        public float BellLight
        {
            set
            {
                if (value == bellLight)
                    return;
                bellLight = value;
                bellDraw?.QueueRedraw();
            }
        }

        public const float BELL_W = 62f, BELL_SIDE = 56f;
        const double SWING_S = 0.6;

        public UiButton Bell { get; private set; }
        public event Action<LobbyPlate> Rung;

        bool ready = true, waited;
        Canvas2D bellDraw;
        float bellLight = 1f;
        double swing = -1.0;

        bool BellOn => waited && lineup;

        /// <summary>The bell swings: it was rung.</summary>
        public void Swing() => swing = 0.0;

        /// <summary>ring: its platform's ring colour (the line-up's underline).</summary>
        public Color Ring { get; set; } = Color.white;

        /// <summary>platform_r: its platform's radius (the plate sits on its rim).</summary>
        public float PlatformR { get; set; } = 0.5f;

        /// <summary>The plate's size now (fit_size of its look).</summary>
        public Vector2 Size => size;

        /// <summary>Its top-left on the lobby's panel where it was last placed (global_position).</summary>
        public Vector2 At => at;

        /// <summary>A member speaking and muted here, as the plate last read them (its mic).</summary>
        public bool Speaking => speaking;
        public bool Muted => muted;

        /// <summary>The member's speaking indicator (sp-voice's TalkPulse: the mic buzzes while he talks).</summary>
        public TalkPulse Pulse => pulse;

        /// <summary>The canvas it draws on (tests).</summary>
        public Canvas2D Canvas => cv;

        /// <summary>lineup: "the line-up's look and place (set by the lobby every frame)": a change refits and redraws.</summary>
        public bool Lineup
        {
            get => lineup;
            set
            {
                if (value == lineup)
                    return;
                lineup = value;
                Fit();
                Taps();
                cv.QueueRedraw();
            }
        }

        /// <summary>show_member: "What the plate shows; redrawn only when something changed."</summary>
        public void ShowMember(string n, int lv, bool isLeader, bool leave)
        {
            n ??= "";
            if (string.Equals(n, PlayerName, StringComparison.Ordinal) && lv == Level && isLeader == Leader && leave == CanLeave)
                return;
            PlayerName = n;
            Level = lv;
            Leader = isLeader;
            CanLeave = leave;
            levelText = lv > 0 ? lv.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-";
            Fit();
            Taps();
            cv.QueueRedraw();
        }

        // MOUSE_FILTER_STOP with the leave glyph; [Unity only] and on the line-up's plates for their TEAM tap
        void Taps() => pickingMode = CanLeave || lineup ? PickingMode.Position : PickingMode.Ignore;

        /// <summary>leave_rect(): the leave glyph's place on the plate (local).</summary>
        public Rect LeaveRect()
        {
            GRect2 r = LineupRules.LeaveRect(new GVec2(size.x, size.y));
            return new Rect(r.position.x, r.position.y, r.size.x, r.size.y);
        }

        /// <summary>fit_size(row): the plate's size in a look for its name (measured as it is drawn: heavy, 20 px on the
        /// player's own in the row, else 18).</summary>
        public Vector2 FitSize(bool row)
        {
            GVec2 s = row
                ? LineupRules.FitRow(Hero, HudDraw.TextWidth(cv, PlayerName, Hero ? 20 : 18, "heavy") + (isAway ? AWAY_W - LineupRules.MIC_W : 0f),
                    CanLeave, MemberId.Length != 0)
                : LineupRules.FitSolo(Leader, HudDraw.TextWidth(cv, PlayerName, 18, "heavy"), CanLeave);
            return new Vector2(s.x, s.y);
        }

        /// <summary>_fit: the size of the look it has now.</summary>
        public void Fit()
        {
            Vector2 s = FitSize(lineup);
            SetSize(BellOn ? s + new Vector2(BELL_W, 0f) : s);
            FitBell();
        }

        void FitBell()
        {
            if (Bell == null)
            {
                if (!BellOn)
                    return;
                Bell = new UiButton { name = "PlateBell", focusable = false };
                foreach (string st in UiButton.STYLE_NAMES)
                    Bell.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
                bellDraw = new Canvas2D { name = "PlateBellDraw" };
                bellDraw.Draw += DrawBell;
                Bell.Add(bellDraw);
                Bell.style.position = Position.Absolute;
                Bell.style.width = Bell.style.height = BELL_SIDE;
                Bell.Pressed += () => Rung?.Invoke(this);
                Add(Bell);
            }
            UiLayout.SetVisible(Bell, BellOn);
            Bell.style.left = size.x - BELL_SIDE;
            Bell.style.top = (size.y - BELL_SIDE) * 0.5f;
        }

        // a round plate with a bell on it
        void DrawBell(ICanvas2D ci)
        {
            Vector2 c = ci.Size * 0.5f;
            bool down = Bell.IsPressed();
            HudDraw.Disk(ci, c, 23.0, UiColor.WithAlpha(UiKit.INK, 0.9f));
            HudDraw.Ring(ci, c, 23.0, UiColor.WithAlpha(UiKit.GOLD, bellLight), 2.5);
            Color col = UiColor.WithAlpha(down ? UiKit.ACCENT_LINE : UiKit.TEXT, bellLight);
            float turn = swing >= 0.0 ? 0.42f * (float)(Math.Sin(swing * 26.0) * (1.0 - swing / SWING_S)) : 0f;
            ci.DrawSetTransform(c, turn);
            HudDraw.Disk(ci, new Vector2(0f, -11.5f), 2.0, col);
            ci.DrawColoredPolygon(BELL_DOME, col);
            ci.DrawRect(new Rect(-10f, 4f, 20f, 3f), col);
            HudDraw.Disk(ci, new Vector2(0f, 9.5f), 2.6, col);
            ci.ResetTransform();
        }

        static readonly Vector2[] BELL_DOME =
        {
            new Vector2(-7.5f, 4f), new Vector2(-7f, -3f), new Vector2(-5f, -8f), new Vector2(-2f, -10.5f),
            new Vector2(2f, -10.5f), new Vector2(5f, -8f), new Vector2(7f, -3f), new Vector2(7.5f, 4f),
        };

        static readonly Vector2[] readyTick = new Vector2[3];

        /// <summary>Ready: a tick `s` wide; not: an empty ring.</summary>
        public static void DrawReady(ICanvas2D ci, Vector2 c, float s, bool on, Color tick, Color ring)
        {
            if (!on)
            {
                HudDraw.Ring(ci, c, s * 0.36, ring, 2.5);
                return;
            }
            DrawTick(ci, c, s * 0.9f, tick, readyTick);
        }

        void SetSize(Vector2 s)
        {
            if (s == size)
                return;
            size = s;
            style.width = s.x;
            style.height = s.y;
            cv.QueueRedraw();
        }

        /// <summary>
        /// place(): where the plate wants to be this frame, false when it is hidden: its character (`stage`'s, `anchorId`
        /// null for the hero) must be on the screen and in front of the camera, the plate must have a name, nothing may
        /// cover the lobby (`covered`: WARDROBE, PROFILE, a popup, SETTINGS) and the hero's own shows only in the line-up.
        /// In the line-up it sits on its platform's front rim (LineupAt), alone over its character (SoloAt); then kept
        /// on the screen (Clamp). `vs`: the panel's size; `origin`: the parent's top-left on the panel (the plate's
        /// global position less it is its local one). A member's mic is read here (`dt`: the frame, for its indicator).
        /// </summary>
        public bool Place(ILineupStage stage, IPanel panel, string anchorId, Vector2 vs, bool covered, Vector2 origin, double dt)
        {
            bool on = stage != null && PlayerName.Length != 0 && !covered && (lineup || !Hero)
                && stage.PlatePoints(anchorId, PlatformR, panel, out Vector2 lifted, out Vector2 feet, out Vector2 rim)
                && PlaceAt(lifted, feet, rim, vs);
            if (on)
                MoveTo(at, origin);
            if (UiLayout.IsVisible(this) != on)
                UiLayout.SetVisible(this, on);
            if (on && lineup && MemberId.Length != 0)
                FollowMic(dt);
            if (swing >= 0.0)
            {
                swing = swing + dt < SWING_S ? swing + dt : -1.0;
                bellDraw?.QueueRedraw();
            }
            return on;
        }

        /// <summary>place()'s numbers from its character's screen points: false when its middle is off the screen.</summary>
        public bool PlaceAt(Vector2 lifted, Vector2 feet, Vector2 rim, Vector2 vs)
        {
            var sz = new GVec2(size.x, size.y);
            GVec2 want = lineup
                ? LineupRules.LineupAt(new GVec2(feet.x, feet.y), new GVec2(rim.x, rim.y), sz, Hero, VoiceButtons.PILL.x)
                : LineupRules.SoloAt(new GVec2(lifted.x, lifted.y), sz, Hero);
            GVec2 p = LineupRules.Clamp(want, sz, new GVec2(vs.x, vs.y), lineup, out bool on);
            at = new Vector2(p.x, p.y);
            return on;
        }

        /// <summary>global_position = `p` (the lobby's _place_plates moves a plate that overlaps another or the mode card).</summary>
        public void MoveTo(Vector2 p, Vector2 origin)
        {
            at = p;
            float x = p.x - origin.x, y = p.y - origin.y;
            if (style.left.value.value != x)
                style.left = x;
            if (style.top.value.value != y)
                style.top = y;
        }

        /// <summary>A member's mic: NetVoice.speaking and is_muted (VoiceButtons.Voice), redrawn when either changed; [sp-voice]
        /// his speaking indicator steps every frame and the plate is drawn again while it moves.</summary>
        void FollowMic(double dt)
        {
            IVoiceLink v = VoiceButtons.Voice;
            bool talking = v.Speaking(MemberId);
            bool mute = v.IsMuted(MemberId);
            TalkVoice.Step(pulse, dt, MemberId, mute);
            if (talking != speaking || mute != muted || pulse.Active || drawnPulse)
            {
                speaking = talking;
                muted = mute;
                cv.QueueRedraw();
            }
        }

        // ---------------------------------------------------------------- the tap

        void OnPointerDown(PointerDownEvent e)
        {
            if (e.button != 0 || (Bell != null && e.target is VisualElement on && (on == Bell || Bell.Contains(on))))
                return;                         // (the bell has its own tap)
            if (Tap(e.localPosition))
                e.StopPropagation();
        }

        /// <summary>
        /// _gui_input: a press within the leave glyph (grown 6 px) on this player's plate in a group asks EXIT GROUP /
        /// DISBAND GROUP (ui_click at -4 dB; LobbyTeam.ask_leave: SocialHooks.AskLeave). [Unity only] A press elsewhere on
        /// a line-up plate opens the TEAM panel (SocialHooks.OpenTeam). Returns whether the press was taken.
        /// </summary>
        public bool Tap(Vector2 local)
        {
            if (CanLeave)
            {
                Rect r = LeaveRect();
                float g = LineupRules.LEAVE_GROW;
                if (new Rect(r.x - g, r.y - g, r.width + g * 2f, r.height + g * 2f).Contains(local))
                {
                    UiKit.Play("ui_click", -4.0);
                    SocialHooks.AskLeave();
                    return true;
                }
            }
            if (!lineup)
                return false;
            UiKit.Play("ui_click", -4.0);
            SocialHooks.OpenTeam();
            return true;
        }

        // ---------------------------------------------------------------- the drawing

        /// <summary>_draw: the line-up's look (_draw_row) or the plate alone.</summary>
        public void Paint(ICanvas2D ci)
        {
            drawnPulse = pulse.Active;
            if (lineup)
            {
                PaintRow(ci);
                return;
            }
            var r = new Rect(Vector2.zero, size);
            UiKit.HeroPoints(r, 7f, box5);
            ci.DrawColoredPolygon(box5, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.82f));
            // the level square
            float side = LineupRules.SIZE.y - 6f;
            var sq = new Rect(3f, 3f, side, side);
            ci.DrawRect(sq, UiKit.CARD);
            ci.DrawRect(sq, UiColor.WithAlpha(UiKit.ACCENT, 0.7f), false, 1f);
            HudDraw.Text(ci, levelText, sq.center, 14, UiKit.ACCENT_LINE, 1, 0, "heavy");
            float x = sq.xMax + 6f;
            if (Leader)
            {
                SocialTeam.DrawFlag(ci, new Vector2(x + 8f, LineupRules.SIZE.y * 0.5f), 16f, UiKit.ACCENT_LINE);
                x += 20f;
            }
            DrawName(ci, x, size.x - x - (CanLeave ? LineupRules.LEAVE_W : 8f) - 2f, 18, Hero ? UiKit.ACCENT_LINE : UiKit.TEXT);
            if (CanLeave)
                DrawLeave(ci, LeaveRect());
        }

        /// <summary>_draw_row: "the status box (crown / tick), a divider, the name, the leave glyph or the mic, the ring
        /// colour's underline".</summary>
        void PaintRow(ICanvas2D ci)
        {
            float w = size.x - (BellOn ? BELL_W : 0f);           // (the bell stands beside the plate)
            var r = new Rect(0f, 0f, w, size.y);
            UiKit.HeroPoints(r, 8f, box5);
            ci.DrawColoredPolygon(box5, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.86f));
            for (int i = 0; i < 5; i++)
                edge6[i] = box5[i];
            edge6[5] = box5[0];
            ci.DrawPolyline(edge6, new Color(1f, 1f, 1f, 0.16f), 1f, true);
            ci.DrawLine(new Vector2(10f, size.y - 1.5f), new Vector2(w - 10f, size.y - 1.5f),
                new Color(Ring.r, Ring.g, Ring.b, 0.95f), 2f);
            var box = new Rect(3f, 3f, size.y - 6f, size.y - 6f);
            ci.DrawRect(box, UiColor.WithAlpha(UiKit.CARD, 0.95f));
            if (Leader)
                DrawCrown(ci, box.center + new Vector2(0f, 1f), box.width * 0.66f, ToColor(LineupRules.CROWN), crown7, tips3);
            else
                DrawReady(ci, box.center, box.width * 0.62f, ready && !isAway, UiKit.ACCENT_LINE, UiKit.GOLD);
            ci.DrawLine(new Vector2(box.xMax + 4f, 7f), new Vector2(box.xMax + 4f, size.y - 7f), new Color(1f, 1f, 1f, 0.28f), 1f);
            float x = box.xMax + 9f;
            float right = CanLeave ? LineupRules.LEAVE_W : isAway ? AWAY_W : (MemberId.Length != 0 ? LineupRules.MIC_W : 4f);
            DrawName(ci, x, w - x - right - 4f, Hero && lineup ? 20 : 18, Hero ? UiKit.ACCENT_LINE : UiKit.TEXT);
            if (CanLeave)
                DrawLeave(ci, LeaveRect());
            else if (isAway)
                HudDraw.Text(ci, RoomTexts.AWAY, new Vector2(w - 10f, size.y * 0.5f), 14, UiKit.ACCENT, 2, 0, "heavy");
            else if (MemberId.Length != 0)
            {
                var c = new Vector2(w - LineupRules.MIC_W * 0.5f - 2f, size.y * 0.5f);
                if (!muted && pulse.Active)
                    TalkLook.Mic(ci, c, 17f, pulse, CalmMotion.Calm, UiKit.ACCENT_LINE);     // [sp-voice] the buzz while he talks
                else
                    VoiceButtons.DrawMic(ci, c, 17f, speaking && !muted ? UiKit.ACCENT_LINE : Text(0.88f), muted);
            }
        }

        static Color ToColor(GColor c) => new Color(c.r, c.g, c.b, c.a);

        /// <summary>_draw_name: "The name from `x`, cut with an ellipsis to `room` px" (the cut made once per name, room
        /// and size: LineupRules.Ellipsis).</summary>
        void DrawName(ICanvas2D ci, float x, double room, int px, Color col)
        {
            if (!string.Equals(cutFor, PlayerName, StringComparison.Ordinal) || cutRoom != room || cutPx != px)
                CutName(ci, room, px);
            HudDraw.Text(ci, cutName, new Vector2(x, size.y * 0.5f), px, col, 0, 0, "heavy");
        }

        // (its own method: the measuring closure is made only when the cut is made again, never per frame)
        void CutName(ICanvas2D ci, double room, int px)
        {
            cutFor = PlayerName;
            cutRoom = room;
            cutPx = px;
            cutName = LineupRules.Ellipsis(PlayerName, room, t => HudDraw.TextWidth(ci, t, px, "heavy"));
        }

        /// <summary>draw_crown: "A crown (the group leader's mark on the line-up's plate): three points with a ball on each
        /// over a band, `s` px wide, centred on `c`" (`poly`: 7 points of scratch, `tips`: 3).</summary>
        public static void DrawCrown(ICanvas2D ci, Vector2 c, float s, Color col, Vector2[] poly, Vector2[] tips)
        {
            float h = s * 0.78f;
            float x0 = c.x - s * 0.5f;
            float y0 = c.y - h * 0.5f;
            tips[0] = new Vector2(x0 + s * 0.04f, y0 + h * 0.3f);
            tips[1] = new Vector2(c.x, y0 + h * 0.08f);
            tips[2] = new Vector2(x0 + s * 0.96f, y0 + h * 0.3f);
            poly[0] = new Vector2(x0 + s * 0.1f, y0 + h * 0.8f);
            poly[1] = tips[0];
            poly[2] = new Vector2(x0 + s * 0.3f, y0 + h * 0.52f);
            poly[3] = tips[1];
            poly[4] = new Vector2(x0 + s * 0.7f, y0 + h * 0.52f);
            poly[5] = tips[2];
            poly[6] = new Vector2(x0 + s * 0.9f, y0 + h * 0.8f);
            ci.DrawColoredPolygon(poly, col);
            ci.DrawRect(new Rect(x0 + s * 0.1f, y0 + h * 0.86f, s * 0.8f, h * 0.14f), col);
            for (int i = 0; i < 3; i++)
                ci.DrawCircle(tips[i], Mathf.Max(1.6f, s * 0.09f), col, true, -1f, true);
        }

        /// <summary>draw_tick: "A tick (a member ready in the group), `s` px wide, centred on `c`" (`pts`: 3 points of
        /// scratch).</summary>
        public static void DrawTick(ICanvas2D ci, Vector2 c, float s, Color col, Vector2[] pts)
        {
            pts[0] = c + new Vector2(-s * 0.48f, s * 0.02f);
            pts[1] = c + new Vector2(-s * 0.14f, s * 0.34f);
            pts[2] = c + new Vector2(s * 0.5f, -s * 0.34f);
            ci.DrawPolyline(pts, col, Mathf.Max(2.5f, s * 0.16f), true);
        }

        /// <summary>_draw_leave: "an open door frame and an arrow going out to the right".</summary>
        void DrawLeave(ICanvas2D ci, Rect r)
        {
            Vector2 c = r.center;
            Color col = Text(0.92f);
            const float h = 16f;
            float left = c.x - 8f;
            door4[0] = new Vector2(left + 8f, c.y - h * 0.5f);
            door4[1] = new Vector2(left, c.y - h * 0.5f);
            door4[2] = new Vector2(left, c.y + h * 0.5f);
            door4[3] = new Vector2(left + 8f, c.y + h * 0.5f);
            ci.DrawPolyline(door4, col, 2f);
            ci.DrawLine(new Vector2(left + 4f, c.y), new Vector2(c.x + 8f, c.y), col, 2f);
            arrow3[0] = new Vector2(c.x + 10f, c.y);
            arrow3[1] = new Vector2(c.x + 4f, c.y - 5f);
            arrow3[2] = new Vector2(c.x + 4f, c.y + 5f);
            ci.DrawColoredPolygon(arrow3, col);
        }
    }
}
