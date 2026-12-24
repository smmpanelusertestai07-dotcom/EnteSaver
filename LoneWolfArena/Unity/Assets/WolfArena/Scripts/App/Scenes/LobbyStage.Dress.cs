// Wardrobe lane (STEP 2): lobby.gd _dress_stage on main (63d87e2): what stands round the hero for the outfit he wears (the
// aura of an outfit with one, lobby_aura.gd: Game/World/LobbyAura.cs, and the stage's colours with it) and _apply_quality's
// aura.set_quality (LobbyAuraQuality). Unity only: what an outfit of this game's own does there, its entrance and its rest
// (Game/World/LookFx.cs). The stage's camera is LobbyStage.Wardrobe.cs's.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using WolfArena.Game.World;
using WolfArena.Save;
using WolfArena.UI;

namespace WolfArena.App
{
    public sealed partial class LobbyStage : ILookStage
    {
        // ---------------------------------------------------------------- the aura (lobby.gd _dress_stage)

        /// <summary>lobby.gd aura: the aura of the outfit the hero wears (LobbyAura, on his model; made the first time
        /// one is worn, null before).</summary>
        public LobbyAura Aura { get; private set; }

        /// <summary>The podium's glowing edge and its light pool (lobby.gd podium_edge, podium_pool; null: not built).</summary>
        public MeshRenderer PodiumEdge => FindPodium() ? podiumEdge : null;
        public MeshRenderer PodiumPool => FindPodium() ? podiumPool : null;

        MeshRenderer podiumEdge, podiumPool;
        bool podiumFound;

        /// <summary>What an outfit of this game's own does round the hero, its entrance and its rest (LookFx; made the first time one
        /// is worn that does something, null before). A tap or a drag on him cuts an entrance: Fx?.Cut().</summary>
        public LookFx Fx { get; private set; }

        static bool opened;             // a lobby's hero has been dressed since the app started
        string dressed;                 // the outfit of the last DressStage, null before the first

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void NobodyDressedYet() => opened = false;

        /// <summary>model.bundle: the outfit the hero wears (null: no hero; the capsule standing in keeps the id it was
        /// given).</summary>
        public string HeroBundle()
        {
            if (Hero == null)
                return null;
            if (Hero is CharacterModel m)
                return m != null ? m.Bundle : null;
            if (Hero is CapsuleHero c)
                return c.Bundle;
            return "";
        }

        /// <summary>
        /// lobby.gd _dress_stage (at the lobby's start after the hero's play_lobby, LobbyHooks.WearAura, and after each
        /// wear): an outfit with an aura (CharacterBundles.HasAura of the outfit the hero wears; an unknown one is
        /// ROOKIE's, without) gets it behind the hero, made once on his model with the settings' graphics level and
        /// VISUAL EFFECTS (followed from then on: LobbyAuraQuality) and the line-up's wolf, then shown or hidden; the
        /// podium's edge and light pool and the warm rim light (RimLight2) take its cyan (LobbyAura.EDGE_COLOR,
        /// POOL_COLOR, RIM_COLOR), or the stage's own (PODIUM_EDGE, PODIUM_POOL, RIM2_COLOR).
        /// </summary>
        public void DressStage()
        {
            string worn = HeroBundle();
            bool on = worn != null && CharacterBundles.HasAura(worn);
            LookInfo look = worn != null ? Looks.Of(worn) : null;
            bool ours = look != null && LookFx.ShowOf(look.Effect) != null;
            if (!ours && Fx != null)
                Fx.Wear(look, false);       // (it gives the stage its light back)
            if (on && Aura == null)
            {
                var model = Hero as CharacterModel;
                Aura = LobbyAura.Create(Hero.Root.transform, model != null ? model.Playback : null);
                Aura.SetQuality(AuraGraphics(), AuraEffects());
                Aura.SetLineup(lineupOn);   // (lobby._lineup_on: the wolf beside the hero while the row stands)
                LobbyAuraQuality.Follow(Aura);
            }
            if (Aura != null)
                Aura.SetShown(on);
            bool again = string.Equals(dressed, worn, StringComparison.Ordinal), plays = dressed == null ? !opened : !again;
            if (!ours || Fx == null || !again)
            {
                if (FindPodium())
                {
                    Tint(podiumEdge, on ? LobbyAura.EDGE_COLOR : PODIUM_EDGE);
                    Tint(podiumPool, on ? LobbyAura.POOL_COLOR : PODIUM_POOL);
                }
                var rim2 = RimLight2();
                if (rim2 != null)
                    rim2.color = on ? LobbyAura.RIM_COLOR : RIM2_COLOR;
            }
            if (ours && !(again && Fx != null))
                DressOurs(look, plays);
            if (worn != null)
            {
                dressed = worn;
                opened = true;
            }
        }

        /// <summary>(Unity only) A tap or a drag on him: an entrance that still plays is over at once.</summary>
        public void CutEntrance()
        {
            if (Fx != null)
                Fx.Cut();
        }

        // (Unity only) the light and the entrance of an outfit of this game's own (LookFx), from the stage's own light. An entrance
        // plays for an outfit that was not on him before, and when the app's first lobby opens; never for a lobby come back to
        void DressOurs(LookInfo look, bool plays)
        {
            if (Fx == null)
            {
                Fx = LookFx.Create(this, Root.transform, Hero.Root.transform, Hero as CharacterModel, podiumEdge, podiumPool, RimLight2());
                Fx.SetQuality(AuraGraphics(), AuraEffects());
                LobbyAuraQuality.Follow(Fx);
            }
            Fx.Wear(look, plays);
        }

        /// <summary>lobby.gd _apply_quality's g: the settings' graphics level within STAGE_QUALITY's (0 LOW .. 3).</summary>
        public static int AuraGraphics() =>
            Mathf.Clamp((int)GV.Int(Game.Arena.Setting("graphics")), 0, LobbyEntry.STAGE_SCALE_3D.Count - 1);

        /// <summary>Game.settings.visual_effects.</summary>
        public static bool AuraEffects() => GV.Truthy(Game.Arena.Setting("visual_effects"));

        /// <summary>RimLight2 (Lights' third), null before the lights are built.</summary>
        public Light RimLight2()
        {
            if (Lights == null)
                return null;
            foreach (var l in Lights)
                if (l != null && string.Equals(l.name, "RimLight2", StringComparison.Ordinal))
                    return l;
            return null;
        }

        // the podium's edge and pool (BuildPodium's "PodiumEdge" and "PodiumPool"), found once
        bool FindPodium()
        {
            if (podiumFound)
                return true;
            if (Root == null)
                return false;
            podiumFound = true;
            foreach (var r in Root.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (string.Equals(r.name, "PodiumEdge", StringComparison.Ordinal))
                    podiumEdge = r;
                else if (string.Equals(r.name, "PodiumPool", StringComparison.Ordinal))
                    podiumPool = r;
            }
            return true;
        }

        // albedo_color as written (sRGB: MapMaterials.Standard's _BaseColor)
        static void Tint(MeshRenderer r, Color c)
        {
            if (r != null && r.sharedMaterial != null)
                r.sharedMaterial.SetVector("_BaseColor", new Vector4(c.r, c.g, c.b, c.a));
        }
    }

    /// <summary>
    /// lobby.gd _apply_quality's aura.set_quality(g, visual_effects) on settings_changed: the aura, and what our own outfits
    /// do (LookFx), follow the graphics level and VISUAL EFFECTS while they live (LobbyStage.DressStage puts it on them;
    /// LobbyStage.SetQuality, the lobby lane's, does the stage's other parts). Nothing per frame.
    /// </summary>
    public sealed class LobbyAuraQuality : MonoBehaviour
    {
        GameState game;
        LobbyAura aura;
        LookFx fx;

        /// <summary>The aura follows the GameState's settings (none registered: it keeps the quality it was made with).</summary>
        public static void Follow(LobbyAura a)
        {
            if (a != null && On(a.gameObject) is LobbyAuraQuality q)
                q.aura = a;
        }

        /// <summary>The same for what an outfit of our own does.</summary>
        public static void Follow(LookFx f)
        {
            if (f != null && On(f.gameObject) is LobbyAuraQuality q)
                q.fx = f;
        }

        static LobbyAuraQuality On(GameObject o)
        {
            if (!Services.TryGet<GameState>(out var g))
                return null;
            var f = o.AddComponent<LobbyAuraQuality>();
            f.game = g;
            g.SettingsChanged += f.Apply;
            return f;
        }

        void Apply()
        {
            if (aura != null)
                aura.SetQuality(LobbyStage.AuraGraphics(), LobbyStage.AuraEffects());
            if (fx != null)
                fx.SetQuality(LobbyStage.AuraGraphics(), LobbyStage.AuraEffects());
        }

        /// <summary>No longer follows (OnDestroy; an edit-mode caller calls it before DestroyImmediate).</summary>
        public void Stop()
        {
            if (game != null)
                game.SettingsChanged -= Apply;
            game = null;
        }

        void OnDestroy() => Stop();
    }
}
