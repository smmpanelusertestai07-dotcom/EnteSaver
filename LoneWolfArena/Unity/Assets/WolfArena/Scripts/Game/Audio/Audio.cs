// autoload/audio.gd (pin 19eeff1) and the bus half of autoload/game.gd apply_settings: the game's sounds and music.
// The data lane's. AppRoot's RegisterAudio makes the one Audio (Ensure) and registers it as IAudio.
// [sp-voice] SfxPeak: net_voice.gd out_loud()'s "SFX" bus peak, the voice gate's (Register sets UnityVoiceIo.SfxPeak).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using UnityEngine;
using UnityEngine.SceneManagement;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.Game
{
    /// <summary>
    /// audio.gd: sound effects and music, the sounds by their names (the file stems of Resources/Audio: Godot's of
    /// assets/audio, and the ones only the Unity game has). Godot's 14 AudioStreamPlayers on bus "SFX" for
    /// Play, one for the music (bus "Music") and one for the ambience (bus "SFX"); PlayAt's AudioStreamPlayer3D
    /// in the scene; game.gd's buses Master, Music, SFX and Voice with apply_settings' volumes.
    ///
    /// HOW IT SOUNDS LIKE GODOT (Godot 4.7.2 and this Unity measured, each with its own mixer's output captured:
    /// Godot headless with AudioEffectCapture, its numbers in Goldens/Save/audio.json (make_audio.gd) that
    /// Tests/Game/Audio/AudioTests holds this class to; Unity's Editor with OnAudioFilterRead on the listener,
    /// Tests/App/AudioLevelTests):
    ///  - A mono sound on a Godot AudioStreamPlayer comes out at full level in both channels; Unity puts a mono
    ///    clip at pan 0 out at 0.707 (-3 dB) in each. So a 2D mono sound plays at sqrt(2) times its volume, and
    ///    one that would need more than Unity's 1.0 (a 0 dB sound with the effects at 71% or more: the kill
    ///    confirm, the stings, countdown_go) plays a stereo copy of its clip at its own volume. A stereo clip
    ///    (the lobby music) comes out at full level in both. The copies a match can need are made while it loads
    ///    (ReadyForMatch), not in its fight; a sound that has its copy plays it at every volume, by the same laws.
    ///  - PlayAt is Godot's AudioStreamPlayer3D as play_at sets it up (unit_size 8, max_distance, Godot's
    ///    max_db +3 and panning 1.0, the project's 3D panning strength 0.5), heard from the camera as Godot hears
    ///    it from the current Camera3D: the gain Gain3D(distance) (the inverse-distance law, faded linearly to
    ///    nothing at max_distance) and the stereo pan Pan3D (constant power, R^2 - L^2 = 0.6 sin(azimuth), front
    ///    and back alike, height ignored): Godot's left and right are the gain times Pan3D's. Unity's own 3D
    ///    panner pans hard (a sound at the right is silent on the left, where Godot keeps 0.447), so a 3D sound
    ///    plays as a 2D source whose volume and stereo pan this class sets every frame. Unity's pan law for a mono
    ///    clip (L = sqrt((1 - p) / 2), R = sqrt((1 + p) / 2) of the volume) is Godot's 3D law with p = 0.6
    ///    sin(azimuth) and the gain as the volume, which stops at Unity's 1.0. Godot's gain passes 1.0 for the
    ///    player's own loud sounds (the camera is about 3.8 m from the player: with the effects at 90% the
    ///    player's gunshot, +2 dB, is 1.23; a reload, heal_done or grenade throw, -4 dB, 1.16), for a gunshot
    ///    within about 8 m and an explosion within about 10 m. A sound whose gain is above 1.0 when it starts plays
    ///    the stereo copy of its clip instead (not a reload: StaysMono): for a stereo clip Unity's pan is a balance (each channel stays on
    ///    its own side; L = min(1, 1 - p), R = min(1, 1 + p) of the volume), so the volume is Godot's louder
    ///    channel and the pan makes the other one (StereoOut): Godot's two channels, each up to 1.0. (Godot's
    ///    loudest, max_db +3 straight ahead, is 0.999 in each.)
    ///  - What Unity cannot do: more than 1.0 in a channel. The near channel of a loud sound off to one side
    ///    (Godot: up to 1.26) stops at 1.0, the far one with it in Godot's ratio; a sound that started at 1.0 or
    ///    less on its mono clip and gets louder while it plays (the effects turned up, the camera come closer)
    ///    stops at 1.0. And Godot's distance filter (a high shelf of up to -24 dB above 5 kHz on far 3D sounds:
    ///    Unity's AudioSource has none; far sounds are a little brighter).
    ///  - Unity hears nothing without an AudioListener and the scenes have none (ProjectSetup's cameras), so
    ///    this object's child "Ears" carries the app's one; where a scene brings its own, this one steps aside
    ///    (every source here is 2D, so where the listener stands changes nothing).
    /// </summary>
    // LateUpdate after the scenes' scripts (3D sounds hear where the camera is this frame), and just before the effects
    // runner, which stays the frame's last script (Godot steps its timers and tweens after every node's process).
    [DefaultExecutionOrder(EffectsRunner.ORDER - 1)]
    public sealed class Audio : MonoBehaviour, IAudio
    {
        /// <summary>audio.gd DIR "res://assets/audio/": the copies under Resources/Audio, same file names.</summary>
        public const string DIR = "Audio/";

        /// <summary>audio.gd LOOPING: these play on in a loop (Godot loops the stream: _make_looping).</summary>
        public static readonly string[] LOOPING = { "lobby_music", "match_ambience", "heal" };

        /// <summary>audio.gd _ready: 14 AudioStreamPlayers on bus "SFX" for play().</summary>
        public const int PLAYERS = 14;

        /// <summary>play_at's AudioStreamPlayer3D: unit_size 8.0 (play_at), max_db 3.0 (Godot's default).</summary>
        public const double UNIT_SIZE = 8.0;
        public const double MAX_DB = 3.0;

        /// <summary>
        /// Godot 4.7.2's stereo pan of an AudioStreamPlayer3D with panning_strength 1.0 under the project's
        /// audio/general/3d_panning_strength 0.5 (project.godot leaves both at their defaults): the share of
        /// power that moves to the near channel, R^2 - L^2 = PAN_DEPTH * sin(azimuth) (measured, 13 directions).
        /// </summary>
        public const double PAN_DEPTH = 0.6;

        /// <summary>Godot's CMP_EPSILON in _get_attenuation_db: 1 / (distance / unit_size + CMP_EPSILON).</summary>
        public const double CMP_EPSILON = 0.00001;

        /// <summary>play_music / play_ambience: the fade in from -40 dB; duck_music's fade.</summary>
        public const double FADE_FROM_DB = -40.0;
        public const double MUSIC_FADE_S = 1.2;
        public const double DUCK_FADE_S = 0.4;
        public const double AMBIENCE_FADE_S = 1.5;

        /// <summary>game.gd's buses (_setup_audio_buses: Music, SFX and Voice, each sent to Master).</summary>
        public const string MASTER = "Master";
        public const string MUSIC = "Music";
        public const string SFX = "SFX";
        public const string VOICE = "Voice";

        /// <summary>A mono clip at pan 0 comes out of Unity's mixer at this in each channel (measured: -3 dB).</summary>
        public const double UNITY_MONO_CENTRE = 0.70710678118654752;

        /// <summary>
        /// Whether a source is playing: AudioSource.isPlaying. Tests only may stand in for it (EditMode plays no
        /// sound); put DefaultIsPlaying back after.
        /// </summary>
        public static Func<AudioSource, bool> IsPlaying = DefaultIsPlaying;
        public static bool DefaultIsPlaying(AudioSource s) => s != null && s.isPlaying;

        static Audio instance;

        readonly Dictionary<string, AudioClip> cache = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        readonly Dictionary<string, AudioClip> stereoCopies = new Dictionary<string, AudioClip>(StringComparer.Ordinal);
        readonly List<Voice3D> voices3D = new List<Voice3D>();
        readonly System.Random rng = new System.Random();
        AudioSource[] players = new AudioSource[0];
        double[] playerGain = new double[0];     // each player's own volume (linear), before its bus
        AudioSource music;
        AudioSource ambience;
        AudioListener ears;
        bool built;

        double busMaster = 1.0, busMusic = 1.0, busSfx = 1.0, busVoice = 1.0;

        double musicVolumeDb;             // _music.volume_db
        double ambienceVolumeDb;          // _ambience.volume_db
        double _music_db = -3.0;          // the music's volume without a duck
        double _ducked_db;
        DbFade musicFade;                 // the one tween on the music's volume (the fade-in, or a duck)
        DbFade ambienceFade;              // play_ambience's tween (a newer one wins, as Godot's later tween does)
        bool musicWanted, ambienceWanted; // the game asked for them and did not stop them (RouteChanged)

        /// <summary>
        /// Where the game hears from: Godot's current Camera3D, here Camera.main unless a scene sets another
        /// transform. With neither, a 3D sound is silent (Godot has no listener then either).
        /// </summary>
        public Transform Listener { get; set; }

        /// <summary>The app's Audio (the autoload): made once, kept across scenes.</summary>
        public static Audio Ensure()
        {
            if (instance != null)
                return instance;
            var go = new GameObject("Audio");
            if (Application.isPlaying)
                DontDestroyOnLoad(go);
            instance = go.AddComponent<Audio>();
            instance.Build();
            return instance;
        }

        /// <summary>
        /// AppRoot's RegisterAudio (App/RegisterAudio.cs; Godot's autoload "Audio", after Guard, Game and Server): the
        /// app's Audio (Ensure) as IAudio, and as itself for what needs more than IAudio (the relay lane's voice reads
        /// BusGain("Voice")). Its buses are the settings the data step loaded: game.gd _ready's apply_settings set
        /// Godot's buses before the Audio autoload was made; here the Audio is made after the data step, so it takes them
        /// now (and GameState's ApplySettingsHook sets them again whenever the settings change: App's DataServices).
        /// [sp-voice] The voice gate hears its sound effects from then on: UnityVoiceIo.SfxPeak is its SfxPeak
        /// (net_voice.gd out_loud()'s "SFX" bus) until Shutdown.
        /// </summary>
        public static Audio Register()
        {
            Audio audio = Ensure();
            Services.Register<IAudio>(audio);
            Services.Register(audio);
            if (Services.TryGet(out GameState game))
                audio.ApplySettings(game.Settings);
            WolfArena.Net.UnityVoiceIo.SfxPeak = audio.SfxPeak;     // [sp-voice] out_loud()'s "SFX" bus: the voice gate
            return audio;
        }

        /// <summary>
        /// Tests only (with Services.Reset): removes the app's Audio at once, its sounds stopped and let go (as
        /// _exit_tree), so the next Ensure makes a new one.
        /// </summary>
        public static void ResetForTests()
        {
            if (instance != null)
            {
                instance.Shutdown();
                DestroyImmediate(instance.gameObject);
            }
            instance = null;
        }

        /// <summary>Tests only: an Audio of their own (not the app's); Shutdown and destroy it after.</summary>
        public static Audio CreateForTests()
        {
            var audio = new GameObject("Audio (test)").AddComponent<Audio>();
            audio.Build();
            return audio;
        }

        void Awake() => Build();

        /// <summary>audio.gd _ready: the players and their buses.</summary>
        void Build()
        {
            if (built)
                return;
            built = true;
            players = new AudioSource[PLAYERS];
            playerGain = new double[PLAYERS];
            for (int i = 0; i < PLAYERS; i++)
                players[i] = NewSource();
            music = NewSource();
            ambience = NewSource();
            // The listener on a child of its own: a script that hears the whole mix (OnAudioFilterRead) sits on
            // the listener's object, and Unity refuses one where an AudioSource is too.
            var earsObject = new GameObject("Ears");
            earsObject.transform.SetParent(transform, false);
            ears = earsObject.AddComponent<AudioListener>();
            SceneManager.activeSceneChanged += OnActiveSceneChanged;
            StepAside();
        }

        AudioSource NewSource()
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0f;      // every source is 2D: 3D sounds get Godot's volume and pan from Tick
            s.dopplerLevel = 0f;      // Godot's doppler_tracking is off by default
            s.loop = false;
            return s;
        }

        void OnDestroy()
        {
            Shutdown();
            if (instance == this)
                instance = null;
        }

        /// <summary>
        /// audio.gd _exit_tree: "Let go of every stream before the engine checks for leaked resources at exit."
        /// Stops every sound and forgets the clips (and the stereo copies made here). [sp-voice] The voice gate stops
        /// asking this Audio for its peak.
        /// </summary>
        public void Shutdown()
        {
            LetGoOfTheGate();
            if (!built)
                return;
            SceneManager.activeSceneChanged -= OnActiveSceneChanged;
            foreach (var p in players)
                Let(p);
            Let(music);
            Let(ambience);
            foreach (var v in voices3D)
            {
                Let(v.Source);
                v.InUse = false;
            }
            ForgetCopies();
            cache.Clear();
        }

        static void Let(AudioSource s)
        {
            if (s == null)
                return;
            s.Stop();
            s.clip = null;
        }

        // ---------------------------------------------------------------------------------------------- streams

        /// <summary>
        /// audio.gd stream(): the sound called `soundName` (Resources/Audio/&lt;name&gt;.ogg or .wav), loaded once and
        /// kept, its data loaded (loading.gd warms every sound up this way); null (also kept) when there is none.
        /// </summary>
        public AudioClip Stream(string soundName)
        {
            if (soundName == null)
                return null;
            if (cache.TryGetValue(soundName, out var known))
                return known;
            FrameMarks.Set(FrameMarks.Sound);
            var s = Resources.Load<AudioClip>(DIR + soundName);
            if (s != null)
                s.LoadAudioData();
            cache[soundName] = s;
            return s;
        }

        // ---------------------------------------------------------------- a match's sounds, ready before its fight

        /// <summary>A sound of a match that plays at a place in the world (play_at): close by it goes as loud as MAX_DB.</summary>
        public const double IN_WORLD = double.PositiveInfinity;

        /// <summary>
        /// The sounds of a match (the arenas', the fighters', the items', the HUD's), each with the loudest volume_db it is
        /// played at on the screen (play), or IN_WORLD. AudioTests holds the list to the code of the fight. The ambience is
        /// not among them: it loads as it starts, under the same LOADING card. Nor are the flood's: WaterSounds makes them
        /// ready as the match loads (OfAMatch knows them all).
        /// </summary>
        public static readonly ReadOnlyCollection<(string Name, double LoudestDb)> MATCH_SOUNDS = Array.AsReadOnly(new[]
        {
            ("ar_shot", IN_WORLD), ("smg_shot", IN_WORLD), ("sg_shot", IN_WORLD), ("pistol_shot", IN_WORLD), ("sniper_shot", IN_WORLD),
            ("ak_shot", IN_WORLD), ("groza_shot", IN_WORLD), ("bizon_shot", IN_WORLD), ("lever_shot", IN_WORLD), ("m1917_shot", IN_WORLD),
            ("sidearm_shot", IN_WORLD), ("kar98k_shot", IN_WORLD), ("sks_shot", IN_WORLD),
            ("weapon_draw", IN_WORLD), ("dry_click", -6.0),
            ("punch_swish", IN_WORLD), ("punch_hit", IN_WORLD), ("bullet_whiz", IN_WORLD), ("explosion", IN_WORLD),
            ("impact_concrete", IN_WORLD), ("impact_metal", IN_WORLD), ("impact_wood", IN_WORLD),
            ("footstep_1", IN_WORLD), ("footstep_2", IN_WORLD), ("footstep_3", IN_WORLD), ("footstep_4", IN_WORLD),
            ("jump", IN_WORLD), ("land", IN_WORLD), ("grenade_throw", IN_WORLD), ("shield_deploy", IN_WORLD), ("shield_break", IN_WORLD),
            ("heal", IN_WORLD), ("heal_done", IN_WORLD),
            ("hit_body", -6.0), ("hit_head", -2.0), ("hurt", -6.0), ("grunt_1", -8.0), ("grunt_2", -8.0), ("grunt_3", -8.0),
            ("kill_confirm", 0.0), ("countdown_beep", -2.0), ("countdown_go", 0.0), ("victory_sting", 0.0), ("defeat_sting", 0.0),
            ("ui_select", -2.0), ("ui_click", -4.0), ("ui_back", -6.0),
            // a match's big moments (RoundSounds): at these volumes none needs a stereo copy (Outgrows)
            ("round_won", -2.5), ("round_lost", -2.5), ("match_point", -3.0), ("knock", -3.0), ("kill_2", -2.5), ("kill_3", -2.5),
            ("down_self", -2.0), ("mate_down", -5.0), ("revived", -4.0), ("flood_tick", -10.0), ("shop_buy", -4.0), ("shop_no", -6.0),
            // the second and third takes (THREE_TAKES), each gun's own reload (StaysMono)
            ("ar_shot_2", IN_WORLD), ("ar_shot_3", IN_WORLD), ("smg_shot_2", IN_WORLD), ("smg_shot_3", IN_WORLD),
            ("lever_shot_2", IN_WORLD), ("lever_shot_3", IN_WORLD), ("sg_shot_2", IN_WORLD), ("sg_shot_3", IN_WORLD),
            ("pistol_shot_2", IN_WORLD), ("pistol_shot_3", IN_WORLD), ("sniper_shot_2", IN_WORLD), ("sniper_shot_3", IN_WORLD),
            ("ak_shot_2", IN_WORLD), ("ak_shot_3", IN_WORLD), ("groza_shot_2", IN_WORLD), ("groza_shot_3", IN_WORLD),
            ("bizon_shot_2", IN_WORLD), ("bizon_shot_3", IN_WORLD), ("m1917_shot_2", IN_WORLD), ("m1917_shot_3", IN_WORLD),
            ("sks_shot_2", IN_WORLD), ("sks_shot_3", IN_WORLD), ("kar98k_shot_2", IN_WORLD), ("kar98k_shot_3", IN_WORLD),
            ("sidearm_shot_2", IN_WORLD), ("sidearm_shot_3", IN_WORLD), ("impact_concrete_2", IN_WORLD), ("impact_concrete_3", IN_WORLD),
            ("impact_metal_2", IN_WORLD), ("impact_metal_3", IN_WORLD), ("impact_wood_2", IN_WORLD), ("impact_wood_3", IN_WORLD),
            ("reload_ar", IN_WORLD), ("reload_smg", IN_WORLD), ("reload_lever", IN_WORLD), ("reload_sg", IN_WORLD),
            ("reload_pistol", IN_WORLD), ("reload_sniper", IN_WORLD), ("reload_ak", IN_WORLD), ("reload_groza", IN_WORLD),
            ("reload_bizon", IN_WORLD), ("reload_m1917", IN_WORLD), ("reload_sks", IN_WORLD), ("reload_kar98k", IN_WORLD),
            ("reload_sidearm", IN_WORLD),
        });

        /// <summary>
        /// The sounds with three recordings, `name`, `name`_2 and `name`_3 (Unity only): Play and PlayAt take one of them for `name`,
        /// never the one before. A burst of one and the same recording sounds like a machine.
        /// </summary>
        public static readonly ReadOnlyCollection<string> THREE_TAKES = Array.AsReadOnly(new[]
        {
            "ar_shot", "smg_shot", "lever_shot", "sg_shot", "pistol_shot", "sniper_shot", "ak_shot",
            "groza_shot", "bizon_shot", "m1917_shot", "sks_shot", "kar98k_shot", "sidearm_shot",
            "impact_concrete", "impact_metal", "impact_wood",
        });

        /// <summary>
        /// The long, soft sounds: each gun's own reload, 2 to 3 s (Unity only). They play their mono clip at every volume, at most 1.0 in a
        /// channel (the player's own at -4 dB would be 1.16): their stereo copies would hold 12 MB of a phone's memory.
        /// </summary>
        public static bool StaysMono(string soundName) => soundName.StartsWith("reload_", StringComparison.Ordinal);

        sealed class Takes
        {
            public readonly string[] Names;
            public int Last;

            public Takes(string name)
            {
                Names = new[] { name, name + "_2", name + "_3" };
            }
        }

        readonly Dictionary<string, Takes> takes = MakeTakes();

        static Dictionary<string, Takes> MakeTakes()
        {
            var made = new Dictionary<string, Takes>(StringComparer.Ordinal);
            foreach (string name in THREE_TAKES)
                made.Add(name, new Takes(name));
            return made;
        }

        static readonly System.Random takeDice = new System.Random();

        /// <summary>
        /// The take played after take `last` of `count`: any but `last`. Tests may stand in for it (always 0: the sound by its own name);
        /// put DefaultNextTake back after.
        /// </summary>
        public static Func<int, int, int> NextTake = DefaultNextTake;
        public static int DefaultNextTake(int last, int count) => (last + 1 + takeDice.Next(count - 1)) % count;

        string TakeOf(string soundName)
        {
            if (soundName == null || !takes.TryGetValue(soundName, out Takes t))
                return soundName;
            t.Last = NextTake(t.Last, t.Names.Length);
            return t.Names[t.Last];
        }

        /// <summary>
        /// A scene has opened (OnActiveSceneChanged; tests call it). A match's: the screen still shows its LOADING card, and its
        /// sounds are made ready under it.
        /// </summary>
        public void EnterScene(string scene)
        {
            inMatch = MatchScene(scene);
            if (inMatch)
                ReadyForMatch();
        }

        /// <summary>Whether a match is played in `scene`.</summary>
        public static bool MatchScene(string scene) =>
            scene == SceneNames.Arena || scene == SceneNames.TeamArena || scene == SceneNames.TeamArenaNet;

        bool inMatch;       // the scene that is up is a match's

        /// <summary>
        /// loading.gd warms every sound up before the first match (Audio.stream). Here each sound of a match gets its data (the
        /// files are packed: the explosion's 1.9 s take a weak phone some 20 ms to unpack) and, where the fight can play it
        /// louder than its mono clip goes with the effects' volume as it is now, its stereo copy: neither is left to its first
        /// play in the fight. The mono data behind a copy is let go, so the sound is in memory once. What is ready already
        /// costs nothing again (the next match).
        /// </summary>
        void ReadyForMatch()
        {
            foreach ((string name, double loudestDb) in MATCH_SOUNDS)
            {
                var clip = Stream(name);
                if (clip == null || CopyOf(name) != null)
                    continue;
                if (clip.channels == 1 && !StaysMono(name) && !stereoCopies.ContainsKey(name) && Outgrows(loudestDb))
                {
                    if (StereoCopy(name, clip) != null && !Ringing(clip))
                        clip.UnloadAudioData();
                }
                else if (clip.loadState != AudioDataLoadState.Loaded)
                    clip.LoadAudioData();       // (its copy went with the phone's audio device, and at this volume it needs none)
            }
        }

        /// <summary>Whether a sound played at `loudestDb` (IN_WORLD: at MAX_DB) needs more than Unity's 1.0 on its mono clip.</summary>
        bool Outgrows(double loudestDb)
        {
            double bus = busSfx * busMaster;
            return loudestDb == IN_WORLD ? DbToLinear(MAX_DB) * bus > 1.0 : DbToLinear(loudestDb) * bus / UNITY_MONO_CENTRE > 1.0;
        }

        /// <summary>
        /// The low-memory step's part (PhoneHost): the sounds that the scene that is up does not play give up their data, at once and without a
        /// sweep: in a match the lobby's music and the other menus' (the music alone is 4.6 MB unpacked), elsewhere a match's
        /// sounds, their stereo copies and its ambience. One that is still sounding stays, and so do the menus' clicks, which the
        /// pause menu makes too. A sound given up loads again at its next play, a match's as the next match loads
        /// (ReadyForMatch). Returns how many went.
        /// </summary>
        public int LetGo()
        {
            var names = new List<string>();
            foreach (var kept in cache)
                if (kept.Value != null && OfAMatch(kept.Key) != inMatch && !kept.Key.StartsWith("ui_", StringComparison.Ordinal))
                    names.Add(kept.Key);
            int n = 0;
            foreach (string name in names)
            {
                AudioClip clip = cache[name], copy = CopyOf(name);
                if (Ringing(clip) || (copy != null && Ringing(copy)))
                    continue;
                clip.UnloadAudioData();
                Free(copy);
                stereoCopies.Remove(name);
                cache.Remove(name);
                n++;
            }
            return n;
        }

        static bool OfAMatch(string soundName)
        {
            foreach ((string name, double _) in MATCH_SOUNDS)
                if (name == soundName)
                    return true;
            return soundName == "match_ambience" || soundName.StartsWith(World.WaterSounds.DIR, StringComparison.Ordinal);
        }

        /// <summary>Whether a source is playing the clip (a sound still ringing out), or the music or the ambience goes on with it.</summary>
        bool Ringing(AudioClip clip)
        {
            if ((musicWanted && music.clip == clip) || (ambienceWanted && ambience.clip == clip))
                return true;
            foreach (var p in players)
                if (p != null && p.clip == clip && IsPlaying(p))
                    return true;
            foreach (var v in voices3D)
                if (v.InUse && v.Source.clip == clip && IsPlaying(v.Source))
                    return true;
            return false;
        }

        /// <summary>How many sounds have their stereo copy now (tests read it).</summary>
        public int StereoCopies
        {
            get
            {
                int n = 0;
                foreach (var copy in stereoCopies.Values)
                    if (copy != null)
                        n++;
                return n;
            }
        }

        /// <summary>Whether `soundName` loops (audio.gd LOOPING: _make_looping loops its stream).</summary>
        public static bool Looping(string soundName)
        {
            foreach (var name in LOOPING)
                if (name == soundName)
                    return true;
            return false;
        }

        // --------------------------------------------------------------------------------------------- 2D sounds

        /// <summary>
        /// audio.gd play(): on the first of the 14 players that is free, or on a random one (that sound stops)
        /// when all are busy; bus SFX.
        /// </summary>
        public void Play(string soundName, double volumeDb = 0.0, double pitch = 1.0)
        {
            soundName = TakeOf(soundName);
            var s = Stream(soundName);
            if (s == null)
                return;
            int i = PickPlayer(players, (uint)rng.Next());
            var p = players[i];
            double gain = DbToLinear(volumeDb);
            p.Stop();
            p.clip = ClipFor2D(soundName, s, gain * busSfx * busMaster);
            p.loop = Looping(soundName);
            if (pitch > 0.0)          // Godot refuses a pitch_scale of 0 or less: the player keeps its last one
                p.pitch = (float)pitch;
            playerGain[i] = gain;
            Out2D(p, gain * busSfx * busMaster);
            p.Play();
        }

        /// <summary>play()'s choice: the first player not playing, else players[random % count].</summary>
        public static int PickPlayer(IReadOnlyList<AudioSource> pool, uint random)
        {
            for (int i = 0; i < pool.Count; i++)
                if (!IsPlaying(pool[i]))
                    return i;
            return (int)(random % (uint)pool.Count);
        }

        /// <summary>
        /// The clip a 2D source plays for `soundName` at `linear` (its volume with its bus): a mono clip, unless
        /// Unity's 0.707 centre would need more than 1.0 to give Godot's level; then its stereo copy (made once, and
        /// played at every volume from then on).
        /// </summary>
        AudioClip ClipFor2D(string soundName, AudioClip clip, double linear)
        {
            if (clip.channels != 1)
                return clip;
            return CopyOf(soundName) ?? (linear / UNITY_MONO_CENTRE <= 1.0 ? clip : StereoCopy(soundName, clip) ?? clip);
        }

        /// <summary>The sound's stereo copy where it has one, else null (nothing is made).</summary>
        AudioClip CopyOf(string soundName) => stereoCopies.TryGetValue(soundName, out var copy) && copy != null ? copy : null;

        /// <summary>
        /// A stereo clip with the mono clip's samples in both channels (Unity plays a stereo clip at full level in
        /// each), made once per sound; null where Unity cannot give the samples (then the mono clip plays, at most
        /// 3 dB below Godot). Copied piece by piece through two small buffers: whole, a sting would leave 1.6 MB of
        /// garbage behind.
        /// </summary>
        AudioClip StereoCopy(string soundName, AudioClip mono)
        {
            if (stereoCopies.TryGetValue(soundName, out var made))
                return made;
            made = null;
            int length = mono.samples;
            if (length > 0 && (mono.loadState == AudioDataLoadState.Loaded || mono.LoadAudioData()))
            {
                copyMono ??= new float[COPY_FRAMES];
                copyBoth ??= new float[2 * COPY_FRAMES];
                made = AudioClip.Create(soundName + " (stereo)", length, 2, mono.frequency, false);
                for (int at = 0; at < length; at += COPY_FRAMES)
                {
                    int n = Math.Min(COPY_FRAMES, length - at);
                    if (!mono.GetData(new Span<float>(copyMono, 0, n), at))
                    {
                        Free(made);
                        made = null;
                        break;
                    }
                    for (int i = 0; i < n; i++)
                    {
                        copyBoth[2 * i] = copyMono[i];
                        copyBoth[2 * i + 1] = copyMono[i];
                    }
                    made.SetData(new ReadOnlySpan<float>(copyBoth, 0, 2 * n), at);
                }
            }
            stereoCopies[soundName] = made;
            return made;
        }

        void ForgetCopies()
        {
            foreach (var copy in stereoCopies.Values)
                Free(copy);
            stereoCopies.Clear();
        }

        const int COPY_FRAMES = 4096;
        float[] copyMono, copyBoth;       // StereoCopy's buffers (made with the first copy)

        static void Free(AudioClip copy)
        {
            if (copy == null)
                return;
            if (Application.isPlaying)
                Destroy(copy);
            else
                DestroyImmediate(copy);
        }

        /// <summary>
        /// A 2D source at Godot's level: `linear` is what Godot puts in each channel (volume and buses); a mono
        /// clip needs 1 / 0.707 of it in Unity. At most Unity's 1.0.
        /// </summary>
        static void Out2D(AudioSource s, double linear)
        {
            if (s.clip != null && s.clip.channels == 1)
                linear /= UNITY_MONO_CENTRE;
            s.volume = (float)Math.Max(0.0, Math.Min(1.0, linear));
        }

        // --------------------------------------------------------------------------------------------- 3D sounds

        /// <summary>
        /// audio.gd play_at(): "Plays a sound at a place in the world; returns its player (freed when it finishes,
        /// so a looping sound must be stopped by the caller), or null." `godotPos` is in Godot's space (GodotSpace
        /// turns it). The sound stays where it started (or goes where Sound3D.MoveTo puts it), heard from the camera, and
        /// goes with the scene (Godot's player is a child of the current scene). Default when there is no such sound.
        /// </summary>
        public Sound3D PlayAt(string soundName, GVec3 godotPos, double volumeDb = 0.0, double pitch = 1.0, double maxDistance = 90.0)
        {
            soundName = TakeOf(soundName);
            var s = Stream(soundName);
            if (s == null)
                return default;
            int index = FreeVoice();
            var v = voices3D[index];
            v.InUse = true;
            v.Serial++;
            v.Position = GodotSpace.ToUnity(godotPos);
            v.VolumeDb = volumeDb;
            v.MaxDistance = maxDistance;
            v.FadeS = v.FadeLeft = 0.0;
            var src = v.Source;
            var ears = Ears();
            src.clip = s;
            // Unity's mono law gives Godot's two channels up to a gain of 1.0: a sound that starts louder plays its
            // stereo copy, whose balance law gives them up to 1.0 each (the class's HOW IT SOUNDS LIKE GODOT); one that
            // has its copy plays it at every volume.
            if (s.channels == 1)
                src.clip = CopyOf(soundName) ?? (!StaysMono(soundName) && HeardFrom(v, ears, out double gain, out _) && gain > 1.0
                    ? StereoCopy(soundName, s) ?? s : s);
            v.TwoChannels = src.clip.channels == 2;
            src.loop = Looping(soundName);
            src.pitch = pitch > 0.0 ? (float)pitch : 1f;   // a new Godot player: pitch_scale 1.0 unless set
            Hear(v, ears);
            src.Play();
            return new Sound3D(this, index, v.Serial);
        }

        void IAudio.PlayAt(string soundName, GVec3 godotPos, double volumeDb, double pitch, double maxDistance)
            => PlayAt(soundName, godotPos, volumeDb, pitch, maxDistance);

        int FreeVoice()
        {
            for (int i = 0; i < voices3D.Count; i++)
                if (!voices3D[i].InUse)
                    return i;
            voices3D.Add(new Voice3D { Source = NewSource() });
            return voices3D.Count - 1;
        }

        /// <summary>Whether the 3D sound `serial` still plays on voice `index` (Godot: is_instance_valid).</summary>
        internal bool Holds(int index, int serial)
            => index >= 0 && index < voices3D.Count && voices3D[index].InUse && voices3D[index].Serial == serial;

        /// <summary>The 3D sound goes to `godotPos`: heard from there from the next frame on (Tick).</summary>
        internal void Move3D(int index, int serial, GVec3 godotPos)
        {
            if (Holds(index, serial))
                voices3D[index].Position = GodotSpace.ToUnity(godotPos);
        }

        /// <summary>Stops and frees the 3D sound (Godot: queue_free on its player).</summary>
        internal void Free3D(int index, int serial)
        {
            if (Holds(index, serial))
                Release(voices3D[index]);
        }

        /// <summary>The 3D sound goes quiet over `seconds`, evenly, and is freed.</summary>
        internal void Fade3D(int index, int serial, double seconds)
        {
            if (!Holds(index, serial))
                return;
            if (seconds <= 0.0)
                Release(voices3D[index]);
            else if (voices3D[index].FadeS <= 0.0)
                voices3D[index].FadeS = voices3D[index].FadeLeft = seconds;
        }

        void Release(Voice3D v)
        {
            v.InUse = false;
            v.Serial++;
            Let(v.Source);
        }

        /// <summary>How many 3D sounds play now (Godot: the AudioStreamPlayer3D nodes play_at made that live).</summary>
        public int Playing3D
        {
            get
            {
                int n = 0;
                foreach (var v in voices3D)
                    if (v.InUse)
                        n++;
                return n;
            }
        }

        Transform Ears()
        {
            if (Listener != null)
                return Listener;
            var cam = Camera.main;
            return cam != null ? cam.transform : null;
        }

        /// <summary>
        /// The 3D sound's volume and pan as Godot's _update_panning gives them, from the listener's position and
        /// turn (its scale ignored: Godot orthonormalizes the camera's transform): on a mono clip Unity's mono law
        /// (the gain as the volume, at most 1.0, and 0.6 sin(azimuth) as the pan), on a stereo one its balance law
        /// (StereoOut of Godot's left and right).
        /// </summary>
        void Hear(Voice3D v, Transform ears)
        {
            var src = v.Source;
            if (!HeardFrom(v, ears, out double gain, out double sinAzimuth))
            {
                src.volume = 0f;
                src.panStereo = 0f;
                return;
            }
            if (v.TwoChannels)
            {
                Pan3D(sinAzimuth, out double left, out double right);
                StereoOut(gain * left, gain * right, out double volume, out double pan);
                src.volume = (float)volume;
                src.panStereo = (float)pan;
            }
            else
            {
                src.volume = (float)Math.Max(0.0, Math.Min(1.0, gain));
                src.panStereo = (float)(PAN_DEPTH * sinAzimuth);
            }
        }

        /// <summary>
        /// The 3D sound's gain with its buses (Gain3D times the effects' and the master's) and sin(azimuth), from
        /// where the listener is now; false without a listener (Godot has none without a camera: silent).
        /// </summary>
        bool HeardFrom(Voice3D v, Transform ears, out double gain, out double sinAzimuth)
        {
            if (!Placed(v, ears, out gain, out sinAzimuth))
                return false;
            gain = gain * busSfx * busMaster;
            if (v.FadeS > 0.0)
                gain *= Math.Max(v.FadeLeft / v.FadeS, 0.0);
            return true;
        }

        /// <summary>
        /// The 3D sound's Gain3D (before its buses) and sin(azimuth), from where the listener is now; false without
        /// a listener.
        /// </summary>
        bool Placed(Voice3D v, Transform ears, out double gain, out double sinAzimuth)
        {
            if (ears == null)
            {
                gain = 0.0;
                sinAzimuth = 0.0;
                return false;
            }
            Vector3 local = Quaternion.Inverse(ears.rotation) * (v.Position - ears.position);
            gain = Gain3D(local.magnitude, v.VolumeDb, v.MaxDistance);
            sinAzimuth = Azimuth(local.x, local.z);
            return true;
        }

        /// <summary>
        /// The volume and stereo pan that put `left` and `right` out of a stereo clip with the same sound in both
        /// channels. Unity's pan of a stereo clip is a balance (measured, Tests/App/AudioLevelTests: each channel
        /// stays on its own side, L = min(1, 1 - p) and R = min(1, 1 + p) of the volume), so the volume is the
        /// louder one and the pan lowers the other. Past Unity's 1.0 both come down together: Godot's ratio, so
        /// its direction, is kept.
        /// </summary>
        public static void StereoOut(double left, double right, out double volume, out double pan)
        {
            double louder = Math.Max(left, right);
            if (!(louder > 0.0))
            {
                volume = 0.0;
                pan = 0.0;
                return;
            }
            volume = Math.Min(1.0, louder);
            pan = left >= right ? right / left - 1.0 : 1.0 - left / right;
        }

        /// <summary>
        /// Godot 4.7.2's AudioStreamPlayer3D volume at `distance` (ATTENUATION_INVERSE_DISTANCE): the attenuation
        /// linear_to_db(1 / (distance / unit_size + CMP_EPSILON)) plus volume_db, at most max_db, then faded to
        /// nothing at max_distance (times 1 - distance / max_distance); beyond it, nothing. A max_distance of 0
        /// has no limit. The linear gain before the stereo pan and the buses. AudioStreamPlayer3D::_get_attenuation_db
        /// and the max_distance fade of AudioStreamPlayer3D::_update_panning (scene/3d/audio_stream_player_3d.cpp),
        /// with Godot's db_to_linear and linear_to_db below. Ported from the Godot Engine, MIT: Copyright (c)
        /// 2014-present Godot Engine contributors (see AUTHORS.md); Copyright (c) 2007-2014 Juan Linietsky, Ariel
        /// Manzur. The notice ships with the game (Assets/WolfArena/Licences.txt, "Godot Engine").
        /// </summary>
        public static double Gain3D(double distance, double volumeDb, double maxDistance, double unitSize = UNIT_SIZE, double maxDb = MAX_DB)
        {
            if (maxDistance > 0.0 && distance > maxDistance)
                return 0.0;
            double att = LinearToDb(1.0 / (distance / unitSize + CMP_EPSILON)) + volumeDb;
            if (att > maxDb)
                att = maxDb;
            double gain = DbToLinear(att);
            if (maxDistance > 0.0)
                gain *= Math.Max(0.0, 1.0 - distance / maxDistance);
            return gain;
        }

        /// <summary>
        /// sin(azimuth) of a direction in the listener's space: its sideways part over its length in the
        /// horizontal plane (right +, left -); 0 straight above, below or at the listener.
        /// </summary>
        public static double Azimuth(double localX, double localZ)
        {
            double flat = Math.Sqrt(localX * localX + localZ * localZ);
            return flat > 0.0 ? localX / flat : 0.0;
        }

        /// <summary>Godot's left and right gains for a 3D sound at that azimuth (constant power).</summary>
        public static void Pan3D(double sinAzimuth, out double left, out double right)
        {
            left = Math.Sqrt((1.0 - PAN_DEPTH * sinAzimuth) / 2.0);
            right = Math.Sqrt((1.0 + PAN_DEPTH * sinAzimuth) / 2.0);
        }

        void OnActiveSceneChanged(Scene from, Scene to)
        {
            // Godot frees the scene's players with the scene: its 3D sounds stop.
            foreach (var v in voices3D)
                if (v.InUse)
                    Release(v);
            StepAside();
            EnterScene(to.name);
        }

        /// <summary>
        /// The AudioListener on "Ears" is the app's one; where a scene brings its own, this one steps aside (Unity
        /// warns at two). Every source here is 2D, so either one hears the same.
        /// </summary>
        void StepAside()
        {
            if (ears == null)
                return;
            bool other = false;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                if (l != ears && l.enabled)
                    other = true;
            ears.enabled = !other;
        }

        // ------------------------------------------------------------------------------------ music and ambience

        /// <summary>audio.gd play_music(): fades in from -40 dB over 1.2 s; the same sound already playing goes on.</summary>
        public void PlayMusic(string soundName, double volumeDb = -3.0)
        {
            var s = Stream(soundName);
            musicWanted = s != null;
            if (s == null)
            {
                music.Stop();
                return;
            }
            if (music.clip == s && IsPlaying(music))
                return;
            music.clip = s;
            music.loop = Looping(soundName);
            _music_db = volumeDb;
            musicVolumeDb = FADE_FROM_DB;
            music.Play();
            MusicTo(volumeDb + _ducked_db, MUSIC_FADE_S);
            ApplyMusic();
        }

        public void StopMusic()
        {
            musicWanted = false;
            music.Stop();
        }

        /// <summary>
        /// audio.gd duck_music(): "The music lowered by `db` (negative; 0 brings it back): the lobby's search
        /// ducks it 6 dB. Always from the music's own volume, whatever fade was running: a duck during the
        /// fade-in, or two ducks in a row, end where they should."
        /// </summary>
        public void DuckMusic(double db)
        {
            if (Math.Abs(db - _ducked_db) < 0.01)
                return;
            _ducked_db = db;
            MusicTo(_music_db + db, DUCK_FADE_S);
        }

        void MusicTo(double db, double seconds)
        {
            musicFade = new DbFade(musicVolumeDb, db, seconds);
        }

        /// <summary>audio.gd play_ambience(): bus SFX, fades in from -40 dB over 1.5 s.</summary>
        public void PlayAmbience(string soundName, double volumeDb = -10.0)
        {
            var s = Stream(soundName);
            if (s == null)
                return;
            ambienceWanted = true;
            ambience.clip = s;
            ambience.loop = Looping(soundName);
            ambienceVolumeDb = FADE_FROM_DB;
            ambience.Play();
            ambienceFade = new DbFade(ambienceVolumeDb, volumeDb, AMBIENCE_FADE_S);
            ApplyAmbience();
        }

        public void StopAmbience()
        {
            ambienceWanted = false;
            ambience.Stop();
        }

        /// <summary>
        /// Lane sp-mobile (no Godot source: Godot's audio server moves its output to a new device by itself): the
        /// phone's audio device changed (a headset in or out, Bluetooth on or off: AudioSettings.OnAudioConfigurationChanged
        /// with a new device; App's PhoneHost calls it). Unity's audio starts again on the new device with its sources
        /// stopped, so the looping music and ambience the game asked for and did not stop play again, at their volume now
        /// (a one-shot sound is not repeated). It keeps the data of the sounds that are files, not that of clips made by
        /// code: the stereo copies are silent from then on, so they are made anew, a match's at once. Returns how many went
        /// on again.
        /// </summary>
        public int RouteChanged()
        {
            if (!built)
                return 0;
            ForgetCopies();
            if (inMatch)
                ReadyForMatch();
            int again = 0;
            if (musicWanted && music != null && music.clip != null && music.loop && !IsPlaying(music))
            {
                music.Play();
                ApplyMusic();
                again++;
            }
            if (ambienceWanted && ambience != null && ambience.clip != null && ambience.loop && !IsPlaying(ambience))
            {
                ambience.Play();
                ApplyAmbience();
                again++;
            }
            return again;
        }

        /// <summary>The music player's volume_db now (the fade and the duck in it).</summary>
        public double MusicVolumeDb => musicVolumeDb;

        /// <summary>The ambience player's volume_db now.</summary>
        public double AmbienceVolumeDb => ambienceVolumeDb;

        void ApplyMusic() => Out2D(music, DbToLinear(musicVolumeDb) * busMusic * busMaster);

        void ApplyAmbience() => Out2D(ambience, DbToLinear(ambienceVolumeDb) * busSfx * busMaster);

        // ------------------------------------------------------------------------------------------------ buses

        /// <summary>
        /// game.gd apply_settings' buses: Master at 100 (no master volume since settings version 6: one each for
        /// effects, music, voice), Music vol_music, SFX vol_sfx, Voice vol_voice. A setting that is not there
        /// leaves its bus as it is.
        /// </summary>
        public void ApplySettings(GDict settings)
        {
            SetBus(MASTER, 100);
            SetBusFrom(settings, MUSIC, "vol_music");
            SetBusFrom(settings, SFX, "vol_sfx");
            SetBusFrom(settings, VOICE, "vol_voice");
        }

        void SetBusFrom(GDict settings, string bus, string key)
        {
            object v = settings?.Get(key);
            if (GV.IsNum(v))
                SetBus(bus, GV.Float(v));
        }

        /// <summary>
        /// game.gd _set_bus(): the bus at `percent` of full (0 to 100, clamped), muted at 0.1% or less; an unknown
        /// bus is left alone. Every sound on it changes at once.
        /// </summary>
        public void SetBus(string busName, double percent)
        {
            double gain = BusGainFor(percent);
            switch (busName)
            {
                case MASTER: busMaster = gain; break;
                case MUSIC: busMusic = gain; break;
                case SFX: busSfx = gain; break;
                case VOICE: busVoice = gain; break;
                default: return;
            }
            Reapply();
        }

        /// <summary>
        /// _set_bus's gain: lin = clampf(percent / 100, 0, 1); muted when lin &lt;= 0.001, else
        /// db_to_linear(linear_to_db(maxf(lin, 0.001))).
        /// </summary>
        public static double BusGainFor(double percent)
        {
            double lin = percent / 100.0;
            lin = lin < 0.0 ? 0.0 : (lin > 1.0 ? 1.0 : lin);     // Godot's CLAMP
            if (lin <= 0.001)
                return 0.0;                                      // set_bus_mute
            return DbToLinear(LinearToDb(lin > 0.001 ? lin : 0.001));   // Godot's MAX (a NaN gives 0.001)
        }

        /// <summary>
        /// A bus's gain now (0 when muted): what the relay lane's voice playback multiplies by for "Voice".
        /// Master's is in it for the others: Music, SFX and Voice are sent to Master.
        /// </summary>
        public double BusGain(string busName)
        {
            switch (busName)
            {
                case MASTER: return busMaster;
                case MUSIC: return busMusic * busMaster;
                case SFX: return busSfx * busMaster;
                case VOICE: return busVoice * busMaster;
                default: return 0.0;
            }
        }

        void Reapply()
        {
            for (int i = 0; i < players.Length; i++)
                if (players[i].clip != null)
                    Out2D(players[i], playerGain[i] * busSfx * busMaster);
            ApplyMusic();
            ApplyAmbience();
            var ears = Ears();
            foreach (var v in voices3D)
                if (v.InUse)
                    Hear(v, ears);
        }

        // ------------------------------------------------------------------------------------------------ frames

        void LateUpdate() => Tick(Time.unscaledDeltaTime);

        /// <summary>
        /// One frame (LateUpdate; tests call it): the music and ambience fades (real time, as the PLAN's Pump: the
        /// Audio autoload runs while the game is paused; Godot's tweens would also slow with Engine.time_scale, in
        /// the arena's second of slow motion at the end: not ported), and each 3D sound heard from where the
        /// camera is now, freed once it has finished (a looping one plays until its caller frees it).
        /// </summary>
        public void Tick(double delta)
        {
            if (musicFade.Running)
            {
                musicVolumeDb = musicFade.Step(delta);
                ApplyMusic();
            }
            if (ambienceFade.Running)
            {
                ambienceVolumeDb = ambienceFade.Step(delta);
                ApplyAmbience();
            }
            Transform ears = null;
            bool earsFound = false;
            for (int i = 0; i < voices3D.Count; i++)
            {
                var v = voices3D[i];
                if (!v.InUse)
                    continue;
                if (v.FadeS > 0.0)
                    v.FadeLeft -= delta;
                if ((!v.Source.loop && !IsPlaying(v.Source)) || (v.FadeS > 0.0 && v.FadeLeft <= 0.0))
                {
                    Release(v);
                    continue;
                }
                if (!earsFound)
                {
                    ears = Ears();
                    earsFound = true;
                }
                Hear(v, ears);
            }
        }

        // ------------------------------------------------------------------------------------- the SFX bus peak
        // [sp-voice] net_voice.gd out_loud(): "Whether this phone's own sound (the game's SFX, the players' Voice)
        // peaks loud now." The voice gate opens harder (GATE_LOUD) for ECHO_MS after the SFX or Voice bus peaks above
        // OUT_LOUD_DB, so the phone's own gunshots do not open it. UnityVoiceIo hears the Voice bus (its players'
        // peaks); the SFX bus is here.

        /// <summary>One of Godot's mix steps (AudioServer's buffer_size): a bus's peak is its last step's.</summary>
        public const int PEAK_FRAMES = 512;
        /// <summary>
        /// The most clip frames per output frame SfxPeak follows (a sound's pitch times its clip's rate over the
        /// output's: about 0.92 at pitch 1); a faster sound is read at this, its step's last part.
        /// </summary>
        public const double PEAK_MAX_STEP = 4.0;
        /// <summary>The output's rate when Unity gives none (UnityVoiceIo's FALLBACK_RATE).</summary>
        public const int PEAK_FALLBACK_RATE = 44100;

        /// <summary>
        /// Where a source plays now in its clip, in frames (AudioSource.timeSamples): its part of SfxPeak's step ends
        /// there. Tests only may stand in for it (EditMode plays no sound); put DefaultPlayedTo back after.
        /// </summary>
        public static Func<AudioSource, int> PlayedTo = DefaultPlayedTo;
        public static int DefaultPlayedTo(AudioSource s) => s != null ? s.timeSamples : 0;

        /// <summary>
        /// The output's rate (AudioSettings.outputSampleRate: Godot's mix rate). Tests only may stand in for it; put
        /// DefaultOutputRate back after.
        /// </summary>
        public static Func<int> OutputRate = DefaultOutputRate;
        public static int DefaultOutputRate() => AudioSettings.outputSampleRate;

        readonly float[] stepLeft = new float[PEAK_FRAMES];      // the step SfxPeak mixes, left and right
        readonly float[] stepRight = new float[PEAK_FRAMES];
        float[] lastFrames;                                      // a sound's last frames as GetData gives them (made once)
        HashSet<AudioClip> unreadable;                           // clips GetData refused (it says why, once each)

        /// <summary>
        /// net_voice.gd out_loud()'s "SFX" bus: the louder channel's peak (linear) over the bus's last mix step, as
        /// AudioServer.get_bus_peak_volume_left_db / _right_db give it before linear_to_db (UnityVoiceIo adds Godot's
        /// AUDIO_PEAK_OFFSET): after the SFX bus's volume and before Master's (Godot measures a bus where it applies
        /// its volume, then sends it on). The step is mixed here, Godot's way, from the PEAK_FRAMES output frames each
        /// sound on the bus played last: the 14 players at their volume (a mono clip in both channels, as Godot's
        /// AudioStreamPlayer gives it), the ambience at its fade, and each 3D sound at its gain and pan from where the
        /// camera is now. The music is on bus Music: not here. A sound's frames are its clip's just before where it
        /// plays now (PlayedTo), at its pitch and its clip's rate over the output's; a sound that started within the
        /// step was silent before it (a looping one's come round from its clip's end). 0 when nothing plays.
        /// UnityVoiceIo.SfxPeak (Register sets it): NetVoice asks every frame while the microphone runs, on the main
        /// thread (App's Pump; AudioClip.GetData). Allocates nothing after its first call.
        /// </summary>
        public double SfxPeak()
        {
            Array.Clear(stepLeft, 0, PEAK_FRAMES);
            Array.Clear(stepRight, 0, PEAK_FRAMES);
            if (!built || !(busSfx > 0.0))
                return 0.0;                                      // (a muted bus peaks at nothing)
            int rate = OutputRate != null ? OutputRate() : 0;
            if (rate <= 0)
                rate = PEAK_FALLBACK_RATE;
            bool any = false;
            for (int i = 0; i < players.Length; i++)
            {
                double gain = playerGain[i] * busSfx;
                any |= MixLastStep(players[i], gain, gain, rate);
            }
            double fade = DbToLinear(ambienceVolumeDb) * busSfx;
            any |= MixLastStep(ambience, fade, fade, rate);
            Transform ears = null;
            bool earsFound = false;
            for (int i = 0; i < voices3D.Count; i++)
            {
                var v = voices3D[i];
                if (!v.InUse || !IsPlaying(v.Source))
                    continue;
                if (!earsFound)
                {
                    ears = Ears();
                    earsFound = true;
                }
                if (!Placed(v, ears, out double gain, out double sinAzimuth))
                    continue;                                    // (no camera: Godot mixes no 3D sound)
                Pan3D(sinAzimuth, out double left, out double right);
                any |= MixLastStep(v.Source, gain * busSfx * left, gain * busSfx * right, rate);
            }
            if (!any)
                return 0.0;
            float top = 0f;
            for (int j = 0; j < PEAK_FRAMES; j++)
            {
                float l = Math.Abs(stepLeft[j]), r = Math.Abs(stepRight[j]);
                if (l > top)
                    top = l;
                if (r > top)
                    top = r;
            }
            return top;
        }

        /// <summary>
        /// Adds what `s` played over the last step to the one SfxPeak mixes: its clip's first channel at `left`, its
        /// last at `right` (a mono clip in both). An output frame takes the clip's frame nearest before it. False when
        /// it adds nothing (not playing, no clip, nothing played yet, or a clip GetData refuses).
        /// </summary>
        bool MixLastStep(AudioSource s, double left, double right, int rate)
        {
            if (!(left > 0.0) && !(right > 0.0))
                return false;
            if (s == null || !IsPlaying(s))
                return false;
            AudioClip clip = s.clip;
            if (clip == null)
                return false;
            int channels = clip.channels, length = clip.samples, frequency = clip.frequency;
            double pitch = s.pitch;
            if (channels < 1 || channels > 2 || length <= 0 || frequency <= 0 || !(pitch > 0.0))
                return false;
            if (unreadable != null && unreadable.Contains(clip))
                return false;                                    // (Stream loaded its data: a refusal stays one)
            double step = pitch * frequency / rate;              // clip frames per output frame
            if (step > PEAK_MAX_STEP)
                step = PEAK_MAX_STEP;
            int want = (int)Math.Ceiling(PEAK_FRAMES * step);    // the step's clip frames: [at - want, at)
            if (lastFrames == null)
                lastFrames = new float[2 * (int)Math.Ceiling(PEAK_FRAMES * PEAK_MAX_STEP)];
            int at = PlayedTo != null ? PlayedTo(s) : 0;
            if (at < 0)
                at = 0;
            if (at > length)
                at = length;
            int lead;                                            // the step's frames before the sound began
            bool read;
            if (s.loop)
            {
                if (want > length)
                    want = length;                               // (a clip shorter than a step: once round)
                lead = 0;
                int fromEnd = want - at;
                if (fromEnd > 0)
                    read = clip.GetData(new Span<float>(lastFrames, 0, fromEnd * channels), length - fromEnd)
                           && (at == 0 || clip.GetData(new Span<float>(lastFrames, fromEnd * channels, at * channels), 0));
                else
                    read = clip.GetData(new Span<float>(lastFrames, 0, want * channels), at - want);
            }
            else
            {
                int played = Math.Min(at, want);
                if (played <= 0)
                    return false;                                // (nothing played yet)
                lead = want - played;
                read = clip.GetData(new Span<float>(lastFrames, 0, played * channels), at - played);
            }
            if (!read)
            {
                (unreadable ??= new HashSet<AudioClip>()).Add(clip);
                return false;
            }
            float l = (float)left, r = (float)right;
            int last = channels - 1;
            for (int j = 0; j < PEAK_FRAMES; j++)
            {
                int k = want - (int)Math.Ceiling((PEAK_FRAMES - j) * step) - lead;
                if (k < 0)
                    continue;                                    // (before it began)
                int b = k * channels;
                stepLeft[j] += lastFrames[b] * l;
                stepRight[j] += lastFrames[b + last] * r;
            }
            return true;
        }

        /// <summary>The voice gate stops asking this Audio for its peak (Shutdown: it is going).</summary>
        void LetGoOfTheGate()
        {
            Func<double> gate = WolfArena.Net.UnityVoiceIo.SfxPeak;
            if (gate != null && ReferenceEquals(gate.Target, this))
                WolfArena.Net.UnityVoiceIo.SfxPeak = null;
        }

        // ------------------------------------------------------------------------------------------- Godot math
        // Math::db_to_linear and Math::linear_to_db with their constants (core/math/math_funcs.h), ported from the
        // Godot Engine (MIT; its notice: Gain3D above).

        /// <summary>Godot's db_to_linear: exp(db * 0.11512925464970228420089957273422).</summary>
        public static double DbToLinear(double db) => Math.Exp(db * 0.11512925464970228420089957273422);

        /// <summary>Godot's linear_to_db: log(linear) * 8.6858896380650365530225783783321.</summary>
        public static double LinearToDb(double linear) => Math.Log(linear) * 8.6858896380650365530225783783321;

        /// <summary>The 14 players (tests read them).</summary>
        public IReadOnlyList<AudioSource> Players => players;
        public AudioSource MusicPlayer => music;
        public AudioSource AmbiencePlayer => ambience;
        /// <summary>The app's AudioListener (on the child "Ears", alone with whatever hears the mix).</summary>
        public AudioListener Ears3D => ears;

        /// <summary>The source a 3D sound plays on while it plays (tests read it); null once freed.</summary>
        public AudioSource SourceOf(Sound3D sound)
            => sound.Owner == this && Holds(sound.Index, sound.Serial) ? voices3D[sound.Index].Source : null;

        sealed class Voice3D
        {
            public AudioSource Source;
            public bool InUse;
            public int Serial;
            public Vector3 Position;      // Unity space
            public double VolumeDb;
            public double MaxDistance;
            public double FadeS, FadeLeft;       // (Fade3D: over how long it goes quiet, and what is left of it; 0: it does not)
            public bool TwoChannels;      // its clip is stereo (the stereo copy of a loud sound): Hear's balance law
        }

        /// <summary>
        /// Godot's Tween on a volume_db (tween_property, TRANS_LINEAR): from the value at its start to `to`, in
        /// equal dB steps over `seconds`, ending exactly on `to`.
        /// </summary>
        struct DbFade
        {
            readonly double from, to, seconds;
            double t;
            public bool Running;

            public DbFade(double from, double to, double seconds)
            {
                this.from = from;
                this.to = to;
                this.seconds = seconds;
                t = 0.0;
                Running = true;
            }

            public double Step(double delta)
            {
                t += delta;
                if (t >= seconds || seconds <= 0.0)
                {
                    Running = false;
                    return to;
                }
                return from + (to - from) * (t / seconds);
            }
        }
    }

    /// <summary>
    /// The player play_at returned (fighter.gd keeps the heal loop's to stop it): Valid while it plays
    /// (is_instance_valid), QueueFree stops and frees it. Default (no sound) is never valid.
    /// </summary>
    public readonly struct Sound3D
    {
        internal readonly Audio Owner;
        internal readonly int Index;
        internal readonly int Serial;

        internal Sound3D(Audio owner, int index, int serial)
        {
            Owner = owner;
            Index = index;
            Serial = serial;
        }

        public bool Valid => Owner != null && Owner.Holds(Index, Serial);

        public void QueueFree()
        {
            if (Owner != null)
                Owner.Free3D(Index, Serial);
        }

        /// <summary>It goes quiet over `seconds` and ends (Unity only: a reload that is done before its sound).</summary>
        public void FadeOut(double seconds)
        {
            if (Owner != null)
                Owner.Fade3D(Index, Serial, seconds);
        }

        /// <summary>It goes on at another place (Unity only: a reload in a runner's hands).</summary>
        public void MoveTo(GVec3 godotPos)
        {
            if (Owner != null)
                Owner.Move3D(Index, Serial, godotPos);
        }
    }
}
