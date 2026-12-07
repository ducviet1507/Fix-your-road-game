using System.Collections.Generic;
using System.Diagnostics;

namespace RoadPuzzle.EditorTools
{
    /// <summary>Checks that a level can be solved with its cards (beam search, AutoSolver).</summary>
    public static class LevelSolver
    {
        public static string Solve(int levelIndex, int beam = 300)
        {
            var def = LevelLibrary.Levels[levelIndex];
            var board = Board.Parse(def.rows);
            var cards = new List<Card>();
            foreach (var tc in def.tools) cards.Add(Card.From(tc));
            var sw = Stopwatch.StartNew();
            var moves = AutoSolver.Solve(board, cards, beam, null);
            if (moves == null) return $"L{levelIndex + 1} '{def.title}': NO solution found ({sw.ElapsedMilliseconds}ms)";
            return $"L{levelIndex + 1} '{def.title}': {moves.Count} moves ({sw.ElapsedMilliseconds}ms): {string.Join(" | ", moves.ConvertAll(m => m.ToString()).ToArray())}";
        }
    }
}
