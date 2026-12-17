// The data lane's RegisterPlatform (App/RegisterPlatform.cs), the first step of AppRoot.Start(): the services under the
// Godot autoloads (PLAN 2.2) in the order nothing writes before the snapshot: ILog and IClock (they touch no file), then
// IFileStore, whose OpenForGame makes the first-run snapshot of the Godot files (PLAN 2.5a) before it lets anything
// write, or erases it once this build's migration window has ended (PLAN 2.5b), then IPlatform (Android's calls, its
// permission answers in App's Pump). Tests: Tests/App/AppRootDataStepsTests.
using System;
using System.IO;
using UnityEngine;
using WolfArena.Core;
using WolfArena.Save;

namespace WolfArena.App
{
    public static class PlatformServices
    {
        /// The files folder off a phone: this folder below Application.persistentDataPath (Godot's editor keeps user://
        /// in a folder of its own too; Unity keeps its own files, the Player log and the tests' results, beside it).
        public const string EditorFolder = "files";

        /// Tests only: the files folder (a temporary folder of the test's own), in place of the one the app finds.
        public static string GivenFolder;

        /// AppRoot's RegisterPlatform: Log as ILog, Clock as IClock, the files folder's FileStore as IFileStore (its
        /// snapshot made first, or erased once this build's migration window has ended: FileStore.OpenForGame with
        /// CarryOver.MIGRATION_WINDOW), Platform as IPlatform with its Process in the Pump. A files
        /// folder that cannot be found or opened is logged and no IFileStore is registered: then nothing reads or
        /// writes the player's files in this run (RegisterData starts no GameState), and the app never falls back to
        /// another folder, where it would not find them.
        public static void Register()
        {
            var log = new Log();
            Services.Register<ILog>(log);
            var clock = new Clock();
            Services.Register<IClock>(clock);
            string root = FolderFor(Application.platform == RuntimePlatform.Android, FileStore.AndroidFilesDir, GivenFolder,
                Application.persistentDataPath);
            if (root == null)
                log.Error("[LoneWolf] the files folder (Context.getFilesDir()) could not be found: no file is read or written in this run");
            else
                OpenFiles(root, clock, log);
            var platform = Platform.ForThisApp(log);
            Services.Register<IPlatform>(platform);
            Pump.Add(platform.Process);
        }

        /// The files folder (Godot's user://): a given one (tests); on an Android phone Context.getFilesDir()
        /// (`androidFilesDir`: FileStore.AndroidFilesDir), where the Godot game kept user:// and where the Unity build
        /// that replaces it finds the player's files, or null when that cannot be read (never another folder);
        /// anywhere else EditorFolder below `persistentDataPath` (Application.persistentDataPath), or null without it.
        public static string FolderFor(bool onAndroid, Func<string> androidFilesDir, string given, string persistentDataPath)
        {
            if (!string.IsNullOrEmpty(given))
                return given;
            if (onAndroid)
            {
                string dir = androidFilesDir?.Invoke();
                return string.IsNullOrEmpty(dir) ? null : dir;
            }
            return string.IsNullOrEmpty(persistentDataPath) ? null : Path.Combine(persistentDataPath, EditorFolder);
        }

        static void OpenFiles(string root, IClock clock, ILog log)
        {
            FileStore files;
            try
            {
                files = FileStore.OpenForGame(root, FileStore.InstalledVersionCode(), clock, log, CarryOver.MIGRATION_WINDOW);
            }
            catch (Exception e)
            {
                log.Error("[LoneWolf] the files folder " + root + " could not be opened (" + e.GetType().Name + ": " + e.Message
                    + "): no file is read or written in this run");
                return;
            }
            // sp-secure: on a phone the store goes under the sealing layer of the secret files (Save/SealedFileStore.cs:
            // it opens a sealed file whatever its switch says and seals only while the switch is on); the Editor and the
            // tests keep the files folder's store itself.
            ISecretCipher cipher = AndroidSecretCipher.ForThisPhone(log);
            Services.Register<IFileStore>(cipher == null ? files : new SealedFileStore(files, cipher, log, FileStore.GodotText));
            log.Print("WolfArena: user:// = " + files.Root);
        }
    }
}
