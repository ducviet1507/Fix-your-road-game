using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RoadPuzzle
{
    /// <summary>Main controller: levels, tools, input, undo, win sequence, camera.</summary>
    public class RoadGameManager : MonoBehaviour
    {
        public TileSet tileSet;
        public SoundSet soundSet;
        public UiSkin uiSkin;
        [Tooltip("-1 = continue from saved progress")]
        public int startLevel = -1;
        [Header("Camera")]
        public Vector3 cameraEuler = new Vector3(33f, 45f, 0f);
        [Range(0f, 0.4f)] public float topUiFraction = 0.09f;
        [Tooltip("Extra zoom on top of 'fit between the UI bars' (clamped so the map never gets wider than the screen).")]
        public float mapZoom = 1.36f;
        [Range(0f, 0.4f)] public float bottomUiFraction = 0.22f;

        const string KeyUnlocked = "RP_Unlocked";
        const string KeyCurrent = "RP_Current";

        public Board Board { get; private set; }
        public int LevelIndex { get; private set; }
        public int UnlockedCount => Mathf.Clamp(PlayerPrefs.GetInt(KeyUnlocked, 1), 1, LevelLibrary.Levels.Length);

        BoardView view;
        GameUI ui;
        Camera cam;
        GameObject car;

        readonly Dictionary<ToolType, int> toolsLeft = new Dictionary<ToolType, int>();
        readonly List<ToolType> toolOrder = new List<ToolType>();
        ToolType? activeTool;
        Vector2Int? firstPick;
        Vector2Int? pushCell;
        bool busy, won, timeUp;
        float timeLeft;
        bool loading;

        struct Snapshot { public Board board; public Dictionary<ToolType, int> tools; }
        readonly Stack<Snapshot> undo = new Stack<Snapshot>();

        // input
        bool tracking;
        Vector2 downPos;
        Vector2Int? downCell;
        int lastW, lastH;

        // ------------------------------------------------------------ lifecycle
        void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.autorotateToPortrait = true;
            Screen.autorotateToPortraitUpsideDown = false;
            Screen.autorotateToLandscapeLeft = false;
            Screen.autorotateToLandscapeRight = false;
            Screen.orientation = ScreenOrientation.Portrait;

            SfxPlayer.Create(gameObject, soundSet);
            cam = Camera.main;
            if (cam)
            {
                cam.orthographic = true;
                cam.clearFlags = CameraClearFlags.SolidColor;
                if (tileSet) cam.backgroundColor = tileSet.background;
            }

            view = CreateBoardView();
            CreateBackdrop();
            ui = gameObject.AddComponent<GameUI>();
            ui.Build(this, uiSkin);
        }

        BoardView CreateBoardView()
        {
            var v = new GameObject("Board").AddComponent<BoardView>();
            v.Init(tileSet);
            v.icons = uiSkin;
            return v;
        }

        void Start()
        {
            loading = true;
            ui.ShowLoading();
            var levels = LevelLibrary.Levels;          // builds the level table
            int lvl = startLevel >= 0 ? startLevel : PlayerPrefs.GetInt(KeyCurrent, 0);
            LoadLevel(Mathf.Clamp(lvl, 0, Mathf.Min(UnlockedCount, levels.Length) - 1));
            StartCoroutine(LoadingSplash());
        }

        IEnumerator LoadingSplash()
        {
            float t0 = Time.unscaledTime;
            const float minTime = 1.8f;               // short branded splash, bar fills smoothly
            while (Time.unscaledTime - t0 < minTime)
            {
                float k = (Time.unscaledTime - t0) / minTime;
                ui.SetLoadingProgress(1f - (1f - k) * (1f - k));
                yield return null;
            }
            ui.SetLoadingProgress(1f);
            yield return new WaitForSecondsRealtime(0.15f);
            loading = false;
            // the first island slides in while the splash fades
            transitioning = busy = true;
            view.PrepareIntro(StyleFor(LevelIndex));
            StartCoroutine(ui.HideLoading());
            yield return new WaitForSeconds(0.2f);
            yield return view.AnimateIn();
            transitioning = busy = false;
            SfxPlayer.Play(Sfx.LevelStart);
            ShowIntroIfNeeded();
        }

        // ------------------------------------------------------------ levels
        bool transitioning;
        BoardView leavingView;   // previous island while it animates away

        /// <summary>Instant (re)load: restart, retry, reset progress.</summary>
        public void LoadLevel(int index)
        {
            StopAllCoroutines();
            if (leavingView) { Destroy(leavingView.gameObject); leavingView = null; }
            transitioning = false;
            SetupLevel(index);
            if (!loading) { SfxPlayer.Play(Sfx.LevelStart); ShowIntroIfNeeded(); }
        }

        /// <summary>Each level arrives in one of the original's transition styles, cycling so consecutive levels differ.</summary>
        static TransitionStyle StyleFor(int levelIndex) => (TransitionStyle)(levelIndex % System.Enum.GetValues(typeof(TransitionStyle)).Length);

        /// <summary>Animated level change (next level, level select): old island leaves, theme fades, new island arrives.</summary>
        public void GoToLevel(int index)
        {
            if (transitioning) return;
            StopAllCoroutines();
            StartCoroutine(TransitionTo(index));
        }

        IEnumerator TransitionTo(int index)
        {
            transitioning = busy = true;
            SfxPlayer.EngineStop();
            SfxPlayer.LaunchStop();
            ClearPicks();
            ui.HideOverlays();
            ui.SetToolbarVisible(false);
            ui.SetStep(null, 0, 0, "", false);
            SfxPlayer.Play(Sfx.Push);
            var style = StyleFor(index);

            // Both islands live side by side for the whole change so the old one can still be leaving while the
            // new one arrives (one continuous morph instead of out → pause → in). All the heavy building happens
            // in this first frame; after that every frame only moves pieces.
            var oldView = leavingView = view;
            oldView.BeginOut(style);                       // cut with the old theme's colours still active
            car = null;                                    // the old car rides out with its island
            var look0 = CaptureLook();
            var cam0 = CaptureCamera();

            view = CreateBoardView();
            SetupLevel(index);                             // new island, theme, camera fit
            transitioning = busy = true;
            view.PrepareIntro(style);
            var look1 = CaptureLook();
            var cam1 = CaptureCamera();

            // put the old island on the new one's grid (whole cells, centres together) and move the old camera pose
            // with it: nothing visibly shifts, the camera barely travels, and tile-for-tile styles line up
            var shift = view.WorldCenter - oldView.WorldCenter;
            shift = new Vector3(Mathf.Round(shift.x), 0f, Mathf.Round(shift.z));
            oldView.transform.position += shift;
            cam0.pos += shift;
            ApplyLook(look0);
            ApplyCamera(cam0);

            bool ripple = style == TransitionStyle.Ripple;
            if (ripple)
            {
                // one wave for both islands: each old tile flips away at the crest exactly where its new tile flips in
                Vector2 r0 = oldView.RippleRange(), r1 = view.RippleRange();
                float lo = Mathf.Min(r0.x, r1.x), hi = Mathf.Max(r0.y, r1.y);
                float speed = (hi - lo + 6f) / 1.7f;
                oldView.SetRipple(lo - 0.5f, speed);
                view.SetRipple(lo - 0.5f, speed);
            }

            // the new island follows right behind the leaving sweep instead of piling on top of it
            float overlap = ripple ? 0f : style == TransitionStyle.Rows ? 0.3f : 0.35f;
            float blend = ripple ? 1.6f : 1.2f;
            StartCoroutine(Blend(blend, k => { ApplyLook(LerpLook(look0, look1, k)); ApplyCamera(LerpCamera(cam0, cam1, k)); }));
            var leaving = StartCoroutine(oldView.RunOut());
            if (overlap > 0f) yield return new WaitForSeconds(overlap);
            SfxPlayer.Play(Sfx.Swap);
            yield return view.AnimateIn();
            yield return leaving;
            Destroy(oldView.gameObject);
            leavingView = null;
            ApplyLook(look1);
            ApplyCamera(cam1);

            SfxPlayer.Play(Sfx.ToolLand);
            transitioning = busy = false;
            SfxPlayer.Play(Sfx.LevelStart);
            ShowIntroIfNeeded();
        }

        // ------------------------------------------------------------ transition blending (theme look + camera)
        struct Look { public Color bgBottom, bgTop, sun, sky, equator, ground; public float sunIntensity; }
        struct CamPose { public Vector3 pos; public Quaternion rot; public float size; }

        Light Sun => RenderSettings.sun ? RenderSettings.sun : FindAnyObjectByType<Light>();

        Look CaptureLook()
        {
            var s = Sun;
            return new Look
            {
                bgBottom = bgBottom, bgTop = bgTop,
                sun = s ? s.color : Color.white, sunIntensity = s ? s.intensity : 1f,
                sky = RenderSettings.ambientSkyColor, equator = RenderSettings.ambientEquatorColor, ground = RenderSettings.ambientGroundColor,
            };
        }

        void ApplyLook(Look l)
        {
            SetBackdrop(l.bgBottom, l.bgTop);
            var s = Sun;
            if (s) { s.color = l.sun; s.intensity = l.sunIntensity; }
            RenderSettings.ambientSkyColor = l.sky; RenderSettings.ambientEquatorColor = l.equator; RenderSettings.ambientGroundColor = l.ground;
        }

        static Look LerpLook(Look a, Look b, float k) => new Look
        {
            bgBottom = Color.Lerp(a.bgBottom, b.bgBottom, k), bgTop = Color.Lerp(a.bgTop, b.bgTop, k),
            sun = Color.Lerp(a.sun, b.sun, k), sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, k),
            sky = Color.Lerp(a.sky, b.sky, k), equator = Color.Lerp(a.equator, b.equator, k), ground = Color.Lerp(a.ground, b.ground, k),
        };

        CamPose CaptureCamera() => cam ? new CamPose { pos = cam.transform.position, rot = cam.transform.rotation, size = cam.orthographicSize } : default;

        void ApplyCamera(CamPose p)
        {
            if (!cam) return;
            cam.transform.SetPositionAndRotation(p.pos, p.rot);
            cam.orthographicSize = p.size;
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            if (backdrop) backdrop.localScale = new Vector3(p.size * 2f * aspect * BackdropOverscan, p.size * 2f * BackdropOverscan, 1f);
        }

        static CamPose LerpCamera(CamPose a, CamPose b, float k) => new CamPose
        {
            pos = Vector3.Lerp(a.pos, b.pos, k), rot = Quaternion.Slerp(a.rot, b.rot, k), size = Mathf.Lerp(a.size, b.size, k),
        };

        /// <summary>Calls step(k) every frame with k eased 0 → 1 over the duration.</summary>
        static IEnumerator Blend(float duration, System.Action<float> step)
        {
            for (float t = 0f; t < duration;)
            {
                t += Mathf.Min(Time.deltaTime, 1f / 30f);
                step(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / duration)));
                yield return null;
            }
        }

        void SetupLevel(int index)
        {
            SfxPlayer.EngineStop();
            SfxPlayer.LaunchStop();
            index = Mathf.Clamp(index, 0, LevelLibrary.Levels.Length - 1);
            LevelIndex = index;
            PlayerPrefs.SetInt(KeyCurrent, index);
            var def = LevelLibrary.Levels[index];

            Board = Board.Parse(def.rows);
            toolsLeft.Clear(); toolOrder.Clear();
            foreach (var tc in def.tools)
            {
                if (!toolsLeft.ContainsKey(tc.tool)) { toolsLeft[tc.tool] = 0; toolOrder.Add(tc.tool); }
                toolsLeft[tc.tool] += tc.count;
            }
            undo.Clear();
            busy = won = timeUp = false;
            timeLeft = def.TimeLimit;

            ApplyTheme(FindTheme(def.theme));
            view.SetLevelSeed(index + 1);
            view.Build(Board);
            SpawnCar();
            ResetView();
            FitCamera();
            ui.HideOverlays();
            ui.SetToolbarVisible(true);
            ui.SetLevel(index, LevelLibrary.Levels.Length, def.title);
            ui.SetDifficulty(def.difficulty);
            ui.SetTimer(timeLeft);
            ui.BuildTools(toolOrder);
            activeTool = toolOrder.Count > 0 ? toolOrder[0] : (ToolType?)null;
            ClearPicks();
            RefreshUI();
        }

        void ShowIntroIfNeeded()
        {
            // first time a level introduces tools: show the popup
            var def = LevelLibrary.Levels[LevelIndex];
            string seenKey = "RP_SeenIntro_" + LevelIndex;
            if (def.newTools != null && def.newTools.Length > 0 && PlayerPrefs.GetInt(seenKey, 0) == 0)
            {
                PlayerPrefs.SetInt(seenKey, 1);
                SfxPlayer.Play(Sfx.PopupOpen);
                ui.ShowNewTools(def.newTools, null);
            }
        }

        void TickTimer()
        {
            if (Board == null || won || timeUp || loading || transitioning || ui.AnyOverlayOpen) return;
            timeLeft -= Time.deltaTime;
            ui.SetTimer(timeLeft);
            if (timeLeft <= 0f) TimeUp();
        }

        void TimeUp()
        {
            timeUp = true; busy = true; timeLeft = 0f;
            ui.SetTimer(0f);
            ClearPicks();
            SfxPlayer.Play(Sfx.OutOfTools);
            Haptics.Warning();
            ui.ShowTimeUp(() => LoadLevel(LevelIndex));
        }

        public void Restart() { if (!busy || won || timeUp) { SfxPlayer.Play(Sfx.Restart); LoadLevel(LevelIndex); } }

        public void Undo()
        {
            if (busy || undo.Count == 0) { if (undo.Count == 0) { SfxPlayer.Play(Sfx.Invalid); ui.Toast("Nothing to undo"); } return; }
            var s = undo.Pop();
            SfxPlayer.Play(Sfx.Undo);
            Board = s.board;
            toolsLeft.Clear();
            foreach (var kv in s.tools) toolsLeft[kv.Key] = kv.Value;
            view.Build(Board);
            SpawnCar();
            if (!activeTool.HasValue || toolsLeft[activeTool.Value] <= 0) activeTool = FirstAvailableTool();
            ClearPicks();
            RefreshUI();
        }

        ToolType? FirstAvailableTool()
        {
            foreach (var t in toolOrder) if (toolsLeft[t] > 0) return t;
            return null;
        }

        // ------------------------------------------------------------ tools / picks
        public void SelectTool(ToolType t)
        {
            if (busy) return;
            if (toolsLeft[t] <= 0) { SfxPlayer.Play(Sfx.Invalid); ui.Toast("No " + ToolInfo.Name(t) + " left"); return; }
            activeTool = t;
            SfxPlayer.Play(Sfx.ToolSelect);
            ClearPicks();
            RefreshUI();
        }

        /// <summary>Puts a lifted tile back without using the tool (the ✕ next to the step hint).</summary>
        public void CancelPick()
        {
            if (busy || !firstPick.HasValue) return;
            SfxPlayer.Play(Sfx.UIButton);
            ClearPicks();
            RefreshUI();
        }

        void ClearPicks(bool dropLifted = true)
        {
            if (dropLifted && firstPick.HasValue && view.IsLifted(firstPick.Value)) StartCoroutine(view.Drop(firstPick.Value));
            firstPick = null; pushCell = null;
            view.ClearMarkers();
            view.ShowHover(null, null, true);
            view.SetHighlight(0, null);
            view.SetHighlight(1, null);
            ui.HidePushArrows();
        }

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
                default: return uiSkin.iconLower;
            }
        }

        static int StepCount(ToolType t) => t == ToolType.Push || t == ToolType.Swap || t == ToolType.Copy ? 2 : 1;

        void RefreshUI()
        {
            ui.RefreshTools(toolsLeft, activeTool);
            if (!activeTool.HasValue)
            {
                ui.SetStep(null, 0, 0, FirstAvailableTool().HasValue ? "Pick a tool" : "Out of tools – Undo or Restart", false);
                return;
            }
            var t = activeTool.Value;
            view.SetAccent(ToolInfo.Color(t));
            string step;
            if (firstPick.HasValue)
                step = t == ToolType.Swap ? "Tap a marked tile to swap with"
                     : t == ToolType.Copy ? "Tap a marked tile to paste the copy"
                     : "Tap an arrow (or swipe) to push";
            else
                step = t == ToolType.Rotate ? "Tap a road tile to turn it"
                     : t == ToolType.Destroy ? "Tap a tile to blow it up"
                     : t == ToolType.Raise ? "Tap a tile to raise it"
                     : t == ToolType.Lower ? "Tap a tile to lower it"
                     : t == ToolType.Copy ? "Tap the tile to copy"
                     : "Tap a tile to lift it up";
            ui.SetStep(t, firstPick.HasValue ? 2 : 1, StepCount(t), step, firstPick.HasValue);
        }

        /// <summary>Touch-down feedback on the cell under the finger, before the tap is committed.</summary>
        void PreviewCell(Vector2Int? cell)
        {
            if (!cell.HasValue || !activeTool.HasValue) { view.ShowHover(null, null, true); return; }
            var t = activeTool.Value; var p = cell.Value;
            if (firstPick.HasValue)
            {
                // step 2: valid targets already carry a marker; only flag a miss
                bool ok = p == firstPick.Value || view.HasMarker(p);
                view.ShowHover(ok ? (Vector2Int?)null : p, null, false);
                return;
            }
            view.ShowHover(p, ToolSprite(t), Board.CanPick(t, p, false));
        }

        void OnTapCell(Vector2Int? cell)
        {
            if (!activeTool.HasValue) { SfxPlayer.Play(Sfx.Invalid); ui.Toast(FirstAvailableTool().HasValue ? "Pick a tool first" : "Out of tools! Undo or Restart"); return; }
            var tool = activeTool.Value;
            if (!cell.HasValue) { if (firstPick.HasValue) { ClearPicks(); RefreshUI(); } return; }
            var p = cell.Value;

            // step 2: a tile is already lifted
            if (firstPick.HasValue)
            {
                var a = firstPick.Value;
                if (p == a) { SfxPlayer.Play(Sfx.UIButton); ClearPicks(); RefreshUI(); return; } // tap the lifted tile = put it back
                if (tool == ToolType.Push)
                {
                    var delta = p - a;
                    for (int i = 0; i < 4; i++) if (DirUtil.Delta[i] == delta) { DoPush(a, (Dir)i); return; }
                    if (Board.InBounds(p) && Board.CanPick(tool, p, false)) { ClearPicks(); PickFirst(tool, p); return; }
                    Reject(tool, p); return;
                }
                if (!Board.InBounds(p) || !Board.CanPick(tool, p, true)) { Reject(tool, p); return; }
                if (tool == ToolType.Swap) Apply(tool, () => Board.Swap(a, p), () => view.AnimateSwapLift(a, p));
                else Apply(tool, () => Board.Copy(a, p), () => view.AnimateCopyLift(a, p));
                return;
            }

            // step 1: pick a tile
            if (!Board.InBounds(p)) return;
            if (!Board.CanPick(tool, p, false)) { Reject(tool, p); return; }
            switch (tool)
            {
                case ToolType.Rotate: Apply(tool, () => Board.Rotate(p), () => view.AnimateRotateLift(p)); break;
                case ToolType.Destroy: Apply(tool, () => Board.Destroy(p), () => view.AnimateDestroyLift(p)); break;
                case ToolType.Raise: Apply(tool, () => Board.Raise(p), () => view.AnimateHeightLift(p)); break;
                case ToolType.Lower: Apply(tool, () => Board.Lower(p), () => view.AnimateHeightLift(p)); break;
                default: PickFirst(tool, p); break;
            }
        }

        /// <summary>Lifts the picked tile and marks every valid target with the tool icon.</summary>
        void PickFirst(ToolType tool, Vector2Int p)
        {
            firstPick = p;
            if (tool == ToolType.Push) pushCell = p;
            SfxPlayer.Play(Sfx.TileSelect);
            StartCoroutine(view.Lift(p));
            var specs = new List<BoardView.MarkerSpec>();
            if (tool == ToolType.Push)
            {
                for (int i = 0; i < 4; i++)
                    if (Board.Clone().Push(p, (Dir)i, null))
                        specs.Add(new BoardView.MarkerSpec(p + DirUtil.Delta[i], uiSkin ? uiSkin.iconArrow : null, i * 90f));
            }
            else
            {
                var icon = ToolSprite(tool);
                for (int x = 0; x < Board.W; x++)
                    for (int y = 0; y < Board.H; y++)
                    {
                        var q = new Vector2Int(x, y);
                        if (q != p && Board.CanPick(tool, q, true)) specs.Add(new BoardView.MarkerSpec(q, icon));
                    }
            }
            view.ShowMarkers(specs);
            RefreshUI();
        }

        void Reject(ToolType tool, Vector2Int p)
        {
            string msg = "Can't do that here";
            if (Board.InBounds(p))
            {
                var c = Board[p];
                if (c.locked) msg = "That tile is locked";
                else if (tool == ToolType.Rotate && !c.HasRoad) msg = "Nothing to rotate there";
                else if (tool == ToolType.Raise) msg = "Can't go any higher";
                else if (tool == ToolType.Lower) msg = c.IsWater ? "That's water" : "Can't go any lower";
                else if (c.IsWater) msg = "That's water";
            }
            SfxPlayer.Play(Sfx.Invalid);
            ui.Toast(msg);
        }

        public void OnPushArrow(Dir d)
        {
            if (busy || !pushCell.HasValue) return;
            DoPush(pushCell.Value, d);
        }

        void DoPush(Vector2Int p, Dir d)
        {
            var moves = new List<Board.Move>();
            Apply(ToolType.Push, () => Board.Push(p, d, moves), () => view.AnimatePushLift(p, moves), "Something locked is in the way");
        }

        bool Single(ToolType t, Vector2Int p)
        {
            switch (t)
            {
                case ToolType.Rotate: return Board.Rotate(p);
                case ToolType.Destroy: return Board.Destroy(p);
                case ToolType.Raise: return Board.Raise(p);
                case ToolType.Lower: return Board.Lower(p);
            }
            return false;
        }

        IEnumerator AnimateSingle(ToolType t, Vector2Int p)
        {
            if (t == ToolType.Destroy) { yield return view.AnimateDestroy(p); yield break; }
            view.RebuildCell(p, true);
            if (t == ToolType.Raise || t == ToolType.Lower)
                view.SpawnPoof(BoardView.CellPos(p) + Vector3.up * BoardView.TopY(Board[p]), new Color(0.85f, 0.75f, 0.6f), 0.8f);
            yield return new WaitForSeconds(0.2f);
        }

        IEnumerator AnimateCopy(Vector2Int src, Vector2Int dst)
        {
            view.SpawnPoof(BoardView.CellPos(src) + Vector3.up * 0.5f, new Color(0.3f, 1f, 0.9f), 0.7f);
            yield return new WaitForSeconds(0.1f);
            view.RebuildCell(dst, true);
            view.SpawnPoof(BoardView.CellPos(dst) + Vector3.up * 0.5f, new Color(0.3f, 1f, 0.9f), 0.9f);
            yield return new WaitForSeconds(0.2f);
        }

        void Apply(ToolType tool, System.Func<bool> action, System.Func<IEnumerator> anim, string failMsg = null)
        {
            if (busy || toolsLeft[tool] <= 0) return;
            var before = Board.Clone();
            var toolsBefore = new Dictionary<ToolType, int>(toolsLeft);
            if (!action()) { SfxPlayer.Play(Sfx.Invalid); ui.Toast(failMsg ?? "Can't do that here"); return; }
            undo.Push(new Snapshot { board = before, tools = toolsBefore });
            toolsLeft[tool]--;
            if (tool != ToolType.Destroy) SfxPlayer.Play(ToolSound(tool));   // destroy booms on impact (BoardView)
            if (toolsLeft[tool] <= 0) activeTool = FirstAvailableTool();
            ClearPicks(false);
            RefreshUI();
            StartCoroutine(AfterAction(anim()));
        }

        static Sfx ToolSound(ToolType t)
        {
            switch (t)
            {
                case ToolType.Push: return Sfx.Push;
                case ToolType.Rotate: return Sfx.Rotate;
                case ToolType.Swap: return Sfx.Swap;
                case ToolType.Copy: return Sfx.Copy;
                case ToolType.Destroy: return Sfx.Destroy;
                case ToolType.Raise: return Sfx.Raise;
                default: return Sfx.Lower;
            }
        }

        IEnumerator AfterAction(IEnumerator anim)
        {
            busy = true;
            yield return anim;
            // tool finished: soft landing thump + a little confirmation chime
            SfxPlayer.Play(Sfx.ToolLand);
            SfxPlayer.Play(Sfx.ToolDone);
            view.SetBoard(Board);
            UpdateCar();
            busy = false;
            var path = Board.FindPath();
            if (path != null) StartCoroutine(WinSequence(path));
            else if (!FirstAvailableTool().HasValue) { SfxPlayer.Play(Sfx.OutOfTools); ui.Toast("Out of tools! Undo or Restart", 2.4f); }
        }

        // ------------------------------------------------------------ car + win
        void SpawnCar()
        {
            if (car) Destroy(car);
            car = null;
            if (!tileSet || tileSet.cars == null || tileSet.cars.Length == 0) return;
            var prefab = tileSet.cars[LevelIndex % tileSet.cars.Length];
            car = Instantiate(prefab, view.transform);
            car.name = "Car";
            car.transform.localScale = Vector3.one * tileSet.carScale;
            UpdateCar();
        }

        void UpdateCar()
        {
            if (!car || !Board.FindStartGoal(out var s, out _)) return;
            var c = Board[s];
            Dir face = Dir.E;
            for (int i = 0; i < 4; i++) if ((c.Mask & (1 << i)) != 0) { face = (Dir)i; break; }
            car.transform.localPosition = BoardView.CellPos(s) + Vector3.up * (BoardView.TopY(c) + 0.02f) - DirUtil.World(face) * 0.1f;
            car.transform.localRotation = Quaternion.LookRotation(DirUtil.World(face)) * Quaternion.Euler(0, tileSet.carYawOffset, 0);
        }

        IEnumerator WinSequence(List<Vector2Int> path)
        {
            busy = true; won = true;
            ClearPicks();
            ui.SetToolbarVisible(false);
            ui.SetStep(null, 0, 0, "The road is fixed!", false);
            yield return new WaitForSeconds(0.3f);

            if (car)
            {
                var pts = view.RoutePoints(path);
                SfxPlayer.EngineStart(1600f, 0.5f);           // start up, settle near idle
                yield return new WaitForSeconds(0.25f);
                const float speed = 2.4f;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var a = pts[i]; var b = pts[i + 1];
                    float len = Vector3.Distance(a, b);
                    if (len < 0.001f) continue;
                    // engine: accelerate through the first segments, work harder uphill, lift off at the end
                    float climb = (b.y - a.y) / len;
                    float rpm = Mathf.Lerp(2100f, 2700f, Mathf.Clamp01(i / 4f)) + Mathf.Max(0f, climb) * 900f - Mathf.Max(0f, -climb) * 400f;
                    bool lastSeg = i >= pts.Count - 2;
                    SfxPlayer.EngineRpm(lastSeg ? 1800f : rpm, lastSeg ? 0.45f : 0.55f + Mathf.Max(0f, climb) * 0.1f);
                    var look = Quaternion.LookRotation((b - a).normalized) * Quaternion.Euler(0, tileSet.carYawOffset, 0);
                    float t = 0f;
                    while (t < 1f)
                    {
                        t += Time.deltaTime * speed / len;
                        car.transform.localPosition = Vector3.Lerp(a, b, Mathf.Clamp01(t));
                        car.transform.localRotation = Quaternion.Slerp(car.transform.localRotation, look, Time.deltaTime * 14f);
                        yield return null;
                    }
                }

                // celebratory launch ... and boom
                SfxPlayer.EngineRpm(4200f, 0.6f);            // light happy rev as it takes off
                var start = car.transform.localPosition;
                float k = 0f, nextTrail = 0f;
                while (k < 1f)
                {
                    k += Time.deltaTime / 0.9f;
                    car.transform.localPosition = start + Vector3.up * (k * k * 4f);
                    car.transform.Rotate(new Vector3(520f, 260f, 90f) * Time.deltaTime, Space.Self);
                    // sparkle trail behind the flying car, like the original
                    if (Time.time >= nextTrail)
                    {
                        nextTrail = Time.time + 0.035f;
                        var jitter = Random.insideUnitSphere * 0.12f;
                        view.SpawnPoof(car.transform.localPosition + jitter, Random.value < 0.7f ? Color.white : new Color(1f, 0.85f, 0.4f), 0.22f + Random.value * 0.12f);
                    }
                    yield return null;
                }
                Explode(car.transform.position);
                Destroy(car);
            }
            UnlockNext();
            yield return new WaitForSeconds(1.1f);
            bool last = LevelIndex >= LevelLibrary.Levels.Length - 1;
            SfxPlayer.Play(last ? Sfx.AllComplete : Sfx.Win);
            ui.ShowWin(last, () => GoToLevel(last ? 0 : LevelIndex + 1));
        }

        void Explode(Vector3 worldPos)
        {
            SfxPlayer.LaunchStop();
            SfxPlayer.EngineStop();
            SfxPlayer.Play(Sfx.CarExplode);
            var local = view.transform.InverseTransformPoint(worldPos);
            view.SpawnPoof(local, new Color(1f, 1f, 0.9f), 2.6f);                     // bright flash
            view.SpawnPoof(local, new Color(1f, 0.55f, 0.15f), 1.6f);
            view.SpawnPoof(local, new Color(1f, 0.9f, 0.3f), 1.0f);
            view.SpawnRing(local, new Color(1f, 0.85f, 0.5f, 0.9f), 5f, 0.5f);       // shockwave
            for (int i = 0; i < 8; i++)                                                // sparks
                view.SpawnPoof(local + Random.onUnitSphere * 0.8f, new Color(1f, 0.8f, 0.3f), 0.3f);
            if (tileSet.debris == null) return;
            for (int i = 0; i < 9 && tileSet.debris.Length > 0; i++)
            {
                var d = Instantiate(tileSet.debris[Random.Range(0, tileSet.debris.Length)], worldPos, Random.rotation);
                d.transform.localScale = Vector3.one * tileSet.carScale;
                var rb = d.AddComponent<Rigidbody>();
                rb.linearVelocity = new Vector3(Random.Range(-3f, 3f), Random.Range(1f, 5f), Random.Range(-3f, 3f));
                rb.angularVelocity = Random.insideUnitSphere * 12f;
                Destroy(d, 3f);
            }
        }

        void UnlockNext()
        {
            int next = LevelIndex + 2; // count of unlocked levels
            if (next > UnlockedCount) PlayerPrefs.SetInt(KeyUnlocked, Mathf.Min(next, LevelLibrary.Levels.Length));
            PlayerPrefs.Save();
        }

        // ------------------------------------------------------------ view rotation (yaw only; the camera keeps its pitch)
        float viewYaw, targetYaw, yawVel;
        bool spinning, twisting;
        float lastSpinX, lastTwist;

        /// <summary>Degrees of yaw for a drag across the full screen width.</summary>
        const float SpinPerScreen = 270f;

        /// <summary>Nearest diagonal view (45° + k·90°), the angle the levels are designed for.</summary>
        float SnapYaw(float yaw) => Mathf.Round((yaw - cameraEuler.y) / 90f) * 90f + cameraEuler.y;

        /// <summary>Turns the map a quarter turn: +1 clockwise, -1 counter-clockwise (as seen on screen).</summary>
        public void RotateView(int dir)
        {
            if (ui.AnyOverlayOpen || loading) return;
            SfxPlayer.Play(Sfx.UIButton);
            targetYaw = SnapYaw(targetYaw) - dir * 90f;
        }

        void ResetView()
        {
            viewYaw = targetYaw = cameraEuler.y;
            yawVel = 0f; spinning = twisting = false;
        }

        void EaseViewYaw()
        {
            if (spinning || Mathf.Approximately(viewYaw, targetYaw)) return;
            viewYaw = Mathf.SmoothDampAngle(viewYaw, targetYaw, ref yawVel, 0.12f);
            if (Mathf.Abs(Mathf.DeltaAngle(viewYaw, targetYaw)) < 0.05f) { viewYaw = targetYaw; yawVel = 0f; }
            FitCamera();
        }

        void EndSpin()
        {
            spinning = twisting = false;
            targetYaw = SnapYaw(viewYaw);
        }

        void Spin(float degrees)
        {
            viewYaw += degrees;
            targetYaw = viewYaw;
            FitCamera();
        }

        /// <summary>Two-finger twist rotates the map. Returns true while it owns the input.</summary>
        bool HandleTwist()
        {
            if (Input.touchCount >= 2)
            {
                var a = Input.GetTouch(0).position; var b = Input.GetTouch(1).position;
                float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
                if (!twisting)
                {
                    twisting = spinning = true; tracking = false;
                    view.ShowHover(null, null, true);
                }
                else Spin(Mathf.DeltaAngle(lastTwist, ang));   // fingers turn counter-clockwise → map follows
                lastTwist = ang;
                return true;
            }
            if (twisting) { EndSpin(); return true; }
            return false;
        }

        // ------------------------------------------------------------ input
        void Update()
        {
            if (Screen.width != lastW || Screen.height != lastH) { FitCamera(); }
            TickTimer();
            EaseViewYaw();
            if (Board == null || ui.AnyOverlayOpen || loading) { tracking = false; if (spinning) EndSpin(); return; }
            if (HandleTwist()) return;

            // dragging (anywhere but a Push swipe) spins the map, also while a tool animation plays
            if (spinning)
            {
                if (Input.GetMouseButton(0))
                {
                    Spin((Input.mousePosition.x - lastSpinX) * SpinPerScreen / Mathf.Max(1, Screen.width));
                    lastSpinX = Input.mousePosition.x;
                }
                else { EndSpin(); tracking = false; }
                return;
            }
            if (busy) { tracking = false; return; }

            if (Input.GetMouseButtonDown(0))
            {
                if (PointerOverUI()) return;
                tracking = true;
                downPos = Input.mousePosition;
                downCell = RaycastCell(downPos);
                PreviewCell(downCell);
            }
            if (!tracking) return;

            Vector2 delta = (Vector2)Input.mousePosition - downPos;
            float swipeMin = Mathf.Max(40f, Screen.height * 0.05f);

            // swipe a tile to push it (when Push is the active tool)
            if (Input.GetMouseButton(0) && activeTool == ToolType.Push && downCell.HasValue && delta.magnitude > swipeMin
                && Board.CanPick(ToolType.Push, downCell.Value, false))
            {
                tracking = false;
                view.ShowHover(null, null, true);
                DoPush(downCell.Value, ScreenToGridDir(downCell.Value, delta));
                return;
            }
            // any other drag turns into a spin
            if (Input.GetMouseButton(0) && delta.magnitude > swipeMin)
            {
                tracking = false;
                spinning = true;
                lastSpinX = Input.mousePosition.x;
                view.ShowHover(null, null, true);
                return;
            }
            if (Input.GetMouseButtonUp(0))
            {
                tracking = false;
                view.ShowHover(null, null, true);
                if (delta.magnitude < swipeMin) OnTapCell(downCell);
            }
        }

        static bool PointerOverUI()
        {
            var es = EventSystem.current;
            if (!es) return false;
            if (Input.touchCount > 0)
            {
                for (int i = 0; i < Input.touchCount; i++)
                    if (es.IsPointerOverGameObject(Input.GetTouch(i).fingerId)) return true;
                return false;
            }
            return es.IsPointerOverGameObject();
        }

        Vector2Int? RaycastCell(Vector2 screen)
        {
            if (!cam) return null;
            var ray = cam.ScreenPointToRay(screen);
            var hits = Physics.RaycastAll(ray, 200f);
            float best = float.MaxValue; Vector2Int? cell = null;
            foreach (var h in hits)
            {
                var mr = h.collider.GetComponent<MarkerRef>();
                if (mr && h.distance - 0.5f < best) { best = h.distance - 0.5f; cell = mr.pos; continue; }
                var cr = h.collider.GetComponent<CellRef>();
                if (cr && h.distance < best) { best = h.distance; cell = cr.pos; }
            }
            return cell;
        }

        Vector2 ScreenOf(Vector3 local) => cam.WorldToScreenPoint(view.transform.TransformPoint(local));

        Vector2 ScreenDir(Vector2Int p, Dir d)
        {
            var a = view.CellTop(p);
            return (ScreenOf(a + DirUtil.World(d)) - ScreenOf(a)).normalized;
        }

        Dir ScreenToGridDir(Vector2Int p, Vector2 swipe)
        {
            Dir best = Dir.N; float bestDot = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                float dot = Vector2.Dot(ScreenDir(p, (Dir)i), swipe.normalized);
                if (dot > bestDot) { bestDot = dot; best = (Dir)i; }
            }
            return best;
        }

        void ShowArrows(Vector2Int p)
        {
            Vector2 center = ScreenOf(view.CellTop(p));
            float minDist = Screen.height * 0.13f;
            ui.ShowPushArrows(
                d =>
                {
                    Vector2 s = ScreenOf(view.CellTop(p) + DirUtil.World(d) * 0.85f);
                    Vector2 v = s - center;
                    return v.magnitude < minDist ? center + v.normalized * minDist : s;
                },
                d => ScreenDir(p, d),
                d => Board.Clone().Push(p, d, null));
        }

        /// <summary>Clears unlocked levels and intro popups, then restarts from level 1.</summary>
        public void ResetProgress()
        {
            PlayerPrefs.DeleteKey(KeyUnlocked);
            PlayerPrefs.DeleteKey(KeyCurrent);
            for (int i = 0; i < LevelLibrary.Levels.Length; i++) PlayerPrefs.DeleteKey("RP_SeenIntro_" + i);
            PlayerPrefs.Save();
            LoadLevel(0);
        }

        // ------------------------------------------------------------ themes
        Transform backdrop;
        Mesh backdropMesh;
        Material backdropMat;
        const float BackdropOverscan = 1.2f;

        MapTheme FindTheme(string name)
        {
            if (!tileSet || tileSet.themes == null || tileSet.themes.Length == 0) return null;
            foreach (var t in tileSet.themes) if (t && t.displayName == name) return t;
            return tileSet.themes[0];
        }

        public MapTheme ThemeForLevel(int index) => FindTheme(LevelLibrary.Levels[Mathf.Clamp(index, 0, LevelLibrary.Levels.Length - 1)].theme);

        void CreateBackdrop()
        {
            if (!cam) return;
            var go = new GameObject("Backdrop", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(cam.transform, false);
            backdropMesh = new Mesh { name = "Backdrop" };
            backdropMesh.SetVertices(new List<Vector3> { new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, -0.5f, 0) });
            backdropMesh.SetUVs(0, new List<Vector2> { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) });
            backdropMesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            go.GetComponent<MeshFilter>().sharedMesh = backdropMesh;
            var mr = go.GetComponent<MeshRenderer>();
            backdropMat = new Material(Shader.Find("RoadPuzzle/Backdrop"));
            mr.sharedMaterial = backdropMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            backdrop = go.transform;
        }

        Color bgBottom, bgTop;

        void SetBackdrop(Color bottom, Color top)
        {
            bgBottom = bottom; bgTop = top;
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            if (backdropMesh)
            {
                Color b = linear ? bottom.linear : bottom, tp = linear ? top.linear : top;
                backdropMesh.SetColors(new List<Color> { b, tp, tp, b });
            }
            if (cam) cam.backgroundColor = bottom;
        }

        void ApplyTheme(MapTheme t)
        {
            view.SetTheme(t);
            if (!t) return;
            SetBackdrop(t.backgroundBottom, t.backgroundTop);
            var sun = RenderSettings.sun ? RenderSettings.sun : FindAnyObjectByType<Light>();
            // Like the original: a warm key light with clearly readable (but soft) shadows, and ambient light tinted by
            // the level's sky so the whole scene sits in one colour family.
            if (sun) { sun.color = t.sunColor; sun.intensity = t.sunIntensity; sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.78f; }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            var sky = Color.Lerp(t.ambientSky, t.backgroundTop, 0.25f);
            var ground = Color.Lerp(t.ambientGround, t.backgroundBottom * 0.6f, 0.3f);
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = Color.Lerp(sky, ground, 0.5f);
            RenderSettings.ambientGroundColor = ground;
        }

        // ------------------------------------------------------------ camera
        void FitCamera()
        {
            lastW = Screen.width; lastH = Screen.height;
            if (!cam || Board == null) return;
            cam.orthographic = true;
            cam.transform.rotation = Quaternion.Euler(cameraEuler.x, viewYaw, cameraEuler.z);
            var b = view.GetBounds();
            var center = b.center;
            var inv = Quaternion.Inverse(cam.transform.rotation);
            float ex = 0f, ey = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var v = inv * (corner - center);
                ex = Mathf.Max(ex, Mathf.Abs(v.x));
                ey = Mathf.Max(ey, Mathf.Abs(v.y));
            }
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            float usable = Mathf.Max(0.3f, 1f - topUiFraction - bottomUiFraction);
            float fitSize = Mathf.Max(ey / usable, ex / (aspect * 0.96f));
            float size = Mathf.Max(fitSize / Mathf.Max(0.1f, mapZoom), ex / (aspect * 0.99f));
            cam.orthographicSize = size;
            float vy = bottomUiFraction + usable * 0.5f;   // where the board centre should sit (viewport y)
            float offset = (vy - 0.5f) * 2f * size;
            cam.transform.position = center - cam.transform.forward * 40f - cam.transform.up * offset;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 120f;
            if (backdrop)
            {
                backdrop.localPosition = new Vector3(0f, 0f, 110f);
                backdrop.localRotation = Quaternion.identity;
                backdrop.localScale = new Vector3(size * 2f * aspect * BackdropOverscan, size * 2f * BackdropOverscan, 1f);
            }
            if (backdropMat)
            {
                // spotlight centred on the board (viewport (0.5, vy)), sized to the map; radii are in backdrop-height units
                float spotY = (vy - 0.5f) / BackdropOverscan + 0.5f;
                float mapR = Mathf.Max(ex / (2f * size), ey / (2f * size)) / BackdropOverscan;
                backdropMat.SetVector("_Spot", new Vector4(0.5f, spotY, aspect, 0f));
                backdropMat.SetVector("_SpotRadius", new Vector4(mapR * 0.7f, mapR * 1.6f, 0f, 0f));
                backdropMat.SetFloat("_SpotDark", 0.32f);
            }
        }
    }
}
