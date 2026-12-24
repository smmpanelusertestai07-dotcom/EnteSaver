package org.lonewolf.speedlab;

import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** The game's lines in the phone's log (logcat -v threadtime), and what its speed test says in them. */
final class SpeedLines {
    /** A line of the engine, under whose tag the game writes: the process, then the text. */
    private static final Pattern LINE = Pattern.compile("^\\d\\d-\\d\\d \\d\\d:\\d\\d:\\d\\d\\.\\d+ +(\\d+) +\\d+ [A-Z] Unity *: (.*)$");

    /** How the test says that it is over: with its result, or without one. */
    private static final String RESULT = "SPEEDTEST BEST LEVEL";
    private static final String[] NO_RESULT = {"SPEEDTEST stopped", "SPEEDTEST not started"};

    private SpeedLines() {
    }

    /** The whole lines that process `pid` wrote; another process may repeat them, and that is none of ours. */
    static List<String> of(String log, String pid) {
        List<String> out = new ArrayList<>();
        for (String line : log.split("\r?\n")) {
            Matcher m = LINE.matcher(line);
            if (m.matches() && m.group(1).equals(pid)) {
                out.add(line);
            }
        }
        return out;
    }

    /** What the game wrote in a line, without the log's own part. */
    static String text(String line) {
        Matcher m = LINE.matcher(line);
        return m.matches() ? m.group(2) : "";
    }

    /** The lines whose text begins like this. */
    static List<String> that(List<String> lines, String begin) {
        List<String> out = new ArrayList<>();
        for (String line : lines) {
            if (text(line).startsWith(begin)) {
                out.add(line);
            }
        }
        return out;
    }

    /** The lines of the game's own counter of pictures a second (the test's lines, which name them too, have a file of their own). */
    static List<String> counter(List<String> lines) {
        List<String> out = new ArrayList<>();
        for (String line : lines) {
            String text = text(line);
            if (text.contains(" FPS") && !text.startsWith("SPEEDTEST ")) {
                out.add(line);
            }
        }
        return out;
    }

    /** How often a speed test ended in these lines. */
    static int ends(List<String> lines) {
        int n = that(lines, RESULT).size();
        for (String end : NO_RESULT) {
            n += that(lines, end).size();
        }
        return n;
    }

    /** How often one ended for each process that wrote into this log. */
    static Map<String, Integer> endsOfAll(String log) {
        Map<String, Integer> out = new HashMap<>();
        for (String line : log.split("\r?\n")) {
            Matcher m = LINE.matcher(line);
            if (m.matches() && !out.containsKey(m.group(1))) {
                out.put(m.group(1), ends(of(log, m.group(1))));
            }
        }
        return out;
    }

    /** Why the last test in these lines has no numbers ("stopped: ...", "not started: ..."), or null when it has. */
    static String noNumbers(List<String> lines) {
        String why = null;
        for (String line : lines) {
            String text = text(line);
            if (text.startsWith(RESULT)) {
                why = null;
            }
            for (String end : NO_RESULT) {
                if (text.startsWith(end)) {
                    why = text.substring("SPEEDTEST ".length());
                }
            }
        }
        return why;
    }

    /** The last `n` lines of a text. */
    static String last(String text, int n) {
        if (text.isEmpty()) {
            return "";
        }
        String[] lines = text.split("\r?\n");
        StringBuilder out = new StringBuilder();
        for (int i = Math.max(0, lines.length - n); i < lines.length; i++) {
            out.append(lines[i]).append('\n');
        }
        return out.toString();
    }
}
