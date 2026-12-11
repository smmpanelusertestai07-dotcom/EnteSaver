// The coins lane's: Godot's OS.get_system_dir(OS.SYSTEM_DIR_PICTURES) for DOWNLOAD QR (scripts/lobby_buy.gd save_qr:
// the PNG goes into <Pictures>/WolfArena). On Android the shared Pictures folder (Environment
// .getExternalStoragePublicDirectory(DIRECTORY_PICTURES), as Godot's GodotIO.getSystemDir with shared storage);
// elsewhere the user's own Pictures folder. Handed to the UI (CoinsBuy.PicturesDir) before the first scene loads, so
// no lane's AppRoot step has to know of it.
using System;
using UnityEngine;
using WolfArena.UI;

namespace WolfArena.App
{
    public static class Pictures
    {
        /// <summary>The phone's Pictures folder ("" when there is none).</summary>
        public static string Dir()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var env = new AndroidJavaClass("android.os.Environment"))
                {
                    string kind = env.GetStatic<string>("DIRECTORY_PICTURES");
                    using (var dir = env.CallStatic<AndroidJavaObject>("getExternalStoragePublicDirectory", kind))
                        return dir != null ? dir.Call<string>("getAbsolutePath") ?? "" : "";
                }
            }
            catch (Exception)
            {
                return "";
            }
#else
            try
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.MyPictures) ?? "";
            }
            catch (Exception)
            {
                return "";
            }
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            CoinsBuy.PicturesDir = Dir;
        }
    }
}
