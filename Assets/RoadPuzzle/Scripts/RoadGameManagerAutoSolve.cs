#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>Editor-only test helper: an AUTO SOLVE button that finds a fix and plays it with the real tools.</summary>
    public partial class RoadGameManager
    {
        bool autoSolving;
        string autoStatus = "";
        GUIStyle autoStyle;

        void OnGUI()
        {
            if (autoStyle == null)
            {
                autoStyle = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(Screen.height * 0.018f), fontStyle = FontStyle.Bold };
            }
            float w = Screen.width * 0.26f, h = Screen.height * 0.045f;
            var r = new Rect(Screen.width - w - 12f, Screen.height * 0.13f, w, h);
            GUI.enabled = !autoSolving && !won && !busy && Board != null;
            if (GUI.Button(r, autoSolving ? "SOLVING..." : "AUTO SOLVE", autoStyle)) StartCoroutine(AutoSolve());
            GUI.enabled = true;
            if (!string.IsNullOrEmpty(autoStatus))
                GUI.Label(new Rect(r.x - w * 0.6f, r.yMax + 4f, w * 1.6f, h * 2f), autoStatus, new GUIStyle(GUI.skin.label) { fontSize = autoStyle.fontSize - 4, alignment = TextAnchor.UpperRight, normal = { textColor = Color.black } });
        }

        IEnumerator AutoSolve()
        {
            autoSolving = true;
            autoStatus = "Searching...";
            ClearPicks();
            var board = Board.Clone();
            var tools = new Dictionary<ToolType, int>(toolsLeft);
            int level = LevelIndex;
            List<SolveMove> moves = null;
            bool done = false;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var task = System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    // widen the beam until something is found
                    foreach (int beam in new[] { 60, 250, 800 })
                    {
                        moves = AutoSolver.Solve(board, tools, beam, () => level != LevelIndex);
                        if (moves != null) break;
                    }
                }
                catch (System.Exception e) { Debug.LogException(e); }
                done = true;
            });
            while (!done) yield return null;
            if (level != LevelIndex) { autoSolving = false; autoStatus = ""; yield break; }
            if (moves == null)
            {
                autoStatus = "No fix found (" + sw.ElapsedMilliseconds + " ms)";
                ui.Toast("Auto solve: no fix found", 2f);
                autoSolving = false;
                yield break;
            }
            autoStatus = moves.Count + " moves (" + sw.ElapsedMilliseconds + " ms)\n" + string.Join("\n", moves.ConvertAll(m => m.ToString()).ToArray());
            Debug.Log("[AutoSolve] L" + (level + 1) + ": " + autoStatus);
            foreach (var m in moves)
            {
                while (busy && !won && level == LevelIndex) yield return null;
                if (won || level != LevelIndex) break;
                yield return new WaitForSeconds(0.35f);
                PlayMove(m);
                yield return null;
                while (busy && !won && level == LevelIndex) yield return null;
            }
            autoSolving = false;
        }

        void PlayMove(SolveMove m)
        {
            activeTool = m.tool;
            switch (m.tool)
            {
                case ToolType.Rotate:
                case ToolType.Destroy:
                case ToolType.Raise:
                case ToolType.Lower:
                    ApplyOneTap(m.tool, m.a);
                    break;
                case ToolType.Swap:
                    { var a = m.a; var b = m.b; Apply(m.tool, () => Board.Swap(a, b), () => view.AnimateSwapLift(a, b)); }
                    break;
                case ToolType.Copy:
                    { var a = m.a; var b = m.b; Apply(m.tool, () => Board.Copy(a, b), () => view.AnimateCopyLift(a, b)); }
                    break;
                case ToolType.Push:
                    {
                        var p = m.a; var d = m.dir; var mv = new List<Board.Move>();
                        Apply(ToolType.Push, () => Board.Push(p, d, mv), () => view.AnimatePushLift(p, mv));
                    }
                    break;
            }
        }
    }
}
#endif
