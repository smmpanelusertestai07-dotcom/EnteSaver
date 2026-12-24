package org.lonewolf.speedlab;

import static org.junit.Assert.assertNull;

import android.app.Instrumentation;
import android.app.UiAutomation;
import android.graphics.Bitmap;
import android.hardware.display.DisplayManager;
import android.os.Build;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.os.SystemClock;
import android.view.Display;

import androidx.test.ext.junit.runners.AndroidJUnit4;
import androidx.test.platform.app.InstrumentationRegistry;

import org.junit.Test;
import org.junit.runner.RunWith;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.nio.charset.StandardCharsets;

/**
 * The one test of this project. It runs on a real phone beside our game, which must be installed there already, and lets the
 * game's own speed test run: SpeedRun has the steps, this class what they need of the phone.
 *   am instrument -w -e game &lt;package&gt; -e rounds 1 -e wait 300 org.lonewolf.speedlab.test/androidx.test.runner.AndroidJUnitRunner
 * game: the game's package; rounds: how often its speed test runs, 1 or 2; wait: the longest wait for one end, in seconds.
 * The files lie in this app's own folder on the phone, /sdcard/Android/data/org.lonewolf.speedlab/files (those of an earlier
 * run are taken away first).
 */
@RunWith(AndroidJUnit4.class)
public class SpeedTestDriver {
    @Test
    public void theGamesOwnSpeedTest() throws Exception {
        Instrumentation inst = InstrumentationRegistry.getInstrumentation();
        Bundle args = InstrumentationRegistry.getArguments();
        File out = inst.getTargetContext().getExternalFilesDir(null);
        File[] old = out == null ? null : out.listFiles();
        for (File f : old == null ? new File[0] : old) {
            f.delete();
        }
        String problem = new SpeedRun(new RealPhone(inst, out), args.getString("game", ""), Integer.parseInt(args.getString("rounds", "1")),
                Integer.parseInt(args.getString("wait", "300"))).go();
        assertNull(problem, problem);
    }

    private static final class RealPhone implements SpeedRun.Phone {
        private final UiAutomation shell;
        private final Display display;
        private final File out;

        RealPhone(Instrumentation inst, File out) {
            this.shell = shell(inst);
            this.display = inst.getTargetContext().getSystemService(DisplayManager.class).getDisplay(Display.DEFAULT_DISPLAY);
            this.out = out;
        }

        /** The shell without Android's accessibility service: with that one on, every app does more work than for a player. */
        private static UiAutomation shell(Instrumentation inst) {
            return Build.VERSION.SDK_INT >= Build.VERSION_CODES.S ? inst.getUiAutomation(UiAutomation.FLAG_DONT_USE_ACCESSIBILITY)
                    : inst.getUiAutomation();
        }

        @Override
        public long millis() {
            return SystemClock.elapsedRealtime();
        }

        @Override
        public void rest(long ms) throws InterruptedException {
            Thread.sleep(ms);
        }

        @Override
        public String sh(String command) {
            return new String(printed(command), StandardCharsets.UTF_8);
        }

        private byte[] printed(String command) {
            ByteArrayOutputStream all = new ByteArrayOutputStream();
            try (InputStream in = new ParcelFileDescriptor.AutoCloseInputStream(shell.executeShellCommand(command))) {
                byte[] part = new byte[1 << 16];
                for (int n = in.read(part); n > 0; n = in.read(part)) {
                    all.write(part, 0, n);
                }
            } catch (IOException e) {
                // what it printed until then
            }
            return all.toByteArray();
        }

        @Override
        public String screen() {
            Display.Mode now = display.getMode();
            Display.Mode[] modes = display.getSupportedModes();
            float[] rates = new float[modes.length];
            for (int i = 0; i < modes.length; i++) {
                rates[i] = modes[i].getRefreshRate();
            }
            return PhoneFacts.screen(now.getPhysicalWidth(), now.getPhysicalHeight(), now.getRefreshRate(), rates);
        }

        /** The picture itself, which costs the game nothing more; where a phone does not give it, the file its own program makes. */
        @Override
        public Object look() {
            Bitmap picture = null;
            try {
                picture = shell.takeScreenshot();
            } catch (RuntimeException e) {
                // (below)
            }
            if (picture != null) {
                return picture;
            }
            byte[] png = printed("screencap -p");
            return png.length == 0 ? null : png;
        }

        @Override
        public void save(String name, Object look) {
            write(name, f -> {
                if (look instanceof Bitmap) {
                    ((Bitmap) look).compress(Bitmap.CompressFormat.PNG, 100, f);
                } else {
                    f.write((byte[]) look);
                }
            });
        }

        @Override
        public void write(String name, String text) {
            write(name, f -> f.write(text.getBytes(StandardCharsets.UTF_8)));
        }

        private interface Content {
            void to(OutputStream f) throws IOException;
        }

        private void write(String name, Content content) {
            try (OutputStream f = new FileOutputStream(new File(out, name))) {
                content.to(f);
            } catch (IOException e) {
                throw new IllegalStateException("cannot write " + name, e);
            }
        }
    }
}
