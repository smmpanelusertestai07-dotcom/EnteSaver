// MADE by LoneWolfArena/server/tools/legal.mjs from LoneWolfArena/legal/ and server/site/brand.json: never by hand
// (legal/README.txt). A test on each side holds the two together.
namespace WolfArena.UI
{
    /// <summary>The PRIVACY POLICY and the TERMS OF USE as this build shows them (Login.PrivacySections and TermsSections: a
    /// "\n" is a new paragraph; {OFFICER} is filled in by Login.Officer).</summary>
    public static class LegalTexts
    {
        /// The day from which its maker's yes to both texts holds; "" while they are a draft: no release is made of one.
        public const string FINAL = "";
        /// The names in the texts, "" for one that is not known yet (its sentences then say it in other words).
        public const string NAME = "";
        public const string DOMAIN = "";

        public static readonly (string title, string text)[] PRIVACY =
        {
            ("", "This game, 27 December 2026: first public version."),
            ("WHO WE ARE",
                "One private person in India makes and runs this game (\"we\")."
                + "\n" + "You play under a random player ID: no sign-up, real name, e-mail or phone number."
                + "\n" + "No ads, no tracking, no selling of your data. No use of your location, contacts or camera."),
            ("ON YOUR PHONE",
                "Profile, settings, last 20 matches, last coin orders, notes about your account (18+ answer, diamonds, coins bought), friends, recent, blocked and muted players, unsent crash reports, an unsaved recovery code, the secret key behind your player ID."
                + "\n" + "Your last 50 messages with each friend, for 24 hours."),
            ("WHAT OUR SERVERS KEEP, WHY, HOW LONG",
                "Cloudflare runs our servers; some stand outside India. Every connection is encrypted."
                + "\n" + "Account (player ID, name, public key, scrambled recovery code, 18+ answer with its day, game version, first and last visit), for online play and to count players: until you have it deleted."
                + "\n" + "Player card, friend requests, public room, so that others find you: at most 7 days after your last visit."
                + "\n" + "Copy of your progress only this phone can open, a code for the phone and its player IDs, for reinstalls and lost coins: until DELETE MY DATA."
                + "\n" + "Match results, fair-play score, bans, for fair matches: no end date."
                + "\n" + "Coins, paid rooms, orders with the bank's number, withdrawals with the UPI ID you type, for payments: no end date."
                + "\n" + "Questions to SUPPORT (your words, player ID, game version, phone model): 90 days after we close them. An AI assistant from another company helps us answer."
                + "\n" + "Messages in your INBOX: 30 days. Your last message to an offline friend: about 24 hours. Reports about players: 90 days."
                + "\n" + "Crash reports (phone model, memory, graphics, Android version, log lines; no name, no player ID), to repair the game: 30 days. SETTINGS, ONLINE turns them off."
                + "\n" + "Internet (IP) address, against abuse: only as a scrambled code, 2 days."
                + "\n" + "Safety copies can hold all this up to 8 weeks longer."),
            ("WHAT OTHER PLAYERS SEE",
                "Everyone online can see your player card (name, player ID, outfit, pictures, signature, level, last visit), whether you are online or in a match, and your public room. Also a paid room's fee, players and prizes, and your career unless you turn SHOW MY CAREER off."
                + "\n" + "So never use your real name."),
            ("MATCHES",
                "The match server gets your name, player ID, outfit, moves and internet address."
                + "\n" + "A match search also sends the player IDs of your group, your blocked players and sometimes your friends. Against cheating, the game tells us whether it or your phone was changed. We keep none of this."),
            ("CHAT, VOICE AND REPORTS",
                "Chat and voice leave your phone encrypted. Our servers pass them on; we do not hear, read or record them."
                + "\n" + "Friend chat reaches your friend, group talk your group, talk on a room's page the whole room."
                + "\n" + "In a match, talk reaches your team, strangers too. In a custom room, ALL reaches both teams; in 1 VS 1, nobody."
                + "\n" + "The microphone is off until you turn MIC on; your choice is saved."
                + "\n" + "SETTINGS, ONLINE turns match and friend chat off; SETTINGS, SOUND the voices."
                + "\n" + "MUTE silences a player in matches, groups and rooms. BLOCK also stops their messages, requests and invites."
                + "\n" + "REPORT sends us the player, the place, the reason, your words and, from a chat, up to 5 of their last lines. We never tell them who sent it."),
            ("PAYMENTS",
                "You pay in your own UPI app; the game never sees your bank details. TranzUPI, which checks the payment, gets from us only the price and an order number."
                + "\n" + "UPI can show us your real name when you pay or are paid."),
            ("YOUR RIGHTS",
                "See and correct your profile; see HISTORY, TRANSACTIONS, SUPPORT and MY REPORTS."
                + "\n" + "DELETE MY DATA (SETTINGS, ACCOUNT) clears this phone and, on our servers, only your card, waiting messages, progress copy and phone code. Uninstalling deletes nothing there."
                + "\n" + "Your account too? Withdraw your diamonds, ask in SUPPORT, then use DELETE MY DATA. Account, questions and INBOX go; coins and diamonds left are lost. Records of coins, payments, rooms, matches, bans, reports and the deletion stay, some with your name, for fairness and our books."
                + "\n" + "Grievance (complaint) officer, for everybody: {OFFICER}, through SUPPORT. We confirm within 24 hours and answer within 7 days."
                + "\n" + "Police and courts get data only when the law says so."
                + "\n" + "Under 18? Read this with your parents."),
        };

        public static readonly (string title, string text)[] TERMS =
        {
            ("", "This game, 27 December 2026. By playing you accept these terms."),
            ("WHO CAN PLAY",
                "You must be 16 or older. Under 18, ask your parents first."
                + "\n" + "Buying coins, PAID CUSTOM rooms and withdrawing are only for adults (18+)."),
            ("PLAY FAIR",
                "Get the game only from our website. No cheats, changed game files or helper tools. Do not leave matches again and again."
                + "\n" + "The server bans cheating by itself: 1 day, then 7 days, then for good. A ban stops online matches, not your coins and diamonds."
                + "\n" + "Is your ban wrong? Write to SUPPORT; a person looks at it."),
            ("NAMES, CHAT AND VOICE",
                "No insults, threats, lies or spam. Do not pretend to be someone else."
                + "\n" + "No sexual talk, hatred or calls to violence. Never ask for or share phone numbers, addresses, private pictures or meeting places."
                + "\n" + "Nothing against the law or India's safety, no viruses, nothing that harms children or belongs to others."
                + "\n" + "Use MUTE, BLOCK and REPORT. A person decides about talk and names, and can ban a player or close the account at once. Breaking the law can be punished, and some crimes we must report."),
            ("COINS AND DIAMONDS",
                "Playing is free. Only PAID CUSTOM rooms ask an entry fee, in COINS. You buy COINS with UPI. Paid, but no coins? Send SUPPORT the bank's UTR number: coins or money back within 7 days."
                + "\n" + "Our server holds the fees (coins first, then diamonds). The winning side shares them all as DIAMONDS; we keep nothing."
                + "\n" + "Every fee comes back if the match does not start, one side never comes, nobody wins or our server fails. A side that leaves, is thrown out for cheating or stays offline for 30 seconds loses."
                + "\n" + "Coins and diamonds cannot be sold or traded."
                + "\n" + "We can take back what a fault or cheating gave you, and say why."),
            ("WITHDRAWING",
                "Only diamonds, not coins: 1 diamond = Rs 1, 100 at a time, up to 3 times a day, and only after you bought coins for at least Rs 10."
                + "\n" + "After RESTORE COINS, withdrawing waits 72 hours."
                + "\n" + "We check each request and pay by hand to your UPI ID within 7 days. If it is not paid, the diamonds come back, with the reason."),
            ("YOUR PROGRESS",
                "It is on your phone. After a reinstall on the same phone your name, look and level can come back, under a new player ID."
                + "\n" + "Coins and diamonds are on our server. Only your recovery code (COINS, ACCOUNT) moves them to a new player ID. Keep it secret: type it only into RESTORE COINS. Without it, they are lost with the phone."
                + "\n" + "We may set levels back to zero, never coins and diamonds."),
            ("RIGHTS OF OTHERS",
                "Is something in this game yours? Write to SUPPORT. We answer within 7 days."),
            ("AS IS",
                "The game comes as it is. Your rights under the law stay."),
            ("CHANGES",
                "These terms and the privacy policy can change; we tell you in the lobby. The version in your game applies."),
        };
    }
}
