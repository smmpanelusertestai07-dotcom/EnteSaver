// sp-fixnow R6-2 (the audit's S18: shot pairs as test code for the integration pass): tests/shots_restore.gd (pin
// 524c5cd, its last commit 93d27040), the RESTORE AFTER A REINSTALL tour, its engine-free half: the made-up phone id and
// the tour's own files, the account's progress before the reinstall, the fake server's answers (_transport), the PNG
// names (r01_guest_note to r07_deleted: the names tools/qa/capture.sh's script tours give, so each pairs with Godot's
// own PNG of that name), the waits, the texts the checks look for, the checks' words and lines. RestoreTour runs the
// tour (the engine side); ShotToursRulesTests check this. It needs WolfArena.Core only (it builds under dotnet too:
// Dotnet/WolfArena.Tour.Tests).
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using WolfArena.Core;

namespace WolfArena.Tour.Tests
{
    public static class RestoreTourRules
    {
        /// <summary>The Godot script the tour ports (--autotest=script:res://tests/shots_restore.gd).</summary>
        public const string SCRIPT = "res://tests/shots_restore.gd";

        /// <summary>ID: the made-up phone id the tour's DeviceRestore runs on (a desktop has none: phone_id "").</summary>
        public const string ID = "5e2c7a19d04b83f6";

        /// <summary>STATE and OWED: the tour's own restore state and kept forgets (never the game's).</summary>
        public const string STATE = "user://shots_restore_state.json";

        public const string OWED = "user://shots_restore_forget.owed";

        /// <summary>DeviceRestore.derive(ID, 1000) and restore.rounds = 1000.</summary>
        public const long ROUNDS = 1000;

        /// <summary>DeviceRestore.FIND_PATH, the look-up the fake server answers from its copies (ShotToursTests holds
        /// this copy to the game's).</summary>
        public const string FIND_PATH = "/v1/restore/find";

        /// <summary>fields_of's install of the copy made before the reinstall.</summary>
        public const string INSTALL = "before";

        /// <summary>The name of the account before the reinstall.</summary>
        public const string NAME = "NIGHTFANG";

        /// <summary>
        /// What `before` merges into Game.DEFAULT_PROFILE (overwriting): the account this phone had before the
        /// reinstall. Its ints as long, as Godot's.
        /// </summary>
        public static GDict Before() => new GDict
        {
            { "name", NAME },
            { "xp", 5300L },
            { "matches", 40L },
            { "wins", 22L },
            { "kills", 95L },
            { "banner", "gold_rush" },
        };

        /// <summary>The level the card shows for Before's xp.</summary>
        public const string LEVEL = "LV 11";

        /// <summary>The login's title over the card, and the lobby's toast (its text, then its line).</summary>
        public const string WELCOME_BACK = "WELCOME BACK";

        public const string RESTORED = WolfArena.UI.Login.BACK_LINE;

        /// <summary>Settings' ACCOUNT page (tab 5) on a phone whose restore is on.</summary>
        public const int ACCOUNT_TAB = 5;

        public const string ACCOUNT_TEXT = "a reinstall on it brings your progress back, under a new ID";

        /// <summary>DELETE MY DATA's question, and its notice once the server could not be reached.</summary>
        public const string ASK_TEXT = "the copy that would bring your progress back after a reinstall";

        public const string ASKED_LATER_TEXT = "the game asks again the next time it is online";

        // ------------------------------------------------------------------ the waits (seconds)

        /// <summary>_wait_scene's time limits: the first lobby, the login, the lobby after the login and after
        /// goto_lobby; _wait_scene and the WELCOME BACK wait look every 0.1 s, the erase's wait every 0.2 s.</summary>
        public const double FIRST_LOBBY_S = 30.0, SCENE_S = 15.0, SCENE_STEP_S = 0.1;

        public const double WELCOME_WAIT_S = 20.0, WELCOME_STEP_S = 0.1, ERASE_WAIT_S = 20.0, ERASE_STEP_S = 0.2;

        /// <summary>The _settle and at.wait times, in the tour's order.</summary>
        public const double LOGIN_SETTLE_S = 0.8, WELCOME_SETTLE_S = 0.7, LOBBY_SETTLE_S = 1.0, AGAIN_WAIT_S = 0.3,
            TOAST_SETTLE_S = 0.6, OPEN_SETTLE_S = 0.3, TAB_SETTLE_S = 0.5, ASK_SETTLE_S = 0.3, SURE_SETTLE_S = 0.3,
            ERASED_SETTLE_S = 0.3;

        // ------------------------------------------------------------------ the PNGs

        public const string SHOT_GUEST_NOTE = "r01_guest_note";
        public const string SHOT_WELCOME = "r02_welcome_back";
        public const string SHOT_LOBBY = "r03_lobby";
        public const string SHOT_TOAST = "r04_lobby_toast";
        public const string SHOT_ACCOUNT = "r05_account";
        public const string SHOT_ASK = "r06_delete_ask";
        public const string SHOT_DELETED = "r07_deleted";

        /// <summary>Every PNG the tour saves, in the order it saves them.</summary>
        public static readonly ReadOnlyCollection<string> SHOTS = Array.AsReadOnly(new[]
        {
            SHOT_GUEST_NOTE, SHOT_WELCOME, SHOT_LOBBY, SHOT_TOAST, SHOT_ACCOUNT, SHOT_ASK, SHOT_DELETED,
        });

        // ------------------------------------------------------------------ the lines

        /// <summary>_check's line: "ok   &lt;what&gt;" or "FAIL &lt;what&gt;".</summary>
        public static string CheckLine(bool ok, string what) => (ok ? "ok   " : "FAIL ") + (what ?? "");

        /// <summary>The checks a run makes when every scene comes (a scene that does not is one more, failed).</summary>
        public const int CHECKS = 8;

        /// <summary>run()'s return: the number of failed checks.</summary>
        public static int Verdict(int fails) => fails;

        /// <summary>The run's line when there is no renderer (the Editor under -nographics): no PNG, the checks run.</summary>
        public const string NO_RENDERER = "restore: no renderer: no PNG is saved, the checks run";

        // the checks' words, as shots_restore.gd writes them
        public const string NOTE_SAYS = "the guest login says the progress comes back after a reinstall";

        public const string FOUND_PREFIX = "PLAY AS GUEST finds this phone's copy: WELCOME BACK (";

        /// <summary>The look-up's check, with the seconds it waited for WELCOME BACK.</summary>
        public static string Found(double waited) => GStr.Format("PLAY AS GUEST finds this phone's copy: WELCOME BACK (%.1fs)", waited);

        public const string CARD_SAYS = "the card shows the progress that came back (its name and level) with the new player ID";
        public const string NO_SECOND = "the lobby after it does not say WELCOME BACK again";
        public const string TOAST_ONCE = "the lobby's WELCOME BACK toast, once";
        public const string ACCOUNT_SAYS = "ACCOUNT says the progress comes back after a reinstall";
        public const string ASK_SAYS = "DELETE MY DATA's question names the server's copy";
        public const string KEPT_SAYS = "DELETE MY DATA says the server is asked again later, and keeps the signed forgets";

        /// <summary>_wait_scene's check when the scene does not come in time.</summary>
        public static string SceneCheck(string scene, double timeout) => GStr.Format("scene %s within %.0fs", scene ?? "", timeout);

        /// <summary>The checks' words in the order a run makes them (Found's with its seconds left out).</summary>
        public static readonly ReadOnlyCollection<string> CHECK_WORDS = Array.AsReadOnly(new[]
        {
            NOTE_SAYS, FOUND_PREFIX, CARD_SAYS, NO_SECOND, TOAST_ONCE, ACCOUNT_SAYS, ASK_SAYS, KEPT_SAYS,
        });

        // ------------------------------------------------------------------ the fake server (_transport)

        /// <summary>
        /// _transport(req, done): the fake server's answer to a call on `path` (from /v1 on) with the JSON `body`:
        /// out of reach (`down`), code 0 and no text; a look-up of a copy it holds (`rows`: dev to blob), 200 with the
        /// copy; any other look-up, 404 "none"; anything else, 200 {"ok":true}. Returns the text; `code` the status.
        /// </summary>
        public static string Answer(string path, string body, bool down, IReadOnlyDictionary<string, string> rows, out int code)
        {
            if (down)
            {
                code = 0;
                return "";
            }
            GDict b = body != null && GodotJson.TryParse(body, out object parsed, out _, out _) && parsed is GDict d ? d : new GDict();
            string dev = GV.Str(b.Get("dev", ""));
            if (path == FIND_PATH && rows != null && rows.TryGetValue(dev, out string blob))
            {
                code = 200;
                return GodotJson.Stringify(new GDict { { "ok", true }, { "blob", blob } });
            }
            if (path == FIND_PATH)
            {
                code = 404;
                return GodotJson.Stringify(new GDict { { "ok", false }, { "err", "none" } });
            }
            code = 200;
            return GodotJson.Stringify(new GDict { { "ok", true } });
        }
    }
}
