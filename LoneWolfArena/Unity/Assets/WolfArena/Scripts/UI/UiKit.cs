using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/ui.gd (pin 19eeff1), the shared UI kit, function by function on UI Toolkit (PLAN 2.4; mirror
    /// naming: font() is Font(), hero_button() is HeroButton()), in the game's own look (design/STYLE_SPEC.txt;
    /// Tools/ported_from/look.txt lists what differs from ui.gd): straight plates with ONE cut corner, the upper left;
    /// teal main buttons with ink letters and water at their foot, cream enamel secondary buttons, dark cards; a thin
    /// wave line as the house sign under a popup's title; the open tab a teal plate, the others quiet words;
    /// bold condensed caps. Everything is drawn with StyleBoxFlat / polygons (no image skins), so it scales to any
    /// screen. Textures (icons, key art) are loaded once and cached. Sizes are canvas pixels (the 1280 x 720 canvas of
    /// UiRoot); a Godot Control is a VisualElement, a Label a Label, a Button a UiButton, a PanelContainer a UiPanel.
    /// </summary>
    public static partial class UiKit
    {
        // The look's colours (Palette, Core.Rules' Tones). What stands here with an opacity is a whole ground of the look; any other
        // opacity is given where it is drawn (UiColor.WithAlpha).
        public static readonly Color ACCENT = Palette.Accent;                               // press me, chosen: a fill, a bar 4 wide, a frame; never a word
        public static readonly Color ACCENT_HI = Palette.AccentHi, ACCENT_LO = Palette.AccentLo;    // the light and the deep end of the main button
        public static readonly Color ACCENT_FILL = Palette.AccentFill;                      // the accent under a word smaller than 28
        public static readonly Color ON_ACCENT = Palette.OnAccent;                          // words and signs on the accent
        public static readonly Color TEXT = Palette.White;                                  // words
        public static readonly Color TEXT_DIM = Palette.Dim;                                // words that matter less
        public static readonly Color LINE = Palette.Line;                                   // lines, ticks, light plates (always with an opacity)
        public static readonly Color GLASS = Palette.Glass;                                 // the dark plate (always with an opacity)
        public static readonly Color INK = Palette.Deep;                                    // the darkest: words on a light plate, a ground nothing shines through
        public static readonly Color PANEL = UiColor.WithAlpha(Palette.Glass, 0.88f);       // a popup's plate
        public static readonly Color CARD = UiColor.WithAlpha(Palette.GlassHi, 0.88f);      // a card on a page
        public static readonly Color ROW = UiColor.WithAlpha(Palette.Line, 0.04f);          // list and setting rows
        public static readonly Color TAB_DARK = UiColor.WithAlpha(Palette.Glass, 0.76f);    // a quieter plate: page columns, a door's far end
        public static readonly Color OFF = UiColor.WithAlpha(Palette.SlateLo, 0.92f);       // a button that cannot be pressed (its word: TEXT .62)
        public static readonly Color PAGE_TOP = Palette.Deep;                               // behind everything
        public static readonly Color PAGE_BOTTOM = UiColor.WithAlpha(Palette.Glass, 0.88f); // the plate a page's words stand on
        public static readonly Color CHAT_BG = UiColor.WithAlpha(Palette.Glass, 0.88f);     // the chat panel
        public static readonly Color SLATE = Palette.Slate, SLATE_LO = Palette.SlateLo;     // a quiet button, from above to below
        public static readonly Color WINDOW = Palette.Window;                               // a window over the page, an open list
        public static readonly Color SHELF = Palette.Shelf, SHELF_LO = Palette.ShelfLo;     // the wall behind a thing one can own
        public static readonly Color GREY = Palette.Grey;                                   // what rests; a common thing's line
        public static readonly Color OURS = Palette.Ours, THEIRS = Palette.Theirs;          // the two sides of a match: a bar, a mark
        public static readonly Color OURS_FILL = Palette.OursFill, THEIRS_FILL = Palette.TheirsFill;    // ... and a plate with a white word on it
        public static readonly Color COIN = Palette.Coin, DIAMOND = Palette.Diamond;        // the two moneys' signs
        public static readonly Color DOT = Palette.Dot;                                     // the small dot with a number: something is waiting; the word NEW (TEXT on it)
        public static readonly Color RARE_1 = Palette.Rare1, RARE_2 = Palette.Rare2, RARE_3 = Palette.Rare3, RARE_4 = Palette.Rare4;    // a rare thing's line
        public static readonly Color ONLINE = Palette.Online, STATUS_ON = Palette.Online;   // somebody is there, somebody talks
        public static readonly Color BAD = Palette.Danger;                                  // a word or a sign that warns
        public static readonly Color DANGER_LO = Palette.DangerLo;                          // the few filled grounds of danger
        public static readonly Color HIT = Palette.Hit;                                     // thin marks of a hit, straight on the world
        public static readonly Color MAP_WATER = Palette.MapWater;                          // water on the small map

        /// <summary>ui.gd FONT_FILES: kind -> Godot's font file. The app's own letters: UiFonts.FONT_FILES.</summary>
        public static readonly IReadOnlyDictionary<string, string> FONT_FILES = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "bold", "res://assets/fonts/ui_bold" },
            { "semi", "res://assets/fonts/ui_semibold" },
            { "title", "res://assets/fonts/title" },
            { "number", "res://assets/fonts/number" },
        };

        public const string ICON_DIR = "res://assets/ui/icons/";
        /// <summary>The smallest touch target (canvas px on the 720 px tall canvas: about 9 mm on a phone).</summary>
        public const float TOUCH_MIN = 56f;
        public const string ART_DIR = "res://assets/ui/";

        /// <summary>Where texture() finds Godot's art folders under Assets/WolfArena/Resources (Resources.Load names:
        /// the same file names, without the extension).</summary>
        static readonly KeyValuePair<string, string>[] ART_FOLDERS =
        {
            new KeyValuePair<string, string>("res://assets/ui/", "Art/UI/"),               // the ui lane's copies
            new KeyValuePair<string, string>("res://assets/textures/", "Art/Textures/"),   // the world lane's
            new KeyValuePair<string, string>(LOOK_DIR, "Art/Look/"),                       // the game's own pictures
            new KeyValuePair<string, string>(MAP_DIR, "Art/map/"),                         // a hall's own picture lies with its models
        };

        /// <summary>The folder of the pictures that only this game has (Tools/look paints them), as texture(path) names it.</summary>
        public const string LOOK_DIR = "res://look/";
        public const string MAP_DIR = "res://map/";

        /// <summary>ICON_DIR's folder as Unity has it, and the pictures asked for so far, by the path they were asked by.</summary>
        const string ICONS = "Art/UI/icons/";
        static readonly Dictionary<string, Picture> pictures = new Dictionary<string, Picture>(StringComparer.Ordinal);
        static int scenes;              // how many scenes have come (NewScene)

        /// <summary>The app's fonts (IUiFonts, registered by AppRoot's RegisterUi).</summary>
        public static IUiFonts Fonts => Services.Get<IUiFonts>();

        /// <summary>
        /// ui.gd font(kind): "bold" / "semi" (words, names, sentences), "title" / "heavy" / "italic" (titles, tabs, buttons),
        /// "number" / "number_italic" / "light" (numbers), "strong" (a heavy word as it is written); any other kind is
        /// "bold" (UiFonts.FONT_FILES). The font file; text in UI Toolkit takes it with SetFont.
        /// </summary>
        public static Font Font(string kind = "bold") => Fonts.Font(kind);

        static readonly FontMetrics measure = new FontMetrics();

        /// <summary>
        /// Font.get_string_size(text, HORIZONTAL_ALIGNMENT_LEFT, -1, size).x of font(kind): the line's width in canvas
        /// pixels, the sum of its glyphs' advances in the kind's file at `size` (FontMetrics) and, for a kind drawn with a
        /// made-up bold (none of the app's: IUiFonts.Style), the room UI Toolkit puts after each bold glyph: the width it lays
        /// the text out at, or a little more (it moves pairs such as AV together). Godot's own width can be a pixel or two off
        /// it: at sizes over 20 its text server rounds each glyph's advance to a whole pixel (to a half or a quarter
        /// below), and it kerns (PLAY AS GUEST in heavy 36: 165 px there).
        /// </summary>
        public static float StringWidth(string kind, string text, int size)
        {
            if (string.IsNullOrEmpty(text))
                return 0f;
            var fonts = Fonts;
            measure.Fonts = fonts;
            float w = measure.Width(fonts.FontAsset(kind), text, size);
            float bold = (fonts.Style(kind) & FontStyle.Bold) != 0 ? fonts.FontAsset(kind).boldStyleSpacing : 0f;
            if (bold > 0f)
            {
                int glyphs = 0;
                for (int i = 0; i < text.Length; i++)
                    if (!char.IsLowSurrogate(text[i]))
                        glyphs++;
                w += glyphs * bold * size / 100f;
            }
            return w;
        }

        /// <summary>Font.get_ascent(size) and get_descent(size) of font(kind): how far the line's top is above its
        /// baseline and its bottom below it (the face's ascent and descent lines, FontMetrics).</summary>
        public static float Ascent(string kind, int size)
        {
            var fonts = Fonts;
            return measure.Ascent(fonts.FontAsset(kind), size);
        }

        public static float Descent(string kind, int size)
        {
            var fonts = Fonts;
            return measure.Descent(fonts.FontAsset(kind), size);
        }

        /// <summary>add_theme_font_override("font", font(kind)) on a text element: the kind's font asset and the
        /// style its derived kinds are drawn with.</summary>
        public static void SetFont(VisualElement element, string kind)
        {
            var fonts = Fonts;
            element.style.unityFontDefinition = FontDefinition.FromSDFFont(fonts.FontAsset(kind));
            element.style.unityFontStyleAndWeight = fonts.Style(kind);
        }

        /// <summary>
        /// ui.gd texture(path): a texture from assets/ui/ (key art, logo, portraits) or its icons/ folder, loaded
        /// once; null when missing (callers fall back to drawn shapes). A path without "res://" is under
        /// ART_DIR; "res://assets/textures/..." are the world lane's textures.
        /// </summary>
        public static Texture2D Texture(string path)
        {
            return path != null ? PictureOf(path).Get() : null;
        }

        /// <summary>The picture texture(path) gives, for a drawing that asks for it in every frame (HudDraw.Tex).</summary>
        public static Picture PictureOf(string path)
        {
            if (!pictures.TryGetValue(path, out var p))
                pictures[path] = p = new Picture(path);
            return p;
        }

        /// <summary>
        /// One picture of the interface: loaded at its first ask and kept, as ui.gd's and hud_draw.gd's caches keep theirs, but
        /// for ForgetPictures. An icon is the HUD's copy of it where there is one (Art/Hud: Godot's present files; Godot has one
        /// folder for the screens and the HUD, this project each icon in the one or the other), so an icon that both show is in the
        /// app and in memory once.
        /// </summary>
        public sealed class Picture
        {
            readonly string path;
            Texture2D texture;
            bool looked;                // loaded, or looked for and not there (texture null)
            int asked;                  // `scenes` at the last ask

            internal Picture(string path) => this.path = path;

            internal bool IsLoaded => texture != null;

            /// <summary>The picture for the scene that is up now; null when there is none. Allocates nothing once it is loaded.</summary>
            public Texture2D Get()
            {
                asked = scenes;
                if (!looked)
                {
                    looked = true;
                    FrameMarks.Set(FrameMarks.Picture);
                    texture = Load();
                }
                return texture;
            }

            Texture2D Load()
            {
                string res = ResourcePathOf(path);
                if (res == null) return null;
                Texture2D t = res.StartsWith(ICONS, StringComparison.Ordinal)
                    ? Resources.Load<Texture2D>(HudDraw.ICON_RESOURCES + res.Substring(ICONS.Length)) : null;
                if (t == null) t = Resources.Load<Texture2D>(res);
                return t != null ? t : null;   // Unity's missing object is null here, as Godot's
            }

            /// <summary>Lets go of the picture and frees its memory at once (Unload).</summary>
            internal bool Free()
            {
                Texture2D t = texture;
                if (!Forget(true)) return false;
                Resources.UnloadAsset(t);
                return true;
            }

            /// <summary>Lets go of a picture that the scene that is up has not asked for, or (`its` too) of any; false when there is none.</summary>
            internal bool Forget(bool its)
            {
                if (texture == null || (asked == scenes && !its)) return false;
                texture = null;
                looked = false;
                return true;
            }
        }

        /// <summary>A large picture that is not shown any more leaves memory now, without a sweep over everything; asked for again it is
        /// loaded again. One that still stands on the screen comes back by itself at its next draw. False: it was not in memory.</summary>
        public static bool Unload(string path) => path != null && pictures.TryGetValue(path, out var p) && p.Free();

        /// <summary>Whether a picture is in memory (tests).</summary>
        public static bool Holds(string path) => path != null && pictures.TryGetValue(path, out var p) && p.IsLoaded;

        /// <summary>Another scene is up (PhoneHost.EnterScene): a picture is its own once it has asked for it.</summary>
        public static void NewScene() => scenes++;

        /// <summary>
        /// The low-memory step's part (PhoneHost): lets go of the pictures that nothing has asked for since the scene that is up
        /// came (in a match the lobby's, in the lobby the HUD's); with `itsOwn` of the scene's own as well (in a menu: those of the
        /// pages closed again). The next sweep (Resources.UnloadUnusedAssets) frees those that nothing else holds: a picture on the
        /// screen is its element's too, and stays. A picture asked for again is loaded again. Returns how many it let go of.
        /// </summary>
        public static int ForgetPictures(bool itsOwn = false)
        {
            int n = 0;
            foreach (var p in pictures.Values)
                if (p.Forget(itsOwn))
                    n++;
            return n;
        }

        /// <summary>The Resources.Load name of a Godot art path ("logo.png" -> "Art/UI/logo"); null outside the
        /// art folders.</summary>
        public static string ResourcePathOf(string path)
        {
            string full = path.StartsWith("res://", StringComparison.Ordinal) ? path : ART_DIR + path;
            foreach (var folder in ART_FOLDERS)
            {
                if (!full.StartsWith(folder.Key, StringComparison.Ordinal)) continue;
                string rest = full.Substring(folder.Key.Length);
                int dot = rest.LastIndexOf('.');
                if (dot > rest.LastIndexOf('/')) rest = rest.Substring(0, dot);
                return rest.Length > 0 ? folder.Value + rest : null;
            }
            return null;
        }

        /// <summary>ui.gd icon_texture: a white glyph from assets/ui/icons/.</summary>
        public static Texture2D IconTexture(string iconName) => Texture(ICON_DIR + iconName + ".png");

        /// <summary>ui.gd box: a flat box with rounded corners (Godot's default 8 segments a corner), an optional
        /// border, and content margins of `margin` at the sides and 0.6 of it above and below.</summary>
        public static StyleBoxFlat Box(Color color, int radius = 8, int border = 0, Color? borderColor = null, float margin = 12f)
        {
            var s = new StyleBoxFlat();
            s.BgColor = color;
            s.SetCornerRadiusAll(radius);
            if (border > 0)
            {
                s.SetBorderWidthAll(border);
                s.BorderColor = borderColor ?? UiColor.WithAlpha(Palette.Line, 0.18f);
            }
            s.ContentMarginLeft = margin;
            s.ContentMarginRight = margin;
            s.ContentMarginTop = (float)(margin * 0.6);
            s.ContentMarginBottom = (float)(margin * 0.6);
            s.AntiAliasing = true;
            return s;
        }

        /// <summary>The house cut: every plate, button and card has ONE cut corner, the upper left.</summary>
        public static readonly string[] HOUSE_CUT = { "tl" };

        /// <summary>
        /// The corners that are cut when a page asks for `corners`. Where a plate is cut is the style's, not the page's: the
        /// pages name the corners that ui.gd cut, "br" for a button or a card and "tl" with "br" for a panel, and both (and no
        /// list at all) mean the one cut, HOUSE_CUT. A list that says how a plate joins what is beside it stays as it is asked
        /// for: none, all four, both corners of one side, "tr" or "bl" alone.
        /// </summary>
        public static string[] Cut(string[] corners)
        {
            if (corners == null) return HOUSE_CUT;
            bool tl = Array.IndexOf(corners, "tl") >= 0, br = Array.IndexOf(corners, "br") >= 0;
            return br && corners.Length == (tl ? 2 : 1) ? HOUSE_CUT : corners;
        }

        /// <summary>
        /// ui.gd chamfer: a box with straight 45-degree cuts of `cut` px on the corners Cut gives for `corners`, an
        /// optional border and skew (x shift of the top edge relative to the bottom, as a fraction of the height).
        /// </summary>
        public static StyleBoxFlat Chamfer(Color color, int cut = 10, int border = 0, Color? borderColor = null,
            float margin = 12f, string[] corners = null, float skew = 0f)
        {
            corners = Cut(corners);
            var s = Box(color, 0, border, borderColor, margin);
            s.CornerDetail = 1;
            s.CornerRadiusTopLeft = Array.IndexOf(corners, "tl") >= 0 ? cut : 0;
            s.CornerRadiusTopRight = Array.IndexOf(corners, "tr") >= 0 ? cut : 0;
            s.CornerRadiusBottomRight = Array.IndexOf(corners, "br") >= 0 ? cut : 0;
            s.CornerRadiusBottomLeft = Array.IndexOf(corners, "bl") >= 0 ? cut : 0;
            if (skew != 0f) s.Skew = new Vector2(skew, 0f);
            return s;
        }

        /// <summary>ui.gd label: text in a font kind, size and colour that lets touches through
        /// (mouse_filter IGNORE). Its text is shown as it is (no rich-text markup, as a Godot Label).</summary>
        public static Label Label(string text, int size = 22, Color? color = null, string kind = "bold")
        {
            var l = new Label();
            l.enableRichText = false;
            l.text = text;
            SetFont(l, kind);
            l.style.fontSize = size;
            l.style.color = color ?? TEXT;
            l.pickingMode = PickingMode.Ignore;
            return l;
        }

        /// <summary>A Godot outline_size as UI Toolkit's text outline width. Godot 4.7.2's outline reaches a quarter of
        /// outline_size beyond the glyphs (FreeType's stroker at outline_size x 16 / 64 px; Canvas2D.OUTLINE_RADIUS),
        /// and UI Toolkit's outline eats into the glyphs as far as it reaches out of them, so outline_size itself
        /// would hollow the letters (WARDROBE's outline 3 left a thin rim): the screenshot pairs match at a quarter.</summary>
        public const float OUTLINE_SCALE = 0.25f;

        /// <summary>ui.gd outlined: an outline round the glyphs (outline_size, font_outline_color; OUTLINE_SCALE).</summary>
        public static Label Outlined(Label l, int size = 5, Color? color = null)
        {
            l.style.unityTextOutlineWidth = size * OUTLINE_SCALE;
            l.style.unityTextOutlineColor = color ?? UiColor.WithAlpha(Palette.Glass, 0.84f);
            return l;
        }

        /// <summary>ui.gd shadowed: drop shadow under a label's glyphs (big titles over art): font_shadow_color at
        /// shadow_offset_x / _y (whole pixels, as Godot's int theme constants).</summary>
        public static Label Shadowed(Label l, Vector2? offset = null, Color? color = null)
        {
            var o = offset ?? new Vector2(0f, 3f);
            l.style.textShadow = new TextShadow
            {
                offset = new Vector2((int)o.x, (int)o.y),
                blurRadius = 0f,
                color = color ?? UiColor.WithAlpha(Palette.Glass, 0.62f),
            };
            return l;
        }

        /// <summary>ui.gd ellipsis: "Long names end in "..." inside the label's width (instead of growing or cutting a
        /// glyph)": clip_text and text_overrun_behavior OVERRUN_TRIM_ELLIPSIS (one line, cut at the label's edge, the
        /// cut marked "..."). Godot leaves out the "..." where fewer than 6 characters would be left; UI Toolkit always
        /// marks the cut (the names it is used for keep far more at their sizes).</summary>
        public static Label Ellipsis(Label l)
        {
            l.style.overflow = Overflow.Hidden;
            l.style.whiteSpace = WhiteSpace.NoWrap;
            l.style.textOverflow = TextOverflow.Ellipsis;
            return l;
        }

        /// <summary>ui.gd center_italic: "The synthetic italic ("italic" font) leans the glyph tops right while a label
        /// centres the upright advances: a centred italic title looks about 0.11 x its size right of centre. This
        /// shifts such a label back (call after its anchors/offsets are set)": offset_left and offset_right less
        /// roundf(size * 0.11) (the margins UiKit.Anchor set).</summary>
        public static Label CenterItalic(Label l, int size)
        {
            float dx = (float)Math.Round(size * 0.11, MidpointRounding.AwayFromZero);
            float left = l.style.marginLeft.keyword == StyleKeyword.Undefined ? l.style.marginLeft.value.value : 0f;
            l.style.marginLeft = left - dx;
            // held by its right edge too (anchors apart): that edge moves as well (the right margin is the negative
            // offset_right); a label with a size of its own keeps it
            if (l.style.right.keyword == StyleKeyword.Undefined)
            {
                float right = l.style.marginRight.keyword == StyleKeyword.Undefined ? l.style.marginRight.value.value : 0f;
                l.style.marginRight = right + dx;
            }
            return l;
        }

        static readonly ConditionalWeakTable<Label, StyleBox> labelStyles = new ConditionalWeakTable<Label, StyleBox>();
        // the labels that draw their StyleBox under their text (PaintLabelBox in their content, once each)
        static readonly ConditionalWeakTable<Label, object> boxPainters = new ConditionalWeakTable<Label, object>();
        static readonly object BoxPainter = new object();
        static readonly UiMesh labelBoxMesh = new UiMesh();       // PaintLabelBox's repaint scratch (one thread)

        /// <summary>
        /// Label.add_theme_stylebox_override("normal", box): the box under the text, its content margins the text's
        /// padding (login.gd's version plate). A StyleBoxFlat with square corners, no border and no skew is the label's
        /// background colour; any other StyleBoxFlat (a border, round or cut corners, a skew, no centre: a room's rule
        /// tag) is drawn under the text with its own geometry (StyleBoxFlat.Draw, as panels and buttons draw theirs,
        /// Godot's order: the style box, then the text); a StyleBoxEmpty or a plain StyleBox draws nothing. A null box
        /// changes nothing (Godot: add_theme_stylebox_override's ERR_FAIL_COND(p_style.is_null())). It never throws:
        /// before (sp-fixnow) a box it could not draw failed here, a crash for any screen that made one.
        /// </summary>
        public static void SetLabelStyle(Label l, StyleBox box)
        {
            if (l == null || box == null)
                return;
            if (box is StyleBoxFlat f && IsPlainBox(f))
                l.style.backgroundColor = f.BgColor;
            else
            {
                l.style.backgroundColor = Color.clear;
                if (box is StyleBoxFlat && !boxPainters.TryGetValue(l, out _))
                {
                    boxPainters.Add(l, BoxPainter);
                    var text = l.generateVisualContent;
                    l.generateVisualContent = PaintLabelBox;     // under the text
                    if (text != null) l.generateVisualContent += text;
                }
            }
            SetPadding(l, box);
            labelStyles.Remove(l);
            labelStyles.Add(l, box);
            l.MarkDirtyRepaint();
        }

        /// <summary>A StyleBoxFlat a label's background colour shows as Godot draws it: square corners, no border, no
        /// skew, its centre drawn.</summary>
        public static bool IsPlainBox(StyleBoxFlat f) =>
            f.BorderWidthLeft == 0 && f.BorderWidthTop == 0 && f.BorderWidthRight == 0 && f.BorderWidthBottom == 0
            && f.CornerRadiusTopLeft == 0 && f.CornerRadiusTopRight == 0 && f.CornerRadiusBottomRight == 0
            && f.CornerRadiusBottomLeft == 0 && f.Skew == Vector2.zero && f.DrawCenter;

        /// <summary>Whether the label draws its StyleBox under its text itself (one its background colour cannot show).</summary>
        public static bool DrawsLabelBox(Label l) =>
            l != null && boxPainters.TryGetValue(l, out _) && labelStyles.TryGetValue(l, out StyleBox box)
            && box is StyleBoxFlat f && !IsPlainBox(f);

        // A label's StyleBoxFlat under its text, when its background colour cannot show it (allocates nothing)
        static void PaintLabelBox(MeshGenerationContext mgc)
        {
            if (!(mgc.visualElement is Label l) || !DrawsLabelBox(l))
                return;
            Vector2 size = l.layout.size;
            if (!(size.x > 0f) || !(size.y > 0f))
                return;
            labelStyles.TryGetValue(l, out StyleBox box);
            box.Draw(labelBoxMesh, new Rect(Vector2.zero, size));
            labelBoxMesh.Paint(mgc);
        }

        /// <summary>The StyleBox SetLabelStyle gave a label (null: none, Godot's default theme's empty one).</summary>
        public static StyleBox LabelStyle(Label l) => labelStyles.TryGetValue(l, out var box) ? box : null;

        /// <summary>ui.gd set_caption: a button's caption: a hero button's "Caption" label, else the button's own text.</summary>
        public static void SetCaption(Button b, string text)
        {
            if (Child(b, "Caption") is Label cap) cap.text = text;
            else b.text = text;
        }

        /// <summary>ui.gd panel: a PanelContainer in a chamfered box (the cut clamped to 4 .. 18 px).</summary>
        public static UiPanel Panel(Color? color = null, int radius = 14, int border = 1)
        {
            var p = new UiPanel();
            p.AddThemeStyleboxOverride("panel", Chamfer(color ?? PANEL, Mathf.Clamp(radius, 4, 18), border, UiColor.WithAlpha(Palette.Line, 0.13f), 18f));
            return p;
        }

        /// <summary>ui.gd spacer: an empty control `h` px tall that lets touches through.</summary>
        public static VisualElement Spacer(float h = 8f)
        {
            var c = new VisualElement();
            c.style.minWidth = 0f;
            c.style.minHeight = h;
            c.pickingMode = PickingMode.Ignore;
            return c;
        }

        /// <summary>ui.gd full_rect (set_anchors_and_offsets_preset(PRESET_FULL_RECT)): the element covers its parent.</summary>
        public static T FullRect<T>(T c) where T : VisualElement
        {
            c.style.position = Position.Absolute;
            c.style.left = 0f;
            c.style.top = 0f;
            c.style.right = 0f;
            c.style.bottom = 0f;
            return c;
        }

        /// <summary>A StyleBox's content margins as an element's padding (a Container keeps its children inside them).</summary>
        public static void SetPadding(VisualElement e, StyleBox box)
        {
            e.style.paddingLeft = box != null ? box.GetMargin(StyleBox.Side.Left) : 0f;
            e.style.paddingTop = box != null ? box.GetMargin(StyleBox.Side.Top) : 0f;
            e.style.paddingRight = box != null ? box.GetMargin(StyleBox.Side.Right) : 0f;
            e.style.paddingBottom = box != null ? box.GetMargin(StyleBox.Side.Bottom) : 0f;
        }

        /// <summary>Node.get_node_or_null(name) for a direct child.</summary>
        public static VisualElement Child(VisualElement parent, string name)
        {
            for (int i = 0; i < parent.childCount; i++)
                if (parent[i].name == name) return parent[i];
            return null;
        }

        /// <summary>Audio.play(sound, volume_db): the app's IAudio (the data lane's), when there is one.</summary>
        public static void Play(string soundName, double volumeDb)
        {
            if (Services.TryGet<IAudio>(out var audio)) audio.Play(soundName, volumeDb);
        }
    }
}
