using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Net.Protocol;
using WolfArena.Save;
using WolfArena.Server;

namespace WolfArena.UI
{
    /// <summary>
    /// scripts/login.gd (pin 19eeff1), its second half: "2. CREATE PROFILE (first time only): the name (with a RANDOM
    /// suggestion), a profile picture (the emblem, drawn ones, outfit portraits), a name card (the banners), a live
    /// preview of the card and the player ID, made on the phone (Cloud.prepare_identity). CONFIRM writes name,
    /// name_set, guest_ok, avatar and banner (create_profile), shows WELCOME and goes to the lobby; returning players
    /// never see this again." From _open_profile through _welcome, with avatar_texture, banner_texture,
    /// create_profile, _draw_cover and _dice_texture. The tweens are the screen's own (UiTweens, stepped by Process:
    /// Godot's timing, so a test can step them). What the port takes from services the other lanes register:
    /// GameState (the profile, clean_name, random_name, level, save_profile), Cloud (prepare_identity and my_id:
    /// Game.cloud_service(), which RegisterNet registers), IRestoreLink (restore.enabled()), ISceneFlow (goto_lobby)
    /// and IAudio; DeviceRestore's notice (Game.cloud.restore.notice: progress that came back while this step is open)
    /// is RestoreNotice and ClearRestoreNotice, the Cloud's restore (Cloud.Restore: IRestoreNotice.Notice) unless a test
    /// sets them.
    /// </summary>
    public sealed partial class Login
    {
        /// <summary>_update_id's texts.</summary>
        public const string ID_MADE_NOTE = "Made on this phone. Friends can add you by this ID.";
        public const string ID_CREATING_NOTE = "Creating your player ID on this phone...";
        public const string ID_NONE = "ID  --------";

        /// <summary>_confirm's shake of the name field (position.x from where it is, each 0.04 s).</summary>
        public static readonly float[] SHAKE = { 10f, -8f, 6f, -3f, 0f };
        public const double SHAKE_STEP_S = 0.04;

        /// <summary>_welcome: the cut to the lobby comes 1.7 s after CONFIRM.</summary>
        public const double LOBBY_AFTER_S = 1.7;
        /// WELCOME BACK stays longer: its line says what to do about the coins (BACK_LINE), two sentences to read.
        public const double BACK_AFTER_S = 3.2;

        /// <summary>A server that gave no answer is asked again so long after it while the profile step is open (AskServer; not in Godot),
        /// each time after twice as long, up to the lobby's wait (ServerApi.HELLO_RETRY_S).</summary>
        public const double ASK_AGAIN_S = 4.0;

        /// <summary>The left column's width as Godot 4.7.2 lays it out. _build_profile sizes it (COL_W, 0) before it is
        /// in the tree, where Godot measures a label in the engine's own fallback font at 16 px: the name rules' line
        /// is 598 px so (508 px in its font, once in the tree). The column grows to that and keeps it, the name field
        /// and the tabs filling it; the grids, COL_W wide, start at its left edge.</summary>
        public const float LEFT_W = 598f;

        static readonly string[] CREATING = { "CREATING.", "CREATING..", "CREATING..." };

        /// <summary>device_restore.gd notice (`Game.cloud and Game.cloud.restore.notice`): progress came back from this
        /// phone's restore copy and nothing has said so yet. The app's Cloud's restore (CloudRestore: the DeviceRestore
        /// RegisterNet gives it); false with no Cloud or no restore yet.</summary>
        public Func<bool> RestoreNotice = () => CloudRestore()?.Notice == true;

        /// <summary>Game.cloud.restore.notice = false: _welcome_back said it (the lobby does not say it again).</summary>
        public Action ClearRestoreNotice = () =>
        {
            IRestoreNotice back = CloudRestore();
            if (back != null)
                back.Notice = false;
        };

        /// <summary>Game.cloud_service() (App's LoginEntry gives NetHost.CloudService, as the lobby's SocialEnv has it): the
        /// game's Cloud, made on its first use. PLAY AS GUEST asks for the player's key with it: on a first start nothing
        /// has made the Cloud before. Null (a page of a test): the Cloud Services has, if any.</summary>
        public Func<Cloud> CloudService;

        double idT;
        string avatar = "", banner = "";
        bool markProfile;
        bool serverSilent;               // the server was asked (AskServer) and gave no good answer (OnlineOpen)
        double askT, askGap;             // s until a silent server is asked again, and the wait after that question
        float boxW;
        string shownId = "", shownCode = "";
        VisualElement profileUi;
        VisualElement box;
        readonly List<VisualElement> fading = new List<VisualElement>();   // the profile step's parts that leave for WELCOME
        UiLineEdit nameField;
        Label nameHint;
        UiButton confirmBtn;
        readonly List<UiButton> tiles = new List<UiButton>();
        VisualElement card;
        UiTextureRect cardArt;
        UiTextureRect cardAvatar;
        Label cardName;
        Label cardId;
        Label cardLv;                    // the card's level (progress that came back has its own: WelcomeBack)
        Label idValue;
        Label idNote;
        readonly UiTweens tweens = new UiTweens();

        static readonly Dictionary<string, Sprite> art = new Dictionary<string, Sprite>(StringComparer.Ordinal);
        static Texture2D dice;
        static readonly PolyCanvas tileCanvas = new PolyCanvas();
        static readonly PolyCanvas backCanvas = new PolyCanvas();

        /// <summary>The profile step ("ProfileStep"; null until PLAY AS GUEST builds it).</summary>
        public VisualElement ProfileStep => profileUi;

        /// <summary>"ProfileBox": the profile step's content, centred on the screen.</summary>
        public VisualElement ProfileBox => box;

        /// <summary>The name card preview ("NameCard").</summary>
        public VisualElement NameCard => card;

        /// <summary>The choice the picture tiles and the card show now (_avatar, _banner).</summary>
        public string Avatar => avatar;
        public string Banner => banner;

        /// <summary>The parts of the profile step that fade for WELCOME (_fading).</summary>
        public IReadOnlyList<VisualElement> Fading => fading;

        /// <summary>The screen's running tweens (Process steps them).</summary>
        public UiTweens Tweens => tweens;

        static GDict Profile() => Services.TryGet<GameState>(out var g) ? g.Profile : null;

        /// <summary>Game (the autoload): the app's GameState, which RegisterData registers first thing.</summary>
        static GameState Game() => Services.Get<GameState>();

        /// <summary>Game.cloud: the game's Cloud once something made it (CloudService), null until then.</summary>
        static Cloud GameCloud() => Services.TryGet<Cloud>(out var c) ? c : null;

        /// <summary>Game.cloud.restore's notice: the app's Cloud's DeviceRestore (Cloud.Restore, Core's IRestoreNotice);
        /// null with no Cloud, before RegisterNet gave it one, or with a restore that has no notice.</summary>
        static IRestoreNotice CloudRestore() => GameCloud()?.Restore as IRestoreNotice;

        // ---------------------------------------------------------------- shared helpers

        /// <summary>
        /// avatar_texture: "A profile picture's art: the game's emblem, a drawn picture (assets/ui/avatars/&lt;id&gt;.png)
        /// or an outfit portrait's head and shoulders; null for an id the game does not know." Made once per id, as a
        /// Sprite: the whole picture, or a portrait's PORTRAIT_CROP of bundle_&lt;id&gt;.png (Godot's AtlasTexture). A look of
        /// a newer game has the picture of the look shown for it (Looks.Of).
        /// </summary>
        public static Sprite AvatarTexture(string id)
        {
            string key = "avatar:" + id;
            if (art.TryGetValue(key, out var found))
                return found;
            Sprite t = null;
            if (id == GV.Str(GameState.DEFAULT_PROFILE["avatar"]))
                t = Whole(UiKit.Texture("emblem.png"));
            else if (GameState.AVATAR_ART.Contains(id))
                t = Whole(UiKit.Texture("avatars/" + id + ".png"));
            else if (Looks.Newer(id))
                return AvatarTexture(Looks.Of(id).Id);
            else
            {
                // the outfits' portraits: Game.avatar_ids() is the app's GameState's (none yet: no answer kept)
                if (!Services.TryGet<GameState>(out var game))
                    return null;
                if (game.AvatarIds().Contains(id))
                {
                    var portrait = UiKit.Texture("bundle_" + id + ".png");
                    if (portrait != null)
                        t = Part(portrait, PORTRAIT_CROP);
                }
            }
            art[key] = t;
            return t;
        }

        /// <summary>banner_texture: "A name card's art: Game.BANNERS[i] is assets/ui/banners/banner_&lt;i + 1&gt;.png (null if
        /// unknown)."</summary>
        public static Sprite BannerTexture(string id)
        {
            int i = GameState.BANNERS.IndexOf(id);
            if (i < 0)
                return null;
            string key = "banner:" + id;
            if (art.TryGetValue(key, out var found))
                return found;
            var t = Whole(UiKit.Texture("banners/banner_" + (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png"));
            art[key] = t;
            return t;
        }

        /// <summary>
        /// Lets go of the portraits and name cards made so far (_art): each is a part of a picture of UiKit's and holds it, so
        /// UiKit.ForgetPictures, the step of a phone that is short of memory (PhoneHost), comes after this. One that is asked
        /// for again is made again.
        /// </summary>
        public static void ForgetPictures() => art.Clear();

        static Sprite Whole(Texture2D tex) => tex != null ? Part(tex, new Rect(0f, 0f, tex.width, tex.height)) : null;

        /// <summary>The part `region` (pixels from the texture's top-left corner, as Godot's) of `tex` as a Sprite.</summary>
        static Sprite Part(Texture2D tex, Rect region)
        {
            var r = new Rect(region.x, tex.height - region.y - region.height, region.width, region.height);
            var s = Sprite.Create(tex, r, new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
            s.name = tex.name;
            return s;
        }

        /// <summary>A sprite's part in Godot's terms: pixels of its texture from the top-left corner.</summary>
        public static Rect RegionOf(Sprite s)
        {
            var r = s.rect;
            return new Rect(r.x, s.texture.height - r.y - r.height, r.width, r.height);
        }

        /// <summary>The look a new player begins with (this game's own: Tools/ported_from/people.txt): one of our own people, a
        /// woman or a man by chance, half and half (Looks.First). Nobody is asked, and the WARDROBE changes it at once. Only in a
        /// new install's profile (no CONFIRM yet, no name given, the first look, nothing played): who has a look keeps it. The
        /// boot calls it before it asks for the look's files (BootLoads.Start), CONFIRM once more (after DELETE MY DATA the
        /// login comes back without a boot).</summary>
        public static void FirstLook(GameState game)
        {
            var p = game.Profile;
            if (!NewPlayer(p) || GV.Str(p.Get("bundle", "")) != Looks.All[0].Id)
                return;
            p["bundle"] = Looks.First(Pcg32.Global.Randi(), Pcg32.Global.Randi());
        }

        /// <summary>A new install's profile: no CONFIRM yet, no name given, nothing played.</summary>
        static bool NewPlayer(GDict p) =>
            !GV.Truthy(p.Get("guest_ok", false)) && !GV.Truthy(p.Get("name_set", false)) && !GameState.PlayedMore(p, null);

        /// <summary>The mode a new player's PLAY stands on (this game's own: Tools/ported_from/gap_doors.txt): LONE WOLF SOLO, the online
        /// 1 vs 1 against a person, while one can be looked for (`online`: OnlineOpen); else the practice, as the settings begin
        /// (GameState.DEFAULT_MODE stays what it is: also what a match without a mode counts as). Only over the first settings: who has
        /// chosen a mode, a team size or DUEL keeps them.</summary>
        public static void FirstMode(GameState game, bool online)
        {
            if (!online || game.Mode != GameState.DEFAULT_MODE || game.TeamSize != 1 || game.Duel)
                return;
            game.Mode = "lonewolf";
            game.SaveSettings();
        }

        /// <summary>Whether an online match can be looked for, as far as this phone knows: it has a network and the server did not stay
        /// silent (AskServer; not heard yet counts as there), this build may ask for a seat, and the server is not being
        /// worked on, not over its day and not closed to this version or this phone's account.</summary>
        bool OnlineOpen()
        {
            if (serverSilent || !HasNetwork() || !Services.TryGet(out ServerApi server))
                return false;
            return server.Maintenance() == "" && !server.UpdateNeeded() && !server.DayCapped && !server.NoAccount && !server.Closed
                && ServerConfig.MaySend("POST", MatchSearch.TICKET_PATH, ServerApi.BaseUrl());
        }

        static bool HasNetwork() => !Services.TryGet(out IPhoneLife phone) || phone.Net.Online;

        /// <summary>GET /v1/status, for what CONFIRM has to know (OnlineOpen). One question that was lost, or a network that comes while
        /// the name is typed, does not keep a new player on the practice: a silent server is asked again (UpdateId). The waits grow only
        /// while the phone has a network: without one the question ends on the phone itself.</summary>
        void AskServer()
        {
            askT = askGap;
            if (Services.TryGet(out ServerApi server))
                server.FetchConfig(answer =>
                {
                    serverSilent = !answer.Ok;
                    askT = askGap;
                    if (HasNetwork())
                        askGap = Math.Min(askGap * 2.0, ServerApi.HELLO_RETRY_S);
                });
        }

        /// <summary>create_profile: "What CONFIRM writes: the name (cleaned; an empty one keeps the current name), the
        /// picture and the card (unknown ids keep the current ones), name_set and guest_ok, then the signed save."</summary>
        public static void CreateProfile(GameState game, string playerName, string avatar, string banner)
        {
            var p = game.Profile;
            string n = game.CleanName(playerName);
            if (n != "")
                p["name"] = n;
            if (game.AvatarIds().Contains(avatar))
                p["avatar"] = avatar;
            if (GameState.BANNERS.Contains(banner))
                p["banner"] = banner;
            p["name_set"] = true;
            p["guest_ok"] = true;
            game.SaveProfile();
        }

        // ---------------------------------------------------------------- the step

        /// <summary>_open_profile (PLAY AS GUEST): the profile step (built the first time) in place of the guest step,
        /// fading in over 0.25 s; the phone starts making its key (Cloud.prepare_identity: the player ID) and looks for the
        /// progress it had before a reinstall. The markers on the next frame (_mark_profile). Not in Godot: the server is asked for its
        /// settings here, not in the lobby first (the same one question; again only while it gives no answer: AskServer), so that CONFIRM
        /// knows whether online play is open (OnlineOpen).</summary>
        void OpenProfile()
        {
            if (step != "guest" || modal != null)
                return;
            step = "profile";
            (CloudService?.Invoke() ?? GameCloud())?.PrepareIdentity();
            askGap = ASK_AGAIN_S;
            AskServer();
            if (profileUi == null)
                BuildProfile();
            UiLayout.SetVisible(profileUi, true);
            UiLayout.SetVisible(guestUi, false);
            profileUi.style.opacity = 0f;
            tweens.Create().Property(() => Opacity(profileUi), a => profileUi.style.opacity = a, 1f, 0.25);
            markProfile = true;
        }

        /// <summary>_mark_profile: "profile setup", then where the name field and CONFIRM are (their middles).</summary>
        void MarkProfile()
        {
            if (step != "profile")
                return;
            GameMarks.Mark("profile setup");
            MarkUiLaidOut("name_field", nameField);
            MarkUiLaidOut("confirm", confirmBtn);
        }

        /// <summary>_back_to_guest (Android back, the back button): the guest step again, fading in over 0.2 s; the
        /// choices stay for the next PLAY AS GUEST. The field's blur puts the phone's keyboard away (UI Toolkit
        /// closes the keyboard it opened for it: _hide_keyboard).</summary>
        void BackToGuest()
        {
            if (step != "profile")
                return;
            step = "guest";
            nameField.ReleaseFocus();
            UiLayout.SetVisible(profileUi, false);
            UiLayout.SetVisible(guestUi, true);
            guestUi.style.transitionDuration = new List<TimeValue> { new TimeValue(0f, TimeUnit.Second) };   // (the first fade in's)
            guestUi.style.transitionDelay = new List<TimeValue> { new TimeValue(0f, TimeUnit.Second) };
            guestUi.style.opacity = 0f;
            tweens.Create().Property(() => Opacity(guestUi), a => guestUi.style.opacity = a, 1f, 0.2);
        }

        /// <summary>CanvasItem.modulate.a as the port keeps it: the element's own opacity.</summary>
        static float Opacity(VisualElement e) => e.style.opacity.keyword == StyleKeyword.Undefined ? e.style.opacity.value : 1f;

        /// <summary>A Control's position = (x, y) with no size of its own (Godot's offsets on both axes the same): the
        /// content's size, from that corner.</summary>
        static void At(VisualElement e, float x, float y)
        {
            e.style.position = Position.Absolute;
            e.style.left = x;
            e.style.top = y;
        }

        /// <summary>_build_profile: the shade and the side ramp over the key art, then a box centred on the screen with
        /// the back button and the title, the left column (name, pictures, cards) and the right one (the preview,
        /// the player ID, the guest badge, CONFIRM), with a gap that grows on wide screens.</summary>
        void BuildProfile()
        {
            profileUi = new VisualElement { name = "ProfileStep", pickingMode = PickingMode.Ignore };
            UiKit.FullRect(profileUi);
            Add(profileUi);
            fade.BringToFront();     // move_child(_fade, -1)
            var shade = new UiColorRect { Color = UiColor.WithAlpha(UiKit.GLASS, 0.76f), pickingMode = PickingMode.Ignore };
            UiKit.FullRect(shade);
            profileUi.Add(shade);
            var side = UiKit.GradientRect(new[] { (0f, new Color(0f, 0f, 0f, 0.72f)), (0.5f, new Color(0f, 0f, 0f, 0f)), (1f, new Color(0f, 0f, 0f, 0.72f)) }, true);
            UiKit.FullRect(side);
            profileUi.Add(side);
            // The content: a box centred on the screen, the left column (name, pictures, cards) and the
            // right one (preview, player ID, CONFIRM) with a gap that grows on wide screens.
            var vs = viewport;
            float gap = Mathf.Clamp(vs.x - 80f - COL_W - CARD.x, 32f, 110f);
            float bw = COL_W + gap + CARD.x;
            boxW = bw;
            box = new VisualElement { name = "ProfileBox", pickingMode = PickingMode.Ignore };
            UiKit.Anchor(box, 0.5f, 0.5f, 0.5f, 0.5f, -bw * 0.5f, -BOX_H * 0.5f, bw * 0.5f, BOX_H * 0.5f);
            profileUi.Add(box);
            var head = new VisualElement { pickingMode = PickingMode.Ignore };
            UiKit.Anchor(head, 0f, 0f, 0f, 0f, 0f, 0f, bw, 90f);
            box.Add(head);
            head.Add(MakeBackButton());
            var title = UiKit.Label("CREATE YOUR PROFILE", 42, UiKit.TEXT, "heavy");
            At(title, 76f, 16f);
            head.Add(title);
            var sub = UiKit.Label("Pick a name, a profile picture and a name card.", 18, UiKit.TEXT_DIM, "semi");
            At(sub, 78f, 62f);
            head.Add(sub);
            fading.Add(head);
            var left = BuildLeft();
            // left.size = (COL_W, 0), which Godot grows to LEFT_W across and to its rows down: the port's column is
            // LEFT_W wide and its content's height
            At(left, 0f, 108f);
            left.style.width = LEFT_W;
            box.Add(left);
            fading.Add(left);
            float rx = COL_W + gap;
            var prev = UiKit.Section("PREVIEW", 20);
            At(prev, rx, 108f);
            box.Add(prev);
            fading.Add(prev);
            card = BuildCard();
            UiKit.Anchor(card, 0f, 0f, 0f, 0f, rx, 144f, rx + CARD.x, 144f + CARD.y);
            box.Add(card);
            var idRow = new UiBox(false) { pickingMode = PickingMode.Ignore };
            idRow.Separation = 14;
            At(idRow, rx, 360f);
            var idCap = UiKit.Label("PLAYER ID", 19, UiKit.TEXT_DIM, "bold");
            idCap.style.unityTextAlign = TextAnchor.MiddleLeft;          // vertical_alignment CENTER
            UiLayout.SetSizeFlagsVertical(idCap, UiLayout.SIZE_FILL);
            idRow.AddChild(idCap);
            idValue = UiKit.Label("", 30, UiKit.TEXT, "heavy");
            idValue.name = "PlayerId";
            idRow.AddChild(idValue);
            box.Add(idRow);
            fading.Add(idRow);
            idNote = UiKit.Label("", 17, UiKit.TEXT_DIM, "semi");
            UiKit.Anchor(idNote, 0f, 0f, 0f, 0f, rx, 400f, rx + CARD.x, 424f);
            box.Add(idNote);
            fading.Add(idNote);
            var badge = GuestBadge();
            At(badge, rx, 452f);
            box.Add(badge);
            fading.Add(badge);
            confirmBtn = UiKit.HeroButton("CONFIRM", 40, new Vector2(340f, 84f));
            confirmBtn.name = "ConfirmButton";
            float cx = rx + CARD.x - 340f, cy = BOX_H - 30f - 84f;
            UiKit.Anchor(confirmBtn, 0f, 0f, 0f, 0f, cx, cy, cx + 340f, cy + 84f);
            confirmBtn.Pressed += Confirm;
            box.Add(confirmBtn);
            fading.Add(confirmBtn);
            Refresh();
            UpdateId(0.0);
        }

        /// <summary>_guest_badge: "What a guest profile is: kept only on this phone, the name can change later."</summary>
        UiPanel GuestBadge()
        {
            var p = new UiPanel { name = "GuestBadge", pickingMode = PickingMode.Ignore };
            UiLayout.SetCustomMinimumSize(p, new Vector2(CARD.x, 0f));
            var st = UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.04f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.09f), 14f, new[] { "br" });
            st.ContentMarginTop = 10f;
            st.ContentMarginBottom = 10f;
            p.AddThemeStyleboxOverride("panel", st);
            var h = new UiBox(false);
            h.Separation = 14;
            h.AddChild(UiKit.Icon("v_guest", 42f, UiKit.TEXT));
            var v = new UiBox(true);
            v.Separation = -2;
            UiLayout.SetSizeFlagsHorizontal(v, UiLayout.SIZE_EXPAND_FILL);
            v.AddChild(UiKit.Label("GUEST PROFILE", 19, UiKit.TEXT, "bold"));
            bool restore = Services.TryGet<IRestoreLink>(out var link) && link.Enabled();
            string onPhone = restore ? "Saved on this phone." : "Saved only on this phone.";
            var l = UiKit.Label(onPhone + " You can change your name later in the lobby.", 16, UiKit.TEXT_DIM, "semi");
            l.style.whiteSpace = WhiteSpace.Normal;     // autowrap_mode WORD_SMART
            v.AddChild(l);
            h.AddChild(v);
            p.AddChild(h);
            return p;
        }

        /// <summary>_back_button: a 56 px chamfered square with a chevron; a tap plays "ui_back" and goes back to the
        /// guest step.</summary>
        UiButton MakeBackButton()
        {
            var b = new UiButton { name = "BackButton" };
            UiKit.Anchor(b, 0f, 0f, 0f, 0f, 0f, 20f, 56f, 76f);
            b.CustomMinimumSize = new Vector2(56f, 56f);
            b.focusable = false;
            var br = new[] { "br" };
            b.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 6, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 6f, br));
            b.AddThemeStyleboxOverride("hover", UiKit.Chamfer(UiColor.WithAlpha(UiKit.LINE, 0.13f), 6, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 6f, br));
            b.AddThemeStyleboxOverride("pressed", UiKit.Chamfer(UiColor.WithAlpha(UiKit.ACCENT, 0.35f), 6, 1, UiKit.ACCENT, 6f, br));
            b.AddThemeStyleboxOverride("focus", new StyleBoxEmpty());
            b.Draw += mgc =>
            {
                DrawBackChevron(backCanvas, b.Size);
                backCanvas.Paint(mgc);
            };
            b.Pressed += () =>
            {
                UiKit.Play("ui_back", -4.0);
                BackToGuest();
            };
            return b;
        }

        static readonly Vector2[] chevron = new Vector2[3];   // (the canvas copies the points: reused)

        /// <summary>The back button's draw: a chevron pointing left in the middle of a button of `size`, 3.5 px,
        /// anti-aliased, in the text colour.</summary>
        public static void DrawBackChevron(PolyCanvas ci, Vector2 size)
        {
            var c = size * 0.5f;
            float r = size.y * 0.17f;
            chevron[0] = c + new Vector2(r * 0.5f, -r * 1.25f);
            chevron[1] = c + new Vector2(-r * 0.75f, 0f);
            chevron[2] = c + new Vector2(r * 0.5f, r * 1.25f);
            ci.DrawPolyline(chevron, UiKit.TEXT, 3.5f, true);
        }

        /// <summary>_build_left: "The left column: PLAYER NAME (field, RANDOM, the rules), then PROFILE PICTURE and NAME
        /// CARD as two tabs over their grids (the preview on the right shows both choices)."</summary>
        UiBox BuildLeft()
        {
            var game = Game();
            var v = new UiBox(true) { pickingMode = PickingMode.Ignore };
            v.Separation = 10;
            v.AddChild(UiKit.Section("PLAYER NAME", 20));
            var line = new UiBox(false);
            line.Separation = 10;
            nameField = new UiLineEdit { name = "NameField" };
            var p = game.Profile;
            nameField.Text = GV.Truthy(p.Get("name_set", false)) ? GV.Str(p.Get("name")) : game.RandomName();
            nameField.PlaceholderText = "YOUR NAME";
            nameField.MaxLength = GameState.NAME_MAX;
            UiLayout.SetSizeFlagsHorizontal(nameField, UiLayout.SIZE_EXPAND_FILL);
            UiLayout.SetCustomMinimumSize(nameField, new Vector2(0f, 56f));
            nameField.SelectAllOnFocus = true;
            nameField.AddThemeFontOverride("bold");
            nameField.AddThemeFontSizeOverride(26);
            var br = new[] { "br" };
            nameField.AddThemeStyleboxOverride("normal", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 14f, br));
            nameField.AddThemeStyleboxOverride("focus", UiKit.Chamfer(new Color(0f, 0f, 0f, 0.72f), 8, 2, UiKit.TEXT, 14f, br));
            nameField.AddThemeColorOverride("font_color", UiKit.TEXT);
            nameField.AddThemeColorOverride("font_placeholder_color", UiKit.TEXT_DIM);
            nameField.AddThemeColorOverride("caret_color", UiKit.TEXT);
            nameField.TextChanged += _ => Refresh();
            nameField.TextSubmitted += _ => nameField.ReleaseFocus();   // (the blur puts the keyboard away)
            line.AddChild(nameField);
            var diceBtn = UiKit.Button("RANDOM", 20, "light", new Vector2(164f, 56f));
            diceBtn.name = "NameRandom";
            diceBtn.Icon = DiceTexture();
            diceBtn.AddThemeConstantOverride("h_separation", 10);
            diceBtn.Pressed += () =>
            {
                nameField.Text = Game().RandomName();
                nameField.CaretColumn = GStr.Length(nameField.Text);
                Refresh();
            };
            line.AddChild(diceBtn);
            v.AddChild(line);
            nameHint = UiKit.Label(NAME_HINT, 16, UiKit.TEXT_DIM, "semi");
            nameHint.name = "NameHint";
            v.AddChild(nameHint);
            v.AddChild(UiKit.Spacer(4f));
            // the pictures and the cards under two tabs: both grids together are taller than the screen
            var pics = new UiGrid { name = "Avatars" };
            pics.Columns = 6;
            pics.HSeparation = 12;
            pics.VSeparation = 12;
            foreach (var id in game.AvatarIds())
            {
                string chosen = id;
                pics.AddChild(Tile("Avatar_" + id, TILE, AvatarTexture(id), () => avatar == chosen, () => avatar = chosen));
            }
            var cards = new UiGrid { name = "Banners" };
            cards.Columns = 3;
            UiLayout.SetVisible(cards, false);
            cards.HSeparation = 9;
            cards.VSeparation = 9;
            foreach (var id in GameState.BANNERS)
            {
                string chosen = id;
                cards.AddChild(Tile("Banner_" + id, BANNER_TILE, BannerTexture(id), () => banner == chosen, () => banner = chosen));
            }
            var tabs = UiKit.Segmented(new[] { "PROFILE PICTURE", "NAME CARD" }, 0, i =>
            {
                UiLayout.SetVisible(pics, i == 0);
                UiLayout.SetVisible(cards, i == 1);
            }, 19);
            tabs.name = "PickTabs";
            tabs[0].name = "TabPictures";
            tabs[1].name = "TabCards";
            foreach (var tab in tabs.Children())
                UiLayout.SetSizeFlagsHorizontal(tab, UiLayout.SIZE_EXPAND_FILL);
            v.AddChild(tabs);
            v.AddChild(pics);
            v.AddChild(cards);
            return v;
        }

        /// <summary>_tile: "A picture choice: the art in a dark frame; the chosen one gets the yellow outline and
        /// tick." A tap plays "ui_select", chooses it and brings the card and the tiles in line. Its art is drawn with
        /// its texture's mipmaps (texture_filter LINEAR_WITH_MIPMAPS: UiImport gives the UI art mipmaps).</summary>
        UiButton Tile(string nodeName, Vector2 tileSize, Sprite tex, Func<bool> chosen, Action choose)
        {
            var b = new UiButton { name = nodeName };
            b.CustomMinimumSize = tileSize;
            b.focusable = false;
            foreach (var st in new[] { "normal", "hover", "pressed", "hover_pressed", "focus" })
                b.AddThemeStyleboxOverride(st, new StyleBoxEmpty());
            b.Draw += mgc =>
            {
                DrawTile(tileCanvas, b.Size, tex, chosen(), b.IsPressed());
                tileCanvas.Paint(mgc);
            };
            b.Pressed += () =>
            {
                UiKit.Play("ui_select", -6.0);
                choose();
                Refresh();
            };
            tiles.Add(b);
            return b;
        }

        /// <summary>The tile's draw for a tile of `s`: the dark ground, the art (dimmed unless chosen), a light veil
        /// while held, the outline (yellow and 3 px when chosen) and the tick corner when chosen.</summary>
        public static void DrawTile(PolyCanvas ci, Vector2 s, Sprite tex, bool on, bool pressed)
        {
            ci.DrawRect(new Rect(Vector2.zero, s), UiColor.WithAlpha(UiKit.INK, 0.92f));
            if (tex != null)
                DrawCover(ci, tex, new Rect(new Vector2(3f, 3f), s - new Vector2(6f, 6f)), on ? new Color(1f, 1f, 1f) : new Color(0.82f, 0.82f, 0.82f));
            if (pressed)
                ci.DrawRect(new Rect(Vector2.zero, s), UiColor.WithAlpha(UiKit.LINE, 0.13f));
            ci.DrawRect(new Rect(new Vector2(1.5f, 1.5f), s - new Vector2(3f, 3f)), on ? UiKit.ACCENT : UiColor.WithAlpha(UiKit.LINE, 0.18f), false, on ? 3f : 1f);
            if (on)
                UiKit.DrawTickCorner(ci, s, 26f);
        }

        /// <summary>_draw_cover: "Draws `tex` filling `r` like CSS "cover" (centred crop, never stretched)": the part of
        /// the art (Godot's source rect, in the art's own pixels from its top-left corner) stretched over `r`.</summary>
        public static void DrawCover(PolyCanvas ci, Sprite tex, Rect r, Color col)
        {
            var ts = tex.rect.size;
            float want = r.width / Mathf.Max(r.height, 1f);
            Rect src = ts.x / ts.y > want
                ? new Rect((ts.x - ts.y * want) * 0.5f, 0f, ts.y * want, ts.y)
                : new Rect(0f, (ts.y - ts.x / want) * 0.5f, ts.x, ts.x / want);
            ci.DrawTextureRectRegion(tex.texture, r, UvOf(tex, src), col);
        }

        /// <summary>Where `src` (pixels of the sprite's part from its top-left corner, Godot's) is in the sprite's
        /// texture, as UiMesh.PaintTexture takes a part: 0..1, v up.</summary>
        public static Rect UvOf(Sprite s, Rect src)
        {
            var tex = s.texture;
            var part = s.rect;     // pixels from the texture's bottom-left corner
            float x0 = part.x + src.x;
            float y0 = part.yMax - src.y - src.height;
            return new Rect(x0 / tex.width, y0 / tex.height, src.width / tex.width, src.height / tex.height);
        }

        /// <summary>_build_card: "The name card preview: the banner, the picture in a yellow frame, the name, the level
        /// and the player ID." It grows from its middle (pivot_offset) and cuts what leaves it (clip_contents).</summary>
        VisualElement BuildCard()
        {
            var c = new VisualElement { name = "NameCard", pickingMode = PickingMode.Ignore };
            c.style.transformOrigin = new TransformOrigin(CARD.x * 0.5f, CARD.y * 0.5f, 0f);   // pivot_offset = CARD * 0.5
            c.style.overflow = Overflow.Hidden;                                                  // clip_contents
            cardArt = new UiTextureRect { pickingMode = PickingMode.Ignore };
            cardArt.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT_COVERED;
            UiKit.Anchor(cardArt, 0f, 0f, 0f, 0f, 0f, 0f, CARD.x, CARD.y);
            c.Add(cardArt);
            var shade = UiKit.GradientRect(new[] { (0f, new Color(0f, 0f, 0f, 0.35f)), (0.45f, new Color(0f, 0f, 0f, 0.35f)), (0.8f, new Color(0f, 0f, 0f, 0f)) }, true);
            UiKit.Anchor(shade, 0f, 0f, 0f, 0f, 0f, 0f, CARD.x, CARD.y);
            c.Add(shade);
            var frame = new UiPanelBox { pickingMode = PickingMode.Ignore };
            UiKit.Anchor(frame, 0f, 0f, 0f, 0f, 26f, 30f, 166f, 170f);
            frame.Panel = UiKit.Box(UiKit.INK, 0, 3, UiColor.WithAlpha(UiKit.LINE, 0.34f), 0f);
            c.Add(frame);
            cardAvatar = new UiTextureRect { pickingMode = PickingMode.Ignore };
            cardAvatar.StretchMode = UiTextureRect.STRETCH_KEEP_ASPECT_CENTERED;
            UiKit.Anchor(cardAvatar, 0f, 0f, 0f, 0f, 3f, 3f, 137f, 137f);
            frame.Add(cardAvatar);
            cardName = UiKit.Ellipsis(UiKit.Shadowed(UiKit.Label("", 44, UiKit.TEXT, "heavy"), new Vector2(0f, 3f), new Color(0f, 0f, 0f, 0.6f)));
            UiKit.Anchor(cardName, 0f, 0f, 0f, 0f, 190f, 36f, 580f, 88f);
            c.Add(cardName);
            var lv = new UiPanel { pickingMode = PickingMode.Ignore };
            At(lv, 192f, 98f);
            lv.AddThemeStyleboxOverride("panel", UiKit.Chamfer(UiKit.TEXT, 6, 0, new Color(1f, 1f, 1f, 0f), 10f, new[] { "br" }));
            cardLv = UiKit.Label("LV " + UiKit.IntText(Services.TryGet<GameState>(out var g) ? g.Level() : 1), 20, UiKit.INK, "heavy");
            lv.AddChild(cardLv);
            c.Add(lv);
            cardId = UiKit.Shadowed(UiKit.Label("", 18, UiKit.TEXT_DIM, "bold"), new Vector2(0f, 2f), new Color(0f, 0f, 0f, 0.6f));
            UiKit.Anchor(cardId, 0f, 0f, 0f, 0f, 192f, 138f, 582f, 164f);
            c.Add(cardId);
            var edge = new UiColorRect { Color = UiColor.WithAlpha(UiKit.LINE, 0.34f), pickingMode = PickingMode.Ignore };
            UiKit.Anchor(edge, 0f, 0f, 0f, 0f, 0f, CARD.y - 4f, CARD.x, CARD.y);
            c.Add(edge);
            var border = new UiPanelBox { pickingMode = PickingMode.Ignore };
            UiKit.Anchor(border, 0f, 0f, 0f, 0f, 0f, 0f, CARD.x, CARD.y);
            var bs = UiKit.Box(new Color(1f, 1f, 1f, 0f), 0, 1, UiColor.WithAlpha(UiKit.LINE, 0.18f), 0f);   // (Color.TRANSPARENT is white's)
            bs.DrawCenter = false;
            border.Panel = bs;
            c.Add(border);
            return c;
        }

        /// <summary>_refresh: "Brings the preview and the choices in line with the field and the picks."</summary>
        void Refresh()
        {
            if (card == null)
                return;
            string n = Game().CleanName(nameField.Text);
            cardName.text = n != "" ? n : "YOUR NAME";
            cardName.style.opacity = n != "" ? 1f : 0.45f;
            cardAvatar.Art = AvatarTexture(avatar);
            cardArt.Art = BannerTexture(banner);
            if (n != "" && nameHint.text != NAME_HINT)
            {
                nameHint.text = NAME_HINT;
                nameHint.style.color = UiKit.TEXT_DIM;
            }
            foreach (var b in tiles)
                b.MarkDirtyRepaint();
        }

        /// <summary>_update_id: "The player ID: "creating..." until the key exists (it is made off the main thread),
        /// then the short code friends add this player by (Cloud.friend_code)." Progress that came back while the
        /// step is open goes to WELCOME BACK. Sets only what changed (nothing is allocated a frame).</summary>
        void UpdateId(double delta)
        {
            if (idValue == null)
                return;
            if (step == "profile" && RestoreNotice != null && RestoreNotice())
            {
                WelcomeBack();
                return;
            }
            if (step == "profile" && serverSilent && (askT -= delta) <= 0.0)
                AskServer();
            idT += delta;
            var cloud = GameCloud();
            string id = cloud != null ? cloud.MyId ?? "" : "";
            if (id != "")
            {
                if (id != shownId)
                {
                    shownId = id;
                    shownCode = Cloud.FriendCode(id);
                }
                if (idValue.text != shownCode)
                {
                    idValue.text = shownCode;
                    idValue.style.color = UiKit.TEXT;
                    idNote.text = ID_MADE_NOTE;
                    cardId.text = "ID  " + shownCode;
                }
                return;
            }
            string dots = CREATING[(int)(idT * 3.0) % 3];
            if (idValue.text != dots)
                idValue.text = dots;
            idValue.style.color = UiKit.TEXT_DIM;
            if (idNote.text != ID_CREATING_NOTE)
                idNote.text = ID_CREATING_NOTE;
            if (cardId.text != ID_NONE)
                cardId.text = ID_NONE;
        }

        /// <summary>_confirm (CONFIRM): no name yet says so in the rules' line, in red, and shakes the field; else the
        /// profile is made (create_profile) and WELCOME shows. Not in Godot: a new player's look (FirstLook) and mode (FirstMode).</summary>
        void Confirm()
        {
            if (step != "profile")
                return;
            var game = Game();
            string n = game.CleanName(nameField.Text);
            if (n == "")
            {
                nameHint.text = NAME_EMPTY;
                nameHint.style.color = UiKit.BAD;
                float x = FieldX();
                var tw = tweens.Create();
                foreach (float dx in SHAKE)
                    tw.Property(FieldX, SetFieldX, x + dx, SHAKE_STEP_S);
                return;
            }
            nameField.ReleaseFocus();     // (the blur puts the keyboard away)
            bool newPlayer = NewPlayer(game.Profile);      // (CreateProfile ends that)
            FirstLook(game);
            CreateProfile(game, n, avatar, banner);
            if (newPlayer)
                FirstMode(game, OnlineOpen());
            GameMarks.Mark("profile created");
            Welcome();
        }

        /// <summary>The name field's position.x past where its row puts it (the shake: a translate, so the row is not
        /// laid out again).</summary>
        float FieldX() => nameField.style.translate.keyword == StyleKeyword.Undefined ? nameField.style.translate.value.x.value : 0f;

        void SetFieldX(float x) => nameField.style.translate = new Translate(x, 0f);

        /// <summary>_welcome_back: "This phone's progress came back from its restore copy while the profile step was
        /// open (DeviceRestore): the card shows it, and WELCOME BACK says so (the lobby does not say it again)." The copy brings no
        /// settings, so the mode is a new player's (FirstMode).</summary>
        void WelcomeBack()
        {
            ClearRestoreNotice?.Invoke();
            nameField.ReleaseFocus();
            var game = Game();
            var p = game.Profile;
            nameField.Text = GV.Str(p.Get("name"));
            avatar = GV.Str(p.Get("avatar"));
            banner = GV.Str(p.Get("banner"));
            cardLv.text = "LV " + UiKit.IntText(game.Level());
            Refresh();
            FirstMode(game, OnlineOpen());
            GameMarks.Mark("profile restored");
            Welcome("WELCOME BACK", BACK_LINE, BACK_AFTER_S);
        }

        /// <summary>_welcome: "WELCOME (title): the choices fade, the name card moves to the middle and grows, the title
        /// pops in above it, `line` below; then a cut to the lobby." (Game.goto_lobby 1.7 s later, no fade.)</summary>
        void Welcome(string title = "WELCOME", string line = "YOUR PROFILE IS READY", double lobbyAfter = LOBBY_AFTER_S)
        {
            step = "welcome";
            nameField.Editable = false;
            foreach (var c in fading)
            {
                var e = c;
                tweens.Create().Property(() => Opacity(e), a => e.style.opacity = a, 0f, 0.2);
            }
            var to = new Vector2((boxW - CARD.x) * 0.5f, (BOX_H - CARD.y) * 0.5f + 30f);
            var tw = tweens.Create().SetParallel();
            tw.Property(() => CardPosition().x, x => MoveCard(x, CardPosition().y), to.x, 0.45, 0.0, UiTween.Ease.BackOut);
            tw.Property(() => CardPosition().y, y => MoveCard(CardPosition().x, y), to.y, 0.45, 0.0, UiTween.Ease.BackOut);
            tw.Property(() => ScaleOf(card), s => card.style.scale = new Scale(new Vector2(s, s)), 1.1f, 0.45, 0.0, UiTween.Ease.BackOut);
            var hi = UiKit.Shadowed(UiKit.Outlined(UiKit.Label(title, 88, UiKit.TEXT, "italic"), 8, new Color(0f, 0f, 0f, 0.55f)),
                new Vector2(0f, 6f), new Color(0f, 0f, 0f, 0.5f));
            hi.name = "Welcome";
            hi.style.unityTextAlign = TextAnchor.UpperCenter;      // horizontal_alignment CENTER
            UiKit.Anchor(hi, 0f, 0f, 0f, 0f, 0f, to.y - 150f, boxW, to.y - 40f);
            UiKit.CenterItalic(hi, 88);
            hi.style.transformOrigin = new TransformOrigin(boxW * 0.5f, 55f, 0f);   // pivot_offset = size * 0.5
            hi.style.opacity = 0f;
            hi.style.scale = new Scale(new Vector2(1.4f, 1.4f));
            box.Add(hi);
            var readyL = UiKit.Label(line, 24, UiKit.TEXT, "bold");
            readyL.style.unityTextAlign = TextAnchor.UpperCenter;
            UiKit.Anchor(readyL, 0f, 0f, 0f, 0f, 0f, to.y + CARD.y + 34f, boxW, to.y + CARD.y + 64f);
            readyL.style.opacity = 0f;
            box.Add(readyL);
            var pop = tweens.Create().SetParallel();
            pop.Property(() => Opacity(hi), a => hi.style.opacity = a, 1f, 0.2, 0.25);
            pop.Property(() => ScaleOf(hi), s => hi.style.scale = new Scale(new Vector2(s, s)), 1f, 0.3, 0.25, UiTween.Ease.BackOut);
            pop.Property(() => Opacity(readyL), a => readyL.style.opacity = a, 1f, 0.25, 0.45);
            tweens.Create().Interval(lobbyAfter).Callback(GotoLobby);   // a cut to the lobby (no fade)
        }

        static void GotoLobby()
        {
            if (Services.TryGet<ISceneFlow>(out var flow))
                flow.GotoLobby();
        }

        /// <summary>The name card's position in the box (Godot's _card.position: its offsets' corner).</summary>
        public Vector2 CardPosition() => new Vector2(card.style.marginLeft.value.value, card.style.marginTop.value.value);

        void MoveCard(float x, float y) => UiKit.Anchor(card, 0f, 0f, 0f, 0f, x, y, x + CARD.x, y + CARD.y);

        static float ScaleOf(VisualElement e) => e.style.scale.keyword == StyleKeyword.Undefined ? e.style.scale.value.value.x : 1f;

        /// <summary>_dice_texture: "A small die for RANDOM (dark, three light pips), made once": 30 x 30 RGBA8 pixels,
        /// a rounded square with 6 px corners, anti-aliased over a pixel, and its pips, each channel cut to a byte as
        /// Godot's Image.set_pixel does; drawn filtered, unmipped (an ImageTexture), readable.</summary>
        public static Texture2D DiceTexture()
        {
            if (dice != null)
                return dice;
            var rows = DicePixels();
            const int n = 30;
            var flipped = new Color32[rows.Length];
            for (int y = 0; y < n; y++)
                Array.Copy(rows, y * n, flipped, (n - 1 - y) * n, n);
            dice = new Texture2D(n, n, TextureFormat.RGBA32, false)
            {
                name = "dice",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            dice.SetPixels32(flipped);
            dice.Apply(false, false);
            return dice;
        }

        /// <summary>The die's pixels as Godot makes them, row by row from the top (Image's order). GDScript's numbers
        /// are doubles, a Vector2's and a Color's are floats: so is this.</summary>
        public static Color32[] DicePixels()
        {
            const int n = 30;
            var px = new Color32[n * n];   // Image.fill(Color(0, 0, 0, 0))
            var pips = new[] { new Vector2(8.5f, 8.5f), new Vector2(15f, 15f), new Vector2(21.5f, 21.5f) };
            Color ink = UiKit.TEXT, light = UiKit.INK;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float pxf = x + 0.5f, pyf = y + 0.5f;
                    // a rounded square with 6 px corners, anti-aliased over a pixel
                    float qx = (float)Math.Max(Math.Abs(pxf - 15.0) - 8.0, 0.0);
                    float qy = (float)Math.Max(Math.Abs(pyf - 15.0) - 8.0, 0.0);
                    float qlen = (float)Math.Sqrt(qx * qx + qy * qy);
                    double a = Clamp01(0.5 - (qlen - 6.0));
                    if (a <= 0.0)
                        continue;
                    var col = new Color(ink.r, ink.g, ink.b, (float)a);
                    foreach (var c in pips)
                    {
                        float dx = pxf - c.x, dy = pyf - c.y;
                        float d = (float)Math.Sqrt(dx * dx + dy * dy);
                        double pa = Clamp01(0.5 - (d - 2.9));
                        if (pa > 0.0)
                        {
                            float w = (float)pa;
                            col = new Color(ink.r + (light.r - ink.r) * w, ink.g + (light.g - ink.g) * w, ink.b + (light.b - ink.b) * w, (float)a);
                        }
                    }
                    px[y * n + x] = new Color32(Byte(col.r), Byte(col.g), Byte(col.b), Byte(col.a));
                }
            }
            return px;
        }

        /// <summary>Image.set_pixel's RGBA8: uint8_t(CLAMP(c * 255.0, 0, 255)) (cut, not rounded).</summary>
        static byte Byte(float c) => (byte)Math.Min(255.0, Math.Max(0.0, c * 255.0));
    }
}
