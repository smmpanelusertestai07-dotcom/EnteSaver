// HudEditor (smallui lane) = scripts/hud_editor.gd, all of it: the custom HUD editor of the lobby (the HudEditor scene:
// App/Scenes/HudEditorEntry.cs, which the settings' CUSTOM opens through ISceneFlow.GotoHudEditor) and, as
// HudEditorOverlay (Screens/Pause/PauseMenu.HudEditor.cs: hud_editor_overlay.gd), of the in-match menu.
// The widgets are drawn by the match's HUD in its editor mode (hud.gd _draw_editor, with HudNet's preview of an online
// match's buttons): the HUD lane's (hud2). NewHud makes it, set from App/SmalluiHooks.cs (without it, as in a test, the
// editor shows its backdrop and its panel, and still moves the widgets it cannot show). The widgets' places are WolfArena.Save.HudLayout's (hud_layout.gd, hud2's too).
// What differs from Godot, and why:
// - The layers. Godot draws the backdrop, then the HUD (a child), then the panel (a later child). The HUD draws on a UI
//   document of its own (HUD.Create), made after this editor's: so the panel goes on one more document, made after the
//   HUD's (a later document of the same sorting order draws over an earlier one), whose root lets touches through. With
//   no HUD made, or one that is not a Unity component (a test's), the panel stays this element's child, as in Godot.
// - The touches. _input sees each touch before the GUI does: here the panel's root (its visualTree) takes the pointer
//   events in their trickle-down phase, before any element does; a press that picks a widget stops there
//   (set_input_as_handled). A pointer's id is Godot's touch index (the mouse's is 0, as Godot's emulated touch).
// - hud.layout = layout: IHud.Layout has no setter, so the HUD's own dictionary takes the layout's widgets and the editor
//   edits that dictionary (one dictionary for both, as in Godot). The selected id is kept here too (hud.selected_id).
//   hud.queue_redraw() is the HUD's own: in its editor mode it draws every frame.
// - _place_panel.call_deferred() (at the start, after HIDE / SHOW) runs once the panel has been laid out at its new size
//   (its GeometryChangedEvent); Godot's reset_size() is UI Toolkit's own (an absolute element fits its content).
// - The panel makes room (not in Godot, where it lies over what is under it for good): it fades away while a finger drags a
//   widget, and a finger on its title moves it.
// Numbers as in GDScript: floats are doubles, a Vector2 or a Rect2 is float32 (GVec2, GRect2). Checked against Godot
// 4.7.2 running hud_editor.gd itself (Goldens/UI/hud_editor.json, made by Goldens/UI/make_hud_editor.gd).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/hud_editor.gd: "Custom HUD editor: every in-match widget is shown at its place (buttons, joystick, weapon
    /// panel, minimap; the score bar, HP block and kill feed for context; an online match's buttons too: SPEAKER, MIC,
    /// QUICK CHAT and the DUO / SQUAD MARKER can be moved like the rest, CHAT and MUTE follow SPEAKER, a HudNet preview
    /// draws them). Tap a widget to select it, drag it to move it (its anchor follows the screen third it ends up in),
    /// set its size (50-200 %) and opacity (10-100 %), nudge it with the arrows, RESET to the defaults, SAVE
    /// (Game.save_hud_layout) and BACK to the lobby (a second BACK discards unsaved changes)."
    /// </summary>
    public class HudEditor : VisualElement
    {
        public const float NUDGE_PX = 4f;

        public const string HINT = "TAP A CONTROL TO SELECT IT, DRAG TO MOVE IT";
        public const string RESTORED = "DEFAULT LAYOUT RESTORED (TAP SAVE TO KEEP IT)";
        public const string SAVED = "SAVED! USED IN EVERY MATCH";
        public const string UNSAVED = "UNSAVED CHANGES: SAVE, OR BACK AGAIN TO DISCARD";

        /// <summary>The panel's top and its least width (_build_panel: position y 66, custom_minimum_size 560 x 0).</summary>
        public const float PANEL_TOP = 66f;
        public const float PANEL_MIN_W = 560f;
        /// <summary>A finger that has moved a control this far folds the panel away until it lets go (a tap only selects),
        /// and so long it takes to go and to come.</summary>
        public const float FOLD_PX = 8f;
        public const float FOLD_S = 0.12f;
        /// <summary>What the panel keeps to the screen's edges where the player puts it by its head.</summary>
        public const float PANEL_EDGE = 8f;

        /// <summary>
        /// The HUD that shows the widgets (HUD.new() with editor_mode, its layout and HudNet.attach(hud, true, true): the
        /// online buttons' preview), its objects under the given parent: set from App/SmalluiHooks.cs. Null:
        /// no HUD to show them (the editor still edits the layout).
        /// </summary>
        public static Func<Transform, IHud> NewHud;

        // _build_backdrop: the sky over the ground (a GradientTexture2D of Godot's default 64 x 64, top to bottom)
        static readonly float[] SKY_OFFSETS = { 0f, 0.48f, 0.5f, 1f };
        static readonly Color[] SKY_COLORS =
        {
            new Color(0.36f, 0.5f, 0.64f), new Color(0.62f, 0.7f, 0.76f), new Color(0.34f, 0.33f, 0.31f), new Color(0.17f, 0.17f, 0.17f),
        };
        static readonly Color GRID = UiColor.WithAlpha(UiKit.LINE, 0.04f);
        static readonly Color GRID_MIDDLE = UiColor.WithAlpha(UiKit.LINE, 0.13f);
        static readonly Color GLYPH = new Color(1f, 1f, 1f, 0.9f);
        static readonly Color PANEL_COLOR = UiColor.WithAlpha(UiKit.GLASS, 0.88f);
        /// <summary>The fine-move arrows, in order (Vector2.LEFT, UP, DOWN, RIGHT: y goes down).</summary>
        static readonly GVec2[] ARROWS = { GVec2.LEFT, GVec2.UP, GVec2.DOWN, GVec2.RIGHT };

        IHud hud;
        GDict widgetLayout = new GDict();
        string selectedId = "";
        int dragIndex = -1;
        GVec2 dragOffset;
        UiSlider sizeSlider;
        UiSlider alphaSlider;
        Label selLabel;
        UiPanel editPanel;
        UiBox body;
        UiButton hideButton;
        UiButton backButton;
        UiButton resetButton;
        UiButton saveButton;
        bool syncing;
        bool dirty;
        bool backArmed;

        Vector2 canvasSize;        // the editor's size (Godot's `size`)
        Vector2 panelAt;           // where _place_panel put the panel
        bool placePending;         // _place_panel.call_deferred(): once the panel is laid out
        Vector2 dragFrom;          // where the finger that drags a control came down
        bool folded;               // the panel is away while a control is dragged
        VisualElement head;        // the panel's title: the finger that holds it moves the panel
        int headIndex = -1;        // that finger
        Vector2 headFrom;          // from it to the panel's corner
        bool panelMoved;           // the player put the panel where it is: it stays there
        GameObject holder;         // the HUD's objects and the panel's document (Godot: the editor's children)
        UIDocument panelDocument;
        VisualElement touchRoot;   // the panel's visualTree while the editor is in one

        public HudEditor()
        {
            RegisterCallback<AttachToPanelEvent>(OnAttach);
            RegisterCallback<DetachFromPanelEvent>(OnDetach);
        }

        /// <summary>The HUD showing the widgets (null without one).</summary>
        public IHud Hud => hud;

        /// <summary>The layout being edited (HudLayout.resolve's dictionary: the HUD's own when there is a HUD).</summary>
        public GDict Layout => widgetLayout;

        /// <summary>hud.selected_id: the widget selected ("" for none).</summary>
        public string SelectedId => selectedId;

        /// <summary>_drag_index: the finger dragging the selected widget (-1: none).</summary>
        public int DragIndex => dragIndex;

        /// <summary>Changed since the last SAVE (or since it opened).</summary>
        public bool Dirty => dirty;
        /// <summary>The panel is away while a control is dragged: nothing lies under it then.</summary>
        public bool PanelFolded => folded;
        /// <summary>The panel's title, which moves the panel.</summary>
        public VisualElement PanelHead => head;

        /// <summary>A BACK asked about the unsaved changes: the next one leaves.</summary>
        public bool BackArmed
        {
            get => backArmed;
            protected set => backArmed = value;
        }

        /// <summary>The settings panel (BACK, the title, RESET, SAVE; the selection; HIDE; the sliders and arrows).</summary>
        public UiPanel Panel => editPanel;

        /// <summary>The line that says what is selected (or what happened).</summary>
        public Label SelectionLabel => selLabel;

        /// <summary>The panel's lower part (SIZE %, OPACITY %, FINE MOVE) that HIDE folds away.</summary>
        public UiBox Body => body;

        public UiSlider SizeSlider => sizeSlider;
        public UiSlider AlphaSlider => alphaSlider;
        public UiButton HideButton => hideButton;
        public UiButton BackButton => backButton;
        public UiButton ResetButton => resetButton;
        public UiButton SaveButton => saveButton;

        /// <summary>The fine-move arrows' buttons (LEFT, UP, DOWN, RIGHT).</summary>
        public readonly List<UiButton> Arrows = new List<UiButton>();

        /// <summary>The editor's size (the screen's canvas).</summary>
        public Vector2 CanvasSize => canvasSize;

        /// <summary>The UI document the panel is on when it is over the HUD's (null: the panel is this element's child).</summary>
        public UIDocument PanelDocument => panelDocument;

        // ---------------------------------------------------------------------------------------------- _ready

        /// <summary>
        /// _ready: the backdrop, the player's saved layout (HudLayout.current()) shown by the HUD in its editor mode, the
        /// panel, FIRE selected, the panel placed. `viewport`: the editor's size (the screen's canvas); `owner`: where the
        /// HUD's objects go (the scene's entry; null: the scene's root).
        /// </summary>
        public void Ready(Vector2 viewport, Transform owner = null)
        {
            canvasSize = viewport;
            name = "HudEditor";
            UiKit.FullRect(this);
            BuildBackdrop();
            GDict saved = Services.TryGet<GameState>(out var game) ? game.HudLayout : new GDict();
            widgetLayout = HudLayout.Current(saved);
            MakeHud(owner);
            BuildPanel();
            Select("fire_r");
            RegisterCallback<GeometryChangedEvent>(OnResized);
            PlacePanel();          // at the panel's least size until it is laid out (Godot's call_deferred)
            placePending = true;
        }

        void BuildBackdrop()
        {
            var bg = new UiTextureRect();
            UiKit.FullRect(bg);
            bg.Gradient = new GradientTexture2D(SKY_OFFSETS, SKY_COLORS, 64, 64, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f));
            bg.StretchMode = UiTextureRect.STRETCH_SCALE;
            UiLayout.SetMouseFilter(bg, UiLayout.MOUSE_FILTER_IGNORE);
            Add(bg);
            var grid = new Canvas2D();
            UiLayout.SetMouseFilter(grid, UiLayout.MOUSE_FILTER_IGNORE);
            grid.Draw += DrawGrid;
            Add(grid);
        }

        /// <summary>The backdrop's grid (the draw signal of _build_backdrop's grid): 20 columns, 9 rows, the middle line
        /// brighter.</summary>
        public static void DrawGrid(ICanvas2D ci)
        {
            Vector2 s = ci.Size;
            for (int i = 1; i < 20; i++)
            {
                float x = (float)((double)s.x * i / 20.0);
                ci.DrawLine(new Vector2(x, 0f), new Vector2(x, s.y), GRID, 1f);
            }
            for (int j = 1; j < 9; j++)
            {
                float y = (float)((double)s.y * j / 9.0);
                ci.DrawLine(new Vector2(0f, y), new Vector2(s.x, y), GRID, 1f);
            }
            float mid = (float)((double)s.x * 0.5);
            ci.DrawLine(new Vector2(mid, 0f), new Vector2(mid, s.y), GRID_MIDDLE, 1f);
        }

        // HUD.new(), editor_mode, add_child, hud.layout = layout, HudNet.attach(hud, true, true): NewHud's.
        void MakeHud(Transform owner)
        {
            if (NewHud == null)
                return;
            holder = new GameObject("HudEditor");
            if (owner != null)
                holder.transform.SetParent(owner, false);
            hud = NewHud(holder.transform);
            if (hud == null)
                return;
            hud.EditorMode = true;
            ShowLayout(widgetLayout);
        }

        // hud.layout = layout: the HUD's own dictionary (IHud.Layout has no setter) takes the widgets of `fresh`, and the
        // editor edits that one, as the Godot editor and its HUD share one dictionary.
        void ShowLayout(GDict fresh)
        {
            widgetLayout = fresh;
            if (hud == null)
                return;
            GDict shown = hud.Layout;
            if (shown == null || ReferenceEquals(shown, fresh))
                return;
            shown.Clear();
            foreach (var pair in fresh)
                shown[pair.Key] = pair.Value;
            widgetLayout = shown;
        }

        // ---------------------------------------------------------------------------------------------- the panel

        void BuildPanel()
        {
            editPanel = UiKit.Panel(PANEL_COLOR, 10);
            editPanel.style.position = Position.Absolute;
            UiLayout.SetCustomMinimumSize(editPanel, new Vector2(PANEL_MIN_W, 0f));
            editPanel.style.left = -280f;          // (set_anchors_and_offsets_preset(PRESET_CENTER_TOP), position: placed below)
            editPanel.style.top = PANEL_TOP;
            editPanel.style.transitionProperty = new List<StylePropertyName> { new StylePropertyName("opacity") };
            editPanel.style.transitionDuration = new List<TimeValue> { new TimeValue(FOLD_S, TimeUnit.Second) };
            editPanel.RegisterCallback<GeometryChangedEvent>(OnPanelResized);   // (HIDE / SHOW changes its height)
            PanelParent().Add(editPanel);
            var v = new UiBox(true);
            v.Separation = 6;
            editPanel.AddChild(v);
            var top = new UiBox(false);
            top.Separation = 8;
            v.AddChild(top);
            backButton = UiKit.Button("BACK", 19, "dark", new Vector2(96f, 56f));
            backButton.name = "BackButton";
            backButton.Pressed += OnBack;
            top.AddChild(backButton);
            var title = UiKit.Outlined(UiKit.Label("CUSTOM HUD", 30, UiKit.TEXT, "title"), 4);
            UiLayout.SetSizeFlagsHorizontal(title, UiLayout.SIZE_EXPAND_FILL);
            title.style.unityTextAlign = TextAnchor.UpperCenter;     // horizontal_alignment CENTER
            title.pickingMode = PickingMode.Position;
            title.generateVisualContent += DrawGrip;
            title.RegisterCallback<PointerDownEvent>(OnHeadDown);
            head = title;
            top.AddChild(title);
            resetButton = UiKit.Button("RESET", 19, "ghost", new Vector2(100f, 56f));
            resetButton.name = "ResetButton";
            resetButton.Pressed += OnReset;
            top.AddChild(resetButton);
            saveButton = UiKit.Button("SAVE", 20, "primary", new Vector2(110f, 56f));
            saveButton.name = "SaveButton";
            saveButton.Pressed += OnSave;
            top.AddChild(saveButton);
            var selRow = new UiBox(false);
            selRow.Separation = 8;
            v.AddChild(selRow);
            selLabel = UiKit.Label(HINT, 18, UiKit.TEXT, "semi");
            UiLayout.SetSizeFlagsHorizontal(selLabel, UiLayout.SIZE_EXPAND_FILL);
            selLabel.style.unityTextAlign = TextAnchor.MiddleLeft;   // vertical_alignment CENTER
            selRow.AddChild(selLabel);
            hideButton = UiKit.Button("HIDE", 16, "ghost", new Vector2(84f, 56f));
            hideButton.Pressed += ToggleBody;
            selRow.AddChild(hideButton);
            body = new UiBox(true);
            body.Separation = 4;
            v.AddChild(body);
            var sizeRow = UiKit.Slider(100, HudLayout.SIZE_MIN * 100.0, HudLayout.SIZE_MAX * 100.0, OnSize);
            sizeSlider = (UiSlider)sizeRow[0];
            body.AddChild(UiKit.Row("SIZE %", sizeRow, 130f));
            var alphaRow = UiKit.Slider(85, HudLayout.OPACITY_MIN * 100.0, 100, OnAlpha);
            alphaSlider = (UiSlider)alphaRow[0];
            body.AddChild(UiKit.Row("OPACITY %", alphaRow, 130f));
            var nudge = new UiBox(false);
            nudge.Separation = 8;
            nudge.Alignment = UiBox.AlignmentMode.Center;
            body.AddChild(nudge);
            var hint = UiKit.Label("FINE MOVE", 17, UiKit.TEXT_DIM, "semi");
            UiLayout.SetCustomMinimumSize(hint, new Vector2(130f, 0f));
            nudge.AddChild(hint);
            foreach (GVec2 d in ARROWS)
                nudge.AddChild(ArrowButton(d));
        }

        // The panel's parent: this editor, or over a HUD that draws on a UI document of its own, a document made after
        // the HUD's, so the panel shows over the widgets as Godot's later child does.
        VisualElement PanelParent()
        {
            if (!(hud is Component) || holder == null)
                return this;
            panelDocument = UiRoot.Create(holder.transform, null, "HudEditor Panel");
            var root = panelDocument.rootVisualElement;
            root.pickingMode = PickingMode.Ignore;     // (the panel takes its touches; the rest go on to the editor)
            return root;
        }

        // _hide_btn: the sliders and arrows folded away (or back), then the panel placed again at its new height.
        void ToggleBody()
        {
            UiLayout.SetVisible(body, !UiLayout.IsVisible(body));
            hideButton.text = UiLayout.IsVisible(body) ? "HIDE" : "SHOW";
            // (a panel grows by itself but never shrinks: without this HIDE left an empty box as tall as before over the
            // controls under it; Godot's reset_size is UI Toolkit's own here, and _place_panel waits for the new size)
            placePending = true;
        }

        /// <summary>
        /// _place_panel: "Keeps the settings panel in the gap between the minimap and the weapon panel at the top right
        /// (centred when the screen is wide enough), clear of a CHANGE GUN that sits left of that panel."
        /// </summary>
        public void PlacePanel()
        {
            if (editPanel == null || widgetLayout.IsEmpty())
                return;
            Vector2 ps = PanelSize();
            GVec2 at = PanelPosition(widgetLayout, V(canvasSize), V(ps));
            PutPanel(panelMoved ? OnScreen(panelAt, ps) : new Vector2(at.x, at.y), ps);
        }

        void PutPanel(Vector2 at, Vector2 ps)
        {
            panelAt = at;
            editPanel.style.left = at.x;
            editPanel.style.top = at.y;
            SyncPanelRect(at, ps);
        }

        // `at` with the whole panel on the screen (one taller than the screen: its head is)
        Vector2 OnScreen(Vector2 at, Vector2 ps) => new Vector2(
            Mathf.Max(Mathf.Min(at.x, canvasSize.x - PANEL_EDGE - ps.x), PANEL_EDGE),
            Mathf.Max(Mathf.Min(at.y, canvasSize.y - PANEL_EDGE - ps.y), PANEL_EDGE));

        // The panel's head: the finger on it moves the panel, off the controls the player wants to see.
        void OnHeadDown(PointerDownEvent e)
        {
            if (headIndex != -1 || widgetLayout.IsEmpty())
                return;
            headIndex = e.pointerId;
            headFrom = PanelRect().position - (Vector2)e.position;
            e.StopPropagation();
        }

        void MovePanel(Vector2 position)
        {
            panelMoved = true;
            Vector2 ps = PanelSize();
            PutPanel(OnScreen(position + headFrom, ps), ps);
        }

        // Six dots before the title's words: here one takes hold of the panel.
        void DrawGrip(MeshGenerationContext context)
        {
            Rect r = head.contentRect;
            if (float.IsNaN(r.width) || r.width < 40f)
                return;
            Painter2D paint = context.painter2D;
            paint.fillColor = UiKit.TEXT_DIM;
            for (int i = 0; i < 6; i++)
            {
                paint.BeginPath();
                paint.Arc(new Vector2(r.x + 14f + 9f * (i & 1), r.center.y + 9f * ((i >> 1) - 1)), 2f, 0f, 360f);
                paint.Fill();
            }
        }

        // The panel goes while a control is dragged (what lies under it is seen, and takes the control) and comes back when the
        // finger lets go. Its place stays, so the labels keep theirs.
        void Fold(bool on)
        {
            if (folded == on || editPanel == null)
                return;
            folded = on;
            editPanel.style.opacity = on ? 0f : 1f;
        }

        void EndDrag()
        {
            dragIndex = -1;
            Fold(false);
        }

        /// <summary>
        /// Where _place_panel puts a panel of `panelSize` over `layout` on a `vs` screen: at the top (y 66), in the gap
        /// between the minimap's right end and the weapon panel's main slot (8 px clear of each), centred when it fits,
        /// and clear of a CHANGE GUN left of the weapon panel ("only where a small step to the left clears it, as at its
        /// default place; a button the player put further in lies under the panel like any other, HIDE shows it").
        /// </summary>
        public static GVec2 PanelPosition(GDict layout, GVec2 vs, GVec2 panelSize)
        {
            GRect2 mm = HudLayout.MinimapRect(W(layout, "minimap"), vs);
            double lo = (float)(mm.position.x + mm.size.x) + 8.0;           // minimap_rect(...).end.x + 8.0
            double hi = HudLayout.WeaponMain(W(layout, "weapons"), vs).position.x - 8.0;
            double w = GMath.Maxf(panelSize.x, PANEL_MIN_W);
            GDict repick = W(layout, "repick");
            GVec2 rp = HudLayout.Center(repick, vs);
            double clear = rp.x - HudLayout.TouchRadius(repick, vs) - 8.0;
            if (rp.x < hi && rp.y < PANEL_TOP + GMath.Maxf(panelSize.y, 200.0) && clear - w >= vs.x * 0.46 - w * 0.5)
                hi = clear;
            return new GVec2((float)GMath.Clampf(vs.x * 0.5 - w * 0.5, lo, GMath.Maxf(hi - w, lo)), PANEL_TOP);
        }

        // The panel's size (Godot's _panel.size): as laid out, else (not laid out yet) its least width.
        Vector2 PanelSize()
        {
            Vector2 s = editPanel.layout.size;
            float w = float.IsNaN(s.x) ? 0f : s.x;
            float h = float.IsNaN(s.y) ? 0f : s.y;
            return new Vector2(Mathf.Max(w, PANEL_MIN_W), h);
        }

        // The panel's rect on the screen (_panel.get_global_rect()): as laid out, else where PlacePanel put it.
        Rect PanelRect()
        {
            Rect r = editPanel.worldBound;
            if (!float.IsNaN(r.x) && !float.IsNaN(r.y) && !float.IsNaN(r.width) && !float.IsNaN(r.height))
                return r;
            return new Rect(panelAt, PanelSize());
        }

        // _panel.resized -> _sync_panel_rect; and the deferred _place_panel once the new size is known.
        void OnPanelResized(GeometryChangedEvent e)
        {
            Rect r = editPanel.layout;
            SyncPanelRect(r.position, r.size);
            if (!placePending)
                return;
            placePending = false;
            PlacePanel();
        }

        // resized -> _place_panel
        void OnResized(GeometryChangedEvent e)
        {
            Vector2 s = e.newRect.size;
            if (float.IsNaN(s.x) || float.IsNaN(s.y) || s == canvasSize)
                return;
            canvasSize = s;
            PlacePanel();
        }

        /// <summary>_sync_panel_rect: "Tells the HUD where this panel is, so no widget's label is drawn under it."</summary>
        void SyncPanelRect(Vector2 position, Vector2 size)
        {
            if (hud != null && editPanel != null)
                hud.EditorPanel = new Rect(position, size);
        }

        /// <summary>_arrow_button: "Small button with a chevron drawn on it (the UI fonts have no arrow glyphs)."</summary>
        UiButton ArrowButton(GVec2 dir)
        {
            var b = UiKit.Button("", 18, "dark", new Vector2(62f, 56f));
            var glyph = new Canvas2D();
            UiLayout.SetMouseFilter(glyph, UiLayout.MOUSE_FILTER_IGNORE);
            var points = new Vector2[3];
            glyph.Draw += ci => DrawArrow(ci, dir, points);
            b.Add(glyph);
            b.Pressed += () => Nudge(dir);
            Arrows.Add(b);
            return b;
        }

        /// <summary>The chevron of an arrow button pointing `dir` (its glyph's draw signal), into `points` (3).</summary>
        public static void DrawArrow(ICanvas2D ci, GVec2 dir, Vector2[] points)
        {
            GVec2 c = V(ci.Size) * 0.5f;
            GVec2 side = dir.Orthogonal() * 8f;
            GVec2 a = c - dir * 4f + side;
            GVec2 b = c + dir * 5f;
            GVec2 e = c - dir * 4f - side;
            points[0] = new Vector2(a.x, a.y);
            points[1] = new Vector2(b.x, b.y);
            points[2] = new Vector2(e.x, e.y);
            ci.DrawPolyline(points, GLYPH, 3f, true);
        }

        // ---------------------------------------------------------------------------------------------- selecting

        /// <summary>_select: the widget `id` (a key of the layout) selected: what it is above the sliders, which show its
        /// size and opacity.</summary>
        public void Select(string id)
        {
            if (!widgetLayout.Has(id))
                return;
            selectedId = id;
            if (hud != null)
                hud.SelectedId = id;
            selLabel.text = SelectedText(id);
            SyncSliders();
        }

        /// <summary>What _select says of `id`: "SELECTED: " and its name, and where it shows when not in every match.</summary>
        public static string SelectedText(string id)
        {
            string text = "SELECTED: " + GV.Str(HudLayout.LABELS.Get(id, id));
            if (id == "repick")
                text += " (TRAINING GROUND ONLY)";          // shown against the target dummy only
            else if (Has(HudLayout.NET, id))
                text += id == "marker" ? " (ONLINE DUO / SQUAD)" : " (ONLINE MATCHES)";
            return text;
        }

        // _sync_sliders: the selected widget's size (% of its default) and opacity (%), without their callbacks.
        void SyncSliders()
        {
            string id = selectedId;
            if (id.Length == 0 || !widgetLayout.Has(id))
                return;
            syncing = true;
            sizeSlider.Value = GV.Float(W(widgetLayout, id).Get("s")) / GV.Float(W(HudLayout.DEFAULTS, id).Get("s")) * 100.0;
            alphaSlider.Value = GV.Float(W(widgetLayout, id).Get("o")) * 100.0;
            syncing = false;
        }

        // _on_size: the selected widget's size, `val` % of its default (at most 0.45 of the screen's height).
        void OnSize(double val)
        {
            string id = selectedId;
            if (syncing || id.Length == 0)
                return;
            W(widgetLayout, id)["s"] = GMath.Minf(GV.Float(W(HudLayout.DEFAULTS, id).Get("s")) * val / 100.0, 0.45);
            Changed();
        }

        // _on_alpha: the selected widget's opacity, `val` % (10 .. 100).
        void OnAlpha(double val)
        {
            string id = selectedId;
            if (syncing || id.Length == 0)
                return;
            W(widgetLayout, id)["o"] = GMath.Clampf(val / 100.0, HudLayout.OPACITY_MIN, 1.0);
            Changed();
        }

        /// <summary>_nudge: the selected widget NUDGE_PX further along `dir` (its anchor following the screen third).</summary>
        public void Nudge(GVec2 dir)
        {
            string id = selectedId;
            if (id.Length == 0)
                return;
            GVec2 vs = V(canvasSize);
            GDict w = W(widgetLayout, id);
            HudLayout.Place(w, HudLayout.Center(w, vs) + dir * NUDGE_PX, vs);
            Changed();
        }

        void Changed()
        {
            dirty = true;
            backArmed = false;
        }

        // _on_reset: every widget at its default place, size and opacity (not saved until SAVE).
        void OnReset()
        {
            ShowLayout(HudLayout.Resolve(new GDict()));
            PlacePanel();
            Changed();
            selLabel.text = RESTORED;
            SyncSliders();
        }

        // _on_save: the layout saved (Game.save_hud_layout(HudLayout.to_save(layout))); every match uses it.
        void OnSave()
        {
            if (Services.TryGet<GameState>(out var game))
                game.SaveHudLayout(HudLayout.ToSave(widgetLayout));
            dirty = false;
            backArmed = false;
            selLabel.text = SAVED;
            UiKit.Play("ui_select", -4.0);
        }

        /// <summary>_on_back: unsaved changes ask first (a second BACK discards them), then the lobby; not as Godot, with SETTINGS open
        /// on the page the editor was opened from.</summary>
        protected virtual void OnBack()
        {
            if (dirty && !backArmed)
            {
                backArmed = true;
                selLabel.text = UNSAVED;
                return;
            }
            LobbyHooks.SettingsNext = true;
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();
        }

        /// <summary>Android back (NOTIFICATION_WM_GO_BACK_REQUEST): as BACK.</summary>
        public void GoBack() => OnBack();

        // ---------------------------------------------------------------------------------------------- dragging

        /// <summary>
        /// _input's touch (InputEventScreenTouch `index`, pressed or let go, at `position` on the screen's canvas): a press
        /// off the panel on a widget selects it and starts dragging it (true: the press is the editor's, as
        /// set_input_as_handled); letting go of the dragging finger ends the drag.
        /// </summary>
        public bool Touch(int index, bool pressed, Vector2 position)
        {
            if (editPanel == null || widgetLayout.IsEmpty())
                return false;
            GVec2 vs = V(canvasSize);
            if (pressed)
            {
                if (PanelRect().Contains(position))
                    return folded;                 // (a second finger presses nothing on a panel that is away)
                GVec2 p = V(position);
                string id = WidgetAt(widgetLayout, p, vs);
                if (id.Length == 0)
                    return false;
                Select(id);
                dragIndex = index;
                dragFrom = position;
                dragOffset = HudLayout.Center(W(widgetLayout, id), vs) - p;
                return true;
            }
            if (index == dragIndex)
                EndDrag();
            return false;
        }

        /// <summary>_input's InputEventScreenDrag: the dragging finger moves the selected widget with it.</summary>
        public void Drag(int index, Vector2 position)
        {
            if (index != dragIndex || selectedId.Length == 0 || widgetLayout.IsEmpty())
                return;
            GVec2 vs = V(canvasSize);
            HudLayout.Place(W(widgetLayout, selectedId), V(position) + dragOffset, vs);
            Changed();
            if (!folded && (position - dragFrom).sqrMagnitude > FOLD_PX * FOLD_PX)
                Fold(true);
        }

        /// <summary>
        /// _widget_at: "Widget under the finger, as drawn: round buttons (the closest centre) over the weapon panel and the
        /// minimap (their rect), so a button dragged onto the panel can still be picked up." "" for none.
        /// </summary>
        public static string WidgetAt(GDict layout, GVec2 pos, GVec2 vs)
        {
            string best = "";
            double bestD = double.PositiveInfinity;
            for (int pass = 0; pass < 2; pass++)
            {
                IReadOnlyList<string> ids = pass == 0 ? HudLayout.ORDER : HudLayout.NET;
                for (int i = 0; i < ids.Count; i++)
                {
                    string id = ids[i];
                    if (Boxed(id))
                        continue;
                    GRect2 r = HudLayout.HitRect(id, W(layout, id), vs);
                    double rad = GMath.Maxf(r.size.x * 0.5, HudLayout.MIN_TOUCH * HudLayout.Unit(vs));
                    double d = pos.DistanceTo(r.position + r.size * 0.5f) / GMath.Maxf(rad, 1.0);
                    if (d <= 1.2 && d < bestD)
                    {
                        best = id;
                        bestD = d;
                    }
                }
            }
            if (best.Length > 0)
                return best;
            for (int i = 0; i < HudLayout.ORDER.Count; i++)
            {
                string id = HudLayout.ORDER[i];
                if (Boxed(id) && HudLayout.HitRect(id, W(layout, id), vs).Grow(6f).HasPoint(pos))
                    return id;
            }
            return "";
        }

        // kind(id) in ["panel", "square"]: the weapon panel and the minimap (picked by their rect).
        static bool Boxed(string id)
        {
            string kind = HudLayout.Kind(id);
            return kind == "panel" || kind == "square";
        }

        void OnAttach(AttachToPanelEvent e) => Listen(e.destinationPanel?.visualTree);

        // The editor left the screen (queue_free, its scene or its menu gone): its touches, its HUD and its panel go too.
        void OnDetach(DetachFromPanelEvent e)
        {
            Listen(null);
            DropHolder();
        }

        void Listen(VisualElement root)
        {
            if (touchRoot != null)
            {
                touchRoot.UnregisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
                touchRoot.UnregisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
                touchRoot.UnregisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
                touchRoot.UnregisterCallback<PointerCancelEvent>(OnPointerCancel, TrickleDown.TrickleDown);
            }
            touchRoot = root;
            if (root == null)
                return;
            root.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerMoveEvent>(OnPointerMove, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCancelEvent>(OnPointerCancel, TrickleDown.TrickleDown);
        }

        void OnPointerDown(PointerDownEvent e)
        {
            if (Touch(e.pointerId, true, e.position))
                e.StopPropagation();             // get_viewport().set_input_as_handled()
        }

        // Godot's mouse is finger 0 (emulate_touch_from_mouse) and drags only with a button down: a bare mouse moving is
        // no InputEventScreenDrag. A release the panel never saw (let go outside the window) ends that drag here.
        void OnPointerMove(PointerMoveEvent e)
        {
            if (e.pointerId == PointerId.mousePointerId && e.pressedButtons == 0)
            {
                if (dragIndex == e.pointerId)
                    EndDrag();
                if (headIndex == e.pointerId)
                    headIndex = -1;
                return;
            }
            if (headIndex == e.pointerId)
                MovePanel(e.position);
            else
                Drag(e.pointerId, e.position);
        }

        void OnPointerUp(PointerUpEvent e) => LetGo(e.pointerId, e.position);

        void OnPointerCancel(PointerCancelEvent e) => LetGo(e.pointerId, e.position);

        void LetGo(int index, Vector2 position)
        {
            if (index == headIndex)
                headIndex = -1;
            Touch(index, false, position);
        }

        /// <summary>queue_free(): the editor leaves its parent, with its HUD and its panel.</summary>
        public void Free()
        {
            RemoveFromHierarchy();
            Listen(null);
            DropHolder();
        }

        void DropHolder()
        {
            GameObject go = holder;
            holder = null;
            hud = null;
            panelDocument = null;
            if (go == null)
                return;
            if (Application.isPlaying)
                UnityEngine.Object.Destroy(go);
            else
                UnityEngine.Object.DestroyImmediate(go);
        }

        // ---------------------------------------------------------------------------------------------- helpers

        static GDict W(GDict layout, string id) => (GDict)layout[id];

        static GVec2 V(Vector2 v) => new GVec2(v.x, v.y);

        static bool Has(IReadOnlyList<string> ids, string id)
        {
            for (int i = 0; i < ids.Count; i++)
                if (ids[i] == id)
                    return true;
            return false;
        }
    }
}
