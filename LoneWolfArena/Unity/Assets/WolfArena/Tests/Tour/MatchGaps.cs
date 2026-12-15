// The qa lane (STEP 4): what MATCH LAB (MatchLab.cs, tests/match_lab.gd pin 0f78631), the frame costs of the outfits
// (PerfBodies.cs, tests/perf_bodies.gd pin f706aaf) and the lobby's bench (BenchLobby.cs, tests/bench_lobby.gd pin
// d979e41) need from the rest of the game (as TourGaps and LabGaps for the runs and AIM LAB): the team matches and their
// revives (squad), the fighters' signals, the heal and the arena's pick, the outfits and their bodies, and the lobby's
// dialogs. The tours lane (STEP 1) put main's members in the places of the stubs of the lanes main has (combat, chars,
// lobby); a member the game keeps to itself is reached by its name, as the Godot tests reach it (TourGaps.cs ByName).
// What main does not have yet is still a stub, named after its Godot counterpart and marked with the lane that brings
// it (TODO(integration) where no lane's plan has it): the integration pass puts the lane's member in its place (and
// deletes the stub). A stub that throws stops the run there with a SCRIPT ERROR naming the lane; where this base already
// holds the answer (the 1 v 1 knocks nobody down, revives nobody) it gives it.
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Core.Rules.Character;
using WolfArena.Game;
using LobbyScreen = WolfArena.UI.Lobby;

namespace WolfArena.Tour.Tests
{
    public static class MatchGaps
    {
        // ------------------------------------------------------------------ the team matches, TODO(squad)

        /// <summary>TeamArena.offline_match(size, mode, level): Game.team_match for an offline DUO (size 2) or SQUAD (4)
        /// against the bots of `level` ({"roster": [{"slot", "bundle", ...}], ...}). TODO(squad): the squad lane's team
        /// arena.</summary>
        public static GDict OfflineMatch(long size, string mode, long level) => throw Missing("squad", "TeamArena.offline_match()");

        /// <summary>[team_score[team], team_score[1 - team]]: the rounds of the side of `team` and of the other one.
        /// TODO(squad): the team arena's team_score.</summary>
        public static long[] TeamScore(Arena arena, int team) => throw Missing("squad", "the team arena's team_score");

        /// <summary>arena.slots: a team match's fighters by slot (the player's side first). TODO(squad).</summary>
        public static IReadOnlyList<IFighterView> Slots(Arena arena) => throw Missing("squad", "the team arena's slots");

        /// <summary>arena._on_weapon_picked(id): the player's pick in a team match (the bots pick theirs). TODO(squad).</summary>
        public static void OnWeaponPicked(Arena arena, string id) => throw Missing("squad", "the team arena's _on_weapon_picked()");

        /// <summary>arena.revive_candidate(p): the knocked teammate the player would revive now (null: none).
        /// TODO(squad).</summary>
        public static IFighterView ReviveCandidate(Arena arena, Player p) => throw Missing("squad", "the team arena's revive_candidate()");

        /// <summary>arena.start_revive(p, mate): the player starts reviving `mate` (false: it cannot now). TODO(squad).</summary>
        public static bool StartRevive(Arena arena, Player p, IFighterView mate) => throw Missing("squad", "the team arena's start_revive()");

        /// <summary>fighter.revived_by: who revives the knocked `f` (null: nobody). TODO(squad).</summary>
        public static IFighterView RevivedBy(IFighterView f) => throw Missing("squad", "Fighter.revived_by");

        /// <summary>f.stats.knocks: the fighters `f` knocked down; the 1 v 1 (team -1) knocks nobody down. TODO(squad):
        /// a team match's.</summary>
        public static long Knocks(IFighterView f) => f.Team < 0 ? 0 : throw Missing("squad", "Fighter.stats.knocks");

        /// <summary>f.stats.revives: the teammates `f` revived; none in the 1 v 1. TODO(squad): a team match's.</summary>
        public static long Revives(IFighterView f) => f.Team < 0 ? 0 : throw Missing("squad", "Fighter.stats.revives");

        /// <summary>f.knocked_down.connect(handler) (victim, killer, headshot): nobody is knocked down in the 1 v 1, so
        /// there is nothing to connect there. TODO(squad): a team match's fighter's signal.</summary>
        public static void ConnectKnockedDown(IFighterView f, Action<IFighterView, IFighterView, bool> handler)
        {
            if (f.Team >= 0)
                throw Missing("squad", "Fighter.knocked_down");
        }

        /// <summary>f.revived.connect(handler) (victim, by): nobody is revived in the 1 v 1. TODO(squad): a team match's
        /// fighter's signal.</summary>
        public static void ConnectRevived(IFighterView f, Action<IFighterView, IFighterView> handler)
        {
            if (f.Team >= 0)
                throw Missing("squad", "Fighter.revived");
        }

        // ------------------------------------------------------------------ the fighters and the pick

        /// <summary>f.died.connect(handler) (victim, killer, headshot): the fighter's Died event.</summary>
        public static void ConnectDied(IFighterView f, Action<IFighterView, IFighterView, bool> handler) =>
            TourGaps.Fighter(f).Died += (victim, killer, headshot) => handler(victim as IFighterView, killer as IFighterView, headshot);

        /// <summary>f.damaged.connect(handler) (amount, from_pos, headshot, attacker): the player's Damaged event; a bot's
        /// signal is the fighter's own (FighterBase's damaged, which only the player shows: by its name).</summary>
        public static void ConnectDamaged(IFighterView f, Action<float, Vector3, bool, IFighterView> handler)
        {
            if (f is IPlayerControls player)
            {
                player.Damaged += handler;
                return;
            }
            FighterBase fighter = TourGaps.Fighter(f);
            damagedField ??= ByName.Field(typeof(FighterBase), "damaged", typeof(Action<float, Vector3, bool, IFighterView>));
            var now = (Action<float, Vector3, bool, IFighterView>)damagedField.GetValue(fighter);
            damagedField.SetValue(fighter, now + handler);
        }

        static FieldInfo damagedField;

        /// <summary>p.cancel_heal(): a heal stopped before it is done.</summary>
        public static void CancelHeal(Player p) => p.CancelHeal();

        /// <summary>f.stats.healed: the HP `f` healed.</summary>
        public static double Healed(IFighterView f) => TourGaps.Fighter(f).Stats.Healed;

        /// <summary>arena._i_pick(): this round's pick is the player's (the 1 v 1 takes turns): the arena's own, private:
        /// by its name.</summary>
        public static bool IPick(Arena arena)
        {
            iPick ??= ByName.Method<Func<Arena, bool>>(typeof(Arena), "IPick");
            return iPick(arena);
        }

        static Func<Arena, bool> iPick;

        /// <summary>arena._bot_pick_t = t: the bot's pick after t s (-1: none): the arena's own, private: by its
        /// name.</summary>
        public static void SetBotPickT(Arena arena, double t)
        {
            botPickTField ??= ByName.Field(typeof(Arena), "botPickT", typeof(double));
            botPickTField.SetValue(arena, t);
        }

        static FieldInfo botPickTField;

        // ------------------------------------------------------------------ the outfits

        /// <summary>
        /// BundleBody.enabled = on: the outfits with a body of their own wear it (off: their pieces of the character).
        /// Main's outfits always wear their bodies (the chars lane left the switch out: the game never turns it off), so
        /// "on" is how they are. TODO(integration): "off" waits for the switch, which no lane's plan brings.
        /// </summary>
        public static void SetBodiesEnabled(bool on)
        {
            if (!on)
                throw NoLane("BundleBody.enabled = false (the outfits' bodies off)");
        }

        /// <summary>BundleBody.bot_bundles(level): the outfits the bots of a match started on graphics `level` wear
        /// (CharacterBundles.BotBundlesFor).</summary>
        public static IReadOnlyList<string> BotBundles(long level) => CharacterBundles.BotBundlesFor((int)level);

        /// <summary>BundleBody.BOT_BODIES_FROM: the graphics level from which a bot may wear a body.</summary>
        public static long BotBodiesFrom() => CharacterBundles.BOT_BODIES_FROM;

        /// <summary>BundleBody.key_of(bundle): the body an outfit has ("": none); the bodies are always on in main
        /// (SetBodiesEnabled), so the outfit's own (CharacterBundles.Body).</summary>
        public static string KeyOf(string bundle) => CharacterBundles.Body(bundle);

        /// <summary>f.model.bundle: the outfit the fighter wears.</summary>
        public static string ModelBundle(IFighterView f) => Model(f).Bundle;

        /// <summary>f.model.bundle_body != null and f.model.bundle_body.key != "": it wears a body.</summary>
        public static bool HasBody(IFighterView f) => Model(f).BodyKey != "";

        /// <summary>f.model.apply_bundle(id): the fighter dressed in outfit `id`.</summary>
        public static void ApplyBundle(IFighterView f, string id) => Model(f).ApplyBundle(id);

        /// <summary>f.model: the fighter's character model (a fighter drawn as a capsule has none).</summary>
        static CharacterModel Model(IFighterView f)
        {
            CharacterModel model = TourGaps.Fighter(f).Model;
            if (model == null)
                throw new InvalidOperationException("WolfArena: " + f.DisplayName + " has no character model (Tests/Tour/MatchGaps.cs)");
            return model;
        }

        // ------------------------------------------------------------------ the lobby

        /// <summary>if lobby.dialogs.modal: lobby.dialogs.close_modal(): a dialog over the lobby closed.</summary>
        public static void CloseModal(VisualElement lobby)
        {
            if (!(lobby is LobbyScreen screen))
                throw new InvalidOperationException("WolfArena: " + (lobby == null ? "no lobby" : lobby.GetType().Name + " is no lobby")
                    + " (Tests/Tour/MatchGaps.cs CloseModal)");
            if (screen.Dialogs.Modal != null)
                screen.Dialogs.CloseModal();
        }

        static NotSupportedException Missing(string lane, string what) =>
            new NotSupportedException("WolfArena: " + what + " comes with the " + lane + " lane (TODO(" + lane
                + ") in Tests/Tour/MatchGaps.cs)");

        static NotSupportedException NoLane(string what) =>
            new NotSupportedException("WolfArena: " + what + " is in no lane's plan; the integration pass decides"
                + " (TODO(integration) in Tests/Tour/MatchGaps.cs)");
    }
}
