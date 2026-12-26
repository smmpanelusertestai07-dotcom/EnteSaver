// The mobile lane: the rules of Scripts/Core/Mobile/PhonePolicy.cs (the screen's sleep, a phone call, the heat's steps,
// freeing memory, the network's lines, the retry schedule). Runs under dotnet too.
using System;
using System.Collections.Generic;
using NUnit.Framework;

namespace WolfArena.Core.Tests
{
    [Category("Golden")]
    public class PhonePolicyTests
    {
        [Test]
        public void TheScreenStaysOnInMatchesAndWhileTheMenusAreTouched()
        {
            foreach (string scene in new[] { SceneNames.Bootstrap, SceneNames.Loading, SceneNames.Arena, SceneNames.TeamArena,
                         SceneNames.TeamArenaNet, null, "Unknown" })
                Assert.That(ScreenAwake.KeepOn(scene, 3600.0, 0), Is.True, "always on in " + (scene ?? "null"));
            foreach (string menu in new[] { SceneNames.Login, SceneNames.Lobby, SceneNames.HudEditor })
            {
                Assert.That(ScreenAwake.KeepOn(menu, 0.0, 0), Is.True);
                Assert.That(ScreenAwake.KeepOn(menu, ScreenAwake.MENU_IDLE_S - 0.1, 0), Is.True);
                Assert.That(ScreenAwake.KeepOn(menu, ScreenAwake.MENU_IDLE_S, 0), Is.False, "the phone's own timeout in " + menu);
                Assert.That(ScreenAwake.KeepOn(menu, 3600.0, 1), Is.True, "a hold keeps it on");
            }
        }

        [TestCase(0, false)]
        [TestCase(1, true)]
        [TestCase(2, true)]
        [TestCase(3, false)]
        [TestCase(4, true)]
        [TestCase(5, true)]
        [TestCase(6, false)]
        [TestCase(-2, false)]
        public void APhoneCallIsTheTelephonesModes(int mode, bool call) =>
            Assert.That(PhoneCall.IsCall(mode), Is.EqualTo(call));

        [Test]
        public void TheHeatStepsDownOnceAfterAHoldThenWaits()
        {
            var heat = new HeatSteps();
            Assert.That(heat.Check(1.0, HeatSteps.SEVERE, 2), Is.EqualTo(-1), "the first hot reading starts the hold");
            Assert.That(heat.Check(4.0, HeatSteps.SEVERE, 2), Is.EqualTo(-1), "4 s hot");
            Assert.That(heat.Check(1.0, HeatSteps.SEVERE + 1, 2), Is.EqualTo(1), "5 s hot: HIGH to MEDIUM");
            Assert.That(heat.Check(60.0, HeatSteps.SEVERE, 1), Is.EqualTo(-1), "the next step waits");
            Assert.That(heat.Check(60.0, HeatSteps.SEVERE, 1), Is.EqualTo(0), "120 s later: LOW");
            Assert.That(heat.Check(300.0, HeatSteps.SEVERE, 0), Is.EqualTo(-1), "never below LOW");
            Assert.That(heat.Steps, Is.EqualTo(2));
        }

        [Test]
        public void OnLowAHotPhoneGetsTheCapOnceNobodyFightsUntilTheMatchIsLeft()
        {
            var cap = new HeatCap();
            Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 0, true), Is.False, "the first hot reading starts the hold");
            Assert.That(cap.Check(4.0, HeatSteps.SEVERE, 0, true), Is.False, "4 s hot");
            Assert.That(cap.Check(1.0, HeatSteps.SEVERE + 1, 0, true), Is.True, "5 s hot");
            Assert.That(cap.On, Is.False, "due: it begins when nobody fights");
            Assert.That(cap.Check(5.0, HeatSteps.SEVERE - 1, 0, true), Is.False, "cooler before the break: nothing is due");
            Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 0, true), Is.False, "a new hold");
            Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 0, true), Is.True);
            cap.Begin();
            Assert.That(cap.On, Is.True);
            Assert.That(cap.Check(5.0, 0, 0, true), Is.False);
            Assert.That(cap.On, Is.True, "cool again: the match goes on as it is, the rate does not change twice in it");
            Assert.That(cap.Leave(), Is.True, "the line is due");
            Assert.That((cap.On, cap.Leave()), Is.EqualTo((false, false)), "once");
        }

        [Test]
        public void TheCapIsForLowAndForAMatchAlone()
        {
            var cap = new HeatCap();
            for (int i = 0; i < 9; i++)
                Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 1, true), Is.False, "MEDIUM: HeatSteps takes a level first");
            for (int i = 0; i < 9; i++)
                Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 0, false), Is.False, "the lobby has its own rest");
            Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 0, true), Is.False, "and what was hot there does not count");
            Assert.That(cap.Check(double.NaN, HeatSteps.SEVERE, 0, true), Is.False, "a bad time counts as none");
            Assert.That(cap.Check(double.PositiveInfinity, HeatSteps.SEVERE, 0, true), Is.False);
            Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 0, true), Is.True);
            cap.Forget();
            Assert.That(cap.Check(5.0, HeatSteps.SEVERE, 0, true), Is.False, "the app was away: a new hold");
        }

        [Test]
        public void CoolingDownStartsTheHoldAgainAndNeverStepsUp()
        {
            var heat = new HeatSteps();
            Assert.That(heat.Check(4.0, HeatSteps.SEVERE, 3), Is.EqualTo(-1));
            Assert.That(heat.Check(4.0, HeatSteps.SEVERE, 3), Is.EqualTo(-1), "4 s hot");
            Assert.That(heat.Check(1.0, HeatSteps.SEVERE - 1, 3), Is.EqualTo(-1), "moderate: the hold starts again");
            Assert.That(heat.Check(1.0, HeatSteps.SEVERE, 3), Is.EqualTo(-1), "hot again: a new hold");
            Assert.That(heat.Check(4.0, HeatSteps.SEVERE, 3), Is.EqualTo(-1));
            Assert.That(heat.Check(1.0, HeatSteps.SEVERE, 3), Is.EqualTo(2), "EXTREME to HIGH");
            Assert.That(heat.Check(500.0, 0, 2), Is.EqualTo(-1), "cool: nothing goes back up by itself");
            Assert.That(heat.Check(double.NaN, HeatSteps.SEVERE, 5), Is.EqualTo(-1), "a bad time counts as none");
            Assert.That(heat.Check(double.PositiveInfinity, HeatSteps.SEVERE, 2), Is.EqualTo(-1), "an endless time counts as none");
        }

        [Test]
        public void TheFirstHotReadingNeverStepsWhateverTimeCameBeforeIt()
        {
            var heat = new HeatSteps();
            Assert.That(heat.Check(3600.0, HeatSteps.SEVERE + 2, 3), Is.EqualTo(-1), "an hour since the last reading");
            Assert.That(heat.Check(HeatSteps.HOT_HOLD_S, HeatSteps.SEVERE, 3), Is.EqualTo(2));
        }

        [Test]
        public void AfterTheBackgroundTheHoldStartsAgain()
        {
            var heat = new HeatSteps();
            Assert.That(heat.Check(1.0, HeatSteps.SEVERE, 3), Is.EqualTo(-1));
            Assert.That(heat.Check(3.0, HeatSteps.SEVERE, 3), Is.EqualTo(-1), "3 s hot, then the app went away");
            heat.Forget();
            Assert.That(heat.Check(HeatSteps.HOT_HOLD_S, HeatSteps.SEVERE, 3), Is.EqualTo(-1), "the first reading after it");
            Assert.That(heat.Check(HeatSteps.HOT_HOLD_S, HeatSteps.SEVERE, 3), Is.EqualTo(2));
        }

        [Test]
        public void AFullPhoneIsToldAtMostOnceInTheGap()
        {
            var disk = new DiskWatch();
            Assert.That(disk.Check(0.0, -1), Is.Null, "the space is not known");
            Assert.That(disk.Check(0.0, DiskWatch.LOW_BYTES), Is.Null, "space enough");
            Assert.That(disk.Check(1.0, 4096), Is.EqualTo(DiskWatch.FULL_NOTE));
            Assert.That(disk.Check(2.0, 0), Is.Null, "once in the gap");
            Assert.That(disk.Check(1.0 + DiskWatch.GAP_S, 0), Is.EqualTo(DiskWatch.FULL_NOTE));
        }

        [Test]
        public void WhatTheAccountHangsOnIsSaidWhateverThePhoneSaysOfItsSpace()
        {
            StorageGate.ResetForTests();
            try
            {
                var disk = new DiskWatch();
                Assert.That(StorageGate.Why, Is.Empty);
                int told = 0;
                StorageGate.Changed += () => told++;
                StorageGate.SetKey(StorageGate.FULL);
                StorageGate.SetKey(StorageGate.FULL);
                Assert.That(told, Is.EqualTo(1), "told once, when it changes");
                Assert.That(disk.Check(0.0, 9L << 30), Is.EqualTo("STORAGE IS FULL: FREE SOME SPACE"), "a refused write: the phone says it has room");
                Assert.That(disk.Check(DiskWatch.MUST_GAP_S - 1.0, 9L << 30), Is.Null);
                Assert.That(disk.Check(DiskWatch.MUST_GAP_S, -1), Is.EqualTo(StorageGate.FULL), "again, sooner than an ordinary save's line");

                StorageGate.SetCopy(StorageGate.NOT_COPIED);
                Assert.That(StorageGate.Why, Is.EqualTo("NOTHING IS SAVED NOW: FREE SOME SPACE, THEN START THE GAME AGAIN"), "the copy's line first");
                StorageGate.SetKey(null);
                Assert.That(told, Is.EqualTo(2));
                Assert.That(StorageGate.Why, Is.EqualTo(StorageGate.NOT_COPIED));
                StorageGate.SetCopy("");
                Assert.That(told, Is.EqualTo(3));
                Assert.That(StorageGate.Why, Is.Empty);
                Assert.That(disk.Check(1000.0, 9L << 30), Is.Null, "nothing is wrong any more");

                StorageGate.SetKey("ANOTHER REASON");
                Assert.That(StorageGate.Full, Is.False);
                Assert.That(disk.Check(2000.0, 9L << 30), Is.Null, "not the storage's: not this line's");
            }
            finally
            {
                StorageGate.ResetForTests();
            }
        }

        [Test]
        public void MemoryIsFreedAtMostOnceInTheGap()
        {
            var trim = new MemoryTrim();
            Assert.That(trim.Ask(0.0), Is.True);
            Assert.That(trim.Ask(10.0), Is.False);
            Assert.That(trim.Ask(MemoryTrim.GAP_S - 0.01), Is.False);
            Assert.That(trim.Ask(MemoryTrim.GAP_S), Is.True);
        }

        const long MB = 1024 * 1024;

        /// <summary>The phone's own numbers: one with 4 GB closes apps under 216 MB free, so under 432 it is about to.</summary>
        [Test]
        public void APhoneIsShortOfMemoryBeforeItClosesApps()
        {
            Assert.That(new PhoneMemory(1500 * MB, 216 * MB, false).Short, Is.False);
            Assert.That(new PhoneMemory(432 * MB, 216 * MB, false).Short, Is.False);
            Assert.That(new PhoneMemory(432 * MB - 1, 216 * MB, false).Short, Is.True, "less than twice the limit");
            Assert.That(new PhoneMemory(100 * MB, 216 * MB, false).Short, Is.True, "under the limit itself");
            Assert.That(new PhoneMemory(1500 * MB, 216 * MB, true).Short, Is.True, "the phone's own word counts whatever is free");
            Assert.That(new PhoneMemory(100 * MB, 0, false).Short, Is.False, "a phone that does not tell its limit");
            Assert.That(new PhoneMemory(0, 0, true).Short, Is.True);
            Assert.That(new PhoneMemory(-1, 216 * MB, false).Short, Is.False, "nor what is free");
            Assert.That(default(PhoneMemory).Short, Is.False);
        }

        /// <summary>Asked every ten seconds: how often a phone that is short all the time, or now and then, counts as a warning.</summary>
        [Test]
        public void AShortPhoneWarnsAtOnceAndAtMostOnceAMinute()
        {
            var enough = new PhoneMemory(900 * MB, 216 * MB, false);
            var few = new PhoneMemory(300 * MB, 216 * MB, false);
            Assert.That(MemoryWatch.CHECK_S, Is.EqualTo(10.0));
            Assert.That(MemoryWatch.GAP_S, Is.EqualTo(60.0));

            List<double> Warned(Func<double, PhoneMemory> phone, double until)
            {
                var watch = new MemoryWatch();
                var at = new List<double>();
                for (double t = 0.0; t <= until; t += MemoryWatch.CHECK_S)
                    if (watch.Check(t, phone(t)))
                        at.Add(t);
                return at;
            }

            Assert.That(Warned(t => enough, 3600.0), Is.Empty);
            Assert.That(Warned(t => t < 30.0 ? enough : few, 80.0), Is.EqualTo(new[] { 30.0 }), "at once");
            // short for an hour: what it does not use is gone after the first one, so each next one waits twice as long
            Assert.That(Warned(t => few, 3600.0), Is.EqualTo(new[] { 0.0, 60.0, 180.0, 420.0, 900.0, 1380.0, 1860.0, 2340.0, 2820.0, 3300.0 }));
            // short in every second look: once a minute, and never more
            Assert.That(Warned(t => t % 20.0 == 0.0 ? few : enough, 300.0), Is.EqualTo(new[] { 0.0, 60.0, 120.0, 180.0, 240.0, 300.0 }));
            // short again after a while of enough: at once
            Assert.That(Warned(t => t < 200.0 || t >= 500.0 ? few : enough, 560.0), Is.EqualTo(new[] { 0.0, 60.0, 180.0, 500.0, 560.0 }));
        }

        [Test]
        public void ThePlayerReadsALineOnlyWhenTheInternetCameOrWent()
        {
            NetSample wifi = NetSample.Up(NetKind.Wifi), mobile = NetSample.Up(NetKind.Mobile);
            Assert.That(NetNotes.For(wifi, NetSample.Offline), Is.EqualTo("YOU ARE OFFLINE - TRAINING STILL WORKS."),
                "Not as Godot (OWNER CHANGE 15 Dec): TRAINING while PLAY WITHOUT INTERNET is hidden");
            Assert.That(NetNotes.For(NetSample.Offline, mobile), Is.EqualTo(NetNotes.BACK));
            Assert.That(NetNotes.For(wifi, mobile), Is.Null, "Wi-Fi to mobile data stays online");
            var saver = mobile;
            saver.DataSaver = true;
            saver.Metered = true;
            Assert.That(NetNotes.For(mobile, saver), Is.Null);
            var portal = new NetSample { Kind = NetKind.Wifi, CaptivePortal = true };
            Assert.That(NetNotes.For(mobile, portal), Is.EqualTo(NetNotes.SIGN_IN));
            Assert.That(NetNotes.For(portal, portal), Is.Null);
            Assert.That(NetNotes.For(portal, wifi), Is.EqualTo(NetNotes.BACK), "signed in");
            var notValidated = new NetSample { Kind = NetKind.Wifi };
            Assert.That(NetNotes.For(wifi, notValidated), Is.Null, "Android's own check failing alone says nothing");
        }

        [Test]
        public void TheLinesShowInTheLoginAndTheLobbyOnly()
        {
            Assert.That(PhoneLines.ShowIn(SceneNames.Login), Is.True);
            Assert.That(PhoneLines.ShowIn(SceneNames.Lobby), Is.True);
            foreach (string scene in new[] { SceneNames.Bootstrap, SceneNames.Loading, SceneNames.Arena, SceneNames.TeamArena,
                         SceneNames.TeamArenaNet, SceneNames.HudEditor, null, "", "Unknown" })
                Assert.That(PhoneLines.ShowIn(scene), Is.False, "a line waits in " + (scene ?? "null"));
        }

        /// <summary>The reviewer's case (round 3): the lobby's START loading a match covers the lobby with its card and the
        /// arena comes next: a line that comes then waits for the next menu.</summary>
        [Test]
        public void ALineWaitsWhileTheLobbysStartLoadsAMatch()
        {
            Assert.That(PhoneLines.ShowIn(SceneNames.Lobby, true), Is.False, "START's match card over the lobby");
            Assert.That(PhoneLines.ShowIn(SceneNames.Lobby, false), Is.True);
            Assert.That(PhoneLines.ShowIn(SceneNames.Login, false), Is.True);
            Assert.That(PhoneLines.ShowIn(SceneNames.Login, true), Is.False);
            Assert.That(PhoneLines.ShowIn(SceneNames.Arena, false), Is.False, "a match: never");
            Assert.That(PhoneLines.ShowIn(null, false), Is.False);
        }

        [Test]
        public void ALineIsTheLobbyNoticesTextAndCaption()
        {
            PhoneLines.Split(NetNotes.NO_INTERNET, out string text, out string caption);
            Assert.That(text, Is.EqualTo(NetNotes.OFFLINE), "lobby_net.gd's own words");
            Assert.That(caption, Is.EqualTo(NetNotes.STILL_WORKS));
            PhoneLines.Split(NetNotes.SIGN_IN, out text, out caption);
            Assert.That(text, Is.EqualTo("THIS WI-FI NEEDS A SIGN-IN"));
            Assert.That(caption, Is.EqualTo("OPEN THE PHONE'S WI-FI SETTINGS"), "(short enough beside its text in the lobby's notice)");
            PhoneLines.Split(HeatSteps.HOT_NOTE + "HIGH", out text, out caption);
            Assert.That(text, Is.EqualTo("THE PHONE IS HOT"));
            Assert.That(caption, Is.EqualTo("GRAPHICS LOWERED TO HIGH"));
            PhoneLines.Split(DiskWatch.FULL_NOTE, out text, out caption);
            Assert.That(text, Is.EqualTo("PHONE STORAGE FULL"));
            Assert.That(caption, Is.EqualTo("FREE SOME SPACE SO THE GAME CAN SAVE"));
            PhoneLines.Split(NetNotes.BACK, out text, out caption);
            Assert.That(text, Is.EqualTo("BACK ONLINE"));
            Assert.That(caption, Is.Empty, "no caption");
            PhoneLines.Split(null, out text, out caption);
            Assert.That(text + caption, Is.Empty);
            PhoneLines.Split("A - B - C", out text, out caption);
            Assert.That(text, Is.EqualTo("A"));
            Assert.That(caption, Is.EqualTo("B - C"), "the first one splits");
        }

        [Test]
        public void TheRetriesWaitLongerUpToTheCap()
        {
            var b = new Backoff();
            Assert.That(b.Fail(), Is.EqualTo(1.0));
            Assert.That(b.Fail(), Is.EqualTo(2.0));
            Assert.That(b.Fail(), Is.EqualTo(4.0));
            Assert.That(b.Fail(), Is.EqualTo(8.0));
            Assert.That(b.Fail(), Is.EqualTo(16.0));
            Assert.That(b.Fail(), Is.EqualTo(30.0));
            for (int i = 0; i < 100; i++)
                Assert.That(b.Fail(), Is.EqualTo(30.0), "capped, and no overflow after many");
            Assert.That(b.Fail(1.0), Is.EqualTo(37.5), "a quarter more at most");
            Assert.That(b.Fail(7.0), Is.EqualTo(37.5));
            Assert.That(b.Fail(double.NaN), Is.EqualTo(30.0));
            b.Reset();
            Assert.That(b.Failures, Is.EqualTo(0));
            Assert.That(b.Fail(0.5), Is.EqualTo(1.125));
        }
    }
}
