using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using NUnit.Framework;
using UnityEngine;
using WolfArena.Core;

namespace WolfArena.EditorTools.Tests
{
    /// <summary>
    /// uwrun shot's driver (Editor/Shot.cs): what it accepts from uwrun, when it takes the picture, whose folders
    /// it lets the game write to, which errors it counts. The picture itself needs a graphics device: uwrun shot
    /// takes one (Tools/AGENTS.txt), these tests run without.
    /// </summary>
    public class ShotTests
    {
        static Dictionary<string, string> Asked()
        {
            return new Dictionary<string, string>
            {
                [Shot.SceneVar] = "Lobby",
                [Shot.OutVar] = "/slots/2/Logs/uwrun-shot.png",
                [Shot.WidthVar] = "1280",
                [Shot.HeightVar] = "720",
                [Shot.WaitVar] = "2",
                [Shot.ProductVar] = "Wolf Arena shot 2",
                [Shot.DataListVar] = "/slots/2/uwrun-shot.data",
                [Shot.ViewSizesVar] = "/users/x/.config/unity3d/Preferences/Editor-5.x/GameViewSizes.asset",
            };
        }

        static Shot.Settings Parse(Dictionary<string, string> env)
        {
            return Shot.Parse(name => env.TryGetValue(name, out var value) ? value : null);
        }

        static string Refusal(string name, string value)
        {
            var env = Asked();
            if (value == null)
                env.Remove(name);
            else
                env[name] = value;
            var e = Assert.Throws<ArgumentException>(() => Parse(env), name + " = " + value);
            return e.Message;
        }

        [Test]
        public void WhatUwrunAsksIsRead()
        {
            var s = Parse(Asked());
            Assert.That(s.Scene, Is.EqualTo("Lobby"));
            Assert.That(s.Out, Is.EqualTo("/slots/2/Logs/uwrun-shot.png"));
            Assert.That(s.Width, Is.EqualTo(1280));
            Assert.That(s.Height, Is.EqualTo(720));
            Assert.That(s.WaitS, Is.EqualTo(2.0));
            Assert.That(s.Product, Is.EqualTo("Wolf Arena shot 2"));
            Assert.That(s.DataList, Is.EqualTo("/slots/2/uwrun-shot.data"));
            Assert.That(s.ViewSizes, Is.EqualTo("/users/x/.config/unity3d/Preferences/Editor-5.x/GameViewSizes.asset"));
        }

        [Test]
        public void EveryGameSceneCanBeShotAndNothingElse()
        {
            foreach (string scene in SceneNames.All)
                Assert.That(Shot.IsScene(scene), Is.True, scene);
            Assert.That(Shot.IsScene("lobby"), Is.False, "names are exact");
            Assert.That(Shot.IsScene("Lobby "), Is.False);
            Assert.That(Shot.IsScene(""), Is.False);
            Assert.That(Shot.IsScene(null), Is.False);
            StringAssert.Contains("SceneNames.All (Bootstrap, Loading, Login, Lobby", Refusal(Shot.SceneVar, "Menu"));
            StringAssert.Contains("not ''", Refusal(Shot.SceneVar, null));
        }

        [Test]
        public void TheOutputIsAnAbsolutePng()
        {
            StringAssert.Contains("absolute path ending in .png", Refusal(Shot.OutVar, "shot.png"));
            StringAssert.Contains("ending in .png", Refusal(Shot.OutVar, "/slots/2/Logs/shot.jpg"));
            StringAssert.Contains("ending in .png", Refusal(Shot.OutVar, "/slots/2/Logs/shot.PNG"));
            Refusal(Shot.OutVar, null);
        }

        [Test]
        public void PicturesStaySmall()
        {
            // Each side 64 to 1920 pixels, 1920 x 1080 in all at most (the PNGs stay small).
            var env = Asked();
            env[Shot.WidthVar] = "1920";
            env[Shot.HeightVar] = "1080";
            Assert.That(Parse(env).Width, Is.EqualTo(1920));
            env[Shot.WidthVar] = "64";
            env[Shot.HeightVar] = "64";
            Assert.That(Parse(env).Height, Is.EqualTo(64));
            StringAssert.Contains("from 64 to 1920", Refusal(Shot.WidthVar, "63"));
            StringAssert.Contains("from 64 to 1920", Refusal(Shot.HeightVar, "1921"));
            StringAssert.Contains("whole pixels", Refusal(Shot.WidthVar, "1280.5"));
            StringAssert.Contains("whole pixels", Refusal(Shot.WidthVar, "-1280"));
            StringAssert.Contains("whole pixels", Refusal(Shot.WidthVar, " 1280"));
            StringAssert.Contains("whole pixels", Refusal(Shot.HeightVar, "1e3"));
            StringAssert.Contains("whole pixels", Refusal(Shot.HeightVar, null));
            env = Asked();
            env[Shot.WidthVar] = "1920";
            env[Shot.HeightVar] = "1920";
            StringAssert.Contains("1920 x 1080", Assert.Throws<ArgumentException>(() => Parse(env)).Message);
        }

        [Test]
        public void TheWaitIsSecondsUpToTwoMinutes()
        {
            var env = Asked();
            env[Shot.WaitVar] = "0";
            Assert.That(Parse(env).WaitS, Is.EqualTo(0.0));
            env[Shot.WaitVar] = "120";
            Assert.That(Parse(env).WaitS, Is.EqualTo(120.0));
            StringAssert.Contains("from 0 to 120", Refusal(Shot.WaitVar, "120.5"));
            StringAssert.Contains("UW_SHOT_WAIT_S", Refusal(Shot.WaitVar, "-1"));
            Refusal(Shot.WaitVar, "two");
            Refusal(Shot.WaitVar, "2,5");
            Refusal(Shot.WaitVar, null);
        }

        [Test]
        public void TheWaitReadsTheSameInEveryLanguage()
        {
            // uwrun passes "2.5"; a phone-style culture would read "2,5" as the number and "2.5" as 25 (PLAN 2.9).
            var before = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
                var env = Asked();
                env[Shot.WaitVar] = "2.5";
                Assert.That(Parse(env).WaitS, Is.EqualTo(2.5));
            }
            finally
            {
                Thread.CurrentThread.CurrentCulture = before;
            }
        }

        [Test]
        public void TheGameWritesOnlyToTheShotsOwnFolders()
        {
            // uwrun deletes the folders whose last part is the shot's product name; the driver lets the game
            // start only when its persistentDataPath and temporaryCachePath are such folders.
            StringAssert.Contains("start with 'Wolf Arena shot'", Refusal(Shot.ProductVar, "Wolf Arena"));
            StringAssert.Contains("name no folder", Refusal(Shot.ProductVar, "Wolf Arena shot 2/.."));
            Refusal(Shot.ProductVar, "Wolf Arena shot\\2");
            Refusal(Shot.ProductVar, null);
            StringAssert.Contains("absolute path", Refusal(Shot.DataListVar, "uwrun-shot.data"));
            Assert.That(Shot.OwnFolder("/users/x/.config/unity3d/Wolf Arena/Wolf Arena shot 2", "Wolf Arena shot 2"), Is.True);
            Assert.That(Shot.OwnFolder("/var/cache/Wolf Arena/Wolf Arena shot 2/", "Wolf Arena shot 2"), Is.True);
            Assert.That(Shot.OwnFolder("/users/x/.config/unity3d/Wolf Arena/Wolf Arena", "Wolf Arena shot 2"), Is.False,
                "the game's real folder, which PlayMode tests and other runs share");
            Assert.That(Shot.OwnFolder("/users/x/.config/unity3d/Wolf Arena/Wolf Arena shot 2/x", "Wolf Arena shot 2"), Is.False);
            Assert.That(Shot.OwnFolder("/users/x/.config/unity3d/Wolf Arena/Wolf Arena shot 1", "Wolf Arena shot 2"), Is.False);
            Assert.That(Shot.OwnFolder("", "Wolf Arena shot 2"), Is.False);
            Assert.That(Shot.OwnFolder(null, "Wolf Arena shot 2"), Is.False);
        }

        [Test]
        public void TheScreensSizeGoesOnlyIntoTheFileUwrunPutsBack()
        {
            // The play mode screen's size goes into Unity's per-user file of the game view's sizes; uwrun names the
            // file it keeps and puts back, and Take goes on only when it is this Editor's.
            StringAssert.Contains("absolute path to GameViewSizes.asset", Refusal(Shot.ViewSizesVar, "GameViewSizes.asset"));
            Refusal(Shot.ViewSizesVar, "/users/x/.config/unity3d/Preferences/Editor-5.x/GameViewSizes.asset.bak");
            Refusal(Shot.ViewSizesVar, "/users/x/.config/unity3d/Preferences/Editor-5.x/");
            Refusal(Shot.ViewSizesVar, null);
            string file = Shot.GameViewSizesFile();
            Assert.That(System.IO.Path.IsPathRooted(file), Is.True, file);
            Assert.That(System.IO.Path.GetFileName(file), Is.EqualTo(Shot.ViewSizesFileName));
            if (Application.platform == RuntimePlatform.LinuxEditor)
            {
                // Where uwrun keeps and puts it back (Tools/uwrun.sh: SHOT_SIZES): a Unity that moves it fails here
                // first, not in a shot.
                Assert.That(file.EndsWith("/unity3d/Preferences/Editor-5.x/GameViewSizes.asset", StringComparison.Ordinal), Is.True, file);
            }
        }

        [Test]
        public void TheTestWorldBannerIsDrawnOnlyWhenItIsAsked()
        {
            Assert.That(Parse(Asked()).TestWorldBanner, Is.False, "not asked: the game as every other build shows it");
            var env = Asked();
            env[Shot.TestWorldVar] = "";
            Assert.That(Parse(env).TestWorldBanner, Is.False);
            env[Shot.TestWorldVar] = "1";
            Assert.That(Parse(env).TestWorldBanner, Is.True);
            StringAssert.Contains("WA_SHOT_TEST_WORLD=1", Refusal(Shot.TestWorldVar, "yes"));
        }

        [Test]
        public void ThePictureWaitsForTheSceneItsTimeAndItsShaders()
        {
            double wait = 2.0;
            int frames = Shot.MinFrames;
            int quiet = Shot.QuietFrames;
            Assert.That(Shot.Ready(true, wait, frames, quiet, wait), Is.True);
            Assert.That(Shot.Ready(false, wait, frames, quiet, wait), Is.False, "the asked scene is not up yet");
            Assert.That(Shot.Ready(true, wait - 0.01, frames, quiet, wait), Is.False, "its time has not run");
            Assert.That(Shot.Ready(true, wait, frames - 1, quiet, wait), Is.False, "too few frames");
            Assert.That(Shot.Ready(true, wait, frames, quiet - 1, wait), Is.False, "a shader compiled too recently (it draws cyan)");
            Assert.That(Shot.Ready(true, 0.0, frames, quiet, 0.0), Is.True, "no wait asked");
        }

        [Test]
        public void OnlyTheGamesErrorsCount()
        {
            Assert.That(Shot.GameError(LogType.Error, "WolfArena.App.Bootstrap:Awake () (at Assets/WolfArena/Scripts/App/Bootstrap.cs:120)"), Is.True);
            Assert.That(Shot.GameError(LogType.Exception, "WolfArena.Game.ArenaEntry.Start ()"), Is.True);
            Assert.That(Shot.GameError(LogType.Assert, ""), Is.True);
            Assert.That(Shot.GameError(LogType.Error, null), Is.True);
            Assert.That(Shot.GameError(LogType.Exception,
                "UnityEditor.Search.SearchDatabase.GetDefaultSearchDatabase ()\nUnityEditor.EditorApplication.Internal_CallDelayFunctions ()"),
                Is.False, "the Editor's own (its search indexing, in batch mode)");
            Assert.That(Shot.GameError(LogType.Warning, "WolfArena.App.Bootstrap:Awake ()"), Is.False);
            Assert.That(Shot.GameError(LogType.Log, null), Is.False);
        }
    }
}
