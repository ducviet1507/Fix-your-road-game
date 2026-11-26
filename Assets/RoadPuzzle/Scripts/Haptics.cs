using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Short vibration feedback. On Android uses VibrationEffect (API 26+) so taps are light ticks,
    /// not the long default buzz. Can be switched off in Settings.
    /// </summary>
    public static class Haptics
    {
        const string Key = "RP_Haptics";

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(Key, 1) == 1;
            set { PlayerPrefs.SetInt(Key, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Never true at runtime; the reference makes Unity add the VIBRATE permission on Android.</summary>
        public static bool useLegacyVibrate;

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject vibrator;
        static int sdk;
        static bool initDone;

        static void Init()
        {
            if (initDone) return;
            initDone = true;
            try
            {
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                {
                    var activity = up.GetStatic<AndroidJavaObject>("currentActivity");
                    vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                }
                using (var v = new AndroidJavaClass("android.os.Build$VERSION")) sdk = v.GetStatic<int>("SDK_INT");
            }
            catch (System.Exception) { vibrator = null; }
        }
#endif

        public static void Vibrate(long ms, int amplitude)
        {
            if (!Enabled) return;
            if (useLegacyVibrate) { Handheld.Vibrate(); return; }
#if UNITY_ANDROID && !UNITY_EDITOR
            Init();
            if (vibrator == null) return;
            try
            {
                if (sdk >= 26)
                {
                    using (var ve = new AndroidJavaClass("android.os.VibrationEffect"))
                    {
                        var effect = ve.CallStatic<AndroidJavaObject>("createOneShot", ms, Mathf.Clamp(amplitude, 1, 255));
                        vibrator.Call("vibrate", effect);
                    }
                }
                else vibrator.Call("vibrate", ms);
            }
            catch (System.Exception) { }
#elif UNITY_IOS && !UNITY_EDITOR
            if (amplitude >= 200) Handheld.Vibrate();
#endif
        }

        public static void Light() => Vibrate(12, 70);
        public static void Medium() => Vibrate(25, 140);
        public static void Heavy() => Vibrate(70, 255);
        public static void Warning() => Vibrate(45, 110);
        public static void Success() => Vibrate(40, 200);

        /// <summary>Default haptic for each sound event.</summary>
        public static void For(Sfx id)
        {
            switch (id)
            {
                case Sfx.UIButton:
                case Sfx.ToolSelect:
                case Sfx.TileSelect:
                    Light(); break;
                case Sfx.Rotate:
                case Sfx.Push:
                case Sfx.Swap:
                case Sfx.Copy:
                case Sfx.Raise:
                case Sfx.Lower:
                case Sfx.Undo:
                case Sfx.Restart:
                    Medium(); break;
                case Sfx.Destroy:
                case Sfx.CarExplode:
                    Heavy(); break;
                case Sfx.Invalid:
                case Sfx.OutOfTools:
                    Warning(); break;
                case Sfx.Win:
                case Sfx.AllComplete:
                    Success(); break;
                case Sfx.ToolLand:
                    Light(); break;
            }
        }
    }
}
