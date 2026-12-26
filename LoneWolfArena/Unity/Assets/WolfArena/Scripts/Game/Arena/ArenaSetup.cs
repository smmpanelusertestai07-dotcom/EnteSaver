using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules;
using WolfArena.Game.World;
using WolfArena.Save;

namespace WolfArena.Game
{
    /// <summary>
    /// The one set-up of a match, offline (Arena) and online (OnlineArenaView): what arena.gd's _ready does to the game
    /// around the match once its map stands, and what its _exit_tree undoes. team_arena_net.gd extends arena.gd, so in
    /// Godot both matches run the same lines; here both run this class, so a step added for the one is there for the other.
    ///
    /// Begin: apply_graphics once, then on every Game.settings_changed, the menu's music out and the hall's sound in
    /// (Audio.stop_music, Audio.play_ambience("match_ambience", -16)), then the minimap's picture once (ArenaMinimap). Apply
    /// is apply_graphics itself. Leave (the match's OnDestroy) takes it all back: the hall's sound out, the settings
    /// followed no more, the frame-rate governor gone, the 3D scale the scene before drew with (each scene then sets its own
    /// as it opens), the effects as they were, the minimap's picture freed.
    /// </summary>
    public sealed class ArenaSetup
    {
        /// <summary>arena.gd _ready: the hall's sound under the whole match, and its volume in dB.</summary>
        public const string AMBIENCE = "match_ambience";
        public const double AMBIENCE_DB = -16.0;

        readonly MonoBehaviour match;
        readonly IMapBuilder map;
        readonly Action always;
        readonly Action<int> onLevel;
        readonly Func<IHud> hud;
        GameState watched;                          // whose settings_changed the match follows
        (int level, bool effects)? on;              // _graphics_on: the graphics level and the visual effects last set up
        float scaleBefore = float.NaN;              // the 3D scale of the scene before (NaN: not changed yet)
        (bool lights, double share)? effectsBefore; // Effects' lights and share of particles before the match
        bool begun;
        Texture2D minimap;                          // minimap_texture

        /// <summary>
        /// The set-up of the match `match` on `map` (built). `always`: what apply_graphics does on every call (the HUD's
        /// layout again, the outlines); `onLevel`: what else hangs on the graphics level 0..3 when that or the visual
        /// effects changed (the outfits' glow); `hud`: the match's HUD now, which says when the level goes down by itself.
        /// Each may be null.
        /// </summary>
        public ArenaSetup(MonoBehaviour match, IMapBuilder map, Action always = null, Action<int> onLevel = null, Func<IHud> hud = null)
        {
            if (match == null)
                throw new ArgumentNullException(nameof(match));
            this.match = match;
            this.map = map ?? throw new ArgumentNullException(nameof(map));
            this.always = always;
            this.onLevel = onLevel;
            this.hud = hud;
        }

        /// <summary>minimap_texture: the picture of the floor plan; null until it is drawn (and without graphics).</summary>
        public Texture Minimap => minimap;

        /// <summary>arena.gd _ready, once per match (a second call does nothing: a match that connects again keeps its set-up).</summary>
        public void Begin()
        {
            if (begun)
                return;
            begun = true;
            Application.quitting += KeepScale;
            Apply();
            if (Services.TryGet<GameState>(out var game))
            {
                watched = game;
                game.SettingsChanged += Apply;                  // Game.settings_changed.connect(apply_graphics)
            }
            if (Services.TryGet<IAudio>(out var audio))
            {
                audio.StopMusic();
                audio.PlayAmbience(AMBIENCE, AMBIENCE_DB);
            }
            if (Application.isPlaying)                          // _render_minimap.call_deferred()
                match.StartCoroutine(ArenaMinimap.Draw(map.Root != null ? map.Root.transform : match.transform, map.MapRect, KeepMinimap));
        }

        void KeepMinimap(Texture2D image)
        {
            FreeMinimap();
            if (begun)
                minimap = image;
            else if (image != null)
                UnityEngine.Object.Destroy(image);              // (left before it was drawn)
        }

        void FreeMinimap()
        {
            if (minimap != null)
                UnityEngine.Object.Destroy(minimap);
            minimap = null;
        }

        /// <summary>
        /// arena.gd apply_graphics(): the graphics level and the visual effects on the match, as it starts and on
        /// Game.settings_changed. Every time `always`; the rest only when the level or the visual effects changed, so any
        /// other save (the gun pick's last_pick, the pause menu's sensitivity) leaves the frame-rate governor's lowered
        /// scale and its measurements alone: the level's Unity quality level (QualitySettings: LOW, MEDIUM, HIGH, EXTREME,
        /// each with its URP asset, which holds the level's MSAA, 2x from HIGH up as vp.msaa_3d), its main light's
        /// shadow map (the shadow atlas Godot sizes with directional_shadow_atlas_set_size; EXTREME's big one only on a phone
        /// that holds it: ArenaLookRules.SunShadowMap, GraphicsLevels.SunShadowMap), the level's 3D scale
        /// (ArenaLookRules.Scale3D: arena.gd's LEVEL_SCALE_3D as the viewport's float, and no more lines than the level's;
        /// GraphicsLevels.Scale3D) handed to PerfGovernor.Attach, the sun's
        /// shadows from MEDIUM up (sun.shadow_enabled = g >= 1: soft, as the map makes them), `onLevel` (the outfits' glow:
        /// set_glow(g >= 1)), the effects (Effects.configure: lights on shots and blasts on EXTREME with VISUAL EFFECTS
        /// on, half the sparks on LOW and half again with VISUAL EFFECTS off), then the map's quality (map.apply_quality:
        /// its look's level, the minor decoration, the small props' shadows). The environment's glow (glow_enabled from
        /// MEDIUM up) follows the look's level (MapLook.SetLevel, drawn by GlowPass), and a far body's LOD bias
        /// (update_detail) the setting, which each fighter's model reads for itself (CharacterModel.Detail.cs).
        /// </summary>
        public void Apply()
        {
            if (match == null)
            {
                // a match destroyed in the Editor's edit mode, which sends no OnDestroy: it follows the settings no more
                Unwatch();
                return;
            }
            // (EXTREME on a phone that does not hold it is HIGH in everything below)
            int g = ThisPhone.Draws((int)GV.Int(Arena.Setting("graphics")));
            always?.Invoke();
            bool effects = GV.Truthy(Arena.Setting("visual_effects"));
            if (on.HasValue && on.Value.level == g && on.Value.effects == effects)
                return;
            on = (g, effects);
            FrameMarks.Set(FrameMarks.Level);
            int level = ArenaLookRules.Level(g);
            // first: the level's URP asset (its MSAA) draws the match, and the switch undoes nothing set below
            QualitySettings.SetQualityLevel(level, true);
            ShaderWarmup.Made(level);                           // (from here on the match itself draws with its programs)
            GraphicsLevels.SunShadowMap = ArenaLookRules.SunShadowMap(level, ThisPhone.HoldsTheBigShadow());
            if (float.IsNaN(scaleBefore))
                scaleBefore = GraphicsLevels.Scale3D;
            GraphicsLevels.Scale3D = ArenaLookRules.Scale3D(level, GraphicsLevels.ShortSide());
            // lowers it while frames run long (and AUTO measures)
            PerfGovernor.Attach(match.gameObject, side => ArenaLookRules.Scale3D(level, side)).Say = Say;
            if (map.Sun != null)
                map.Sun.shadows = g >= 1 ? LightShadows.Soft : LightShadows.None;
            onLevel?.Invoke(g);
            effectsBefore ??= (Effects.LightsEnabled, Effects.ParticleShare);
            Effects.Configure(g, effects);
            map.ApplyQuality(g);
        }

        /// <summary>arena.gd _exit_tree's part of it: everything Begin and Apply changed around the match put back. Once.</summary>
        public void Leave()
        {
            if (!begun)
                return;
            begun = false;
            Application.quitting -= KeepScale;
            if (Services.TryGet<IAudio>(out var audio))
                audio.StopAmbience();
            Unwatch();
            Transform t = match.transform.Find("PerfGovernor");
            PerfGovernor governor = t != null ? t.GetComponent<PerfGovernor>() : null;
            if (governor != null)
            {
                governor.enabled = false;                       // (no frame more: it would set its own scale again)
                UnityEngine.Object.Destroy(governor.gameObject);
            }
            if (!float.IsNaN(scaleBefore))
                GraphicsLevels.Scale3D = scaleBefore;
            scaleBefore = float.NaN;
            GraphicsLevels.SunShadowMap = 0;                    // each asset's own again
            if (effectsBefore.HasValue)
                (Effects.LightsEnabled, Effects.ParticleShare) = effectsBefore.Value;
            effectsBefore = null;
            on = null;
            FreeMinimap();
        }

        // the graphics level goes down by itself between two rounds (PerfGovernor)
        void Say(string line, string why) =>
            hud?.Invoke()?.ShowCenter(line, (float)SlowPictures.SAY_S, Color.white, 48, why);

        // the game ends: the URP assets have their own render scales back by then (GraphicsLevels), nothing to put back
        void KeepScale() => scaleBefore = float.NaN;

        void Unwatch()
        {
            if (watched != null)
                watched.SettingsChanged -= Apply;
            watched = null;
        }
    }
}
