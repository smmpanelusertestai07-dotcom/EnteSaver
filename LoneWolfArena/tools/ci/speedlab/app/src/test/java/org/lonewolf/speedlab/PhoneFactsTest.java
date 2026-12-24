package org.lonewolf.speedlab;

import static org.junit.Assert.assertEquals;

import org.junit.Test;

/** What the phone's own reports say in one line (every report here is made up). */
public class PhoneFactsTest {
    @Test
    public void theMemory() {
        assertEquals("3906 MB, free 1465 MB", PhoneFacts.memory("MemTotal:        4000000 kB\nMemFree:          200000 kB\nMemAvailable:    1500500 kB\nBuffers: 1 kB\n"));
        assertEquals("-, free -", PhoneFacts.memory("cat: /proc/meminfo: Permission denied\n"));
    }

    @Test
    public void theBattery() {
        String report = "Current Battery Service state:\n  AC powered: false\n  USB powered: true\n  status: %s\n  health: 2\n  present: true\n  level: 87\n"
                + "  scale: 100\n  voltage: 4212\n  temperature: 315\n  technology: Li-ion\n";
        assertEquals("87 %, 31.5 C, charging", PhoneFacts.battery(String.format(report, "2")));
        assertEquals("87 %, 31.5 C, full", PhoneFacts.battery(String.format(report, "5")));
        assertEquals("87 %, 31.5 C, not charging", PhoneFacts.battery(String.format(report, "3")));
        assertEquals("-", PhoneFacts.battery("Can't find service: battery\n"));
    }

    @Test
    public void theHeat() {
        String report = "IsStatusOverride: false\nThermalEventListeners:\n\tcallbacks: 2\nThermal Status: 1\nCached temperatures:\n"
                + "\tTemperature{mValue=99.0, mType=0, mName=OLD, mStatus=0}\nHAL Ready: true\nHAL connection:\n\tThermalHAL 2.0 connected: yes\n"
                + "Current temperatures from HAL:\n\tTemperature{mValue=38.4, mType=3, mName=SKIN, mStatus=1}\n"
                + "\tTemperature{mValue=52.13, mType=0, mName=CPU, mStatus=0}\nCurrent cooling devices from HAL:\n"
                + "\tCoolingDevice{mValue=0, mType=2, mName=fan}\n";
        assertEquals("1 (warm); SKIN 38.4, CPU 52.1", PhoneFacts.heat(report));
        assertEquals("0 (cool)", PhoneFacts.heat("Thermal Status: 0\n"));
        assertEquals("0 (cool); OLD 99.0", PhoneFacts.heat("Thermal Status: 0\nCached temperatures:\n\tTemperature{mValue=99.0, mType=0, mName=OLD, mStatus=0}\n"));
        assertEquals("-", PhoneFacts.heat("Can't find service: thermalservice\n"));
    }

    @Test
    public void theScreen() {
        assertEquals("1600 x 720, 60 Hz now, can do 60 and 90 Hz", PhoneFacts.screen(720, 1600, 60.000004f, new float[] {90.0f, 60.000004f, 60.0f}));
        assertEquals("2000 x 1000, 60 Hz now, can do 60 Hz", PhoneFacts.screen(2000, 1000, 59.94f, new float[] {59.94f}));
        assertEquals("2000 x 1000, 90 Hz now, can do 60, 90 and 120 Hz", PhoneFacts.screen(2000, 1000, 90f, new float[] {120f, 60f, 90f}));
    }

    @Test
    public void theVersionOfTheGame() {
        assertEquals("1.2.3-test.4 (1004)", PhoneFacts.version("Packages:\n  Package [a.b] (12ab):\n    versionCode=1004 minSdk=26 targetSdk=36\n    versionName=1.2.3-test.4\n"));
        assertEquals("-", PhoneFacts.version(""));
    }
}
