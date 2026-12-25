// The lobby's people live (not in Godot): the player's man and the friends beside him have the game's own emotes among their acts
// (CharacterClips.MakesEmotes: what begins, and when, is its rule), one after the other (ActTurns), so that a row never moves all at
// once. A friend who comes waves as soon as he stands there, and the player's man looks at him. What a man does by himself ends when
// a page opens or the player turns him; an emote the player picked goes on. Allocates nothing.
using System;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;

namespace WolfArena.App
{
    public sealed partial class LobbyStage
    {
        /// <summary>A friend waves so long after he has come (s), and so long the player's man looks at him (s).</summary>
        public const float GREETS_AFTER = 0.35f, GREET_LOOK = 1.2f;

        /// <summary>The acts of all who stand here, one after the other.</summary>
        public ActTurns Turns { get; } = new ActTurns();

        /// <summary>Each frame.</summary>
        public void StepActs(float delta)
        {
            Turns.Step(delta);
            FadePlate(delta);
            StepFront(delta);
            Live(Hero);
            foreach (var kv in members)
            {
                Member m = kv.Value;
                Live(m.Model);
                if (!(m.Greets > 0f) || (m.Greets -= delta) > 0f)
                    continue;
                m.Greets = 0f;
                if (m.Model is CharacterModel friend && friend != null)
                    friend.Playback.Make(Emotes.Wave);
            }
        }

        // what his rule has begun or ended goes to his body
        void Live(ICharacterModel who)
        {
            if (!(who is CharacterModel m) || m == null)
                return;
            CharacterClips p = m.Playback;
            p.MakesEmotes = true;
            p.Turns = Turns;
            bool his = m.EmotesBegun == p.EmoteMark;
            if (p.TakeEmoteEnd() && his)
                m.EndEmote();
            p.Busy = m.Emote != Emotes.None && !his;
            int e = p.TakeEmote();
            if (e == Emotes.None)
                return;
            if (m.PlayEmote(e))
                p.EmoteMark = m.EmotesBegun;
            else
                p.CutAct();
        }

        /// <summary>The plate he stands on is so much brighter when EQUIP took what he shows, and falls back in so long (s).</summary>
        public const float PLATE_GLOW = 0.3f, PLATE_FADES_S = 0.5f;

        static readonly int plateColour = Shader.PropertyToID("_BaseColor");
        float plateFor = -1f;           // since it got brighter (s), below 0: it is as ever
        Color plateWas;

        public void BrightenPlate()
        {
            if (plateMat == null || !plateMat.HasProperty(plateColour))
                return;
            if (plateFor < 0f)
                plateWas = plateMat.GetColor(plateColour);
            plateFor = 0f;
            FadePlate(0f);
        }

        void FadePlate(float delta)
        {
            if (plateFor < 0f || plateMat == null)
                return;
            plateFor += delta;
            float more = PLATE_GLOW * Mathf.Max(0f, 1f - plateFor / PLATE_FADES_S);
            plateMat.SetColor(plateColour, new Color(plateWas.r * (1f + more), plateWas.g * (1f + more), plateWas.b * (1f + more), plateWas.a));
            if (more == 0f)
                plateFor = -1f;
        }

        /// <summary>What the player's man does by himself ends now.</summary>
        public void EndOwnAct() => (Hero as CharacterModel)?.Playback.CutAct();

        // a friend has come: his wave is on its way, and the player's man turns his head to him at once
        void Greet(Member m)
        {
            m.Greets = GREETS_AFTER;
            if (Hero is CharacterModel me && me != null && heroHolder != null)
                me.Playback.LookTo(SideOf(heroHolder, m.Holder.position), GREET_LOOK);
        }

        // where `there` is from how a man stands (rad about up, + = to his left)
        static double SideOf(Transform man, Vector3 there)
        {
            Vector3 way = there - man.position;
            way.y = 0f;
            return way.sqrMagnitude < 1e-6f ? 0.0 : -Vector3.SignedAngle(man.forward, way, Vector3.up) * Mathf.Deg2Rad;
        }

        /// <summary>How he stands by himself in this outfit: with an aura behind him STAND TALL instead of at ease, for its outline is
        /// drawn round that pose (LobbyAura).</summary>
        public static string PoseIn(string clip, string bundle) =>
            string.Equals(clip, CharacterClips.EASY, StringComparison.Ordinal) && CharacterBundles.HasAura(bundle) ? CharacterClips.STANCE : clip;
    }
}
