using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// Raise by pulling: with the Raise card active, press a tile and drag up. The rope stretches with growing
    /// resistance; past the mark (one tile's height of finger travel) letting go raises the tile, earlier it drops back.
    /// A tile that can't go higher only strains (red rope) and says why. Sideways drags still aim / turn the map.
    /// </summary>
    public partial class RoadGameManager
    {
        bool pullDrag, pullReady, pullBlockedTile;
        Vector2Int pullCell;
        float pullTick;

        const float PullMark = 0.9f;   // finger travel (in tile sizes on screen) that raises the tile

        /// <summary>Starts a pull if the drag began on a tile and goes mostly upwards.</summary>
        bool TryBeginPull(Vector2 delta)
        {
            if (!activeTool.HasValue || activeTool.Value != ToolType.Raise || busy) return false;
            if (!downCell.HasValue || !Board.InBounds(downCell.Value)) return false;
            if (delta.y <= 0f || delta.y < Mathf.Abs(delta.x) * 0.8f) return false;
            var p = downCell.Value;
            if (Board[p].IsWater) return false;
            pullCell = p;
            pullBlockedTile = !Board.CanPick(ToolType.Raise, p, false);
            pullReady = false; pullTick = 0f;
            armed = null;
            view.ShowArmed(null, null);
            view.ShowHover(null, null, true);
            view.BeginPull(p, pullBlockedTile);
            SfxPlayer.Play(Sfx.TileSelect);
            Haptics.Light();
            ui.SetStep(ToolType.Raise, 1, 1, pullBlockedTile ? "This one can't go any higher" : "Pull it up, then let go", false);
            return true;
        }

        void UpdatePullDrag(Vector2 pos)
        {
            float unit = Mathf.Max(30f, CellPx(pullCell));
            float pull = Mathf.Max(0f, (pos.y - downPos.y) / unit);
            // resistance grows the further it is pulled: the block never quite reaches the next level by hand
            float lift = 0.92f * (1f - Mathf.Exp(-pull / 0.85f));
            bool ready = !pullBlockedTile && pull >= PullMark;
            var hp = view.PullHandPoint(cam.ScreenPointToRay(pos), cam);
            var hand = hp ?? (BoardView.CellPos(pullCell) + Vector3.up * (BoardView.TopY(Board[pullCell]) + 0.5f + pull));
            view.UpdatePull(lift, hand, ready);
            if (ready != pullReady)
            {
                pullReady = ready;
                if (ready) { SfxPlayer.Play(Sfx.UIButton, 1.6f); Haptics.Medium(); }
                ui.SetStep(ToolType.Raise, 1, 1, ready ? "Let go to raise it" : "Pull it up, then let go", false);
            }
            // creaks as the rope stretches
            if (!ready && !pullBlockedTile && pull - pullTick > 0.3f) { pullTick = pull; SfxPlayer.Play(Sfx.UIButton, 0.75f + pull * 0.5f); Haptics.Light(); }
            if (pullBlockedTile && pull - pullTick > 0.35f) { pullTick = pull; Haptics.Light(); }
        }

        void EndPullDrag()
        {
            pullDrag = false;
            var p = pullCell;
            if (pullReady && toolsLeft.TryGetValue(ToolType.Raise, out var left) && left > 0)
            {
                Apply(ToolType.Raise, () => Board.Raise(p), () => view.FinishPull());
                if (toolsLeft[ToolType.Raise] < left) return;   // used: the block springs up
            }
            view.CancelPull();
            if (pullBlockedTile) Reject(ToolType.Raise, p);
            RefreshUI();
        }
    }
}
