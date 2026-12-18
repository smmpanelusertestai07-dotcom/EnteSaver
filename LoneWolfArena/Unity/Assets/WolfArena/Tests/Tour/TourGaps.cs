// The qa lane (STEPS 1 and 2): what the harness's helpers (scripts/autotest.gd _aim_at, _aim_height, _crosshair_hits,
// touch and drag; pin f469903) and its own runs (_run_screens ... _run_aim) need from the rest of the game, each named
// after its Godot counterpart. The tours lane (STEP 1) put main's members in the places of the stubs of the lanes main
// has (combat, hud2, lobby, chars); a member the game keeps to itself, which the Godot tests reach as any script can
// (p.call("_try_fire"), p.call("_aim_angles_for", point)), is reached by its name (ByName, below). What main does not
// have yet is still a stub, marked with the lane that brings it (TODO(integration) where no lane's plan has it): the
// integration pass puts the lane's member in its place (and deletes the stub). A stub that throws stops the run there
// with a SCRIPT ERROR naming the lane (the run then ends without quitting: the runs can only pass once those lanes are
// in).
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.App;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Core.Rules.Motion;
using WolfArena.Game;
using WolfArena.Save;
using WolfArena.UI;
using WolfArena.UI.Hud;
using LobbyScreen = WolfArena.UI.Lobby;

namespace WolfArena.Tour.Tests
{
    public static class TourGaps
    {
        // ------------------------------------------------------------------ the helpers (STEP 1)

        /// <summary>Player.recoil_yaw (degrees): the camera's recoil offset across (the player's recoil).</summary>
        public static double RecoilYaw(Player p) => p.Recoil.Yaw;

        /// <summary>Player.recoil_pitch (degrees): the gun's climb (the player's recoil).</summary>
        public static double RecoilPitch(Player p) => p.Recoil.Pitch;

        /// <summary>Player.forget_aim_hold(): the aim assist's (Player.Assist.cs).</summary>
        public static void ForgetAimHold(Player p) => p.ForgetAimHold();

        /// <summary>Fighter.eye_position() (Unity space).</summary>
        public static Vector3 EyePosition(Player p) => p.EyePosition();

        /// <summary>Fighter.chest_position() (Unity space): its chest's hit zone.</summary>
        public static Vector3 ChestPosition(IFighterView b) => Fighter(b).ChestPosition();

        /// <summary>Fighter.head_position() (Unity space): its head's hit zone.</summary>
        public static Vector3 HeadPosition(IFighterView b) => Fighter(b).HeadPosition();

        /// <summary>
        /// Player._aim_angles_for(point): (yaw, pitch) in Godot radians that aim the camera at `point` (Unity space), the
        /// recoil taken off. The player's own (private: by its name), from where the camera is now (camera.global_position,
        /// as AutoTour.AimAt reads it).
        /// </summary>
        public static Vector2 AimAnglesFor(Player p, Vector3 point)
        {
            aimAnglesFor ??= ByName.Method<AimAnglesForFn>(typeof(Player), "AimAnglesFor", typeof(Vector3), typeof(Vector3),
                typeof(double).MakeByRefType(), typeof(double).MakeByRefType());
            aimAnglesFor(p, point, p.Camera.transform.position, out double yaw, out double pitch);
            return new Vector2((float)yaw, (float)pitch);
        }

        delegate void AimAnglesForFn(Player self, Vector3 point, Vector3 camera, out double yaw, out double pitch);

        static AimAnglesForFn aimAnglesFor;

        /// <summary>p.trace(from, dir, dist) (fighter.gd MASK_SHOT: Layers.HitscanMask, the player's own zones left out)
        /// and whether its collider is a hit zone of `b` (an Area3D whose meta "fighter" is b): Player._try_fire's
        /// trace.</summary>
        public static bool TraceHitsFighter(Player p, Vector3 from, Vector3 dir, float dist, IFighterView b) =>
            p.Trace(from, dir, dist, Layers.HitscanMask, out RaycastHit hit) && ReferenceEquals(HitZone.OwnerOf(hit.collider), b);

        /// <summary>
        /// The HUD's touch router (hud.gd _input takes the touches touch() and drag() make): the arena's HUD's (AutoTour
        /// gives it scripted fingers), else the one HUD on the screen. Null while there is none (an arena made without a
        /// HUD drives the player with its TempTouchDriver, which reads UnityEngine.Input itself and cannot be given
        /// fingers).
        /// </summary>
        public static TouchRouter HudTouchRouter()
        {
            Arena arena = AutoTour.CurrentArena();
            HUD hud = arena != null ? arena.Hud as HUD : null;
            if (hud == null)
                hud = AutoTour.Find<HUD>();
            return hud != null ? hud.Router : null;
        }

        // ------------------------------------------------------------------ the runs (STEP 2): the fighters

        /// <summary>fighter.gd take_damage(amount, zone, attacker, from_pos) (from_pos in Unity space).</summary>
        public static void TakeDamage(IFighterView target, double amount, string zone, IFighterView attacker, Vector3 fromPos) =>
            Fighter(target).TakeDamage(amount, zone, attacker as FighterBase, fromPos);

        /// <summary>fighter.gd can_see(point): a clear line from the fighter's eye to `point` (Unity space).</summary>
        public static bool CanSee(IFighterView f, Vector3 point) => Fighter(f).CanSee(point);

        /// <summary>fighter.gd can_see(point, from): a clear line from `from` to `point`.</summary>
        public static bool CanSee(IFighterView f, Vector3 point, Vector3 from) => Fighter(f).CanSee(point, from);

        /// <summary>fighter.gd stats (shots, hits, headshots, damage).</summary>
        public static ShotCount Stats(IFighterView f)
        {
            FighterStats s = Fighter(f).Stats;
            return new ShotCount(s.Shots, s.Hits, s.Headshots, s.Damage);
        }

        /// <summary>fighter.gd set_loadout(id).</summary>
        public static void SetLoadout(IFighterView f, string loadout) => Fighter(f).SetLoadout(loadout);

        /// <summary>
        /// fighter.gd invulnerable, the tests' switch (take_damage takes nothing: hits on it do not count). Main's fighters
        /// have no such switch (EndlessHp, practice's, counts the hits), so none is ever invulnerable: "off" is how they
        /// are. TODO(integration): "on" waits for the switch, which no lane's plan brings.
        /// </summary>
        public static void SetInvulnerable(IFighterView f, bool on)
        {
            if (on)
                throw NoLane("Fighter.invulnerable (the tests' switch)");
        }

        /// <summary>p.model.muzzle_position(): where the shots leave from (Unity space): FighterBase.MuzzlePosition(),
        /// the one the fighter's own shots leave from.</summary>
        public static Vector3 MuzzlePosition(Player p) => p.MuzzlePosition();

        /// <summary>player.gd aim_zone: "body", "head" or "" (the crosshair on neither).</summary>
        public static string AimZone(Player p) => p.AimZone;

        /// <summary>player.gd drag_shots: the drag headshots so far.</summary>
        public static long DragShots(Player p) => p.DragShots;

        /// <summary>player.gd assist_on: the aim assist on or off.</summary>
        public static void SetAssistOn(Player p, bool on) => p.AssistOn = on;

        /// <summary>p.weapon().cancel_reload().</summary>
        public static void CancelReload(Player p) => p.Weapon().CancelReload();

        /// <summary>p.weapon().ammo = n.</summary>
        public static void SetAmmo(Player p, int ammo) => p.Weapon().Ammo = ammo;

        /// <summary>p.weapon().cooldown = s.</summary>
        public static void SetCooldown(Player p, double cooldown) => p.Weapon().Cooldown = cooldown;

        /// <summary>p.fired.connect(handler) (a shot left the gun; the weapon's state is not read): the Fired event,
        /// through a relay DisconnectFired finds again by its handler.</summary>
        public static void ConnectFired(Player p, Action onFired)
        {
            var relay = new FiredRelay(onFired);
            firedRelays.GetOrCreateValue(p).Add(relay);
            p.Fired += relay.On;
        }

        /// <summary>p.fired.disconnect(handler): the relay of that handler (the same method of the same object) taken off;
        /// nothing when it is not connected.</summary>
        public static void DisconnectFired(Player p, Action onFired)
        {
            if (!firedRelays.TryGetValue(p, out List<FiredRelay> relays))
                return;
            for (int i = 0; i < relays.Count; i++)
            {
                if (relays[i].Handler != onFired)
                    continue;
                p.Fired -= relays[i].On;
                relays.RemoveAt(i);
                return;
            }
        }

        /// <summary>The relays ConnectFired put on each player's Fired (a player gone takes its own with it).</summary>
        static readonly ConditionalWeakTable<Player, List<FiredRelay>> firedRelays = new ConditionalWeakTable<Player, List<FiredRelay>>();

        sealed class FiredRelay
        {
            public readonly Action Handler;

            public FiredRelay(Action handler) => Handler = handler;

            public void On(WeaponState _) => Handler();
        }

        /// <summary>p._shot_ray(): the shot's ray, its origin and its direction (Unity space).</summary>
        public static void ShotRay(Player p, out Vector3 origin, out Vector3 dir) => p.ShotRay(out origin, out dir);

        /// <summary>p._crosshair_meets(b): the crosshair's own ray reaches b (no assist's help).</summary>
        public static bool CrosshairMeets(Player p, IFighterView b) => p.CrosshairMeets(Fighter(b));

        /// <summary>p._try_fire(): one shot, now (the player's own, private: by its name).</summary>
        public static void TryFire(Player p)
        {
            tryFire ??= ByName.Method<Action<Player>>(typeof(Player), "TryFire");
            tryFire(p);
        }

        static Action<Player> tryFire;

        /// <summary>
        /// fighter.gd set_stance(s, instant): nothing when the fighter already stands so (the pose run stands its player
        /// up instantly before it crouches; it stands from the fight's start). TODO(brain): any other change (the
        /// instant one: no stance lock) waits for the fighter's set_stance, which main's fighters do not have (the
        /// player's crouch and prone toggles make the change, not instantly: SetCrouch) and the brain lane's bot brings.
        /// </summary>
        public static void SetStance(Player p, Stance s, bool instant)
        {
            if ((Stance)p.Stance == s)
                return;
            throw Missing("brain", "Fighter.set_stance(s, instant)");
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

        // ------------------------------------------------------------------ the runs (STEP 2): the HUD

        /// <summary>
        /// HudLayout.center(HudLayout.current().fire_r, vs): FIRE's centre on a canvas `vs` (canvas units), from the
        /// player's saved layout (GameState.HudLayout; none registered: the defaults).
        /// </summary>
        public static Vector2 FireCenter(Vector2 vs)
        {
            GDict layout = HudLayout.Current(Services.TryGet<GameState>(out GameState game) ? game.HudLayout : new GDict());
            var fire = layout.Get("fire_r") as GDict ?? (GDict)HudLayout.DEFAULTS["fire_r"];
            GVec2 c = HudLayout.Center(fire, new GVec2(vs.x, vs.y));
            return new Vector2(c.x, c.y);
        }

        /// <summary>
        /// hud.visible = false (the pose run's clean pictures): the HUD's Visible. An arena made without a HUD has the
        /// temporary touch driver, whose controls are drawn over the view: it is switched off instead.
        /// </summary>
        public static void HideHud(Arena arena)
        {
            if (arena.Hud is HUD hud)
            {
                hud.Visible = false;
                return;
            }
            if (arena.Hud != null)
                throw new InvalidOperationException("WolfArena: the arena's HUD is a " + arena.Hud.GetType().Name
                    + ", not the game's HUD (Tests/Tour/TourGaps.cs HideHud)");
            StopTouchDriver();
        }

        /// <summary>The arena's temporary touch driver switched off (an arena made without a HUD).</summary>
        internal static void StopTouchDriver()
        {
            foreach (TempTouchDriver driver in UnityEngine.Object.FindObjectsByType<TempTouchDriver>(FindObjectsSortMode.None))
                driver.enabled = false;
        }

        // ------------------------------------------------------------------ the runs (STEP 2): the lobby

        /// <summary>The lobby on the screen (_scene() in the lobby): the Lobby scene's entry's view (LobbyEntry.View);
        /// null when the lobby is not on the screen.</summary>
        public static VisualElement Lobby()
        {
            LobbyEntry entry = AutoTour.Find<LobbyEntry>();
            return entry != null ? entry.View : null;
        }

        /// <summary>lobby._open_wardrobe() (wardrobe_ui.open(): Lobby.OpenWardrobe, which App/WardrobeHooks.cs opens on
        /// the Lobby scene's stage): false while there is no lobby to open it over, or no WARDROBE opened (its hook
        /// unset: the lobby's stand-in page).</summary>
        public static bool OpenWardrobe(VisualElement lobby)
        {
            if (!(lobby is LobbyScreen screen))
                return false;
            screen.OpenWardrobe();
            return Wardrobe.IsOpenOn(screen);
        }

        /// <summary>The wardrobe's bundle card `name` pressed (find_child("Bundle_neon", true, false): button_pressed =
        /// true, then pressed; a tap of the card, whose button group keeps one card pressed): false when there is no
        /// such card.</summary>
        public static bool PressBundleCard(VisualElement lobby, string name)
        {
            UiButton card = lobby != null ? lobby.Q<UiButton>(name) : null;
            if (card == null)
                return false;
            card.EmitPressed();
            return true;
        }

        /// <summary>lobby._close_wardrobe() (wardrobe_ui.close(): what was not equipped goes back; the lobby's controls
        /// and its camera come back, also when it was not open).</summary>
        public static void CloseWardrobe(VisualElement lobby)
        {
            if (lobby is LobbyScreen screen)
                Wardrobe.Of(screen).Close();
        }

        /// <summary>
        /// lobby.wear(bundle): the lobby's hero (lobby.model: LobbyStage.Hero) wears the bundle (model.apply_bundle),
        /// then _dress_stage() (the aura of an outfit that has one, the stage's colours: LobbyStage.DressStage), as
        /// WARDROBE dresses it (LobbyWardrobeStage.Wear); nothing when it has no hero.
        /// </summary>
        public static void Wear(VisualElement lobby, string bundle)
        {
            LobbyEntry entry = AutoTour.Find<LobbyEntry>();
            if (entry != null && entry.Stage != null)
                new LobbyWardrobeStage(entry.Stage).Wear(bundle);
        }

        /// <summary>lobby._open_settings(): the SETTINGS panel over the lobby (Lobby.OpenSettings); false while there is
        /// no lobby to open it over.</summary>
        public static bool OpenSettings(VisualElement lobby)
        {
            if (!(lobby is LobbyScreen screen))
                return false;
            screen.OpenSettings();
            return true;
        }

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

        // ------------------------------------------------------------------ the fighter behind a view

        /// <summary>The fighter (fighter.gd's Fighter: main's FighterBase) a view of the arena's is.</summary>
        internal static FighterBase Fighter(IFighterView f) =>
            f as FighterBase ?? throw new InvalidOperationException("WolfArena: "
                + (f == null ? "no fighter" : f.GetType().Name + " is no FighterBase") + " (Tests/Tour/TourGaps.cs)");

        static NotSupportedException Missing(string lane, string what) =>
            new NotSupportedException("WolfArena: " + what + " comes with the " + lane + " lane (TODO(" + lane
                + ") in Tests/Tour/TourGaps.cs)");

        static NotSupportedException NoLane(string what) =>
            new NotSupportedException("WolfArena: " + what + " is in no lane's plan; the integration pass decides"
                + " (TODO(integration) in Tests/Tour/TourGaps.cs)");
    }

    /// <summary>
    /// The members the game keeps to itself that the Godot tests reach as any script can (a GDScript "_name" is no
    /// one's own: p.call("_try_fire"), arena.call("_apply_pick", id), arena._bot_pick_t = t, p.rng.seed = s): found by
    /// their names once, as LabGaps.SetByName does the round's clock. A method is called through a delegate of its own
    /// (nothing allocated a call; what it throws comes as it is). A member renamed or changed stops the run there with a
    /// SCRIPT ERROR naming it.
    /// </summary>
    internal static class ByName
    {
        const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

        /// <summary>The instance method `name` of `type` with these parameters, as an open delegate (its first parameter
        /// the instance).</summary>
        public static TDelegate Method<TDelegate>(Type type, string name, params Type[] parameters) where TDelegate : Delegate
        {
            MethodInfo method = type.GetMethod(name, Members, null, parameters, null);
            if (method == null)
                throw Gone(type, name + "()");
            try
            {
                return (TDelegate)Delegate.CreateDelegate(typeof(TDelegate), method);
            }
            catch (ArgumentException e)
            {
                throw Gone(type, name + "() as " + typeof(TDelegate).Name + " (" + e.Message + ")");
            }
        }

        /// <summary>The instance field `name` of `type` (declared there), of the type `fieldType`.</summary>
        public static FieldInfo Field(Type type, string name, Type fieldType)
        {
            FieldInfo field = type.GetField(name, Members | BindingFlags.DeclaredOnly);
            if (field == null || field.FieldType != fieldType)
                throw Gone(type, name + " (a " + fieldType.Name + ")");
            return field;
        }

        static InvalidOperationException Gone(Type type, string member) =>
            new InvalidOperationException("WolfArena: " + type.Name + " has no " + member
                + " to reach by its name (Tests/Tour/TourGaps.cs ByName)");
    }

    /// <summary>
    /// The [Category] of a PlayMode test that can only pass once another lane's parts are in (the TODO(lane) stubs of
    /// TourGaps.cs, LabGaps.cs and MatchGaps.cs it reaches): the test results list each test's categories, so the
    /// integration pass tells "needs lane X" from a regression (a red test with no mark is one), and takes a mark off
    /// once that lane's members replace its stubs. Integration: a TODO(integration) stub, a part no lane's plan brings.
    /// Arena: the Arena scene's counted match against the bot (arena.gd: practice = Game.practice and not online), for a
    /// run that needs a match that ends (the bot shooting back, a death that ends the round, the results). ArenaEntry
    /// plays what GameState.Practice says since unity/sp-start (ArenaEntry.PracticeToPlay: false, the setting's
    /// default, plays the bot); the runs keep the mark until an Editor run shows them reaching their end (the sim's, the
    /// death run and the match lab's solo match together did not finish inside one uwrun test run's 2400 s).
    /// </summary>
    public static class Needs
    {
        public const string Combat = "Needs.combat";
        public const string Brain = "Needs.brain";
        public const string Hud2 = "Needs.hud2";
        public const string Lobby = "Needs.lobby";
        public const string Chars = "Needs.chars";
        public const string Squad = "Needs.squad";
        public const string Integration = "Needs.integration";
        public const string Arena = "Needs.arena";
    }
}
