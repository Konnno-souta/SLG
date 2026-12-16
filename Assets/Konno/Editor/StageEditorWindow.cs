using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Tools > SLG > ステージエディタ
/// ステージを1つ選んで、編集用のシーンに地形のプレハブを開き、Scene ビューの上で
///   ・壁・障害物の配置(タイル配置CSV: 0=通行可 1=通行不可 2=障害物)を、マスをクリック/ドラッグして塗る
///   ・ユニットの配置(Stage_CharaLayout.csv)を、ドラッグで動かす・追加・削除する
///   ・プレハブを手で直して保存する(見た目)
/// ことができる。保存するまで CSV もプレハブも変わらない。Ctrl+Z で塗りや移動を戻せる。
/// </summary>
public sealed class StageEditorWindow : EditorWindow
{
    private enum Mode { 見るだけ, 壁と障害物を塗る, ユニットを動かす }

    [System.Serializable]
    private class Unit
    {
        public string characterId = "1";
        public string name = "";
        public string team = "Player";
        public int x;   // 内部座標(0始まり)
        public int y;
    }

    [System.Serializable]
    private class StageRow
    {
        public string id, field, memo;
        public int width, height;
    }

    // 状態(Undo で戻せるように保存する)
    [SerializeField] private string stageId = "6";
    [SerializeField] private Mode mode = Mode.見るだけ;
    [SerializeField] private int brush = 1;
    [SerializeField] private int width = 20, height = 30;
    [SerializeField] private int[] tiles = new int[0];
    [SerializeField] private List<Unit> units = new List<Unit>();
    [SerializeField] private string layoutPath = "";
    [SerializeField] private string prefabPath = "";
    [SerializeField] private bool firstRowIsFront = true;
    [SerializeField] private bool tilesDirty, unitsDirty;
    [SerializeField] private bool showGrid = true;
    [SerializeField, Range(0f, 1f)] private float overlayAlpha = 0.45f;
    [SerializeField] private float overlayHeight = 0.05f;

    private List<StageRow> stages = new List<StageRow>();
    [SerializeField] private GameObject instance;
    private int dragUnit = -1;
    private bool painting;
    private Vector2 scroll;
    private const float Cell = 1f;

    [MenuItem("Tools/SLG/ステージエディタ")]
    private static void Open() => GetWindow<StageEditorWindow>("ステージエディタ");

    private void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneGUI;
        Undo.undoRedoPerformed += Repaint;
        LoadStageList();
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        Undo.undoRedoPerformed -= Repaint;
    }

    // ================================================================ 画面

    private void OnGUI()
    {
        using (var sv = new EditorGUILayout.ScrollViewScope(scroll))
        {
            scroll = sv.scrollPosition;

            EditorGUILayout.LabelField("1. ステージを選ぶ", EditorStyles.boldLabel);
            if (stages.Count == 0)
            {
                EditorGUILayout.HelpBox("StageConfig.csv が読めません。", MessageType.Error);
                if (GUILayout.Button("読み直す")) LoadStageList();
                return;
            }
            var labels = new List<string>();
            int sel = 0;
            for (int i = 0; i < stages.Count; i++)
            {
                labels.Add($"{stages[i].id}: {stages[i].field}  {Short(stages[i].memo)}");
                if (stages[i].id == stageId) sel = i;
            }
            int ns = EditorGUILayout.Popup("ステージ", sel, labels.ToArray());
            if (ns != sel) stageId = stages[ns].id;
            StageRow cur = stages[ns];

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("シーンで開く(編集を始める)", GUILayout.Height(28))) Later(() => OpenStage(cur));
                if (GUILayout.Button("読み直す", GUILayout.Width(70), GUILayout.Height(28))) Later(() => { LoadStageList(); if (instance != null) LoadData(cur); });
            }
            if (instance == null)
            {
                EditorGUILayout.HelpBox("「シーンで開く」を押すと、新しい編集用のシーンにこのステージの地形を出して、マス目・壁・ユニットを Scene ビューに表示します。", MessageType.Info);
                return;
            }

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField($"編集中: StageID {stageId} / {Path.GetFileNameWithoutExtension(prefabPath)} / {width}×{height}", EditorStyles.boldLabel);
            if (IsSharedPrefab(cur))
                EditorGUILayout.HelpBox($"このステージは共通のプレハブ({cur.field})を使っています。見た目を直すと、同じプレハブを使うほかのステージも変わります。ステージ専用にしたいときは Tools > SLG > ステージ別のプレハブを作る で作ってください。", MessageType.Warning);

            EditorGUILayout.Space(6);
            EditorGUILayout.LabelField("2. 編集する", EditorStyles.boldLabel);
            mode = (Mode)GUILayout.Toolbar((int)mode, new[] { "見るだけ", "壁・障害物を塗る", "ユニットを動かす" }, GUILayout.Height(24));
            showGrid = EditorGUILayout.Toggle("マス目と色を表示", showGrid);
            overlayAlpha = EditorGUILayout.Slider("色の濃さ", overlayAlpha, 0f, 1f);

            if (mode == Mode.壁と障害物を塗る) TileGUI();
            if (mode == Mode.ユニットを動かす) UnitGUI();
            if (mode == Mode.見るだけ)
                EditorGUILayout.HelpBox("地形のオブジェクトを選んで、普通に動かしたり消したり足したりできます(見た目の編集)。直したら下の「プレハブに保存」を押してください。", MessageType.None);

            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("3. 保存する", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(!tilesDirty))
                if (GUILayout.Button(tilesDirty ? "壁・障害物の配置を保存(タイル配置CSV)*" : "壁・障害物の配置を保存(タイル配置CSV)")) Later(SaveTiles);
            using (new EditorGUI.DisabledScope(!unitsDirty))
                if (GUILayout.Button(unitsDirty ? "ユニットの配置を保存(Stage_CharaLayout.csv)*" : "ユニットの配置を保存(Stage_CharaLayout.csv)")) Later(SaveUnits);
            if (GUILayout.Button($"見た目をプレハブに保存({Path.GetFileName(prefabPath)})")) Later(SavePrefab);
            EditorGUILayout.HelpBox("タイル配置CSVと Stage_CharaLayout.csv はチーム共通のデータです。保存したらチームに伝えてください。\n壁や障害物の見た目は、ゲーム中(またはデバッグシーン)でタイル配置CSVから自動で作られます。", MessageType.None);

            int conflicts = CountConflicts();
            if (conflicts > 0)
                EditorGUILayout.HelpBox($"通行不可のマスに置かれているユニットが {conflicts} 体います(Scene ビューで黄色の輪)。", MessageType.Warning);
        }
    }

    private void TileGUI()
    {
        EditorGUILayout.HelpBox("Scene ビューで、マスを左クリック/ドラッグして塗ります。右クリックで「通行可(0)」に戻します。Alt+ドラッグでカメラを回せます。", MessageType.None);
        brush = GUILayout.Toolbar(brush, new[] { "0 通行可", "1 通行不可(壁)", "2 障害物" });
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("外周を壁にする")) { Rec("外周を壁にする"); for (int x = 0; x < width; x++) { Set(x, 0, 1); Set(x, height - 1, 1); } for (int y = 0; y < height; y++) { Set(0, y, 1); Set(width - 1, y, 1); } }
            if (GUILayout.Button("全部 通行可にする")) { Rec("全部通行可"); for (int i = 0; i < tiles.Length; i++) tiles[i] = 0; tilesDirty = true; SceneView.RepaintAll(); }
        }
        int w1 = 0, w2 = 0;
        foreach (int v in tiles) { if (v == 1) w1++; else if (v == 2) w2++; }
        EditorGUILayout.LabelField($"通行不可 {w1} マス / 障害物 {w2} マス");
    }

    private void UnitGUI()
    {
        EditorGUILayout.HelpBox("Scene ビューで、ユニット(青=味方 赤=敵)をドラッグして動かします。座標は CSV の書き方(1始まり)で表示しています。", MessageType.None);
        int remove = -1;
        for (int i = 0; i < units.Count; i++)
        {
            Unit u = units[i];
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                string cid = EditorGUILayout.TextField(u.characterId, GUILayout.Width(36));
                string nm = EditorGUILayout.TextField(u.name, GUILayout.MinWidth(70));
                int team = EditorGUILayout.Popup(u.team == "Enemy" ? 1 : 0, new[] { "味方", "敵" }, GUILayout.Width(50));
                int cx = EditorGUILayout.IntField(u.x + 1, GUILayout.Width(36));
                int cy = EditorGUILayout.IntField(u.y + 1, GUILayout.Width(36));
                if (EditorGUI.EndChangeCheck())
                {
                    Rec("ユニットを編集");
                    u.characterId = cid; u.name = nm; u.team = team == 1 ? "Enemy" : "Player";
                    u.x = Mathf.Clamp(cx - 1, 0, width - 1); u.y = Mathf.Clamp(cy - 1, 0, height - 1);
                    unitsDirty = true;
                    SceneView.RepaintAll();
                }
                if (GUILayout.Button("×", GUILayout.Width(22))) remove = i;
            }
        }
        if (remove >= 0) { Rec("ユニットを削除"); units.RemoveAt(remove); unitsDirty = true; SceneView.RepaintAll(); }
        EditorGUILayout.LabelField("  (ID・名前・味方/敵・X・Y)", EditorStyles.miniLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("味方を追加")) AddUnit("Player");
            if (GUILayout.Button("敵を追加")) AddUnit("Enemy");
        }
    }

    private void AddUnit(string team)
    {
        Rec("ユニットを追加");
        // 空いている通行可のマスを探す(味方は手前から、敵は奥から)
        for (int k = 0; k < width * height; k++)
        {
            int y = team == "Player" ? k / width : height - 1 - k / width;
            int x = k % width;
            if (GetTile(x, y) != 0 || units.Exists(u => u.x == x && u.y == y)) continue;
            units.Add(new Unit { characterId = team == "Player" ? "1" : "101", name = team == "Player" ? "味方" : "敵", team = team, x = x, y = y });
            break;
        }
        unitsDirty = true;
        SceneView.RepaintAll();
    }

    // ================================================================ Scene ビュー

    private void OnSceneGUI(SceneView sv)
    {
        if (instance == null || tiles.Length != width * height) return;
        Event e = Event.current;

        if (showGrid && e.type == EventType.Repaint)
        {
            Color c1 = new Color(0.9f, 0.15f, 0.15f, overlayAlpha);
            Color c2 = new Color(1f, 0.6f, 0.1f, overlayAlpha);
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int v = GetTile(x, y);
                    if (v == 0) continue;
                    Handles.DrawSolidRectangleWithOutline(Quad(x, y, 0.04f), v == 2 ? c2 : c1, Color.clear);
                }
            Handles.color = new Color(1f, 1f, 1f, 0.35f);
            for (int x = 0; x <= width; x++) Handles.DrawLine(new Vector3(x * Cell, overlayHeight, 0f), new Vector3(x * Cell, overlayHeight, height * Cell));
            for (int y = 0; y <= height; y++) Handles.DrawLine(new Vector3(0f, overlayHeight, y * Cell), new Vector3(width * Cell, overlayHeight, y * Cell));
        }

        // ユニット
        GUIStyle label = new GUIStyle(EditorStyles.boldLabel) { alignment = TextAnchor.MiddleCenter };
        label.normal.textColor = Color.white;
        for (int i = 0; i < units.Count; i++)
        {
            Unit u = units[i];
            Vector3 p = CellCenter(u.x, u.y);
            bool enemy = u.team == "Enemy";
            Handles.color = enemy ? new Color(1f, 0.3f, 0.3f, 0.95f) : new Color(0.3f, 0.6f, 1f, 0.95f);
            Handles.DrawSolidDisc(p, Vector3.up, 0.38f * Cell);
            if (GetTile(u.x, u.y) != 0)
            {
                Handles.color = Color.yellow;
                Handles.DrawWireDisc(p, Vector3.up, 0.48f * Cell, 3f);
            }
            Handles.Label(p + Vector3.up * 0.6f, $"{u.name}\n({u.x + 1},{u.y + 1})", label);
        }

        if (mode == Mode.見るだけ) return;

        int id = GUIUtility.GetControlID(FocusType.Passive);
        if (e.type == EventType.Layout) HandleUtility.AddDefaultControl(id);
        if (e.alt) return; // Alt+ドラッグはカメラ操作
        if (!CellUnderMouse(e.mousePosition, out int cx, out int cy))
        {
            if (e.type == EventType.MouseUp) { painting = false; dragUnit = -1; }
            return;
        }

        if (mode == Mode.壁と障害物を塗る)
        {
            if ((e.type == EventType.MouseDown || e.type == EventType.MouseDrag) && (e.button == 0 || e.button == 1))
            {
                int v = e.button == 1 ? 0 : brush;
                if (e.type == EventType.MouseDown) { Rec("タイルを塗る"); painting = true; }
                if (painting && GetTile(cx, cy) != v) { Set(cx, cy, v); }
                e.Use();
            }
            if (e.type == EventType.MouseUp) { painting = false; e.Use(); }
            // ブラシの位置
            if (e.type == EventType.Repaint)
                Handles.DrawSolidRectangleWithOutline(Quad(cx, cy, 0.08f), new Color(1f, 1f, 1f, 0.15f), Color.white);
            if (e.type == EventType.MouseMove) sv.Repaint();
        }
        else if (mode == Mode.ユニットを動かす)
        {
            if (e.type == EventType.MouseDown && e.button == 0)
            {
                dragUnit = units.FindIndex(u => u.x == cx && u.y == cy);
                if (dragUnit >= 0) Rec("ユニットを動かす");
                e.Use();
            }
            else if (e.type == EventType.MouseDrag && dragUnit >= 0)
            {
                Unit u = units[dragUnit];
                if ((u.x != cx || u.y != cy) && !units.Exists(o => o != u && o.x == cx && o.y == cy))
                {
                    u.x = cx; u.y = cy;
                    unitsDirty = true;
                    Repaint();
                }
                e.Use();
            }
            else if (e.type == EventType.MouseUp && dragUnit >= 0) { dragUnit = -1; e.Use(); }
            if (e.type == EventType.MouseDrag || e.type == EventType.MouseMove) sv.Repaint();
        }
    }

    private Vector3[] Quad(int x, int y, float inset)
    {
        float h = overlayHeight;
        float x0 = x * Cell + inset, x1 = (x + 1) * Cell - inset, z0 = y * Cell + inset, z1 = (y + 1) * Cell - inset;
        return new[] { new Vector3(x0, h, z0), new Vector3(x0, h, z1), new Vector3(x1, h, z1), new Vector3(x1, h, z0) };
    }

    private Vector3 CellCenter(int x, int y) => new Vector3((x + 0.5f) * Cell, overlayHeight + 0.02f, (y + 0.5f) * Cell);

    private bool CellUnderMouse(Vector2 mouse, out int x, out int y)
    {
        x = y = -1;
        Ray ray = HandleUtility.GUIPointToWorldRay(mouse);
        Plane plane = new Plane(Vector3.up, new Vector3(0f, overlayHeight, 0f));
        if (!plane.Raycast(ray, out float d)) return false;
        Vector3 p = ray.GetPoint(d);
        x = Mathf.FloorToInt(p.x / Cell);
        y = Mathf.FloorToInt(p.z / Cell);
        return x >= 0 && y >= 0 && x < width && y < height;
    }

    // ================================================================ データ

    private int GetTile(int x, int y) => x < 0 || y < 0 || x >= width || y >= height || tiles.Length != width * height ? 1 : tiles[y * width + x];

    private void Set(int x, int y, int v)
    {
        if (x < 0 || y < 0 || x >= width || y >= height) return;
        tiles[y * width + x] = v;
        tilesDirty = true;
        SceneView.RepaintAll();
    }

    // シーンを開く・ダイアログを出す処理は OnGUI の外で行う(レイアウトが壊れるのを防ぐ)
    private void Later(System.Action action)
    {
        EditorApplication.delayCall += () => { if (this != null) { action(); Repaint(); } };
    }

    private void Rec(string what) => Undo.RecordObject(this, what);

    private int CountConflicts()
    {
        int n = 0;
        foreach (Unit u in units) if (GetTile(u.x, u.y) != 0) n++;
        return n;
    }

    private bool IsSharedPrefab(StageRow s)
    {
        int n = 0;
        foreach (StageRow o in stages) if (o.field == s.field) n++;
        return n > 1;
    }

    private void LoadStageList()
    {
        stages.Clear();
        string path = FindCsv("StageConfig");
        if (path == null) return;
        foreach (string[] c in ReadCsv(path))
        {
            if (c.Length < 4) continue;
            string id = c[0].Trim();
            if (id.Length == 0 || id == "StageID" || id == "ステージID") continue;
            int.TryParse(c[1].Trim(), out int w);
            int.TryParse(c[2].Trim(), out int h);
            stages.Add(new StageRow { id = id, width = w > 0 ? w : 20, height = h > 0 ? h : 30, field = c[3].Trim(), memo = c.Length > 4 ? c[4].Trim() : "" });
        }
    }

    private void OpenStage(StageRow s)
    {
        if (tilesDirty || unitsDirty)
        {
            int r = EditorUtility.DisplayDialogComplex("ステージエディタ", "保存していない変更があります。", "保存しない", "やめる", "保存する");
            if (r == 1) return;
            if (r == 2) { if (tilesDirty) SaveTiles(); if (unitsDirty) SaveUnits(); }
        }
        prefabPath = $"Assets/Resources/Stages/{s.field}.prefab";
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (prefab == null) { EditorUtility.DisplayDialog("ステージエディタ", $"{prefabPath} がありません。", "OK"); return; }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        // 編集用の新しいシーン(保存しないかぎりどこにも残らない)
        EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.transform.position = Vector3.zero;
        stageId = s.id;
        LoadData(s);

        SceneView view = SceneView.lastActiveSceneView;
        if (view != null)
        {
            view.LookAt(new Vector3(width * 0.5f, 0f, height * 0.4f), Quaternion.Euler(60f, 0f, 0f), Mathf.Max(width, height) * 0.8f);
            view.Repaint();
        }
        Selection.activeObject = instance;
        mode = Mode.壁と障害物を塗る;
    }

    private void LoadData(StageRow s)
    {
        width = s.width;
        height = s.height;
        tiles = new int[width * height];
        tilesDirty = unitsDirty = false;

        // タイル配置CSV: プレハブに組み込まれた物 → 名前で探す
        TextAsset layout = null;
        StageTileMapApplier ap = instance != null ? instance.GetComponent<StageTileMapApplier>() : null;
        if (ap != null)
        {
            var so = new SerializedObject(ap);
            firstRowIsFront = so.FindProperty("firstRowIsFront").boolValue;
            SerializedProperty lp = so.FindProperty("layouts");
            for (int i = 0; i < lp.arraySize; i++)
            {
                SerializedProperty el = lp.GetArrayElementAtIndex(i);
                if ((el.FindPropertyRelative("stageId").stringValue ?? "").Trim() == s.id)
                    layout = el.FindPropertyRelative("csv").objectReferenceValue as TextAsset;
            }
        }
        if (layout == null)
        {
            string want = s.id == "61" ? "Stage6_2_TileLayout" : $"Stage{s.id}_TileLayout";
            string p = FindCsv(want);
            if (p != null) layout = AssetDatabase.LoadAssetAtPath<TextAsset>(p);
        }
        layoutPath = layout != null ? AssetDatabase.GetAssetPath(layout) : $"Assets/Konno/Stage_CSV/Stage{(s.id == "61" ? "6_2" : s.id)}_TileLayout.csv";
        if (layout != null)
        {
            int[,] raw = StageTileMapApplier.Parse(layout.text);
            int rows = raw.GetLength(0), cols = raw.GetLength(1);
            for (int r = 0; r < rows; r++)
            {
                int y = firstRowIsFront ? r : rows - 1 - r;
                for (int c = 0; c < cols; c++)
                    if (c < width && y >= 0 && y < height) tiles[y * width + c] = raw[r, c];
            }
        }

        // ユニット配置
        units.Clear();
        string chara = FindCsv("Stage_CharaLayout");
        if (chara != null)
            foreach (string[] c in ReadCsv(chara))
            {
                if (c.Length < 6 || c[0].Trim() != s.id) continue;
                int.TryParse(c[4].Trim(), out int x);
                int.TryParse(c[5].Trim(), out int y);
                units.Add(new Unit { characterId = c[1].Trim(), name = c[2].Trim(), team = c[3].Trim(), x = Mathf.Max(0, x - 1), y = Mathf.Max(0, y - 1) });
            }
        SceneView.RepaintAll();
        Repaint();
    }

    // ================================================================ 保存

    private void SaveTiles()
    {
        var sb = new StringBuilder();
        for (int r = 0; r < height; r++)
        {
            int y = firstRowIsFront ? r : height - 1 - r;
            for (int x = 0; x < width; x++)
            {
                if (x > 0) sb.Append(',');
                sb.Append(tiles[y * width + x]);
            }
            sb.Append("\r\n");
        }
        string dir = Path.GetDirectoryName(layoutPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        File.WriteAllText(layoutPath, sb.ToString(), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(layoutPath);
        tilesDirty = false;
        Debug.Log($"ステージエディタ: {layoutPath} を保存しました(StageID {stageId})。");
    }

    private void SaveUnits()
    {
        string path = FindCsv("Stage_CharaLayout");
        if (path == null) { EditorUtility.DisplayDialog("ステージエディタ", "Stage_CharaLayout.csv が見つかりません。", "OK"); return; }
        string text = File.ReadAllText(path, Encoding.UTF8);
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        var outLines = new List<string>();
        bool inserted = false;
        var mine = new List<string>();
        foreach (Unit u in units)
            mine.Add($"{stageId},{u.characterId},{u.name},{u.team},{u.x + 1},{u.y + 1}");
        foreach (string line in lines)
        {
            string id = line.Split(',')[0].Trim().TrimStart('﻿');
            if (id == stageId)
            {
                if (!inserted) { outLines.AddRange(mine); inserted = true; }
                continue; // 古い行は捨てる
            }
            outLines.Add(line);
        }
        if (!inserted)
        {
            // このステージの行がまだ無い: 最後のデータ行の後ろに足す
            int at = outLines.Count;
            while (at > 0 && outLines[at - 1].Replace(",", "").Trim().Length == 0) at--;
            outLines.InsertRange(at, mine);
        }
        File.WriteAllText(path, string.Join(nl, outLines), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(path);
        unitsDirty = false;
        Debug.Log($"ステージエディタ: {path} の StageID {stageId} のユニット {units.Count} 体を保存しました。");
    }

    private void SavePrefab()
    {
        if (instance == null) return;
        if (!EditorUtility.DisplayDialog("ステージエディタ", $"{prefabPath} に、シーンでの見た目の変更を保存しますか?", "保存", "やめる")) return;
        PrefabUtility.ApplyPrefabInstance(instance, InteractionMode.UserAction);
        Debug.Log($"ステージエディタ: {prefabPath} を保存しました。");
    }

    // ================================================================ CSV

    private static string FindCsv(string name)
    {
        foreach (string g in AssetDatabase.FindAssets($"{name} t:TextAsset"))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p) == name && p.EndsWith(".csv")) return p;
        }
        return null;
    }

    private static List<string[]> ReadCsv(string path)
    {
        var list = new List<string[]>();
        foreach (string line in File.ReadAllText(path, Encoding.UTF8).Replace("\r\n", "\n").Split('\n'))
        {
            string l = line.TrimStart('﻿');
            if (l.Trim().Length == 0) continue;
            list.Add(l.Split(','));
        }
        return list;
    }

    private static string Short(string s) => string.IsNullOrEmpty(s) ? "" : (s.Length > 18 ? s.Substring(0, 18) + "…" : s);
}
