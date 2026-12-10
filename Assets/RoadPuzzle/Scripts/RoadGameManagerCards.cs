using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace RoadPuzzle
{
    /// <summary>
    /// The original game's cards on a phone. Pick a card in the bar; its pattern follows your finger over the island as
    /// a coloured plate (green = it can go here, red = it can't). Let go to leave it there, turn / flip it with the
    /// buttons, tap the same spot again (or ✓) to use the card. Copy, Hand and Swap take two steps: first the tiles to
    /// take, then where they go. Dragging off the island turns the map.
    /// </summary>
    public partial class RoadGameManager
    {
        readonly List<Card> cards = new List<Card>();
        int activeCard = -1;
        /// <summary>The player picked the active card themselves (an automatically picked card isn't turned by the first tap).</summary>
        bool cardPicked;

        int aimRot;          // footprint quarter turns (Push: = direction)
        bool aimFlip;
        int aimTurn;         // Copy / Hand: extra turn of the carried tiles
        Vector2Int? aimAt;   // pivot cell of the plate
        Vector2Int? pickA;   // two-step tools: the area already taken
        int pickRot; bool pickFlip;
        bool aimMoved;       // the plate moved during this touch (so letting go doesn't use the card)

        Card ActiveCard => activeCard >= 0 && activeCard < cards.Count ? cards[activeCard] : null;

        int FirstAvailableCard()
        {
            for (int i = 0; i < cards.Count; i++) if (cards[i].uses > 0) return i;
            return -1;
        }

        int[] Uses()
        {
            var u = new int[cards.Count];
            for (int i = 0; i < cards.Count; i++) u[i] = cards[i].uses;
            return u;
        }

        void SetUses(int[] u) { for (int i = 0; i < cards.Count && i < u.Length; i++) cards[i].uses = u[i]; }

        Sprite ToolSprite(ToolType t)
        {
            if (!uiSkin) return null;
            switch (t)
            {
                case ToolType.Swap: return uiSkin.iconSwap;
                case ToolType.Copy: return uiSkin.iconCopy;
                case ToolType.Push: return uiSkin.iconPush;
                case ToolType.Rotate: return uiSkin.iconRotate;
                case ToolType.Destroy: return uiSkin.iconDestroy;
                case ToolType.Raise: return uiSkin.iconRaise;
                case ToolType.Lower: return uiSkin.iconLower;
                case ToolType.Slide: return uiSkin.iconArrow;
                default: return null;
            }
        }

        // ------------------------------------------------------------ cards
        public void SelectCard(int i)
        {
            if (busy || i < 0 || i >= cards.Count) return;
            if (cards[i].uses <= 0) { SfxPlayer.Play(Sfx.Invalid); ui.Toast("This card is used up"); return; }
            // the picked card again: only the push card turns (its arrow picks the direction); pieces and
            // patterns go down exactly as printed on the card, like the original
            if (activeCard == i)
            {
                if (cards[i].tool == ToolType.Slide && !pickA.HasValue) TurnAim(1);
                else if (!aimAt.HasValue) SetAim(DefaultAimCell());
                return;
            }
            activeCard = i;
            cardPicked = true;
            SfxPlayer.Play(Sfx.ToolSelect);
            ClearAim();
            RefreshUI();
            // like the original: the card's piece / plate appears floating over the map straight away
            SetAim(DefaultAimCell());
        }

        void ClearAim()
        {
            aimAt = null; pickA = null; aimRot = 0; aimFlip = false; aimTurn = 0;
            if (view) { view.ClearCardPreview(); view.DropArea(); view.ShowHover(null, null, true); view.ClearMarkers(); }
        }

        public void CancelAim()
        {
            if (busy) return;
            SfxPlayer.Play(Sfx.UIButton);
            if (pickA.HasValue) { pickA = null; view.DropArea(); }
            else aimAt = null;
            UpdatePreview(); RefreshUI();
        }

        /// <summary>⟲ / ⟳: turn the pattern (or, for a picked area, the tiles being carried; for Push the arrow).</summary>
        public void TurnAim(int dir)
        {
            var c = ActiveCard;
            if (busy || c == null) return;
            SfxPlayer.Play(Sfx.Rotate, 1.3f);
            if (pickA.HasValue && (c.tool == ToolType.Copy || c.tool == ToolType.Push)) aimTurn = (aimTurn + dir + 4) % 4;
            else if (!pickA.HasValue) aimRot = (aimRot + dir + 4) % 4;
            UpdatePreview(); RefreshUI();
        }

        /// <summary>Holding a card: pick it and flip its piece.</summary>
        public void HoldCard(int i)
        {
            if (busy || i < 0 || i >= cards.Count || cards[i].uses <= 0) return;
            if (activeCard != i) SelectCard(i);   // (no flipping: cards are used as printed)
        }

        public void FlipAim()
        {
            if (busy || ActiveCard == null || pickA.HasValue) return;
            SfxPlayer.Play(Sfx.UIButton);
            aimFlip = !aimFlip;
            UpdatePreview(); RefreshUI();
        }

        /// <summary>✓ or a second tap on the plate.</summary>
        public void ConfirmAim()
        {
            var c = ActiveCard;
            if (busy || c == null || !aimAt.HasValue) return;
            var p = aimAt.Value;
            if (ToolInfo.TwoStep(c.tool) && !pickA.HasValue)
            {
                var cells = Board.Place(p, c.shape, aimRot, aimFlip);
                bool ok = c.tool == ToolType.Swap ? SwapPickOk(cells) : Board.CanPickArea(c.tool, cells);
                if (!ok) { Reject(c, p); return; }
                pickA = p; pickRot = aimRot; pickFlip = aimFlip; aimTurn = 0;
                SfxPlayer.Play(Sfx.TileSelect);
                if (c.tool == ToolType.Copy)
                {
                    // like the original: the copy plate slams onto the tiles, then the copy materialises above them
                    // and follows the finger
                    view.KeepPreviewForSlam();
                    view.ClearCardPreview();
                    StartCoroutine(CopyPicked(cells, p));
                    return;
                }
                view.LiftArea(cells, false);
                aimAt = p;
                UpdatePreview(); RefreshUI();
                return;
            }
            if (pickA.HasValue) UseCard(c, pickA.Value, p, pickRot, pickFlip, aimTurn);
            else UseCard(c, p, p, aimRot, aimFlip, c.tool == ToolType.Slide ? aimRot : 0);
        }

        bool SwapPickOk(List<Vector2Int> cells)
        {
            foreach (var q in cells) if (!Board.InBounds(q) || Board[q].locked) return false;
            return true;
        }

        void Reject(Card c, Vector2Int p)
        {
            string msg = "Can't use it here";
            if (c.tool == ToolType.Insert || (pickA.HasValue && c.tool != ToolType.Swap)) msg = "It only fits on empty cells or plain ground";
            else if (c.tool == ToolType.Swap && pickA.HasValue) msg = "The two areas can't overlap";
            else if (c.tool == ToolType.Slide) msg = "Something locked is in the way";
            else if (c.tool == ToolType.Rotate) msg = "Nothing to turn there";
            else if (c.tool == ToolType.Raise) msg = "Can't go any higher";
            else if (c.tool == ToolType.Lower) msg = "Can't go any lower";
            else if (Board.InBounds(p) && Board[p].locked) msg = "That tile is locked";
            SfxPlayer.Play(Sfx.Invalid);
            ui.Toast(msg);
        }

        /// <summary>Uses the card for real (undo snapshot, animation, win check).</summary>
        void UseCard(Card c, Vector2Int a, Vector2Int b, int rot, bool flip, int turn)
        {
            if (busy || c.uses <= 0) return;
            var before = Board.Clone();
            var usesBefore = Uses();
            var res = new Board.CardResult();
            if (!Board.UseCard(c, a, b, rot, flip, turn, res)) { Reject(c, ToolInfo.TwoStep(c.tool) ? b : a); return; }
            undo.Push(new Snapshot { board = before, uses = usesBefore });
            redo.Clear();
            c.uses--;
            toolsUsedCount++;
            GameAnalytics.ToolUsed(LevelIndex, c.tool);
            SfxPlayer.Play(ToolSound(c.tool));
            // the bomb plate slams down; a road piece / copy drops on from exactly where it was floating (no jump)
            if (c.tool == ToolType.Destroy || c.tool == ToolType.Insert || c.tool == ToolType.Copy) view.KeepPreviewForSlam();
            view.ClearCardPreview();
            view.DropArea(true);
            aimAt = null; pickA = null;
            ui.RefreshCards(cards, activeCard);
            ui.SetStep(null, 0, 0, "", false);
            StartCoroutine(AfterAction(view.AnimateCard(c.tool, res, c.tool == ToolType.Slide ? (Dir)(((turn % 4) + 4) % 4) : Dir.N)));
        }

        static Sfx ToolSound(ToolType t)
        {
            switch (t)
            {
                case ToolType.Push: return Sfx.Push;
                case ToolType.Slide: return Sfx.Push;
                case ToolType.Rotate: return Sfx.Rotate;
                case ToolType.Swap: return Sfx.Swap;
                case ToolType.Copy: return Sfx.Copy;
                case ToolType.Insert: return Sfx.Copy;
                case ToolType.Destroy: return Sfx.Destroy;
                case ToolType.Raise: return Sfx.Raise;
                default: return Sfx.Lower;
            }
        }

        IEnumerator AfterAction(IEnumerator anim)
        {
            busy = true;
            yield return anim;
            SfxPlayer.Play(Sfx.ToolLand);
            SfxPlayer.Play(Sfx.ToolDone);
            view.SetBoard(Board);
            UpdateCar();
            RefreshRoute();
            busy = false;
            // the card stays picked only while it has uses left (then its next piece appears at once, as if it had
            // been tapped again); a used-up card leaves nothing picked: no jumping to another card on its own
            bool again = ActiveCard != null && ActiveCard.uses > 0;
            if (!again) { activeCard = -1; cardPicked = false; }
            aimRot = 0; aimFlip = false; aimTurn = 0;
            RefreshUI();
            var path = Board.FindPath();
            if (path == null && again) SetAim(DefaultAimCell());
            if (path != null) StartCoroutine(WinSequence(path));
            else if (FirstAvailableCard() < 0) { SfxPlayer.Play(Sfx.OutOfTools); ui.Toast("Out of cards! Undo or Restart", 2.4f); }
        }

        public void Undo()
        {
            if (busy || undo.Count == 0) { if (undo.Count == 0) { SfxPlayer.Play(Sfx.Invalid); ui.Toast("Nothing to undo"); } return; }
            redo.Push(new Snapshot { board = Board.Clone(), uses = Uses() });
            var s = undo.Pop();
            undoCount++;
            SfxPlayer.Play(Sfx.Undo);
            RestoreSnapshot(s);
        }

        public void Redo()
        {
            if (busy || redo.Count == 0) { if (redo.Count == 0) { SfxPlayer.Play(Sfx.Invalid); ui.Toast("Nothing to redo"); } return; }
            undo.Push(new Snapshot { board = Board.Clone(), uses = Uses() });
            SfxPlayer.Play(Sfx.Undo, 1.15f);
            RestoreSnapshot(redo.Pop());
        }

        void RestoreSnapshot(Snapshot s)
        {
            Board = s.board;
            SetUses(s.uses);
            view.Build(Board);
            SpawnCar();
            RefreshRoute();
            if (ActiveCard == null || ActiveCard.uses <= 0) { activeCard = -1; cardPicked = false; }
            ClearAim();
            RefreshUI();
        }

        // ------------------------------------------------------------ hint + preview
        void RefreshUI()
        {
            ui.RefreshCards(cards, activeCard, aimRot, aimFlip);
            var c = ActiveCard;
            if (c == null)
            {
                ui.SetStep(null, 0, 0, FirstAvailableCard() >= 0 ? "Pick a card" : "Out of cards – Undo or Restart", false);
                return;
            }
            view.SetAccent(ToolInfo.Color(c.tool));
            bool two = ToolInfo.TwoStep(c.tool);
            string text;
            if (pickA.HasValue)
                text = c.tool == ToolType.Swap ? (aimAt.HasValue ? "Tap again or ✓ to swap" : "Now tap the other area")
                     : (aimAt.HasValue ? "Tap again or ✓ to put it here" : "Tap where it goes");
            else if (aimAt.HasValue)
                text = two ? "Tap again or ✓ to pick these tiles"
                     : c.tool == ToolType.Insert ? "Tap again or ✓ to lay the road"
                     : c.tool == ToolType.Destroy ? "Tap again or ✓ to blow it up"
                     : c.tool == ToolType.Slide ? "Turn the arrow, tap again or ✓ to push"
                     : "Tap again or ✓ to use it";
            else
                text = c.tool == ToolType.Insert ? "Drag the card onto the island, or tap where it goes"
                     : c.tool == ToolType.Slide ? "Drag the card onto the tile to push"
                     : two ? (c.tool == ToolType.Swap ? "Drag the card onto the first area" : c.tool == ToolType.Copy ? "Drag the card onto the tiles to copy" : "Drag the card onto the tiles to pick up")
                     : "Drag the card onto the island, or tap where it goes";
            bool canTurn = (pickA.HasValue ? c.tool == ToolType.Copy || c.tool == ToolType.Push : c.CanTurn);
            bool canFlip = !pickA.HasValue && c.CanFlip && (c.tool == ToolType.Insert || c.tool == ToolType.Copy || c.tool == ToolType.Push || !Shapes.FlipSymmetric(c.shape));
            ui.SetStep(c.tool, pickA.HasValue ? 2 : 1, two ? 2 : 1, text, aimAt.HasValue || pickA.HasValue, aimAt.HasValue, canTurn, canFlip);
        }

        /// <summary>Redraws the plate under the finger: the cells the card would touch, green / red, with the piece drawn on.</summary>
        void UpdatePreview()
        {
            var c = ActiveCard;
            if (c == null || !aimAt.HasValue) { view.ClearCardPreview(); return; }
            var p = aimAt.Value;
            var col = ToolInfo.Color(c.tool);
            var ghost = new List<KeyValuePair<Vector2Int, Cell>>();
            List<Vector2Int> cells;
            bool ok;
            int arrow = -1;
            if (pickA.HasValue)
            {
                var from = Board.Place(pickA.Value, c.shape, pickRot, pickFlip);
                if (c.tool == ToolType.Swap)
                {
                    cells = Board.Place(p, c.shape, pickRot, pickFlip);
                    ok = Board.CanUseCard(c, pickA.Value, p, pickRot, pickFlip, 0);
                }
                else
                {
                    cells = new List<Vector2Int>();
                    foreach (var q in from)
                    {
                        var t = p + Shapes.Turn(q - pickA.Value, aimTurn, false);
                        cells.Add(t);
                        if (Board.InBounds(q) && !Board[q].IsEmpty) ghost.Add(new KeyValuePair<Vector2Int, Cell>(t, Shapes.Turn(Board[q], aimTurn, false)));
                    }
                    ok = Board.CanUseCard(c, pickA.Value, p, pickRot, pickFlip, aimTurn);
                }
            }
            else
            {
                cells = Board.Place(p, c.shape, aimRot, aimFlip);
                if (c.tool == ToolType.Insert)
                    for (int i = 0; i < cells.Count; i++) ghost.Add(new KeyValuePair<Vector2Int, Cell>(cells[i], Shapes.Turn(c.piece[i], aimRot, aimFlip)));
                if (ToolInfo.TwoStep(c.tool))
                    ok = c.tool == ToolType.Swap ? SwapPickOk(cells) : Board.CanPickArea(c.tool, cells);
                else ok = Board.CanUseCard(c, p, p, aimRot, aimFlip, c.tool == ToolType.Slide ? aimRot : 0);
                if (c.tool == ToolType.Slide) arrow = aimRot;
            }
            // Insert / Copy make new, bare tiles: the floating piece shows them without trees too
            if (c.tool == ToolType.Insert || c.tool == ToolType.Copy)
                for (int i = 0; i < ghost.Count; i++)
                {
                    var g = ghost[i].Value; g.decorSeed |= Cell.BareBit;
                    ghost[i] = new KeyValuePair<Vector2Int, Cell>(ghost[i].Key, g);
                }
            // just picked: the piece hovers over its source, neutral (not red) until it is moved somewhere
            if (pickA.HasValue && aimAt == pickA) ok = true;
            // choosing what to copy: a see-through cyan plate with the copy icon (the original's look)
            view.ShowCardPreview(cells, ok, col, ghost, ToolSprite(c.tool), arrow);
        }

        // ------------------------------------------------------------ touch input
        /// <summary>Where a screen point hits the island's ground plane, as a cell (may be off the board).</summary>
        Vector2Int? GroundCellAny(Vector2 screen)
        {
            if (!cam || !view) return null;
            var t = view.transform;
            var plane = new Plane(t.up, t.TransformPoint(Vector3.up * BoardView.HeightUnit));
            var ray = cam.ScreenPointToRay(screen);
            if (!plane.Raycast(ray, out float d)) return null;
            var local = t.InverseTransformPoint(ray.GetPoint(d));
            return new Vector2Int(Mathf.RoundToInt(local.x), Mathf.RoundToInt(local.z));
        }

        Vector2Int? BoardCellAt(Vector2 screen)
        {
            var c = GroundCellAny(screen);
            if (!c.HasValue) return null;
            var p = c.Value;
            // a little slack past the edge snaps onto the edge row (easy to aim at border cells with a thumb)
            if (p.x < -1 || p.y < -1 || p.x > Board.W || p.y > Board.H) return null;
            return new Vector2Int(Mathf.Clamp(p.x, 0, Board.W - 1), Mathf.Clamp(p.y, 0, Board.H - 1));
        }

        /// <summary>How far above the finger the plate sits while dragging (so the finger doesn't hide it).</summary>
        static float DragLift => Screen.height * 0.08f;   // the aimed cell sits well above the finger, so the hand never hides it

        Vector2Int? downAim;

        void HandlePointer()
        {
            if (Input.GetMouseButtonDown(0))
            {
                if (PointerOverUI()) return;
                tracking = true; aimMoved = false;
                downPos = Input.mousePosition;
                downCell = BoardCellAt(downPos + Vector2.up * DragLift);
                downAim = aimAt;
                // touching the island with a card: the piece goes to the cell just above the finger (the same offset
                // as while dragging, so it doesn't jump when the finger starts to move)
                if (ActiveCard != null && downCell.HasValue)
                {
                    if (aimAt != downCell) aimMoved = aimAt.HasValue;
                    SetAim(downCell);
                }
            }
            if (!tracking) return;

            Vector2 pos = Input.mousePosition;
            Vector2 delta = pos - downPos;
            float dragMin = Mathf.Max(16f, Screen.height * 0.012f);
            float swipeMin = Mathf.Max(40f, Screen.height * 0.05f);

            if (Input.GetMouseButton(0))
            {
                if (ActiveCard != null && (downCell.HasValue || aimAt.HasValue))
                {
                    if (delta.magnitude > dragMin)
                    {
                        var q = BoardCellAt(pos + Vector2.up * DragLift);
                        if (q.HasValue && q != aimAt) { aimMoved = true; SetAim(q); }
                    }
                    return;
                }
                if (delta.magnitude > swipeMin)
                {
                    // a drag off the tiles (or without a card) turns the map
                    tracking = false;
                    spinning = true;
                    lastSpinX = pos.x;
                    return;
                }
                return;
            }
            if (Input.GetMouseButtonUp(0))
            {
                tracking = false;
                if (ActiveCard == null)
                {
                    if (delta.magnitude < swipeMin) { SfxPlayer.Play(Sfx.Invalid); ui.Toast(FirstAvailableCard() >= 0 ? "Pick a card first" : "Out of cards! Undo or Restart"); }
                    return;
                }
                if (!downCell.HasValue && !aimMoved)
                {
                    // tapped beside the island: put the plate away
                    if (delta.magnitude < swipeMin && aimAt.HasValue) { aimAt = null; UpdatePreview(); RefreshUI(); }
                    return;
                }
                // a tap on the plate that was already there uses the card
                if (!aimMoved && downAim.HasValue && downAim == aimAt && delta.magnitude < dragMin) ConfirmAim();
                // dragged across the island and let go on a good spot: used there (the original's click)
                else if (aimMoved && aimAt.HasValue && !(pickA.HasValue && aimAt == pickA) && PreviewValid()) ConfirmAim();
            }
        }

        // ------------------------------------------------------------ dragging a card from the bar onto the island
        bool cardDragging;

        public bool BeginCardDrag(int i)
        {
            if (busy || loading || won || timeUp || Board == null || ui.AnyOverlayOpen) return false;
            if (i < 0 || i >= cards.Count || cards[i].uses <= 0) { SfxPlayer.Play(Sfx.Invalid); return false; }
            if (activeCard != i || pickA.HasValue) { activeCard = i; ClearAim(); SfxPlayer.Play(Sfx.ToolSelect); }
            cardPicked = true;
            cardDragging = true;
            RefreshUI();
            return true;
        }

        /// <summary>The plate follows the dragged card (a little above the finger). True while it is over the island.</summary>
        public bool CardDragMove(Vector2 screen)
        {
            if (!cardDragging) return false;
            var q = ui.IsOverToolbar(screen) ? null : BoardCellAt(screen + Vector2.up * DragLift);
            if (q != aimAt) { aimAt = q; UpdatePreview(); RefreshUI(); }
            return q.HasValue;
        }

        /// <summary>Let go over the island: the card is used there (Copy / Hand / Swap: the area is picked). Where it
        /// can't be used the red plate stays, to be moved or turned.</summary>
        public void EndCardDrag(Vector2 screen)
        {
            if (!cardDragging) return;
            CardDragMove(screen);
            cardDragging = false;
            var c = ActiveCard;
            if (c == null || !aimAt.HasValue) { RefreshUI(); return; }
            if (PreviewValid()) ConfirmAim();
            else { SfxPlayer.Play(Sfx.Invalid); RefreshUI(); }
        }

        public Texture CardThumb(Card c) => view ? view.PieceThumb(c) : null;

        IEnumerator CopyPicked(List<Vector2Int> cells, Vector2Int p)
        {
            busy = true;
            yield return view.SlamKept(cells);
            busy = false;
            if (!pickA.HasValue || ActiveCard == null) yield break;
            view.LiftArea(cells, true);
            aimAt = p;
            UpdatePreview(); RefreshUI();
        }

        /// <summary>Where a picked card's piece first appears: the nearest cell to the island's middle where it can
        /// be used (so it shows up floating over the map at once), else the middle.</summary>
        Vector2Int DefaultAimCell()
        {
            var mid = new Vector2((Board.W - 1) * 0.5f, (Board.H - 1) * 0.5f);
            Vector2Int best = new Vector2Int(Board.W / 2, Board.H / 2);
            float bestD = float.MaxValue;
            var keep = aimAt;
            for (int x = 0; x < Board.W; x++)
                for (int y = 0; y < Board.H; y++)
                {
                    var q = new Vector2Int(x, y);
                    float d = Vector2.Distance(q, mid);
                    if (d >= bestD) continue;
                    aimAt = q;
                    if (PreviewValid()) { best = q; bestD = d; }
                }
            aimAt = keep;
            return best;
        }

        bool PreviewValid()
        {
            var c = ActiveCard;
            if (c == null || !aimAt.HasValue) return false;
            var p = aimAt.Value;
            if (pickA.HasValue) return Board.CanUseCard(c, pickA.Value, p, pickRot, pickFlip, c.tool == ToolType.Swap ? 0 : aimTurn);
            var cells = Board.Place(p, c.shape, aimRot, aimFlip);
            if (ToolInfo.TwoStep(c.tool)) return c.tool == ToolType.Swap ? SwapPickOk(cells) : Board.CanPickArea(c.tool, cells);
            return Board.CanUseCard(c, p, p, aimRot, aimFlip, c.tool == ToolType.Slide ? aimRot : 0);
        }

        void SetAim(Vector2Int? q)
        {
            if (q == aimAt) return;
            aimAt = q;
            // (silent: no tick each time the piece / plate moves to another cell)
            UpdatePreview();
            RefreshUI();
        }
    }
}
