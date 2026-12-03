using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RoadPuzzle
{
    /// <summary>Main controller: levels, tools, input, undo, win sequence, camera.</summary>
    public partial class RoadGameManager : MonoBehaviour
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
        [Tooltip("How far the player may zoom in (pinch / mouse wheel), as a multiple of the fitted view.")]
        [Range(1f, 4f)] public float maxUserZoom = 2.2f;
        [Range(0f, 0.4f)] public float bottomUiFraction = 0.22f;

        const string KeyUnlocked = "RP_Unlocked";
        const string KeyCurrent = "RP_Current";

        public Board Board { get; private set; }
        public int LevelIndex { get; private set; }
        public int UnlockedCount => Mathf.Clamp(PlayerPrefs.GetInt(KeyUnlocked, 1), 1, LevelLibrary.Levels.Length);

        BoardView view;
        GameUI ui;
        Camera cam;
        GameObject car;                                   // vehicle 0
        readonly List<GameObject> moreCars = new List<GameObject>();   // vehicles 1.. on multi-vehicle levels
        GameObject VehicleCar(int v) => v == 0 ? car : (v - 1 < moreCars.Count ? moreCars[v - 1] : null);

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

            SetupShadows();
            SfxPlayer.Create(gameObject, soundSet);
            SfxPlayer.MusicPlay();
            GameAnalytics.Init();
            AdsManager.Create(gameObject);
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

        /// <summary>
        /// The same sun shadows on every device. The quality level a phone picks by default can have no shadows or a
        /// shadow distance shorter than the camera's 40 units, which is why the map had no shadows on Android.
        /// One cascade with close fit keeps it sharp and cheap; the distance is fitted to the map in FitCamera.
        /// </summary>
        void SetupShadows()
        {
            QualitySettings.shadows = ShadowQuality.All;
            QualitySettings.shadowResolution = SystemInfo.graphicsMemorySize >= 3000 ? ShadowResolution.VeryHigh : ShadowResolution.High;
            QualitySettings.shadowProjection = ShadowProjection.CloseFit;
            QualitySettings.shadowCascades = 1;
            QualitySettings.shadowDistance = 80f;
            var sun = Sun;
            if (sun)
            {
                // a lower sun than before, like the original: longer, softer tree shadows across the island
                AimSun();
                sun.shadows = LightShadows.Soft;
                sun.shadowStrength = SunShadowStrength;
                sun.shadowBias = 0.04f; sun.shadowNormalBias = 0.3f;
            }
        }

        /// <summary>The sun turns with the view, so trees always throw their shadows towards the lower left of the screen.</summary>
        const float SunPitch = 36f, SunYawFromView = -150f, SunShadowStrength = 0.9f;

        void AimSun()
        {
            var sun = Sun;
            if (sun) sun.transform.rotation = Quaternion.Euler(SunPitch, viewYaw + SunYawFromView, 0f);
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
            view.HideDecor();                              // bare island first, objects after
            view.PrepareIntro(StyleFor(LevelIndex));
            view.HideRoute();
            StartCoroutine(ui.HideLoading());
            yield return new WaitForSeconds(0.2f);
            yield return view.AnimateIn();
            yield return view.PopInDecor();
            RefreshRoute();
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
            if (!loading) StartCoroutine(BuildUp());
        }

        /// <summary>Instant (re)load: the island is there at once, its road, car and forest build up quickly.</summary>
        IEnumerator BuildUp()
        {
            busy = true;
            view.HideDecor();
            view.HideRoute();
            SfxPlayer.Play(Sfx.LevelStart);
            yield return view.PopInDecor();
            RefreshRoute();
            busy = false;
            ShowIntroIfNeeded();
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
            SfxPlayer.Play(Sfx.Transition);                // a soft whoosh as the old island leaves
            SfxPlayer.MusicDuck(1.6f, 0.45f);              // like the original: the music dips under the change
            var style = StyleFor(index);

            // Both islands live side by side for the whole change so the old one can still be leaving while the
            // new one arrives (one continuous morph instead of out → pause → in). All the heavy building happens
            // in this first frame; after that every frame only moves pieces.
            var oldView = leavingView = view;
            oldView.BeginOut(style);                       // cut with the old theme's colours still active
            car = null;                                    // the old car rides out with its island
            moreCars.Clear();
            var look0 = CaptureLook();
            var cam0 = CaptureCamera();
            // the heavy work is spread over a few frames while nothing moves yet (on a phone one frame doing
            // everything is a visible freeze right as the motion starts)
            yield return null;

            view = CreateBoardView();
            SetupLevel(index);                             // new island, theme, camera fit
            ui.SetToolbarVisible(false);                   // it comes back once the new island has landed
            transitioning = busy = true;
            view.HideDecor(true);                          // trees + road ride in on their tiles; flags / cars pop in after
            view.PrepareIntro(style);
            view.HideRoute();
            oldView.HideRoute();
            var look1 = CaptureLook();
            var cam1 = CaptureCamera();

            // put the old island on the new one's grid (whole cells, centres together) and move the old camera pose
            // with it: nothing visibly shifts, the camera barely travels, and tile-for-tile styles line up
            var shift = view.WorldCenter - oldView.WorldCenter;
            shift = new Vector3(Mathf.Round(shift.x), 0f, Mathf.Round(shift.z));
            oldView.transform.position += shift;
            cam0.pos += shift;
            // one shared sweep start for both islands: each old tile hands over to the new tile on the same spot
            float sweep = Mathf.Min(oldView.SweepMin(), view.SweepMin());
            oldView.SetSweep(sweep); view.SetSweep(sweep);
            ApplyLook(look0);
            ApplyCamera(cam0);

            bool ripple = style == TransitionStyle.Ripple;
            if (ripple)
            {
                // one wave for both islands: each old tile flips away at the crest exactly where its new tile flips in
                Vector2 r0 = oldView.RippleRange(), r1 = view.RippleRange();
                float lo = Mathf.Min(r0.x, r1.x), hi = Mathf.Max(r0.y, r1.y);
                float speed = (hi - lo + 8.1f) / 1.75f;
                // start a full wave-width before the island so the first tiles rise from rest instead of popping up
                oldView.SetRipple(lo - 2.6f, speed);
                view.SetRipple(lo - 2.6f, speed);
            }

            bool scroll = style == TransitionStyle.Scroll;
            if (scroll)
            {
                // one roll front for both: the old island rolls up and the new one unrolls a roll's length behind it
                Vector2 s0 = oldView.ScrollSpan(), s1 = view.ScrollSpan();
                float lo = Mathf.Min(s0.x, s1.x), hi = Mathf.Max(s0.y, s1.y);
                float speed = (hi - lo) / 1.75f;
                oldView.SetRipple(lo, speed);
                view.SetRipple(lo, speed);
            }

            // the new island follows right behind the leaving sweep instead of piling on top of it
            float overlap;
            switch (style)
            {
                case TransitionStyle.Ripple: case TransitionStyle.Scroll: overlap = 0f; break;
                case TransitionStyle.Rows: overlap = 0.3f; break;
                case TransitionStyle.Tilt: overlap = 0.48f; break;
                case TransitionStyle.Fold: overlap = 0.42f; break;
                case TransitionStyle.Shuffle: overlap = 0.3f; break;
                case TransitionStyle.Checker: overlap = 0.28f; break;
                case TransitionStyle.Wave: overlap = 0.22f; break;
                case TransitionStyle.Rain: overlap = 0.2f; break;
                case TransitionStyle.Spin: overlap = 0.4f; break;
                default: overlap = 0.35f; break;
            }
            float blend = ripple ? 1.8f : scroll ? 2.0f : style == TransitionStyle.Fold ? 1.5f : 1.4f;
            yield return null;                             // the first animated frame gets a normal delta time
            var blending = StartCoroutine(Blend(blend, k =>
            {
                // the backdrop washes a little lighter in the middle of the colour change, like the original's flash
                var l = LerpLook(look0, look1, k);
                float flash = Mathf.Sin(k * Mathf.PI) * 0.22f;
                l.bgBottom = Color.Lerp(l.bgBottom, Color.white, flash); l.bgTop = Color.Lerp(l.bgTop, Color.white, flash);
                ApplyLook(l);
                // cinematic: the camera breathes out a little and orbits gently around the change, then settles
                var c = LerpCamera(cam0, cam1, k);
                float w = Mathf.Sin(k * Mathf.PI);
                float yaw = 8f * w * w;
                var orbit = Quaternion.Euler(0f, yaw, 0f);
                var pivot = view ? view.WorldCenter : Vector3.zero;
                c.pos = pivot + orbit * (c.pos - pivot);
                c.rot = orbit * c.rot;
                c.size *= 1f + 0.12f * w;
                ApplyCamera(c);
            }));
            var leaving = StartCoroutine(oldView.RunOut());
            if (overlap > 0f) yield return new WaitForSeconds(overlap);
            SfxPlayer.Play(Sfx.TransitionLand);           // an airy shimmer as the new one arrives
            yield return view.AnimateIn();
            yield return leaving;
            yield return blending;                         // never snap the camera / colours to their end values
            Destroy(oldView.gameObject);
            leavingView = null;
            ApplyLook(look1);
            ApplyCamera(cam1);

            yield return view.PopInDecor();
            RefreshRoute();
            ui.ShowToolbarAnimated();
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
            levelStartTime = Time.time; undoCount = 0; toolsUsedCount = 0;
            GameAnalytics.LevelStart(index, def);

            ApplyTheme(FindTheme(def.theme));
            view.SetLevelSeed(index + 1);
            view.EndPullNow();
            pullDrag = false;
            view.SetRouteStyle(StyleOf(def));
            view.SetTrail(UsesTrail(index));
            view.SetDirtRoad(UsesDirtRoad(index));
            view.Build(Board);
            SpawnCar();
            RefreshRoute();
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
            // a level that introduces a map mechanic says what it does
            if (!string.IsNullOrEmpty(def.note)) ui.Toast(def.note, 4.5f, true);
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
            GameAnalytics.LevelFail(LevelIndex, "time_up", Time.time - levelStartTime);
            ui.SetTimer(0f);
            ClearPicks();
            SfxPlayer.Play(Sfx.OutOfTools);
            Haptics.Warning();
            ui.ShowTimeUp(() => LoadLevel(LevelIndex));
        }

        public void Restart()
        {
            if (!busy || won || timeUp)
            {
                if (!won && !timeUp) GameAnalytics.LevelFail(LevelIndex, "restart", Time.time - levelStartTime);
                SfxPlayer.Play(Sfx.Restart);
                LoadLevel(LevelIndex);
            }
        }

        // analytics counters for the current level
        float levelStartTime;
        int undoCount, toolsUsedCount;

        public void Undo()
        {
            if (busy || undo.Count == 0) { if (undo.Count == 0) { SfxPlayer.Play(Sfx.Invalid); ui.Toast("Nothing to undo"); } return; }
            var s = undo.Pop();
            undoCount++;
            SfxPlayer.Play(Sfx.Undo);
            Board = s.board;
            toolsLeft.Clear();
            foreach (var kv in s.tools) toolsLeft[kv.Key] = kv.Value;
            view.Build(Board);
            SpawnCar();
            RefreshRoute();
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
            if (busy || (!firstPick.HasValue && !armed.HasValue)) return;
            SfxPlayer.Play(Sfx.UIButton);
            ClearPicks();
            RefreshUI();
        }

        Vector2Int? armed;   // one-tap tools: the tile the first tap aimed at; a second tap there confirms

        void ClearPicks(bool dropLifted = true)
        {
            armed = null;
            aimCell = null; aimDrag = false;
            if (view) { view.ShowArmed(null, null); view.SetAim(null, null, float.NaN); if (dropLifted) view.EndCarry(); }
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

        static int StepCount(ToolType t) => 2;   // pick, then confirm/target: nothing happens on a single stray tap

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
            if (cardDrag)
            {
                ui.SetStep(t, 1, StepCount(t), aimCell.HasValue ? "Let go to use it here" : "Drop it on a tile", false);
                return;
            }
            if (armed.HasValue)
            {
                step = t == ToolType.Destroy ? "Tap again or ✓ to blow it up"
                     : t == ToolType.Rotate ? "Tap again or ✓ to turn it"
                     : t == ToolType.Raise ? "Pull it up, or tap again / ✓"
                     : "Tap again or ✓ to lower it";
                ui.SetStep(t, 2, 2, step, true, true);
                return;
            }
            if (firstPick.HasValue)
                step = t == ToolType.Swap ? (aimCell.HasValue ? "Let go to swap" : "Drag onto a tile to swap")
                     : t == ToolType.Copy ? (aimCell.HasValue ? "Let go to paste the copy" : "Drag to where the copy goes")
                     : (aimCell.HasValue ? "Let go to move it here" : "Drag it onto a water gap");
            else
                step = t == ToolType.Rotate ? "Tap a road tile, or drag the card onto it"
                     : t == ToolType.Destroy ? "Tap a tile, or drag the bomb onto it"
                     : t == ToolType.Raise ? "Press a tile and pull it up"
                     : t == ToolType.Lower ? "Tap a tile, or drag the card onto it"
                     : t == ToolType.Copy ? "Drag the tile to copy"
                     : t == ToolType.Swap ? "Drag a tile onto another"
                     : "Drag a tile to move it";
            ui.SetStep(t, firstPick.HasValue ? 2 : 1, StepCount(t), step, firstPick.HasValue);
        }

        /// <summary>Touch-down feedback on the cell under the finger, before the tap is committed.</summary>
        void PreviewCell(Vector2Int? cell)
        {
            if (!cell.HasValue || !activeTool.HasValue) { view.ShowHover(null, null, true); return; }
            var t = activeTool.Value; var p = cell.Value;
            if (armed.HasValue && armed.Value == p) { view.ShowHover(null, null, true); return; }
            if (firstPick.HasValue)
            {
                // step 2: the finger may be starting a drag anywhere; misses are reported on release
                view.ShowHover(null, null, true);
                return;
            }
            view.ShowHover(p, ToolSprite(t), Board.CanPick(t, p, false));
        }

        void OnTapCell(Vector2Int? cell)
        {
            if (!activeTool.HasValue) { SfxPlayer.Play(Sfx.Invalid); ui.Toast(FirstAvailableTool().HasValue ? "Pick a tool first" : "Out of tools! Undo or Restart"); return; }
            var tool = activeTool.Value;
            if (!cell.HasValue) { if (firstPick.HasValue || armed.HasValue) { ClearPicks(); RefreshUI(); } return; }
            var p = cell.Value;

            // step 2: a tile is already lifted
            if (firstPick.HasValue)
            {
                var a = firstPick.Value;
                if (p == a) { SfxPlayer.Play(Sfx.UIButton); ClearPicks(); RefreshUI(); return; } // tap the lifted tile = put it back
                if (tool == ToolType.Push && Board.InBounds(p) && !Board.CanPick(tool, p, true) && Board.CanPick(tool, p, false)) { ClearPicks(); PickFirst(tool, p); return; }   // tapped another land tile: pick that one
                if (!Board.InBounds(p) || !Board.CanPick(tool, p, true)) { Reject(tool, p); return; }
                if (tool == ToolType.Swap) Apply(tool, () => Board.Swap(a, p), () => view.AnimateSwapLift(a, p));
                else if (tool == ToolType.Push) Apply(tool, () => Board.MoveTile(a, p), () => view.AnimateMoveCarry(a, p));
                else Apply(tool, () => Board.Copy(a, p), () => view.AnimateCopyLift(a, p));
                return;
            }

            // step 1: pick a tile
            if (!Board.InBounds(p)) { if (armed.HasValue) { ClearPicks(); RefreshUI(); } return; }
            if (!Board.CanPick(tool, p, false)) { Reject(tool, p); return; }
            bool oneTap = tool == ToolType.Rotate || tool == ToolType.Destroy || tool == ToolType.Raise || tool == ToolType.Lower;
            if (oneTap && armed != p)
            {
                // first tap only aims (a stray tap or the start of a spin never costs a tool)
                armed = p;
                CollectTargets(tool, null);
                SfxPlayer.Play(Sfx.TileSelect);
                view.ShowArmed(p, ToolSprite(tool), tool == ToolType.Destroy);
                RefreshUI();
                return;
            }
            if (oneTap) ApplyOneTap(tool, p);
            else PickFirst(tool, p);
        }

        /// <summary>Uses a one-tap tool on p (second tap on the armed tile, or a swipe gesture).</summary>
        void ApplyOneTap(ToolType tool, Vector2Int p)
        {
            // the hovering marker is slammed down by the animation when it is over this tile
            if (armed == p && tool != ToolType.Raise) view.KeepArmedForSlam(); else view.ShowArmed(null, null);
            switch (tool)
            {
                case ToolType.Rotate: Apply(tool, () => Board.Rotate(p), () => view.AnimateRotateLift(p)); break;
                case ToolType.Destroy: Apply(tool, () => Board.Destroy(p), () => view.AnimateDestroyLift(p)); break;
                case ToolType.Raise: Apply(tool, () => Board.Raise(p), () => view.AnimateRaisePull(p)); break;   // hauled up on a rope
                case ToolType.Lower: Apply(tool, () => Board.Lower(p), () => view.AnimateHeightLift(p)); break;
            }
        }

        /// <summary>Lifts the picked tile and marks every valid target with the tool icon.</summary>
        void PickFirst(ToolType tool, Vector2Int p)
        {
            firstPick = p;
            if (tool == ToolType.Push) pushCell = p;
            SfxPlayer.Play(Sfx.TileSelect);
            StartCoroutine(view.Lift(p, BoardView.LiftHeight, ToolSprite(tool)));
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
            view.ClearMarkers();   // no target markers: the tile is dragged and shows green / red where it would land
            CollectTargets(tool, p);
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
                else if (tool == ToolType.Push && !c.IsWater) msg = "Put it down on a water gap";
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
            toolsUsedCount++;
            GameAnalytics.ToolUsed(LevelIndex, tool);
            if (tool != ToolType.Destroy) SfxPlayer.Play(ToolSound(tool));   // destroy booms on impact (BoardView)
            ClearPicks(false);
            // the badge counts down now; the active tool / hint only move on once the animation has played
            ui.RefreshTools(toolsLeft, activeTool);
            ui.SetStep(null, 0, 0, "", false);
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
            RefreshRoute();
            busy = false;
            if (activeTool.HasValue && toolsLeft[activeTool.Value] <= 0) activeTool = FirstAvailableTool();
            RefreshUI();
            var path = Board.FindPath();
            if (path != null) StartCoroutine(WinSequence(path));
            else if (!FirstAvailableTool().HasValue) { SfxPlayer.Play(Sfx.OutOfTools); ui.Toast("Out of tools! Undo or Restart", 2.4f); }
        }

        // ------------------------------------------------------------ car + win
        void SpawnCar()
        {
            if (car) { car.name = "CarOld"; Destroy(car); }   // renamed: Destroy is deferred and lookups by name must find the new car
            car = null;
            foreach (var mc in moreCars) if (mc) { mc.name = "CarOld"; Destroy(mc); }
            moreCars.Clear();
            if (!tileSet || tileSet.cars == null || tileSet.cars.Length == 0) return;
            // the other vehicles of a multi-vehicle level: each a different car model
            for (int v = 1; v < Board.VehicleCount; v++)
            {
                var mc = Instantiate(tileSet.cars[(LevelIndex + v * 3) % tileSet.cars.Length], view.transform);
                mc.name = "Car";
                mc.transform.localScale = Vector3.one * tileSet.carScale;
                mc.AddComponent<CarIdle>();
                moreCars.Add(mc);
            }
            var theme = FindTheme(LevelLibrary.Levels[LevelIndex].theme);
            bool animal = AnimalLevel && theme && theme.animal;
            var style = StyleOf(LevelLibrary.Levels[LevelIndex]);
            if (!animal && style != RouteStyle.Road)
            {
                // boat on the canal / locomotive on the railway: built from low-poly parts, carYawOffset undone inside
                car = new GameObject("Car");
                car.transform.SetParent(view.transform, false);
                var model = style == RouteStyle.Canal ? BoardView.BuildBoat(car.transform, LevelIndex) : BoardView.BuildTrain(car.transform, LevelIndex);
                model.transform.localRotation = Quaternion.Euler(0f, -tileSet.carYawOffset, 0f);
                model.transform.localPosition = Vector3.up * (style == RouteStyle.Canal ? 0.018f : 0.03f);
                car.AddComponent<VehicleFx>().Init(style == RouteStyle.Canal ? VehicleFx.Kind.Boat : VehicleFx.Kind.Train, model.transform);
                car.AddComponent<CarIdle>();
            }
            else
            {
                var prefab = animal ? theme.animal : CarPrefab(LevelLibrary.Levels[LevelIndex].vehicle, LevelIndex);
                car = Instantiate(prefab, view.transform);
                car.name = "Car";
                car.transform.localScale = animal ? Vector3.one : Vector3.one * tileSet.carScale;
                if (animal) car.AddComponent<AnimalIdle>(); else car.AddComponent<CarIdle>();
            }
            if (Board.VehicleCount > 1) { TintVehicle(car, 0); for (int v = 1; v <= moreCars.Count; v++) TintVehicle(moreCars[v - 1], v); }
            UpdateCar();
        }

        /// <summary>
        /// Forest worlds alternate: about one level in three is a dirt trail walked by the world's animal (deer in the
        /// meadow, a stag in autumn, a reindeer in winter); the rest are roads with cars. Levels with ramps stay roads.
        /// </summary>
        /// <summary>The level's route look: a canal for boats, a railway for trains, otherwise a road.</summary>
        static RouteStyle StyleOf(LevelDef def)
        {
            if (def == null || string.IsNullOrEmpty(def.vehicle)) return RouteStyle.Road;
            if (def.vehicle == "boat") return RouteStyle.Canal;
            if (def.vehicle == "train") return RouteStyle.Rail;
            return RouteStyle.Road;
        }

        /// <summary>A named Car Kit model (taxi, sedan, police, van, ambulance), else one picked by the level number.</summary>
        GameObject CarPrefab(string name, int index)
        {
            if (!string.IsNullOrEmpty(name))
                foreach (var c in tileSet.cars) if (c && c.name == name) return c;
            return tileSet.cars[index % tileSet.cars.Length];
        }

        bool UsesTrail(int index)
        {
            var def = LevelLibrary.Levels[index];
            if (!string.IsNullOrEmpty(def.vehicle)) return false;   // the level picked its own vehicle
            var th = FindTheme(def.theme);
            if (!th || !th.animal || index < 3 || index % 3 != 1 || MultiVehicle(def)) return false;
            foreach (var row in def.rows)
                foreach (var tok in row.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries))
                    if (tok.Length > 1 && "NESW".IndexOf(tok[1]) >= 0) return false;
            return true;
        }

        /// <summary>Sandy maps (desert): car levels without ramps drive on a wide dirt road, like the original.</summary>
        bool UsesDirtRoad(int index)
        {
            if (UsesTrail(index)) return false;
            var def = LevelLibrary.Levels[index];
            if (StyleOf(def) == RouteStyle.Canal) return true;    // the canal is the sunken channel, filled with water
            if (StyleOf(def) == RouteStyle.Rail) return false;
            var th = FindTheme(def.theme);
            if (!th || !th.dirtRoads) return false;
            foreach (var row in def.rows)
                foreach (var tok in row.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries))
                    if (tok.Length > 1 && "NESW".IndexOf(tok[1]) >= 0) return false;
            return true;
        }

        bool AnimalLevel => view && view.IsTrail;

        void RefreshRoute()
        {
            if (!view || Board == null) return;
            int n = Mathf.Max(1, Board.VehicleCount);
            view.SetVehicleCount(n);
            for (int v = 0; v < n; v++) view.ShowRoute(v, Board.ReachableRoute(v));
            view.HideRoutesFrom(n);
        }

        /// <summary>Levels with several vehicles (start tokens like A1, A2).</summary>
        static bool MultiVehicle(LevelDef def)
        {
            foreach (var row in def.rows)
                foreach (var tok in row.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    int a = tok.IndexOf('A', 2);
                    if (a >= 0 && a + 1 < tok.Length && tok[a + 1] >= '1' && tok[a + 1] <= '9') return true;
                }
            return false;
        }

        /// <summary>On multi-vehicle levels each car takes its vehicle's colour, matching its route line and finish flag.</summary>
        static void TintVehicle(GameObject go, int v)
        {
            if (!go) return;
            var tint = Color.Lerp(Color.white, BoardView.VehicleColor(v), 0.7f);
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                var mats = r.materials;   // instance copies, only this car
                foreach (var m in mats) if (m.HasProperty("_Color")) m.color = tint;
                r.materials = mats;
            }
        }

        void UpdateCar()
        {
            int n = Mathf.Max(1, Board.VehicleCount);
            for (int v = 0; v < n; v++)
            {
                var vc = VehicleCar(v);
                if (!vc || !Board.FindStartGoal(v, out var s, out _)) continue;
                var c = Board[s];
                Dir face = Dir.E;
                for (int i = 0; i < 4; i++) if ((c.Mask & (1 << i)) != 0) { face = (Dir)i; break; }
                vc.transform.localPosition = BoardView.CellPos(s) + Vector3.up * (view.SurfaceTop(c) + 0.02f) - DirUtil.World(face) * 0.1f;
                vc.transform.localRotation = Quaternion.LookRotation(DirUtil.World(face)) * Quaternion.Euler(0, AnimalLevel && v == 0 ? 0f : tileSet.carYawOffset, 0);
            }
        }

        IEnumerator WinSequence(List<Vector2Int> path)
        {
            // finish drawing every route all the way to its goal first, then all vehicles set off together
            var paths = Board.FindAllPaths() ?? new List<List<Vector2Int>> { path };
            // stars: route a vehicle over each star it can reach on its way
            var stars = new List<Vector2Int>();
            for (int x = 0; x < Board.W; x++) for (int y = 0; y < Board.H; y++) if (Board[x, y].star) stars.Add(new Vector2Int(x, y));
            foreach (var st in stars)
                for (int v = 0; v < paths.Count; v++)
                {
                    if (paths[v].Contains(st)) break;
                    // keep stars already on this vehicle's route
                    var via = Board.FindPathVia(v, st);
                    if (via == null) continue;
                    bool keeps = true;
                    foreach (var other in stars) if (other != st && paths[v].Contains(other) && !via.Contains(other)) keeps = false;
                    if (keeps) { paths[v] = via; break; }
                }
            for (int v = 0; v < paths.Count; v++) view.ShowRoute(v, paths[v]);
            busy = true; won = true;
            ClearPicks();
            ui.SetToolbarVisible(false);
            ui.SetStep(null, 0, 0, "The road is fixed!", false);
            while (view.RouteAnimating) yield return null;
            yield return new WaitForSeconds(0.25f);

            var running = new int[1];
            for (int v = 0; v < paths.Count; v++)
            {
                var vc = VehicleCar(v);
                if (!vc) continue;
                running[0]++;
                StartCoroutine(CountDown(DriveVehicle(vc, paths[v], v == 0, v), running));
                if (paths.Count > 1) yield return new WaitForSeconds(0.12f);   // a small stagger reads nicer
            }
            int collected = 0;
            while (running[0] > 0)
            {
                // a star pops when any vehicle passes over it
                foreach (var st in stars)
                {
                    var sp = BoardView.CellPos(st);
                    for (int v = 0; v < paths.Count; v++)
                    {
                        var vc = VehicleCar(v);
                        if (!vc) continue;
                        var lp = vc.transform.localPosition;
                        if (new Vector2(lp.x - sp.x, lp.z - sp.z).sqrMagnitude < 0.2f && view.CollectStar(st)) { collected++; SfxPlayer.Play(Sfx.Copy); }
                    }
                }
                yield return null;
            }
            if (stars.Count > 0) ui.Toast("★ " + collected + " / " + stars.Count + " stars", 2.2f, true);

            UnlockNext();
            GameAnalytics.LevelComplete(LevelIndex, Time.time - levelStartTime, toolsUsedCount, undoCount, collected);
            GameAnalytics.SetMaxLevel(UnlockedCount);
            yield return new WaitForSeconds(1.1f);
            bool last = LevelIndex >= LevelLibrary.Levels.Length - 1;
            // interstitial at the level break, before the Next button (none early on, cooldown, never waited for)
            int shownLevel = LevelIndex;
            AdsManager.ShowAfterLevel(shownLevel, () =>
            {
                if (LevelIndex != shownLevel || !won) return;   // the player already moved on
                SfxPlayer.Play(last ? Sfx.AllComplete : Sfx.Win);
                ui.ShowWin(last, () => GoToLevel(last ? 0 : LevelIndex + 1));
            });
        }

        static float EaseOutBack01(float t) { const float c1 = 1.70158f, c3 = c1 + 1f; float u = t - 1f; return 1f + c3 * u * u * u + c1 * u * u; }
        static float ElasticOut01(float t) => t <= 0f ? 0f : t >= 1f ? 1f : Mathf.Pow(2f, -10f * t) * Mathf.Sin((t * 10f - 0.75f) * (2f * Mathf.PI / 3f)) + 1f;
        static float EaseInOut01(float t) => t < 0.5f ? 2f * t * t : 1f - Mathf.Pow(-2f * t + 2f, 2f) / 2f;

        /// <summary>The spring pad wobbles to rest and sinks back into the goal tile.</summary>
        IEnumerator RetractPad(GameObject pad, Material mat)
        {
            yield return new WaitForSeconds(0.25f);
            var p0 = pad ? pad.transform.localPosition : Vector3.zero;
            var s0 = pad ? pad.transform.localScale : Vector3.one;
            for (float k = 0f; k < 1f && pad;)
            {
                k = Mathf.Min(1f, k + Time.deltaTime / 0.35f);
                float e = k * k;
                pad.transform.localScale = new Vector3(s0.x * (1f - e), s0.y, s0.z * (1f - e));
                pad.transform.localPosition = p0 + Vector3.down * (0.03f * e);
                yield return null;
            }
            if (pad) Destroy(pad);
            if (mat) Destroy(mat);
        }

        /// <summary>The finish block's elastic spring after the kick: overshoots up, wobbles, settles back into the island.</summary>
        IEnumerator GoalBlockSpring(Vector2Int goal, float sink)
        {
            const float settle = 1.0f;
            for (float tt = 0f; tt < settle;)
            {
                tt = Mathf.Min(settle, tt + Time.deltaTime);
                float dy = 0.34f * Mathf.Exp(-5.5f * tt) * Mathf.Sin(13f * tt) - sink * Mathf.Exp(-9f * tt) * Mathf.Cos(13f * tt);
                float sq = -0.06f * Mathf.Exp(-6f * tt) * Mathf.Sin(13f * tt + 0.6f);
                if (view) view.KickSet(goal, dy, sq);
                yield return null;
            }
            if (view) view.KickEnd(goal);
        }

        /// <summary>How far from p along dir until outside the board (plus a margin for the decorative border).</summary>
        /// <summary>Is a board-space point inside the visible play area (between the top bar and the tool bar)?</summary>
        bool OnScreen(Vector3 boardPos, float margin)
        {
            if (!cam || !view) return true;
            var vp = cam.WorldToViewportPoint(view.transform.TransformPoint(boardPos));
            return vp.z > 0f && vp.x > margin && vp.x < 1f - margin
                && vp.y > bottomUiFraction + margin * 0.5f && vp.y < 1f - topUiFraction - margin * 0.5f;
        }

        static float DistanceToLeave(Vector2 p, Vector2 dir, int w, int h, float margin)
        {
            float minX = -0.5f - margin, maxX = w - 0.5f + margin, minY = -0.5f - margin, maxY = h - 0.5f + margin;
            float t = float.MaxValue;
            if (dir.x > 1e-4f) t = Mathf.Min(t, (maxX - p.x) / dir.x);
            if (dir.x < -1e-4f) t = Mathf.Min(t, (minX - p.x) / dir.x);
            if (dir.y > 1e-4f) t = Mathf.Min(t, (maxY - p.y) / dir.y);
            if (dir.y < -1e-4f) t = Mathf.Min(t, (minY - p.y) / dir.y);
            return t == float.MaxValue ? 2f : Mathf.Max(0.5f, t);
        }

        static IEnumerator CountDown(IEnumerator e, int[] counter)
        {
            yield return e;
            counter[0]--;
        }

        /// <summary>One vehicle drives its path to the goal and celebrates (animals leap, cars launch and pop).</summary>
        IEnumerator DriveVehicle(GameObject car, List<Vector2Int> path, bool lead, int vehicle = 0)
        {
            if (car && AnimalLevel && lead)
            {
                var idle = car.GetComponent<AnimalIdle>(); if (idle) idle.moving = true;
                var model = car.transform.Find("Model");
                var pts = view.RoutePoints(path);
                const float aspeed = 8.4f, hopLen = 1.05f;
                float travelled = 0f; int lastHop = 0;
                var dust = view.DustColor(true);

                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var a = pts[i]; var b = pts[i + 1];
                    float len = Vector3.Distance(a, b);
                    if (len < 0.001f) continue;
                    if (len > 0.9f)
                    {
                        // tunnel: vanish into one mouth, pop out of the other
                        view.SpawnPoof(a + Vector3.up * 0.1f, new Color(0.3f, 0.3f, 0.32f), 0.5f);
                        car.transform.localPosition = b;
                        view.SpawnPoof(b + Vector3.up * 0.1f, new Color(0.3f, 0.3f, 0.32f), 0.5f);
                        car.transform.localRotation = Quaternion.LookRotation(i + 2 < pts.Count ? new Vector3(pts[i + 2].x - b.x, 0f, pts[i + 2].z - b.z).normalized + Vector3.forward * 1e-4f : car.transform.forward) * Quaternion.Euler(0, AnimalLevel && lead ? 0f : tileSet.carYawOffset, 0);
                        yield return new WaitForSeconds(0.12f);
                        continue;
                    }
                    var look = Quaternion.LookRotation(new Vector3(b.x - a.x, 0f, b.z - a.z).normalized);
                    for (float t = 0f; t < 1f;)
                    {
                        t += Time.deltaTime * aspeed / len;
                        float d = travelled + len * Mathf.Clamp01(t);
                        // bounding gait: a hop every 0.45 units, the body pitching with each leap
                        float ph = d / hopLen;
                        float hop = Mathf.Abs(Mathf.Sin(ph * Mathf.PI));
                        var ground = Vector3.Lerp(a, b, Mathf.Clamp01(t));
                        car.transform.localPosition = ground + Vector3.up * hop * 0.26f;
                        car.transform.localRotation = Quaternion.Slerp(car.transform.localRotation, look, Time.deltaTime * 30f);
                        if (model) model.localRotation = Quaternion.Euler(-Mathf.Sin(ph * Mathf.PI * 2f) * 11f, 0f, 0f);
                        if (idle) idle.stride = ph;
                        // hooves hit the dirt: kick up a puff behind on every landing
                        int hopN = Mathf.FloorToInt(ph);
                        if (hopN != lastHop)
                        {
                            lastHop = hopN;
                            var back = -(look * Vector3.forward);
                            view.EmitFx(ground + back * 0.12f + Vector3.up * 0.04f, back, dust, 9, 0.24f, 0.6f, 0.6f, 0.5f, 0.12f);
                        }
                        yield return null;
                    }
                    travelled += len;
                }
                // a big happy leap off the end, then a puff of leaves and sparkles
                SfxPlayer.Play(Sfx.ToolDone);
                var start = car.transform.localPosition;
                var fwd = car.transform.localRotation * Vector3.forward;
                view.EmitFx(start + Vector3.up * 0.04f, -fwd, dust, 14, 0.26f, 0.8f, 0.7f, 0.5f, 0.15f);
                for (float k = 0f; k < 1f;)
                {
                    k += Time.deltaTime / 0.6f;
                    car.transform.localPosition = start + fwd * (k * 1.8f) + Vector3.up * (Mathf.Sin(k * Mathf.PI) * 1.4f + k * k * 1.2f);
                    if (model) model.localRotation = Quaternion.Euler(-25f + k * 40f, 0f, 0f);
                    if (idle) idle.stride = 0.5f;   // legs stretched out mid-leap
                    view.EmitFx(car.transform.localPosition + Vector3.up * 0.15f, -fwd, Random.value < 0.6f ? Color.white : new Color(1f, 0.88f, 0.45f), 2, 0.14f, 0.3f, 0.5f, 0.1f, 0.15f);
                    yield return null;
                }
                var lp = car.transform.localPosition;
                SfxPlayer.Play(Sfx.Copy);
                view.SpawnPoof(lp, new Color(1f, 1f, 0.92f), 1.8f);
                view.SpawnRing(lp, new Color(1f, 1f, 1f, 0.8f), 3f, 0.45f);
                for (int i = 0; i < 10; i++) view.SpawnPoof(lp + Random.onUnitSphere * 0.6f, Random.value < 0.5f ? new Color(0.55f, 0.85f, 0.35f) : new Color(1f, 0.85f, 0.4f), 0.28f);
                Destroy(car);
            }
            else if (car)
            {
                var pts = view.RoutePoints(path);
                if (lead) SfxPlayer.EngineStart(1600f, 0.5f);           // start up, settle near idle
                yield return new WaitForSeconds(0.15f);
                const float speed = 9.6f;
                var sand = view.DustColor(false); float nextDust = 0f, nextSmoke = 0f;
                for (int i = 0; i < pts.Count - 1; i++)
                {
                    var a = pts[i]; var b = pts[i + 1];
                    float len = Vector3.Distance(a, b);
                    if (len < 0.001f) continue;
                    if (len > 0.9f)
                    {
                        // tunnel: vanish into one mouth, pop out of the other
                        view.SpawnPoof(a + Vector3.up * 0.1f, new Color(0.3f, 0.3f, 0.32f), 0.5f);
                        car.transform.localPosition = b;
                        view.SpawnPoof(b + Vector3.up * 0.1f, new Color(0.3f, 0.3f, 0.32f), 0.5f);
                        car.transform.localRotation = Quaternion.LookRotation(i + 2 < pts.Count ? new Vector3(pts[i + 2].x - b.x, 0f, pts[i + 2].z - b.z).normalized + Vector3.forward * 1e-4f : car.transform.forward) * Quaternion.Euler(0, AnimalLevel && lead ? 0f : tileSet.carYawOffset, 0);
                        yield return new WaitForSeconds(0.12f);
                        continue;
                    }
                    // engine: accelerate through the first segments, work harder uphill, lift off at the end
                    float climb = (b.y - a.y) / len;
                    float rpm = Mathf.Lerp(2100f, 2700f, Mathf.Clamp01(i / 4f)) + Mathf.Max(0f, climb) * 900f - Mathf.Max(0f, -climb) * 400f;
                    bool lastSeg = i >= pts.Count - 2;
                    if (lead) SfxPlayer.EngineRpm(lastSeg ? 1800f : rpm, lastSeg ? 0.45f : 0.55f + Mathf.Max(0f, climb) * 0.1f);
                    var look = Quaternion.LookRotation((b - a).normalized) * Quaternion.Euler(0, tileSet.carYawOffset, 0);
                    float t = 0f;
                    while (t < 1f)
                    {
                        t += Time.deltaTime * speed / len;
                        car.transform.localPosition = Vector3.Lerp(a, b, Mathf.Clamp01(t));
                        car.transform.localRotation = Quaternion.Slerp(car.transform.localRotation, look, Time.deltaTime * 34f);
                        // road dust kicked up by the wheels, and little exhaust puffs
                        var rear = -(b - a).normalized; rear.y = 0f;
                        var side = Vector3.Cross(Vector3.up, rear) * 0.13f;
                        if (Time.time >= nextDust)
                        {
                            nextDust = Time.time + 0.022f;
                            var w = car.transform.localPosition + rear * 0.22f + Vector3.up * 0.03f;
                            view.EmitFx(w + side, rear + side * 2f, sand, 1, 0.2f, 0.35f, 0.4f, 0.35f, 0.06f);
                            view.EmitFx(w - side, rear - side * 2f, sand, 1, 0.2f, 0.35f, 0.4f, 0.35f, 0.06f);
                        }
                        if (Time.time >= nextSmoke)
                        {
                            nextSmoke = Time.time + 0.06f;
                            view.EmitFx(car.transform.localPosition + rear * 0.3f + side * 0.5f + Vector3.up * 0.1f, rear, new Color(0.78f, 0.79f, 0.82f), 1, 0.11f, 0.3f, 0.45f, 0.35f, 0.02f);
                        }
                        yield return null;
                    }
                }

                // the whole finish block catches the car and flings it up (an elastic kick), then boom
                var start = car.transform.localPosition;
                var lastDir = pts.Count >= 2 ? (pts[pts.Count - 1] - pts[pts.Count - 2]) : Vector3.forward;
                lastDir.y = 0f; if (lastDir.sqrMagnitude < 1e-6f) lastDir = Vector3.forward; lastDir.Normalize();
                var sideAxis = Vector3.Cross(Vector3.up, lastDir).normalized;
                var baseRot = car.transform.localRotation;
                var baseScale = car.transform.localScale;
                var goal = path[path.Count - 1];
                view.KickBegin(goal);

                // 1. brake: the car's nose dips and rocks back elastically
                for (float k = 0f; k < 1f;)
                {
                    k = Mathf.Min(1f, k + Time.deltaTime / 0.24f);
                    float pitch = Mathf.Sin(k * Mathf.PI * 3f) * (1f - k) * 14f;
                    car.transform.localRotation = Quaternion.AngleAxis(pitch, sideAxis) * baseRot;
                    yield return null;
                }
                car.transform.localRotation = baseRot;
                // 2. load: the block sinks under the car's weight, the car squashes with it
                const float sink = 0.09f;
                for (float k = 0f; k < 1f;)
                {
                    k = Mathf.Min(1f, k + Time.deltaTime / 0.18f);
                    float e = k * k;
                    view.KickSet(goal, -sink * e, 0.04f * e);
                    car.transform.localPosition = start + Vector3.down * (sink * e);
                    car.transform.localScale = new Vector3(baseScale.x * (1f + 0.14f * e), baseScale.y * (1f - 0.22f * e), baseScale.z * (1f + 0.14f * e));
                    yield return null;
                }
                // 3. kick: the block springs up past its rest height and wobbles back; the car is thrown clear of the
                //    island in a high arc, tumbling, and only blows up when it hits the ground below
                if (lead) SfxPlayer.EngineRpm(4200f, 0.6f);
                SfxPlayer.Play(Sfx.ToolLand);
                view.SpawnRing(start + Vector3.up * 0.02f, new Color(1f, 1f, 1f, 0.8f), 2.2f, 0.32f);
                view.EmitFx(start + Vector3.up * 0.05f, Vector3.zero, new Color(1f, 0.95f, 0.85f), 12, 0.2f, 1.3f, 0.45f, 0.6f, 0.3f);
                StartCoroutine(GoalBlockSpring(goal, sink));

                // throw: outward from the island (and on along the road), far enough to clear its edge
                var centre = new Vector3((Board.W - 1) * 0.5f, 0f, (Board.H - 1) * 0.5f);
                var away = new Vector3(start.x - centre.x, 0f, start.z - centre.z);
                // lean the throw towards the camera so the fall and the crash are always in view (never behind the island)
                var camFwd = cam ? view.transform.InverseTransformDirection(cam.transform.forward) : new Vector3(1f, 0f, 1f);
                var toCam = new Vector3(-camFwd.x, 0f, -camFwd.z).normalized;
                var throwDir = toCam * 1.2f + (away.sqrMagnitude > 0.01f ? away.normalized : lastDir) * 0.5f + lastDir * 0.3f;
                throwDir.y = 0f; if (throwDir.sqrMagnitude < 1e-4f) throwDir = toCam; throwDir.Normalize();
                float clear = DistanceToLeave(new Vector2(start.x, start.z), new Vector2(throwDir.x, throwDir.z), Board.W, Board.H, 1.4f) + 0.6f;
                const float grav = 15f;
                float floorY = -2.4f;
                // the map is zoomed in now: pick the farthest / deepest landing spot that is still on screen (clear of
                // the top bar and the tool bar), so the crash and the explosion are always seen
                var launchAt = start + Vector3.down * sink;
                float minClear = DistanceToLeave(new Vector2(start.x, start.z), new Vector2(throwDir.x, throwDir.z), Board.W, Board.H, 0.55f) + 0.15f;
                bool landSeen = false;
                foreach (var fy in new[] { -2.4f, -1.7f, -1.1f, -0.6f })
                {
                    for (float c = clear; c >= minClear - 0.001f && !landSeen; c -= 0.2f)
                    {
                        var land = launchAt + throwDir * c; land.y = fy;
                        if (OnScreen(land, 0.08f)) { clear = c; floorY = fy; landSeen = true; }
                    }
                    if (landSeen) break;
                }
                if (!landSeen) { clear = minClear; floorY = -0.6f; }
                float v0 = Mathf.Lerp(5.2f, 7.5f, Mathf.Clamp01((clear - 2f) / 6f));   // longer throws go higher
                float y0 = start.y - sink;
                float tLand = (v0 + Mathf.Sqrt(v0 * v0 + 2f * grav * (y0 - floorY))) / grav;
                float hSpeed = clear / tLand;
                var spinAxis = Vector3.Cross(Vector3.up, throwDir).normalized;
                var twist = Random.Range(-160f, 160f);
                float nextTrail = 0f;
                var launchPos = start + Vector3.down * sink;
                for (float tt = 0f; ; )
                {
                    tt += Time.deltaTime;
                    float tc = Mathf.Min(tt, tLand);
                    var pos = launchPos + throwDir * (hSpeed * tc) + Vector3.up * (v0 * tc - 0.5f * grav * tc * tc);
                    car.transform.localPosition = pos;
                    float k = tc / tLand;
                    // elastic stretch from the kick, then a tumble all the way down
                    float st = 1f + 0.35f * Mathf.Exp(-tc * 9f) * Mathf.Cos(tc * 36f);
                    car.transform.localScale = new Vector3(baseScale.x / Mathf.Sqrt(st), baseScale.y * st, baseScale.z / Mathf.Sqrt(st));
                    car.transform.localRotation = Quaternion.AngleAxis(k * 540f, spinAxis) * Quaternion.AngleAxis(k * twist, Vector3.up) * baseRot;
                    if (Time.time >= nextTrail)
                    {
                        nextTrail = Time.time + 0.035f;
                        var jitter = Random.insideUnitSphere * 0.12f;
                        view.SpawnPoof(pos + jitter, Random.value < 0.7f ? Color.white : new Color(1f, 0.85f, 0.4f), 0.22f + Random.value * 0.12f);
                    }
                    if (tt >= tLand) break;
                    // no landing spot on screen: it blows up in the air on the way down, before it drops out of view
                    if (!landSeen && tc > v0 / grav && !OnScreen(pos, 0.06f)) break;
                    yield return null;
                }
                // crash on the ground below: dust ring + boom
                var landLocal = car.transform.localPosition;
                view.SpawnRing(landLocal + Vector3.up * 0.03f, new Color(1f, 0.95f, 0.85f, 0.85f), 3.2f, 0.45f);
                view.EmitFx(landLocal + Vector3.up * 0.1f, Vector3.zero, new Color(0.9f, 0.86f, 0.8f), 16, 0.35f, 1.6f, 0.7f, 1f, 0.3f);
                Explode(car.transform.position, lead);
                Destroy(car);
            }
        }

        void Explode(Vector3 worldPos, bool sound = true)
        {
            if (sound) { SfxPlayer.LaunchStop(); SfxPlayer.EngineStop(); }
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

        // player zoom (1 = whole map fitted) and pan (world offset of the view centre, on the ground plane)
        float userZoom = 1f, targetZoom = 1f;
        Vector3 pan;
        float lastPinch;
        Vector2 lastMid;
        bool mousePanning;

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
            userZoom = targetZoom = 1f; pan = Vector3.zero; mousePanning = false;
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
                float dist = (b - a).magnitude;
                var mid = (a + b) * 0.5f;
                if (!twisting)
                {
                    twisting = spinning = true; tracking = false;
                    view.ShowHover(null, null, true);
                }
                else
                {
                    Spin(Mathf.DeltaAngle(lastTwist, ang));   // fingers turn counter-clockwise → map follows
                    if (lastPinch > 1f) ZoomTo(userZoom * dist / lastPinch, true);   // pinch
                    PanScreen(lastMid, mid);                                         // both fingers drag
                }
                lastTwist = ang; lastPinch = dist; lastMid = mid;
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
            EaseZoom();
            if (Board == null || ui.AnyOverlayOpen || loading) { tracking = false; if (spinning) EndSpin(); return; }
            if (HandleMouseZoomPan()) return;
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

            HandlePointer();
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
            if (sun) { sun.color = t.sunColor; sun.intensity = t.sunIntensity; sun.shadows = LightShadows.Soft; sun.shadowStrength = SunShadowStrength; }
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
            var sky = Color.Lerp(t.ambientSky, t.backgroundTop, 0.25f);
            var ground = Color.Lerp(t.ambientGround, t.backgroundBottom * 0.6f, 0.3f);
            RenderSettings.ambientSkyColor = sky;
            RenderSettings.ambientEquatorColor = Color.Lerp(sky, ground, 0.5f);
            RenderSettings.ambientGroundColor = ground;
        }

        // ------------------------------------------------------------ camera zoom / pan
        void ZoomTo(float z, bool immediate)
        {
            targetZoom = Mathf.Clamp(z, 1f, Mathf.Max(1f, maxUserZoom));
            if (immediate) { userZoom = targetZoom; FitCamera(); }
        }

        void EaseZoom()
        {
            if (Mathf.Approximately(userZoom, targetZoom)) return;
            userZoom = Mathf.Lerp(userZoom, targetZoom, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
            if (Mathf.Abs(userZoom - targetZoom) < 0.002f) userZoom = targetZoom;
            FitCamera();
        }

        /// <summary>Moves the view so the ground point under 'from' ends up under 'to'.</summary>
        void PanScreen(Vector2 from, Vector2 to)
        {
            if (!cam || Board == null || userZoom <= 1.001f || (to - from).sqrMagnitude < 0.01f) return;
            var plane = new Plane(Vector3.up, view.GetBounds().center);
            Ray r0 = cam.ScreenPointToRay(from), r1 = cam.ScreenPointToRay(to);
            float d0, d1;
            if (!plane.Raycast(r0, out d0) || !plane.Raycast(r1, out d1)) return;
            pan -= r1.GetPoint(d1) - r0.GetPoint(d0);
            FitCamera();
        }

        /// <summary>Desktop / editor: mouse wheel zooms, right or middle drag pans. True while it owns the input.</summary>
        bool HandleMouseZoomPan()
        {
            if (Input.touchCount > 0) return false;
            float wheel = Input.mouseScrollDelta.y;
            if (Mathf.Abs(wheel) > 0.01f && !PointerOverUI()) ZoomTo(targetZoom * Mathf.Pow(1.15f, wheel), false);
            if ((Input.GetMouseButtonDown(1) || Input.GetMouseButtonDown(2)) && !PointerOverUI())
            {
                mousePanning = true; lastMid = Input.mousePosition;
            }
            if (!mousePanning) return false;
            if (Input.GetMouseButton(1) || Input.GetMouseButton(2))
            {
                PanScreen(lastMid, Input.mousePosition);
                lastMid = Input.mousePosition;
                return true;
            }
            mousePanning = false;
            return true;
        }

        // ------------------------------------------------------------ camera
        void FitCamera()
        {
            lastW = Screen.width; lastH = Screen.height;
            if (!cam || Board == null) return;
            cam.orthographic = true;
            cam.transform.rotation = Quaternion.Euler(cameraEuler.x, viewYaw, cameraEuler.z);
            var b = view.GetBounds();
            // fit the playable cells, not the decorative forest ring around them: the map fills the screen and the
            // tiles are bigger to tap on a phone (the ring just runs off the edges)
            var fit = view.GetPlayBounds();
            var center = fit.center;
            var inv = Quaternion.Inverse(cam.transform.rotation);
            float ex = 0f, ey = 0f;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? fit.min.x : fit.max.x, (i & 2) == 0 ? fit.min.y : fit.max.y, (i & 4) == 0 ? fit.min.z : fit.max.z);
                var v = inv * (corner - center);
                ex = Mathf.Max(ex, Mathf.Abs(v.x));
                ey = Mathf.Max(ey, Mathf.Abs(v.y));
            }
            float aspect = (float)Screen.width / Mathf.Max(1, Screen.height);
            float usable = Mathf.Max(0.3f, 1f - topUiFraction - bottomUiFraction);
            float fitSize = Mathf.Max(ey / usable, ex / (aspect * 0.96f));
            float size = Mathf.Max(fitSize / Mathf.Max(0.1f, mapZoom), ex / (aspect * 1.0f));
            // player zoom, and a pan that can't leave the map (none at all when fully zoomed out)
            size /= Mathf.Max(1f, userZoom);
            float room = 1f - 1f / Mathf.Max(1f, userZoom);
            pan.x = Mathf.Clamp(pan.x, -fit.extents.x * room, fit.extents.x * room);
            pan.z = Mathf.Clamp(pan.z, -fit.extents.z * room, fit.extents.z * room);
            pan.y = 0f;
            center += pan;
            cam.orthographicSize = size;
            float vy = bottomUiFraction + usable * 0.5f;   // where the board centre should sit (viewport y)
            float offset = (vy - 0.5f) * 2f * size;
            cam.transform.position = center - cam.transform.forward * 40f - cam.transform.up * offset;
            cam.nearClipPlane = 0.1f; cam.farClipPlane = 120f;
            // the camera sits 40 units back: shadows must reach past the whole map and the floor below it
            QualitySettings.shadowDistance = 40f + b.extents.magnitude + 8f;
            AimSun();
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
