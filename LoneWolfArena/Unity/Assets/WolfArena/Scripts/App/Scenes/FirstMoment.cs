using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Game;
using WolfArena.UI;
using WolfArena.UI.Hud;

namespace WolfArena.App
{
    /// <summary>
    /// The first moment of a page that comes after a tap on the page before it: the lobby after the results or the boot, a
    /// room's page after its match, the login after the boot, the HUD editor, a round's gun page and the results over a
    /// match. A finger that went down before the page was to be seen, or within SECONDS after, presses nothing there that
    /// starts, leaves or sends something: thumbs tap LOBBY twice, the lobby's START lies where LOBBY was half a second
    /// before, and the second tap started a match, searched a player or asked a friend. Every other tap counts at once (a
    /// menu, a gun's card). The one place of that rule: a scene's entry says what comes there (OnPage, InMatch), the pages
    /// know nothing of it. The Godot game has no such rule: its lobby starts the match too
    /// (Tools/ported_from/gap_small_tools.txt).
    /// </summary>
    [DefaultExecutionOrder(1000)]       // after the scripts that open a page, before UI Toolkit hands out the frame's presses
    public sealed class FirstMoment : MonoBehaviour, ITouchHandler
    {
        /// <summary>
        /// Longer than the pause within a double tap (0.3 s: Android's own limit for one), and shorter than anyone needs who
        /// waits for the page: its first picture is on the glass 0.05 to 0.1 s after it is made (60 or 30 a second), and to
        /// see it and put a finger down takes 0.3 s and more. (Godot's lobby_friends.gd trusts no tap on a list for 0.35 s
        /// after its rows moved, TAP_GUARD_MS: there the page was on the glass before.)
        /// </summary>
        public const double SECONDS = 0.4;

        /// <summary>What starts, leaves or sends something on these pages, by the buttons' names. The big slabs
        /// (UiKit.HeroButton: START, PLAY AS GUEST, PLAY AGAIN, REMATCH) do as well and need no name here.</summary>
        static readonly HashSet<string> ACTS = new HashSet<string>(StringComparer.Ordinal)
        {
            "SearchCancel", NetarenaRejoin.LEAVE_BUTTON,        // the lobby: a search under way, the match to go back to
            "RoomStart", "RoomInviteAll",                       // a room's page
            "Continue", "Lobby", "BackToRoom", "AddFriend",     // the results
            "BackButton", "ResetButton", "SaveButton",          // the HUD editor
        };

        /// <summary>When the frame that runs began, in seconds. (A test has its own.)</summary>
        public static Func<double> Clock = () => Time.unscaledTimeAsDouble;

        Func<object> over;                  // the page over the scene that came last and is there now (null: none)
        object page;                        // ... when this last looked (this: the scene's own page has not been drawn yet)
        double seen;                        // when the page that came last had been drawn once (infinity: not yet)
        HUD hud;                            // a match's: its gun page is on no panel
        VisualElement root;                 // the panel's: every press on every page passes here first
        double frame, before;               // when the last frame counted here began, and the one before it
        int frameNo = -1;
        int refused;                        // the fingers (a bit each) whose press went nowhere, until they lift

        /// <summary>The scene of `entry` is a page itself; `over`: one that comes over it (null while there is none). (Once the
        /// scene's page is built.)</summary>
        public static void OnPage(Component entry, Func<object> over = null)
        {
            var moment = entry.gameObject.AddComponent<FirstMoment>();
            moment.over = over;
            moment.page = moment;
            moment.seen = double.PositiveInfinity;
            var document = entry.GetComponentInChildren<UIDocument>();
            if (document != null)
                moment.Listen(document.rootVisualElement.panel);
        }

        /// <summary>The scene of `entry` is a match, where every tap counts until a page comes: the gun page of its HUD, and
        /// `results` at its end. (Once its HUD is made.)</summary>
        public static void InMatch(Component entry, IHud hud, Func<ResultsScreen> results)
        {
            var moment = entry.gameObject.AddComponent<FirstMoment>();
            var guns = hud as HUD;
            moment.over = () => results() ?? (guns != null && guns.PickOpen ? guns : (object)null);
            moment.seen = double.NegativeInfinity;
            moment.hud = guns;
            if (guns != null)
                guns.Router.AddFirst(moment);
        }

        // Every document of the app is on one panel (UiRoot.Settings).
        void Listen(IPanel panel)
        {
            if (panel == null || panel.visualTree == root)
                return;
            Forget();
            root = panel.visualTree;
            root.RegisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerUpEvent>(OnUp, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCancelEvent>(OnCancel, TrickleDown.TrickleDown);
        }

        void Forget()
        {
            root?.UnregisterCallback<PointerDownEvent>(OnDown, TrickleDown.TrickleDown);
            root?.UnregisterCallback<PointerUpEvent>(OnUp, TrickleDown.TrickleDown);
            root?.UnregisterCallback<PointerCancelEvent>(OnCancel, TrickleDown.TrickleDown);
            root = null;
            refused = 0;
        }

        void OnDestroy() => Forget();

        void OnApplicationFocus(bool has)
        {
            if (!has)
                refused = 0;                // (the fingers that are down now lift unseen)
        }

        void Update()
        {
            before = frame;
            frame = Clock();
            frameNo = Time.frameCount;
            object now = over?.Invoke();
            if (now != page)
            {
                page = now;
                if (now != null)
                    seen = double.PositiveInfinity;
            }
            else if (double.IsPositiveInfinity(seen))
            {
                seen = frame;               // the frame before this one drew it
            }
            if (now is VisualElement shown)
                Listen(shown.panel);
        }

        /// <summary>Whether a finger whose press comes now may have gone down before the page that came last had been to be seen
        /// for SECONDS. A press comes in the frame after it happened: a frame may be long, above all a page's first ones, so it
        /// counts from the start of the frame before.</summary>
        bool TooSoon()
        {
            object now = over?.Invoke();
            double wentDown = Time.frameCount == frameNo ? before : frame;
            return (now != null && now != page) || wentDown < seen + SECONDS;
        }

        void OnDown(PointerDownEvent e)
        {
            int finger = 1 << e.pointerId;
            // (the Input System reports a touch as pressed once more when it begins to move: FingerWatch)
            if ((refused & finger) == 0 && !(TooSoon() && Acts(e.target as VisualElement)))
                return;
            refused |= finger;
            root.panel?.focusController?.IgnoreEvent(e);
            e.StopImmediatePropagation();
        }

        void OnUp(PointerUpEvent e) => refused &= ~(1 << e.pointerId);

        void OnCancel(PointerCancelEvent e) => refused &= ~(1 << e.pointerId);

        static bool Acts(VisualElement under)
        {
            for (; under != null; under = under.hierarchy.parent)
            {
                if (under is UiButton button)
                    return button.HeroStyle != null || ACTS.Contains(button.name);
            }
            return false;
        }

        // The gun page is drawn by the HUD, which takes the screen's fingers itself: SELECT and the X send the choice.
        bool ITouchHandler.TouchDown(int index, Vector2 position, ref TouchClaim claim)
        {
            if (!ReferenceEquals(over(), hud) || !TooSoon())
                return false;
            if (!Grown(hud.Panels.SelectRect(), 4f).Contains(position) && !Grown(hud.Panels.PickCloseRect(), 6f).Contains(position))
                return false;               // (as far around them as HudPanels.Tap takes a finger)
            claim.Kind = HUD.KIND_UI;       // this finger is on the page and does nothing until it lifts
            claim.Id = "";
            return true;
        }

        void ITouchHandler.TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
        {
        }

        void ITouchHandler.TouchUp(int index, bool canceled, TouchClaim claim)
        {
        }

        static Rect Grown(Rect r, float by) => new Rect(r.x - by, r.y - by, r.width + by * 2f, r.height + by * 2f);
    }
}
