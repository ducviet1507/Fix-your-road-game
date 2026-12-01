#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace RoadPuzzle.EditorTools
{
    /// <summary>
    /// Tools > Player Prefs (Ctrl+Shift+P): lists every PlayerPrefs key the editor has saved for this project
    /// (read from the Windows registry), with inline edit / delete / add.
    /// </summary>
    public class PlayerPrefsWindow : EditorWindow
    {
        enum Kind { Int, Float, String }

        class Entry
        {
            public string key;
            public Kind kind;
            public string value;   // edited text
            public string saved;   // value as stored
        }

        readonly List<Entry> entries = new List<Entry>();
        Vector2 scroll;
        string filter = "";
        string newKey = "";
        string newValue = "";
        Kind newKind = Kind.Int;
        string status = "";

        [MenuItem("Tools/Player Prefs %#p")]
        public static void Open()
        {
            var w = GetWindow<PlayerPrefsWindow>("Player Prefs");
            w.minSize = new Vector2(420f, 260f);
            w.Reload();
        }

        void OnEnable() => Reload();
        void OnFocus() => Reload();

        string RegistryPath => "Software\\Unity\\UnityEditor\\" + PlayerSettings.companyName + "\\" + PlayerSettings.productName;

        void Reload()
        {
            entries.Clear();
            status = "";
#if UNITY_EDITOR_WIN
            try
            {
                using (var rk = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RegistryPath))
                {
                    if (rk == null) { status = "No PlayerPrefs saved yet."; return; }
                    foreach (var raw in rk.GetValueNames())
                    {
                        // registry names carry a hash suffix: "Key_h1234567"
                        int h = raw.LastIndexOf("_h");
                        string key = h > 0 ? raw.Substring(0, h) : raw;
                        if (key.StartsWith("unity.") || key.StartsWith("unity_connect.") || key.StartsWith("UnityGraphicsQuality")) continue;
                        object v = rk.GetValue(raw);
                        var e = new Entry { key = key };
                        if (v is byte[])
                        {
                            e.kind = Kind.String;
                            e.saved = PlayerPrefs.GetString(key, "");
                        }
                        else if (PlayerPrefs.GetInt(key, int.MinValue) == int.MinValue && PlayerPrefs.GetInt(key, int.MaxValue) == int.MaxValue)
                        {
                            e.kind = Kind.Float;
                            e.saved = PlayerPrefs.GetFloat(key).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
                        }
                        else
                        {
                            e.kind = Kind.Int;
                            e.saved = PlayerPrefs.GetInt(key).ToString();
                        }
                        e.value = e.saved;
                        entries.Add(e);
                    }
                }
                entries.Sort((a, b) => string.Compare(a.key, b.key, System.StringComparison.OrdinalIgnoreCase));
            }
            catch (System.Exception ex) { status = "Could not read PlayerPrefs: " + ex.Message; }
#else
            status = "Listing all keys is only supported on Windows. Use the fields below to write a key.";
#endif
            Repaint();
        }

        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                filter = EditorGUILayout.TextField(filter, EditorStyles.toolbarSearchField);
                if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(60f))) Reload();
                GUI.color = new Color(1f, 0.6f, 0.6f);
                if (GUILayout.Button("Delete All", EditorStyles.toolbarButton, GUILayout.Width(70f))
                    && EditorUtility.DisplayDialog("Delete all PlayerPrefs?", "This clears every saved key for " + PlayerSettings.productName + " (progress, settings).", "Delete", "Cancel"))
                {
                    PlayerPrefs.DeleteAll(); PlayerPrefs.Save(); Reload();
                }
                GUI.color = Color.white;
            }

            if (!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status, MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Key", EditorStyles.boldLabel, GUILayout.Width(position.width * 0.42f));
                GUILayout.Label("Type", EditorStyles.boldLabel, GUILayout.Width(50f));
                GUILayout.Label("Value", EditorStyles.boldLabel);
            }

            scroll = EditorGUILayout.BeginScrollView(scroll);
            Entry remove = null;
            foreach (var e in entries)
            {
                if (filter.Length > 0 && e.key.IndexOf(filter, System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.SelectableLabel(e.key, GUILayout.Width(position.width * 0.42f), GUILayout.Height(EditorGUIUtility.singleLineHeight));
                    GUILayout.Label(e.kind.ToString(), GUILayout.Width(50f));
                    e.value = EditorGUILayout.TextField(e.value);
                    GUI.enabled = e.value != e.saved;
                    if (GUILayout.Button("Save", GUILayout.Width(44f))) { Write(e.key, e.kind, e.value); Reload(); GUIUtility.ExitGUI(); }
                    GUI.enabled = true;
                    if (GUILayout.Button("X", GUILayout.Width(22f))) remove = e;
                }
            }
            EditorGUILayout.EndScrollView();
            if (remove != null) { PlayerPrefs.DeleteKey(remove.key); PlayerPrefs.Save(); Reload(); }

            EditorGUILayout.Space();
            using (new EditorGUILayout.HorizontalScope())
            {
                newKey = EditorGUILayout.TextField(newKey, GUILayout.Width(position.width * 0.42f));
                newKind = (Kind)EditorGUILayout.EnumPopup(newKind, GUILayout.Width(50f));
                newValue = EditorGUILayout.TextField(newValue);
                GUI.enabled = newKey.Trim().Length > 0;
                if (GUILayout.Button("Add", GUILayout.Width(70f))) { Write(newKey.Trim(), newKind, newValue); newKey = newValue = ""; Reload(); GUIUtility.ExitGUI(); }
                GUI.enabled = true;
            }
            EditorGUILayout.LabelField("Key / type / value - Add creates or overwrites a key.", EditorStyles.miniLabel);
        }

        static void Write(string key, Kind kind, string text)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            switch (kind)
            {
                case Kind.Int:
                    int i; if (int.TryParse(text, out i)) PlayerPrefs.SetInt(key, i); else { Debug.LogWarning("Not an int: " + text); return; }
                    break;
                case Kind.Float:
                    float f; if (float.TryParse(text, System.Globalization.NumberStyles.Float, inv, out f)) PlayerPrefs.SetFloat(key, f); else { Debug.LogWarning("Not a float: " + text); return; }
                    break;
                default:
                    PlayerPrefs.SetString(key, text);
                    break;
            }
            PlayerPrefs.Save();
        }
    }
}
#endif
