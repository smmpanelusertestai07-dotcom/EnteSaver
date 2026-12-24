package org.lonewolf.speedlab;

import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.Deque;
import java.util.LinkedHashMap;
import java.util.List;
import java.util.Map;

/** A phone that is made up: its clock goes on only while the run rests, and each start of the game plays the next Game. */
class MadeUpPhone implements SpeedRun.Phone {
    static final String GAME = "org.example.game";

    /** What the game does after one start, in seconds from then. */
    static final class Game {
        int opens = 3;                      // its process is there
        int dies = Integer.MAX_VALUE;
        int ends = 130;                     // the end of its test
        List<String> slow = Collections.singletonList("SLOWFRAME 91 ms: cpu 80.0 wait 1.0 draw 9.0 gpu -, garbage 0, Login, with -");
        List<String> result = Arrays.asList("SPEEDTEST 1/11 LOW: fps 40.0 ms 25.0 slowest 60 over50 1 cpu 9.0 wait 12.0 draw 5.0 gpu - garbage 0",
                "SPEEDTEST BEST LEVEL FOR THIS PHONE: MEDIUM");
        String memory = "Applications Memory Usage (in Kilobytes):\n TOTAL PSS: 400000\n";
        int otherLines;                     // so many lines of its own that say nothing
        int pid;
        private long from;
        private long closed = Long.MAX_VALUE;
    }

    final Deque<Game> games = new ArrayDeque<>();
    final List<Game> started = new ArrayList<>();
    final Map<String, String> files = new LinkedHashMap<>();
    /** Everything that was asked or done: "<seconds since the last start> <what>". */
    final List<String> done = new ArrayList<>();
    final Map<String, String> settings = new LinkedHashMap<>();
    final Map<String, String> props = new LinkedHashMap<>();
    boolean installed = true;
    boolean dark;                           // it gives no picture
    long now = 777_000;

    MadeUpPhone() {
        props.put("ro.product.manufacturer", "Maker");
        props.put("ro.product.model", "Sample One");
        props.put("ro.soc.manufacturer", "Maker");
        props.put("ro.soc.model", "X100");
        props.put("ro.board.platform", "board5");
        props.put("ro.hardware", "hw5");
        props.put("ro.build.version.release", "14");
        props.put("ro.build.version.sdk", "34");
        props.put("ro.product.cpu.abilist", "arm64-v8a,armeabi-v7a");
    }

    @Override
    public long millis() {
        return now;
    }

    @Override
    public void rest(long ms) {
        now += ms;
    }

    @Override
    public String screen() {
        return "1600 x 720, 60 Hz now, can do 60 and 90 Hz";
    }

    @Override
    public Object look() {
        note("look");
        return dark ? null : "picture at " + now;
    }

    @Override
    public void save(String name, Object look) {
        note("save " + name);
        files.put(name, String.valueOf(look));
    }

    @Override
    public void write(String name, String text) {
        files.put(name, text);
    }

    @Override
    public String sh(String command) {
        note(command);
        String[] w = command.split(" ");
        if (command.equals("pm path " + GAME)) {
            return installed ? "package:/data/app/x/base.apk\n" : "";
        }
        if (command.startsWith("am start -S ")) {
            Game g = games.isEmpty() ? new Game() : games.removeFirst();
            closeAll();
            g.from = now;
            g.pid = g.pid != 0 ? g.pid : 5000 + started.size();
            started.add(g);
            return "Stopping: " + GAME + "\nStarting: Intent { act=android.intent.action.MAIN cat=[android.intent.category.LAUNCHER] pkg=" + GAME + " (has extras) }\n";
        }
        if (command.equals("am force-stop " + GAME)) {
            closeAll();
            return "";
        }
        if (command.equals("pidof " + GAME)) {
            Game g = last();
            return g != null && alive(g) ? g.pid + "\n" : "";
        }
        if (w[0].equals("logcat") && command.contains(" -d")) {
            StringBuilder all = new StringBuilder("--------- beginning of main\n");
            for (Game g : started) {
                if (command.contains("--pid=") && !command.contains("--pid=" + g.pid + " ") && !command.endsWith("--pid=" + g.pid)) {
                    continue;
                }
                log(all, g, command.contains("Unity"));
            }
            return all.toString();
        }
        if (command.startsWith("settings get ")) {
            return settings.getOrDefault(w[3], "null") + "\n";
        }
        if (command.startsWith("settings put ")) {
            settings.put(w[3], w[4]);
            return "";
        }
        if (command.startsWith("settings delete ")) {
            settings.remove(w[3]);
            return "Deleted 1 rows\n";
        }
        if (command.equals("svc power stayon true")) {
            settings.put("stay_on_while_plugged_in", "15");
            return "";
        }
        if (command.startsWith("getprop ")) {
            return props.getOrDefault(w[1], "") + "\n";
        }
        if (command.equals("cat /proc/meminfo")) {
            return "MemTotal: 4000000 kB\nMemAvailable: 1500500 kB\n";
        }
        if (command.equals("dumpsys battery")) {
            return "  status: 2\n  level: 87\n  temperature: 315\n";
        }
        if (command.equals("dumpsys thermalservice")) {
            return "Thermal Status: " + (started.isEmpty() ? 0 : 1) + "\n";
        }
        if (command.equals("dumpsys meminfo " + GAME)) {
            Game g = last();
            return g != null && alive(g) ? g.memory : "No process found for: " + GAME + "\n";
        }
        if (command.equals("dumpsys package " + GAME)) {
            return "    versionCode=1004 minSdk=26 targetSdk=36\n    versionName=1.2.3-test.4\n";
        }
        if (command.equals("dumpsys activity exit-info " + GAME)) {
            return "ACTIVITY MANAGER PROCESS EXIT INFO\n  reason=3 (LOW_MEMORY)\n";
        }
        return "";
    }

    private void note(String what) {
        Game g = last();
        done.add((g == null ? "-" : String.valueOf((now - g.from) / 1000)) + " " + what);
    }

    private Game last() {
        return started.isEmpty() ? null : started.get(started.size() - 1);
    }

    private void closeAll() {
        for (Game g : started) {
            g.closed = Math.min(g.closed, now);
        }
    }

    private boolean alive(Game g) {
        long s = (now - g.from) / 1000;
        return now < g.closed && s >= g.opens && s < g.dies;
    }

    private void log(StringBuilder all, Game g, boolean onlyUnity) {
        long s = Math.min((Math.min(now, g.closed) - g.from) / 1000, g.dies);
        String at = "01-02 03:04:05.678 " + g.pid + " " + (g.pid + 9) + " I ";
        if (s < g.opens) {
            return;
        }
        for (int i = 0; i < g.otherLines; i++) {
            all.append(at).append("Unity   : line ").append(i).append('\n');
        }
        if (!onlyUnity) {
            all.append(at).append("Other   : the system's own word\n");
        }
        all.append(at).append("Unity   : SPEEDTEST begins: 11 steps, about a minute\n");
        all.append(at).append("Unity   : WolfArena: 58 FPS  17.2 ms (worst 31.0 ms)\n");
        for (String line : g.slow) {
            all.append(at).append("Unity   : ").append(line).append('\n');
        }
        // (another process that repeats the game's lines, as some phones' systems do)
        all.append("01-02 03:04:05.679 77 78 I Unity   : SPEEDTEST BEST LEVEL FOR THIS PHONE: EXTREME\n");
        if (s >= g.ends) {
            for (String line : g.result) {
                all.append(at).append("Unity   : ").append(line).append('\n');
            }
        }
    }
}
