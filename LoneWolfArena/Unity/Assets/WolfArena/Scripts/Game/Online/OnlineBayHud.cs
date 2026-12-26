// The match's screen as a match on the big map against real players speaks to it (Game/Online/OnlineBayView.cs; no Godot source:
// Tools/ported_from/unity_only.txt). OnlineArenaView, which draws and tells every online match, speaks of rounds, sides and gun
// picks; on the big map everybody is alone and there is one round. So those words stop here, a line of the kill feed is the big
// map's own (as BayMatchBots.cs writes it: who, whom, with what; WENT UNDER for the water), and the screen itself is bound to the
// big map's match (IArenaView: OnlineBayView). All the rest goes through as it is. Allocates only as a line is written.
using System;
using System.Collections.Generic;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.Game.Online
{
    /// The HUD of a match on the big map, as the online match's view speaks to it (see the file's head).
    public sealed class OnlineBayHud : IHud
    {
        /// What nobody did: the water's cause, and the others' (DOWN's, as OnlineArenaView names them in a team's feed).
        const string WATER = "ZONE", FALL = "FALL", SELF = "SELF", BLED = "BLEED";
        /// How many lines the feed has, as against bots.
        const int LINES = 3;

        /// The HUD itself.
        public readonly IHud Real;
        readonly IArenaView match;

        public OnlineBayHud(IHud real, IArenaView match)
        {
            Real = real;
            this.match = match;
        }

        // ------------------------------------------------------------------ the big map's own

        public void Bind(IPlayerControls player, IArenaView arena)
        {
            Real.Bind(player, match);
            Real.FeedLines = LINES;
        }

        /// Who left has his line in the feed; the centre of the screen stays free.
        public void ShowCenter(string text, float seconds, Color? color = null, int fsize = 96, string sub = "")
        {
            if (text == null || !text.EndsWith(" LEFT", StringComparison.Ordinal))
                Real.ShowCenter(text, seconds, color, fsize, sub);
        }

        public void AddTeamFeed(string killer, bool killerAlly, string victim, bool victimAlly, string weaponName,
            string weaponIcon, bool headshot, bool mine, string verb = "")
        {
            bool nobody = killer == WATER || killer == FALL || killer == SELF || killer == BLED;
            if (verb == "LEFT")
                Real.AddKillFeed(killer, "", "", "", false, false, verb);
            else if (string.IsNullOrEmpty(weaponName) && nobody)
                Real.AddKillFeed(victim, "", "", "", false, victimAlly, killer == WATER ? "WENT UNDER" : "ELIMINATED");
            else
                Real.AddKillFeed(killer, victim, weaponName, weaponIcon, headshot, mine || victimAlly, verb);
        }

        // no rounds, no picks, no mates, no tips
        public void ShowRoundBanner(int roundIndex, string area, string sub = "") { }
        public void ShowBreak(string title, int mine, int theirs, int won, int nextRound, string area, string sub = "") { }
        public void ShowResult(string title, string sub = "", float delay = -1f) { }
        public bool ResultWon() => false;
        public void OpenWeaponPick(IReadOnlyList<string> options, string preselect, float seconds, Action<string> onPick,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) { }
        public void WatchWeaponPick(IReadOnlyList<string> options, float seconds, string picker,
            IReadOnlyDictionary<string, int> cooldown = null, IReadOnlyList<bool> strip = null) { }
        public string WeaponPicking() => "";
        public void FeedFighters(IFighterView killer, IFighterView victim) { }
        public void KnockBanner(string victimName) { }
        public float TipsTime { get => 0f; set { } }

        // ------------------------------------------------------------------ as it is

        public event Action PausePressed
        {
            add => Real.PausePressed += value;
            remove => Real.PausePressed -= value;
        }

        public void ReloadLayout() => Real.ReloadLayout();
        public void ReleaseAll() => Real.ReleaseAll();
        public bool ControlsShown() => Real.ControlsShown();
        public void ShowPlace(string name, float seconds) => Real.ShowPlace(name, seconds);
        public void ShowFlood(string text, string sub, bool own, float seconds) => Real.ShowFlood(text, sub, own, seconds);
        public void SkipRoundBanner() => Real.SkipRoundBanner();
        public string BreakStep() => Real.BreakStep();
        public int BreakScore(bool mine) => Real.BreakScore(mine);
        public string ResultTitle() => Real.ResultTitle();
        public void CloseWeaponPick() => Real.CloseWeaponPick();
        public void AddKillFeed(string killer, string victim, string weaponName, string weaponIcon, bool headshot, bool mine, string verb = "") =>
            Real.AddKillFeed(killer, victim, weaponName, weaponIcon, headshot, mine, verb);
        public void KillBanner(string victimName, bool headshot) => Real.KillBanner(victimName, headshot);
        public void OutBanner(string victimName, string cause) => Real.OutBanner(victimName, cause);
        public string BannerKind() => Real.BannerKind();
        public void ConfirmKill(Vector3 pos) => Real.ConfirmKill(pos);
        public void Reveal(IFighterView f, float seconds = 2.5f) => Real.Reveal(f, seconds);
        public void ShotHeard(IFighterView f) => Real.ShotHeard(f);
        public void GunAlert(IFighterView f) => Real.GunAlert(f);
        public void Footstep(IFighterView f) => Real.Footstep(f);
        public bool OnScreen(Vector3 p) => Real.OnScreen(p);
        public void AddDamageDir(Vector3 fromPos, float amount, IFighterView attacker) => Real.AddDamageDir(fromPos, amount, attacker);
        public float ButtonDistance(Vector2 pos) => Real.ButtonDistance(pos);
        public float FireScale() => Real.FireScale();
        public string HitKind() => Real.HitKind();
        public Rect ScoreRect() => Real.ScoreRect();
        public string SpectateFriendState(IFighterView who) => Real.SpectateFriendState(who);
        public bool SpectateAddFriend() => Real.SpectateAddFriend();
        public bool MatchOver { get => Real.MatchOver; set => Real.MatchOver = value; }
        public int FeedLines { get => Real.FeedLines; set => Real.FeedLines = value; }
        public bool EditorMode { get => Real.EditorMode; set => Real.EditorMode = value; }
        public string SelectedId { get => Real.SelectedId; set => Real.SelectedId = value; }
        public GDict Layout => Real.Layout;
        public Rect EditorPanel { get => Real.EditorPanel; set => Real.EditorPanel = value; }
    }
}
