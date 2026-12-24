package org.lonewolf.speedlab;

import static org.junit.Assert.assertEquals;
import static org.junit.Assert.assertFalse;
import static org.junit.Assert.assertNull;
import static org.junit.Assert.assertTrue;

import org.junit.Test;

import java.io.IOException;
import java.io.InputStream;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.List;

/** The whole run on a phone that is made up (MadeUpPhone): what it waits for, what it writes and what it says when it fails. */
public class SpeedRunTest {
    private final MadeUpPhone phone = new MadeUpPhone();

    private String go(int rounds) throws Exception {
        return new SpeedRun(phone, MadeUpPhone.GAME, rounds, 300).go();
    }

    private MadeUpPhone.Game game() {
        MadeUpPhone.Game g = new MadeUpPhone.Game();
        phone.games.add(g);
        return g;
    }

    private long times(String command) {
        return phone.done.stream().filter(d -> d.endsWith(command)).count();
    }

    @Test
    public void oneRoundGivesItsLinesItsPicturesAndThePhonesFacts() throws Exception {
        game();
        assertNull(go(1));
        assertEquals("finished", phone.files.get("result.txt").trim());
        String facts = phone.files.get("phone.txt");
        assertTrue(facts, facts.contains("model: Sample One\n"));
        assertTrue(facts, facts.contains("memory: 3906 MB, free 1465 MB\n"));
        assertTrue(facts, facts.contains("screen: 1600 x 720, 60 Hz now, can do 60 and 90 Hz\n"));
        assertTrue(facts, facts.contains("battery: 87 %, 31.5 C, charging\n"));
        String lines = phone.files.get("round1_speedtest.txt");
        assertEquals(lines, 3, lines.split("\n").length);
        assertTrue(lines, lines.contains("I Unity   : SPEEDTEST 1/11 LOW: fps 40.0 ms 25.0 slowest 60 over50 1 cpu 9.0 wait 12.0 draw 5.0 gpu - garbage 0\n"));
        assertFalse("a line of another process", lines.contains("EXTREME"));
        assertEquals(1, phone.files.get("round1_slowframe.txt").split("\n").length);
        assertEquals(1, phone.files.get("round1_fps.txt").split("\n").length);
        assertTrue(phone.files.get("round1_memory.txt").contains("TOTAL PSS"));
        assertTrue(phone.files.containsKey("round1_at_45s.png"));
        assertTrue(phone.files.containsKey("round1_page.png"));
        String state = phone.files.get("round1_state.txt");
        assertTrue(state, state.contains("ended after: 135 s\n"));
        assertTrue(state, state.contains("alive at the end: yes\n"));
        assertTrue(state, state.contains("heat before: 0 (cool)\n"));
        assertTrue(state, state.contains("heat after: 1 (warm)\n"));
        assertFalse("only a round that failed has them", phone.files.containsKey("round1_last_lines.txt"));
        assertFalse(phone.files.containsKey("round2_speedtest.txt"));
    }

    /** What a run leaves behind is, to the letter, what lab.py is tested with (its tests read the same folder). */
    @Test
    public void theFilesAreTheOnesOfTheSampleThatLabPyReads() throws Exception {
        for (int n = 1; n <= 2; n++) {
            MadeUpPhone.Game g = game();
            g.ends = n == 1 ? 100 : 120;
            g.result = texts("round" + n + "_speedtest.txt");
            g.result.remove(0);                 // (the line that says that it begins comes first by itself)
            g.slow = texts("round" + n + "_slowframe.txt");
            g.memory = sample("round" + n + "_memory.txt");
        }
        assertNull(go(2));
        for (String name : new String[] {"phone.txt", "result.txt", "round1_speedtest.txt", "round1_slowframe.txt", "round1_fps.txt", "round1_memory.txt",
            "round1_state.txt", "round2_speedtest.txt", "round2_slowframe.txt", "round2_fps.txt", "round2_memory.txt", "round2_state.txt"}) {
            assertEquals(name, sample(name), phone.files.get(name));
        }
    }

    private static List<String> texts(String name) throws IOException {
        List<String> out = new ArrayList<>();
        for (String line : sample(name).split("\n")) {
            out.add(SpeedLines.text(line));
        }
        return out;
    }

    private static String sample(String name) throws IOException {
        try (InputStream in = SpeedRunTest.class.getResourceAsStream("/sample/" + name)) {
            return new String(in.readAllBytes(), StandardCharsets.UTF_8);
        }
    }

    @Test
    public void whileTheGameMeasuresItIsHardlyLookedAt() throws Exception {
        game();
        assertNull(go(1));
        int looks = 0;
        int last = -99;
        boolean started = false;
        boolean over = false;
        for (String d : phone.done) {
            if (d.contains(" am start ")) {
                started = true;
                continue;
            }
            int at = started ? Integer.parseInt(d.substring(0, d.indexOf(' '))) : 0;
            if (d.contains(" save ")) {
                assertTrue("a picture is written only when the test is over: " + d, at >= 130);
            }
            if (started && !over && d.contains(" pidof ")) {
                looks++;
                assertTrue("not more often than every 5 s: " + d, at - last >= 5);
                last = at;
                over = at >= 130;
            }
        }
        assertTrue("looks: " + looks, looks <= 15);
        assertTrue("the first picture 45 s after the start", phone.done.contains("45 look"));
        assertEquals(2, times(" look"));
    }

    @Test
    public void aSlowPhoneIsWaitedFor() throws Exception {
        MadeUpPhone.Game g = game();
        g.opens = 25;
        g.ends = 291;
        assertNull(go(1));
        assertTrue(phone.files.get("round1_speedtest.txt").contains("BEST LEVEL"));
    }

    @Test
    public void aTestThatNeverEndsFailsInOneSentence() throws Exception {
        MadeUpPhone.Game g = game();
        g.ends = Integer.MAX_VALUE;
        g.otherLines = 500;
        assertEquals("round 1: the speed test did not end within 300 s", go(2));
        assertEquals("not finished: round 1: the speed test did not end within 300 s", phone.files.get("result.txt").trim());
        assertTrue(phone.files.containsKey("round1_page.png"));
        assertEquals(300, phone.files.get("round1_last_lines.txt").split("\n").length);
        assertTrue(phone.files.get("round1_state.txt").contains("alive at the end: yes\n"));
        assertEquals("no second round after it", 1, phone.started.size());
        assertTrue("it ends by itself soon after the wait", phone.now - 777_000 < 330_000);
    }

    @Test
    public void aGameThatIsNotThereFailsAtOnce() throws Exception {
        phone.installed = false;
        assertEquals("the game is not on this phone", go(1));
        assertEquals("not finished: the game is not on this phone", phone.files.get("result.txt").trim());
        assertTrue("the phone's facts all the same", phone.files.get("phone.txt").contains("model: Sample One\n"));
        assertEquals(0, phone.started.size());
    }

    @Test
    public void aGameThatDiesLeavesItsLastLinesAndTheReason() throws Exception {
        MadeUpPhone.Game g = game();
        g.dies = 72;
        g.otherLines = 700;
        assertEquals("round 1: the game died after 75 s", go(2));
        String last = phone.files.get("round1_last_lines.txt");
        assertEquals(300, last.split("\n").length);
        assertTrue(last, last.contains("line 699\n"));
        assertFalse(last, last.contains("line 10\n"));
        assertTrue(phone.files.get("round1_exit.txt").contains("LOW_MEMORY"));
        assertTrue(phone.files.get("round1_state.txt").contains("alive at the end: no\n"));
        assertTrue("what it had said until then", phone.files.get("round1_speedtest.txt").contains("SPEEDTEST begins"));
    }

    @Test
    public void aGameThatComesBackByItselfHasDiedToo() throws Exception {
        MadeUpPhone.Game g = game();
        assertNull(go(1));
        phone.files.clear();
        // (the same start, but from second 60 on another process stands there)
        MadeUpPhone other = new MadeUpPhone() {
            @Override
            public String sh(String command) {
                String said = super.sh(command);
                if (command.startsWith("pidof ") && !started.isEmpty() && now - 777_000 > 60_000) {
                    return "6789\n";
                }
                return said;
            }
        };
        String problem = new SpeedRun(other, MadeUpPhone.GAME, 1, 300).go();
        assertTrue(problem, problem.startsWith("round 1: the game died after 6"));
        assertTrue(g.pid != 6789);
    }

    @Test
    public void oneEmptyAnswerIsNoDeath() throws Exception {
        MadeUpPhone once = new MadeUpPhone() {
            private int asked;

            @Override
            public String sh(String command) {
                String said = super.sh(command);
                return command.startsWith("pidof ") && ++asked == 4 ? "" : said;
            }
        };
        assertNull(new SpeedRun(once, MadeUpPhone.GAME, 1, 300).go());
        assertTrue(once.files.get("round1_speedtest.txt").contains("BEST LEVEL"));
    }

    @Test
    public void aGameThatNeverOpensFails() throws Exception {
        game().opens = Integer.MAX_VALUE;
        assertEquals("round 1: the game did not start, or closed at once", go(1));
        assertTrue("it does not wait to the end for that", phone.now - 777_000 < 60_000);
    }

    @Test
    public void aTestThatGivesUpSaysWhy() throws Exception {
        MadeUpPhone.Game g = game();
        g.ends = 80;
        g.result = Collections.singletonList("SPEEDTEST stopped: the hall did not open");
        assertEquals("round 1: the speed test ended without numbers (stopped: the hall did not open)", go(1));
        assertTrue(phone.files.containsKey("round1_page.png"));
    }

    @Test
    public void theSecondRoundWaitsForItsOwnEnd() throws Exception {
        game().ends = 100;
        game().ends = 200;
        assertNull(go(2));
        assertTrue(phone.files.get("round1_state.txt").contains("ended after: 105 s\n"));
        assertTrue(phone.files.get("round2_state.txt").contains("ended after: 205 s\n"));
        assertTrue(phone.files.get("round2_speedtest.txt").contains("BEST LEVEL"));
        assertTrue(phone.files.containsKey("round2_at_45s.png"));
    }

    @Test
    public void theLinesFromBeforeAStartNeverCount() throws Exception {
        MadeUpPhone.Game first = game();
        MadeUpPhone.Game second = game();
        first.ends = 60;
        first.pid = 4242;
        second.ends = 150;
        second.pid = 4242;                  // (the phone gives the same number once more)
        assertNull(go(2));
        assertTrue(phone.files.get("round2_state.txt"), phone.files.get("round2_state.txt").contains("ended after: 155 s\n"));
    }

    @Test
    public void whatItChangesOnThePhoneIsPutBack() throws Exception {
        phone.settings.put("stay_on_while_plugged_in", "0");
        game().dies = 20;
        assertEquals("round 1: the game died after 20 s", go(1));
        assertEquals("0", phone.settings.get("stay_on_while_plugged_in"));
        assertFalse(phone.settings.containsKey("immersive_mode_confirmations"));
        assertTrue("the game is closed at the end", phone.done.get(phone.done.size() - 1).endsWith("am force-stop " + MadeUpPhone.GAME)
                || times("am force-stop " + MadeUpPhone.GAME) > 0);
    }

    @Test
    public void aPhoneWithoutPicturesStillGivesNumbers() throws Exception {
        phone.dark = true;
        game();
        assertNull(go(1));
        assertFalse(phone.files.containsKey("round1_page.png"));
        assertTrue(phone.files.get("round1_speedtest.txt").contains("BEST LEVEL"));
    }

    @Test
    public void wrongArgumentsAreRefusedBeforeAnythingIsDone() throws Exception {
        for (String bad : new String[] {"", "a b", "x;reboot", "$(x)", "nodots"}) {
            assertEquals("no package was given (-e game <package>)", new SpeedRun(phone, bad, 1, 300).go());
        }
        assertEquals("rounds: 1 or 2", new SpeedRun(phone, MadeUpPhone.GAME, 3, 300).go());
        assertEquals("rounds: 1 or 2", new SpeedRun(phone, MadeUpPhone.GAME, 0, 300).go());
        assertEquals("wait: 60 to 900 seconds", new SpeedRun(phone, MadeUpPhone.GAME, 1, 10).go());
        assertEquals(0, phone.done.size());
    }
}
