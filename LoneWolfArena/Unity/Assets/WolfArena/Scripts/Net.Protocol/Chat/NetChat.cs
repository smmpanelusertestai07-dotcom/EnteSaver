// Social lane: Assets/WolfArena/Scripts/Net.Protocol/Chat/NetChat.cs, assembly WolfArena.Net.Protocol (engine-free).
// Ported from the Godot game at the pin 19eeff1: scripts/net_chat.gd (class_name NetChat; Tools/ported_from/social.txt),
// every function under the mirror names (PLAN 2.9): the match chat's words (quick_text, sticker_ok, clean), a friend's
// sealed message (fchat_text, seal, open_message), the friends' messages this phone keeps in user://chat.json
// (messages, add, unread, unread_total, first_words, unread_key, mark_read, last_received, last_sent, cached_key,
// cache_key, forget, kept, prune) and the TEAM / ROOM chat kept in memory (group_add, group_messages, group_unread,
// group_mark_read).
// user://chat.json is read and written as Godot does (game.gd read_json and write_json: CarryOver.ReadJson and
// GameState.WriteJson, the data lane's), byte for byte, with THE CARRY-OVER RULES (PLAN 2.5 b, c) where net_chat.gd
// would lose what it cannot read (it starts an empty store and writes it over the file at the next message):
//  - a chat.json (or its .bak) that exists but does not read as a JSON object, or whose "friends" is not one, or that
//    holds a value net_chat.gd's _load skips for its type, so that its next write drops or replaces it (a message that
//    is not [ts, mine, text], a friend's "msgs" that is not a list, a "pk" that is not a text, a "last", "sent" or
//    "unread" that is not a number), is quarantined (CarryOver.Quarantine: a copy <name>.unreadable-<ms>,
//    "[LoneWolf] unreadable chat.json <why>", a line in GameState.Unreadable; once per load, its reasons joined by "; ")
//    and, in the migration window, kept READ-ONLY: what could be read shows, new messages are kept in memory only,
//    nothing is ever written over the file. (net_chat.gd writes only [ts, mine, text], a text pk and number fields:
//    such a value comes from a damaged or hand-edited file, a later game or a port bug. CATCH-UP: when net_chat.gd's
//    message or entry shape changes, port its _load and this check again.)
//  - a chat.json whose "v" is newer than the 1 net_chat.gd writes is read as net_chat.gd reads it, quarantined (a copy)
//    and read-only: never written back with a lower version;
//  - the keys net_chat.gd does not know are kept as they were read and written back: chat.json's own (besides "v" and
//    "friends"), a friend's entry's (besides pk, last, sent, unread and msgs), and the entries of "friends" it does not
//    read (an id that is not a player id, an entry that is not an object), until that id gets an entry of its own or is
//    forgotten (forget, ForgetAll);
//  - fail closed: the file is read-only from the first line of the load on and becomes writable only once it has been
//    read whole (a load that stops half way, a missing service or a store that throws, writes nothing);
//  - DELETE MY DATA (ForgetAll) neither reads nor copies chat.json, as Godot's forget_everything: see ForgetAll.
// What net_chat.gd reads of the rest of the game through Godot's globals (Game.is_friend, is_blocked, settings and
// autotest, Cloud.verify_signed) goes through NetChat.Link (ILink) until the data and relay lanes land them (CATCH-UP
// data, relay); Game.is_player_id is SaveTables.IsIdText, and game.gd's _fold_letter (its FOLD table) is copied here
// until GameState's lands (CATCH-UP data). The files, the clock and the log are the registered services (IFileStore,
// IClock, ILog), as Godot's FileAccess and Time are global.
// Like Godot's NetChat, it is static: one store for the whole app, used from the main thread only.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    // net_chat.gd's header, as the Godot game has it:
    // Text chat, end-to-end encrypted, with no account and no server of our own (see Cloud):
    //  - in an online match (HudNet): quick messages (QUICK, our own short phrases) or free text, at
    //    most MATCH_MAX characters, over the match room's own encryption (AES-256 + HMAC, Cloud
    //    send_chat), at most one per RATE_S (the other phone drops faster ones), shown in a small feed
    //    that can be muted. Setting CHAT (ON / OFF).
    //  - with a friend (LobbyChat, the CHAT button of a friend's row or player card): at most
    //    FRIEND_MAX characters, encrypted with the friend's public key (RSA: only their phone can read
    //    it) and signed with this phone's key over every field (`fchat_text`). It goes out as a
    //    RETAINED message on ROOT/fm/<to>/<from>, so a friend who is online gets it at once and one who
    //    is offline finds the last unread one when the game next connects; their phone deletes it from
    //    the relay once read. The last HISTORY_MAX messages with each friend are kept on this phone
    //    only (CHAT_PATH, left out of phone backups like every save), none older than CHAT_KEEP_HOURS. Setting FRIENDS
    //    CHAT (FRIENDS ONLY / OFF): only friends, never a blocked player.
    // Text: Game.clean_text's characters (A-Z, 0-9, space, _ - .) plus EXTRA punctuation, upper case,
    // accented letters folded to plain ones, everything else left out.

    /// scripts/net_chat.gd (class_name NetChat, statics only). GDScript ints are long here (PLAN 2.9). A friend's entry
    /// and a sealed message are GDicts with Godot's keys, and a message is a List&lt;object&gt; [ts (long), mine (bool),
    /// text] ([ts, mine, name, text, sender id] in the TEAM / ROOM chat), so the lobby and Cloud read them as Godot's do.
    public static class NetChat
    {
        public const long MATCH_MAX = 60;
        public const long FRIEND_MAX = 100;
        public const double RATE_S = 2.0;               // match chat: one line per this many seconds
        public const long FRIEND_RATE_MS = 1000;        // friends chat: one message a second at most
        public const long HISTORY_MAX = 50;
        /// A friend's message older than this is deleted: from this phone's saved history (at load too) and
        /// from the chat on screen (it asks `messages` again every half second). The TEAM / ROOM chat and a
        /// match's chat are kept in memory only and never saved.
        public const long CHAT_KEEP_HOURS = 24;
        public static readonly ReadOnlyCollection<string> EXTRA = Texts(",", "!", "?", "'", ":", "(", ")", "+", "/", "#");
        public static readonly ReadOnlyCollection<string> QUICK = Texts("GG", "NICE SHOT!", "WAIT!", "REMATCH?", "GOOD LUCK!", "WELL PLAYED", "OOPS!", "HELLO!");
        /// [Unity] The ready sentences of the lobby's chat (a friend's, a team's, a room's): what one writes there. QUICK
        /// is the match's: its phrases travel as their number, so its order and its words stay.
        public static readonly ReadOnlyCollection<string> CHAT_QUICK = Texts("HELLO!", "ONE MORE MATCH?", "I MAKE A ROOM", "2 MINUTES", "MIC ON PLEASE",
            "GOOD LUCK!", "GOOD GAME", "SEE YOU TOMORROW");
        /// The match's quick-chat bubble (round 8, HudNet): a DUO / SQUAD's own team set (ids from TEAM_BASE),
        /// and the stickers (ids 0..5); both travel as ids, never as text: each phone shows its own copy.
        public static readonly ReadOnlyCollection<string> TEAM_QUICK = Texts("NEED BACKUP", "ENEMY HERE", "ON MY WAY", "FALL BACK", "COVER ME", "NICE ONE", "HOLD", "PUSH NOW",
            "THANKS", "SORRY", "ONE DOWN", "LOW HP");     // [Unity] from THANKS on this game's own: a game that does not know a number drops it
        public const long TEAM_BASE = 100;
        /// [Unity] What a player who lies knocked down calls to his side: CALL in the match says it, no button of the bubble. A game
        /// that does not know the number drops it.
        public const long DOWN_HERE = 112;
        const string DownHereText = "DOWN HERE";
        public static readonly ReadOnlyCollection<string> STICKERS = Texts("THUMBS UP", "LAUGH", "ANGRY", "CRY", "WAVE", "GG");
        public const string CHAT_PATH = "user://chat.json";
        public const long MAX_AGE_S = 30 * 86400;       // a waiting message older than this is dropped (Cloud.REQUEST_MAX_AGE_S)

        /// The "v" net_chat.gd's _save writes (it never reads it): a chat.json with a higher one is a newer game's, read-only
        /// here (PLAN 2.5c).
        internal const long CHAT_V = 1;

        // --- what net_chat.gd reads of the rest of the game -------------------------------------------------------

        /// What net_chat.gd reads of the rest of the game through Godot's globals: the Game autoload (game.gd) and Cloud's
        /// static verify_signed. Their owners have not filled them yet (data: GameState's friends, blocks and autotest;
        /// relay: Cloud.Identity's verify_signed), so the App gives NetChat one that calls them (NetChat.Link), and the
        /// tests their own. CATCH-UP data / relay: as each lands, NetChat calls it directly and its member leaves this
        /// interface.
        public interface ILink
        {
            /// Game.is_friend(id) (game.gd; data: GameState.IsFriend).
            bool IsFriend(string id);
            /// Game.is_blocked(id) (data: GameState.IsBlocked).
            bool IsBlocked(string id);
            /// Game.settings (data: GameState.Settings): FRIENDS CHAT ("friend_chat") here.
            GDict Settings { get; }
            /// Cloud.verify_signed(pk, text, sig) (cloud.gd; relay: Cloud.Identity.cs).
            bool VerifySigned(string pk, string text, string sig);
            /// Game.autotest (game.gd: the automated run's name from --autotest=; "" in a player's game, which reads and
            /// writes chat.json; data).
            string Autotest { get; }
        }

        /// The ILink NetChat reads (Godot's globals are one for the whole app, as this is). Set by the App once GameState
        /// and Cloud exist, by each test for its own run; null: a call that needs it throws.
        public static ILink Link { get; set; }

        static ILink L => Link ?? throw new InvalidOperationException("NetChat.Link is not set: the App sets it once GameState and Cloud exist");

        // --- the match chat's words -------------------------------------------------------------------------------

        /// A quick phrase's text by its id (QUICK, TEAM_QUICK from TEAM_BASE, or DOWN_HERE); "" for any other id.
        public static string QuickText(object id)
        {
            if (!Whole(id))
                return "";
            long i = GV.Int(id);
            if (i >= 0 && i < QUICK.Count)
                return QUICK[(int)i];
            if (i >= TEAM_BASE && i < TEAM_BASE + TEAM_QUICK.Count)
                return TEAM_QUICK[(int)(i - TEAM_BASE)];
            return i == DOWN_HERE ? DownHereText : "";
        }

        /// Whether a sticker id is one this game has.
        public static bool StickerOk(object id) => Whole(id) && GV.Int(id) >= 0 && GV.Int(id) < STICKERS.Count;

        /// `(id is int or id is float) and is_finite(float(id)) and float(id) == floorf(float(id))`: a whole number,
        /// as the code calls with (an int) or the wire gives it (a float).
        static bool Whole(object id)
        {
            if (!GV.IsNum(id))
                return false;
            double f = GV.Float(id);
            return !double.IsNaN(f) && !double.IsInfinity(f) && f == Math.Floor(f);
        }

        // ---------------------------------------------------------------- friends: this phone's copy (its state)

        /// id -> {"pk": friend's public key (as last seen), "last": newest received ts, "sent": newest sent
        /// ts, "unread": n, "msgs": [[ts, mine, text], ...] oldest first}
        static GDict Store = new GDict();
        static bool Loaded;
        /// PLAN 2.5 b, c: chat.json is kept as it is (FileReadOnly). Fail closed: true until a load has read the file.
        static bool ReadOnlyFile = true;
        /// DELETE MY DATA (ForgetAll) while ReadOnlyFile: it ends once chat.json and its .bak are gone (KeptAsItIs).
        static bool WaitsForErase;
        static bool NotSavedSaid;
        /// What chat.json holds that net_chat.gd does not read, kept as read and written back (PLAN 2.5c): its own keys
        /// besides "v" and "friends"; id -> a friend's entry's keys besides ENTRY_KEYS; id -> an entry of "friends" that is
        /// not read (its id is not a player id, or it is not an object).
        static GDict KeptKeys = new GDict();
        static GDict KeptFields = new GDict();
        static GDict KeptEntries = new GDict();

        static readonly string[] ENTRY_KEYS = { "pk", "last", "sent", "unread", "msgs" };
        /// The entry's numbers (_int reads each: anything else is 0).
        static readonly string[] NUMBER_KEYS = { "last", "sent", "unread" };

        /// Chat text as others see it: upper case, the name characters plus EXTRA, single spaces, at most
        /// max_len characters.
        public static string Clean(string t, long maxLen)
        {
            var sb = new StringBuilder();
            string up = GStr.ToUpper(GStr.StripEdges(t));
            int i = 0;
            while (i < up.Length)
            {
                // `for ch in ...`: one code point at a time (a Godot String is UTF-32: an emoji is one character)
                int units = i + 1 < up.Length && char.IsHighSurrogate(up[i]) && char.IsLowSurrogate(up[i + 1]) ? 2 : 1;
                int cp = units == 2 ? char.ConvertToUtf32(up[i], up[i + 1]) : up[i];
                if ((cp >= 'A' && cp <= 'Z') || (cp >= '0' && cp <= '9') || cp == '_' || cp == '-' || cp == '.' || IsExtra(cp))
                    sb.Append(up, i, units);
                else if (cp == ' ' || cp == '\t' || cp == '\n')
                {
                    if (sb.Length == 0 || sb[sb.Length - 1] != ' ')        // (not out.ends_with(" "))
                        sb.Append(' ');
                }
                else if (cp >= 0xC0)                                        // ch >= "À"
                    sb.Append(FoldLetter(up.Substring(i, units)));
                i += units;
            }
            return GStr.StripEdges(GStr.Substr(GStr.StripEdges(sb.ToString()), 0, Chars(maxLen)));
        }

        static bool IsExtra(int cp)
        {
            foreach (string x in EXTRA)
            {
                if (cp == x[0])
                    return true;
            }
            return false;
        }

        /// A GDScript int handed to a String method that takes a C++ int (substr's length): its low 32 bits, as
        /// Godot's binding converts it.
        static int Chars(long n) => unchecked((int)n);

        // game.gd FOLD, in its order (the first entry that has the letter gives it). CATCH-UP data: GameState's own
        // _fold_letter once the profile half lands, and this copy goes.
        static readonly string[,] FOLD =
        {
            { "A", "ÀÁÂÃÄÅĀĂĄ" }, { "C", "ÇĆĈĊČ" }, { "D", "ÐĎĐ" }, { "E", "ÈÉÊËĒĔĖĘĚ" }, { "G", "ĜĞĠĢ" }, { "H", "ĤĦ" },
            { "I", "ÌÍÎÏĨĪĬĮİ" }, { "J", "Ĵ" }, { "K", "Ķ" }, { "L", "ĹĻĽĿŁ" }, { "N", "ÑŃŅŇ" }, { "O", "ÒÓÔÕÖØŌŎŐ" }, { "R", "ŔŖŘ" },
            { "S", "ŚŜŞŠ" }, { "T", "ŢŤŦ" }, { "U", "ÙÚÛÜŨŪŬŮŰŲ" }, { "W", "Ŵ" }, { "Y", "ÝŶŸ" }, { "Z", "ŹŻŽ" }, { "AE", "Æ" }, { "OE", "Œ" },
            { "SS", "ß" }, { "TH", "Þ" },
        };

        /// game.gd _fold_letter: a plain letter for an accented capital (Latin-1 and Latin Extended-A), "" for anything
        /// else.
        static string FoldLetter(string ch)
        {
            for (int k = 0; k < FOLD.GetLength(0); k++)
            {
                if (FOLD[k, 1].IndexOf(ch, StringComparison.Ordinal) >= 0)
                    return FOLD[k, 0];
            }
            return "";
        }

        // ---------------------------------------------------------------- friends: sealed messages

        /// What a friend message signs: every field, so none can be changed or moved to another pair.
        public static string FchatText(string from, string to, long ts, string c) =>
            "fchat|" + from + "|" + to + "|" + ts.ToString(CultureInfo.InvariantCulture) + "|" + c;

        /// A message to `to` (public key `their_pk`) as published: the text encrypted to their key, signed
        /// with `key` (this phone's, public key `my_pk`). {} when their key does not load or the text does
        /// not fit.
        public static GDict Seal(string text, string from, string to, long ts, string theirPk, CryptoKey key, string myPk)
        {
            var pub = new CryptoKey();
            if (GStr.Length(theirPk) > 1200 || pub.LoadFromString(theirPk, true) != CryptoKey.OK)
                return new GDict();
            byte[] raw = GStr.Utf8(text);
            if (raw.Length == 0 || raw.Length > 200)
                return new GDict();
            byte[] enc = GCrypto.Encrypt(pub, raw);
            if (enc.Length == 0)
                return new GDict();
            string c = GStr.Base64(enc);
            string sig = GStr.Base64(GCrypto.Sign(HashType.Sha256, GStr.Sha256Buffer(FchatText(from, to, ts, c)), key));
            return new GDict { { "t", "fchat" }, { "from", from }, { "to", to }, { "ts", ts }, { "c", c }, { "pk", myPk }, { "sig", sig } };
        }

        static readonly string[] MESSAGE_STRINGS = { "from", "to", "c", "pk", "sig" };

        /// The text of a message from `from` to `me` (`key`: this phone's private key), "" unless every
        /// check passes: the fields' types, the sender's key matching its id, its signature, the time (not
        /// older than MAX_AGE_S, not ahead by more than 10 min, newer than `last_ts`, the newest message
        /// already read from them) and the text after `clean`.
        public static string OpenMessage(GDict d, string from, string me, CryptoKey key, long now, long lastTs)
        {
            foreach (string k in MESSAGE_STRINGS)
            {
                if (!(d.Get(k) is string))
                    return "";
            }
            object tsv = d.Get("ts");
            if (!GV.IsNum(tsv) || GV.Str(d.Get("t", "")) != "fchat")
                return "";
            long ts = GV.Int(tsv);
            string pk = (string)d["pk"];
            string c = (string)d["c"];
            // (GDScript's int arithmetic wraps: unchecked)
            if ((string)d["from"] != from || (string)d["to"] != me || from == me || GStr.Length(pk) > 1200
                || from != GStr.Left(GStr.Sha256Text(pk), 32) || ts > unchecked(now + 600) || unchecked(now - ts) > MAX_AGE_S || ts <= lastTs
                || GStr.Length(c) > 400)
                return "";
            if (!L.VerifySigned(pk, FchatText(from, me, ts, c), (string)d["sig"]))
                return "";
            byte[] raw = GCrypto.Decrypt(key, GStr.FromBase64(c));
            if (raw.Length == 0)
                return "";
            return Clean(GStr.FromUtf8(raw), FRIEND_MAX);
        }

        // ---------------------------------------------------------------- friends: this phone's copy

        /// _load: reads chat.json once (CarryOver.ReadJson: the file, or its .bak), with the carry-over rules above.
        static void Load()
        {
            if (Loaded)
                return;
            Loaded = true;
            Store = new GDict();
            ReadOnlyFile = true;                    // (fail closed: writable only on the last step)
            WaitsForErase = false;
            KeptKeys = new GDict();
            KeptFields = new GDict();
            KeptEntries = new GDict();
            if (L.Autotest != "")
                return;                             // automated runs keep it in memory only
            IFileStore files = Services.Get<IFileStore>();
            IClock clock = Services.Get<IClock>();  // (_now_s below; a missing one stops the load before the file is read)
            Services.TryGet(out ILog log);
            GDict d = CarryOver.ReadJson(files, clock, log, CHAT_PATH, out bool unreadable, out string readFrom);
            bool readOnly = unreadable && CarryOver.MIGRATION_WINDOW;
            // Why the file read is kept as it is: a newer game's (PLAN 2.5c), or what of it _load cannot read (2.5b).
            var why = new List<string>();
            bool cannotRead = false;
            long v = SavedVersion(d.Get("v"));
            if (v > CHAT_V)
            {
                why.Add("v " + Num(v) + " is newer than this game's " + Num(CHAT_V));
                readOnly = true;
            }
            object friends = d.Get("friends");
            if (d.Has("friends") && !(friends is GDict))
            {
                why.Add("its friends are not a JSON object");
                cannotRead = true;
            }
            foreach (KeyValuePair<string, object> kv in d)
            {
                if (kv.Key != "v" && kv.Key != "friends")
                    KeptKeys[kv.Key] = kv.Value;
            }
            long badMessages = 0, badLists = 0, badValues = 0;
            if (friends is GDict all)
            {
                foreach (KeyValuePair<string, object> kv in all)
                {
                    string id = kv.Key;
                    if (!SaveTables.IsIdText(id) || !(kv.Value is GDict e))
                    {
                        KeptEntries[id] = kv.Value;
                        continue;
                    }
                    var msgs = new List<object>();
                    if (e.Get("msgs") is List<object> src)
                    {
                        foreach (object m in src)
                        {
                            if (m is List<object> a && a.Count == 3 && GV.IsNum(a[0]) && a[1] is bool mine && a[2] is string text)
                                msgs.Add(new List<object> { GV.Int(a[0]), mine, Clean(text, FRIEND_MAX) });
                            else
                                badMessages++;              // (_load skips it: the next write would drop it)
                        }
                    }
                    else if (e.Has("msgs"))
                        badLists++;
                    if (e.Has("pk") && !(e.Get("pk") is string))
                        badValues++;                        // ("" in its place at the next write; a number's 0 below)
                    foreach (string k in NUMBER_KEYS)
                    {
                        if (e.Has(k) && !GV.IsNum(e.Get(k)))
                            badValues++;
                    }
                    Store[id] = new GDict
                    {
                        { "pk", e.Get("pk") is string pk ? pk : "" },
                        { "last", Int(e.Get("last")) }, { "sent", Int(e.Get("sent")) },
                        { "unread", Math.Min(Math.Max(Int(e.Get("unread")), 0L), HISTORY_MAX) },
                        { "msgs", msgs.Count > HISTORY_MAX ? msgs.GetRange(msgs.Count - (int)HISTORY_MAX, (int)HISTORY_MAX) : msgs },
                    };
                    var fields = new GDict();
                    foreach (KeyValuePair<string, object> f in e)
                    {
                        if (Array.IndexOf(ENTRY_KEYS, f.Key) < 0)
                            fields[f.Key] = f.Value;
                    }
                    if (fields.Count > 0)
                        KeptFields[id] = fields;
                }
            }
            if (badMessages > 0)
                why.Add(Num(badMessages) + " of its messages cannot be read");
            if (badLists > 0)
                why.Add("the messages of " + Num(badLists) + " of its friends are not a JSON array");
            if (badValues > 0)
                why.Add(Num(badValues) + " of its pk, last, sent and unread values cannot be read");
            cannotRead = cannotRead || badMessages > 0 || badLists > 0 || badValues > 0;
            if (why.Count > 0 && readFrom.Length > 0)
            {
                // One quarantine for the file read, with all its reasons (CarryOver keeps one copy per content: a file
                // that stays so is quarantined again at each start, its lines with it).
                CarryOver.Quarantine(files, clock, log, readFrom, string.Join("; ", why));
                readOnly = readOnly || (cannotRead && CarryOver.MIGRATION_WINDOW);
            }
            ReadOnlyFile = readOnly;                // (the file is read whole: the store may now be written over it)
            if (Prune(NowS()))
                Save();
        }

        static string Num(long n) => n.ToString(CultureInfo.InvariantCulture);

        /// The version a saved "v" says, for the version gate: a number's whole part (toward zero; past a long's range,
        /// that end of it; NaN 1), anything else (none, a text) 1, as net_chat.gd writes.
        static long SavedVersion(object v)
        {
            if (!GV.IsNum(v))
                return CHAT_V;
            double f = GV.Float(v);
            if (double.IsNaN(f))
                return CHAT_V;
            if (f >= 9223372036854775808.0)
                return long.MaxValue;
            if (f < -9223372036854775808.0)
                return long.MinValue;
            return v is double ? (long)f : GV.Int(v);
        }

        static long NowS() => GV.Int(Services.Get<IClock>().UnixTime);

        /// Whether a message sent or received at `ts` (unix seconds) is still kept at `now_s`.
        public static bool Kept(long ts, long nowS) => unchecked(nowS - ts) < CHAT_KEEP_HOURS * 3600;

        /// Deletes every friend's message older than CHAT_KEEP_HOURS (an unread one too: the unread count
        /// follows); true when one went (the caller saves).
        public static bool Prune(long nowS)
        {
            bool gone = false;
            foreach (KeyValuePair<string, object> kv in Store)
            {
                var e = (GDict)kv.Value;
                var msgs = (List<object>)e["msgs"];
                var keep = new List<object>(msgs.Count);
                foreach (object m in msgs)
                {
                    if (Kept(GV.Int(((List<object>)m)[0]), nowS))
                        keep.Add(m);
                }
                if (keep.Count != msgs.Count)
                {
                    gone = true;
                    e["msgs"] = keep;
                    long theirs = 0;
                    foreach (object m in keep)
                    {
                        if (!GV.Truthy(((List<object>)m)[1]))
                            theirs++;
                    }
                    e["unread"] = Math.Min(GV.Int(e["unread"]), theirs);
                }
            }
            return gone;
        }

        static long Int(object v) => GV.IsNum(v) ? GV.Int(v) : 0;

        /// _save: chat.json as net_chat.gd writes it ({"v": 1, "friends": the store}, Game.write_json), with what it did
        /// not read put back; nothing while it is read-only (PLAN 2.5 b, c: said once in the log).
        static void Save()
        {
            if (L.Autotest != "")
                return;
            if (KeptAsItIs())
            {
                if (!NotSavedSaid)
                {
                    NotSavedSaid = true;
                    if (Services.TryGet(out ILog log))
                        log.Print("[LoneWolf] chat not saved: " + CHAT_PATH.Substring("user://".Length) + " is read-only in this version");
                }
                return;
            }
            GameState.WriteJson(Services.Get<IFileStore>(), CHAT_PATH, FileData());
        }

        /// Whether chat.json is kept as it is now (ReadOnlyFile). After DELETE MY DATA (ForgetAll, WaitsForErase) a
        /// chat.json this run kept as it is, or did not read, stays so only while it or its .bak is there: once
        /// erase_files has deleted both, there is nothing left to keep and the store is written as Godot writes it. A
        /// store that cannot say (none, or it throws) keeps it.
        static bool KeptAsItIs()
        {
            if (ReadOnlyFile && WaitsForErase && L.Autotest == "" && Services.TryGet(out IFileStore files) && Erased(files))
            {
                ReadOnlyFile = false;
                WaitsForErase = false;
                NotSavedSaid = false;
            }
            return ReadOnlyFile;
        }

        static bool Erased(IFileStore files)
        {
            try
            {
                return !files.Exists(CHAT_PATH) && !files.Exists(CHAT_PATH + ".bak");
            }
            catch (Exception)
            {
                return false;
            }
        }

        /// What _save writes: {"v": 1, "friends": _store} (Godot's JSON sorts the keys) and the kept keys and entries.
        static GDict FileData()
        {
            GDict friends = Store;
            if (KeptFields.Count > 0 || KeptEntries.Count > 0)
            {
                friends = new GDict();
                foreach (KeyValuePair<string, object> kv in KeptEntries)
                {
                    if (!Store.Has(kv.Key))
                        friends[kv.Key] = kv.Value;
                }
                foreach (KeyValuePair<string, object> kv in Store)
                {
                    if (!(KeptFields.Get(kv.Key) is GDict fields))
                    {
                        friends[kv.Key] = kv.Value;
                        continue;
                    }
                    var e = new GDict();
                    foreach (KeyValuePair<string, object> f in fields)
                        e[f.Key] = f.Value;
                    foreach (KeyValuePair<string, object> f in (GDict)kv.Value)
                        e[f.Key] = f.Value;
                    friends[kv.Key] = e;
                }
            }
            var data = new GDict { { "v", CHAT_V }, { "friends", friends } };
            foreach (KeyValuePair<string, object> kv in KeptKeys)
                data[kv.Key] = kv.Value;
            return data;
        }

        static GDict Entry(string id)
        {
            Load();
            if (!Store.Has(id))
            {
                Store[id] = new GDict { { "pk", "" }, { "last", 0L }, { "sent", 0L }, { "unread", 0L }, { "msgs", new List<object>() } };
                KeptEntries.Erase(id);              // (what this version could not read under that id: the new entry's now)
            }
            return (GDict)Store[id];
        }

        static GDict Of(string id) => Store.Get(id) as GDict;

        static List<object> Msgs(GDict e) => (List<object>)e["msgs"];

        /// The messages with a friend, oldest first: [[ts, mine, text], ...] (none older than CHAT_KEEP_HOURS).
        public static List<object> Messages(string id)
        {
            Load();
            GDict e = Of(id);
            if (e != null && Msgs(e).Count > 0 && !Kept(GV.Int(((List<object>)Msgs(e)[0])[0]), NowS()))
            {
                if (Prune(NowS()))
                    Save();
            }
            e = Of(id);
            return e != null ? new List<object>(Msgs(e)) : new List<object>();
        }

        /// Adds a message (sent: mine; received: counts as unread) and keeps the last HISTORY_MAX.
        public static void Add(string id, long ts, bool mine, string text)
        {
            GDict e = Entry(id);
            List<object> msgs = Msgs(e);
            msgs.Add(new List<object> { ts, mine, text });
            while (msgs.Count > HISTORY_MAX)
                msgs.RemoveAt(0);
            if (mine)
                e["sent"] = Math.Max(GV.Int(e["sent"]), ts);
            else
            {
                e["last"] = Math.Max(GV.Int(e["last"]), ts);
                e["unread"] = Math.Min(GV.Int(e["unread"]) + 1, HISTORY_MAX);
            }
            Save();
        }

        public static long Unread(string id)
        {
            Load();
            GDict e = Of(id);
            return e != null ? GV.Int(e["unread"]) : 0;
        }

        /// The unread messages from friends (not blocked) in all: the lobby's ONLINE 1 VS 1 badge. 0 while
        /// FRIENDS CHAT is off.
        public static long UnreadTotal()
        {
            Load();
            if (!GV.Truthy(L.Settings.Get("friend_chat", true)))
                return 0;
            long n = 0;
            foreach (KeyValuePair<string, object> kv in Store)
            {
                if (L.IsFriend(kv.Key) && !L.IsBlocked(kv.Key))
                    n += GV.Int(((GDict)kv.Value)["unread"]);
            }
            return n;
        }

        /// A message's first words for a short notice: the whole text when it fits in max_len characters,
        /// else the words that fit (a word cut in two is left out when a space comes after half of it)
        /// and "...".
        public static string FirstWords(string text, long maxLen = 34)
        {
            int length = GStr.Length(text);
            if (length <= maxLen)
                return text;
            string cut = GStr.Substr(text, 0, Chars(maxLen));
            long sp = RFindSpace(cut);
            if (At(text, maxLen, length) != " " && sp >= maxLen * 0.5)
                cut = GStr.Substr(cut, 0, Chars(sp));
            return GStr.StripEdges(cut) + "...";
        }

        /// s.rfind(" "): the code point index of the last space, -1 when there is none.
        static long RFindSpace(string s)
        {
            int at = s.LastIndexOf(' ');
            return at < 0 ? -1 : GStr.Length(s.Substring(0, at));
        }

        /// s[i] (Godot indexes a String by code point; a negative index counts from the end); "" outside it, where
        /// Godot stops the function with an error.
        static string At(string s, long i, int length)
        {
            if (i < 0)
                i += length;
            return i >= 0 && i < length ? GStr.Substr(s, (int)i, 1) : "";
        }

        /// What all the unread counts are, in one string (a list redraws when it changes).
        public static string UnreadKey()
        {
            Load();
            var parts = new List<string>();
            foreach (KeyValuePair<string, object> kv in Store)
            {
                long n = GV.Int(((GDict)kv.Value)["unread"]);
                if (n > 0)
                    parts.Add(GStr.Left(kv.Key, 6) + n.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join(",", parts);
        }

        public static void MarkRead(string id)
        {
            Load();
            GDict e = Of(id);
            if (e != null && GV.Int(e["unread"]) > 0)
            {
                e["unread"] = 0L;
                Save();
            }
        }

        public static long LastReceived(string id)
        {
            Load();
            GDict e = Of(id);
            return e != null ? GV.Int(e["last"]) : 0;
        }

        public static long LastSent(string id)
        {
            Load();
            GDict e = Of(id);
            return e != null ? GV.Int(e["sent"]) : 0;
        }

        /// A friend's public key as last seen (their messages and card carry it): their id is its hash.
        public static string CachedKey(string id)
        {
            Load();
            GDict e = Of(id);
            string pk = e != null ? GV.Str(e["pk"]) : "";
            return pk != "" && GStr.Left(GStr.Sha256Text(pk), 32) == id ? pk : "";
        }

        public static void CacheKey(string id, string pk)
        {
            if (GStr.Left(GStr.Sha256Text(pk), 32) != id || CachedKey(id) == pk)
                return;
            Entry(id)["pk"] = pk;
            Save();
        }

        /// Forgets a player's messages (they were removed as a friend or blocked). What chat.json held under their id
        /// that this version did not read goes with them.
        public static void Forget(string id)
        {
            Load();
            bool had = Store.Erase(id);
            KeptFields.Erase(id);
            if (KeptEntries.Erase(id) || had)
                Save();
        }

        /// DELETE MY DATA's chats (settings_account.gd forget_everything sets `NetChat._store = {}` and
        /// `NetChat._loaded = true`): an empty store that is not read from the file again, and nothing of what chat.json
        /// held. Like Godot's, it does not read chat.json, so it never quarantines it: a quarantine copy is the player's
        /// chats in one more file. erase_files deletes chat.json, its .bak and its .tmp FLUSH_S later; until then a
        /// chat.json this run kept as it is (or did not read) stays so (PLAN 2.5b: a message that comes in between is
        /// kept in memory), and once chat.json and its .bak are gone the store is written as Godot writes it
        /// (KeptAsItIs).
        /// INTEGRATOR NOTE (ui: settings_account.gd erase_files; data: CarryOver and the PLAN 2.5a snapshot): Godot's
        /// erase_files keeps every quarantine copy (the extension of "chat.json.unreadable-<ms>" is "unreadable-<ms>",
        /// not one of its SAVE_EXTENSIONS), and a load earlier in the run may have made one, holding the chats: the
        /// ported erase_files must delete the <save>.unreadable-<ms> copies too, and PLAN must say what DELETE MY DATA
        /// does with files/godot_snapshot_<versionCode>/ (it holds chat.json, the profile and the identity key).
        public static void ForgetAll()
        {
            WaitsForErase = ReadOnlyFile;           // (true also when the file was not read in this run: fail closed)
            Loaded = true;
            Store = new GDict();
            KeptKeys = new GDict();
            KeptFields = new GDict();
            KeptEntries = new GDict();
            NotSavedSaid = false;
        }

        /// PLAN 2.5 b, c: whether chat.json is kept as it is in this run: it could not be read (in the migration window)
        /// or a newer game wrote it (GameState.Unreadable says why; CarryOver.NOTICE is what the player sees). New
        /// messages are then kept in memory only. After DELETE MY DATA it turns false once chat.json and its .bak are
        /// gone (ForgetAll). Also true in an automated run, which never writes it.
        public static bool FileReadOnly
        {
            get
            {
                Load();
                return KeptAsItIs();
            }
        }

        // ---------------------------------------------------------------- team / room chat
        // The TEAM chat (a group's) and the ROOM chat (a custom room's: a room is a group too): text over
        // the group room's own end-to-end encryption (Cloud.send_group_chat, "gchat"), at most FRIEND_MAX
        // characters, one message a second from a phone (the others drop faster ones: Cloud's group rate).
        // Kept in memory only, for the group it was said in (a new group starts empty): [[ts, mine, name,
        // text, sender id], ...], the last HISTORY_MAX (the id: what a ROOM chat's [HOST] goes by, never the
        // name, which any player may take). [C#: the lines of a player muted or blocked here are left out and not
        // counted, for every view that reads them (the chat window, the lobby's strip and counts, the room's page), and
        // are there again once that is lifted.]

        /// _group's {"gid", "msgs", "unread"}.
        sealed class GroupChat
        {
            public readonly string Gid;
            public readonly List<object> Msgs = new List<object>();
            public long Unread;

            public GroupChat(string gid) => Gid = gid;
        }

        static GroupChat Group = new GroupChat("");

        public static void GroupAdd(string gid, long ts, bool mine, string who, string text, string from = "")
        {
            if (Group.Gid != gid)
                Group = new GroupChat(gid);
            List<object> msgs = Group.Msgs;
            msgs.Add(new List<object> { ts, mine, who, text, from });
            while (msgs.Count > HISTORY_MAX)
                msgs.RemoveAt(0);
            if (!mine)
                Group.Unread = Math.Min(Group.Unread + 1, HISTORY_MAX);
        }

        /// The group's messages, oldest first ([] for another group than the one they were said in).
        public static List<object> GroupMessages(string gid)
        {
            var said = new List<object>();
            if (gid != "" && Group.Gid == gid)
            {
                foreach (object line in Group.Msgs)
                {
                    if (!Hidden((List<object>)line))
                        said.Add(line);
                }
            }
            return said;
        }

        public static long GroupUnread(string gid)
        {
            if (gid == "" || Group.Gid != gid)
                return 0;
            long unread = Group.Unread, theirs = 0;
            for (int i = Group.Msgs.Count - 1; i >= 0 && theirs < Group.Unread; i--)      // (the newest ones are the unread)
            {
                var line = (List<object>)Group.Msgs[i];
                if ((bool)line[1])
                    continue;
                theirs++;
                if (Hidden(line))
                    unread--;
            }
            return unread;
        }

        /// A line of a player this phone's player muted or blocked.
        static bool Hidden(List<object> line)
        {
            var from = (string)line[4];
            return !(bool)line[1] && !string.IsNullOrEmpty(from) && (NetVoice.MutedThisSession(from) || (Link != null && Link.IsBlocked(from)));
        }

        public static void GroupMarkRead(string gid)
        {
            if (Group.Gid == gid)
                Group.Unread = 0;
        }

        /// Tests: an empty, unsaved store (it is not read from chat.json; a message added then is written to it, as in
        /// Godot's tests).
        public static void ResetForTest()
        {
            Store = new GDict();
            Group = new GroupChat("");
            Loaded = true;
            ReadOnlyFile = false;
            WaitsForErase = false;
            NotSavedSaid = false;
            KeptKeys = new GDict();
            KeptFields = new GDict();
            KeptEntries = new GDict();
        }

        // --- tests only ---------------------------------------------------------------------------------------------

        /// The store as it is (make_social.gd reads NetChat._store).
        internal static GDict StoreForTests => Store;

        /// _load(), as make_social.gd calls it.
        internal static void LoadForTests() => Load();

        /// The next call reads chat.json again (make_social.gd: `NC.set("_store", {})` and `NC.set("_loaded", false)`).
        internal static void Unload()
        {
            Store = new GDict();
            Loaded = false;
            ReadOnlyFile = true;
            WaitsForErase = false;
            NotSavedSaid = false;
            KeptKeys = new GDict();
            KeptFields = new GDict();
            KeptEntries = new GDict();
        }

        static ReadOnlyCollection<string> Texts(params string[] items) => Array.AsReadOnly(items);
    }
}
