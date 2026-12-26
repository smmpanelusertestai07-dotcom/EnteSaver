// CONTRACT: Assets/WolfArena/Scripts/Game/Contracts/HudContracts.cs
// Owner: the hud lane. Completed in v1 from design/INTERFACES.txt "Arena -> HUD calls" (lines 109-213) and
// hud.gd's public functions at the Godot pin 19eeff1 by the mirror rule (snake_case -> PascalCase, the same
// parameters and defaults). The owner may ADD members; changing one another lane calls goes through the
// integrator. Static helpers of hud.gd (ammo_bar, feed_verb, side_color ...) are static members of the hud
// lane's HUD class, not of this interface.
// Assembly WolfArena.Game (engine-facing): the seams between the world, arena and hud lanes.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game
{
    /// Arena -> HUD calls (INTERFACES.txt; hud.gd must implement all of these).
    public interface IHud
    {
        event Action PausePressed;                   // signal pause_pressed
        void Bind(IPlayerControls player, IArenaView arena);
        void ReloadLayout();
        void ReleaseAll();
        bool ControlsShown();
        void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "");
        /// [Unity only] The big map's words, on a plate under its clock: the place he comes into, and what the flood does (`own`: at
        /// the place he stands in).
        void ShowPlace(string name, float seconds) { }
        void ShowFlood(string text, string sub, bool own, float seconds) { }
        void ShowRoundBanner(int roundIndex, string area, string sub = "");
        void SkipRoundBanner();
        void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "");
        string BreakStep();                          // "beat" | "result" | "score" | "band" | ""
        int BreakScore(bool mine);
        void ShowResult(string title, string sub = "", float delay = -1f);   // -1 = RoundRules.BREAK_RESULT_AT
        string ResultTitle();
        bool ResultWon();
        void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null);
        void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null);
        void CloseWeaponPick();
        string WeaponPicking();
        void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "");
        void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
            string weaponIcon, bool headshot, bool mine, string verb = "");
        /// [Unity only] The fighters of the line AddTeamFeed has just written, in its order (null: nobody): the HUD puts a mate's
        /// number before his name.
        void FeedFighters(IFighterView killer, IFighterView victim) { }
        void KnockBanner(string victimName);
        void KillBanner(string victimName, bool headshot);
        void OutBanner(string victimName, string cause);     // cause "zone" | "fall" | "self"
        string BannerKind();                         // "" | "kill" | the cause
        void ConfirmKill(Vector3 pos);
        void Reveal(IFighterView f, float seconds = 2.5f);
        void ShotHeard(IFighterView f);
        void GunAlert(IFighterView f);
        void Footstep(IFighterView f);
        bool OnScreen(Vector3 p);
        void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker);
        float ButtonDistance(Vector2 pos);
        float FireScale();
        string HitKind();
        Rect ScoreRect();
        string SpectateFriendState(IFighterView who);   // "add" | "sent" | "friends" | ""
        bool SpectateAddFriend();
        bool MatchOver { get; set; }
        float TipsTime { get; set; }
        int FeedLines { get; set; }                  // 1 in the 1 vs 1, 3 in teams
        bool EditorMode { get; set; }                // the HUD editor
        string SelectedId { get; set; }
        GDict Layout { get; }
        Rect EditorPanel { get; set; }
    }

    /// The hints at the buttons (IHud.TipsTime): when an arena shows them, and for how long somebody can read them.
    public static class HudTips
    {
        /// A profile's first matches, and a match's first rounds.
        public const int MATCHES = 2, ROUNDS = 2;
        public const float SECONDS = 12f;

        public static bool Due(long round, long matches) => round >= 1 && round <= ROUNDS && matches < MATCHES;
    }
}
