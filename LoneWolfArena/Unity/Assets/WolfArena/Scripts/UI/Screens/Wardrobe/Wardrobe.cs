// Wardrobe lane: scripts/lobby_wardrobe.gd on main (63d87e2), all of it: WARDROBE over the lobby's 3D stage. The
// lobby opens it through LobbyHooks.OpenWardrobe (App/WardrobeHooks.cs sets it, with the stage it works on); its rules,
// texts and node names are WardrobeRules.cs, the hero and the camera IWardrobeStage.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// lobby_wardrobe.gd (LobbyWardrobe): "WARDROBE in the lobby: the picker over the 3D stage while the camera moves so
    /// the character stands on the right. Left: the categories OUTFIT / LOBBY POSE / VICTORY POSE (WardTab_&lt;kind&gt;);
    /// then the items: outfit cards (the outfit's portrait and its own colour) or pose tiles; the info strip under them;
    /// the page frame's X in the corner (WardrobeClose) and EQUIP under the preview, the page's one main button. A tap on an item shows
    /// it on the character at once (the outfit worn, the pose played), its name in the info strip; EQUIP saves it
    /// (Game.profile bundle, lobby_pose, victory_pose) and turns into a quiet EQUIPPED with a tick;
    /// leaving without EQUIP (X, Android back) puts the equipped outfit back. Every item is free and unlocked: no
    /// prices, no ranks."
    /// One per lobby (Of: Godot's lobby.wardrobe_ui). Its layer is a layer of the lobby's own (lobby.ui), not its popup:
    /// a popup the lobby opens while it is up (a duel challenge, a group invite, the quit question) comes over it and
    /// WARDROBE stays under it with its preview; Android back closes that popup first, then WARDROBE (Lobby.GoBack), and
    /// close_layers closes both (Lobby.CloseLayers). While it is open the lobby is not bare (Lobby.Bare), the hero turns
    /// by a drag in WARDROBE's zone (HeroDrag.InZone) and its frame runs with the lobby's (Lobby.Process: Process).
    /// </summary>
    public sealed class Wardrobe
    {
        const string META = "wardrobe_ui";

        static readonly string[] TL = { "tl" };
        static readonly string[] BR = { "br" };

        readonly Lobby lobby;
        readonly Dictionary<string, string> previewPose = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "lobby", "" },
            { "victory", "" },
        };
        readonly List<UiButton> items = new List<UiButton>();
        readonly WardrobeActs acts = new WardrobeActs();        // what he does by himself (not in the Godot game)

        /// <summary>A longer frame counts as this long for what he does (s): one that loads a body takes nothing of his show.</summary>
        const double LONGEST_S = 0.1;

        UiButton inMatch;               // "IN A MATCH" with its eye, in the info strip
        Label inMatchLine;
        double eye;                     // how long the eye still shows him in the dark (s)

        UiBox tabs;
        UiGrid grid;
        UiScroll scroll;
        Label infoName;
        Label infoDesc;
        UiButton equipButton;
        Canvas2D wornTick;              // the tick before EQUIPPED
        VisualElement itemInfo;                                 // the info strip (EMOTES has its wheel there)
        readonly WardrobeEmotes emotes;                         // EMOTES, this game's own page

        Wardrobe(Lobby owner)
        {
            lobby = owner;
            emotes = new WardrobeEmotes(owner, () => Stage);
        }

        /// <summary>EMOTES: the emote shown there, and its wheel while the page is open (else null).</summary>
        public int ShownEmote => emotes.Shown;
        public EmoteWheelView EmotePlaces => emotes.Wheel;

        bool OnEmotes => string.Equals(Kind, WardrobeEmotes.KIND, StringComparison.Ordinal);

        /// <summary>The lobby's WARDROBE (lobby.wardrobe_ui), made at the first call.</summary>
        public static Wardrobe Of(Lobby lobby)
        {
            if (lobby == null)
                throw new ArgumentNullException(nameof(lobby));
            if (UiLayout.GetMeta(lobby, META) is Wardrobe w)
                return w;
            w = new Wardrobe(lobby);
            UiLayout.SetMeta(lobby, META, w);
            return w;
        }

        /// <summary>The lobby's WARDROBE if one was made (null: never opened).</summary>
        public static Wardrobe Find(Lobby lobby) => lobby != null ? UiLayout.GetMeta(lobby, META) as Wardrobe : null;

        /// <summary>lobby.wardrobe != null: whether `lobby`'s WARDROBE is open now (the lobby's one query: Lobby.Bare,
        /// GoBack, CloseLayers, HeroDrag.InZone; [sp-lineup] Lobby.Lineup.cs: group_view hidden, _sync_lineup's line-up
        /// held off, the plates covered and show_group_members' re-frame skipped while it is open). Allocates nothing.</summary>
        public static bool IsOpenOn(Lobby lobby) => Find(lobby)?.IsOpen == true;

        /// <summary>The lobby it belongs to.</summary>
        public Lobby Lobby => lobby;

        /// <summary>The lobby's stage: the hero (lobby.model) and the camera (null: none, as tests without one).</summary>
        public IWardrobeStage Stage { get; set; }

        /// <summary>layer: the wardrobe layer (node "Wardrobe") while it is open, else null.</summary>
        public VisualElement Layer { get; private set; }

        /// <summary>Whether it is open (lobby.wardrobe != null).</summary>
        public bool IsOpen => Layer != null;

        /// <summary>kind: the open category (a KINDS key).</summary>
        public string Kind { get; private set; } = "outfit";

        /// <summary>preview_bundle: the outfit on the podium while the wardrobe is open (the selected card's).</summary>
        public string PreviewBundle { get; private set; } = "";

        /// <summary>The EQUIP button while open (EquipButton), else null.</summary>
        public UiButton EquipButton => equipButton;

        /// <summary>The info strip's name, mark (EQUIPPED or nothing) and line while open, else null.</summary>
        public Label InfoName => infoName;
        public Label InfoDesc => infoDesc;

        /// <summary>The items shown now (the open category's cards or tiles, in their order).</summary>
        public IReadOnlyList<UiButton> Items => items;

        static GameState Game => Services.TryGet<GameState>(out var g) ? g : null;

        /// <summary>equipped(k): the saved choice of a category (profile bundle, lobby_pose or victory_pose).</summary>
        public static string Equipped(string k)
        {
            var g = Game;
            if (g == null)
                return "";
            switch (k)
            {
                case "lobby":
                    return GV.Str(g.Profile.Get("lobby_pose", ""));
                case "victory":
                    return GV.Str(g.Profile.Get("victory_pose", ""));
                default:
                    return GV.Str(g.Profile.Get("bundle", ""));
            }
        }

        // the card of the outfit worn: its own; for a look only a newer game has (Looks.Newer) the one of the look shown for it
        static string WornCard()
        {
            string saved = Equipped("outfit");
            return Looks.Named(saved)?.Id ?? saved;
        }

        /// <summary>previewed(k): the item shown in a category now.</summary>
        public string Previewed(string k)
        {
            if (string.Equals(k, "outfit", StringComparison.Ordinal))
                return PreviewBundle;
            return k != null && previewPose.TryGetValue(k, out var v) ? v : "";
        }

        /// <summary>
        /// open: the open popup closes, then the layer comes over the lobby as a layer of the lobby's own (lobby.ui, so
        /// the popups that open later come over it; its own controls hidden, the camera on its way to the wardrobe's
        /// view): the shade over the left, the page frame's X (WardrobeClose) and title, the line "EVERYTHING IS FREE
        /// AND UNLOCKED", the categories down the left, the items with the info strip under them, EQUIP bottom
        /// right; the equipped items shown; it fades in.
        /// </summary>
        public void Open()
        {
            if (Layer != null)
                return;
            lobby.Dialogs.CloseModal();
            PreviewBundle = WornCard();
            previewPose["lobby"] = Equipped("lobby");
            previewPose["victory"] = Equipped("victory");
            acts.Touch();
            var layer = new VisualElement { name = WardrobeRules.LAYER_NODE, pickingMode = PickingMode.Ignore };
            UiKit.FullRect(layer);
            layer.RegisterCallback<PointerDownEvent>(_ => Touched(), TrickleDown.TrickleDown);
            lobby.Add(layer);                                   // lobby.ui.add_child(layer)
            Layer = layer;
            if (lobby.MainUi != null)
                UiLayout.SetVisible(lobby.MainUi, false);
            Stage?.MoveCamera(true);
            var shade = UiKit.GradientRect(WardrobeRules.SHADE, true);
            UiKit.FullRect(shade);
            shade.pickingMode = PickingMode.Ignore;
            layer.Add(shade);
            // The page frame's corner: the X and WARDROBE right-aligned beside it.
            var corner = LobbyDialogs.PageCorner(layer, WardrobeRules.TITLE, Leave);
            corner.close.name = "WardrobeClose";
            var note = UiKit.Label(WardrobeRules.NOTE, WardrobeRules.NOTE_FONT, UiKit.TEXT_DIM, "bold");
            note.style.position = Position.Absolute;
            note.style.left = WardrobeRules.NOTE_AT.x;
            note.style.top = WardrobeRules.NOTE_AT.y;
            note.style.minHeight = WardrobeRules.NOTE_H;
            note.style.unityTextAlign = TextAnchor.MiddleLeft;
            layer.Add(note);
            // The categories down the left.
            tabs = new UiBox(true) { name = "WardTabs" };
            tabs.style.position = Position.Absolute;
            tabs.style.left = WardrobeRules.TABS_AT.x;
            tabs.style.top = WardrobeRules.TABS_AT.y;
            tabs.Separation = WardrobeRules.TABS_GAP;
            layer.Add(tabs);
            void Tab(string k, string caption)
            {
                var tb = UiKit.SideTab(caption, string.Equals(k, Kind, StringComparison.Ordinal), WardrobeRules.TAB_FONT, WardrobeRules.TAB_SIZE);
                tb.name = WardrobeRules.TabNode(k);
                tb.Pressed += () => ShowKind(k);
                tabs.AddChild(tb);
            }
            foreach (var (k, caption) in WardrobeRules.KINDS)
                Tab(k, caption);
            Tab(WardrobeEmotes.KIND, WardrobeEmotes.CAPTION);
            // Item grid with the item info strip under it.
            var col = new UiBox(true);
            UiKit.Anchor(col, 0f, 0f, 0f, 1f, WardrobeRules.COL_LEFT, WardrobeRules.COL_TOP, WardrobeRules.COL_RIGHT, WardrobeRules.COL_BOTTOM);
            col.Separation = WardrobeRules.GRID_GAP;
            UiLayout.SetMouseFilter(col, UiLayout.MOUSE_FILTER_IGNORE);
            layer.Add(col);
            scroll = new UiScroll();                            // (horizontal_scroll_mode DISABLED: the port's only mode)
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            col.AddChild(scroll);
            grid = new UiGrid { Columns = 3, HSeparation = WardrobeRules.GRID_GAP, VSeparation = WardrobeRules.GRID_GAP };
            scroll.Add(grid);
            var info = new UiBox(true) { Separation = 0 };
            col.AddChild(info);
            itemInfo = info;
            col.AddChild(emotes.Make());
            var ih = new UiPanel();
            ih.AddThemeStyleboxOverride("panel", UiKit.Chamfer(WardrobeRules.INFO_HEAD, 8, 0, Color.clear, 14f, TL));
            var ihh = new UiBox(false) { Separation = 12 };
            ihh.AddChild(UiKit.Icon("v_wardrobe", 24f, UiKit.TEXT));
            infoName = UiKit.Label("", 24, UiKit.TEXT, "bold");
            UiLayout.SetSizeFlagsHorizontal(infoName, UiLayout.SIZE_EXPAND_FILL);
            ihh.AddChild(infoName);
            ih.AddChild(ihh);
            info.AddChild(ih);
            var ib = new UiPanel();
            ib.AddThemeStyleboxOverride("panel", UiKit.Chamfer(WardrobeRules.INFO_BODY, 8, 0, Color.clear, 14f, BR));
            infoDesc = UiKit.Label("", 17, UiKit.TEXT, "semi");
            infoDesc.style.whiteSpace = WhiteSpace.Normal;      // autowrap_mode WORD_SMART
            var ibb = new UiBox(true) { Separation = 6 };
            ibb.AddChild(infoDesc);
            ibb.AddChild(InMatchRow());
            ib.AddChild(ibb);
            info.AddChild(ib);
            // EQUIP under the preview, alone: the X in the corner leaves. His shoes and what he does stay in sight.
            var row = new UiBox(false) { Alignment = UiBox.AlignmentMode.End };
            var ro = WardrobeRules.ROW_OFFSETS;
            UiKit.Anchor(row, 1f, 1f, 1f, 1f, ro.xMin, ro.yMin, ro.xMax, ro.yMax);
            UiLayout.SetMouseFilter(row, UiLayout.MOUSE_FILTER_IGNORE);
            layer.Add(row);
            equipButton = UiKit.HeroButton(WardrobeRules.EQUIP, WardrobeRules.EQUIP_FONT, WardrobeRules.EQUIP_SIZE);
            equipButton.name = "EquipButton";
            equipButton.Pressed += Equip;
            row.AddChild(equipButton);
            wornTick = new Canvas2D { name = "WornTick", pickingMode = PickingMode.Ignore };
            wornTick.Draw += DrawWornTick;
            float words = WardrobeRules.WORN_TICK + WardrobeRules.WORN_GAP + UiKit.StringWidth("heavy", WardrobeRules.EQUIPPED, WardrobeRules.EQUIP_FONT);
            Lobby.Place(wornTick, (WardrobeRules.EQUIP_SIZE.x - words) * 0.5f, (WardrobeRules.EQUIP_SIZE.y - WardrobeRules.WORN_TICK) * 0.5f,
                WardrobeRules.WORN_TICK, WardrobeRules.WORN_TICK);
            equipButton.Add(wornTick);
            layer.Add(Magnifier());
            Fill();
            UiKit.FadeIn(layer, WardrobeRules.FADE_S);
        }

        /// <summary>"IN A MATCH", an eye before it and what the others see of the outfit after it (WardrobeRules.InMatch); a tap on the
        /// row shows it.</summary>
        UiButton InMatchRow()
        {
            inMatch = new UiButton { name = "InMatchEye", focusable = false };
            inMatch.CustomMinimumSize = new Vector2(0f, WardrobeRules.EYE_ROW_H);
            inMatch.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(1f, 1f, 1f, 0.07f), 8, 0, Color.clear, 10f, BR));
            inMatch.AddThemeStyleboxOverride("hover", UiKit.Chamfer(new Color(1f, 1f, 1f, 0.12f), 8, 0, Color.clear, 10f, BR));
            var down = UiKit.Chamfer(UiColor.WithAlpha(UiKit.ACCENT, 0.3f), 8, 0, Color.clear, 10f, BR);
            inMatch.AddThemeStyleboxOverride("pressed", down);
            inMatch.AddThemeStyleboxOverride("hover_pressed", down);
            inMatch.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            var row = new UiBox(false) { Separation = 10 };
            UiKit.Anchor(row, 0f, 0f, 1f, 1f, 10f, 0f, -10f, 0f);
            row.AddChild(UiKit.Icon("v_eye", 26f, UiKit.ACCENT_LINE));
            var head = UiKit.Label(WardrobeRules.IN_A_MATCH, 16, UiKit.ACCENT_LINE, "heavy");
            head.style.unityTextAlign = TextAnchor.MiddleLeft;
            row.AddChild(head);
            inMatchLine = UiKit.Label("", 16, UiKit.TEXT, "semi");
            inMatchLine.name = "InMatchLine";
            inMatchLine.style.unityTextAlign = TextAnchor.MiddleLeft;
            UiLayout.SetSizeFlagsHorizontal(inMatchLine, UiLayout.SIZE_EXPAND_FILL);
            row.AddChild(inMatchLine);
            row.pickingMode = PickingMode.Ignore;
            row.Query<VisualElement>().ForEach(n => n.pickingMode = PickingMode.Ignore);       // the touch is the row's
            inMatch.Add(row);
            inMatch.Pressed += LookInMatch;
            return inMatch;
        }

        /// <summary>The magnifier beside him: each tap shows the next view of him (NextView).</summary>
        UiButton Magnifier()
        {
            var b = new UiButton { name = "WardView", focusable = false };
            Color ground = UiColor.WithAlpha(UiKit.INK, WardrobeRules.VIEW_BG_A);
            b.AddThemeStyleboxOverride("normal", UiKit.Chamfer(ground, 10, 0, Color.clear, 0f, BR));
            b.AddThemeStyleboxOverride("hover", UiKit.Chamfer(ground, 10, 0, Color.clear, 0f, BR));
            var down = UiKit.Chamfer(UiColor.WithAlpha(UiKit.ACCENT, 0.5f), 10, 0, Color.clear, 0f, BR);
            b.AddThemeStyleboxOverride("pressed", down);
            b.AddThemeStyleboxOverride("hover_pressed", down);
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            var at = WardrobeRules.VIEW_OFFSETS;
            UiKit.Anchor(b, 1f, 1f, 1f, 1f, at.xMin, at.yMin, at.xMax, at.yMax);
            var glass = new Canvas2D { pickingMode = PickingMode.Ignore };
            UiKit.FullRect(glass);
            glass.Draw += DrawMagnifier;
            b.Add(glass);
            b.Pressed += NextView;
            return b;
        }

        static void DrawMagnifier(ICanvas2D ci)
        {
            ci.DrawLine(new Vector2(33f, 33f), new Vector2(42f, 42f), UiKit.TEXT, 6f, true);
            ci.DrawCircle(new Vector2(25f, 25f), 10.5f, UiKit.TEXT, false, 3.5f, true);
        }

        /// <summary>The eye: he turns round once in a darker hall.</summary>
        void LookInMatch()
        {
            UiKit.Play("ui_click", -4.0);
            if (!DragAllowed() || Stage == null)
                return;
            Touched();
            eye = WardrobeRules.EYE_S;
            Stage.ShowInMatch(true);
        }

        /// <summary>show_kind: "Another category: its items, the info strip and EQUIP follow."</summary>
        public void ShowKind(string k)
        {
            string was = Kind;
            Kind = k ?? "outfit";
            bool outfits = string.Equals(Kind, "outfit", StringComparison.Ordinal);
            if (tabs != null)
            {
                string on = WardrobeRules.TabNode(Kind);
                for (int i = 0; i < tabs.childCount; i++)
                    if (tabs[i] is UiButton tb)
                        UiKit.StyleSideTab(tb, string.Equals(tb.name, on, StringComparison.Ordinal));
            }
            Touched();
            if (!string.Equals(was, Kind, StringComparison.Ordinal))
            {
                LookFrom(false);
                Stage?.PlayEmote(Emotes.None);
                if (outfits || string.Equals(Kind, WardrobeEmotes.KIND, StringComparison.Ordinal))
                    Stage?.Stand(WardrobeActs.BLEND_S);         // (from a pose of the other lists)
            }
            Fill();
        }

        /// <summary>equip: "the shown item of the open category is saved (it stays on; EQUIP turns into
        /// EQUIPPED)"; a LOBBY POSE is the hero's pose_choice from now on.</summary>
        public void Equip()
        {
            var g = Game;
            bool changes = string.Equals(Kind, "outfit", StringComparison.Ordinal)
                ? !string.Equals(PreviewBundle, WornCard(), StringComparison.Ordinal)
                : !string.Equals(Previewed(Kind), Equipped(Kind), StringComparison.Ordinal);
            switch (Kind)
            {
                case "outfit":
                    if (g != null && !string.Equals(PreviewBundle, WornCard(), StringComparison.Ordinal))
                        g.Profile["bundle"] = PreviewBundle;
                    break;
                case "lobby":
                    if (g != null)
                        g.Profile["lobby_pose"] = Previewed("lobby");
                    Stage?.SetPoseChoice(WardrobeRules.LobbyPoseClip(Previewed("lobby")));
                    break;
                case "victory":
                    if (g != null)
                        g.Profile["victory_pose"] = Previewed("victory");
                    break;
            }
            g?.SaveProfile();
            UpdateInfo();
            if (changes)
            {
                tickFor = 0f;
                GrowTick(0.0);
                Stage?.Confirm();
            }
            RedrawItems();
        }

        /// <summary>EQUIP that changed something is seen to be done (not in Godot): the ticks on the card and before EQUIPPED grow to their
        /// size, from this share of it, in this time (s).</summary>
        public const float TICK_FROM = 0.4f, TICK_GROWS_S = 0.18f;

        float tickFor = -1f;            // since EQUIP changed something (s), below 0: long ago

        /// <summary>How large the ticks are now, 1: their own size.</summary>
        public float TickScale { get; private set; } = 1f;

        void GrowTick(double delta)
        {
            if (tickFor < 0f)
                return;
            tickFor += (float)delta;
            float t = Mathf.Min(tickFor / TICK_GROWS_S, 1f), back = t - 1f;
            TickScale = t >= 1f ? 1f : TICK_FROM + (1f - TICK_FROM) * (1f + 2.70158f * back * back * back + 1.70158f * back * back);     // (TRANS_BACK out)
            if (t >= 1f)
                tickFor = -1f;
            if (wornTick != null)
                wornTick.style.scale = new Scale(new Vector2(TickScale, TickScale));
            for (int i = 0; i < items.Count; i++)
                if (items[i].ButtonPressed)
                    lobby.RedrawOf(items[i]);
        }

        /// <summary>leave: "X, BACK and Android back: closes; what was not equipped goes back to the saved
        /// choice."</summary>
        public void Leave() => Close();

        /// <summary>
        /// close: the layer goes (a popup over it stays); what was not equipped goes back (the saved outfit and the
        /// lobby's own pose, the lobby's loop with its cheer); the lobby's controls come back and the camera goes back to
        /// the main view (these two also when it was not open, as Godot's).
        /// </summary>
        public void Close()
        {
            if (Layer != null)
            {
                EndInMatch();
                var st0 = Stage;
                var l = Layer;
                Layer = null;
                grid = null;
                scroll = null;
                infoName = null;
                infoDesc = null;
                inMatch = null;
                inMatchLine = null;
                equipButton = null;
                itemInfo = null;
                emotes.Forget();
                st0?.PlayEmote(Emotes.None);
                tabs = null;
                wornTick = null;
                items.Clear();
                lobby.ForgetDrawn(l);                           // (layer.queue_free(): its drawn items with it)
                l.RemoveFromHierarchy();
                // what was not equipped goes back: the saved outfit and the lobby's own pose
                string saved = WornCard();
                var st = Stage;
                if (st != null && st.Worn != null)
                {
                    if (!string.Equals(st.Worn, saved, StringComparison.Ordinal))
                        st.Wear(saved);
                    st.SetPoseChoice(WardrobeRules.LobbyPoseClip(Equipped("lobby")));
                    st.PlayLobby(true);
                }
                PreviewBundle = saved;
                Kind = "outfit";
                Closer = AtShoes = false;                       // (the way home below ends the nearer views)
            }
            if (lobby.MainUi != null)
                UiLayout.SetVisible(lobby.MainUi, true);
            Stage?.MoveCamera(false);
        }

        /// <summary>process: "Every frame: EQUIP is a hero button, which animates." Allocates nothing.</summary>
        public void Process() => Step(Time.unscaledDeltaTime);

        /// <summary>One frame, `delta` s after the last: EQUIP, the stage, and what he does by himself under OUTFIT with nothing over
        /// WARDROBE. Allocates nothing.</summary>
        public void Step(double delta)
        {
            equipButton?.MarkDirtyRepaint();
            var st = Stage;
            if (Layer == null || st == null)
                return;
            delta = Math.Min(delta, LONGEST_S);
            GrowTick(delta);
            st.Step(delta);
            if (!string.Equals(Kind, "outfit", StringComparison.Ordinal) || lobby.ModalOpen())
            {
                Touched();
                return;
            }
            if (eye > 0.0)
            {
                eye -= delta;                                   // (the stage turns him and ends it by itself)
                acts.Touch();
                return;
            }
            switch (acts.Step(delta))
            {
                case WardrobeActs.Cue.Look:
                    st.LookAtHimself(WardrobeActs.BLEND_S);
                    break;
                case WardrobeActs.Cue.Act:
                    st.Act(acts.Clip, WardrobeActs.BLEND_S);
                    break;
                case WardrobeActs.Cue.Stand:
                    st.Stand(WardrobeActs.BLEND_S);
                    break;
            }
        }

        /// <summary>A finger on the page or on him (HeroDrag): what he does by himself is cut, he stands.</summary>
        public void Touched()
        {
            EndInMatch();
            if (acts.Touch())
                Stage?.Stand(WardrobeActs.CUT_S);
        }

        void EndInMatch()
        {
            if (eye <= 0.0)
                return;
            eye = 0.0;
            Stage?.ShowInMatch(false);
        }

        /// <summary>The camera is at his head and chest, or on its way there (this game's own: the Godot game's wardrobe has one view).</summary>
        public bool Closer { get; private set; }

        /// <summary>The camera is at his shoes, or on its way there.</summary>
        public bool AtShoes { get; private set; }

        /// <summary>A tap on him (HeroDrag): the camera comes to his head and chest, or goes back to the whole of him.</summary>
        public void TapHero()
        {
            if (DragAllowed())
                LookFrom(!Closer && !AtShoes);
        }

        /// <summary>The magnifier: from the whole of him to his head and chest, from there to his shoes, and back to the whole of
        /// him.</summary>
        public void NextView()
        {
            if (!DragAllowed())
                return;
            UiKit.Play("ui_click", -4.0);
            Touched();
            if (!Closer)
            {
                LookFrom(!AtShoes);
                return;
            }
            Closer = false;
            AtShoes = true;
            Stage?.MoveToShoes();
        }

        /// <summary>The camera goes to his head and chest, or back to the whole of him.</summary>
        public void LookFrom(bool closer)
        {
            if (Closer == closer && !AtShoes)
                return;
            Closer = closer;
            AtShoes = false;
            Stage?.MoveCloser(closer);
        }

        /// <summary>Whether a drag may turn the hero in WARDROBE's zone now: open, with nothing over it (a popup,
        /// SETTINGS, the match card: lobby.gd _modal_open, which does not count the wardrobe).</summary>
        public bool DragAllowed() => Layer != null && !lobby.ModalOpen();

        /// <summary>_fill_wardrobe: "The open category's items: every outfit in the game's order (the starter first),
        /// or the poses."</summary>
        void Fill()
        {
            if (grid == null)
                return;
            lobby.ForgetDrawn(grid);
            grid.Clear();
            items.Clear();
            var group = new UiButtonGroup();
            if (string.Equals(Kind, "outfit", StringComparison.Ordinal))
            {
                grid.Columns = 3;
                foreach (var o in WardrobeRules.CARDS)
                    items.Add(grid.AddChild(Card(o.id, o.name, group)));
            }
            else if (OnEmotes)
            {
                grid.Columns = WardrobeEmotes.COLUMNS;
                for (int e = 0; e < Emotes.Count; e++)
                    items.Add(grid.AddChild(emotes.Tile(e, group, UpdateInfo)));
            }
            else
            {
                grid.Columns = 2;
                foreach (var clip in WardrobeRules.PosesOf(Kind))
                    items.Add(grid.AddChild(Tile(Kind, clip, group)));
            }
            UiKit.DragScroll(scroll, grid);        // a drag that starts on a card scrolls the items
            BringUp(items.Find(i => i.ButtonPressed));
            UpdateInfo();
        }

        /// <summary>The shown item in sight as its list opens: the look a player wears may be one of the last. Once, as the list
        /// is laid out: with its row in the middle, or as near to it as the list goes; a list that shows it already stays
        /// where it is, and from then on it is the player's.</summary>
        void BringUp(UiButton item)
        {
            if (item == null)
                return;
            UiScroll list = scroll;
            EventCallback<GeometryChangedEvent> laidOut = null;
            laidOut = _ =>
            {
                item.UnregisterCallback(laidOut);
                Rect at = item.layout;
                float high = list.layout.height, from = list.ScrollVertical;
                if (at.yMin < from || at.yMax > from + high)
                    list.ScrollVertical = at.center.y - high * 0.5f;
            };
            item.RegisterCallback(laidOut);
        }

        void RedrawItems()
        {
            for (int i = 0; i < items.Count; i++)
                lobby.RedrawOf(items[i]);
        }

        /// <summary>_pose_tile: "A pose tile: its name and line; a tap plays it on the character."</summary>
        UiButton Tile(string k, string clip, UiButtonGroup group)
        {
            var info = WardrobeRules.PoseInfo(k, clip);
            var t = lobby.DrawnButton(WardrobeRules.PoseNode(k, clip), (ci, b) =>
                DrawTile(ci, info.name, info.line, string.Equals(clip, Equipped(k), StringComparison.Ordinal), b.ButtonPressed, TickScale));
            t.ToggleMode = true;
            t.ButtonGroup = group;
            t.ButtonPressed = string.Equals(clip, Previewed(k), StringComparison.Ordinal);
            t.CustomMinimumSize = WardrobeRules.POSE_SIZE;
            t.Toggled += _ => lobby.RedrawOf(t);
            t.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                previewPose[k] = clip;
                PlayPose(k, clip);
                UpdateInfo();
                RedrawItems();
            };
            return t;
        }

        /// <summary>A pose tile's drawing on a canvas of its size: the chamfered ground, the name and line; the
        /// equipped one framed yellow with the tick, the shown one white, any other a faint edge.</summary>
        public static void DrawTile(ICanvas2D ci, string name, string line, bool equipped, bool pressed, float tick = 1f)
        {
            var sz = ci.Size;
            ci.DrawColoredPolygon(UiKit.ChamferPoints(new Rect(Vector2.zero, sz), 10f, BR), WardrobeRules.ITEM_BG);
            HudDraw.Text(ci, name, new Vector2(16f, 30f), 22, UiKit.TEXT, 0, 0, "heavy");
            HudDraw.Text(ci, line, new Vector2(16f, 62f), 14, UiKit.TEXT_DIM, 0, 0, "semi");
            if (equipped)
            {
                ci.DrawRect(new Rect(new Vector2(1.5f, 1.5f), sz - new Vector2(3f, 3f)), UiKit.ACCENT, false, 3f);
                LobbyDialogs.DrawTickCorner(ci, sz, WardrobeRules.TILE_TICK * tick);
            }
            else if (pressed)
            {
                ci.DrawRect(new Rect(new Vector2(1.5f, 1.5f), sz - new Vector2(3f, 3f)), new Color(1f, 1f, 1f, 0.95f), false, 3f);
            }
            else
            {
                ci.DrawRect(new Rect(new Vector2(0.5f, 0.5f), sz - new Vector2(1f, 1f)), new Color(1f, 1f, 1f, 0.1f), false, 1f);
            }
        }

        /// <summary>_play_pose: "The pose on the character now: a LOBBY POSE as the lobby would play it (STAND TALL, or
        /// the idle with a gesture played at once), or the VICTORY POSE ("" the cheer of the results)."</summary>
        void PlayPose(string k, string clip)
        {
            var st = Stage;
            if (st == null || st.Worn == null)
                return;
            if (string.Equals(k, "victory", StringComparison.Ordinal))
            {
                st.PlayVictory(clip.Length != 0 ? clip : "victory_pose");
                return;
            }
            st.SetPoseChoice(WardrobeRules.LobbyPoseClip(clip));
            st.PlayLobby(true);
            if (WardrobeRules.IsGesture(clip))
                st.PlayClip(clip, 0.3);
        }

        /// <summary>_bundle_card: an outfit's card (Bundle_&lt;id&gt;): its portrait over its own colour's glow, its name
        /// on a strip with the colour's bar under it; a tap puts it on the hero.</summary>
        UiButton Card(string id, string name, UiButtonGroup group)
        {
            Color rc = WardrobeRules.OutfitColor(id);
            Texture portrait = UiKit.Texture("bundle_" + id + ".png");
            Texture glow = UiKit.RadialGlow(UiColor.WithAlpha(rc, WardrobeRules.GLOW_A)).Texture;
            bool effect = Looks.Of(id).Effect.Length != 0;
            var card = lobby.DrawnButton(WardrobeRules.CardNode(id), (ci, b) =>
            {
                bool worn = string.Equals(id, WornCard(), StringComparison.Ordinal);
                DrawCard(ci, rc, portrait, glow, worn, b.ButtonPressed, b.IsHovered(), TickScale);
                DrawSigns(ci, effect, !worn && NewLooks.Is(id));
            });
            card.ToggleMode = true;
            card.ButtonGroup = group;
            card.ButtonPressed = string.Equals(id, PreviewBundle, StringComparison.Ordinal);
            card.CustomMinimumSize = WardrobeRules.CARD_SIZE;
            var nm = UiKit.Ellipsis(UiKit.Label(name, 18, UiKit.TEXT, "bold"));
            nm.style.unityTextAlign = TextAnchor.MiddleLeft;
            Lobby.Place(nm, 9f, WardrobeRules.CARD_SIZE.y - WardrobeRules.STRIP_H, WardrobeRules.CARD_SIZE.x - 18f, WardrobeRules.STRIP_H - WardrobeRules.BAR_H);
            card.Add(nm);
            card.Toggled += _ => lobby.RedrawOf(card);
            card.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                PreviewBundle = id;
                NewLooks.Open(id);
                var st = Stage;
                if (st != null)
                {
                    if (!string.Equals(st.Worn, id, StringComparison.Ordinal))      // (the shown card again: he has it on)
                        st.Wear(id);
                    st.Stand(WardrobeActs.BLEND_S);
                    if (!string.Equals(id, WornCard(), StringComparison.Ordinal))
                        LookFrom(false);        // (what he does with a new outfit is seen whole, his feet too)
                    acts.Show();
                }
                UpdateInfo();
                RedrawItems();
            };
            return card;
        }

        /// <summary>An outfit card's drawing on a canvas of its size: the ground, the outfit's colour as one glow behind the
        /// chest, the upper half of its picture over the whole card (CARD_PART: the clothes are seen, not a small figure), the name
        /// strip on its foot and the colour's bar; the equipped one framed in teal with the tick, the shown one white, a hovered
        /// one half white, any other a faint edge.</summary>
        public static void DrawCard(ICanvas2D ci, Color rc, Texture portrait, Texture glow, bool worn, bool pressed, bool hovered, float tick = 1f)
        {
            var s = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, s), WardrobeRules.ITEM_BG);
            if (glow != null)
                ci.DrawTextureRect(glow, new Rect(Vector2.zero, s), Color.white);
            if (portrait != null)
            {
                Rect p = WardrobeRules.CARD_PART;
                ci.DrawTextureRectRegion(portrait, new Rect(Vector2.zero, s),
                    new Rect(p.x * portrait.width, p.y * portrait.height, p.width * portrait.width, p.height * portrait.height), Color.white);
            }
            // name strip + the outfit's colour bar
            ci.DrawRect(new Rect(0f, s.y - WardrobeRules.STRIP_H, s.x, WardrobeRules.STRIP_H), UiColor.WithAlpha(UiKit.PAGE_BOTTOM, WardrobeRules.STRIP_A));
            ci.DrawRect(new Rect(0f, s.y - WardrobeRules.BAR_H, s.x, WardrobeRules.BAR_H), rc);
            // equipped: teal outline + tick; previewed: white outline
            if (worn)
            {
                ci.DrawRect(new Rect(new Vector2(1.5f, 1.5f), s - new Vector2(3f, 3f)), UiKit.ACCENT, false, 3f);
                LobbyDialogs.DrawTickCorner(ci, new Vector2(s.x, s.y - WardrobeRules.BAR_H), WardrobeRules.CARD_TICK * tick);
            }
            if (pressed && !worn)
                ci.DrawRect(new Rect(new Vector2(1.5f, 1.5f), s - new Vector2(3f, 3f)), new Color(1f, 1f, 1f, 0.95f), false, 3f);
            else if (hovered && !worn)
                ci.DrawRect(new Rect(new Vector2(1f, 1f), s - new Vector2(2f, 2f)), new Color(1f, 1f, 1f, 0.5f), false, 2f);
            else if (!worn)
                ci.DrawRect(new Rect(new Vector2(0.5f, 0.5f), s - new Vector2(1f, 1f)), new Color(1f, 1f, 1f, 0.1f), false, 1f);
        }

        static readonly Vector2[] wornMark = { new Vector2(3f, 14f), new Vector2(10.5f, 21.5f), new Vector2(23.5f, 5.5f) };

        static void DrawWornTick(ICanvas2D ci) => ci.DrawPolyline(wornMark, UiKit.ACCENT_LINE, 4f, true);

        // the signs' shapes, for a card CARD_SIZE wide: the corner, its spark (four points), the plate of NEW
        const float SIGN = 34f, NEW_W = 46f, NEW_H = 22f;
        static readonly Vector2[] corner =
        {
            new Vector2(WardrobeRules.CARD_SIZE.x - SIGN, 0f), new Vector2(WardrobeRules.CARD_SIZE.x, 0f), new Vector2(WardrobeRules.CARD_SIZE.x, SIGN),
        };
        static readonly Vector2[] spark = Spark(new Vector2(WardrobeRules.CARD_SIZE.x - SIGN * 0.31f, SIGN * 0.31f), 9f, 2.8f);
        static readonly Vector2[] plate =
        {
            Vector2.zero, new Vector2(NEW_W, 0f), new Vector2(NEW_W, NEW_H - 7f), new Vector2(NEW_W - 7f, NEW_H), new Vector2(0f, NEW_H),
        };

        static Vector2[] Spark(Vector2 at, float far, float near)
        {
            var p = new Vector2[8];
            for (int i = 0; i < p.Length; i++)
            {
                float a = Mathf.PI * 0.25f * i, r = i % 2 == 0 ? far : near;
                p[i] = at + new Vector2(Mathf.Sin(a), -Mathf.Cos(a)) * r;
            }
            return p;
        }

        /// <summary>The signs of an outfit's card (this game's own): a spark in marigold on a dark corner, top right: its outfit has an
        /// effect; NEW on a cream plate, top left (NewLooks). `ci`: the card's canvas.</summary>
        public static void DrawSigns(ICanvas2D ci, bool effect, bool isNew)
        {
            if (effect)
            {
                ci.DrawColoredPolygon(corner, UiColor.WithAlpha(UiKit.PAGE_BOTTOM, 0.92f));
                ci.DrawColoredPolygon(spark, UiKit.GOLD);
            }
            if (isNew)
            {
                ci.DrawColoredPolygon(plate, UiKit.LIGHT);
                ci.DrawString("heavy", new Vector2(0f, NEW_H - 5.5f), WardrobeRules.NEW, HAlign.Center, NEW_W, 16, UiKit.INK);
            }
        }

        /// <summary>_update_ward_info: the info strip and EQUIP follow the shown item: its name and line; "the equipped item: a
        /// grey EQUIPPED that does nothing" (a quiet plate with a tick), another one: EQUIP.</summary>
        void UpdateInfo()
        {
            if (infoName == null)
                return;
            UiLayout.SetVisible(itemInfo, !OnEmotes);
            UiLayout.SetVisible(emotes.Box, OnEmotes);
            UiLayout.SetVisible(equipButton, !OnEmotes);        // (a place on the wheel is saved as it is laid)
            if (OnEmotes)
                return;                 // (an emote's name stands on its tile)
            string shown = Previewed(Kind);
            string title, desc;
            bool outfit = string.Equals(Kind, "outfit", StringComparison.Ordinal);
            if (outfit)
                (title, desc) = WardrobeRules.OutfitInfo(shown);
            else
                (title, desc) = WardrobeRules.PoseInfo(Kind, shown);
            infoName.text = title;
            bool on = string.Equals(shown, outfit ? WornCard() : Equipped(Kind), StringComparison.Ordinal);
            infoDesc.text = desc;
            if (inMatch != null)
            {
                string line = outfit ? WardrobeRules.InMatch(shown) : "";
                inMatchLine.text = line;
                UiLayout.SetVisible(inMatch, line.Length != 0);
            }
            if (equipButton != null)
            {
                UiKit.SetCaption(equipButton, on ? WardrobeRules.EQUIPPED : WardrobeRules.EQUIP);
                equipButton.Disabled = on;
                equipButton.HeroStyle = on ? "worn" : "primary";
                UiLayout.SetVisible(wornTick, on);
                if (UiKit.Child(equipButton, "Caption") is Label cap)
                {
                    cap.style.color = on ? UiKit.TEXT_DIM : UiKit.INK;
                    cap.style.left = on ? WardrobeRules.WORN_TICK + WardrobeRules.WORN_GAP : 0f;       // (the tick and the word in the middle as one)
                    cap.style.bottom = on ? 0f : (float)(WardrobeRules.EQUIP_SIZE.y * UiKit.HERO_WATER * 0.5);
                }
                equipButton.MarkDirtyRepaint();
            }
        }
    }
}
