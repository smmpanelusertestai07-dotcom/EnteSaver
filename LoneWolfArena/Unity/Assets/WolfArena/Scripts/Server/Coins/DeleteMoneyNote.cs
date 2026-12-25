// What DELETE MY DATA (scripts/settings_account.gd ask_delete, show_code, money_now and money_note: the Godot game's change
// of 15 Dec 2026; WolfArena.UI's SettingsAccount) says about the coins and diamonds, the part that needs no screen: its
// words (the same drafts as the Godot game's: the owner may reword them in both; but CODE_TEXT's end), money_note and
// money_now over the game's server's wallets. The question and SAVE RECOVERY CODE build from these (UI/Screens/Settings/SettingsAccount.cs);
// tests: Tests/Server/DeleteMoneyNoteTests.cs (the words and money_now) and Tests/UI/SettingsAccountTests.cs (the flow).
using System.Collections.Generic;
using WolfArena.Core;

namespace WolfArena.Server
{
    public static class DeleteMoneyNote
    {
        /// What DELETE MY DATA says about the money (Note), and SAVE RECOVERY CODE's text (show_code).
        public const string MONEY_TEXT = "Coins and diamonds stay on the game's server. Only your recovery code brings them back (RESTORE COINS).";
        public const string MONEY_HAVE = "Coins and diamonds stay on the game's server (you have %s). Only your recovery code brings them back (RESTORE COINS).";
        public const string MONEY_SAVE = "Save the code first.";
        public const string MONEY_NO_CODE = "Make sure you have it written down.";
        public const string MONEY_WITHDRAW = "You can also withdraw your diamonds first (COINS, WITHDRAW).";
        /// Godot's ends in "It is never sent anywhere.": RESTORE COINS sends it to the game's server. It names no diamonds (Godot's
        /// does): it also shows while no money part does (gap_doors.txt).
        public const string CODE_TEXT = "Write this code down. RESTORE COINS on a new phone or after a reinstall takes it and brings back "
            + "what you have on the game's server. Show it to nobody: whoever has it can take it all. " + CoinsTexts.NEVER_ASKED;
        /// Not in Godot, which says nothing then (gap_doors.txt): the coins went to another phone (RESTORE COINS there).
        public static readonly string MONEY_MOVED = GStr.Format("The coins of this player are on another phone. Not you? Do not delete: write to us first (%s).",
            GStr.ToLower(CoinsTexts.WRITE_TO));
        /// .. in the test-world build with money (CoinsTexts.TestMoney), which has no address.
        public const string MONEY_MOVED_TEST = "The coins of this player are on another phone. Not you? Do not delete: tell the person who gave you the app first.";

        /// money_now: DELETE MY DATA's word on the money now (Note over the game's server's wallets): none when this
        /// phone has no player ID (`myId` "": Game.cloud's) or the server holds no account for it (ServerApi.NoAccount); once a
        /// restore moved its coins to another phone (Closed, not AccountBlocked) MONEY_MOVED; with the wallets not known, coins and
        /// diamonds in general. WITHDRAW first only while it is open and the account is not blocked. `codeKept`: this
        /// account's recovery code is still kept on this phone (ServerApi.KeptRecovery). No server (none registered):
        /// no account, no word. Both wallets empty, but coins were bought once or an order is not finished (OpenOrders): money may
        /// still come to this account, so the word in general, too. While no money part shows (not in Godot: CoinsTexts.Said) it speaks of the coins alone.
        public static string Now(ServerApi server, string myId, bool codeKept)
        {
            if (server == null || string.IsNullOrEmpty(myId) || server.NoAccount)
                return "";
            if (server.Closed && !server.AccountBlocked)
                return CoinsTexts.TestMoney ? MONEY_MOVED_TEST : MONEY_MOVED;
            if (server.WalletsKnown() && server.DepositCoins <= 0 && server.WinCoins <= 0 && (server.Bought > 0 || server.OpenOrders().Count > 0))
                return CoinsTexts.Said(server, Note(false, 0, 0, codeKept));
            return CoinsTexts.Said(server, Note(server.WalletsKnown(), server.DepositCoins, server.WinCoins, codeKept,
                server.ClosedWhy("withdraw") == "" && !server.Closed));
        }

        /// money_note: what DELETE MY DATA says about coins (the DEPOSIT wallet) and diamonds (WINNING), "" when the
        /// wallets are known and both empty: they stay on the game's server and only the recovery code (RESTORE COINS)
        /// brings them back; then save the code first (`codeKept`: still on this phone) or make sure it is written
        /// down; and, with diamonds while WITHDRAW is open, that they can be withdrawn first. `known`: the wallets are
        /// known (else no numbers).
        public static string Note(bool known, long coins, long diamonds, bool codeKept, bool canWithdraw = false)
        {
            if (known && coins <= 0 && diamonds <= 0)
                return "";
            string text = MONEY_TEXT;
            if (known)
            {
                var have = new List<string>();
                if (coins > 0)
                    have.Add(GStr.Format("%d %s", coins, coins == 1 ? "coin" : "coins"));
                if (diamonds > 0)
                    have.Add(GStr.Format("%d %s", diamonds, diamonds == 1 ? "diamond" : "diamonds"));
                text = GStr.Format(MONEY_HAVE, string.Join(" and ", have));
            }
            text += " " + (codeKept ? MONEY_SAVE : MONEY_NO_CODE);
            if (known && diamonds > 0 && canWithdraw)
                text += " " + MONEY_WITHDRAW;
            return text;
        }
    }
}
