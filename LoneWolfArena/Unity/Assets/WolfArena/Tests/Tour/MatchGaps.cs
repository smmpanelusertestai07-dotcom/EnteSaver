// The qa lane (STEP 4): what MATCH LAB (MatchLab.cs, tests/match_lab.gd pin 0f78631), the frame costs of the outfits
// (PerfBodies.cs, tests/perf_bodies.gd pin f706aaf) and the lobby's bench (BenchLobby.cs, tests/bench_lobby.gd pin
// d979e41) need from parts of the game that other lanes bring and that are not in this lane's base yet (as TourGaps and
// LabGaps for the runs and AIM LAB): the team matches and their revives (squad), the fighters' signals, the heal and the
// arena's pick (combat), the outfits and their bodies (chars) and the lobby's dialogs (lobby). Each is named after its
// Godot counterpart and marked with the lane that brings it: the integration pass puts the lane's member in its place
// (and deletes the stub). A stub that throws stops the run there with a SCRIPT ERROR naming the lane; where this base
// already holds the answer (the 1 v 1 knocks nobody down, revives nobody) it gives it.
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using WolfArena.Core;
using WolfArena.Game;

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

        // ------------------------------------------------------------------ the fighters and the pick, TODO(combat)

        /// <summary>f.died.connect(handler) (victim, killer, headshot). TODO(combat): the fighter's died signal (the
        /// arena hears of a death through Arena.OnFighterDied in this base).</summary>
        public static void ConnectDied(IFighterView f, Action<IFighterView, IFighterView, bool> handler) =>
            throw Missing("combat", "Fighter.died");

        /// <summary>f.damaged.connect(handler) (amount, from_pos, headshot, attacker): the player's Damaged event; a
        /// bot's: TODO(combat), the fighter's damaged signal.</summary>
        public static void ConnectDamaged(IFighterView f, Action<float, Vector3, bool, IFighterView> handler)
        {
            if (f is IPlayerControls player)
            {
                player.Damaged += handler;
                return;
            }
            throw Missing("combat", "Fighter.damaged (a bot's)");
        }

        /// <summary>p.cancel_heal(): a heal stopped before it is done. TODO(combat).</summary>
        public static void CancelHeal(Player p) => throw Missing("combat", "Fighter.cancel_heal()");

        /// <summary>f.stats.healed: the HP `f` healed. TODO(combat): MatchStats has no heal yet.</summary>
        public static double Healed(IFighterView f) => throw Missing("combat", "Fighter.stats.healed");

        /// <summary>arena._i_pick(): this round's pick is the player's (the 1 v 1 takes turns). TODO(combat): the
        /// arena's pick.</summary>
        public static bool IPick(Arena arena) => throw Missing("combat", "arena._i_pick()");

        /// <summary>arena._bot_pick_t = t: the bot's pick after t s (-1: none). TODO(combat): the arena's pick.</summary>
        public static void SetBotPickT(Arena arena, double t) => throw Missing("combat", "arena._bot_pick_t");

        // ------------------------------------------------------------------ the outfits, TODO(chars)

        /// <summary>BundleBody.enabled = on: the outfits with a body of their own wear it (off: their pieces of the
        /// character). TODO(chars): the chars lane's BundleBody.</summary>
        public static void SetBodiesEnabled(bool on) => throw Missing("chars", "BundleBody.enabled");

        /// <summary>BundleBody.bot_bundles(level): the outfits the bots of a match started on graphics `level` wear.
        /// TODO(chars).</summary>
        public static IReadOnlyList<string> BotBundles(long level) => throw Missing("chars", "BundleBody.bot_bundles()");

        /// <summary>BundleBody.BOT_BODIES_FROM: the graphics level from which a bot may wear a body. TODO(chars).</summary>
        public static long BotBodiesFrom() => throw Missing("chars", "BundleBody.BOT_BODIES_FROM");

        /// <summary>BundleBody.key_of(bundle): the body an outfit has ("": none). TODO(chars).</summary>
        public static string KeyOf(string bundle) => throw Missing("chars", "BundleBody.key_of()");

        /// <summary>f.model.bundle: the outfit the fighter wears. TODO(chars): the fighter's CharacterModel.</summary>
        public static string ModelBundle(IFighterView f) => throw Missing("chars", "the fighter model's bundle");

        /// <summary>f.model.bundle_body != null and f.model.bundle_body.key != "": it wears a body. TODO(chars).</summary>
        public static bool HasBody(IFighterView f) => throw Missing("chars", "the fighter model's bundle_body");

        /// <summary>f.model.apply_bundle(id): the fighter dressed in outfit `id`. TODO(chars).</summary>
        public static void ApplyBundle(IFighterView f, string id) => throw Missing("chars", "the fighter model's apply_bundle()");

        // ------------------------------------------------------------------ the lobby, TODO(lobby)

        /// <summary>if lobby.dialogs.modal: lobby.dialogs.close_modal(): a dialog over the lobby closed. TODO(lobby): the
        /// lobby's dialogs.</summary>
        public static void CloseModal(VisualElement lobby) => throw Missing("lobby", "the lobby's dialogs (modal, close_modal())");

        static NotSupportedException Missing(string lane, string what) =>
            new NotSupportedException("WolfArena: " + what + " comes with the " + lane + " lane (TODO(" + lane
                + ") in Tests/Tour/MatchGaps.cs)");
    }
}
