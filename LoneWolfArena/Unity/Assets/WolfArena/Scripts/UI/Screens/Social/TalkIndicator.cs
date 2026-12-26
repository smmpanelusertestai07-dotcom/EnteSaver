// sp-voice lane (UNITY ONLY, no Godot source): the speaking indicator's look on the screens. An owner change (17 Dec):
// whoever talks on voice shows it with a vibration-like look. Core.Rules' TalkPulse is the motion (the voice's level to a
// light buzz and sound rings, settling 0.3 s after the voice stops); here is what draws it and where the views read the
// voice:
//   - CalmMotion: Android's animation scale (Developer options, or Accessibility's "Remove animations": 0) read once and
//     again whenever the app comes back to the front: at 0 nothing shakes, a steady glow ring shows instead.
//   - TalkVoice: one frame of a TalkPulse from the screens' voice (VoiceButtons.Voice): NetVoice's level when the voice
//     offers it (IVoiceLevels: HubVoice does), else the Godot speaking mark's yes / no (NetVoice.speaking).
//   - TalkLook: the drawing (the glow, the rings, a shaken icon, the muted speaker), for any ICanvas2D (the HUD too).
//   - TalkIndicator: a small element that shows one player's indicator (a mic that buzzes with rings while they talk; a
//     muted speaker for a player muted here or blocked) and moves the element given as Shakes (the name, the picture)
//     with the same buzz. Used by the lobby's TEAM panel (SocialTeam's SpeakMark_<n>), the friends list's group mates
//     (SocialPanel), the settings' MIC TEST (SettingsPanel); the voice pill's own mic and the speaking marks
//     (VoiceButtons, SpeakingMark) draw TalkLook themselves.
// Purely visual: nothing here asks the phone to vibrate (TalkIndicatorTests holds it). Per frame nothing is allocated:
// the element is moved by relative left / top offsets (lengths, kept as plain values) and drawn only while it shows.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Net;
using WolfArena.Net.Protocol;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace WolfArena.UI
{
    /// <summary>Android's animation scale: 0 (animations off for the player, often for motion sickness) means calm.</summary>
    public static class CalmMotion
    {
        static bool known;
        static bool calm;
        static bool hooked;

        /// <summary>Tests set it (null: the phone's own setting).</summary>
        public static bool? Forced { get; set; }

        /// <summary>The phone's animations are off: indicators keep still (read once, again when the app is back in front).</summary>
        public static bool Calm
        {
            get
            {
                if (Forced.HasValue)
                    return Forced.Value;
                if (!known)
                    Refresh();
                return calm;
            }
        }

        /// <summary>A scale of 0 is calm (and one that is no scale at all: NaN or below 0).</summary>
        public static bool IsCalm(float scale) => !(scale > 0f);

        /// <summary>Reads the scale now (the player may change it while the game is in the background).</summary>
        public static void Refresh()
        {
            known = true;
            calm = IsCalm(ReadScale());
            if (hooked)
                return;
            hooked = true;
            Application.focusChanged += focused =>
            {
                if (focused)
                    known = false;
            };
        }

        /// <summary>Settings.Global.ANIMATOR_DURATION_SCALE (1 where there is none: the editor, other systems, a phone
        /// that will not say).</summary>
        static float ReadScale()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                AndroidJavaObject activity = AndroidApplication.currentActivity;    // Unity's own: never disposed here
                if (activity == null)
                    return 1f;
                using (AndroidJavaObject resolver = activity.Call<AndroidJavaObject>("getContentResolver"))
                using (var global = new AndroidJavaClass("android.provider.Settings$Global"))
                    return global.CallStatic<float>("getFloat", resolver, "animator_duration_scale", 1f);
            }
            catch (Exception)
            {
                return 1f;
            }
#else
            return 1f;
#endif
        }
    }

    /// <summary>One frame of a speaking indicator from the screens' voice (VoiceButtons.Voice).</summary>
    public static class TalkVoice
    {
        /// <summary>The level `id` talks at now: IVoiceLevels' when the voice has it, else TalkPulse.FALLBACK_LEVEL while
        /// NetVoice.speaking says so (a voice that only knows who speaks).</summary>
        public static double Level(IVoiceLink v, string id)
        {
            if (v is IVoiceLevels lv)
                return lv.TalkLevel(id);
            return TalkPulse.LevelOr(-1.0, v != null && v.Speaking(id));
        }

        /// <summary>`p` steps `dt` seconds for player `id` (NetVoice.ME: this phone, whose TALK held shows too);
        /// `mutedHere`: the view knows the player is muted or blocked (IsMuted, read when the voice changed).</summary>
        public static void Step(TalkPulse p, double dt, string id, bool mutedHere = false)
        {
            IVoiceLink v = VoiceButtons.Voice;
            var lv = v as IVoiceLevels;
            bool me = id == NetVoice.ME;
            bool held = me && lv != null && lv.TalkHeld;
            bool muted = !me && (mutedHere || (lv != null && lv.MutedHere(id)));
            p.Step(dt, Level(v, id), held, muted);
        }

        /// <summary>The seconds since `lastUs` (UiTime's µs; -1: the first frame, 0 s), at most 0.1 (a stall, the app back
        /// from the background: the look goes on, it does not jump).</summary>
        public static double Since(ref long lastUs)
        {
            long now = UiTime.TicksUs;
            double dt = lastUs < 0 ? 0.0 : (now - lastUs) / 1000000.0;
            lastUs = now;
            return dt < 0.0 ? 0.0 : Math.Min(dt, 0.1);
        }
    }

    /// <summary>The speaking indicator's drawing (TalkPulse's numbers): the glow, the sound rings, an icon shaken.</summary>
    public static class TalkLook
    {
        public const int RING_POINTS = 32;
        public const float RING_WIDTH = 2f;

        static readonly List<Vector2> speakerScratch = new List<Vector2> { Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero };

        /// <summary>The soft glow and the rings around `c`, starting at radius `r` (the icon's edge), in `ink`, all at
        /// `opacity` (a HUD button's own).</summary>
        public static void Rings(ICanvas2D ci, Vector2 c, float r, TalkPulse p, bool calm, Color ink, float opacity = 1f)
        {
            double glow = p.Glow(calm);
            if (glow > 0.0)
                ci.DrawCircle(c, r * 1.05f, UiColor.WithAlpha(ink, (float)glow * opacity), true, -1f, true);
            for (int k = 0; k < TalkPulse.RINGS; k++)
            {
                p.Ring(k, calm, out double grow, out double alpha);
                if (alpha <= 0.0)
                    continue;
                float rr = r * (float)(1.0 + TalkPulse.RING_GROW * grow);
                ci.DrawArc(c, rr, 0f, Mathf.PI * 2f, RING_POINTS, UiColor.WithAlpha(ink, (float)alpha * opacity), RING_WIDTH, true);
            }
        }

        /// <summary>What is drawn next is shaken: its origin moves to `c` plus the buzz (times `scale`), turned by the tilt.
        /// Draw it around (0, 0), then ci.ResetTransform().</summary>
        public static void BeginShake(ICanvas2D ci, Vector2 c, TalkPulse p, bool calm, float scale = 1f)
        {
            p.Shake(calm, out double x, out double y);
            float tilt = (float)(p.Tilt(calm) * (Math.PI / 180.0));
            ci.DrawSetTransform(c + new Vector2((float)x * scale, (float)y * scale), tilt);
        }

        /// <summary>The whole indicator: the rings and a microphone (VoiceButtons.DrawMic) of radius `r` buzzing in
        /// `ink` at `c`.</summary>
        public static void Mic(ICanvas2D ci, Vector2 c, float r, TalkPulse p, bool calm, Color ink)
        {
            Rings(ci, c, r * 0.75f, p, calm, ink);
            BeginShake(ci, c, p, calm);
            VoiceButtons.DrawMic(ci, Vector2.zero, r, ink);
            ci.ResetTransform();
        }

        /// <summary>A player muted here (or blocked): a speaker with the slash (shape, not colour), radius `r`.</summary>
        public static void Muted(ICanvas2D ci, Vector2 c, float r) =>
            VoiceButtons.DrawSpeaker(ci, c, r, UiKit.TEXT_DIM, true, false, speakerScratch);
    }

    /// <summary>The speaking indicators of a drawn list (the HUD's rows, its mic button): one TalkPulse per player id,
    /// made the first time that player shows (never per frame), stepped by the list's frame.</summary>
    public sealed class TalkPulses
    {
        readonly Dictionary<string, TalkPulse> byId = new Dictionary<string, TalkPulse>(StringComparer.Ordinal);

        /// <summary>That player's pulse (made now if new).</summary>
        public TalkPulse Of(string id)
        {
            id ??= "";
            if (!byId.TryGetValue(id, out TalkPulse p))
            {
                p = new TalkPulse();
                byId[id] = p;
            }
            return p;
        }

        /// <summary>That player's pulse, null while there is none.</summary>
        public TalkPulse Find(string id) => id != null && byId.TryGetValue(id, out TalkPulse p) ? p : null;

        /// <summary>The pulse of `id` showing now (talking or settling), else null.</summary>
        public TalkPulse Showing(string id)
        {
            TalkPulse p = Find(id);
            return p != null && p.Active ? p : null;
        }

        /// <summary>One frame of `dt` s for `id`: its level from `levels` (null: a voice that only says who speaks,
        /// `speaking`), TALK `held` (this phone's), `muted` (here).</summary>
        public TalkPulse Step(string id, double dt, IVoiceLevels levels, bool speaking, bool held = false, bool muted = false)
        {
            TalkPulse p = Of(id);
            p.Step(dt, levels != null ? levels.TalkLevel(id) : TalkPulse.LevelOr(-1.0, speaking), held, muted);
            return p;
        }

        /// <summary>How many players have a pulse (tests: it never grows per frame).</summary>
        public int Count => byId.Count;
    }

    /// <summary>
    /// One player's speaking indicator (TalkIndicator): nothing while they are silent (or, with Idle, a faint microphone),
    /// a microphone buzzing with sound rings while they talk, in time with their voice, settling 0.3 s after it stops; a
    /// muted speaker while they are muted here or blocked. Shakes (a flex child placed by its row: its own left / top are
    /// free) moves with the buzz. Runs every frame while it is on a panel; draws only while it shows or changed.
    /// </summary>
    public sealed class TalkIndicator : VisualElement
    {
        public const float SIZE = 24f;
        static readonly Color IDLE = UiColor.WithAlpha(UiKit.LINE, 0.3f);

        readonly Canvas2D art;
        readonly TalkPulse pulse = new TalkPulse();
        readonly Action onChanged;
        IVoiceLink listened;
        long lastUs = -1;
        bool mutedRead;              // IsMuted, read on attach and when the voice changed
        bool drawnActive, drawnMuted, drawnIdle;
        float shookX, shookY;
        VisualElement shook;

        public TalkIndicator(string id, float size = SIZE)
        {
            Id = id ?? "";
            name = "TalkIndicator";
            pickingMode = PickingMode.Ignore;
            style.flexShrink = 0f;
            style.width = size;
            style.height = size;
            UiLayout.SetCustomMinimumSize(this, new Vector2(size, size));
            art = new Canvas2D { name = "TalkIndicatorArt", pickingMode = PickingMode.Ignore };
            art.Draw += Paint;
            Add(art);
            onChanged = ReadMuted;
            ReadMuted();
            RegisterCallback<AttachToPanelEvent>(_ => Listen(true));
            RegisterCallback<DetachFromPanelEvent>(_ => Listen(false));
            schedule.Execute(OnFrame).Every(0);
        }

        /// <summary>The player (NetVoice.ME, "": this phone).</summary>
        public string Id { get; }

        /// <summary>The element that buzzes with the voice (the name, the picture; null: the icon alone).</summary>
        public VisualElement Shakes { get; set; }

        /// <summary>A faint microphone while silent (the MIC TEST's); else nothing shows then.</summary>
        public bool Idle { get; set; }

        /// <summary>The motion (tests).</summary>
        public TalkPulse Pulse => pulse;

        /// <summary>The muted speaker shows (muted here or blocked).</summary>
        public bool ShowsMuted { get; private set; }

        /// <summary>How far Shakes is moved now (px).</summary>
        public Vector2 Shook => new Vector2(shookX, shookY);

        void Listen(bool on)
        {
            if (listened != null)
                listened.Changed -= onChanged;
            listened = null;
            if (on)
            {
                listened = VoiceButtons.Voice;
                listened.Changed += onChanged;
                ReadMuted();
            }
            else
            {
                pulse.Reset();
                Move(0f, 0f);
                lastUs = -1;
            }
        }

        /// <summary>IsMuted (blocked too) again: the voice changed (a MUTE, a mode).</summary>
        void ReadMuted() => mutedRead = Id != NetVoice.ME && VoiceButtons.Voice.IsMuted(Id);

        void OnFrame() => Tick(TalkVoice.Since(ref lastUs));

        /// <summary>One frame of `dt` seconds (the panel's scheduler calls it every frame; tests call it).</summary>
        public void Tick(double dt)
        {
            TalkVoice.Step(pulse, dt, Id, mutedRead);
            bool active = pulse.Active;
            ShowsMuted = Id != NetVoice.ME && (mutedRead || (VoiceButtons.Voice is IVoiceLevels lv && lv.MutedHere(Id)));
            if (active || drawnActive || ShowsMuted != drawnMuted || Idle != drawnIdle)
                art.QueueRedraw();
            if (active)
            {
                pulse.Shake(CalmMotion.Calm, out double x, out double y);
                Move((float)x, (float)y);
            }
            else
            {
                Move(0f, 0f);
            }
        }

        /// <summary>Shakes moved by (x, y) from its place (only when that changed: still costs nothing).</summary>
        void Move(float x, float y)
        {
            VisualElement t = Shakes;
            if (shook != null && shook != t)
            {
                shook.style.left = StyleKeyword.Null;           // (another element shakes now: the old one back)
                shook.style.top = StyleKeyword.Null;
                shookX = shookY = 0f;
            }
            shook = t;
            if (t == null)
                return;
            if (x != shookX)
            {
                shookX = x;
                t.style.left = x;
            }
            if (y != shookY)
            {
                shookY = y;
                t.style.top = y;
            }
        }

        void Paint(ICanvas2D ci) => Draw(ci);

        /// <summary>The indicator on `ci` (its size is the element's): public for the tests.</summary>
        public void Draw(ICanvas2D ci)
        {
            drawnActive = pulse.Active;
            drawnMuted = ShowsMuted;
            drawnIdle = Idle;
            Vector2 c = ci.Size * 0.5f;
            float r = Mathf.Min(ci.Size.x, ci.Size.y) * 0.5f;
            if (drawnMuted)
            {
                TalkLook.Muted(ci, c, r * 0.9f);
                return;
            }
            if (drawnActive)
            {
                TalkLook.Mic(ci, c, r, pulse, CalmMotion.Calm, UiKit.ONLINE);
                return;
            }
            if (drawnIdle)
                VoiceButtons.DrawMic(ci, c, r, IDLE);
        }

        /// <summary>The indicator on a player's picture (a list row's): at its bottom-right corner, the picture buzzing
        /// with the voice.</summary>
        public static TalkIndicator OnPicture(VisualElement picture, string id, float size = 26f)
        {
            var t = new TalkIndicator(id, size) { Shakes = picture };
            t.style.position = Position.Absolute;
            t.style.right = -size * 0.25f;
            t.style.bottom = -size * 0.15f;
            picture.Add(t);
            return t;
        }
    }
}
