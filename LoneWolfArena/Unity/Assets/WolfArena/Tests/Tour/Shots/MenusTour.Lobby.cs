// The tours lane (STEP 2): the MENUS tour's boot screen and lobby (tests/shots_menus.gd main 8dca1cd, run()'s first
// part): the boot screen and LoadingCache, the first start's name prompt, the lobby's layout, the drag that turns the
// hero, the name editor, PROFILE, the players online and FRIENDS (sp-fixnow R6-2: the social screens' PROFILE and
// ONLINE window, no longer skipped as TODO(social); ADD opens FRIENDS on PLAYERS, as SocialIntegration sets it), the
// wardrobe (sp-fixnow R6-2: no longer skipped as TODO(wardrobe), App/WardrobeHooks.cs opens it), and the quit dialog.
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public sealed partial class MenusTour
    {
        /// <summary>The boot screen (Loading.hold_for_test keeps it up): its progress, its end, LoadingCache; then the
        /// lobby again.</summary>
        IEnumerator TourBoot()
        {
            Loading.HoldForTest = true;
            Time.timeScale = 1f;
            yield return SceneManager.LoadSceneAsync(SceneNames.Loading, LoadSceneMode.Single);
            double t = 0.0;
            while (t < 20.0)
            {
                yield return Wait(0.1);
                t += 0.1;
                Loading l = BootScreen();
                if (l != null && l.Progress > 0.45)
                    break;
            }
            yield return Shot("m01_loading");
            Loading ld = BootScreen();
            Check(ld != null && ld.Progress > 0.0, "boot screen shows progress");
            t = 0.0;
            while (ld != null && !ld.Done && t < 20.0)
            {
                yield return Wait(0.2);
                t += 0.2;
            }
            Check(ld != null && ld.Done, "boot loading finishes");
            GameObject holder = GameObject.Find(LoadingCache.NAME);
            LoadingCache cache = holder != null ? holder.GetComponent<LoadingCache>() : null;
            Check(cache != null, "boot preloads kept by LoadingCache");
            // The timeout path hands requests still in flight to the cache, which must collect them.
            if (cache != null)
            {
                ResourceRequest request = Resources.LoadAsync(UiKit.ResourcePathOf(MenusRules.CACHE_ART));
                if (request != null)
                {
                    int keptBefore = cache.Kept.Count;
                    cache.Collect(new List<IBootRequest> { new StillLoading(request) });
                    t = 0.0;
                    while (cache.Pending > 0 && t < 10.0)
                    {
                        yield return Wait(0.1);
                        t += 0.1;
                    }
                    UnityEngine.Object asset = request.isDone ? request.asset : null;
                    Check(cache.Pending == 0 && asset != null && cache.Kept.LastIndexOf(asset) >= keptBefore,
                        "LoadingCache collects a load that was still running at the timeout");
                }
            }
            // (Godot turns hold_for_test off first, then goes to the lobby. Here the boot screen, held no more, goes on
            // to the login by itself in its next frame: that scene change would race the lobby's. So it is turned off
            // once the lobby is on the screen.)
            yield return at.GotoLobby();
            yield return WaitScene(SceneNames.Lobby, 30.0);
            Loading.HoldForTest = false;
            yield return Settle(1.0);
        }

        static Loading BootScreen()
        {
            LoadingEntry entry = AutoTour.Find<LoadingEntry>();
            return entry != null ? entry.View : null;
        }

        /// <summary>A load still running (ResourceLoader.load_threaded_request) as the boot hands it to the cache.</summary>
        sealed class StillLoading : IBootRequest
        {
            readonly ResourceRequest request;

            public StillLoading(ResourceRequest request) => this.request = request;

            public bool IsDone => request.isDone;
            public float Progress => request.progress;
            public UnityEngine.Object Asset => request.isDone ? request.asset : null;
        }

        /// <summary>First start (no name chosen yet): the name prompt sits at the top, clear of the keyboard; RANDOM rolls
        /// a name and OK keeps it (the prompt does not come back).</summary>
        IEnumerator TourFirstStart()
        {
            if (GV.Truthy(game.Profile.Get("name_set", false)))
                yield break;
            UiLineEdit firstEdit = lobby.Q<UiLineEdit>("NameEdit");
            Check(firstEdit != null, "the first start asks for a name");
            if (firstEdit == null)
                yield break;
            Check(firstEdit.worldBound.yMax < Canvas().y * MenusRules.NAME_TOP,
                "the name field sits in the top part of the screen, above the on-screen keyboard");
            string before = firstEdit.Text;
            yield return Tap(lobby.Q("NameRandom"));
            yield return Settle(0.3);
            string rolled = firstEdit.Text ?? "";
            Check(rolled != before && game.CleanName(rolled) == rolled && rolled.Length <= MenusRules.NAME_MAX,
                GStr.Format("RANDOM rolls a valid name (%s)", rolled));
            yield return Shot("m02a_name_prompt");
            yield return Tap(lobby.Q("NameOk"));
            yield return Settle(0.4);
            Check(GV.Truthy(game.Profile.Get("name_set", false)) && lobby.Dialogs.Modal == null,
                "OK keeps the name and closes the prompt");
        }

        /// <summary>The lobby's layout (the reference's): the bottom bar's captions bright, FRIENDS and the gear top
        /// right, no left menu, stats chips, name plate or version; the START position report.</summary>
        IEnumerator TourLobbyLayout()
        {
            Check(GameMarks.Marked("ui start"), "lobby reports the START position");
            Check(lobby.Q("Coins") == null && lobby.Q("FeatureCard") == null && FindLabel(lobby, "OFFLINE") == null,
                "no coin strip, OFFLINE chip or featured card in the lobby");
            VisualElement pill = lobby.Q("CoinPill");
            VisualElement pcard = lobby.Q("PlayerCard");
            Check(pill != null && pcard != null && pill.worldBound.x >= pcard.worldBound.xMax && pill.layout.height >= UiKit.TOUCH_MIN,
                "the coin pill sits right of the player card, a full touch target");
            VisualElement bar = lobby.Q("BottomBar");
            Button ward = lobby.Q<Button>("BundlesButton");
            Button profBtn = lobby.Q<Button>("ProfileButton");
            // (on purpose: no ONLINE 1 VS 1 there; LONE WOLF's team types are on the mode card and the players online
            // are FRIENDS' PLAYERS tab)
            Check(bar != null && ward != null && profBtn != null && ward.text == "WARDROBE" && profBtn.text == "PROFILE"
                && bar.Contains(ward) && bar.Contains(profBtn) && lobby.Q("OnlineButton") == null
                && bar.Query<Button>().ToList().Count == 2, "the bottom bar: WARDROBE and PROFILE, no ONLINE 1 VS 1");
            VisualElement strip = lobby.Q("ChatStrip");
            VisualElement addBtn = lobby.Q("AddFriendButton");
            Vector2 vs0 = Canvas();
            Check(strip != null && bar != null && strip.worldBound.yMax <= bar.worldBound.yMin && addBtn != null
                && addBtn.worldBound.x > vs0.x * 0.9f, "the chat strip sits on the bottom bar, ADD on the right edge");
            Check(bar != null && bar.worldBound.x < vs0.x * 0.05f && bar.worldBound.yMax > vs0.y * 0.9f
                && bar.worldBound.xMax < vs0.x * 0.5f, "the bar sits bottom-left");
            VisualElement pals = lobby.Q("FriendsButton");
            VisualElement gear = lobby.Q("SettingsButton");
            Check(pals != null && gear != null && pals.worldBound.x > vs0.x * 0.8f && pals.worldBound.xMax <= gear.worldBound.x
                && gear.worldBound.yMax < vs0.y * 0.12f, "FRIENDS left of the gear, top-right");
            Check(lobby.Q("Menu") == null && lobby.Q("HowToPlayButton") == null && lobby.Q("CustomHudButton") == null
                && lobby.Q("HelpButton") == null && lobby.Q("Stats") == null && lobby.Q("OutfitName") == null
                && FindLabel(lobby, "v" + Application.version) == null
                && FindLabel(lobby, GV.Str(game.Profile.Get("name", ""))) == lobby.Q("PlayerName"),
                "no left menu, stats chips, outfit or version text, no name plate: the name only in the player card");
            if (NoRenderer)
                at.LogLine(MenusRules.NoRenderer("the bar's captions are drawn bright (WARDROBE max lum)"));
            else
            {
                yield return CaptionLum(ward);
                Check(lum >= MenusRules.CAPTION_LUM, GStr.Format("the bar's captions are drawn bright (WARDROBE max lum %.0f)", lum));
            }
            TouchTarget(ward, "BundlesButton");
            TouchTarget(profBtn, "ProfileButton");
            TouchTarget(pals, "FriendsButton");
            TouchTarget(gear, "SettingsButton");
            TouchTarget(strip, "ChatStrip");
            TouchTarget(addBtn, "AddFriendButton");
        }

        void TouchTarget(VisualElement c, string nodeName)
        {
            Check(c != null && c.layout.height >= UiKit.TOUCH_MIN && c.layout.width >= UiKit.TOUCH_MIN,
                GStr.Format("%s is a full touch target", c != null ? c.name : nodeName));
        }

        /// <summary>
        /// A drag on the character turns it: finger 1 from (0.42, 0.5) of the screen, 6 moves of 30 px to the right. The
        /// lobby turns its hero from the app's touches (LobbyEntry's HeroDrag reads Unity's Input, lobby.gd _input), which
        /// scripted fingers do not reach: the same finger is handed to the entry's own drag and turn (HeroFingers).
        /// </summary>
        IEnumerator TourDrag()
        {
            float yaw0 = LobbyStage.HeroYaw;
            Vector2 vs = Canvas();
            Vector2 p0 = at.Win(new Vector2(vs.x * (float)MenusRules.DRAG_X, vs.y * (float)MenusRules.DRAG_Y));
            Vector2 step = at.Win(new Vector2((float)MenusRules.DRAG_STEP_PX, 0f));
            HeroFingers hero = HeroFingers.Reach(AutoTour.Find<LobbyEntry>(), out string why);
            if (hero == null)
                Note("the hero's drag handlers are not reached (" + why + "): the drag turns nothing");
            at.Touch(1, p0, true);
            hero?.Down(p0);
            for (int k = 0; k < MenusRules.DRAG_STEPS; k++)
            {
                yield return Wait(0.05);
                Vector2 to = p0 + step * (k + 1);
                at.Drag(1, to, step);
                hero?.Move(to);
            }
            at.Touch(1, p0 + step * MenusRules.DRAG_STEPS, false);
            hero?.Up();
            yield return Wait(0.1);
            double turned = LobbyStage.HeroYaw - yaw0;
            Check(Math.Abs(turned) > MenusRules.DRAG_TURN, GStr.Format("dragging on the character turns it (%.2f rad)", turned));
        }

        /// <summary>
        /// LobbyEntry's drag for a touch (lobby.gd _input: InputEventScreenTouch / ScreenDrag), reached by their names
        /// (ByName): its HeroDrag `drag` (Down where a finger goes down: the drag zone, nothing open over the lobby; Move
        /// as it moves: how far across; Up as it lifts), which its Update feeds from Unity's Input, and its Turn(dx),
        /// which turns the hero by that much (LobbyRules.TurnYaw), as its Update does. Positions are the window pixels
        /// the tour's fingers use, turned to Unity's screen pixels (y up).
        /// </summary>
        sealed class HeroFingers
        {
            const int FINGER = 1;

            readonly LobbyEntry entry;
            readonly HeroDrag drag;
            readonly Action<LobbyEntry, float> turn;

            HeroFingers(LobbyEntry entry)
            {
                this.entry = entry;
                drag = (HeroDrag)ByName.Field(typeof(LobbyEntry), "drag", typeof(HeroDrag)).GetValue(entry);
                turn = ByName.Method<Action<LobbyEntry, float>>(typeof(LobbyEntry), "Turn", typeof(float));
            }

            /// <summary>The drag of the lobby's entry, or null (`why` says why) when there is no lobby or its members are
            /// gone.</summary>
            public static HeroFingers Reach(LobbyEntry entry, out string why)
            {
                why = "";
                if (entry == null || entry.View == null)
                {
                    why = "no lobby";
                    return null;
                }
                try
                {
                    return new HeroFingers(entry);
                }
                catch (InvalidOperationException e)
                {
                    why = e.Message;
                    return null;
                }
            }

            static Vector2 ScreenSize => new Vector2(Screen.width, Screen.height);

            static Vector2 ToScreen(Vector2 window) => new Vector2(window.x, Screen.height - window.y);

            bool holds;     // the drag took the finger
            Vector2 at;     // where it is, in screen pixels

            public void Down(Vector2 window)
            {
                at = ToScreen(window);
                holds = drag.Down(entry.View, FINGER, at, ScreenSize);
            }

            /// <summary>The finger moves. Between two moves the lobby's own Update has read the screen's touches, where a scripted
            /// finger is not, and has let go of it (HeroDrag.Touches: a finger that is gone without a lift): so it is put down
            /// again where it was, in the same frame as the move.</summary>
            public void Move(Vector2 window)
            {
                if (holds && drag.Pointer == HeroDrag.NONE)
                    drag.Down(entry.View, FINGER, at, ScreenSize);
                at = ToScreen(window);
                turn(entry, drag.Move(FINGER, at));
            }

            public void Up()
            {
                holds = false;
                drag.Up(FINGER);
            }
        }

        /// <summary>Name edit from the pencil; a long name ends in "..." inside the player card.</summary>
        IEnumerator TourName()
        {
            yield return Tap(lobby.Q("EditName"));
            yield return Settle(0.5);
            UiLineEdit le = lobby.Q<UiLineEdit>("NameEdit");
            Check(le != null, "the pencil opens the name editor");
            if (le == null)
                yield break;
            yield return Shot("m03_name_edit");
            le.Text = MenusRules.LONG_NAME;
            yield return Tap(lobby.Q("NameOk"));
            yield return Settle(0.4);
            Label nl = lobby.Q<Label>("PlayerName");
            double w = nl != null ? nl.layout.width : -1.0;
            Check(GV.Str(game.Profile.Get("name", "")) == MenusRules.LONG_NAME && nl != null && w <= MenusRules.NAME_FITS_W,
                GStr.Format("a 14-character name is saved and fits the card (%.0f px)", w));
            yield return Shot("m03b_long_name");
        }

        /// <summary>
        /// The whole player card opens PROFILE (tests/shots_profile.gd tours it); back closes it. The players online:
        /// ADD opens FRIENDS on PLAYERS, FRIENDS on FRIENDS with the PLAYERS tab beside it; back closes the ONLINE
        /// window. PROFILE (lobby_profile.gd) and the ONLINE window (lobby_friends.gd) are the social screens', which
        /// App/SocialIntegration puts over every lobby (LobbyHooks.OpenProfile, OpenFriends): checked as Godot checks
        /// them. ADD (lobby.gd _build_add_button, the lineup lane's) opens FRIENDS through the social screens: a lobby
        /// without them (LobbyHooks.OpenFriends or SocialHooks.Current null) fails that check; it is never skipped.
        /// </summary>
        IEnumerator TourProfileAndFriends()
        {
            VisualElement card = lobby.Q("PlayerCard");
            if (card != null)
            {
                yield return TapAt(card.worldBound.position + new Vector2((float)MenusRules.CARD_TAP_X, (float)MenusRules.CARD_TAP_Y));
                yield return Settle(0.3);
            }
            Check(lobby.Q("Profile") != null, "tapping the player card opens PROFILE");
            Back();
            yield return Settle(0.3);
            Check(lobby.Q("Profile") == null && lobby.Dialogs.Modal == null, "back closes PROFILE");
            if (LobbyHooks.OpenFriends != null && SocialHooks.Current != null)
            {
                yield return Tap(lobby.Q("AddFriendButton"));
                yield return Settle(0.6);
                VisualElement add = lobby.Dialogs.Modal;
                Check(add != null && add.Q("Tab_online") != null && SocialHooks.Current.Friends.Kind == "online",
                    "ADD opens FRIENDS on PLAYERS (the players online)");
                yield return Shot("m04_online");
                Back();
                yield return Settle(0.4);
            }
            else
                Check(false, "ADD opens FRIENDS on PLAYERS (the players online): the lobby has no social screens"
                    + " (LobbyHooks.OpenFriends / SocialHooks.Current null)");
            yield return Tap(lobby.Q("FriendsButton"));
            yield return Settle(0.6);
            VisualElement win = lobby.Dialogs.Modal;
            Check(win != null && FriendsKind() == "friends" && win.Q("Tab_online") != null,
                "FRIENDS opens the ONLINE window on FRIENDS, its PLAYERS tab beside it");
            yield return Shot("m04b_friends");
            Back();
            yield return Settle(0.4);
            Check(lobby.Dialogs.Modal == null, "back closes the ONLINE window");
        }

        /// <summary>lobby.friends._net_kind: the ONLINE window's tab (SocialFriends.Kind) on the lobby's social screens
        /// (SocialHooks.Current); "" without them.</summary>
        static string FriendsKind() => SocialHooks.Current?.Friends?.Kind ?? "";

        /// <summary>
        /// The wardrobe (shots_menus.gd run()'s "Wardrobe" part): open with a tap on the bar's WARDROBE, every outfit
        /// listed (no rarity tabs), a card's tap previews it and the hero wears it at once (its name on the tag, EQUIP
        /// yellow); LOBBY POSE lists STAND TALL, RANDOM and the poses, and a tile plays one; the X closes it with
        /// nothing equipped (the outfit back); EQUIP saves the shown outfit (a grey EQUIPPED); back closes it and keeps
        /// the equipped outfit. lobby.get("wardrobe") is Wardrobe.IsOpenOn, lobby._preview_bundle the wardrobe's
        /// PreviewBundle, lobby.model.bundle the stage's hero's (LobbyStage.HeroBundle).
        /// </summary>
        IEnumerator TourWardrobe()
        {
            VisualElement wardRow = lobby.Q("BundlesButton");
            yield return Tap(wardRow);
            yield return Wait(1.2);
            VisualElement royal = lobby.Q("Bundle_royal");
            Check(royal != null, "wardrobe lists Bundle_royal");
            if (royal != null)
            {
                yield return Tap(royal);
                yield return Wait(0.6);
            }
            Wardrobe ward = Wardrobe.Find(lobby);
            Check(ward != null && ward.PreviewBundle == "royal", "tapping a bundle card previews it");
            int listed = 0;
            foreach (string id in CharacterModel.BundleIds)
                if (lobby.Q("Bundle_" + id) != null)
                    listed++;
            Check(listed == CharacterModel.BundleIds.Length && lobby.Q("Tab_epic") == null,
                GStr.Format("the wardrobe lists all %d outfits, with no rarity tabs", (long)CharacterModel.BundleIds.Length));
            UiButton equipB = lobby.Q<UiButton>("EquipButton");
            Label tag = lobby.Q<Label>("WardrobeTag");
            Check(HeroBundle() == "royal" && equipB != null && !equipB.Disabled && tag != null && !string.IsNullOrEmpty(tag.text),
                "a tapped outfit is worn at once, its name on the tag, EQUIP yellow");
            yield return Settle(0.5);
            yield return Shot("m05_wardrobe");
            // LOBBY POSE: a tile plays its pose on the character
            yield return Tap(lobby.Q("WardTab_lobby"));
            yield return Settle(0.3);
            VisualElement hip = lobby.Q("Pose_lobby_hip");
            Check(hip != null && lobby.Q("Pose_random") != null && lobby.Q("Pose_stance") != null,
                "LOBBY POSE lists STAND TALL, RANDOM and the poses");
            if (hip != null)
            {
                yield return Tap(hip);
                yield return Settle(0.6);
            }
            yield return Shot("m05b_wardrobe_pose");
            yield return Tap(lobby.Q("WardrobeClose"));
            yield return Settle(0.8);
            Check(!Wardrobe.IsOpenOn(lobby) && GV.Str(game.Profile.Get("bundle", "")) == savedBundle && HeroBundle() == savedBundle
                && GV.Str(game.Profile.Get("lobby_pose", "")) == "", "the X closes the wardrobe: nothing equipped, the outfit back");
            // EQUIP saves the shown outfit and turns grey EQUIPPED
            yield return Tap(wardRow);
            yield return Wait(1.0);
            yield return Tap(lobby.Q("Bundle_royal"));
            yield return Settle(0.3);
            equipB = lobby.Q<UiButton>("EquipButton");
            yield return Tap(equipB);
            yield return Settle(0.3);
            Check(GV.Str(game.Profile.Get("bundle", "")) == "royal" && equipB != null && equipB.Disabled && Wardrobe.IsOpenOn(lobby),
                "EQUIP saves the outfit, EQUIPPED greyed");
            yield return Shot("m05c_wardrobe_equipped");
            game.Profile["bundle"] = savedBundle;
            game.SaveProfile();
            Back();
            yield return Settle(0.8);
            Check(!Wardrobe.IsOpenOn(lobby) && HeroBundle() == savedBundle, "back closes the wardrobe and keeps the equipped outfit");
        }

        /// <summary>lobby.model.bundle: the outfit the Lobby scene's hero wears (LobbyStage.HeroBundle); null without a
        /// hero.</summary>
        static string HeroBundle()
        {
            LobbyEntry entry = AutoTour.Find<LobbyEntry>();
            return entry != null && entry.Stage != null ? entry.Stage.HeroBundle() : null;
        }

        /// <summary>Back with nothing open asks before quitting; CANCEL and back both close the dialog.</summary>
        IEnumerator TourQuitDialog()
        {
            Back();
            yield return Settle(0.4);
            Check(lobby.Q("QuitDialog") != null, "back in the lobby asks before quitting");
            yield return Shot("m12b_quit_dialog");
            yield return Tap(lobby.Q("QuitCancel"));
            yield return Settle(0.3);
            Check(lobby.Dialogs.Modal == null, "CANCEL closes the quit dialog");
            Back();
            yield return Settle(0.2);
            Back();
            yield return Settle(0.3);
            Check(lobby.Dialogs.Modal == null, "a second back closes the quit dialog");
        }
    }
}
