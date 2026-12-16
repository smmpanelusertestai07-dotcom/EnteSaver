// Data lane: AppRoot's RegisterData without the engine (STEP 2e). guard.gd's and game.gd's _ready at the pin 19eeff1, in
// the order project.godot's [autoload] runs them (Guard, then Game), on the platform's services that RegisterPlatform
// registered first (IClock, ILog, IFileStore with the first-run snapshot, IPlatform). The engine half (App's Pump for
// guard.gd _process, the app's pause and resume for its _notification, _check_signature deferred to the first frame,
// apply_settings' Engine.max_fps and the audio buses) is App/Platform/DataServices.cs and DataAppEvents.cs.
// Tests: Tests/Save/DataStartTests.cs (EditMode and dotnet); the whole step: Tests/App/AppRootDataStepsTests.cs.
using System;
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Save
{
    /// The Guard and Game autoloads as the game starts them: made from the platform's services, registered as services
    /// (Guard, GameState), the GameState before it loads, then game.gd _ready's loads (GameState.LoadAll).
    public static class DataStart
    {
        /// The platform services the data step needs (RegisterPlatform's), by their interface names in the order
        /// RegisterPlatform registers them; "" when all are there.
        public static string Missing()
        {
            var missing = new List<string>();
            if (!Services.TryGet(out ILog _))
                missing.Add(nameof(ILog));
            if (!Services.TryGet(out IClock _))
                missing.Add(nameof(IClock));
            if (!Services.TryGet(out IFileStore _))
                missing.Add(nameof(IFileStore));
            if (!Services.TryGet(out IPlatform _))
                missing.Add(nameof(IPlatform));
            return string.Join(", ", missing);
        }

        /// The log line of a data step that starts nothing: `missing` names the services not registered (Missing()).
        public static string MissingLine(string missing)
        {
            return "WolfArena: data: Guard and GameState not started: no " + missing + " registered (RegisterPlatform)";
        }

        /// guard.gd _ready, then game.gd _ready, on Services' IClock, ILog, IFileStore and IPlatform (all of them must be
        /// registered: Missing()). The Guard's key is SHA-256("lw-arena|" + IPlatform.UniqueId + "|" + saveSecret)
        /// (UniqueId: the RAW ANDROID_ID on a phone; saveSecret: BuildKeys.SAVE_SECRET, "dev" below 32 characters) and
        /// `signers` is its APK check's list (BuildKeys.SIGNERS); it reads the clock and log from Services each time,
        /// as the game's Guard does, and it logs its results and the progress markers exactly when the platform is a
        /// debug or QA build (Guard.LogsMarksOf: guard.gd logs_marks; never a player's release build). The GameState
        /// is a release build exactly when the platform says so (HasFeature("template_release"): the real game's
        /// package; PLAN 2.5d), applies its settings through `applySettings` (game.gd apply_settings' engine half;
        /// null: none) and is registered BEFORE it loads, so a load that stops half way still leaves the one GameState
        /// of the app, failing closed (whatever it did not read stays read-only: nothing is written over it). Returns
        /// the GameState; `guard` is the Guard.
        public static GameState Start(string saveSecret, IList<string> signers, Action<GameState> applySettings, out Guard guard)
        {
            ILog log = Services.Get<ILog>();
            IClock clock = Services.Get<IClock>();
            IFileStore files = Services.Get<IFileStore>();
            IPlatform platform = Services.Get<IPlatform>();
            guard = new Guard(platform.UniqueId, saveSecret, signers) { LogsMarks = Guard.LogsMarksOf(platform) };
            Services.Register(guard);
            Services.Register<IGuardLink>(guard);      // the masked numbers' Guard (SecureNum: HP, ammo, the items)
            var game = new GameState(files, clock, guard) { ReleaseBuild = platform.HasFeature("template_release") };
            if (applySettings != null)
                game.ApplySettingsHook = () => applySettings(game);
            Services.Register(game);
            Load(game, log);
            return game;
        }

        /// game.gd _ready's loads (GameState.LoadAll: the settings, AUTO graphics' first run, the profile, then
        /// apply_settings). True when they ran to the end. Godot's loads never stop half way; the port's can only
        /// through a bug or a part of the Godot runtime this build does not have yet (a contract stub of another lane:
        /// NotImplementedException), and neither must stop the app or write over the player's files: the GameState
        /// stays as LoadAll left it (fail closed: what it did not read stays read-only) and the log says why: a warning
        /// for a stub (it goes away when that lane's port is merged), an error otherwise.
        public static bool Load(GameState game, ILog log)
        {
            if (game == null)
                throw new ArgumentNullException(nameof(game));
            try
            {
                game.LoadAll();
                return true;
            }
            catch (NotImplementedException e)
            {
                log?.Warn(StubLine(ThrownAt(e)));
            }
            catch (Exception e)
            {
                log?.Error("WolfArena: data: game.gd _ready's load stopped: " + e + "; what it did not read stays read-only");
            }
            return false;
        }

        /// The warning of a load stopped by a contract stub; `site` is where the runtime says it was thrown (ThrownAt:
        /// "GMath.Clampi", or the method a JIT inlined the stub into, "GameState.SanitizeSettings"; null: not known).
        public static string StubLine(string site)
        {
            return "WolfArena: data: game.gd _ready's load stopped at a contract stub (NotImplementedException"
                + (string.IsNullOrEmpty(site) ? "" : " at " + site)
                + "): its lane's port is not merged into this build yet; what the load did not read stays read-only";
        }

        /// "<type>.<method>" where `e` was thrown, as the runtime reports it (Exception.TargetSite), or null when it does
        /// not say (IL2CPP may not). A one-line stub that the JIT inlines (Mono, the Editor's, does with "=> throw ...")
        /// is reported as the method that called it.
        internal static string ThrownAt(Exception e)
        {
            var site = e?.TargetSite;
            if (site == null)
                return null;
            return site.DeclaringType != null ? site.DeclaringType.Name + "." + site.Name : site.Name;
        }
    }
}
