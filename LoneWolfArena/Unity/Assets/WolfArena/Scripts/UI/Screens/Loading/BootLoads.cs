using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Combat;
using WolfArena.Game;
using WolfArena.Save;

namespace WolfArena.UI
{
    /// <summary>
    /// loading.gd's boot loads as the boot screen drives them: _start_boot_loads (Start), _poll_boot (Poll: the
    /// share of the files in, by weight, 0..1; 1 once every file is in) and the loads' part of _finish_boot (Finish:
    /// the files in go to the cache that outlives the screen, the files still loading after a timeout are left to it).
    /// </summary>
    public interface IBootLoads
    {
        void Start();
        double Poll();
        void Finish(out int kept, out int pending);
    }

    /// <summary>
    /// One boot file's load as loading.gd reads it (ResourceLoader.load_threaded_get_status, load_threaded_get):
    /// whether it is over, how far it is while it runs (0..1) and, once over, the asset it gave (null: Unity has no
    /// such file, or it did not load).
    /// </summary>
    public interface IBootRequest
    {
        bool IsDone { get; }
        float Progress { get; }
        UnityEngine.Object Asset { get; }
    }

    /// <summary>
    /// The boot loads on Unity: each file of loading.gd's list by Resources.LoadAsync (Unity's loading thread, as
    /// Godot's ResourceLoader.load_threaded_request), from the copies under Assets/WolfArena/Resources with the
    /// Godot names. A file Unity does not have (forklift and tank: "the loader skips missing files") ends its request
    /// with no asset and counts as never asked, as Godot never asks for a file that does not exist. (Unity cannot
    /// tell a missing file from one that failed to load, which Godot counts as in: either way it is not waited for.)
    /// </summary>
    public sealed class BootLoads : IBootLoads
    {
        /// <summary>character.glb and CharacterModel.EXTRA_GLBS (character_model.gd), the world lane's copies.</summary>
        public static readonly ReadOnlyCollection<string> CHARACTER = Array.AsReadOnly(new[]
        {
            "Art/character/character", "Art/character/anims_extra", "Art/character/anims_extra2",
        });

        /// <summary>The sounds of assets/audio at the pin (core's copies in Resources/Audio), which _list() finds at
        /// run time in Godot: Unity cannot list a Resources folder without loading it, so the names are here (the
        /// EditMode test LoadingTests checks them against the folder). Eight guns have a shot of their own that Godot has
        /// not (Tools/ported_from/unity_only.txt).</summary>
        public static readonly ReadOnlyCollection<string> SOUNDS = Array.AsReadOnly(new[]
        {
            "ak_shot", "ar_shot", "bizon_shot", "bullet_whiz", "countdown_beep", "countdown_go", "defeat_sting",
            "dry_click", "explosion", "footstep_1", "footstep_2", "footstep_3", "footstep_4", "grenade_throw",
            "groza_shot", "grunt_1", "grunt_2", "grunt_3", "heal", "heal_done", "hit_body", "hit_head", "hurt",
            "impact_concrete", "impact_metal", "impact_wood", "intro_sting", "jump", "kar98k_shot", "kill_confirm",
            "land", "lever_shot", "lobby_music", "m1917_shot", "match_ambience", "match_found", "pistol_shot",
            "pump", "punch_hit", "punch_swish", "reload_mag", "reload_shell", "sg_shot", "shield_break",
            "shield_deploy", "sidearm_shot", "sks_shot", "smg_shot", "sniper_shot", "ui_back", "ui_click",
            "ui_invite", "ui_msg", "ui_select", "victory_sting", "weapon_draw",
        });

        /// <summary>
        /// _start_boot_loads's files, in its order, as Resources.Load names with their weights: the character (8 for
        /// character.glb, 2 for each animation GLB), the props then every gun's own model (PROPS + Weapons.models(),
        /// 1 each: as on main, loading.gd 65f9cbc; the guns' GLBs are Resources/Art/weapons', CharacterModel.WeaponsPath),
        /// what the player's outfit needs beside it, which the lobby wears at once (3, shared by its files): a body of its own
        /// (Godot's one GLB is a GLB and its maps here), or the pictures of its pieces, which Godot has inside character.glb
        /// (so character.glb is 5 then), every sound (0.25). Godot also loads
        /// res://scenes/lobby.tscn (0.5); a Unity scene is loaded when it is opened (SceneFlow), so it is not here.
        /// </summary>
        public static List<(string path, double weight)> Files()
        {
            if (!Services.TryGet<GameState>(out var game))
                return Files("", 1);
            return Files(GV.Str(game.Profile.Get("bundle", "")), (int)Player.Setting("graphics", 1.0));
        }

        /// <summary>The files of a player who wears `bundle` at graphics level `graphics` (0..3).</summary>
        public static List<(string path, double weight)> Files(string bundle, int graphics)
        {
            var files = new List<(string, double)>();
            var worn = CharacterModel.WornFiles(bundle, graphics);
            bool pictures = worn.Count > 0 && worn[0].StartsWith(CharacterModel.PicturePrefix, StringComparison.Ordinal);
            foreach (var p in CHARACTER)
                files.Add((p, !p.EndsWith("/character", StringComparison.Ordinal) ? 2.0 : pictures ? 5.0 : 8.0));
            foreach (var n in Loading.PROPS)
                files.Add(("Art/props/" + n, 1.0));
            foreach (var m in Weapons.Models())
                files.Add((CharacterModel.WeaponsPath + m, 1.0));
            foreach (var w in worn)
                files.Add((w, 3.0 / worn.Count));
            foreach (var s in SOUNDS)
                files.Add(("Audio/" + s, 0.25));
            return files;
        }

        readonly Func<string, IBootRequest> load;
        readonly List<IBootRequest> requests = new List<IBootRequest>();
        readonly List<double> weights = new List<double>();

        /// <summary>`load` asks for one file by its Resources name (tests give their own); Resources.LoadAsync when
        /// not given.</summary>
        public BootLoads(Func<string, IBootRequest> load = null)
        {
            this.load = load ?? LoadAsync;
        }

        /// <summary>The requests made (tests).</summary>
        public int Requests => requests.Count;

        /// <summary>_start_boot_loads: one request per file (a file that cannot be asked for is left out, as Godot
        /// leaves out a request that is not OK).</summary>
        public void Start()
        {
            foreach (var (path, weight) in Files())
            {
                var r = load(path);
                if (r == null)
                    continue;
                requests.Add(r);
                weights.Add(weight);
            }
        }

        /// <summary>_poll_boot: the files' weighted share in (a file still loading by its own progress); 1 when none
        /// is loading any more. Allocates nothing (each frame of the boot).</summary>
        public double Poll()
        {
            double total = 0.0, got = 0.0;
            bool finished = true;
            for (int i = 0; i < requests.Count; i++)
            {
                var r = requests[i];
                if (!r.IsDone)
                {
                    finished = false;
                    total += weights[i];
                    got += weights[i] * r.Progress;
                }
                else if (r.Asset != null)
                {
                    total += weights[i];
                    got += weights[i];
                }
                // else a file Unity does not have: as never asked for
            }
            return finished || total <= 0.0 ? 1.0 : got / total;
        }

        /// <summary>_finish_boot's loads: every file in goes into the LoadingCache (its "resources"); the requests
        /// still in flight (only after a timeout) are left to it, which keeps them as they finish.</summary>
        public void Finish(out int kept, out int pending)
        {
            var keep = new List<UnityEngine.Object>();
            var still = new List<IBootRequest>();
            foreach (var r in requests)
            {
                if (!r.IsDone)
                    still.Add(r);
                else if (r.Asset != null)
                    keep.Add(r.Asset);
            }
            var holder = LoadingCache.Holder();
            holder.Kept.Clear();
            holder.Kept.AddRange(keep);
            holder.Collect(still);
            kept = keep.Count;
            pending = still.Count;
        }

        static IBootRequest LoadAsync(string path)
        {
            var r = Resources.LoadAsync(path);
            return r != null ? new ResourceLoad(r) : null;
        }

        /// <summary>A Resources.LoadAsync request. Its asset is read only once it is over: read before, it would
        /// load the file there and then, on the main thread.</summary>
        sealed class ResourceLoad : IBootRequest
        {
            readonly ResourceRequest request;

            public ResourceLoad(ResourceRequest request) => this.request = request;

            public bool IsDone => request.isDone;
            public float Progress => request.progress;
            public UnityEngine.Object Asset => request.isDone ? request.asset : null;
        }
    }

    /// <summary>
    /// loading.gd's Cache, the root node "LoadingCache": keeps the boot's files loaded for the app's whole life, so
    /// later scenes find them in memory instead of reading the disk again (Unity unloads the unused files at each
    /// scene change; what this holds is in use), and collects the requests that were still in flight when the boot
    /// screen timed out, as they finish.
    /// </summary>
    public sealed class LoadingCache : MonoBehaviour
    {
        public const string NAME = "LoadingCache";

        static LoadingCache instance;

        /// <summary>The files kept (Godot: the meta "resources").</summary>
        public readonly List<UnityEngine.Object> Kept = new List<UnityEngine.Object>();

        readonly List<IBootRequest> pending = new List<IBootRequest>();

        /// <summary>The requests not finished yet.</summary>
        public int Pending => pending.Count;

        /// <summary>The app's holder ("LoadingCache" under the root: made at the first use, kept across scenes).</summary>
        public static LoadingCache Holder()
        {
            if (instance != null)
                return instance;
            var go = new GameObject(NAME);
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            instance = go.AddComponent<LoadingCache>();
            instance.enabled = false;
            return instance;
        }

        /// <summary>collect: requests to keep as they finish (it ticks only while it has some).</summary>
        public void Collect(List<IBootRequest> requests)
        {
            pending.AddRange(requests);
            enabled = pending.Count > 0;
        }

        void Update() => Process();

        /// <summary>Cache._process, each frame while requests are pending: every request that is over leaves the
        /// list, its asset (if any) kept; with none left the holder stops ticking.</summary>
        public void Process()
        {
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var r = pending[i];
                if (!r.IsDone)
                    continue;
                var asset = r.Asset;
                if (asset != null)
                    Kept.Add(asset);
                pending.RemoveAt(i);
            }
            if (pending.Count == 0)
                enabled = false;
        }

        void OnDestroy()
        {
            if (instance == this)
                instance = null;
        }
    }
}
