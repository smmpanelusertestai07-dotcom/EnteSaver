package org.lonewolf.speedlab;

import java.util.Locale;
import java.util.TreeSet;
import java.util.regex.Matcher;
import java.util.regex.Pattern;

/** The phone's own long reports in one line each; "-" for what a phone does not tell. */
final class PhoneFacts {
    /** Android's words for its heat (PowerManager.THERMAL_STATUS_NONE 0 .. _SHUTDOWN 6), as the game says them. */
    private static final String[] HEAT = {"cool", "warm", "hot", "very hot", "critical", "emergency", "shutting down"};
    private static final int MOST_TEMPERATURES = 12;

    private PhoneFacts() {
    }

    /** /proc/meminfo: "3906 MB, free 1465 MB". */
    static String memory(String meminfo) {
        return mb(find("MemTotal: *(\\d+) kB", meminfo)) + ", free " + mb(find("MemAvailable: *(\\d+) kB", meminfo));
    }

    private static String mb(String kb) {
        return kb == null ? "-" : Long.parseLong(kb) / 1024 + " MB";
    }

    /** dumpsys battery: "87 %, 31.5 C, charging". */
    static String battery(String report) {
        String level = find("(?m)^ *level: (\\d+)", report);
        String tenths = find("(?m)^ *temperature: (-?\\d+)", report);
        String status = find("(?m)^ *status: (\\d)", report);
        if (level == null || tenths == null) {
            return "-";
        }
        return level + " %, " + one(Integer.parseInt(tenths) / 10.0) + " C, "
                + ("2".equals(status) ? "charging" : "5".equals(status) ? "full" : "not charging");
    }

    /** dumpsys thermalservice: "1 (warm); SKIN 38.4, CPU 52.1", with the temperatures of now where the phone gives them. */
    static String heat(String report) {
        String status = find("(?m)^ *Thermal Status: (\\d)", report);
        if (status == null) {
            return "-";
        }
        int n = Integer.parseInt(status);
        StringBuilder out = new StringBuilder(status);
        out.append(n < HEAT.length ? " (" + HEAT[n] + ")" : "");
        int now = report.indexOf("Current temperatures from HAL:");
        Matcher m = Pattern.compile("Temperature\\{mValue=(-?[\\d.]+), mType=-?\\d+, mName=([^,}]+),").matcher(now < 0 ? report : report.substring(now));
        for (int i = 0; i < MOST_TEMPERATURES && m.find(); i++) {
            out.append(i == 0 ? "; " : ", ").append(m.group(2)).append(' ').append(one(Double.parseDouble(m.group(1))));
        }
        return out.toString();
    }

    /** "1600 x 720, 60 Hz now, can do 60 and 90 Hz". */
    static String screen(int width, int height, float hz, float[] all) {
        TreeSet<Integer> rates = new TreeSet<>();
        for (float r : all) {
            rates.add(Math.round(r));
        }
        StringBuilder can = new StringBuilder();
        int i = 0;
        for (int r : rates) {
            can.append(i == 0 ? "" : i == rates.size() - 1 ? " and " : ", ").append(r);
            i++;
        }
        return Math.max(width, height) + " x " + Math.min(width, height) + ", " + Math.round(hz) + " Hz now, can do " + can + " Hz";
    }

    /** dumpsys package of the game: "1.2.3-test.4 (1004)". */
    static String version(String report) {
        String name = find("versionName=(\\S+)", report);
        String code = find("versionCode=(\\d+)", report);
        return name == null || code == null ? "-" : name + " (" + code + ")";
    }

    private static String one(double x) {
        return String.format(Locale.ROOT, "%.1f", x);
    }

    private static String find(String pattern, String text) {
        Matcher m = Pattern.compile(pattern).matcher(text);
        return m.find() ? m.group(1) : null;
    }
}
