package org.lonewolf.speedlab;

import java.util.HashMap;
import java.util.List;
import java.util.Locale;
import java.util.Map;

/**
 * One visit to a phone: its facts, then the game's own speed test once or twice, each time from a new start of the game. The
 * game opens a training match by itself, measures for about a minute and writes the result into the log; nothing is tapped.
 * While it measures, the phone is left alone: a look into the log every ten seconds, and the one picture of that time is
 * written only afterwards.
 * Files, all in one folder: phone.txt, result.txt ("finished", or why not), driver.txt (what was done, and when), and for each
 * round roundN_speedtest.txt, _slowframe.txt and _fps.txt (the game's lines, whole), _state.txt, _memory.txt, _at_45s.png and
 * _page.png; after a round that failed _last_lines.txt and _exit.txt too.
 */
final class SpeedRun {
    /** What a run needs of a phone. */
    interface Phone {
        /** A clock that only goes forward. */
        long millis();

        void rest(long ms) throws InterruptedException;

        /** What a command prints, run as the shell user: one program and its words, no pipe and no quotes. */
        String sh(String command);

        /** The screen in one line (PhoneFacts.screen). */
        String screen();

        /** The screen as it is now, or null; it is kept in memory until save. */
        Object look();

        void save(String name, Object look);

        void write(String name, String text);
    }

    private static final int PICTURE_S = 45;        // the picture in the middle of the test
    private static final int LOOK_S = 10;           // between two looks into the log
    private static final int OPEN_S = 30;           // the game's process is there by then
    private static final int PAGE_MS = 3000;        // the result page comes up with the last line
    private static final int LAST_LINES = 300;
    private static final String[][] FACTS = {
        {"maker", "ro.product.manufacturer"}, {"model", "ro.product.model"}, {"chip maker", "ro.soc.manufacturer"}, {"chip", "ro.soc.model"},
        {"board", "ro.board.platform"}, {"hardware", "ro.hardware"}, {"android", "ro.build.version.release"}, {"android api", "ro.build.version.sdk"},
        {"processor kinds", "ro.product.cpu.abilist"},
    };
    /** What is changed on the phone, and put back: the screen stays on, and Android's word on full screens does not lie over it. */
    private static final String[][] SETTINGS = {{"global", "stay_on_while_plugged_in"}, {"secure", "immersive_mode_confirmations"}};

    private final Phone phone;
    private final String game;
    private final int rounds;
    private final int waitS;
    private final StringBuilder done = new StringBuilder();
    private long began;

    /** The game's package, how many times its test runs, and the longest wait for one end in seconds. */
    SpeedRun(Phone phone, String game, int rounds, int waitS) {
        this.phone = phone;
        this.game = game;
        this.rounds = rounds;
        this.waitS = waitS;
    }

    /** null when every round gave its numbers, else what went wrong, in one sentence. */
    String go() throws InterruptedException {
        if (game == null || !game.matches("[A-Za-z]\\w*(\\.[A-Za-z]\\w*)+")) {
            return "no package was given (-e game <package>)";
        }
        if (rounds < 1 || rounds > 2) {
            return "rounds: 1 or 2";
        }
        if (waitS < 60 || waitS > 900) {
            return "wait: 60 to 900 seconds";
        }
        began = phone.millis();
        String problem = null;
        Map<String, String> before = new HashMap<>();
        try {
            for (String[] s : SETTINGS) {
                before.put(s[1], phone.sh("settings get " + s[0] + " " + s[1]).trim());
            }
            phone.sh("svc power stayon true");
            phone.sh("settings put secure immersive_mode_confirmations confirmed");
            phone.sh("input keyevent KEYCODE_WAKEUP");
            phone.sh("wm dismiss-keyguard");
            facts();
            if (!phone.sh("pm path " + game).contains("package:")) {
                problem = "the game is not on this phone";
            }
            note("the log's buffer: " + phone.sh("logcat -G 4M").trim());
            for (int n = 1; n <= rounds && problem == null; n++) {
                problem = round(n);
                problem = problem == null ? null : "round " + n + ": " + problem;
            }
        } finally {
            phone.sh("am force-stop " + game);
            for (String[] s : SETTINGS) {
                String was = before.getOrDefault(s[1], "null");
                phone.sh("null".equals(was) || was.isEmpty() ? "settings delete " + s[0] + " " + s[1] : "settings put " + s[0] + " " + s[1] + " " + was);
            }
            note(problem == null ? "finished" : problem);
            phone.write("driver.txt", done.toString());
        }
        phone.write("result.txt", (problem == null ? "finished" : "not finished: " + problem) + "\n");
        return problem;
    }

    private void facts() {
        StringBuilder out = new StringBuilder();
        for (String[] f : FACTS) {
            out.append(f[0]).append(": ").append(orDash(phone.sh("getprop " + f[1]).trim())).append('\n');
        }
        out.append("memory: ").append(PhoneFacts.memory(phone.sh("cat /proc/meminfo"))).append('\n');
        out.append("screen: ").append(phone.screen()).append('\n');
        out.append("battery: ").append(PhoneFacts.battery(phone.sh("dumpsys battery"))).append('\n');
        out.append("heat: ").append(PhoneFacts.heat(phone.sh("dumpsys thermalservice"))).append('\n');
        out.append("game: ").append(PhoneFacts.version(phone.sh("dumpsys package " + game))).append('\n');
        phone.write("phone.txt", out.toString());
    }

    /** One start of the game and its test; null, or what went wrong. */
    private String round(int n) throws InterruptedException {
        String name = "round" + n + "_";
        String before = state("before");
        // (lines of an earlier start may still be there, once in a long while even under the same process number)
        Map<String, Integer> endsBefore = SpeedLines.endsOfAll(phone.sh("logcat -d -v threadtime -s Unity:V"));
        long start = phone.millis();
        note("round " + n + ": " + phone.sh("am start -S -a android.intent.action.MAIN -c android.intent.category.LAUNCHER --ez wa_speedtest true " + game)
                .trim().replaceAll("\\s*\\n\\s*", "; "));
        Object middle = null;
        boolean looked = false;
        String pid = "";
        String problem = null;
        while (problem == null) {
            phone.rest(Math.max(1000, start + 1000 * Math.min(nextLook(since(start)), waitS) - phone.millis()));
            long second = since(start);
            if (!looked && second >= PICTURE_S) {
                middle = phone.look();
                looked = true;
            }
            String now = pid();
            pid = pid.isEmpty() ? now : pid;
            if (SpeedLines.ends(lines(pid)) > endsBefore.getOrDefault(pid, 0)) {
                break;
            }
            if (pid.isEmpty() && second >= OPEN_S) {
                problem = "the game did not start, or closed at once";
            } else if (!now.equals(pid) && gone(pid)) {
                problem = "the game died after " + second + " s";
            } else if (second >= waitS) {
                problem = "the speed test did not end within " + waitS + " s";
            }
        }
        long took = since(start);
        note("round " + n + ": the wait is over " + took + " s after the start");
        phone.rest(PAGE_MS);
        Object page = phone.look();
        List<String> lines = lines(pid);
        String none = SpeedLines.noNumbers(lines);
        if (problem == null && none != null) {
            problem = "the speed test ended without numbers (" + none + ")";
        }
        boolean alive = !pid.isEmpty() && pid().equals(pid);
        save(name + "at_45s.png", middle);
        save(name + "page.png", page);
        phone.write(name + "speedtest.txt", text(SpeedLines.that(lines, "SPEEDTEST ")));
        phone.write(name + "slowframe.txt", text(SpeedLines.that(lines, "SLOWFRAME ")));
        phone.write(name + "fps.txt", text(SpeedLines.counter(lines)));
        phone.write(name + "memory.txt", phone.sh("dumpsys meminfo " + game));
        phone.write(name + "state.txt", before + (problem == null ? "ended after: " : "given up after: ") + took + " s\n"
                + "alive at the end: " + (alive ? "yes" : "no") + "\n" + state("after"));
        if (problem != null || !alive) {
            phone.write(name + "last_lines.txt", pid.isEmpty() ? "" : SpeedLines.last(phone.sh("logcat -d -v threadtime --pid=" + pid), LAST_LINES));
            phone.write(name + "exit.txt", SpeedLines.last(phone.sh("logcat -b crash -d -v threadtime"), LAST_LINES)
                    + phone.sh("dumpsys activity exit-info " + game));
        }
        return problem;
    }

    /** The second of the next look into the log: each tenth, and the picture's. */
    private static long nextLook(long second) {
        return second < PICTURE_S ? Math.min((second / LOOK_S + 1) * LOOK_S, PICTURE_S) : second + LOOK_S;
    }

    /** The game's process number, "" when it is not running. */
    private String pid() {
        return phone.sh("pidof " + game).trim().split("\\s+")[0];
    }

    /** Whether that process is really gone: one look that came back empty is no proof. */
    private boolean gone(String pid) throws InterruptedException {
        phone.rest(1000);
        return !pid().equals(pid);
    }

    private List<String> lines(String pid) {
        return SpeedLines.of(pid.isEmpty() ? "" : phone.sh("logcat -d -v threadtime --pid=" + pid + " -s Unity:V"), pid);
    }

    /** The battery, the heat and the free memory, "before" or "after". */
    private String state(String when) {
        return "battery " + when + ": " + PhoneFacts.battery(phone.sh("dumpsys battery")) + "\n"
                + "heat " + when + ": " + PhoneFacts.heat(phone.sh("dumpsys thermalservice")) + "\n"
                + "memory " + when + ": " + PhoneFacts.memory(phone.sh("cat /proc/meminfo")) + "\n";
    }

    private void save(String name, Object look) {
        if (look == null) {
            note("no picture: " + name);
        } else {
            phone.save(name, look);
        }
    }

    private long since(long start) {
        return (phone.millis() - start) / 1000;
    }

    private void note(String what) {
        done.append(String.format(Locale.ROOT, "[%6.1f] %s%n", (phone.millis() - began) / 1000.0, what));
    }

    private static String text(List<String> lines) {
        StringBuilder out = new StringBuilder();
        for (String line : lines) {
            out.append(line).append('\n');
        }
        return out.toString();
    }

    private static String orDash(String s) {
        return s.isEmpty() ? "-" : s;
    }
}
