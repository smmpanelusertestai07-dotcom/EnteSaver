package org.lonewolf.speedlab;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertNull;

import org.junit.Test;

import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.Map;

/** What is read out of the phone's log (every line here is made up). */
public class SpeedLinesTest {
    private static final String LOG = String.join("\n",
            "--------- beginning of main",
            "01-02 03:04:05.678  4321  4344 I Unity   : SPEEDTEST begins: 11 steps, about a minute",
            "01-02 03:04:09.100  4321  4344 I Unity   : WolfArena: 58 FPS  17.2 ms (worst 31.0 ms)",
            "01-02 03:04:10.200   900   901 I Unity   : SPEEDTEST BEST LEVEL FOR THIS PHONE: HIGH",
            "01-02 03:04:11.300  4321  4344 W Unity   : SLOWFRAME 91 ms: cpu 80.0 wait 1.0 draw 9.0 gpu -, garbage 0, FIGHT 2.0 s, Hall, with -",
            "01-02 03:04:11.400  4321  4360 D OpenGLRenderer: SPEEDTEST stopped: a word of somebody else",
            "01-02 03:05:12.500  4321  4344 I Unity   : SPEEDTEST 1/11 LOW: fps 40.0 ms 25.0 slowest 60 over50 1 cpu 9.0 wait 12.0 draw 5.0 gpu - garbage 0",
            "01-02 03:05:12.501  4321  4344 I Unity   : SPEEDTEST BEST LEVEL FOR THIS PHONE: LOW",
            "01-02 03:05:12.502  4321  4344 I Unity   : somebody said: SPEEDTEST BEST LEVEL FOR THIS PHONE: LOW",
            "") + "\r\n";

    @Test
    public void onlyTheLinesOfOurOwnProcessCount() {
        List<String> ours = SpeedLines.of(LOG, "4321");
        assertEquals(6, ours.size());
        assertEquals("01-02 03:04:05.678  4321  4344 I Unity   : SPEEDTEST begins: 11 steps, about a minute", ours.get(0));
        assertEquals(Collections.emptyList(), SpeedLines.of(LOG, "43"));
        assertEquals(Collections.emptyList(), SpeedLines.of(LOG, ""));
        assertEquals(Collections.emptyList(), SpeedLines.of("", "4321"));
    }

    @Test
    public void theLinesOfTheTestAreKeptWhole() {
        List<String> ours = SpeedLines.of(LOG, "4321");
        assertEquals(3, SpeedLines.that(ours, "SPEEDTEST ").size());
        assertEquals(ours.get(2), SpeedLines.that(ours, "SLOWFRAME ").get(0));
        assertEquals(Collections.singletonList(ours.get(1)), SpeedLines.counter(Arrays.asList(ours.get(0), ours.get(1),
                "01-02 03:05:12.400  4321  4344 I Unity   : SPEEDTEST SCREEN: 1600 x 720, 60 Hz, limit 60 FPS")));
    }

    @Test
    public void eachWayTheTestCanEndIsCounted() {
        String p = "01-02 03:05:12.501  4321  4344 I Unity   : ";
        assertEquals(1, SpeedLines.ends(SpeedLines.of(LOG, "4321")));
        assertEquals(3, SpeedLines.ends(Arrays.asList(p + "SPEEDTEST BEST LEVEL FOR THIS PHONE: MEDIUM", p + "SPEEDTEST SLOW PART: HUD",
                p + "SPEEDTEST stopped: the hall did not open", p + "SPEEDTEST not started: The game is not ready yet. Try again.",
                p + "SPEEDTEST begins: 11 steps, about a minute", p + "a tale of a SPEEDTEST stopped: no")));
    }

    @Test
    public void theEndsAreCountedForEachProcess() {
        Map<String, Integer> all = SpeedLines.endsOfAll(LOG);
        assertEquals(2, all.size());
        assertEquals(Integer.valueOf(1), all.get("4321"));
        assertEquals(Integer.valueOf(1), all.get("900"));
        assertEquals(0, SpeedLines.endsOfAll("--------- beginning of main\n").size());
    }

    @Test
    public void anEndWithoutNumbersSaysWhy() {
        String p = "01-02 03:05:12.501  4321  4344 I Unity   : ";
        assertEquals("stopped: the hall did not open", SpeedLines.noNumbers(Arrays.asList(p + "SPEEDTEST begins: 11 steps, about a minute",
                p + "SPEEDTEST stopped: the hall did not open")));
        assertEquals("not started: The game is not ready yet. Try again.",
                SpeedLines.noNumbers(Collections.singletonList(p + "SPEEDTEST not started: The game is not ready yet. Try again.")));
        assertNull(SpeedLines.noNumbers(SpeedLines.of(LOG, "4321")));
    }

    @Test
    public void theLastLinesAreTheLastOnes() {
        assertEquals("c\nd\n", SpeedLines.last("a\nb\nc\nd\n", 2));
        assertEquals("a\nb\n", SpeedLines.last("a\nb", 5));
        assertEquals("", SpeedLines.last("", 5));
    }
}
