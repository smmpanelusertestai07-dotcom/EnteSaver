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

        UiBox tabs;
        UiGrid grid;
        UiScroll scroll;
        Label infoName;
        Label infoDesc;
        Canvas2D strip;                 // the ground of the name
        Canvas2D newFlag;               // NEW on the word whose list has a card nobody opened yet
        UiBox signs, list;
        UiButton equipButton;
        readonly WardrobeEmotes emotes;                         // EMOTES, this game's own page

        Wardrobe(Lobby owner)
        {
            lobby = owner;
            emotes = new WardrobeEmotes(owner, () => Stage);
        }

        /// <summary>EMOTES: the emote shown there, and its wheel while the page is open (else null).</summary>
        public int ShownEmote => emotes.Shown;
        public EmoteWheelView EmotePlaces => emotes.Wheel;

        bool OnEmotes => string.Equals(Kind, WardrobeRules.EMOTES, StringComparison.Ordinal);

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
            // The words' column is darker than the hall.
            var shade = new VisualElement { name = "WardShade", pickingMode = PickingMode.Ignore };
            shade.style.position = Position.Absolute;
            shade.style.left = shade.style.top = shade.style.bottom = 0f;
            shade.style.width = WardrobeRules.TAB_SIZE.x;
            shade.style.backgroundColor = UiColor.WithAlpha(UiKit.INK, WardrobeRules.TABS_SHADE);
            layer.Add(shade);
            // The page frame's corner: the X and WARDROBE right-aligned beside it.
            var corner = LobbyDialogs.PageCorner(layer, WardrobeRules.TITLE, Leave);
            corner.close.name = "WardrobeClose";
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
            newFlag = new Canvas2D { name = "WardNew", pickingMode = PickingMode.Ignore };
            newFlag.Draw += DrawNew;
            Lobby.Place(newFlag, WardrobeRules.TAB_SIZE.x - NEW_W, -NEW_H * 0.35f, NEW_W, NEW_H);
            tabs[0].Add(newFlag);
            // What the open one has, as small signs beside the words.
            signs = new UiBox(true) { name = "WardSigns", Separation = WardrobeRules.SIGNS_GAP };
            signs.style.position = Position.Absolute;
            signs.style.left = WardrobeRules.SIGNS_AT.x;
            signs.style.top = WardrobeRules.SIGNS_AT.y;
            layer.Add(signs);
            // The list, down to the page's foot.
            list = new UiBox(true);
            UiKit.Anchor(list, 0f, 0f, 0f, 1f, WardrobeRules.COL_LEFT, WardrobeRules.COL_TOP, WardrobeRules.COL_RIGHT, WardrobeRules.COL_BOTTOM);
            UiLayout.SetMouseFilter(list, UiLayout.MOUSE_FILTER_IGNORE);
            layer.Add(list);
            scroll = new UiScroll();                            // (horizontal_scroll_mode DISABLED: the port's only mode)
            UiLayout.SetSizeFlagsVertical(scroll, UiLayout.SIZE_EXPAND_FILL);
            list.AddChild(scroll);
            grid = new UiGrid { Columns = 3, HSeparation = WardrobeRules.GRID_GAP, VSeparation = WardrobeRules.GRID_GAP };
            scroll.Add(grid);
            // The wheel's halves beside him and the tick, on the emotes' page alone.
            layer.Add(emotes.Make());
            // The shown one's name beside his feet, a pose's line under it.
            strip = new Canvas2D { name = "WardName", pickingMode = PickingMode.Ignore };
            strip.style.position = Position.Absolute;
            strip.style.width = WardrobeRules.STRIP_SIZE.x;
            strip.style.height = WardrobeRules.STRIP_SIZE.y;
            strip.Draw += ci => DrawStrip(ci, WardrobeRules.Rarity(ShownRarity()));
            infoName = UiKit.Label("", WardrobeRules.NAME_FONT, UiKit.TEXT, "bold");
            infoName.style.position = Position.Absolute;
            infoName.style.left = 10f;
            infoName.style.top = 0f;
            infoName.style.height = WardrobeRules.STRIP_SIZE.y;
            infoName.style.unityTextAlign = TextAnchor.MiddleLeft;
            strip.Add(infoName);
            infoDesc = UiKit.Label("", WardrobeRules.LINE_FONT, UiKit.TEXT_DIM, "semi");
            infoDesc.style.whiteSpace = WhiteSpace.Normal;      // autowrap_mode WORD_SMART
            infoDesc.style.position = Position.Absolute;
            infoDesc.style.left = 0f;
            infoDesc.style.top = WardrobeRules.STRIP_SIZE.y + 4f;
            infoDesc.style.width = WardrobeRules.STRIP_SIZE.x;
            strip.Add(infoDesc);
            layer.Add(strip);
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
            Fill();
            UiKit.FadeIn(layer, WardrobeRules.FADE_S);
        }

        /// <summary>show_kind: "Another category: its items, the info strip and EQUIP follow."</summary>
        public void ShowKind(string k)
        {
            string was = Kind;
            Kind = k ?? "outfit";
            bool outfits = string.Equals(Kind, "outfit", StringComparison.Ordinal);
            if (tabs != null)
            {
                string on = WardrobeRules.TabNode(WardrobeRules.WordOf(Kind));
                for (int i = 0; i < tabs.childCount; i++)
                    if (tabs[i] is UiButton tb)
                        UiKit.StyleSideTab(tb, string.Equals(tb.name, on, StringComparison.Ordinal));
            }
            Touched();
            if (!string.Equals(was, Kind, StringComparison.Ordinal))
            {
                LookFrom(false);
                Stage?.PlayEmote(Emotes.None);
                if (outfits || OnEmotes)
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
                Stage?.Confirm();
            }
            RedrawItems();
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
                var st0 = Stage;
                var l = Layer;
                Layer = null;
                grid = null;
                scroll = null;
                infoName = null;
                infoDesc = null;
                strip = newFlag = null;
                signs = list = null;
                equipButton = null;
                emotes.Forget();
                st0?.PlayEmote(Emotes.None);
                tabs = null;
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
                Closer = false;                                 // (the way home below ends the closer view)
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
            st.Step(delta);
            if (!string.Equals(Kind, "outfit", StringComparison.Ordinal) || lobby.ModalOpen())
            {
                Touched();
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
            if (acts.Touch())
                Stage?.Stand(WardrobeActs.CUT_S);
        }

        /// <summary>The camera is at his head and chest, or on its way there (this game's own: the Godot game's wardrobe has one view).</summary>
        public bool Closer { get; private set; }

        /// <summary>A tap on him (HeroDrag): the camera comes to his head and chest, or goes back to the whole of him.</summary>
        public void TapHero()
        {
            if (DragAllowed())
                LookFrom(!Closer);
        }

        /// <summary>The camera goes to his head and chest, or back to the whole of him.</summary>
        public void LookFrom(bool closer)
        {
            if (Closer == closer)
                return;
            Closer = closer;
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
            grid.Columns = OnEmotes ? WardrobeEmotes.COLUMNS : 3;
            list.style.width = ListEnd - WardrobeRules.COL_LEFT;
            strip.style.left = ListEnd + WardrobeRules.STRIP_LEFT;
            strip.style.top = OnEmotes ? WardrobeEmotes.STRIP_TOP : WardrobeRules.STRIP_TOP;
            Stage?.Beside(ListEnd);
            FillSigns();
            if (string.Equals(Kind, "outfit", StringComparison.Ordinal))
                foreach (var o in WardrobeRules.CARDS)
                    items.Add(grid.AddChild(Card(o.id, group)));
            else if (OnEmotes)
                for (int e = 0; e < Emotes.Count; e++)
                    items.Add(grid.AddChild(emotes.Tile(e, group, UpdateInfo)));
            else
                foreach (var clip in WardrobeRules.PosesOf(Kind))
                    items.Add(grid.AddChild(Tile(Kind, clip, group)));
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

        /// <summary>The list's right end (units): he stands in the middle of what it leaves free.</summary>
        public float ListEnd => OnEmotes ? WardrobeEmotes.LIST_END : WardrobeRules.COL_RIGHT;

        /// <summary>Whether a finger at `p` on a canvas of `vs` turns him (HeroDrag).</summary>
        public bool InDragZone(Vector2 p, Vector2 vs) => WardrobeRules.InDragZone(p, vs, ListEnd, OnEmotes ? WardrobeEmotes.Beside(vs) : 0f);

        void FillSigns()
        {
            lobby.ForgetDrawn(signs);
            signs.Clear();
            foreach (string k in WardrobeRules.SignsOf(Kind))
            {
                var sign = lobby.DrawnButton(WardrobeRules.SignNode(k), (ci, b) => DrawSign(ci, SignPicture(k), string.Equals(k, Kind, StringComparison.Ordinal)));
                sign.CustomMinimumSize = WardrobeRules.SIGN_SIZE;
                sign.Pressed += () =>
                {
                    UiKit.Play("ui_select", -6.0);
                    if (!string.Equals(k, Kind, StringComparison.Ordinal))
                        ShowKind(k);
                };
                signs.AddChild(sign);
            }
        }

        static Texture SignPicture(string k)
        {
            switch (k)
            {
                case "lobby": return PosePicture(k, "");
                case "victory": return PosePicture(k, "victory");
                case WardrobeRules.EMOTES: return EmoteWheelDraw.Picture(Emotes.Wave);
                default: return UiKit.IconTexture("v_wardrobe");
            }
        }

        /// <summary>The small white picture of a pose (tools/character/poses_look.py made it from the move itself).</summary>
        static Texture2D PosePicture(string kind, string clip) => HudDraw.Tex(WardrobeRules.PoseNode(kind, clip).ToLowerInvariant());

        public static void DrawSign(ICanvas2D ci, Texture picture, bool open)
        {
            Vector2 s = ci.Size;
            ci.DrawRect(new Rect(Vector2.zero, s), UiColor.WithAlpha(WardrobeRules.ITEM_BG, 0.75f));
            HudDraw.Icon(ci, picture, s * 0.5f, s * 0.72f, UiKit.TEXT);
            if (open)
                Frame(ci, s);
        }

        // the open one's, or the shown one's, frame
        static void Frame(ICanvas2D ci, Vector2 s)
        {
            const float w = WardrobeRules.FRAME;
            ci.DrawRect(new Rect(w * 0.5f, w * 0.5f, s.x - w, s.y - w), UiKit.ACCENT, false, w);
        }

        /// <summary>_pose_tile: "A pose tile: its name and line; a tap plays it on the character."</summary>
        UiButton Tile(string k, string clip, UiButtonGroup group)
        {
            var t = lobby.DrawnButton(WardrobeRules.PoseNode(k, clip), (ci, b) =>
                DrawTile(ci, PosePicture(k, clip), "", string.Equals(clip, Equipped(k), StringComparison.Ordinal), b.ButtonPressed));
            t.ToggleMode = true;
            t.ButtonGroup = group;
            t.ButtonPressed = string.Equals(clip, Previewed(k), StringComparison.Ordinal);
            t.CustomMinimumSize = WardrobeRules.CARD_SIZE;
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

        /// <summary>A card with a small white picture on a canvas of its size, a pose's or an emote's: its ground and light, the picture,
        /// the light's line at its foot; the shown one framed, the worn one with the tick in its corner.</summary>
        public static void DrawTile(ICanvas2D ci, Texture picture, string rarity, bool worn, bool shown)
        {
            Vector2 s = ci.Size;
            Ground(ci, s, rarity);
            HudDraw.Icon(ci, picture, new Vector2(s.x * 0.5f, s.y * 0.5f), new Vector2(s.x * 0.94f, s.x * 0.94f), UiKit.TEXT);
            Edge(ci, s, rarity, worn, shown);
        }

        // a card's ground, and the weak light of its rarity on it
        static void Ground(ICanvas2D ci, Vector2 s, string rarity)
        {
            ci.DrawRect(new Rect(Vector2.zero, s), WardrobeRules.ITEM_BG);
            Texture glow = UiKit.RadialGlow(UiColor.WithAlpha(WardrobeRules.Rarity(rarity).Rest, WardrobeRules.GLOW_A)).Texture;
            if (glow != null)
                ci.DrawTextureRect(glow, new Rect(0f, s.y * 0.2f, s.x, s.y * 0.8f), Color.white);
        }

        // the light's line at its foot, brighter at its beginning; the worn one's corner; the shown one's frame
        static void Edge(ICanvas2D ci, Vector2 s, string rarity, bool worn, bool shown)
        {
            WardrobeRules.RarityLook of = WardrobeRules.Rarity(rarity);
            const float h = WardrobeRules.BAR_H;
            ci.DrawRect(new Rect(0f, s.y - h, s.x, h), of.Rest);
            ci.DrawRect(new Rect(0f, s.y - h, s.x / 3f, h), of.Bright);
            if (worn)
                LobbyDialogs.DrawTickCorner(ci, s, WardrobeRules.CARD_TICK);
            if (shown)
                Frame(ci, s);
        }

        const int STRIP_STEPS = 12;

        /// <summary>The name's ground on a canvas of its size: from its left colour to its right one, the bright line over it.</summary>
        public static void DrawStrip(ICanvas2D ci, WardrobeRules.RarityLook of)
        {
            float w = WardrobeRules.STRIP_SIZE.x / STRIP_STEPS, h = WardrobeRules.STRIP_SIZE.y;
            for (int i = 0; i < STRIP_STEPS; i++)
            {
                float k = i / (STRIP_STEPS - 1f), a = 0.92f * (1f - 0.75f * k * k);
                ci.DrawRect(new Rect(i * w, 0f, w, h), UiColor.WithAlpha(Color.Lerp(of.Left, of.Right, k), a));
                ci.DrawRect(new Rect(i * w, 0f, w, 2f), UiColor.WithAlpha(Color.Lerp(of.Bright, of.Rest, k), a));
            }
        }

        // the rarity of the shown one
        string ShownRarity() => OnEmotes ? WardrobeRules.EMOTE_RARITY : string.Equals(Kind, "outfit", StringComparison.Ordinal) ? Looks.Of(PreviewBundle).Rarity : "";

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

        /// <summary>_bundle_card: an outfit's card (Bundle_&lt;id&gt;): its portrait over its own colour's glow, the colour's line
        /// under it; no word on it, its name stands in the strip under the list. A tap puts it on the hero.</summary>
        UiButton Card(string id, UiButtonGroup group)
        {
            Texture portrait = UiKit.Texture("bundle_" + id + ".png");
            string rarity = Looks.Of(id).Rarity;
            var card = lobby.DrawnButton(WardrobeRules.CardNode(id), (ci, b) =>
            {
                bool worn = string.Equals(id, WornCard(), StringComparison.Ordinal);
                DrawCard(ci, portrait, rarity, worn, b.ButtonPressed);
            });
            card.ToggleMode = true;
            card.ButtonGroup = group;
            card.ButtonPressed = string.Equals(id, PreviewBundle, StringComparison.Ordinal);
            card.CustomMinimumSize = WardrobeRules.CARD_SIZE;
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

        /// <summary>An outfit card's drawing on a canvas of its size: the ground and its light, the outfit's picture (CARD_PART) over it, and the
        /// edge (Edge).</summary>
        public static void DrawCard(ICanvas2D ci, Texture portrait, string rarity, bool worn, bool shown)
        {
            var s = ci.Size;
            Ground(ci, s, rarity);
            if (portrait != null)
            {
                Rect p = WardrobeRules.CARD_PART;
                ci.DrawTextureRectRegion(portrait, new Rect(Vector2.zero, s),
                    new Rect(p.x * portrait.width, p.y * portrait.height, p.width * portrait.width, p.height * portrait.height), Color.white);
            }
            Edge(ci, s, rarity, worn, shown);
        }

        const float NEW_W = 52f, NEW_H = 20f;

        /// <summary>NEW on the word of the outfits while one of them was not opened yet (NewLooks).</summary>
        public static void DrawNew(ICanvas2D ci)
        {
            ci.DrawRect(new Rect(0f, 0f, NEW_W, NEW_H), UiKit.GOLD);
            ci.DrawString("heavy", new Vector2(0f, NEW_H - 4f), WardrobeRules.NEW, HAlign.Center, NEW_W, 17, UiKit.INK);
        }

        static bool AnyNew()
        {
            string worn = WornCard();
            foreach (var o in WardrobeRules.CARDS)
                if (NewLooks.Is(o.id) && !string.Equals(o.id, worn, StringComparison.Ordinal))
                    return true;
            return false;
        }

        /// <summary>_update_ward_info: the info strip and EQUIP follow the shown item: its name and line; "the equipped item: a
        /// grey EQUIPPED that does nothing" (a quiet plate with a tick), another one: EQUIP.</summary>
        void UpdateInfo()
        {
            if (infoName == null)
                return;
            UiLayout.SetVisible(emotes.Box, OnEmotes);
            UiLayout.SetVisible(equipButton, !OnEmotes);        // (a place on the wheel is saved as it is laid)
            UiLayout.SetVisible(newFlag, AnyNew());
            strip.QueueRedraw();
            if (OnEmotes)
            {
                infoName.text = Emotes.Name(emotes.Shown);
                infoDesc.text = "";
                return;
            }
            string shown = Previewed(Kind);
            string title, desc;
            bool outfit = string.Equals(Kind, "outfit", StringComparison.Ordinal);
            if (outfit)
                (title, desc) = WardrobeRules.OutfitInfo(shown);
            else
                (title, desc) = WardrobeRules.PoseInfo(Kind, shown);
            infoName.text = title;
            bool on = string.Equals(shown, outfit ? WornCard() : Equipped(Kind), StringComparison.Ordinal);
            infoDesc.text = outfit ? "" : desc;
            if (equipButton != null)
            {
                UiKit.SetCaption(equipButton, on ? WardrobeRules.EQUIPPED : WardrobeRules.EQUIP);
                equipButton.Disabled = on;
                equipButton.HeroStyle = on ? "worn" : "primary";
                if (UiKit.Child(equipButton, "Caption") is Label cap)
                {
                    cap.style.color = on ? UiKit.TEXT_DIM : UiKit.INK;
                    cap.style.bottom = on ? 0f : (float)(WardrobeRules.EQUIP_SIZE.y * UiKit.HERO_WATER * 0.5);
                }
                equipButton.MarkDirtyRepaint();
            }
        }
    }
}
