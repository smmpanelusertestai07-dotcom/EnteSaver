// HUD's touch controls (hud.gd main: _input, _on_down, _widget_at, _nearest_button, button_distance, _button_visible,
// button_enabled, _press, _on_drag, _fire_center, _on_up, _in_joy_zone, _start_joystick, the auto sprint,
// release_all, _update_movement, _apply_sprint). The TouchRouter keeps hud.gd's _touches: each finger's claim is
// {"kind", "id"} (and FIRE's "start" and "pos": the claim's Start and Position).
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI.Hud
{
    public sealed partial class HUD : ITouchHandler
    {
        // _touches' kinds
        public const string KIND_JOY = "joy";
        public const string KIND_LOOK = "look";
        public const string KIND_FIRE = "fire";
        public const string KIND_UI = "ui";
        public const string KIND_FREE = "free";
        /// The weapon panel's taps: the main slot, the small slots in SWITCH's order.
        public const string WEAPONS_MAIN = "weapons:main";
        static readonly string[] WEAPON_SLOTS = { "weapons:0", "weapons:1", "weapons:2" };
        /// With a wall or a grenade in hand two buttons stand in RUN's place: the one at the left throws it (or puts the wall
        /// down) when it is let go, as FIRE does, and the X beside it, towards the middle of the screen, puts it back into the bag.
        public const string ITEM_USE = "item:use", ITEM_AWAY = "item:away";
        /// How far the X stands from the other one (of u).
        const double ITEM_APART = 140.0 / 960.0;
        const int NoFinger = int.MinValue;     // _joy_touch -1: no finger on the stick (any int is a finger here)
        /// A press is seen at once and for PRESS_T - PRESS_BACK at least, and as long as a finger stays on FIRE's left one, on an
        /// item's or on a button of the chat; then the button goes back to rest in PRESS_STEPS steps, so that its canvas is painted
        /// that often and not in every picture (Godot: 0.16 s, all or nothing).
        internal const double PRESS_T = 0.22;
        const double PRESS_BACK = 0.12;
        const int PRESS_STEPS = 3;

        int joyTouch = NoFinger;
        GVec2 joyCenter;
        GVec2 joyVec;                          // the finger from the base in ring radii (can exceed 1)
        double joyOutT;
        bool sprintLock;                       // run mode drag / mixed: pushed past the ring
        bool keepRun;                          // ... and the thumb is where letting go keeps him running (RunStays)
        GVec2 joyStart, joyFinger;             // where the stick's finger came down, and where it is
        /// How near RUN's centre a lift counts as on it, how far above where the thumb came down it counts too, and how far a thumb
        /// slides off a button before it turns the view (pixels of 960 a screen's height).
        const double RUN_NEAR = 63.0, RUN_UP = 230.0, SLIDE = 18.0;
        bool autoSprint;                       // run mode tap / mixed: the sprint button
        bool sprintWanted;
        bool heldFireR, heldFireL, heldItem;   // _held: the fire buttons held down (and the left one of an item in hand)

        // _pressed: the presses that are still seen (a few at a time): the button, what is left of PRESS_T, whether it did nothing
        struct SeenPress
        {
            public string Id;
            public double T;
            public bool Refused;
        }

        SeenPress[] presses = new SeenPress[8];
        int pressCount;

        /// One frame's fingers (hud.gd's _input for each of them), in `space`: the frame's input phase calls it with the
        /// screen's, the tests with theirs.
        public void PollTouches(in CanvasSpace space)
        {
            pxPerUnit = space.Scale;
            router?.Update(space);
        }

        float pxPerUnit = 1f;                  // screen pixels per canvas unit, of the last PollTouches (OnDrag's look drags)

        bool inputOn = true;                   // set_process_input: off while HudNet's chat panel, bubble or MIC MODE is open
        bool repickRefused;                    // the arena said CHANGE GUN is not supported (Arena.Repick threw)
        Rect specFriendRect;                   // ADD FRIEND on the SPECTATING card (empty while not drawn)

        // hud.gd _input's guard: the HUD editor, no player, hidden (under the in-match menu or the results), its input
        // off (set_process_input(false)).
        bool Deaf => editorMode || player == null || !visible || !inputOn;

        /// set_process_input(on): the HUD's own touches on or off (HudNet turns them off while its chat panel, its
        /// quick bubble or MIC MODE is open, after ReleaseAll).
        public void SetProcessInput(bool on) => inputOn = on;

        /// is_processing_input().
        public bool IsProcessingInput() => inputOn;

        /// _spec_friend_rect: ADD FRIEND on the SPECTATING card as last drawn (empty while not drawn).
        public Rect SpectateFriendRect => specFriendRect;

        bool ITouchHandler.TouchDown(int index, Vector2 position, ref TouchClaim claim)
        {
            if (Deaf)
                return false;
            OnDown(index, G(position), ref claim);
            return true;
        }

        void ITouchHandler.TouchDrag(int index, Vector2 position, Vector2 relative, ref TouchClaim claim)
        {
            if (!Deaf)
                OnDrag(G(position), relative, ref claim);
        }

        void ITouchHandler.TouchUp(int index, bool canceled, TouchClaim claim)
        {
            if (!Deaf)
                OnUp(canceled, claim);
        }

        // hud.gd _on_down: the SPECTATING card's ADD FRIEND first, then the panels (the weapon pick, the scoreboard).
        void OnDown(int index, GVec2 pos, ref TouchClaim claim)
        {
            GVec2 vs = Vs;
            claim.Kind = KIND_UI;
            claim.Id = "";
            if (specFriendRect.width > 0f && specFriendRect.height > 0f
                && new Rect(specFriendRect.x - 6f, specFriendRect.y - 6f, specFriendRect.width + 12f, specFriendRect.height + 12f).Contains(V(pos)))
            {
                SpectateAddFriend();
                claim.Id = "friend";
                return;
            }
            if (panels.Visible && panels.Tap(V(pos)))
            {
                claim.Id = "panel";
                return;
            }
            if (matchOver)
                return;
            if (ScoreRectG().HasPoint(pos))
            {
                if (!SettingOn("scoreboard_hold", false) || !panels.BoardOpen)
                    ToggleScoreboard();
                claim.Id = "score";
                return;
            }
            string id = WidgetAt(pos, vs);
            if (HasTeam && !player.Alive && id != "settings")
                id = "";                   // out of a team round: the controls are hidden
            if (id.Length != 0)
            {
                Press(id, ref claim);      // (FIRE's claim starts where the finger went down: the router's Start)
                return;
            }
            if (joyTouch == NoFinger && InJoyZone(pos, vs))
            {
                StartJoystick(index, pos, vs, ref claim);
                return;
            }
            claim.Kind = KIND_LOOK;
            player.LookBegin();            // the look follows the finger from where it went down (Player.LOOK)
        }

        /// Topmost control under the finger ("" = none): as drawn, the round buttons over the weapon panel (the gear
        /// first, it sits on the panel's corner); overlapping buttons: the closest centre wins.
        public string WidgetAt(Vector2 pos) => WidgetAt(G(pos), Vs);

        string WidgetAt(GVec2 pos, GVec2 vs)
        {
            GDict gear = W("settings");
            if (pos.DistanceTo(HudLayout.Center(gear, vs)) <= HudLayout.TouchRadius(gear, vs) * 1.15)
                return "settings";
            string best = NearestButton(pos, vs, out _);
            if (best.Length != 0 || Lies)
                return best;                  // (knocked down he has no gun's panel: a finger there turns the view)
            GDict panel = W("weapons");
            if (HudLayout.WeaponMain(panel, vs).Grow(4f).HasPoint(pos))
                return WEAPONS_MAIN;
            for (int i = 0; i < 3; i++)
            {
                if (HudLayout.WeaponSlot(panel, vs, i).Grow(4f).HasPoint(pos))
                    return WEAPON_SLOTS[i];
            }
            return "";
        }

        /// The visible round button whose centre is nearest to `pos` among those `pos` is a tap on, and the distance in
        /// touch radii (a tap counts to 1.15); "" and infinity when there is none.
        string NearestButton(GVec2 pos, GVec2 vs, out double bestD)
        {
            string best = "";
            bestD = double.PositiveInfinity;
            for (int i = 0; i < HudLayout.ORDER.Count; i++)
            {
                string id = HudLayout.ORDER[i];
                if (HudLayout.Kind(id) != "button" || !ButtonVisible(id))
                    continue;
                GDict w = W(id);
                double r = HudLayout.TouchRadius(w, vs);
                double d = pos.DistanceTo(HudLayout.Center(w, vs)) / Math.Max(r, 1.0);
                if (d <= 1.15 && d < bestD)
                {
                    best = id;
                    bestD = d;
                }
            }
            if (ItemInHand)
                for (int i = 0; i < 2; i++)
                {
                    string id = i == 0 ? ITEM_USE : ITEM_AWAY;
                    double d = pos.DistanceTo(ItemCenter(id, vs)) / Math.Max(HudLayout.TouchRadius(W("sprint"), vs), 1.0);
                    if (d <= 1.15 && d < bestD)
                    {
                        best = id;
                        bestD = d;
                    }
                }
            double call = CallDistance(pos, vs);
            if (call <= 1.15 && call < bestD)
            {
                best = CALL;
                bestD = call;
            }
            return best;
        }

        bool ItemInHand => !editorMode && player != null && player.ReadyItem != "" && !Down();

        /// The middle of ITEM_USE, where RUN is, and of ITEM_AWAY.
        GVec2 ItemCenter(string id, GVec2 vs)
        {
            GDict run = W("sprint");
            GVec2 c = HudLayout.Center(run, vs);
            if (id == ITEM_USE)
                return c;
            double apart = Math.Max(ITEM_APART * HudLayout.Unit(vs), HudLayout.Radius(run, vs) * 2.3);
            return new GVec2((float)(c.x + (c.x < vs.x * 0.5 ? apart : -apart)), c.y);
        }

        /// How near `pos` is to the centre of the HUD button a tap there would press, in that button's touch radii
        /// (infinity: no button there, or the controls are hidden). The network layer asks before it takes a tap for
        /// one of its own buttons: the nearer centre wins (HudNet._input).
        public float ButtonDistance(Vector2 pos)
        {
            if (player == null || matchOver || (HasTeam && !player.Alive))
                return float.PositiveInfinity;
            NearestButton(G(pos), Vs, out double d);
            return (float)d;
        }

        /// Whether a button is there to be pressed now.
        public bool ButtonVisible(string id) => ButtonThere(id) && !(Lies && AwayWhileDown(id));

        // ... as the settings, the gun and the item in hand have it, whatever happens to the player
        bool ButtonThere(string id)
        {
            if (editorMode)
                return true;
            if (id == "repick")
                return CanRepick();        // CHANGE GUN: against the target dummy only
            if (!ButtonEnabled(id, Game))
                return false;
            switch (id)
            {
                case "sprint":
                    return SettingInt("run_mode", 2) != 1 && !ItemInHand;
                case "scope":
                    // (nothing to look through with the fists out or an item in hand: Player.ToggleAds refuses then)
                    return player == null || (!ItemInHand && !HudKit.IsMelee(player.CurrentId));
                case "fire_l":
                    // setting Left fire button: always, or only while aiming down a sight
                    return SettingInt("left_fire", 0) == 0 || (player != null && player.Ads);
            }
            return true;
        }

        /// Whether the settings show a button at all (CONTROLS: the left fire button, RELOAD, SWITCH and free look can be
        /// turned off; the editor still shows and places them, marked OFF). CHANGE GUN is no part of a match's HUD (the
        /// target dummy only). `game`: the registered GameState's settings when null.
        public static bool ButtonEnabled(string id, GameState game = null)
        {
            game ??= Services.TryGet<GameState>(out var g) ? g : null;
            switch (id)
            {
                case "repick":
                    return false;
                case "fire_l":
                    return (TryGetSetting(game, "left_fire", out object lf) ? GV.Int(lf) : 0L) != LEFT_FIRE_OFF;
                case "reload":
                    return !TryGetSetting(game, "reload_button", out object rb) || GV.Truthy(rb);
                case "swap":
                    return !TryGetSetting(game, "switch_button", out object sb) || GV.Truthy(sb);
                case "freelook":
                    return !TryGetSetting(game, "freelook_button", out object fb) || GV.Truthy(fb);
            }
            return true;
        }

        /// TRAINING GROUND's target dummy lets the gun be changed during the fight (Arena.Repick; Godot also asks
        /// arena.has_method("repick"): an arena whose Repick throws NotSupportedException has none, CHANGE GUN goes).
        bool CanRepick() => !editorMode && arena != null && arena.Practice && !repickRefused;

        // hud.gd _press
        void Press(string id, ref TouchClaim claim)
        {
            ShowPress(id, !Works(id));
            claim.Kind = KIND_UI;
            claim.Id = id;
            switch (id)
            {
                case ITEM_AWAY:
                    player.PutAwayItem();
                    break;
                case CALL:
                    PressCall();
                    break;
                case "fire_r":
                case "fire_l":
                case ITEM_USE:
                    claim.Kind = KIND_FIRE;
                    SetHeld(id, true);
                    CancelAutoSprint();
                    player.SetFiring(true);
                    break;
                case "scope":
                    CancelAutoSprint();
                    player.ToggleAds();
                    break;
                case "jump":
                    player.DoJump();
                    break;
                case "crouch":
                    CancelAutoSprint();
                    if (!player.ToggleCrouch())
                        NoRoom(id);
                    break;
                case "prone":
                    CancelAutoSprint();
                    if (!player.ToggleProne())
                        NoRoom(id);
                    break;
                case "sprint":
                    ToggleAutoSprint();
                    break;
                case "medkit":
                    CancelAutoSprint();
                    if (HealthIsFull())
                        ShortWord(HEALTH_FULL, id);
                    else if (KitStaysDry())
                        ShortWord(NO_KIT_HERE, id);
                    player.UseMedkit();
                    break;
                case "wall":
                    player.UseShield();
                    break;
                case "grenade":
                    player.UseGrenade();
                    break;
                case "freelook":
                    claim.Kind = KIND_FREE;
                    player.StartFreeLook();
                    break;
                case "reload":
                    if (!HudKit.IsMelee(player.CurrentId))        // grey with the fists out: nothing to reload
                        player.DoReload();
                    break;
                case "swap":
                    player.SelectWeapon(player.NextWeapon());     // gun -> sidearm -> gun
                    break;
                case "settings":
                    ReleaseAll();
                    PausePressed?.Invoke();
                    break;
                case WEAPONS_MAIN:
                    if (!HudKit.IsMelee(player.CurrentId))
                        player.DoReload();
                    else
                        player.SelectWeapon(HudKit.GUN);
                    break;
                case "weapons:0":
                case "weapons:1":
                case "weapons:2":
                    // The small slots in SWITCH's order: the gun, the sidearm, the fists.
                    player.SelectWeapon(HudKit.CYCLE[id[8] - '0']);
                    break;
                case "repick":
                    ReleaseAll();
                    try
                    {
                        arena.Repick();
                    }
                    catch (NotSupportedException e)
                    {
                        repickRefused = true;      // (logged once: the button is gone from now on)
                        Debug.LogWarning("WolfArena: CHANGE GUN is not supported by this arena (" + e.Message + "): the button is hidden");
                    }
                    break;
            }
        }

        // hud.gd _on_drag (the claim's Position is the finger's place already: FIRE's "pos"). `rel` comes in canvas units
        // (the canvas is 720 high on every phone); the player's look takes screen pixels and holds them against
        // Screen.height (IPlayerControls.AddLook), so the three look drags are turned into pixels here. In Godot both were
        // canvas units. Handed over as they are, a drag turned the view by 720 / Screen.height of what it should: two
        // thirds on a 1080 high phone, half on a 1440 high one, and the slow first stretch of a stroke lasted as much longer.
        void OnDrag(GVec2 pos, Vector2 rel, ref TouchClaim claim)
        {
            switch (claim.Kind)
            {
                case KIND_JOY:
                    double jr = JoyRadius(Vs);
                    joyFinger = pos;
                    joyVec = (pos - joyCenter) / (float)jr;
                    // Floating stick: the base follows a finger that runs far past the ring.
                    if (SettingOn("dynamic_joystick", false) && joyVec.Length() > 1.6)
                    {
                        joyCenter = pos - joyVec.Normalized() * (float)jr * 1.6f;
                        joyVec = (pos - joyCenter) / (float)jr;
                    }
                    break;
                case KIND_UI:
                    // A thumb that slides off a button it has pressed turns the view, from here on, instead of sticking to it.
                    if (SlidesToLook(claim.Id) && pos.DistanceTo(G(claim.Start)) > SLIDE * HudLayout.Unit(Vs) / 960.0 && !OtherFingerLooks())
                    {
                        claim.Kind = KIND_LOOK;
                        player.LookBegin();
                    }
                    break;
                case KIND_LOOK:
                    player.AddLook(rel * pxPerUnit, false);
                    break;
                case KIND_FREE:
                    player.AddFreeLook(rel * pxPerUnit);
                    break;
                case KIND_FIRE:
                    if (claim.Id == "fire_r")
                        player.AddLook(rel * pxPerUnit, true);
                    break;
            }
        }

        static bool SlidesToLook(string id) =>
            id == "jump" || id == "crouch" || id == "prone" || id == "scope" || id == "reload" || id == "swap" || id == CALL;

        /// A finger turns the view already: one that looks, or FIRE (it turns the view as it is dragged).
        bool OtherFingerLooks()
        {
            for (int i = 0; i < router.ClaimCount; i++)
            {
                TouchClaim t = router.ClaimAt(i);
                if (ReferenceEquals(t.Owner, this) && (t.Kind == KIND_LOOK || t.Kind == KIND_FIRE))
                    return true;
            }
            return false;
        }

        /// The thumb that holds the sprint is on RUN's sign, or far above where it came down: let go here, he runs on by himself.
        bool RunStays()
        {
            double px = HudLayout.Unit(Vs) / 960.0;
            return joyStart.y - joyFinger.y >= RUN_UP * px
                || (ButtonVisible("sprint") && joyFinger.DistanceTo(HudLayout.Center(W("sprint"), Vs)) <= RUN_NEAR * px);
        }

        /// A held FIRE button moves with the finger like a joystick knob: in the drag's direction, at most FIRE_TRAVEL x
        /// its radius from home, and it springs back when it is let go.
        GVec2 FireCenter(string id, GVec2 home, double r, GVec2 vs)
        {
            if (router == null)
                return home;
            for (int i = 0; i < router.ClaimCount; i++)
            {
                TouchClaim t = router.ClaimAt(i);
                if (!ReferenceEquals(t.Owner, this) || t.Kind != KIND_FIRE || t.Id != id)
                    continue;
                GVec2 c = home + (G(t.Position) - G(t.Start)).LimitLength((float)(r * FIRE_TRAVEL));
                return new GVec2((float)GMath.Clampf(c.x, r, vs.x - r), (float)GMath.Clampf(c.y, r, vs.y - r));
            }
            return home;
        }

        // hud.gd _on_up. canceled: the system took the touch away (app switch, notification shade), so a held FIRE lets go
        // without the release shooting (a held sniper scope closes).
        void OnUp(bool canceled, in TouchClaim t)
        {
            switch (t.Kind)
            {
                case KIND_JOY:
                    joyTouch = NoFinger;
                    joyVec = GVec2.ZERO;
                    joyOutT = 0.0;
                    sprintLock = false;
                    if (keepRun && !canceled)
                        autoSprint = true;       // (let go on the sign: he runs on, until one of autoSprint's own ends)
                    keepRun = false;
                    break;
                case KIND_FREE:
                    player.EndFreeLook();
                    break;
                case KIND_UI:
                    // SCOREBOARD HOLD: it stands while the score is held
                    if (t.Id == "score" && SettingOn("scoreboard_hold", false) && panels.BoardOpen)
                        panels.CloseBoard();
                    break;
                case KIND_LOOK:
                    player.LookEnd();
                    break;
                case KIND_FIRE:
                    SetHeld(t.Id, false);
                    bool still = false;
                    for (int i = 0; i < router.ClaimCount; i++)
                    {
                        TouchClaim o = router.ClaimAt(i);
                        if (ReferenceEquals(o.Owner, this) && o.Kind == KIND_FIRE)
                            still = true;
                    }
                    if (!still)
                    {
                        if (canceled)
                            player.CancelInput();
                        else
                            player.SetFiring(false);
                    }
                    break;
            }
        }

        /// A finger at `pos` plays: one of the HUD's controls, or the stick's place.
        public bool Plays(Vector2 pos) => WidgetAt(pos).Length != 0 || InJoyZone(G(pos), Vs);

        bool InJoyZone(GVec2 pos, GVec2 vs)
        {
            GDict w = W("joystick");
            if (SettingOn("dynamic_joystick", false))
                return pos.x < vs.x * JOY_ZONE_X && pos.y > vs.y * 0.34;
            return pos.DistanceTo(HudLayout.Center(w, vs)) < HudLayout.Radius(w, vs) * 1.4;
        }

        double JoyRadius(GVec2 vs) => HudLayout.Radius(W("joystick"), vs);

        void StartJoystick(int index, GVec2 pos, GVec2 vs, ref TouchClaim claim)
        {
            double r = JoyRadius(vs);
            joyTouch = index;
            if (SettingOn("dynamic_joystick", false))
                joyCenter = new GVec2((float)GMath.Clampf(pos.x, r + 6.0, Math.Max(vs.x * JOY_ZONE_X, r + 6.0)),
                    (float)GMath.Clampf(pos.y, vs.y * 0.34 + r * 0.4, vs.y - r - 6.0));
            else
                joyCenter = HudLayout.Center(W("joystick"), vs);
            joyVec = (pos - joyCenter) / (float)r;
            joyOutT = 0.0;
            joyStart = joyFinger = pos;
            keepRun = false;
            claim.Kind = KIND_JOY;
            claim.Id = "joystick";
            if (autoSprint && -joyVec.y < 0.3)
                CancelAutoSprint();
        }

        void ToggleAutoSprint()
        {
            if (autoSprint)
            {
                CancelAutoSprint();
                return;
            }
            if (!player.Alive)
                return;
            bool up = true;
            if (player.Stance == HudPlayer.CROUCH)
                up = player.ToggleCrouch();
            else if (player.Stance == HudPlayer.PRONE)
                up = player.ToggleProne();
            if (!up)
            {
                NoRoom("sprint");               // (no head room to get up: no sprint)
                return;
            }
            if (player.Ads)
                player.ToggleAds();
            autoSprint = true;
        }

        const string NO_ROOM = "NO ROOM", HEALTH_FULL = "HEALTH IS FULL", NO_KIT_HERE = "NO MED KIT IN THE WATER";

        /// hud.gd _no_room(): a stance button, or JUMP from prone or a crouch, the body has no room for (Fighter.set_stance:
        /// a ceiling, a wall, a fighter in the way), or a wall with no place for it: a short word. Not as Godot's it stands over the
        /// button `id` and not in the middle of the screen, where the man is who is aimed at (HUD.Plates.cs).
        public void NoRoom(string id) => ShortWord(NO_ROOM, id);

        /// MEDKIT with nothing to heal: the kit stays in the bag (FighterBase.StartHeal, the match host's useMedkit), and the
        /// word over the button says why nothing happens. Knocked down no button of the fight works: nothing is said.
        bool HealthIsFull() => player.Alive && !Down() && player.Medkits > 0 && !player.Healing && player.Hp >= player.HpMax;

        /// And in the water, where none is begun: the word says why.
        bool KitStaysDry() => player.Alive && !Down() && player.Medkits > 0 && !player.Healing && player.InFlood;

        void CancelAutoSprint()
        {
            autoSprint = false;
        }

        // hud.gd _toggle_scoreboard
        void ToggleScoreboard()
        {
            if (panels.BoardOpen)
            {
                panels.CloseBoard();
            }
            else
            {
                SetBoardAvoid();
                panels.OpenBoard();
            }
        }

        /// hud.gd _board_avoid: the widgets the scoreboard keeps clear of: the minimap (with its zone strip) and the
        /// weapon panel.
        void SetBoardAvoid()
        {
            GVec2 vs = Vs;
            GRect2 mr = HudLayout.MinimapRect(W("minimap"), vs);
            mr.size.y = (float)(mr.size.y + mr.size.x * HudLayout.STRIP_H + 2.0);
            GDict w = W("weapons");
            GRect2 main = HudLayout.WeaponMain(w, vs);
            GRect2 last = HudLayout.WeaponSlot(w, vs, 2);      // (weapon_slots(...)[2], without the array: per frame while open)
            panels.SetAvoid(R(mr), Rect.MinMaxRect(Math.Min(main.position.x, last.position.x), Math.Min(main.position.y, last.position.y),
                Math.Max(End(main).x, End(last).x), Math.Max(End(main).y, End(last).y)));
        }

        /// hud.gd release_all(): every finger let go (their drags and lifts no longer come), the stick and the sprint
        /// reset, FIRE let go without a shot (player.cancel_input).
        public void ReleaseAll()
        {
            router?.Release(this);
            for (int i = pressCount - 1; i >= 0; i--)
                if (Held(presses[i].Id))
                    DropPress(i);               // (no finger holds it any more: at rest at once)
            heldFireR = false;
            heldFireL = false;
            heldItem = false;
            joyTouch = NoFinger;
            joyVec = GVec2.ZERO;
            joyOutT = 0.0;
            sprintLock = false;
            keepRun = false;
            autoSprint = false;
            if (player != null)
            {
                player.CancelInput();
                player.LookEnd();
                player.EndFreeLook();
                player.MoveDir = Vector2.zero;
                if (sprintWanted)
                    player.SetSprint(false);
            }
            sprintWanted = false;
        }

        // hud.gd _update_movement (in _process: after the frame's tick, the next tick moves by it)
        void UpdateMovement(double delta)
        {
            if (matchOver || !player.Alive)
            {
                player.MoveDir = Vector2.zero;
                autoSprint = false;
                sprintLock = false;
                keepRun = false;
                ApplySprint(false);
                return;
            }
            var m = GVec2.ZERO;
            if (joyTouch != NoFinger)
            {
                GVec2 v = joyVec.LimitLength(1f);
                if (v.Length() > 0.12)
                    m = new GVec2(v.x, -v.y);
            }
            long runMode = SettingInt("run_mode", 2);
            if (joyTouch != NoFinger && runMode != 0)
            {
                double push = joyVec.Length();
                bool forward = -joyVec.y > push * 0.6;
                joyOutT = push > SPRINT_PUSH && forward ? joyOutT + delta : 0.0;
                if (joyOutT >= SPRINT_HOLD)
                    sprintLock = true;
                if (sprintLock && (push < 0.85 || !forward))
                    sprintLock = false;
            }
            else
            {
                sprintLock = false;
                joyOutT = 0.0;
            }
            keepRun = sprintLock && RunStays();
            if (autoSprint)
            {
                if (player.Ads || player.Healing || player.Firing || player.Stance != HudPlayer.STAND)
                    autoSprint = false;
                else if (m == GVec2.ZERO)
                    m = new GVec2(0f, 1f);
                else if (m.y < 0.3)
                    autoSprint = false;
            }
            player.MoveDir = V(m);
            ApplySprint((sprintLock || autoSprint) && m.y > 0.3);
        }

        void ApplySprint(bool want)
        {
            if (want)
                player.SetSprint(true);
            else if (sprintWanted)
                player.SetSprint(false);
            sprintWanted = want;
        }

        /// The stick now (for the tests): held, its base, the finger from it in ring radii, the sprint lock.
        public bool StickHeld => joyTouch != NoFinger;
        public Vector2 StickCenter => V(joyCenter);
        public Vector2 StickVec => V(joyVec);
        public bool SprintLocked => sprintLock;
        public bool AutoSprint => autoSprint;
        public bool RunKept => keepRun;

        void SetHeld(string id, bool on)
        {
            if (id == "fire_r")
                heldFireR = on;
            else if (id == "fire_l")
                heldFireL = on;
            else if (id == ITEM_USE)
                heldItem = on;
        }

        bool Held(string id) => id == "fire_r" ? heldFireR : id == "fire_l" ? heldFireL : id == ITEM_USE && heldItem;

        /// A press of `id` is seen from now on; `refused`: it did nothing (its ring is vermilion). The chat's and the voice's buttons and
        /// the emotes' ask for it too.
        internal void ShowPress(string id, bool refused = false)
        {
            int i = PressAt(id);
            if (i < 0)
            {
                if (pressCount == presses.Length)
                    Array.Resize(ref presses, pressCount * 2);
                i = pressCount++;
            }
            presses[i] = new SeenPress { Id = id, T = PRESS_T, Refused = refused };
        }

        int PressAt(string id)
        {
            for (int i = 0; i < pressCount; i++)
                if (presses[i].Id == id)
                    return i;
            return -1;
        }

        bool IsPressed(string id) => PressAt(id) >= 0;

        bool Refused(string id)
        {
            int i = PressAt(id);
            return i >= 0 && presses[i].Refused;
        }

        /// How much of a press of `id` is seen now: 1 under the thumb, 0 at rest.
        internal double PressLevel(string id)
        {
            int i = PressAt(id);
            return i < 0 ? 0.0 : PressLook(presses[i].T);
        }

        /// ... with `left` seconds of its PRESS_T to go.
        internal static double PressLook(double left) =>
            left > PRESS_BACK ? 1.0 : Math.Max(Math.Ceiling(left / PRESS_BACK * PRESS_STEPS - 1e-6), 0.0) / (PRESS_STEPS + 1);

        /// A finger stays on the button (TALK is on meanwhile, and looks so).
        bool FingerOn(string id)
        {
            if (id == HudEmotes.KIND)
                return emotes != null && emotes.Down;
            return Held(id) || (id != "talk" && netLayer != null && netLayer.Held(id));
        }

        void TickPressed(double real)
        {
            for (int i = pressCount - 1; i >= 0; i--)
            {
                string id = presses[i].Id;
                double left = presses[i].T - real;
                if (left <= PRESS_BACK && FingerOn(id))
                    left = PRESS_BACK + 1e-6;
                presses[i].T = left;
                presses[i].Refused &= !Held(id) || !Works(id);         // (FIRE held since before the round shoots now)
                if (left <= 0.0)
                    DropPress(i);
            }
        }

        void DropPress(int i)
        {
            presses[i] = presses[--pressCount];
            presses[pressCount] = default;
        }
    }
}
