using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>
    /// The phone's keyboard as the field that opened it knows it: UI Toolkit's TouchScreenKeyboard, which a field opens when
    /// it gets the focus and whose text it takes over ten times a second. The Editor has none: tests give a stand-in
    /// (UiLineEdit.FakeKeys).
    /// </summary>
    public interface IPhoneKeys
    {
        /// <summary>The text the keyboard holds, which is what the player types into.</summary>
        string Text { get; set; }

        /// <summary>How many characters it takes (0: any number).</summary>
        int Limit { set; }

        /// <summary>Visible while it is open; once it is closed Done, Canceled or LostFocus. (Done is not the done key alone:
        /// IKeyboardDoneKey.)</summary>
        TouchScreenKeyboard.Status Status { get; }

        /// <summary>DisplayServer.virtual_keyboard_hide().</summary>
        void Close();
    }

    /// <summary>
    /// Godot's LineEdit as login.gd builds it (the profile step's name field), on UI Toolkit's TextField: one line
    /// of text the player types, edited in place (the phone's keyboard without Unity's extra input line above it:
    /// hideMobileInput), with Godot's theme items over Godot 4.7.2's default theme for LineEdit
    /// (Goldens/UI/login.json line_edit_theme): the "normal" StyleBox under the text ("read_only" while it is not
    /// editable) and the "focus" one over it while it has the focus (LineEdit's NOTIFICATION_DRAW), the text padded
    /// by the drawn box's content margins and in the middle of the field's height, the font, its size and colours
    /// (font_color, font_uneditable_color while not editable, font_placeholder_color for the placeholder of an
    /// empty field), the caret's colour and the selection's. Godot's signals: text_changed (typing; text set by
    /// code does not emit it) and text_submitted (Enter). max_length cuts what is typed or set; select_all_on_focus
    /// selects the whole text when the field takes the focus; secret masks each character with secret_character
    /// (Godot's default, "\u2022"). Its minimum width does not follow its text (Godot's is four characters): a
    /// container gives it its room. Not ported (no screen uses them yet): the clear button, the right icon, the
    /// context menu's look, font_selected_color.
    /// </summary>
    public class UiLineEdit : TextField
    {
        /// <summary>Godot 4.7.2's default theme for LineEdit: its colours (Goldens/UI/login.json line_edit_theme).</summary>
        public static readonly IReadOnlyDictionary<string, Color> DEFAULT_COLORS = new Dictionary<string, Color>(StringComparer.Ordinal)
        {
            ["font_color"] = new Color(0.875f, 0.875f, 0.875f, 1f),
            ["font_uneditable_color"] = new Color(0.875f, 0.875f, 0.875f, 0.5f),
            ["font_placeholder_color"] = new Color(0.875f, 0.875f, 0.875f, 0.6f),
            ["font_selected_color"] = new Color(1f, 1f, 1f, 1f),
            ["selection_color"] = new Color(0.5f, 0.5f, 0.5f, 1f),
            ["caret_color"] = new Color(0.95f, 0.95f, 0.95f, 1f),
            ["font_outline_color"] = new Color(0f, 0f, 0f, 1f),
            ["clear_button_color"] = new Color(0.875f, 0.875f, 0.875f, 1f),
            ["clear_button_color_pressed"] = new Color(1f, 1f, 1f, 1f),
        };

        /// <summary>Godot 4.7.2's default theme for LineEdit: its "normal" and "read_only" StyleBoxes (a dark
        /// rounded box with a darker bottom edge). Its "focus" box is not ported (its expand margins): every
        /// LineEdit of the game overrides it. Shared: not to be changed.</summary>
        public static readonly IReadOnlyDictionary<string, StyleBox> DEFAULT_STYLES = new Dictionary<string, StyleBox>(StringComparer.Ordinal)
        {
            ["normal"] = DefaultBox(0.6f),
            ["read_only"] = DefaultBox(0.3f),
        };

        /// <summary>Godot's default theme: LineEdit font_size.</summary>
        public const int DEFAULT_FONT_SIZE = 16;

        /// <summary>LineEdit.secret_character's default: what a secret field shows for each character.</summary>
        public const char SECRET_CHARACTER = '\u2022';

        static StyleBoxFlat DefaultBox(float alpha)
        {
            var b = new StyleBoxFlat
            {
                BgColor = new Color(0.1f, 0.1f, 0.1f, alpha),
                BorderColor = new Color(0f, 0f, 0f, alpha),
                BorderWidthBottom = 2,
                CornerDetail = 5,
                ContentMarginLeft = 4f, ContentMarginTop = 4f, ContentMarginRight = 4f, ContentMarginBottom = 4f,
            };
            b.SetCornerRadiusAll(3);
            return b;
        }

        static readonly UiMesh boxMesh = new UiMesh();
        readonly Dictionary<string, StyleBox> styles = new Dictionary<string, StyleBox>(StringComparer.Ordinal);
        readonly Dictionary<string, Color> colors = new Dictionary<string, Color>(StringComparer.Ordinal);
        readonly VisualElement input;
        UnityKeys unityKeys;
        bool focused, selectAll;

        /// <summary>Godot's text_changed(new_text): the player changed the text (typing, pasting, deleting).</summary>
        public event Action<string> TextChanged;

        /// <summary>Godot's text_submitted(new_text): Enter in the field.</summary>
        public event Action<string> TextSubmitted;

        public UiLineEdit()
        {
            isDelayed = false;
            pickingMode = PickingMode.Position;           // mouse_filter STOP, a LineEdit's: the whole field takes a touch
            hideMobileInput = true;                       // edited in place, as Godot's
            selectAllOnFocus = false;
            selectAllOnMouseUp = false;
            textEdition.hidePlaceholderOnFocus = false;   // Godot shows the placeholder while an empty field has the focus
            SetCaretColors(DEFAULT_COLORS["caret_color"], DEFAULT_COLORS["selection_color"]);
            style.fontSize = DEFAULT_FONT_SIZE;
            style.unityTextAlign = TextAnchor.MiddleLeft; // the line in the middle of the field's height
            style.flexBasis = 0f;
            input = this.Q(className: inputUssClassName);
            if (input != null)
            {
                input.style.flexGrow = 1f;
                input.style.backgroundColor = Color.clear;
                input.style.borderLeftWidth = 0f;
                input.style.borderTopWidth = 0f;
                input.style.borderRightWidth = 0f;
                input.style.borderBottomWidth = 0f;
                input.style.marginLeft = 0f;
                input.style.marginTop = 0f;
                input.style.marginRight = 0f;
                input.style.marginBottom = 0f;
                input.style.paddingLeft = 0f;
                input.style.paddingTop = 0f;
                input.style.paddingRight = 0f;
                input.style.paddingBottom = 0f;
                input.style.overflow = Overflow.Hidden;
                var te = input.Q<TextElement>();
                if (te != null) te.style.flexGrow = 1f;
            }
            generateVisualContent += Paint;
            FingerWatch.OnePressPerFinger(this);
            RegisterCallback<FocusInEvent>(_ =>
            {
                focused = true;
                var keys = Keys;                          // (the text inside has opened it with this event)
                if (keys != null) keys.Limit = MaxLength;
                if (selectAll) SelectAll();
                Refresh();
            });
            RegisterCallback<FocusOutEvent>(_ =>
            {
                focused = false;
                Refresh();
            });
            RegisterCallback<DetachFromPanelEvent>(_ => LeavePage());
            RegisterCallback<ChangeEvent<string>>(e =>
            {
                if (e.target != this) return;
                Refresh();
                TextChanged?.Invoke(e.newValue);
            });
            RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                    TextSubmitted?.Invoke(value);
            }, TrickleDown.TrickleDown);
            Refresh();
        }

        /// <summary>The field goes off its page. A Control of Godot's gives the focus back as it leaves the tree, and a LineEdit
        /// takes its selection off and closes the phone's keyboard with it; UI Toolkit forgets a field that is typed in (its
        /// popup's OK, or X) without a word to it: the keyboard would stay over the next page, and the focus would keep the
        /// field.</summary>
        void LeavePage()
        {
            if (focused)
            {
                var keys = Keys;
                focused = false;
                keys?.Close();
                Blur();
                Refresh();
            }
            LetGoOfTheText();
        }

        /// <summary>FocusController.m_SelectedTextElement (internal: found by name).</summary>
        static readonly FieldInfo typedLast = typeof(FocusController).GetField("m_SelectedTextElement",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);

        /// <summary>
        /// UI Toolkit's focus keeps the text that was typed or selected in last, to take its selection off when another one
        /// comes, and nothing public takes it back: with that text the closed page of its field stayed in memory (the name
        /// popup's whole lobby, 1.6 MB of pictures) until the player touched another field. So it is taken back as the field
        /// leaves. In the Editor this fails where this Unity has no such name (then find what its focus keeps now); a phone
        /// goes on without.
        /// </summary>
        void LetGoOfTheText()
        {
            var focus = panel?.focusController;           // (the page's: a field is told before it is off)
            if (focus == null) return;
            if (typedLast == null || typedLast.FieldType != typeof(TextElement))
            {
#if UNITY_EDITOR
                throw new InvalidOperationException("UI Toolkit's FocusController has no TextElement m_SelectedTextElement in this Unity: "
                    + "find where its focus keeps the text typed in last (UiLineEdit.LetGoOfTheText)");
#else
                return;
#endif
            }
            if (!(typedLast.GetValue(focus) is TextElement text) || !Contains(text)) return;
            textSelection.SelectNone();
            typedLast.SetValue(focus, null);
        }

        /// <summary>LineEdit.text: set by code it emits no text_changed (as Godot's), cut to max_length. The phone's
        /// keyboard gets it as well: it holds a text of its own, and the field would take that one back at once (a chat's
        /// line would be there again after SEND, a letter in a field of digits).</summary>
        public string Text
        {
            get => value ?? "";
            set
            {
                string t = Cut(value ?? "");
                SetValueWithoutNotify(t);
                var keys = Keys;
                if (keys != null && !string.Equals(keys.Text, t, StringComparison.Ordinal))
                    keys.Text = t;
                Refresh();
            }
        }

        string Cut(string t) => maxLength > 0 && GStr.Length(t) > maxLength ? GStr.Left(t, maxLength) : t;

        /// <summary>The phone's keyboard this field has open; null when it has none (a desktop, no focus).</summary>
        public IPhoneKeys Keys
        {
            get
            {
                if (FakeKeys != null) return focused ? FakeKeys : null;
                var keyboard = touchScreenKeyboard;
                if (keyboard == null) return null;
                unityKeys ??= new UnityKeys();
                unityKeys.Keyboard = keyboard;
                return unityKeys;
            }
        }

        /// <summary>Tests: a stand-in for the phone's keyboard, open while the field has the focus.</summary>
        public IPhoneKeys FakeKeys { get; set; }

        sealed class UnityKeys : IPhoneKeys
        {
            public TouchScreenKeyboard Keyboard;

            public string Text
            {
                get => Keyboard.text;
                set => Keyboard.text = value;
            }

            public int Limit
            {
                set
                {
                    if (Keyboard.characterLimit != value) Keyboard.characterLimit = value;
                }
            }

            public TouchScreenKeyboard.Status Status => Keyboard.status;

            public void Close()
            {
                if (Keyboard.active) Keyboard.active = false;
            }
        }

        /// <summary>What `keys` holds, taken now, as typed (text_changed): the field looks at its keyboard ten times a
        /// second, and a letter typed just before ENTER would be missing.</summary>
        public void TakeTyped(IPhoneKeys keys)
        {
            string typed = keys?.Text;
            if (typed == null) return;
            typed = Cut(typed);
            if (string.Equals(typed, Text, StringComparison.Ordinal)) return;
            SetValueWithoutNotify(typed);
            EmitTextChanged();
        }

        /// <summary>text_changed.emit(text): what an edit by the player raises, for code that changes the text as the
        /// player would (Godot's tests type so).</summary>
        public void EmitTextChanged()
        {
            Refresh();
            TextChanged?.Invoke(Text);
        }

        /// <summary>text_submitted.emit(text): the field's own ENTER, raised by code (KeyboardLift's OK); only the
        /// handlers run, as when Godot code emits the signal.</summary>
        public void EmitTextSubmitted() => TextSubmitted?.Invoke(Text);

        /// <summary>LineEdit.placeholder_text: shown, in font_placeholder_color, while the field is empty.</summary>
        public string PlaceholderText
        {
            get => textEdition.placeholder ?? "";
            set
            {
                textEdition.placeholder = value;
                Refresh();
            }
        }

        /// <summary>LineEdit.max_length (0: no limit).</summary>
        public int MaxLength
        {
            get => maxLength < 0 ? 0 : maxLength;
            set => maxLength = value > 0 ? value : -1;
        }

        /// <summary>LineEdit.editable: the player can type (the "read_only" box and font_uneditable_color when not).</summary>
        public bool Editable
        {
            get => !isReadOnly;
            set
            {
                isReadOnly = !value;
                Refresh();
            }
        }

        /// <summary>LineEdit.select_all_on_focus.</summary>
        public bool SelectAllOnFocus
        {
            get => selectAll;
            set => selectAll = value;
        }

        /// <summary>LineEdit.secret: each character shown as SECRET_CHARACTER (the text itself is kept as typed).</summary>
        public bool Secret
        {
            get => isPasswordField;
            set
            {
                maskChar = SECRET_CHARACTER;
                isPasswordField = value;
            }
        }

        /// <summary>LineEdit.caret_column (the selection goes): UI Toolkit's cursorIndex, which counts the text's
        /// characters as TextCore lays them out, one per code point as Godot counts (an emoji is one; Unity 6.3's
        /// TextEditingUtilities maps it to the string's UTF-16 index itself). It reads back clamped to the text UI
        /// Toolkit last laid out for drawing: a caret set with a new text shows, and reads back, from the field's next
        /// frame on.</summary>
        public int CaretColumn
        {
            get => cursorIndex;
            set => SelectRange(value, value);
        }

        /// <summary>Control.has_focus().</summary>
        public bool HasFocus => focused;

        /// <summary>Control.release_focus().</summary>
        public void ReleaseFocus() => Blur();

        /// <summary>add_theme_stylebox_override(name, box): "normal", "focus", "read_only".</summary>
        public void AddThemeStyleboxOverride(string name, StyleBox box)
        {
            styles[name] = box;
            Refresh();
        }

        public StyleBox GetThemeStyleboxOverride(string name) => styles.TryGetValue(name, out var box) ? box : null;

        /// <summary>Control.get_theme_stylebox: the override, else the default theme's box (null: neither has one).</summary>
        public StyleBox GetThemeStylebox(string name)
        {
            if (styles.TryGetValue(name, out var box)) return box;
            return DEFAULT_STYLES.TryGetValue(name, out var d) ? d : null;
        }

        public IReadOnlyDictionary<string, StyleBox> StyleboxOverrides => styles;

        /// <summary>add_theme_color_override(name, color): "font_color", "font_uneditable_color",
        /// "font_placeholder_color", "caret_color", "selection_color".</summary>
        public void AddThemeColorOverride(string name, Color color)
        {
            colors[name] = color;
            Refresh();
        }

        public bool HasThemeColorOverride(string name) => colors.ContainsKey(name);

        /// <summary>Control.get_theme_color: the override, else the default theme's colour.</summary>
        public Color GetThemeColor(string name)
        {
            if (colors.TryGetValue(name, out var c)) return c;
            return DEFAULT_COLORS.TryGetValue(name, out var d) ? d : new Color(0f, 0f, 0f, 0f);
        }

        public IReadOnlyDictionary<string, Color> ColorOverrides => colors;

        /// <summary>The kind of font ui.gd gave the field (font(kind)), or null.</summary>
        public string FontKind { get; private set; }

        /// <summary>add_theme_font_override("font", UI.font(kind)).</summary>
        public void AddThemeFontOverride(string kind)
        {
            FontKind = kind;
            UiKit.SetFont(this, kind);
        }

        /// <summary>add_theme_font_size_override("font_size", size).</summary>
        public void AddThemeFontSizeOverride(int size) => style.fontSize = size;

        /// <summary>The StyleBox LineEdit draws under its text: "read_only" while it is not editable, else "normal".</summary>
        public StyleBox CurrentBox => GetThemeStylebox(Editable ? "normal" : "read_only");

        /// <summary>The colour the text is drawn in now: the placeholder's for an empty field, else font_color
        /// (font_uneditable_color while it is not editable).</summary>
        public Color CurrentFontColor
        {
            get
            {
                if (Text.Length == 0) return GetThemeColor("font_placeholder_color");
                return GetThemeColor(Editable ? "font_color" : "font_uneditable_color");
            }
        }

        /// <summary>The drawn box's padding, the text's colour and the caret's, and a repaint.</summary>
        void Refresh()
        {
            var box = CurrentBox;
            style.paddingLeft = box?.GetMargin(StyleBox.Side.Left) ?? 0f;
            style.paddingTop = box?.GetMargin(StyleBox.Side.Top) ?? 0f;
            style.paddingRight = box?.GetMargin(StyleBox.Side.Right) ?? 0f;
            style.paddingBottom = box?.GetMargin(StyleBox.Side.Bottom) ?? 0f;
            style.color = CurrentFontColor;
            SetCaretColors(GetThemeColor("caret_color"), GetThemeColor("selection_color"));
            MarkDirtyRepaint();
        }

        /// <summary>The caret's and the selection's colours. Unity 6.3 marks these setters obsolete for the USS custom
        /// properties --unity-cursor-color and --unity-selection-color, which only a style sheet can give: the
        /// screens are built in code with an empty theme (no style sheet), and the setters still set what is
        /// drawn.</summary>
        void SetCaretColors(Color caret, Color selection)
        {
#pragma warning disable CS0618
            textSelection.cursorColor = caret;
            textSelection.selectionColor = selection;
#pragma warning restore CS0618
        }

        void Paint(MeshGenerationContext mgc)
        {
            var size = layout.size;
            if (!(size.x > 0f) || !(size.y > 0f)) return;
            var r = new Rect(Vector2.zero, size);
            var box = CurrentBox;
            if (box != null)
            {
                box.Draw(boxMesh, r);
                boxMesh.Paint(mgc);
            }
            if (focused && GetThemeStylebox("focus") is StyleBox f)
            {
                f.Draw(boxMesh, r);
                boxMesh.Paint(mgc);
            }
        }
    }
}
