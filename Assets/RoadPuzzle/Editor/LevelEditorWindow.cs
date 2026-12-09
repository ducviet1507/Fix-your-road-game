using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

namespace RoadPuzzle.EditorTools
{
    /// <summary>
    /// Road Puzzle ▸ Level Editor: the game's levels (LevelSet asset) — reorder by dragging, add / duplicate / delete,
    /// edit the settings and cards, paint the map, check it can be solved, and play it.
    /// </summary>
    public class LevelEditorWindow : EditorWindow
    {
        const string AssetPath = "Assets/RoadPuzzle/Resources/Levels/LevelSet.asset";
        const string JsonPath = "Assets/RoadPuzzle/Levels.json";

        static readonly string[] Vehicles = { "", "sedan", "taxi", "police", "van", "ambulance", "boat", "train", "animal" };
        // pattern presets: (menu label, code). Rows are north first; on screen in the game north is up-left.
        static readonly (string label, string code)[] ShapePresets =
        {
            ("1 tile", "1"),
            ("Line/2 — E-W (across)", "2"), ("Line/2 — N-S (along)", "#|#"),
            ("Line/3 — E-W", "3"), ("Line/3 — N-S", "#|#|#"),
            ("Line/4 — E-W", "4"), ("Line/4 — N-S", "#|#|#|#"),
            ("Line/5 — E-W", "5"), ("Line/5 — N-S", "#|#|#|#|#"),
            ("Gap/2 with a gap — E-W", "#.#"), ("Gap/2 with a gap — N-S", "#|.|#"),
            ("Diagonal/2 — NW-SE", "d"), ("Diagonal/2 — NE-SW", ".#|#."),
            ("Diagonal/3 — NW-SE", "d3"), ("Diagonal/3 — NE-SW", "..#|.#.|#.."),
            ("Block/Square 2x2", "sq"), ("Block/2x3 (2 wide)", "2x3"), ("Block/3x2 (3 wide)", "###|###"),
            ("Block/2x4", "2x4"), ("Block/3x3", "3x3"),
            ("Other/Cross (x)", "x"), ("Other/X corners + middle", "xd"), ("Other/4 corners (o)", "o"),
            ("Other/L", "L"), ("Other/T", "T"), ("Other/Zigzag (dd)", "dd"),
        };
        readonly HashSet<int> patternOpen = new HashSet<int>();   // cards whose pattern grid is open
        static readonly string[] PiecePresets = { "1a", "15", "13", "16", "1c", "19", "1b", "1e", "1d", "17", "1f", "1a 1a", "15|15", "15|15|15", "1N", "1E", "1S", "1W", "2a", "25" };

        enum Mode { Select, Paint, Road, Height }

        LevelSet set;
        ReorderableList list;
        int selected = -1;
        Vector2 listScroll, detailScroll;
        Mode mode = Mode.Paint;
        string brush = "1-";
        Vector2Int? cell;                 // selected map cell (Select mode)
        Vector2Int? roadFrom;             // last cell of a road stroke
        bool showTokens;
        float cellSize = 34f;
        string search = "";

        // solver results, per level object
        readonly Dictionary<LevelData, string> results = new Dictionary<LevelData, string>();
        readonly Dictionary<LevelData, bool> solvedOk = new Dictionary<LevelData, bool>();
        readonly Queue<LevelData> solveQueue = new Queue<LevelData>();
        System.Threading.Tasks.Task<string> solveTask;
        LevelData solving;
        bool solveFound;

        [MenuItem("Road Puzzle/Level Editor %#l")]
        public static void Open() => GetWindow<LevelEditorWindow>("Level Editor").Show();

        void OnEnable()
        {
            set = AssetDatabase.LoadAssetAtPath<LevelSet>(AssetPath);
            BuildList();
            EditorApplication.update += Tick;
            Undo.undoRedoPerformed += Repaint;
        }

        void OnDisable()
        {
            EditorApplication.update -= Tick;
            Undo.undoRedoPerformed -= Repaint;
        }

        LevelData Current => set != null && selected >= 0 && selected < set.levels.Count ? set.levels[selected] : null;

        // ------------------------------------------------------------ list
        void BuildList()
        {
            if (set == null) { list = null; return; }
            list = new ReorderableList(set.levels, typeof(LevelData), true, true, false, false);
            list.drawHeaderCallback = r => EditorGUI.LabelField(r, $"Levels ({set.levels.Count}, playable {set.PlayableCount}) — drag to reorder");
            list.elementHeight = 20f;
            list.drawElementCallback = (r, i, active, focused) =>
            {
                var l = set.levels[i];
                bool playable = i < set.PlayableCount;
                var col = GUI.color;
                if (!playable) GUI.color = new Color(1f, 1f, 1f, 0.45f);
                string mark = solvedOk.TryGetValue(l, out var ok) ? (ok ? "✓ " : "✗ ") : solving == l ? "… " : "";
                EditorGUI.LabelField(new Rect(r.x, r.y + 1, r.width - 70, r.height), $"{mark}{i + 1}. {l.title}");
                EditorGUI.LabelField(new Rect(r.xMax - 70, r.y + 1, 70, r.height), l.theme, EditorStyles.miniLabel);
                GUI.color = col;
                if (i == set.PlayableCount - 1 && set.PlayableCount < set.levels.Count)
                    EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 2), new Color(1f, 0.5f, 0.1f));
            };
            list.onSelectCallback = l => { selected = l.index; cell = null; GUI.FocusControl(null); };
            list.onReorderCallbackWithDetails = (l, from, to) =>
            {
                selected = to;
                EditorUtility.SetDirty(set);
                LevelLibrary.Reload();
            };
            if (selected >= set.levels.Count) selected = set.levels.Count - 1;
            if (selected < 0 && set.levels.Count > 0) selected = 0;
            list.index = selected;
        }

        // ------------------------------------------------------------ GUI
        void OnGUI()
        {
            DrawToolbar();
            if (set == null)
            {
                EditorGUILayout.HelpBox("No LevelSet asset yet. The game is using the built-in ClassicLevels.cs.\n" +
                    "Create the asset from the 50 classic levels to edit them here.", MessageType.Info);
                if (GUILayout.Button("Create LevelSet from the classic levels", GUILayout.Height(30))) CreateFromClassic();
                return;
            }
            if (list == null || list.list != set.levels) BuildList();

            EditorGUILayout.BeginHorizontal();
            // left: the list
            EditorGUILayout.BeginVertical(GUILayout.Width(270));
            DrawListPanel();
            EditorGUILayout.EndVertical();
            // right: the selected level
            EditorGUILayout.BeginVertical();
            detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
            if (Current != null) DrawLevel(Current);
            else EditorGUILayout.HelpBox("Select a level.", MessageType.None);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndHorizontal();
        }

        void DrawToolbar()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            EditorGUI.BeginChangeCheck();
            var s = (LevelSet)EditorGUILayout.ObjectField(set, typeof(LevelSet), false, GUILayout.Width(220));
            if (EditorGUI.EndChangeCheck()) { set = s; selected = 0; BuildList(); }
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(set == null))
            {
                if (GUILayout.Button("Check all", EditorStyles.toolbarButton)) foreach (var l in set.levels) Enqueue(l);
                if (GUILayout.Button("Export JSON", EditorStyles.toolbarButton)) ExportJson();
                if (GUILayout.Button("Import JSON", EditorStyles.toolbarButton)) ImportJson();
            }
            if (GUILayout.Button("Reset from classic", EditorStyles.toolbarButton)
                && EditorUtility.DisplayDialog("Reset levels", "Replace every level in the LevelSet with the 50 built-in classic levels?", "Replace", "Cancel"))
                CreateFromClassic();
            EditorGUILayout.EndHorizontal();
        }

        void DrawListPanel()
        {
            EditorGUI.BeginChangeCheck();
            int pc = EditorGUILayout.IntField(new GUIContent("Playable count", "How many levels the game offers (0 = all). Levels after the orange line are kept but not offered."), set.playableCount);
            if (EditorGUI.EndChangeCheck()) { Undo.RecordObject(set, "Playable count"); set.playableCount = Mathf.Max(0, pc); Dirty(); }
            search = EditorGUILayout.TextField("Find", search);
            if (!string.IsNullOrEmpty(search))
            {
                for (int i = 0; i < set.levels.Count; i++)
                    if (set.levels[i].title.ToLower().Contains(search.ToLower()) && GUILayout.Button($"{i + 1}. {set.levels[i].title}", EditorStyles.miniButton))
                    { selected = i; list.index = i; cell = null; }
                EditorGUILayout.Space();
            }
            listScroll = EditorGUILayout.BeginScrollView(listScroll);
            list.DoLayoutList();
            EditorGUILayout.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Add")) AddLevel(NewLevel(), selected + 1);
            using (new EditorGUI.DisabledScope(Current == null))
            {
                if (GUILayout.Button("Duplicate")) { var c = Current.Clone(); c.title += " copy"; AddLevel(c, selected + 1); }
                if (GUILayout.Button("Delete") && EditorUtility.DisplayDialog("Delete level", $"Delete level {selected + 1} '{Current.title}'?", "Delete", "Cancel"))
                {
                    Undo.RecordObject(set, "Delete level");
                    set.levels.RemoveAt(selected);
                    selected = Mathf.Min(selected, set.levels.Count - 1);
                    Dirty(); BuildList();
                }
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(Current == null))
            {
                if (GUILayout.Button("▲ Up") && selected > 0) Move(selected, selected - 1);
                if (GUILayout.Button("▼ Down") && selected < set.levels.Count - 1) Move(selected, selected + 1);
            }
            EditorGUILayout.EndHorizontal();
        }

        void Move(int from, int to)
        {
            Undo.RecordObject(set, "Move level");
            var l = set.levels[from];
            set.levels.RemoveAt(from);
            set.levels.Insert(to, l);
            selected = to;
            Dirty(); BuildList();
        }

        void AddLevel(LevelData l, int at)
        {
            Undo.RecordObject(set, "Add level");
            at = Mathf.Clamp(at, 0, set.levels.Count);
            set.levels.Insert(at, l);
            selected = at;
            Dirty(); BuildList();
        }

        static LevelData NewLevel()
        {
            var l = new LevelData { title = "New Level" };
            l.rows = new List<string>
            {
                "1- 1- 1- 1- 1- 1-",
                "1- 1- 1- 1- 1- 1-",
                "12A 1a _ 1a 1a 18B",
                "1- 1- 1- 1- 1- 1-",
                "1- 1- 1- 1- 1- 1-",
            };
            l.tools.Add(new ToolCount(ToolType.Insert, 1, null, "1a"));
            return l;
        }

        // ------------------------------------------------------------ level details
        void DrawLevel(LevelData l)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Level {selected + 1}", EditorStyles.boldLabel, GUILayout.Width(80));
            if (selected >= set.PlayableCount) EditorGUILayout.LabelField("(not offered: after the playable count)", EditorStyles.miniLabel);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("Check solvable", GUILayout.Width(110))) Enqueue(l);
            if (GUILayout.Button("▶ Play", GUILayout.Width(70))) Play(selected);
            EditorGUILayout.EndHorizontal();
            if (results.TryGetValue(l, out var res))
                EditorGUILayout.HelpBox(res, solvedOk.TryGetValue(l, out var ok) && ok ? MessageType.Info : MessageType.Warning);
            else if (solving == l || solveQueue.Contains(l))
                EditorGUILayout.HelpBox("Solving…", MessageType.None);

            EditorGUI.BeginChangeCheck();
            var title = EditorGUILayout.TextField("Title", l.title);
            var themes = ThemeNames();
            int ti = Mathf.Max(0, System.Array.IndexOf(themes, l.theme));
            ti = EditorGUILayout.Popup("Theme", ti, themes);
            var diff = (Difficulty)EditorGUILayout.EnumPopup("Difficulty", l.difficulty);
            int time = EditorGUILayout.IntField(new GUIContent("Time limit (s)", "0 = default for the difficulty (" + DifficultyInfo.DefaultTime(l.difficulty) + " s)"), l.timeLimit);
            int vi = Mathf.Max(0, System.Array.IndexOf(Vehicles, l.vehicle ?? ""));
            vi = EditorGUILayout.Popup("Vehicle", vi, Vehicles.Select(v => v == "" ? "(default car)" : v).ToArray());
            EditorGUILayout.LabelField("Note (shown at the start)");
            var note = EditorGUILayout.TextArea(l.note ?? "", GUILayout.MinHeight(34));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(set, "Edit level");
                l.title = title; l.theme = themes.Length > 0 ? themes[ti] : l.theme; l.difficulty = diff; l.timeLimit = Mathf.Max(0, time);
                l.vehicle = Vehicles[vi]; l.note = note;
                Dirty();
            }

            // new tools (popup in this level)
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel(new GUIContent("Introduces", "Tools shown with an intro popup in this level"));
            foreach (ToolType t in System.Enum.GetValues(typeof(ToolType)))
            {
                bool on = l.newTools.Contains(t);
                bool now = GUILayout.Toggle(on, t.ToString(), EditorStyles.miniButton);
                if (now != on) { Undo.RecordObject(set, "Introduces"); if (now) l.newTools.Add(t); else l.newTools.Remove(t); Dirty(); }
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6);
            DrawCards(l);
            EditorGUILayout.Space(6);
            DrawMap(l);
        }

        // ------------------------------------------------------------ cards
        void DrawCards(LevelData l)
        {
            EditorGUILayout.LabelField("Cards", EditorStyles.boldLabel);
            for (int i = 0; i < l.tools.Count; i++)
            {
                var tc = l.tools[i];
                EditorGUILayout.BeginHorizontal("box");
                EditorGUI.BeginChangeCheck();
                tc.tool = (ToolType)EditorGUILayout.EnumPopup(tc.tool, GUILayout.Width(80));
                EditorGUILayout.LabelField("uses", GUILayout.Width(32));
                tc.count = Mathf.Max(1, EditorGUILayout.IntField(tc.count, GUILayout.Width(30)));
                if (tc.tool == ToolType.Insert)
                {
                    EditorGUILayout.LabelField(new GUIContent("piece", "Road piece: tokens per row (north first) split by '|', cells by spaces, '.' = gap"), GUILayout.Width(36));
                    tc.piece = EditorGUILayout.TextField(tc.piece ?? "1a", GUILayout.MinWidth(90));
                    int p = EditorGUILayout.Popup(-1, PiecePresets, GUILayout.Width(18));
                    if (p >= 0) tc.piece = PiecePresets[p];
                    if (GUILayout.Button(new GUIContent("⟳", "Turn the piece a quarter turn clockwise (its roads turn too)"), GUILayout.Width(24)))
                        tc.piece = TurnPiece(tc.piece ?? "1a");
                }
                else
                {
                    EditorGUILayout.LabelField(new GUIContent("pattern", "Footprint: a name (1, 2, sq, x, 3x3...) or rows like #.|## (north first)"), GUILayout.Width(46));
                    tc.shape = EditorGUILayout.TextField(string.IsNullOrEmpty(tc.shape) ? "1" : tc.shape, GUILayout.MinWidth(70));
                    int p = EditorGUILayout.Popup(-1, ShapePresets.Select(x => x.label + "   " + x.code).ToArray(), GUILayout.Width(18));
                    if (p >= 0) tc.shape = ShapePresets[p].code;
                    if (GUILayout.Button(new GUIContent("⟳", "Turn the pattern a quarter turn clockwise (seen from above, north up)"), GUILayout.Width(24)))
                        tc.shape = PatternCode(TurnCells(PatternCells(tc.shape)));
                    if (GUILayout.Toggle(patternOpen.Contains(i), new GUIContent("✎", "Draw the pattern on a grid"), "Button", GUILayout.Width(24)) != patternOpen.Contains(i))
                    { if (!patternOpen.Remove(i)) patternOpen.Add(i); }
                }
                bool changed = EditorGUI.EndChangeCheck();
                DrawCardPreview(tc);
                bool up = GUILayout.Button("▲", GUILayout.Width(22)) && i > 0;
                bool del = GUILayout.Button("✕", GUILayout.Width(22));
                EditorGUILayout.EndHorizontal();
                if (tc.tool != ToolType.Insert && patternOpen.Contains(i))
                {
                    // draw the pattern: click cells to add / remove them (north up)
                    var cells = PatternCells(tc.shape);
                    const int N = 5; const float cs = 18f;
                    EditorGUILayout.BeginHorizontal();
                    GUILayout.Space(120);
                    var gr = GUILayoutUtility.GetRect(N * cs, N * cs, GUILayout.ExpandWidth(false));
                    EditorGUILayout.LabelField("N ↑ (top)  — click to toggle", EditorStyles.miniLabel);
                    EditorGUILayout.EndHorizontal();
                    // centre the drawn pattern in the 5x5 grid
                    int minX = cells.Count > 0 ? cells.Min(c => c.x) : 0, minY = cells.Count > 0 ? cells.Min(c => c.y) : 0;
                    int wdt = cells.Count > 0 ? cells.Max(c => c.x) - minX + 1 : 1, hgt = cells.Count > 0 ? cells.Max(c => c.y) - minY + 1 : 1;
                    var off = new Vector2Int((N - wdt) / 2 - minX, (N - hgt) / 2 - minY);
                    for (int gx = 0; gx < N; gx++)
                        for (int gy = 0; gy < N; gy++)
                        {
                            var rr = new Rect(gr.x + gx * cs, gr.y + gy * cs, cs - 2, cs - 2);
                            bool on = cells.Contains(new Vector2Int(gx, gy) - off);
                            EditorGUI.DrawRect(rr, on ? ToolInfo.Color(tc.tool) : new Color(0.25f, 0.25f, 0.25f));
                            if (Event.current.type == EventType.MouseDown && rr.Contains(Event.current.mousePosition))
                            {
                                var q = new Vector2Int(gx, gy) - off;
                                if (on) { if (cells.Count > 1) cells.Remove(q); } else cells.Add(q);
                                tc.shape = PatternCode(cells);
                                changed = true;
                                Event.current.Use();
                            }
                        }
                }
                if (changed) { Undo.RecordObject(set, "Edit card"); l.tools[i] = tc; Dirty(); }
                if (up) { Undo.RecordObject(set, "Move card"); l.tools.RemoveAt(i); l.tools.Insert(i - 1, tc); Dirty(); break; }
                if (del) { Undo.RecordObject(set, "Delete card"); l.tools.RemoveAt(i); Dirty(); break; }
            }
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ Road piece")) { Undo.RecordObject(set, "Add card"); l.tools.Add(new ToolCount(ToolType.Insert, 1, null, "1a")); Dirty(); }
            if (GUILayout.Button("+ Bomb")) { Undo.RecordObject(set, "Add card"); l.tools.Add(new ToolCount(ToolType.Destroy, 1, "1")); Dirty(); }
            if (GUILayout.Button("+ Copy")) { Undo.RecordObject(set, "Add card"); l.tools.Add(new ToolCount(ToolType.Copy, 1, "1")); Dirty(); }
            if (GUILayout.Button("+ Other")) { Undo.RecordObject(set, "Add card"); l.tools.Add(new ToolCount(ToolType.Rotate, 1, "1")); Dirty(); }
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>A pattern's cells as (column, row) with row growing to the south.</summary>
        static HashSet<Vector2Int> PatternCells(string code)
        {
            var set = new HashSet<Vector2Int>();
            try { foreach (var o in Shapes.Parse(string.IsNullOrEmpty(code) ? "1" : code)) set.Add(new Vector2Int(o.x, -o.y)); }
            catch { set.Add(Vector2Int.zero); }
            return set;
        }

        /// <summary>Rows code ("#.|##", north first) for a set of (column, row) cells; plain lines get their short names.</summary>
        static string PatternCode(HashSet<Vector2Int> cells)
        {
            if (cells.Count == 0) return "1";
            int minX = cells.Min(c => c.x), maxX = cells.Max(c => c.x), minY = cells.Min(c => c.y), maxY = cells.Max(c => c.y);
            var rows = new List<string>();
            for (int y = minY; y <= maxY; y++)
            {
                var sb = new System.Text.StringBuilder();
                for (int x = minX; x <= maxX; x++) sb.Append(cells.Contains(new Vector2Int(x, y)) ? '#' : '.');
                rows.Add(sb.ToString());
            }
            string code = string.Join("|", rows);
            switch (code) { case "#": return "1"; case "##": return "2"; case "###": return "3"; case "####": return "4"; case "#####": return "5"; case "##|##": return "sq"; }
            return code;
        }

        /// <summary>A quarter turn clockwise seen from above (north → east).</summary>
        static HashSet<Vector2Int> TurnCells(HashSet<Vector2Int> cells) => new HashSet<Vector2Int>(cells.Select(c => new Vector2Int(-c.y, c.x)));

        /// <summary>Turns an Insert piece a quarter turn clockwise: cell positions and each cell's road / ramp.</summary>
        static string TurnPiece(string piece)
        {
            var lines = piece.Split('|');
            var cells = new Dictionary<Vector2Int, string>();
            for (int r = 0; r < lines.Length; r++)
            {
                var toks = lines[r].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                for (int x = 0; x < toks.Length; x++) if (toks[x] != ".") cells[new Vector2Int(-r, x)] = TurnToken(toks[x]);   // (x, r) → (-r, x)
            }
            if (cells.Count == 0) return piece;
            int minX = cells.Keys.Min(c => c.x), maxX = cells.Keys.Max(c => c.x), minY = cells.Keys.Min(c => c.y), maxY = cells.Keys.Max(c => c.y);
            var rows = new List<string>();
            for (int y = minY; y <= maxY; y++)
            {
                var toks = new List<string>();
                for (int x = minX; x <= maxX; x++) toks.Add(cells.TryGetValue(new Vector2Int(x, y), out var t) ? t : ".");
                rows.Add(string.Join(" ", toks));
            }
            return string.Join("|", rows);
        }

        static string TurnToken(string tok)
        {
            var t = Tok.Parse(tok);
            if (t.h < 0) return tok;
            if (t.IsRamp) t.road = "NESW"[("NESW".IndexOf(t.road) + 1) % 4];
            else { int m = t.Mask; t.Mask = ((m << 1) | (m >> 3)) & 15; }   // N→E, E→S, S→W, W→N
            return t.Build();
        }

        /// <summary>The card's footprint (or road piece) as a little grid, north up.</summary>
        void DrawCardPreview(ToolCount tc)
        {
            const float s = 11f;
            var cells = new Dictionary<Vector2Int, string>();
            try
            {
                if (tc.tool == ToolType.Insert)
                {
                    var lines = (tc.piece ?? "").Split('|');
                    for (int r = 0; r < lines.Length; r++)
                    {
                        var toks = lines[r].Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
                        for (int x = 0; x < toks.Length; x++) if (toks[x] != ".") cells[new Vector2Int(x, r)] = toks[x];
                    }
                }
                else
                {
                    foreach (var o in Shapes.Parse(string.IsNullOrEmpty(tc.shape) ? "1" : tc.shape)) cells[new Vector2Int(o.x, -o.y)] = null;
                }
            }
            catch { }
            int minX = 0, minY = 0, maxX = 0, maxY = 0;
            if (cells.Count > 0)
            {
                minX = cells.Keys.Min(p => p.x); maxX = cells.Keys.Max(p => p.x);
                minY = cells.Keys.Min(p => p.y); maxY = cells.Keys.Max(p => p.y);
            }
            var r0 = GUILayoutUtility.GetRect(Mathf.Max(5, maxX - minX + 1) * s, Mathf.Max(1, maxY - minY + 1) * s, GUILayout.ExpandWidth(false));
            foreach (var kv in cells)
            {
                var rr = new Rect(r0.x + (kv.Key.x - minX) * s, r0.y + (kv.Key.y - minY) * s, s - 1, s - 1);
                if (kv.Value != null) DrawCell(rr, kv.Value, false, false);
                else EditorGUI.DrawRect(rr, ToolInfo.Color(tc.tool));
            }
        }

        // ------------------------------------------------------------ map
        void DrawMap(LevelData l)
        {
            var grid = ToGrid(l.rows);
            int h = grid.Count, w = h > 0 ? grid[0].Count : 0;

            EditorGUILayout.LabelField($"Map {w} × {h}   (top = north = up-left on screen in the game; N=1 E=2 S=4 W=8)", EditorStyles.boldLabel);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("+ row top")) EditMap(l, g => g.Insert(0, Filled(w)));
            if (GUILayout.Button("+ row bottom")) EditMap(l, g => g.Add(Filled(w)));
            if (GUILayout.Button("+ col left")) EditMap(l, g => { foreach (var r in g) r.Insert(0, "1-"); });
            if (GUILayout.Button("+ col right")) EditMap(l, g => { foreach (var r in g) r.Add("1-"); });
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("− row top") && h > 1) EditMap(l, g => g.RemoveAt(0));
            if (GUILayout.Button("− row bottom") && h > 1) EditMap(l, g => g.RemoveAt(g.Count - 1));
            if (GUILayout.Button("− col left") && w > 1) EditMap(l, g => { foreach (var r in g) r.RemoveAt(0); });
            if (GUILayout.Button("− col right") && w > 1) EditMap(l, g => { foreach (var r in g) r.RemoveAt(r.Count - 1); });
            EditorGUILayout.EndHorizontal();

            // tools
            EditorGUILayout.Space(4);
            mode = (Mode)GUILayout.Toolbar((int)mode, new[] { "Select", "Paint", "Road", "Height" });
            switch (mode)
            {
                case Mode.Select: EditorGUILayout.HelpBox("Click a cell to edit it below.", MessageType.None); break;
                case Mode.Paint: EditorGUILayout.HelpBox("Left click / drag: paint the brush. Right click: pick a cell's token as the brush.", MessageType.None); break;
                case Mode.Road: EditorGUILayout.HelpBox("Drag across cells to join them with road. Right-drag (or Shift-drag) to cut road. Right click a cell to clear its road.", MessageType.None); break;
                case Mode.Height: EditorGUILayout.HelpBox("Left click: one level higher (empty → water → 1 → 2 → 3). Right click: lower.", MessageType.None); break;
            }
            if (mode == Mode.Paint)
            {
                EditorGUILayout.BeginHorizontal();
                brush = EditorGUILayout.TextField("Brush token", brush);
                var br = GUILayoutUtility.GetRect(28, 28, GUILayout.ExpandWidth(false));
                DrawCell(br, brush, false, false);
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.BeginHorizontal();
                foreach (var b in new[] { ("Grass", "1-"), ("Hill 2", "2-"), ("Hill 3", "3-"), ("Water", "0-"), ("Gap", "_"), ("Rock", "1-O"), ("House", "1-H"), ("Lock", "1-L"), ("Road E-W", "1a"), ("Road N-S", "15") })
                    if (GUILayout.Toggle(brush == b.Item2, b.Item1, EditorStyles.miniButton)) brush = b.Item2;
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.BeginHorizontal();
            showTokens = EditorGUILayout.ToggleLeft("Show tokens", showTokens, GUILayout.Width(100));
            cellSize = EditorGUILayout.Slider("Cell size", cellSize, 20f, 60f);
            EditorGUILayout.EndHorizontal();

            // grid
            var area = GUILayoutUtility.GetRect(w * cellSize + 2, h * cellSize + 2, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(area, new Color(0.1f, 0.1f, 0.1f));
            for (int r = 0; r < h; r++)
                for (int x = 0; x < w; x++)
                {
                    var rr = new Rect(area.x + 1 + x * cellSize, area.y + 1 + r * cellSize, cellSize - 1, cellSize - 1);
                    DrawCell(rr, grid[r][x], cell.HasValue && cell.Value == new Vector2Int(x, r), showTokens);
                }
            HandleGridInput(l, area, w, h);

            // selected cell
            if (mode == Mode.Select && cell.HasValue && cell.Value.y < h && cell.Value.x < w) DrawCellInspector(l, cell.Value);

            // raw rows
            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("Rows (raw, north first)", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var raw = EditorGUILayout.TextArea(string.Join("\n", l.rows), GUILayout.MinHeight(h * 15 + 10));
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(set, "Edit rows");
                l.rows = raw.Split('\n').Select(s => s.TrimEnd('\r')).Where(s => s.Trim().Length > 0).ToList();
                Dirty();
            }
            string err = Problem(l);
            if (err != null) EditorGUILayout.HelpBox(err, MessageType.Error);
        }

        void HandleGridInput(LevelData l, Rect area, int w, int h)
        {
            var e = Event.current;
            if (!area.Contains(e.mousePosition)) { if (e.type == EventType.MouseUp) roadFrom = null; return; }
            if (e.type != EventType.MouseDown && e.type != EventType.MouseDrag && e.type != EventType.MouseUp) return;
            int x = Mathf.FloorToInt((e.mousePosition.x - area.x - 1) / cellSize);
            int r = Mathf.FloorToInt((e.mousePosition.y - area.y - 1) / cellSize);
            if (x < 0 || r < 0 || x >= w || r >= h) return;
            var p = new Vector2Int(x, r);
            bool right = e.button == 1;
            if (e.type == EventType.MouseUp) { roadFrom = null; e.Use(); return; }

            switch (mode)
            {
                case Mode.Select:
                    if (e.type == EventType.MouseDown) { cell = p; GUI.FocusControl(null); }
                    break;
                case Mode.Paint:
                    if (right) { if (e.type == EventType.MouseDown) brush = ToGrid(l.rows)[r][x]; }
                    else SetToken(l, p, brush);
                    break;
                case Mode.Height:
                    if (e.type == EventType.MouseDown)
                    {
                        var t = Tok.Parse(ToGrid(l.rows)[r][x]);
                        t.h = Mathf.Clamp(t.h + (right ? -1 : 1), -1, 3);
                        if (t.h <= 0) { t.road = '-'; t.flags = ""; }
                        SetToken(l, p, t.Build());
                    }
                    break;
                case Mode.Road:
                    bool cut = right || e.shift;
                    if (e.type == EventType.MouseDown)
                    {
                        roadFrom = p;
                        if (right) { var t = Tok.Parse(ToGrid(l.rows)[r][x]); if (!t.IsRamp) { ClearLinks(l, p); } }
                    }
                    else if (roadFrom.HasValue && roadFrom.Value != p)
                    {
                        var a = roadFrom.Value;
                        if (Mathf.Abs(a.x - p.x) + Mathf.Abs(a.y - p.y) == 1) Link(l, a, p, !cut);
                        roadFrom = p;
                    }
                    break;
            }
            e.Use();
            Repaint();
        }

        /// <summary>Join (or cut) the road between two neighbouring cells (row index r grows to the south).</summary>
        void Link(LevelData l, Vector2Int a, Vector2Int b, bool on)
        {
            var g = ToGrid(l.rows);
            var ta = Tok.Parse(g[a.y][a.x]); var tb = Tok.Parse(g[b.y][b.x]);
            if (ta.h <= 0 || tb.h <= 0 || ta.IsRamp || tb.IsRamp) return;
            int dirAB = b.y < a.y ? 1 : b.x > a.x ? 2 : b.y > a.y ? 4 : 8;   // N E S W from a to b
            int dirBA = dirAB == 1 ? 4 : dirAB == 2 ? 8 : dirAB == 4 ? 1 : 2;
            ta.Mask = on ? ta.Mask | dirAB : ta.Mask & ~dirAB;
            tb.Mask = on ? tb.Mask | dirBA : tb.Mask & ~dirBA;
            Undo.RecordObject(set, "Road");
            g[a.y][a.x] = ta.Build(); g[b.y][b.x] = tb.Build();
            l.rows = FromGrid(g);
            Dirty();
        }

        void ClearLinks(LevelData l, Vector2Int p)
        {
            var g = ToGrid(l.rows);
            var t = Tok.Parse(g[p.y][p.x]);
            int m = t.Mask;
            var d = new[] { new Vector2Int(0, -1), new Vector2Int(1, 0), new Vector2Int(0, 1), new Vector2Int(-1, 0) };
            for (int i = 0; i < 4; i++)
                if ((m & (1 << i)) != 0)
                {
                    var q = p + d[i];
                    if (q.y >= 0 && q.y < g.Count && q.x >= 0 && q.x < g[0].Count) Link(l, p, q, false);
                }
            g = ToGrid(l.rows);
            t = Tok.Parse(g[p.y][p.x]); t.Mask = 0;
            g[p.y][p.x] = t.Build(); l.rows = FromGrid(g); Dirty();
        }

        void DrawCellInspector(LevelData l, Vector2Int p)
        {
            var g = ToGrid(l.rows);
            var tok = g[p.y][p.x];
            var t = Tok.Parse(tok);
            EditorGUILayout.Space(4);
            EditorGUILayout.BeginVertical("box");
            EditorGUILayout.LabelField($"Cell x {p.x}, row {p.y} (game y {g.Count - 1 - p.y})", EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var tokNew = EditorGUILayout.TextField("Token", tok);
            int hi = EditorGUILayout.Popup("Ground", t.h + 1, new[] { "Gap (no tile)", "Water", "Height 1", "Height 2", "Height 3" }) - 1;
            int rampI = EditorGUILayout.Popup("Ramp (uphill side)", t.IsRamp ? "NESW".IndexOf(t.road) + 1 : 0, new[] { "No ramp", "N", "E", "S", "W" });
            int mask = t.IsRamp ? 0 : t.Mask;
            if (!t.IsRamp)
            {
                EditorGUILayout.BeginHorizontal();
                EditorGUILayout.PrefixLabel("Road to");
                for (int i = 0; i < 4; i++)
                    if (GUILayout.Toggle((mask & (1 << i)) != 0, "NESW"[i].ToString(), EditorStyles.miniButton, GUILayout.Width(30)) != ((mask & (1 << i)) != 0)) mask ^= 1 << i;
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.PrefixLabel("Flags");
            string flags = t.flags;
            foreach (var f in new[] { ('A', "Start"), ('B', "Goal"), ('O', "Rock"), ('H', "House"), ('L', "Locked"), ('X', "Crossing"), ('I', "Ice"), ('S', "Star"), ('Z', "Animal") })
            {
                bool on = Tok.HasFlag(flags, f.Item1);
                if (GUILayout.Toggle(on, f.Item2, EditorStyles.miniButton) != on) flags = Tok.ToggleFlag(flags, f.Item1);
            }
            EditorGUILayout.EndHorizontal();
            flags = EditorGUILayout.TextField(new GUIContent("Flags (raw)", "A/B + digit = vehicle, G# gate, K# link, Q# seesaw, P# overpass, T# tunnel, H1/H2 town/barn, >N one-way"), flags);
            if (EditorGUI.EndChangeCheck())
            {
                string result;
                if (tokNew != tok) result = tokNew.Trim();
                else
                {
                    t.h = hi;
                    if (t.h <= 0) { t.road = '-'; t.flags = t.h < 0 ? "" : flags; }
                    else
                    {
                        if (rampI > 0) t.road = "NESW"[rampI - 1];
                        else { t.road = '-'; t.Mask = mask; }
                        t.flags = flags;
                    }
                    result = t.Build();
                }
                SetToken(l, p, result);
            }
            EditorGUILayout.EndVertical();
        }

        void SetToken(LevelData l, Vector2Int p, string token)
        {
            if (string.IsNullOrWhiteSpace(token)) return;
            var g = ToGrid(l.rows);
            if (g[p.y][p.x] == token) return;
            Undo.RecordObject(set, "Paint");
            g[p.y][p.x] = token.Trim();
            l.rows = FromGrid(g);
            Dirty();
        }

        void EditMap(LevelData l, System.Action<List<List<string>>> f)
        {
            var g = ToGrid(l.rows);
            if (g.Count == 0) g.Add(Filled(5));
            Undo.RecordObject(set, "Resize map");
            f(g);
            l.rows = FromGrid(g);
            cell = null;
            Dirty();
        }

        static List<string> Filled(int w) => Enumerable.Repeat("1-", Mathf.Max(1, w)).ToList();

        static List<List<string>> ToGrid(List<string> rows) =>
            rows.Select(r => r.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries).ToList()).ToList();

        static List<string> FromGrid(List<List<string>> g)
        {
            // columns padded so the raw rows line up
            int w = g.Count > 0 ? g.Max(r => r.Count) : 0;
            var widths = new int[w];
            foreach (var r in g) for (int x = 0; x < r.Count; x++) widths[x] = Mathf.Max(widths[x], r[x].Length);
            return g.Select(r => string.Join(" ", r.Select((t, x) => x < r.Count - 1 ? t.PadRight(widths[x]) : t))).ToList();
        }

        static string Problem(LevelData l)
        {
            if (l.rows.Count == 0) return "The map has no rows.";
            try
            {
                var b = Board.Parse(l.rows.ToArray());
                bool start = false, goal = false;
                for (int x = 0; x < b.W; x++) for (int y = 0; y < b.H; y++) { start |= b[new Vector2Int(x, y)].isStart; goal |= b[new Vector2Int(x, y)].isGoal; }
                if (!start) return "No start (flag A).";
                if (!goal) return "No goal (flag B).";
                foreach (var tc in l.tools) Card.From(tc);
            }
            catch (System.Exception ex) { return ex.Message; }
            return null;
        }

        // ------------------------------------------------------------ cell drawing
        static GUIStyle labelStyle, tokenStyle;

        static void DrawCell(Rect r, string token, bool selected, bool showToken)
        {
            if (labelStyle == null)
            {
                labelStyle = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
                tokenStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.LowerRight, normal = { textColor = new Color(1, 1, 1, 0.85f) } };
            }
            var t = Tok.Parse(token);
            Color bg = t.h < 0 ? new Color(0.2f, 0.2f, 0.2f) : t.h == 0 ? new Color(0.36f, 0.62f, 0.9f)
                : t.h == 1 ? new Color(0.46f, 0.74f, 0.36f) : t.h == 2 ? new Color(0.37f, 0.6f, 0.29f) : new Color(0.29f, 0.47f, 0.23f);
            EditorGUI.DrawRect(r, bg);
            if (t.h < 0) { var c = r.center; EditorGUI.DrawRect(new Rect(c.x - r.width * 0.3f, c.y - 1, r.width * 0.6f, 2), new Color(0.35f, 0.35f, 0.35f)); }

            var road = new Color(0.27f, 0.28f, 0.32f);
            float rw = r.width * 0.3f;
            var ctr = new Rect(r.center.x - rw / 2, r.center.y - rw / 2, rw, rw);
            if (t.IsRamp)
            {
                bool ns = t.road == 'N' || t.road == 'S';
                EditorGUI.DrawRect(ns ? new Rect(ctr.x, r.y, rw, r.height) : new Rect(r.x, ctr.y, r.width, rw), new Color(0.55f, 0.45f, 0.3f));
                GUI.Label(r, t.road == 'N' ? "▲" : t.road == 'E' ? "▶" : t.road == 'S' ? "▼" : "◀", labelStyle);
            }
            else if (t.Mask != 0 && t.h > 0)
            {
                EditorGUI.DrawRect(ctr, road);
                if ((t.Mask & 1) != 0) EditorGUI.DrawRect(new Rect(ctr.x, r.y, rw, ctr.y - r.y), road);
                if ((t.Mask & 4) != 0) EditorGUI.DrawRect(new Rect(ctr.x, ctr.yMax, rw, r.yMax - ctr.yMax), road);
                if ((t.Mask & 2) != 0) EditorGUI.DrawRect(new Rect(ctr.xMax, ctr.y, r.xMax - ctr.xMax, rw), road);
                if ((t.Mask & 8) != 0) EditorGUI.DrawRect(new Rect(r.x, ctr.y, ctr.x - r.x, rw), road);
            }
            string mark = null; Color mc = Color.clear;
            if (Tok.HasFlag(t.flags, 'A')) { mark = "A"; mc = new Color(0.2f, 0.75f, 0.3f); }
            else if (Tok.HasFlag(t.flags, 'B')) { mark = "B"; mc = new Color(0.9f, 0.25f, 0.25f); }
            else if (Tok.HasFlag(t.flags, 'O')) { mark = "●"; mc = new Color(0.55f, 0.55f, 0.58f); }
            else if (Tok.HasFlag(t.flags, 'H')) { mark = "⌂"; mc = new Color(0.85f, 0.45f, 0.25f); }
            else if (Tok.HasFlag(t.flags, 'L')) { mark = "L"; mc = new Color(0.45f, 0.4f, 0.35f); }
            else if (t.flags.Length > 0) { mark = t.flags; mc = new Color(0.3f, 0.3f, 0.6f); }
            if (mark != null && r.width >= 10)
            {
                var m = new Rect(r.center.x - r.width * 0.22f, r.center.y - r.height * 0.22f, r.width * 0.44f, r.height * 0.44f);
                EditorGUI.DrawRect(m, mc);
                if (r.width >= 18) GUI.Label(m, mark, labelStyle);
            }
            if (t.h > 1 && r.width >= 18) GUI.Label(new Rect(r.x + 2, r.y, 14, 14), t.h.ToString(), EditorStyles.miniBoldLabel);
            if (showToken && r.width >= 24) GUI.Label(r, token, tokenStyle);
            if (selected)
            {
                var y = Color.yellow;
                EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 2), y); EditorGUI.DrawRect(new Rect(r.x, r.yMax - 2, r.width, 2), y);
                EditorGUI.DrawRect(new Rect(r.x, r.y, 2, r.height), y); EditorGUI.DrawRect(new Rect(r.xMax - 2, r.y, 2, r.height), y);
            }
        }

        /// <summary>A cell token split up: height digit, road char ('-', hex mask or ramp N/E/S/W), flags.</summary>
        struct Tok
        {
            public int h; public char road; public string flags;

            public bool IsRamp => "NESW".IndexOf(road) >= 0;
            public int Mask
            {
                get { if (road == '-' || IsRamp) return 0; try { return System.Convert.ToInt32(road.ToString(), 16); } catch { return 0; } }
                set { road = value == 0 ? '-' : value.ToString("x")[0]; }
            }

            public static Tok Parse(string s)
            {
                if (string.IsNullOrEmpty(s) || s == "_" || s == ".") return new Tok { h = -1, road = '-', flags = "" };
                int h = Mathf.Clamp(s[0] - '0', 0, 9);
                return new Tok { h = h, road = s.Length > 1 ? s[1] : '-', flags = s.Length > 2 ? s.Substring(2) : "" };
            }

            public string Build() => h < 0 ? "_" : $"{h}{(h == 0 ? '-' : road)}{flags}";

            public static bool HasFlag(string flags, char f)
            {
                for (int i = 0; i < flags.Length; i++)
                    if (flags[i] == f && (i == 0 || flags[i - 1] != '>')) return true;
                return false;
            }

            public static string ToggleFlag(string flags, char f)
            {
                if (!HasFlag(flags, f)) return flags + f;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < flags.Length; i++)
                {
                    if (flags[i] == f && (i == 0 || flags[i - 1] != '>'))
                    {
                        while (i + 1 < flags.Length && char.IsDigit(flags[i + 1])) i++;   // its number goes with it
                        continue;
                    }
                    sb.Append(flags[i]);
                }
                return sb.ToString();
            }
        }

        // ------------------------------------------------------------ themes
        static string[] themeNames;
        static string[] ThemeNames()
        {
            if (themeNames == null)
                themeNames = AssetDatabase.FindAssets("t:MapTheme")
                    .Select(g => AssetDatabase.LoadAssetAtPath<MapTheme>(AssetDatabase.GUIDToAssetPath(g)))
                    .Where(t => t != null).Select(t => t.displayName).Distinct().OrderBy(n => n).ToArray();
            return themeNames;
        }

        // ------------------------------------------------------------ solving
        void Enqueue(LevelData l)
        {
            if (l == null || solving == l || solveQueue.Contains(l)) return;
            results.Remove(l); solvedOk.Remove(l);
            solveQueue.Enqueue(l);
        }

        void Tick()
        {
            if (solveTask != null)
            {
                if (!solveTask.IsCompleted) return;
                string r = solveTask.IsFaulted ? "Error: " + solveTask.Exception?.GetBaseException().Message : solveTask.Result;
                if (solving != null) { results[solving] = r; solvedOk[solving] = solveFound; }
                solveTask = null; solving = null;
                Repaint();
            }
            if (solveQueue.Count == 0) return;
            var l = solveQueue.Dequeue();
            string problem = Problem(l);
            if (problem != null) { results[l] = problem; solvedOk[l] = false; Repaint(); return; }
            var board = Board.Parse(l.rows.ToArray());
            var cards = l.tools.Select(Card.From).ToList();
            solving = l; solveFound = false;
            solveTask = System.Threading.Tasks.Task.Run(() =>
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                List<SolveMove> moves = null;
                foreach (int beam in new[] { 60, 250, 800 })
                {
                    moves = AutoSolver.Solve(board, cards.ConvertAll(c => c.Clone()), beam, () => false);
                    if (moves != null) break;
                }
                if (moves == null) moves = AutoSolver.SolveExact(board, cards.ConvertAll(c => c.Clone()), () => sw.ElapsedMilliseconds > 20000);
                int total = cards.Sum(c => c.uses);
                if (moves == null) return $"No solution found ({sw.ElapsedMilliseconds} ms).";
                solveFound = true;
                return $"Solvable: {moves.Count} of {total} card uses ({sw.ElapsedMilliseconds} ms)\n" + string.Join("\n", moves.Select(m => m.ToString()));
            });
            Repaint();
        }

        // ------------------------------------------------------------ play
        void Play(int index)
        {
            AssetDatabase.SaveAssets();
            LevelLibrary.Reload();
            if (index >= set.PlayableCount)
            {
                EditorUtility.DisplayDialog("Play level", "This level is after the playable count, the game doesn't offer it. Raise the playable count first.", "OK");
                return;
            }
            SessionState.SetInt("RoadPuzzle.TestLevel", index);
            if (EditorApplication.isPlaying) EditorApplication.isPlaying = false;
            EditorApplication.delayCall += () => EditorApplication.isPlaying = true;
        }

        // ------------------------------------------------------------ assets / json
        void Dirty()
        {
            EditorUtility.SetDirty(set);
            LevelLibrary.Reload();
            Repaint();
        }

        void CreateFromClassic()
        {
            if (set == null)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
                set = CreateInstance<LevelSet>();
                AssetDatabase.CreateAsset(set, AssetPath);
            }
            Undo.RecordObject(set, "Reset levels");
            set.levels = LevelLibrary.ClassicDefs.Select(LevelData.FromDef).ToList();
            set.playableCount = LevelLibrary.DemoLevelCount;
            results.Clear(); solvedOk.Clear();
            selected = 0;
            Dirty();
            AssetDatabase.SaveAssets();
            BuildList();
        }

        [System.Serializable]
        class JsonLevels { public int playableCount; public List<LevelData> levels; }

        void ExportJson()
        {
            var path = EditorUtility.SaveFilePanel("Export levels", Path.GetDirectoryName(JsonPath), Path.GetFileName(JsonPath), "json");
            if (string.IsNullOrEmpty(path)) return;
            File.WriteAllText(path, JsonUtility.ToJson(new JsonLevels { playableCount = set.playableCount, levels = set.levels }, true));
            AssetDatabase.Refresh();
            ShowNotification(new GUIContent("Exported " + set.levels.Count + " levels"));
        }

        void ImportJson()
        {
            var path = EditorUtility.OpenFilePanel("Import levels", Path.GetDirectoryName(JsonPath), "json");
            if (string.IsNullOrEmpty(path)) return;
            var data = JsonUtility.FromJson<JsonLevels>(File.ReadAllText(path));
            if (data == null || data.levels == null) { EditorUtility.DisplayDialog("Import", "No levels in that file.", "OK"); return; }
            Undo.RecordObject(set, "Import levels");
            set.levels = data.levels;
            set.playableCount = data.playableCount;
            results.Clear(); solvedOk.Clear();
            selected = 0;
            Dirty(); BuildList();
        }
    }
}
