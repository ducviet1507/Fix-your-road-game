using System;
using System.Collections.Generic;
using Firebase;
using Firebase.Analytics;
using Firebase.Extensions;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Firebase Analytics events for the game. Events logged before Firebase is ready are queued.
    /// Consent: the UMP message writes the IAB TCF strings, which the Analytics SDK reads by itself.
    /// </summary>
    public static class GameAnalytics
    {
        static bool ready, starting;
        static readonly List<Action> queue = new List<Action>();

        public static void Init()
        {
            if (ready || starting) return;
            starting = true;
            FirebaseApp.CheckAndFixDependenciesAsync().ContinueWithOnMainThread(task =>
            {
                starting = false;
                if (task.Result != DependencyStatus.Available)
                {
                    Debug.LogWarning("[Analytics] Firebase not available: " + task.Result);
                    return;
                }
                ready = true;
                foreach (var a in queue) Safe(a);
                queue.Clear();
            });
        }

        static void Safe(Action a) { try { a(); } catch (Exception e) { Debug.LogWarning("[Analytics] " + e.Message); } }

        static void Log(string name, params Parameter[] ps)
        {
            Action a = () => FirebaseAnalytics.LogEvent(name, ps);
            if (ready) Safe(a);
            else if (queue.Count < 100) queue.Add(a);
        }

        static int Lv(int levelIndex) => levelIndex + 1;

        public static void LevelStart(int levelIndex, LevelDef def)
        {
            Log("level_start",
                new Parameter("level", Lv(levelIndex)),
                new Parameter("title", def != null ? def.title ?? "" : ""),
                new Parameter("theme", def != null ? def.theme ?? "" : ""),
                new Parameter("vehicle", def != null && !string.IsNullOrEmpty(def.vehicle) ? def.vehicle : "car"));
        }

        public static void LevelComplete(int levelIndex, float seconds, int toolsUsed, int undos, int stars)
        {
            Log("level_complete",
                new Parameter("level", Lv(levelIndex)),
                new Parameter("seconds", Mathf.RoundToInt(seconds)),
                new Parameter("tools_used", toolsUsed),
                new Parameter("undos", undos),
                new Parameter("stars", stars));
        }

        public static void LevelFail(int levelIndex, string reason, float seconds)
        {
            Log("level_fail",
                new Parameter("level", Lv(levelIndex)),
                new Parameter("reason", reason),
                new Parameter("seconds", Mathf.RoundToInt(seconds)));
        }

        public static void ToolUsed(int levelIndex, ToolType tool)
        {
            Log("tool_used", new Parameter("level", Lv(levelIndex)), new Parameter("tool", tool.ToString().ToLowerInvariant()));
        }

        public static void InterstitialShown(int levelIndex) => Log("interstitial_show", new Parameter("level", Lv(levelIndex)));

        public static void InterstitialSkipped(int levelIndex, string reason) =>
            Log("interstitial_skip", new Parameter("level", Lv(levelIndex)), new Parameter("reason", reason));

        public static void SetMaxLevel(int levelReached)
        {
            Action a = () => FirebaseAnalytics.SetUserProperty("max_level", levelReached.ToString());
            if (ready) Safe(a); else if (queue.Count < 100) queue.Add(a);
        }
    }
}
