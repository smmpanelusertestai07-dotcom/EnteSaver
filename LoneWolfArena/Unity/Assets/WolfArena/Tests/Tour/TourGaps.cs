// The qa lane (STEPS 1 and 2): what the harness's helpers (scripts/autotest.gd _aim_at, _aim_height, _crosshair_hits,
// touch and drag; pin f469903) and its own runs (_run_screens ... _run_aim) need from parts of the game that other
// lanes bring and that are not in this lane's base yet. Each is named after its Godot counterpart and marked with the
// lane that brings it: the integration pass puts the lane's member in its place (and deletes the stub). A stub that
// throws stops the run there with a SCRIPT ERROR naming the lane (the run then ends without quitting: the runs can
// only pass once those lanes are in).
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.UI;

namespace WolfArena.Tour.Tests
{
    public static class TourGaps
    {
        // ------------------------------------------------------------------ the helpers (STEP 1)

        /// <summary>Player.recoil_yaw (degrees): the camera's recoil offset across. TODO(combat): the combat lane's
        /// player recoil (main: p.Recoil.Yaw). It throws as the other stubs do: a run that went on with no recoil
        /// would aim and measure as if no gun kicked, and could pass.</summary>
        public static double RecoilYaw(Player p) => throw Missing("combat", "Player.recoil_yaw");

        /// <summary>Player.recoil_pitch (degrees): the gun's climb. TODO(combat): as RecoilYaw (main:
        /// p.Recoil.Pitch).</summary>
        public static double RecoilPitch(Player p) => throw Missing("combat", "Player.recoil_pitch");

        /// <summary>Player.forget_aim_hold(). TODO(combat): the aim assist's p.ForgetAimHold() (main: Player.Assist.cs;
        /// this base's throws NotSupportedException, unity/arena STEP 2c).</summary>
        public static void ForgetAimHold(Player p) => throw Missing("combat", "Player.forget_aim_hold()");

        /// <summary>Fighter.eye_position(). TODO(combat): the combat lane's fighter.</summary>
        public static Vector3 EyePosition(Player p) => throw Missing("combat", "Fighter.eye_position()");

        /// <summary>Fighter.chest_position(). TODO(combat): the combat lane's fighter.</summary>
        public static Vector3 ChestPosition(IFighterView b) => throw Missing("combat", "Fighter.chest_position()");

        /// <summary>Fighter.head_position(). TODO(combat): the combat lane's fighter.</summary>
        public static Vector3 HeadPosition(IFighterView b) => throw Missing("combat", "Fighter.head_position()");

        /// <summary>Player._aim_angles_for(point): (yaw, pitch) in Godot radians that aim the camera at `point` (Unity
        /// space). TODO(combat): the combat lane's Player.</summary>
        public static Vector2 AimAnglesFor(Player p, Vector3 point) => throw Missing("combat", "Player._aim_angles_for()");

        /// <summary>p.trace(from, dir, dist) and whether its collider is a hit zone of `b` (an Area3D whose meta
        /// "fighter" is b): Player._try_fire's trace. TODO(combat): the combat lane's trace and hit zones.</summary>
        public static bool TraceHitsFighter(Player p, Vector3 from, Vector3 dir, float dist, IFighterView b) =>
            throw Missing("combat", "Player.trace() and the fighters' hit zones");

        /// <summary>
        /// The HUD's touch router (hud.gd _input takes the touches touch() and drag() make). TODO(hud2): the hud2 lane's
        /// HUD reads its fingers through a TouchRouter: hand back its router (AutoTour gives it scripted fingers). Null
        /// until then: the arena of this base drives the player with its TempTouchDriver, which reads
        /// UnityEngine.Input itself and cannot be given fingers.
        /// </summary>
        public static TouchRouter HudTouchRouter() => null;

        // ------------------------------------------------------------------ the runs (STEP 2): the fighters, TODO(combat)

        /// <summary>fighter.gd take_damage(amount, zone, attacker, from_pos). TODO(combat): the combat lane's
        /// FighterBase.TakeDamage(amount, zone, attacker, fromPos).</summary>
        public static void TakeDamage(IFighterView target, double amount, string zone, IFighterView attacker, Vector3 fromPos) =>
            throw Missing("combat", "Fighter.take_damage()");

        /// <summary>fighter.gd can_see(point): a clear line from the fighter's eye to `point` (Unity space).
        /// TODO(combat): FighterBase.CanSee(point).</summary>
        public static bool CanSee(IFighterView f, Vector3 point) => throw Missing("combat", "Fighter.can_see()");

        /// <summary>fighter.gd can_see(point, from): a clear line from `from` to `point`. TODO(combat):
        /// FighterBase.CanSee(point, from).</summary>
        public static bool CanSee(IFighterView f, Vector3 point, Vector3 from) => throw Missing("combat", "Fighter.can_see()");

        /// <summary>fighter.gd stats (shots, hits, headshots, damage). TODO(combat): FighterBase.Stats.</summary>
        public static ShotCount Stats(IFighterView f) => throw Missing("combat", "Fighter.stats");

        /// <summary>fighter.gd set_loadout(id). TODO(combat): FighterBase.SetLoadout(id).</summary>
        public static void SetLoadout(IFighterView f, string loadout) => throw Missing("combat", "Fighter.set_loadout()");

        /// <summary>fighter.gd invulnerable, the tests' switch (hits on it do not count). TODO(combat): the combat lane's
        /// fighter has no such switch yet.</summary>
        public static void SetInvulnerable(IFighterView f, bool on) =>
            throw Missing("combat", "Fighter.invulnerable (the tests' switch)");

        /// <summary>p.model.muzzle_position(): the gun's muzzle (Unity space). TODO(combat): FighterBase.MuzzlePosition().</summary>
        public static Vector3 MuzzlePosition(Player p) => throw Missing("combat", "the fighter model's muzzle_position()");

        /// <summary>player.gd aim_zone: "body", "head" or "" (the crosshair on neither). TODO(combat): Player.AimZone.</summary>
        public static string AimZone(Player p) => throw Missing("combat", "Player.aim_zone");

        /// <summary>player.gd drag_shots: the drag headshots so far. TODO(combat): Player.DragShots.</summary>
        public static long DragShots(Player p) => throw Missing("combat", "Player.drag_shots");

        /// <summary>player.gd assist_on: the aim assist on or off. TODO(combat): Player.AssistOn.</summary>
        public static void SetAssistOn(Player p, bool on) => throw Missing("combat", "Player.assist_on");

        /// <summary>p.weapon().cancel_reload(). TODO(combat): p.Weapon().CancelReload().</summary>
        public static void CancelReload(Player p) => throw Missing("combat", "WeaponState.cancel_reload()");

        /// <summary>p.weapon().ammo = n. TODO(combat): p.Weapon().Ammo.</summary>
        public static void SetAmmo(Player p, int ammo) => throw Missing("combat", "WeaponState.ammo");

        /// <summary>p.weapon().cooldown = s. TODO(combat): p.Weapon().Cooldown.</summary>
        public static void SetCooldown(Player p, double cooldown) => throw Missing("combat", "WeaponState.cooldown");

        /// <summary>p.fired.connect(handler) (a shot left the gun; the weapon's state is not read). TODO(combat): the
        /// Fired event (Action&lt;WeaponState&gt;).</summary>
        public static void ConnectFired(Player p, Action onFired) => throw Missing("combat", "Fighter.fired");

        /// <summary>p.fired.disconnect(handler). TODO(combat): as ConnectFired.</summary>
        public static void DisconnectFired(Player p, Action onFired) => throw Missing("combat", "Fighter.fired");

        /// <summary>p._shot_ray(): the shot's ray, its origin and its direction (Unity space). TODO(combat):
        /// Player.ShotRay(out origin, out forward).</summary>
        public static void ShotRay(Player p, out Vector3 origin, out Vector3 dir) => throw Missing("combat", "Player._shot_ray()");

        /// <summary>p._crosshair_meets(b): the crosshair's own ray reaches b (no assist's help). TODO(combat):
        /// Player.CrosshairMeets(b).</summary>
        public static bool CrosshairMeets(Player p, IFighterView b) => throw Missing("combat", "Player._crosshair_meets()");

        /// <summary>p._try_fire(): one shot, now. TODO(combat): Player.TryFire() (private on the combat lane's side).</summary>
        public static void TryFire(Player p) => throw Missing("combat", "Player._try_fire()");

        /// <summary>
        /// fighter.gd set_stance(s, instant): nothing when the fighter already stands so (the pose run stands its player
        /// up instantly before it crouches; it stands from the fight's start). TODO(combat): any other change (the
        /// instant one: no stance lock) comes with the combat lane's fighter.
        /// </summary>
        public static void SetStance(Player p, Stance s, bool instant)
        {
            if ((Stance)p.Stance == s)
                return;
            throw Missing("combat", "Fighter.set_stance(s, instant)");
        }

        /// <summary>fighter.gd set_crouch(on): set_stance(CROUCH or STAND), not instant: the player's own crouch and
        /// prone toggles, which make that same change (FighterMotion.SetStance).</summary>
        public static void SetCrouch(Player p, bool on)
        {
            var now = (Stance)p.Stance;
            if (on && now != Stance.Crouch)
                p.ToggleCrouch();                    // (from standing or prone: to the crouch)
            else if (!on && now == Stance.Crouch)
                p.ToggleCrouch();
            else if (!on && now == Stance.Prone)
                p.ToggleProne();
        }

        // ------------------------------------------------------------------ the runs (STEP 2): the HUD, TODO(hud2)

        /// <summary>
        /// HudLayout.center(HudLayout.current().fire_r, vs): FIRE's centre on a canvas `vs` (canvas units). TODO(hud2):
        /// the saved layout's fire_r (HudLayout.Current) and HudLayout.Center.
        /// </summary>
        public static Vector2 FireCenter(Vector2 vs) => throw Missing("hud2", "HudLayout.center(HudLayout.current().fire_r)");

        /// <summary>
        /// hud.visible = false (the pose run's clean pictures): the match HUD's Visible (UI.Hud's HUD, main's since the
        /// wave B1 integration). An arena without a HUD (the qa lane's base had none) has its temporary touch driver,
        /// whose controls are drawn over the view, switched off instead.
        /// </summary>
        public static void HideHud(Arena arena)
        {
            if (arena.Hud is WolfArena.UI.Hud.HUD hud)
            {
                hud.Visible = false;
                return;
            }
            if (arena.Hud != null)
                throw Missing("hud2", "the visible of a HUD other than UI.Hud's");
            foreach (TempTouchDriver driver in UnityEngine.Object.FindObjectsByType<TempTouchDriver>(FindObjectsSortMode.None))
                driver.enabled = false;
        }

        // ------------------------------------------------------------------ the runs (STEP 2): the lobby, TODO(lobby)

        /// <summary>The lobby on the screen (_scene() in the lobby): null in this base, which has no lobby (its boot goes
        /// on to the arena). TODO(lobby): the Lobby scene's entry's view (LobbyEntry.View).</summary>
        public static VisualElement Lobby() => null;

        /// <summary>lobby._open_wardrobe(): false while there is none to open. TODO(lobby): the wardrobe page
        /// (lobby_wardrobe.gd), which no lane has yet.</summary>
        public static bool OpenWardrobe(VisualElement lobby) => false;

        /// <summary>The wardrobe's bundle card `name` pressed (find_child("Bundle_neon"): button_pressed, pressed):
        /// false when there is no such card. TODO(lobby): the wardrobe's cards.</summary>
        public static bool PressBundleCard(VisualElement lobby, string name) => false;

        /// <summary>lobby._close_wardrobe(). TODO(lobby): the wardrobe page.</summary>
        public static void CloseWardrobe(VisualElement lobby)
        {
        }

        /// <summary>lobby.wear(bundle): the lobby's character wears the profile's bundle. TODO(lobby): the lobby's
        /// stage (LobbyStage).</summary>
        public static void Wear(VisualElement lobby, string bundle)
        {
        }

        /// <summary>lobby._open_settings(): false while there is no lobby to open it over. TODO(lobby):
        /// Lobby.OpenSettings().</summary>
        public static bool OpenSettings(VisualElement lobby) => false;

        /// <summary>The SETTINGS panels open over the lobby (lobby.ui's children that are a SettingsPanel; the port's
        /// lobby holds them itself, as its FindSettings reads them).</summary>
        public static List<SettingsPanel> SettingsPanels(VisualElement lobby)
        {
            var found = new List<SettingsPanel>();
            if (lobby == null)
                return found;
            foreach (VisualElement child in lobby.Children())
                if (child is SettingsPanel panel)
                    found.Add(panel);
            return found;
        }

        static NotSupportedException Missing(string lane, string what) =>
            new NotSupportedException("WolfArena: " + what + " comes with the " + lane + " lane (TODO(" + lane
                + ") in Tests/Tour/TourGaps.cs)");
    }

    /// <summary>
    /// The [Category] of a PlayMode test that can only pass once another lane's parts are in (the TODO(lane) stubs of
    /// TourGaps.cs, LabGaps.cs and MatchGaps.cs it reaches): the test results list each test's categories, so the
    /// integration pass tells "needs lane X" from a regression (a red test with no mark is one), and takes a mark off
    /// once that lane's members replace its stubs.
    /// </summary>
    public static class Needs
    {
        public const string Combat = "Needs.combat";
        public const string Brain = "Needs.brain";
        public const string Hud2 = "Needs.hud2";
        public const string Lobby = "Needs.lobby";
        public const string Chars = "Needs.chars";
        public const string Squad = "Needs.squad";
    }
}
