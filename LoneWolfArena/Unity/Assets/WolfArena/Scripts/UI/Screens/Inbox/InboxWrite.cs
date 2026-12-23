// Where a player writes to the team, new in Unity (no Godot source: OWNER CHANGE 23 Dec): the text box with its counter
// (SupportRules: 10 to 500 characters, any language and emoji), SEND, the line that says what goes along and the line with what
// became of it. A new question's page and a question's talk both have one. Words not sent yet are kept (InboxDrafts) until they
// went out. On a phone, while its keyboard is up, the page shows only this, and the box with SEND beside it stands above the
// keyboard, as high as there is room (TypingH): what is written is always seen, and SEND is always there; OK puts the keyboard
// away.
// Node names: SupportWrite (SupportWordsHead, SupportWords, SupportCount, SupportSend, SupportTyped (OK), SupportAlong,
// SupportLine).
using System;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Server;

namespace WolfArena.UI
{
    public sealed class InboxWrite : UiBox
    {
        /// <summary>The box's height on a new question's page and in a talk, and the least it gets over a high keyboard.</summary>
        public const float FORM_H = 236f, TALK_H = 96f, LEAST_H = UiKit.TOUCH_MIN;
        /// <summary>SEND's column.</summary>
        public const float SIDE_W = 170f;
        /// <summary>Free between the box and the keyboard.</summary>
        public const float KEYS_GAP = 8f;
        /// <summary>What a player may type: cut far over WORDS_MAX (the counter says how many are too many), so that a pasted book
        /// does not stall the phone.</summary>
        public const int TYPED_MAX = SupportRules.WORDS_MAX * 2;
        /// <summary>How often the keyboard's height is asked for while the box is typed in (each ask costs calls into Android).</summary>
        public const int FOLLOW_MS = 1000 / KeyboardLift.ASKS_PER_S;

        readonly float boxH;
        readonly string account, key, hint;
        readonly IVisualElementScheduledItem follow;
        readonly UiBox head;
        string pick = "";
        bool busy, refused, went;       // `went`: the line says that a message just went

        public UiTextBox Words { get; }
        public Label Count { get; }
        public UiButton Send { get; }
        /// <summary>OK, only while the phone's keyboard is up: it goes away, the words stay.</summary>
        public UiButton Typed { get; }
        public Label Along { get; }
        /// <summary>What became of the message, or why it cannot be sent.</summary>
        public Label Line { get; }

        /// <summary>The phone's keyboard is up over the page: only the box and SEND show, above it.</summary>
        public bool Typing { get; private set; }

        /// <summary>The message is on its way.</summary>
        public bool Busy => busy;

        /// <summary>Typing began or ended: the page hides or shows what stands around the box.</summary>
        public event Action TypingChanged;

        /// <summary>SEND, with the words as typed.</summary>
        public event Action<string> Sent;

        /// <summary>`title`: the line over the box ("" none); `account`, `key`: where the words are kept (InboxDrafts).</summary>
        public InboxWrite(string title, string hint, float boxH, string account, string key) : base(true)
        {
            this.boxH = boxH;
            this.account = account;
            this.key = key;
            this.hint = hint;
            name = "SupportWrite";
            Separation = 8;
            if (title != "")
            {
                head = UiKit.Section(title, 18);
                head.name = "SupportWordsHead";
                AddChild(head);
            }
            var row = new UiBox(false);
            row.Separation = 12;
            AddChild(row);
            Words = new UiTextBox { name = "SupportWords", PlaceholderText = hint, MaxLength = TYPED_MAX };
            UiLayout.SetSizeFlagsHorizontal(Words, UiLayout.SIZE_EXPAND_FILL);
            Words.AddThemeFontOverride("semi");
            Words.AddThemeFontSizeOverride(20);
            var br = new[] { "br" };
            Words.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.5f), 8, 1, new Color(1f, 1f, 1f, 0.25f), 14f, br));
            Words.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.5f), 8, 2, UiKit.ACCENT, 14f, br));
            Words.AddThemeStyleboxOverride("read_only", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.3f), 8, 1, new Color(1f, 1f, 1f, 0.12f), 14f, br));
            Words.AddThemeColorOverride("font_color", UiKit.TEXT);
            Words.AddThemeColorOverride("font_uneditable_color", UiKit.TEXT_DIM);
            Words.AddThemeColorOverride("caret_color", UiKit.ACCENT);
            row.AddChild(Words);
            var side = new UiBox(true) { Alignment = AlignmentMode.End };
            side.Separation = 6;
            UiLayout.SetCustomMinimumSize(side, new Vector2(SIDE_W, 0f));
            row.AddChild(side);
            Count = UiKit.Label("", 17, UiKit.TEXT_DIM, "bold");
            Count.name = "SupportCount";
            Count.style.unityTextAlign = TextAnchor.MiddleCenter;
            side.AddChild(Count);
            Typed = UiKit.Button("OK", 20, "light", new Vector2(SIDE_W, UiKit.TOUCH_MIN));
            Typed.name = "SupportTyped";
            Typed.Pressed += PutKeysAway;
            UiLayout.SetVisible(Typed, false);
            side.AddChild(Typed);
            Send = UiKit.Button(SupportRules.SEND, 22, "primary", new Vector2(SIDE_W, UiKit.TOUCH_MIN));
            Send.name = "SupportSend";
            Send.Pressed += OnSend;
            side.AddChild(Send);
            Along = UiKit.Label(SupportRules.ALONG, 15, UiKit.TEXT_DIM, "semi");
            Along.name = "SupportAlong";
            Along.style.whiteSpace = WhiteSpace.Normal;
            AddChild(Along);
            Line = UiKit.Label("", 18, UiKit.BAD, "bold");
            Line.name = "SupportLine";
            Line.style.whiteSpace = WhiteSpace.Normal;
            UiLayout.SetVisible(Line, false);
            AddChild(Line);

            Words.Text = InboxDrafts.Words(account, key);
            pick = InboxDrafts.Pick(account, key);
            Words.TextChanged += _ => OnTyped();
            follow = schedule.Execute(FollowKeys).Every(FOLLOW_MS);
            follow.Pause();
            Words.RegisterCallback<FocusInEvent>(_ => follow.Resume());
            Words.RegisterCallback<FocusOutEvent>(_ =>
            {
                follow.Pause();
                SetTyping(false);
            });
            SetBoxH(boxH);
            Refresh();
        }

        /// <summary>What the question is about (its order, withdrawal or room; "" none), kept with the words.</summary>
        public string Pick
        {
            get => pick;
            set
            {
                pick = value ?? "";
                InboxDrafts.Keep(account, key, Words.Text, pick);
            }
        }

        /// <summary>The words changed: kept, counted; what the last try said is over.</summary>
        void OnTyped()
        {
            InboxDrafts.Keep(account, key, Words.Text, pick);
            if (!refused)
                Say("", false);
            Refresh();
        }

        void Refresh()
        {
            int n = SupportRules.CountOf(Words.Text);
            Count.text = GStr.Format("%d/%d", (long)n, (long)SupportRules.WORDS_MAX);
            Count.style.color = n > SupportRules.WORDS_MAX ? UiKit.BAD : UiKit.TEXT_DIM;
            Send.Disabled = busy || refused || n < SupportRules.WORDS_MIN || n > SupportRules.WORDS_MAX;
        }

        /// <summary>The line under the box ("" none): green when the message went, else red.</summary>
        public void Say(string text, bool good)
        {
            went = good && text != "";
            Line.text = text;
            Line.style.color = good ? CoinsDraw.GREEN : UiKit.BAD;
            UiLayout.SetVisible(Line, text != "" && !Typing);
        }

        /// <summary>Nothing can be sent now, and why (SupportRules.AskRefusal, ReplyRefusal; "": it can). What the line says of
        /// the last message stays: after the day's last one the empty box itself says why there is no next one.</summary>
        public void Refuse(string why)
        {
            bool was = refused;
            refused = why != "";
            Words.Editable = !refused && !busy;
            Words.PlaceholderText = refused && went ? why : hint;
            if (!went && (refused || was))
                Say(why, false);
            Refresh();
        }

        void OnSend()
        {
            if (Send.Disabled)
                return;
            PutKeysAway();
            if (!Send.Disabled)             // (the last letters may have made them too many)
                Sent?.Invoke(Words.Text);
        }

        /// <summary>The message is on its way (the box is not typed in meanwhile), or back.</summary>
        public void SetBusy(bool on)
        {
            busy = on;
            Words.Editable = !on && !refused;
            Send.text = on ? SupportRules.SENDING : SupportRules.SEND;
            if (on)
                Say("", false);
            Refresh();
        }

        /// <summary>It went: the box is empty again and nothing of it is kept.</summary>
        public void Empty()
        {
            InboxDrafts.Drop(key);
            pick = "";
            Words.Text = "";
            Refresh();
        }

        // ---------------------------------------------------------------- the phone's keyboard

        /// <summary>OK, and SEND: the typing ends and the phone's keyboard goes away.</summary>
        public void PutKeysAway()
        {
            if (!Words.HasFocus)
                return;
            IPhoneKeys keys = Words.Keys;
            Words.TakeTyped(keys);          // (the letters typed since the field last looked)
            Words.ReleaseFocus();
            keys?.Close();
        }

        /// <summary>While the box is typed in: whether the keyboard is up, and the box above it. A keyboard gone after it was up
        /// (the phone's back) ends the typing, as KeyboardLift has it: the next tap on the box opens it again.</summary>
        public void FollowKeys()
        {
            float keys = Words.HasFocus ? KeysH() : 0f;
            if (Typing && keys <= 0f)
                PutKeysAway();
            SetTyping(keys > 0f);
            if (Typing)
                SetBoxH(TypingH(UiRoot.CanvasSize(Window()).y, keys, worldBound.y));
        }

        /// <summary>The window in pixels (tests give their own).</summary>
        public Func<Vector2> Window = () => new Vector2(Screen.width, Screen.height);

        /// <summary>The keyboard's height now in canvas pixels (KeyboardLift.KeyboardHeight; its fake one is in canvas pixels
        /// already).</summary>
        float KeysH()
        {
            int px = KeyboardLift.KeyboardHeight();
            if (px <= 0 || KeyboardLift.FakeHeight >= 0)
                return px;
            Vector2 window = Window();
            return px * UiRoot.CanvasSize(window).y / Mathf.Max(window.y, 1f);
        }

        /// <summary>How high the box is over a keyboard `keysH` high on a canvas `canvasH` high, when its page's content starts at
        /// `top`: down to KEYS_GAP over the keyboard, no higher than on a new question's page, never under LEAST_H.</summary>
        public static float TypingH(float canvasH, float keysH, float top) =>
            Mathf.Clamp(canvasH - keysH - KEYS_GAP - top, LEAST_H, FORM_H);

        void SetTyping(bool on)
        {
            if (on == Typing)
                return;
            Typing = on;
            if (head != null)
                UiLayout.SetVisible(head, !on);
            UiLayout.SetVisible(Along, !on);
            UiLayout.SetVisible(Line, !on && Line.text != "");
            UiLayout.SetVisible(Typed, on);
            if (!on)
                SetBoxH(boxH);
            Sort();
            TypingChanged?.Invoke();
            if (on)
                schedule.Execute(FollowKeys);       // (once more in its place at the top of the page)
        }

        /// <summary>The box's height, and beside it what has room: SEND always, then OK, then the counter.</summary>
        void SetBoxH(float h)
        {
            if (Words.style.height.keyword == StyleKeyword.Undefined && Words.style.height.value.value == h)
                return;
            Words.style.height = h;
            UiLayout.SetCustomMinimumSize(Words, new Vector2(150f, h));
            const float SEP = 6f, COUNT = 22f;
            if (Typing)
                UiLayout.SetVisible(Typed, h >= 2f * UiKit.TOUCH_MIN + SEP);
            UiLayout.SetVisible(Count, h >= (UiLayout.IsVisible(Typed) ? 2f * UiKit.TOUCH_MIN + SEP : UiKit.TOUCH_MIN) + SEP + COUNT);
        }
    }
}
