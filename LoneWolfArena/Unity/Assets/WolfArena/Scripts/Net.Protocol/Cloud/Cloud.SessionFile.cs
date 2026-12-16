// Relay lane, STEP 3a: Assets/WolfArena/Scripts/Net.Protocol/Cloud/Cloud.SessionFile.cs, ported from scripts/cloud.gd at
// the Godot pin 19eeff1 (Tools/ported_from/relay.txt), the section "the session file (rejoining)" (2546-2801), as far
// as it is not the match resume. In the Godot game a phone in an online match keeps the match's session in
// user://match_resume.bin (sealed as the room packets are, with two keys made from this install's private key text and
// the player id), so a closed app can rejoin it; opened too late, the match counts as LEFT (once: it was counted when
// its first fight began) and the file goes.
// THE OWNER CHANGE of 5 Dec 22:40: online matches go to the match server (the unet lane), so the Unity game never
// enters a match from this file and never writes one. What stays is the file the Godot game left on a phone it used
// (PLAN 2.5: the carry-over): try_resume (the lobby asks it once it is up, as lobby_friends.gd on_lobby_ready does,
// after start_lobby) reads it as load_resume does and handles a session it holds as try_resume handles one that is too
// late (resume_left_ms(d) <= 0): the match LEFT in the profile if it was counted (_record_resume_left: Game.record_match,
// as resume_check.gd's late run sees it), the file gone, false (no REJOINING MATCH...). Ported BY NAME: resume_path,
// resume_allowed, _resume_keys, clear_resume, load_resume, multi_from_file, try_resume, _record_resume_left; _unseal is
// Cloud.RoomCrypto.cs's. NOT PORTED (the match resume): _save_resume, note_match, match_recorded, app_paused,
// resume_left_ms and the half of try_resume that enters the session again (its arena, the relay, the room's keys).
// Nothing writes a session file, so the reverse golden of PLAN 2.5g has none to read; the Godot build that may follow
// this one (PLAN 10.5) finds the file gone, or as the Godot game left it.
// THE CARRY-OVER RULE (PLAN 2.5b names this file its one exception: it is only a rejoin ticket): a file that does not
// read is quarantined FIRST (CarryOver.Quarantine: a copy, "[LoneWolf] unreadable match_resume.bin <why>", the line in
// GameState.Unreadable), then load_resume's own handling (clear_resume: the file goes), with why it did not read (Godot
// only gives {}): a port bug (the key's PEM text, the JSON reader, the culture) shows as that line, never as a match
// quietly dropped. A file that cannot be copied is left as it is (CarryOver says so). With no identity (no key, or the
// key file quarantined: Cloud.Identity) nothing is read or touched: the file's keys are the key's.
// Held to Godot's answers (Goldens/Relay/session_file.txt, make_session_file.gd: the files cloud.gd's own _save_resume
// wrote for the golden test keys, files sealed around contents a case changed, packets that are no session file, and
// try_resume on files too late) by CloudSessionFileTests.
// The C# differences: Godot's int() of a "v" that is null, an array or a dictionary is a script error in the middle of
// the check (try_resume never answers); here that file does not read (its version is wrong). The role is read where
// Godot reads it (the Unity Editor and dotnet, never a player build).
// CATCH-UP social: multi_from_file asks NetGroup.roster_from (net_group.gd: the social lane's NetGroup, STEP 1c, not on
// this branch yet), a stub at the end of Cloud.cs that throws until then: a file with an all-human match's "multi" part
// of the form that reaches it cannot be checked before that merge (no caller in the game yet: the lobby's try_resume
// comes with the lobby's port). CATCH-UP data: Game.record_match is GameState.RecordMatch, the data lane's (it throws on
// this branch until its merge).
using System;
using System.Collections.Generic;
using WolfArena.Core;
using WolfArena.Core.Crypto;
using WolfArena.Save;

namespace WolfArena.Net.Protocol
{
    public sealed partial class Cloud
    {
        // ---------------------------------------------------------------- the session file (cloud.gd 2546-2801)

        /// The file (each test role keeps its own, as with the identity key).
        /// [C#: the role is read where Godot reads it (not OS.has_feature("template")): the Unity Editor and dotnet,
        /// never a player build.]
        public static string ResumePath()
        {
#if UNITY_EDITOR || !UNITY_5_3_OR_NEWER
            string role = Environment.GetEnvironmentVariable("LW_NET_ROLE") ?? "";
#else
            string role = "";
#endif
            return "user://match_resume" + (role != "" ? "_" + role : "") + ".bin";
        }

        /// Whether this service's sessions can be entered again after a restart (Lan: no).
        public bool ResumeAllowed() => true;

        /// (_resume_keys) The file's two keys [aes, mac]: HMAC-SHA256 of this install's private key with a label and the
        /// id. [C#, the usec lane: of the key's IIdentityKey.ResumeSecret: the key file's private text, as Godot's; for
        /// an account whose key is in the key store, the account's own random secret (nothing of a key that never
        /// leaves the store).]
        internal byte[][] ResumeKeys()
        {
            byte[] keyText = IdentityKeys.Of(Key).ResumeSecret();
            return new[]
            {
                GCrypto.HmacDigest(HashType.Sha256, keyText, GStr.Utf8("match-file-aes/" + MyId)),
                GCrypto.HmacDigest(HashType.Sha256, keyText, GStr.Utf8("match-file-mac/" + MyId)),
            };
        }

        /// The session is over (or never to be entered again): the file goes.
        public void ClearResume()
        {
            SeqKept = 0;
            string path = ResumePath();
            if (files.Exists(path))
                files.Remove(path);
        }

        /// The file, opened and checked: what it holds, or {} (none; one that fails its check is deleted).
        /// [C#: deleted after its quarantine copy, and left as it is when no copy could be made (the header).]
        public GDict LoadResume()
        {
            string path = ResumePath();
            if (Key == null || !ResumeAllowed() || !files.Exists(path))
                return new GDict();
            byte[][] k = ResumeKeys();
            GDict d = Unseal(files.ReadBytes(path) ?? Array.Empty<byte>(), k[0], k[1], out string why);
            why ??= ResumeProblem(d);
            if (why == null)
                return d;
            if (CarryOver.Quarantine(files, clock, log, path, why) != "")
                ClearResume();
            return new GDict();
        }

        /// load_resume's check of what the file opened to, in its order: null when it passes, else the first thing that
        /// does not (Godot's one `ok` says only whether all do).
        string ResumeProblem(GDict d)
        {
            if (GV.Str(d.Get("f", "")) != MyId || GV.Str(d.Get("me", "")) != MyId)
                return "it is another player's";
            // int(v) as Godot's check takes it (2.0 and "2" pass); a value int() cannot take (null, an array, a
            // dictionary: Godot's "Nonexistent 'int' constructor" error) does not pass either
            object v = d.Get("v", 0L);
            GV.T vt = GV.TypeOf(v);
            bool intable = vt == GV.T.Int || vt == GV.T.Float || vt == GV.T.Bool || vt == GV.T.String;
            if (!intable || GV.Int(v) != RESUME_V)
                return "its version is " + (intable ? GV.Str(GV.Int(v)) : "no number") + ", not " + GV.Str(RESUME_V);
            if (!(d.Get("room") is string room) || !IsIdText(room))
                return "its room is no room id";
            foreach (string text in new[] { "aes", "mac", "relay" })
            {
                if (!(d.Get(text) is string))
                    return "its \"" + text + "\" is no text";
            }
            if (!(d.Get("opp") is GDict opp) || !(opp.Get("id") is string))
                return "its \"opp\" has no id";
            foreach (string number in new[] { "seq", "their", "t" })
            {
                if (!GV.IsNum(d.Get(number)))
                    return "its \"" + number + "\" is no number";
            }
            if (!(d.Get("host") is bool))
                return "its \"host\" is no bool";
            if (!(d.Get("note") is GDict))
                return "its \"note\" is no dictionary";
            if (GStr.FromBase64((string)d.Get("aes")).Length != 32 || GStr.FromBase64((string)d.Get("mac")).Length != 32)
                return "its room keys are not 32 bytes each";
            if (d.Has("multi") && MultiFromFile(d.Get("multi"), MyId).Count == 0)
                return "its \"multi\" part does not check";
            return null;
        }

        /// A file's "multi" part checked: {"roster", "host", "size", "seqs", "left"} with a roster that holds this phone
        /// and the host (NetGroup.roster_from), whole counters for its members only and the ids of members who already
        /// left the match (never this phone or the host; none in an older file); {} otherwise.
        public static GDict MultiFromFile(object v, string me)
        {
            if (!(v is GDict m))
                return new GDict();
            object size = m.Get("size");
            if (!GV.IsNum(size) || !(m.Get("host") is string host) || !(m.Get("seqs") is GDict seqsIn))
                return new GDict();
            List<object> roster = NetGroupRosterFrom(m.Get("roster"), GV.Int(size));
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (object e in roster)
                ids.Add(GV.Str(((GDict)e).Get("id")));
            if (roster.Count == 0 || !ids.Contains(me) || !ids.Contains(host))
                return new GDict();
            var seqs = new GDict();
            foreach (KeyValuePair<string, object> s in seqsIn)
            {
                if (!ids.Contains(s.Key) || !GV.IsNum(s.Value))
                    return new GDict();
                seqs[s.Key] = GV.Int(s.Value);
            }
            var left = new List<object>();
            if (!(m.Get("left", new List<object>()) is List<object> lv))
                return new GDict();
            foreach (object id in lv)
            {
                if (!(id is string gone) || !ids.Contains(gone) || gone == me || gone == host || left.Contains(gone))
                    return new GDict();
                left.Add(gone);
            }
            return new GDict { ["roster"] = roster, ["host"] = host, ["size"] = GV.Int(size), ["seqs"] = seqs, ["left"] = left };
        }

        /// At start, once the game can go online (the lobby): a session in the file is entered again (true: the lobby
        /// shows REJOINING MATCH... and session_started follows once the relay is up). Too late for it, the match counts
        /// as LEFT if it was counted, and the file goes.
        /// [C#: never entered again (the header: OWNER CHANGE): every session the file holds is too late for this game,
        /// so the answer is always false.]
        public bool TryResume()
        {
            if (InSession || Room != "")
                return false;
            GDict d = LoadResume();
            if (d.Count == 0)
                return false;
            ResumeNote = ((GDict)d.Get("note")).Duplicate();
            ResumeOff = false;
            RejoinNotice = new List<object>();
            Opponent = (GDict)d.Get("opp");
            RecordResumeLeft();            // (cloud.gd: when resume_left_ms(d) <= 0; here always)
            Opponent = new GDict();
            ResumeNote = new GDict();
            ClearResume();
            return false;
        }

        /// (_record_resume_left) A match entered from the file that ends before its arena is up (too late, LEAVE MATCH,
        /// lost again): counted when its first fight began, it goes into the profile as QUIT MATCH puts it; `ended`: an
        /// all-human match its host left meanwhile, as ENDED (no win, no loss).
        internal void RecordResumeLeft(bool ended = false)
        {
            if (!GV.Truthy(ResumeNote.Get("counted", false)))
                return;
            ResumeNote["counted"] = false;
            game.RecordMatch(ResumeLeftResult(ended));
        }

        /// [C#: the result _record_resume_left gives Game.record_match, made apart so the tests hold it to Godot's own
        /// (the golden) whatever GameState does with it.]
        internal GDict ResumeLeftResult(bool ended = false) => new GDict
        {
            ["won"] = false, ["draw"] = false, ["left"] = !ended, ["ended"] = ended, ["invalid"] = false, ["kills"] = 0L,
            ["damage"] = 0L, ["headshots"] = 0L, ["accuracy"] = 0.0, ["time"] = 0.0, ["xp"] = 0L,
            ["enemy"] = GV.Str(Opponent.Get("name", "PLAYER")), ["mode"] = GV.Str(ResumeNote.Get("mode", "")),
            ["mode_id"] = GV.Str(ResumeNote.Get("mode_id", "lonewolf")), ["map"] = "", ["weapon"] = "",
            ["score_player"] = GV.Int(ResumeNote.Get("mine", 0L)), ["score_bot"] = GV.Int(ResumeNote.Get("theirs", 0L)),
            ["hp_left"] = 0L, ["difficulty"] = "ONLINE", ["taken"] = 0L, ["shots"] = 0L, ["hits"] = 0L, ["deaths"] = 0L,
            ["enemy_id"] = GV.Str(Opponent.Get("id", "")), ["local"] = false, ["opponent_left"] = false,
        };
    }
}
