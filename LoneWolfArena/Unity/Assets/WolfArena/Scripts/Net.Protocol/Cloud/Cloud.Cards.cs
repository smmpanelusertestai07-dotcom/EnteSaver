// Social lane, STEP 2c: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.Cards.cs, ported from scripts/cloud.gd at the
// Godot pin 19eeff1 (Tools/ported_from/social.txt): "player cards (ALL PLAYERS)" (cloud.gd 2880-3217 without the identity
// block 2900-2960, which is Cloud.Identity.cs's): start_directory, stop_directory, card_text, card2_text, card3_text,
// my_card, career_summary, career_text, career_from, card_key, waiting_text, _publish_card, card_json, _publish_waiting,
// waiting_msg, _on_card, _check_card and _on_waiting; and requests_allowed (cloud.gd 2351-2355: the FRIEND REQUESTS
// setting _on_waiting reads). What they keep is Cloud.cs's (directory, _dir_wants, _dir_queue, _card_t, _card_sig,
// _card_ts, peers, friend_requests) and the profile's (GameState's); the section's consts (CARD_REFRESH_S,
// CARD_MAX_AGE_S, MAX_DIRECTORY, CAREER_KEYS and the rest) are Cloud.cs's too, _sign_with (3071) is Cloud.Identity.cs's
// SignWith, and the signals directory_changed and friends_changed are Cloud.cs's DirectoryChanged and FriendsChanged
// (all the relay lane's). Held to the Godot tests by Tests/Net.Protocol/Social/CloudCardsTests.cs, and to Godot's own
// answers (its cards and their signatures included) by CloudCardsGoldenTests.cs.
// The C# differences:
// - THE RULE (GameState.ProfileToShare; Tools/ported_from/data.txt): my_card reads ProfileToShare(), never Profile, with
//   the level LevelOf(it) and the career summary of it, and waiting_msg its name: a profile.json that did not verify
//   (it stays on the phone, read-only) shows a new install's card with the player's name, whatever the file holds.
// - my_card and requests_allowed are instance methods (Godot's statics read the Game autoload: here the Cloud's
//   GameState). A Cloud made without a GameState (the relay lane's test rigs; the game's Cloud always has one) takes no
//   part in the cards: my_card is {} and its card_key "", _publish_card does nothing (_card_t left as it is),
//   _check_card lists nothing, _on_waiting takes nothing, _publish_waiting sends nothing, requests_allowed is false.
// - THE CARRY-OVER WINDOW (Cloud.Friends.cs's top): while the profile is read-only, _on_waiting does in memory what
//   Godot does, but the request or answer it read stays on the relay (TakenOffRelay), read again at each connection
//   until the profile can keep what it did.
// - Where Godot would stop with a script error on a value of the code's own making (a card or profile field that is
//   missing, a career that is no dictionary), this reads it with Get and goes on with the empty value.
// - int(Time.get_unix_time_from_system()) is GV.Int of the IClock's UnixTime; int(x) and %d of a float truncate
//   (GV.Int); Godot's int arithmetic wraps (unchecked here).
// - UNITY ONLY (Tools/ported_from/gap_social.txt A FRIEND BY THE WHOLE ID): AskCard and CardAsked, one player's card asked for
//   by the whole ID. Godot finds only the players it sees online and the MAX_DIRECTORY newest cards.
// - PER FRAME: _process asks card_key(my_card()) != _card_sig every frame, which builds the card each time.
//   CardChanged() answers the same without building it: nothing is allocated (for the frame in Cloud.Connection.cs).
using System;
using System.Collections.Generic;
using System.Globalization;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Core.Rules;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    /// One player's card asked for by the whole ID (Cloud.AskCard), and what came of it.
    sealed class CardAsk
    {
        /// How long the answer may take once the relay took the ask: it hands over the card it keeps right behind its SUBACK.
        internal const long ANSWER_MS = 1000;
        /// How often the relay is asked before nobody has the ID: what it hands one phone at once has an end, and every player's
        /// card (StartDirectory) may have used that up a moment before.
        internal const int TIMES = 2;

        internal string Id = "";         // the player asked for ("" nobody)
        internal string State = "";      // "asking", "here", "none"; "" nobody asked for
        internal int Times;              // how often the relay was asked for them on this link
        internal long Pid = -1;          // the SUBSCRIBE the relay has not taken yet: its packet id (-1 none)
        internal long TakenMs;           // when it took it (the tick clock)
    }

    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- player cards (ALL PLAYERS) (cloud.gd 2880-3217)

        /// Someone wants every player card the relay keeps: `by` names who (the ONLINE window "window",
        /// PROFILE's BLOCKED and the cards it opens "profile"); the cards are listened to while anyone
        /// does, so one closing does not cut off the other.
        public void StartDirectory(string by = "window")
        {
            bool first = DirWants.IsEmpty();
            DirWants[by] = true;
            if (first && Connected)
                Subscribe(ROOT + "/p/+");
        }

        public void StopDirectory(string by = "window")
        {
            if (!DirWants.Erase(by) || !DirWants.IsEmpty())
                return;
            DirQueue.Clear();
            if (Connected)
                Unsubscribe(ROOT + "/p/+");
        }

        /// What a v1 card signs ("sig"): the player's id, name, outfit and the card's time.
        public static string CardText(string id, string who, string bundle, long ts) =>
            "card|" + id + "|" + who + "|" + bundle + "|" + Digits(ts);

        /// What a v2 card signs ("sig2"): every field it shows, so changing any of them breaks it.
        public static string Card2Text(string id, string who, string bundle, string avatar, string banner, long level,
            string signature, long ts) =>
            "card2|" + id + "|" + who + "|" + bundle + "|" + avatar + "|" + banner + "|" + Digits(level) + "|" + signature + "|" + Digits(ts);

        /// What a v3 card signs ("sig3"): every v2 field and the career summary (career_text).
        public static string Card3Text(string id, string who, string bundle, string avatar, string banner, long level,
            string signature, string career, long ts) =>
            "card3|" + id + "|" + who + "|" + bundle + "|" + avatar + "|" + banner + "|" + Digits(level) + "|" + signature + "|" + career
            + "|" + Digits(ts);

        /// Everything this phone's card shows besides its id, public key and time: the whole public part
        /// of the profile (name, outfit, profile picture, name card banner, level, signature line and,
        /// with SHOW MY CAREER on, the career summary; {} with it off). [C#: of ProfileToShare(); {} without
        /// a GameState (the top).]
        public GDict MyCard()
        {
            if (game == null)
                return new GDict();
            GDict p = game.ProfileToShare();
            return new GDict
            {
                { "name", GV.Str(p.Get("name", "")) }, { "bundle", GV.Str(p.Get("bundle", "")) },
                { "avatar", GV.Str(p.Get("avatar", "")) }, { "banner", GV.Str(p.Get("banner", "")) },
                { "level", GMath.Clampi(GameState.LevelOf(p), 1, CARD_LEVEL_MAX) }, { "signature", GV.Str(p.Get("signature", "")) },
                { "career", ShowCareer() ? CareerSummary(p) : new GDict() },
            };
        }

        /// [C#] bool(Game.settings.get("show_career", true)) (SHOW MY CAREER), read without boxing a default.
        bool ShowCareer() => !game.Settings.TryGetValue("show_career", out object v) || GV.Truthy(v);

        /// The career summary a v3 card carries (the CAREER tab's lifetime numbers): matches, wins, kills,
        /// kd = 100 x kills per death (the kills themselves before the first death, -1 with neither) and
        /// hs = headshots per hit in % (-1 without a hit), all whole numbers.
        public static GDict CareerSummary(GDict p)
        {
            Career(p, out long matches, out long wins, out long kills, out long kd, out long hs);
            return new GDict { { "matches", matches }, { "wins", wins }, { "kills", kills }, { "kd", kd }, { "hs", hs } };
        }

        /// [C#] career_summary's five numbers of profile p, nothing allocated (CardChanged's too); p null is a new
        /// install's profile (every counter 0: ProfileToShare's when the profile did not verify).
        static void Career(GDict p, out long matches, out long wins, out long kills, out long kd, out long hs)
        {
            matches = CareerCount(p, "matches");
            wins = GMath.Mini(CareerCount(p, "wins"), matches);
            kills = CareerCount(p, "kills");
            long deaths = CareerCount(p, "deaths");
            long headshots = CareerCount(p, "headshots");
            long hits = CareerCount(p, "hits");
            kd = kills == 0 && deaths == 0 ? -1 : GMath.Roundi(100.0 * kills / GMath.Maxi(deaths, 1));
            hs = hits == 0 ? -1 : GMath.Clampi(GMath.Roundi(100.0 * headshots / hits), 0, 100);
        }

        /// [C#] One counter of career_summary: clampi(int(v), 0, COUNTER_MAX) for a number, else 0.
        static long CareerCount(GDict p, string k) =>
            p?.Get(k) is object v && GV.IsNum(v) ? GMath.Clampi(GV.Int(v), 0, GameState.COUNTER_MAX) : 0;

        /// A career summary in the signed text: "-" when hidden ({}), else its five numbers.
        public static string CareerText(GDict c)
        {
            if (c == null || c.IsEmpty())
                return "-";
            return Digits(IntOrZero(c.Get("matches"))) + "," + Digits(IntOrZero(c.Get("wins"))) + "," + Digits(IntOrZero(c.Get("kills")))
                + "," + Digits(IntOrZero(c.Get("kd"))) + "," + Digits(IntOrZero(c.Get("hs")));
        }

        /// A card's career summary from untrusted data: {} (hidden) or the five whole numbers in range;
        /// null when it is anything else (the card is rejected).
        public static GDict CareerFrom(object v)
        {
            if (!(v is GDict d))
                return null;
            if (d.IsEmpty())
                return new GDict();
            if (d.Count != CAREER_KEYS.Count)
                return null;
            var result = new GDict();
            for (int i = 0; i < CAREER_KEYS.Count; i++)
            {
                string k = CAREER_KEYS[i];
                object x = d.Get(k);
                if (!GV.IsNum(x) || GV.Float(x) != GMath.Floorf(GV.Float(x)))
                    return null;
                double lo = k == "kd" || k == "hs" ? -1.0 : 0.0;
                double hi = k == "hs" ? 100.0 : GameState.COUNTER_MAX * 100.0;
                if (GV.Float(x) < lo || GV.Float(x) > hi)
                    return null;
                result[k] = GV.Int(x);
            }
            if ((long)result["wins"] > (long)result["matches"])
                return null;
            return result;
        }

        /// A card's content in one string: a change of any field publishes the card again. [C#: "" for {}, the
        /// card of a Cloud without a GameState (the top).]
        public static string CardKey(GDict c)
        {
            if (c == null || c.IsEmpty())
                return "";
            return GV.Str(c.Get("name", "")) + "|" + GV.Str(c.Get("bundle", "")) + "|" + GV.Str(c.Get("avatar", "")) + "|"
                + GV.Str(c.Get("banner", "")) + "|" + Digits(IntOrZero(c.Get("level"))) + "|" + GV.Str(c.Get("signature", "")) + "|"
                + CareerText(c.Get("career") as GDict);
        }

        public static string WaitingText(string kind, string from, string to, long ts) => kind + "|" + from + "|" + to + "|" + Digits(ts);

        /// (_publish_card) [C#: without a GameState nothing, _card_t left as it is (the top).]
        internal void PublishCard()
        {
            if (game == null)
                return;
            CardT = CARD_REFRESH_S;
            if (!Connected || Key == null || MyId == "")
                return;
            GDict c = MyCard();
            CardSig = CardKey(c);
            CardTs = GMath.Maxi(GV.Int(clock.UnixTime), CardTs + 1);
            Publish(ROOT + "/p/" + MyId, GStr.Utf8(CardJson(c, MyId, PkPem, CardTs, Key)), true);
        }

        /// A signed card as published (`key` is the private key of `pk`; tests make cards with it too): v3
        /// when `c` has a "career" (my_card always has), else v2.
        public static string CardJson(GDict c, string id, string pk, long ts, CryptoKey key)
        {
            string who = GV.Str(c.Get("name", ""));
            string b = GV.Str(c.Get("bundle", ""));
            string avatar = GV.Str(c.Get("avatar", ""));
            string banner = GV.Str(c.Get("banner", ""));
            long level = IntOrZero(c.Get("level"));
            string signature = GV.Str(c.Get("signature", ""));
            var d = new GDict
            {
                { "t", "card" }, { "v", 2L }, { "id", id }, { "name", who }, { "bundle", b }, { "avatar", avatar }, { "banner", banner },
                { "level", level }, { "signature", signature }, { "pk", pk }, { "ts", ts }, { "sig", SignWith(key, CardText(id, who, b, ts)) },
                { "sig2", SignWith(key, Card2Text(id, who, b, avatar, banner, level, signature, ts)) },
            };
            if (c.Get("career") is GDict career)
            {
                d["v"] = 3L;
                d["career"] = career.Duplicate();
                d["sig3"] = SignWith(key, Card3Text(id, who, b, avatar, banner, level, signature, CareerText(career), ts));
            }
            return GodotJson.Stringify(d);
        }

        /// A friend request ("frq") or its acceptance ("fra") for `to`, signed (waiting_text): it waits
        /// for them as a retained message, which a phone that is online takes at once (every phone listens
        /// to its own requests and answers), and goes to their inbox as well, the same signed message.
        internal void PublishWaiting(string kind, string to)
        {
            if (game == null || !Connected || Key == null)
                return;
            GDict msg = WaitingMsg(kind, to);
            Publish(ROOT + (kind == "frq" ? "/fr/" : "/fa/") + to + "/" + MyId, GStr.Utf8(GodotJson.Stringify(msg)), true);
            if (Peers.Has(to))
                PublishJson(ROOT + "/u/" + to, msg);
        }

        /// The signed friend request or answer of this phone for `to`. [C#: the name is ProfileToShare()'s (the top).]
        public GDict WaitingMsg(string kind, string to)
        {
            long ts = GV.Int(clock.UnixTime);
            return new GDict
            {
                { "t", kind }, { "from", MyId }, { "to", to }, { "name", game != null ? GV.Str(game.ProfileToShare().Get("name", "")) : "" },
                { "pk", PkPem }, { "ts", ts }, { "sig", Sign(WaitingText(kind, MyId, to, ts)) },
            };
        }

        /// (_on_card) A card off the relay waits for its signature check (CARDS_PER_FRAME a frame) while anyone wants
        /// the cards; an empty one (the relay forgot it) takes the player off ALL PLAYERS.
        internal void OnCard(string topic, byte[] payload)
        {
            if (payload.Length == 0)
            {
                string gone = Slice(topic, 3);
                if (gone == cardAsk.Id && cardAsk.State == "here")
                    cardAsk.State = "none";
                if (Directory.Erase(gone))
                    DirectoryChanged?.Invoke();
                return;
            }
            if (cardAsk.State == "asking" && Slice(topic, 3) == cardAsk.Id)
            {
                CheckCard(payload);
                if (Directory.Has(cardAsk.Id))
                    AskOver("here");
                return;
            }
            if (!DirWants.IsEmpty() && DirQueue.Count < MAX_DIRECTORY * 2)
                DirQueue.Add(payload);
        }

        // ---------------------------------------------------------------- [Unity only] one player's card, by the whole ID

        readonly CardAsk cardAsk = new CardAsk();

        /// Asks the relay for the card of the player `id` alone, whether this phone sees them or not, and keeps it in the
        /// directory while they are the one asked for ("": nobody any more). DirectoryChanged says when CardAsked changes. The
        /// relay keeps no card of a player who was not online for RELAY_KEEP_DAYS.
        public void AskCard(string id)
        {
            if (!IsIdText(id) || id == MyId)
                id = "";
            if (id == cardAsk.Id && cardAsk.State != "none")
                return;                          // (on its way, or here)
            if (cardAsk.State == "asking")
                StopAsking();
            cardAsk.Id = id;
            cardAsk.State = id == "" ? "" : Directory.Has(id) ? "here" : "asking";
            cardAsk.Times = 0;
            cardAsk.Pid = -1;
            cardAsk.TakenMs = clock.TicksMs;
            if (cardAsk.State == "asking" && Connected)
                AskRelay();                      // (else as soon as there is a link: _on_connack)
        }

        /// What came of asking for the card of `id`: "asking", "here" (in the directory), "none" (the relay has none), or "" when
        /// it is not the one asked for.
        public string CardAsked(string id) => !string.IsNullOrEmpty(id) && id == cardAsk.Id ? cardAsk.State : "";

        string AskTopic() => ROOT + "/p/" + cardAsk.Id;

        void AskRelay()
        {
            StopAsking();                        // (what this phone listens to already brings nothing again)
            cardAsk.Times++;
            Subscribe(AskTopic());
            cardAsk.Pid = Pid;
        }

        void StopAsking()
        {
            string topic = AskTopic();
            if (Connected && Subs.Has(topic))
                Unsubscribe(topic);
        }

        void AskOver(string state)
        {
            StopAsking();
            cardAsk.State = state;
            cardAsk.Pid = -1;
            DirectoryChanged?.Invoke();
        }

        /// A new link (_on_connack): what was asked for is asked for again.
        internal void AskLinked()
        {
            if (cardAsk.State != "asking")
                return;
            cardAsk.Times = 0;
            AskRelay();
        }

        /// The relay took a SUBSCRIBE (its SUBACK's packet id): from here on its answer counts.
        internal void OnSuback(int pid)
        {
            if (cardAsk.Pid < 0 || pid != cardAsk.Pid)
                return;
            cardAsk.Pid = -1;
            cardAsk.TakenMs = clock.TicksMs;
        }

        /// Every frame while connected.
        internal void TickAsk(long now)
        {
            if (cardAsk.State != "asking" || cardAsk.Pid >= 0 || now - cardAsk.TakenMs < CardAsk.ANSWER_MS)
                return;
            if (cardAsk.Times < CardAsk.TIMES)
                AskRelay();
            else
                AskOver("none");
        }

        /// DELETE MY DATA (forget_me): nobody is asked for any more.
        void ForgetAsk()
        {
            cardAsk.Id = "";
            cardAsk.State = "";
            cardAsk.Pid = -1;
        }

        /// A card off the relay (any player can publish one): checked field by field, its signature verified
        /// (v2: "sig2" over every field; a card without "v" is v1: "sig" over the name, outfit and time),
        /// then listed with every shown value cleaned. A card over MAX_MESSAGE bytes, wrong types, an
        /// over-long field, a "|" inside a v2 field (it would blur where the signed fields part) or a level
        /// that is not a whole number from 0 up reject the whole card; an avatar or banner this build does
        /// not have shows as the default one (a newer build may have more; a newer build's look keeps its id:
        /// GameState.KeepAvatar, SaveTables.BundleInfoId), the level is kept to
        /// 1..CARD_LEVEL_MAX and the signature goes through Game.clean_text (SIGNATURE_MAX).
        internal void CheckCard(byte[] payload)
        {
            if (game == null || payload.Length > MAX_MESSAGE)
                return;
            if (!(GodotJson.ParseString(GStr.FromUtf8(payload)) is GDict d) || GV.Str(d.Get("t", "")) != "card")
                return;
            if (!(d.Get("id") is string id) || !(d.Get("name") is string who) || !(d.Get("bundle") is string bundle)
                || !(d.Get("pk") is string pk) || !(d.Get("sig") is string sig))
                return;
            object tsValue = d.Get("ts");
            if (!GV.IsNum(tsValue))
                return;
            object ver = d.Get("v", 1L);
            if (!GV.IsNum(ver) || (d.Has("v") && GV.Float(ver) < 2.0))
                return;
            bool v2 = GV.Float(ver) >= 2.0;
            bool v3 = GV.Float(ver) >= 3.0;
            long level = 0;
            GDict career = new GDict();
            string sig3 = "";
            if (v3)
            {
                career = CareerFrom(d.Get("career"));
                if (career == null || !(d.Get("sig3") is string s3))
                    return;
                sig3 = s3;
            }
            string avatar = "", banner = "", signature = "", sig2 = "";
            if (v2)
            {
                if (!(d.Get("avatar") is string a) || !(d.Get("banner") is string bn) || !(d.Get("signature") is string sg)
                    || !(d.Get("sig2") is string s2))
                    return;
                avatar = a;
                banner = bn;
                signature = sg;
                sig2 = s2;
                if (!CardFieldOk(who, false) || !CardFieldOk(bundle, false) || !CardFieldOk(avatar, true) || !CardFieldOk(banner, true)
                    || !CardFieldOk(signature, true))
                    return;
                object lv = d.Get("level");
                if (!GV.IsNum(lv) || GV.Float(lv) != GMath.Floorf(GV.Float(lv)) || GV.Float(lv) < 0.0 || GV.Float(lv) > 1.0e9)
                    return;
                level = GV.Int(lv);
            }
            long ts = GV.Int(tsValue);
            long now = GV.Int(clock.UnixTime);
            if (id == MyId || id != GStr.Left(GStr.Sha256Text(pk), 32) || ts > now + 600 || unchecked(now - ts) > CARD_MAX_AGE_S)
                return;
            if (Directory.Get(id) is GDict known && IntOrZero(known.Get("ts")) >= ts)
                return;
            if (v3)
            {
                if (!VerifySigned(pk, Card3Text(id, who, bundle, avatar, banner, level, signature, CareerText(career), ts), sig3))
                    return;
            }
            else if (v2)
            {
                if (!VerifySigned(pk, Card2Text(id, who, bundle, avatar, banner, level, signature, ts), sig2))
                    return;
            }
            else if (!VerifySigned(pk, CardText(id, who, bundle, ts), sig))
            {
                return;
            }
            string clean = game.CleanName(who);
            Directory[id] = new GDict
            {
                { "name", clean != "" ? clean : "PLAYER" }, { "bundle", SaveTables.BundleInfoId(bundle) }, { "pk", pk }, { "ts", ts },
                { "v", v3 ? 3L : (v2 ? 2L : 1L) }, { "career", career },
                { "avatar", GameState.KeepAvatar(avatar) },
                { "banner", GameState.BANNERS.Contains(banner) ? banner : GV.Str(GameState.DEFAULT_PROFILE["banner"]) },
                { "level", v2 ? GMath.Clampi(level, 1, CARD_LEVEL_MAX) : 0L },
                { "signature", v2 ? game.CleanText(signature, GameState.SIGNATURE_MAX) : "" },
            };
            if (Directory.Count > MAX_DIRECTORY)
            {
                string oldest = "";
                long oldestTs = 0;
                foreach (KeyValuePair<string, object> e in Directory)
                {
                    if (e.Key == cardAsk.Id)
                        continue;                // [Unity only] (the player searched for stays)
                    long t = IntOrZero((e.Value as GDict)?.Get("ts"));
                    if (oldest == "" || t < oldestTs)
                    {
                        oldest = e.Key;
                        oldestTs = t;
                    }
                }
                Directory.Erase(oldest);
            }
            if (game.IsFriend(id))
                NetChat.CacheKey(id, pk);           // [Unity only] (their chat needs it while they are offline: FriendKey)
            if (clean != "" && game.IsFriend(id) && (game.Profile.Get("friends") as GDict)?.Get(id) is GDict friend
                && GV.Str(friend.Get("name", "")) != clean)
                game.AddFriend(id, clean);          // a friend's new name
            DirectoryChanged?.Invoke();
        }

        /// [C#] _check_card's rule for a text a v2 card shows: no "|" (it would blur where the signed fields part) and,
        /// `limited` (all but the name and the outfit), CARD_FIELD_MAX characters at most.
        static bool CardFieldOk(string t, bool limited) => t.IndexOf('|') < 0 && (!limited || GStr.Length(t) <= CARD_FIELD_MAX);

        /// A signed friend request or answer that waited for this phone (retained): checked, used once,
        /// then deleted from the relay. `charged`: it came through the inbox, whose budget it has passed.
        internal void OnWaiting(bool isRequest, string from, GDict d, bool charged = false)
        {
            if (game == null)
                return;                              // [C#: no GameState, no friends (the top)]
            string kind = isRequest ? "frq" : "fra";
            string topic = ROOT + (isRequest ? "/fr/" : "/fa/") + MyId + "/" + from;
            if (!(d.Get("from") is string sender) || !(d.Get("to") is string to) || !(d.Get("name") is string name)
                || !(d.Get("pk") is string pk) || !(d.Get("sig") is string sig))
                return;
            object tsValue = d.Get("ts");
            if (!GV.IsNum(tsValue) || GV.Str(d.Get("t", "")) != kind)
                return;
            long ts = GV.Int(tsValue);
            long now = GV.Int(clock.UnixTime);
            if (sender != from || to != MyId || from == MyId || from != GStr.Left(GStr.Sha256Text(pk), 32) || ts > now + 600
                || unchecked(now - ts) > REQUEST_MAX_AGE_S)
                return;
            if (!charged && !InboxTake(kind, from))
                return;                              // (one waiting on the relay stays there: read at the next connection)
            if (!VerifySigned(pk, WaitingText(kind, from, MyId, ts), sig))
                return;
            string who = game.CleanName(name);
            // [C#] TakenOffRelay: the relay's copy is deleted as Godot deletes it, but kept there while the profile is
            // read-only (Cloud.Friends.cs's top: the carry-over window), so what it does here is done again after a
            // restart (an accepted request of this phone's is a friend again, its answer read again).
            if (isRequest)
            {
                if (game.IsFriend(from))
                {
                    TakenOffRelay(topic);
                    PublishWaiting("fra", from);            // already friends: answer yes again
                }
                else if (game.IsBlocked(from) || !RequestsAllowed())
                {
                    TakenOffRelay(topic);                   // ignored: deleted unanswered, never shown
                }
                else if (!FriendRequests.Has(from) && FriendRequests.Count < GameState.MAX_REQUESTS)
                {
                    FriendRequests[from] = new GDict { { "name", who != "" ? who : "PLAYER" }, { "t", ts } };
                    game.SaveProfile();
                    FriendsChanged?.Invoke();
                }
            }
            else
            {
                TakenOffRelay(topic);
                if (FriendOut().Has(from))
                    BecameFriends(from, who);
            }
        }

        // ---------------------------------------------------------------- friends (cloud.gd 2351-2355)

        /// FRIEND REQUESTS (setting friend_requests): off, a request (straight or waiting on the relay) is
        /// ignored: not listed, not answered, its waiting copy deleted. A friend's own request still gets
        /// its yes again; the requests already listed stay to be answered. [C#: false without a GameState.]
        public bool RequestsAllowed() => game != null && !turnsAway && (!game.Settings.TryGetValue("friend_requests", out object v) || GV.Truthy(v));

        // ---------------------------------------------------------------- [C#] per frame

        /// card_key(my_card()) != _card_sig, which _process asks every frame, without building the card: nothing is
        /// allocated. The fields are read where my_card reads them (ProfileToShare(): Profile while it verified, else
        /// a new install's profile with the player's name: GameState.DEFAULT_PROFILE's values, LevelOf and Career of
        /// null) and matched against _card_sig piece by piece. A value no sanitized profile holds (one that is not
        /// text; a name of an unverified profile that sanitizing would change) takes card_key(my_card()) itself.
        internal bool CardChanged()
        {
            if (game == null)
                return CardSig.Length != 0;          // (my_card {}: card_key "")
            GDict own = game.ProfileVerified ? game.Profile : null;
            if (!(game.Profile.Get("name", "") is string name) || (own == null && !PlainName(name))
                || !(Shown(own, "bundle") is string bundle) || !(Shown(own, "avatar") is string avatar)
                || !(Shown(own, "banner") is string banner) || !(Shown(own, "signature") is string signature))
                return CardKey(MyCard()) != CardSig;
            string s = CardSig;
            int at = 0;
            bool same = SigText(s, ref at, name) && SigChar(s, ref at, '|') && SigText(s, ref at, bundle) && SigChar(s, ref at, '|')
                && SigText(s, ref at, avatar) && SigChar(s, ref at, '|') && SigText(s, ref at, banner) && SigChar(s, ref at, '|')
                && SigDigits(s, ref at, GMath.Clampi(GameState.LevelOf(own), 1, CARD_LEVEL_MAX)) && SigChar(s, ref at, '|')
                && SigText(s, ref at, signature) && SigChar(s, ref at, '|');
            if (same && ShowCareer())
            {
                Career(own, out long matches, out long wins, out long kills, out long kd, out long hs);
                same = SigDigits(s, ref at, matches) && SigChar(s, ref at, ',') && SigDigits(s, ref at, wins) && SigChar(s, ref at, ',')
                    && SigDigits(s, ref at, kills) && SigChar(s, ref at, ',') && SigDigits(s, ref at, kd) && SigChar(s, ref at, ',')
                    && SigDigits(s, ref at, hs);
            }
            else if (same)
            {
                same = SigChar(s, ref at, '-');
            }
            return !same || at != s.Length;
        }

        /// [C#] A text field of the card my_card shows: Profile's while it verified, else a new install's.
        static object Shown(GDict own, string k) => own != null ? own.Get(k, "") : GameState.DEFAULT_PROFILE[k];

        /// [C#] Whether sanitizing a profile keeps the name `n` as it is (Game.clean_name: upper-case A-Z, 0-9, space,
        /// _ - . and NAME_MAX at most, no space at either end; not empty, which reads as ROOKIE): a profile that did
        /// not verify always holds such a name (sanitized as it loaded, then read-only).
        static bool PlainName(string n)
        {
            if (n.Length == 0 || n.Length > GameState.NAME_MAX || n[0] == ' ' || n[n.Length - 1] == ' ')
                return false;
            foreach (char ch in n)
            {
                if (!((ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9') || ch == ' ' || ch == '_' || ch == '-' || ch == '.'))
                    return false;
            }
            return true;
        }

        /// [C#] CardChanged's matching: the text `t` at `at` in `s`, then past it.
        static bool SigText(string s, ref int at, string t)
        {
            if (s.Length - at < t.Length || string.CompareOrdinal(s, at, t, 0, t.Length) != 0)
                return false;
            at += t.Length;
            return true;
        }

        /// [C#] CardChanged's matching: the character `ch` at `at` in `s`, then past it.
        static bool SigChar(string s, ref int at, char ch)
        {
            if (at >= s.Length || s[at] != ch)
                return false;
            at++;
            return true;
        }

        /// [C#] CardChanged's matching: `v` as %d writes it ("-" and the digits) at `at` in `s`, then past it.
        static bool SigDigits(string s, ref int at, long v)
        {
            if (v < 0 && !SigChar(s, ref at, '-'))
                return false;
            ulong m = v < 0 ? unchecked((ulong)(-(v + 1)) + 1UL) : (ulong)v;
            ulong div = 1;
            while (m / div >= 10)
                div *= 10;
            for (; div > 0; div /= 10)
            {
                if (!SigChar(s, ref at, (char)('0' + (int)(m / div % 10))))
                    return false;
            }
            return true;
        }

        /// [C#] %d of a whole number (Godot's itos: no culture).
        static string Digits(long v) => v.ToString(CultureInfo.InvariantCulture);

        /// [C#] int(v) of a card's or a summary's number: GV.Int for a number, a bool or a text (Godot's int() of
        /// them), else 0 (where Godot stops with a script error: the top).
        static long IntOrZero(object v)
        {
            switch (GV.TypeOf(v))
            {
                case GV.T.Int:
                case GV.T.Float:
                case GV.T.Bool:
                case GV.T.String:
                    return GV.Int(v);
                default:
                    return 0;
            }
        }
    }
}
