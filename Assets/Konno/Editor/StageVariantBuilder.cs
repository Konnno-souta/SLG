using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > SLG > ステージ別のプレハブを作る
/// ステージID ごとに、元のフィールドのプレハブ(Resources/Stages/3D10 など)をコピーして
/// 「3D10_Stage6」のようなステージ専用のプレハブを作り、タイル配置CSV・マップチップ・ユニット配置の確認を組み込む。
/// StageConfig.csv の 3D_Name をそのプレハブに書き換えれば、メインの戦闘シーンでそのまま使える。
/// </summary>
public sealed class StageVariantBuilder : EditorWindow
{
    private const string StagesFolder = "Assets/Resources/Stages";
    // CSV は Assets/Resources に移ったので、名前で探す(古い場所 Assets/Kokoro/CSV でも見つかる)
    private static string ConfigCsvPath => FindCsv("StageConfig");
    private static string CharaCsvPath => FindCsv("Stage_CharaLayout");

    private static string FindCsv(string name)
    {
        foreach (string g in AssetDatabase.FindAssets($"{name} t:TextAsset"))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p) == name && p.EndsWith(".csv")) return p;
        }
        throw new FileNotFoundException($"{name}.csv が見つかりません");
    }

    [SerializeField] private string stageIds = "6, 61, 7, 8, 9";
    [SerializeField] private bool recopy = false;
    [SerializeField] private bool rewriteConfig = true;
    private Vector2 scroll;
    private string log = "";

    [MenuItem("Tools/SLG/ステージ別のプレハブを作る")]
    private static void Open() => GetWindow<StageVariantBuilder>("ステージ別のプレハブ");

    private void OnGUI()
    {
        EditorGUILayout.HelpBox(
            "ステージIDごとに、元のフィールドのプレハブをコピーして「3D10_Stage6」のような専用プレハブを Resources/Stages に作ります。\n" +
            "プレハブには、そのステージのタイル配置CSV(通行不可・障害物)とマップチップが組み込まれ、メインの戦闘シーンで読み込んだときに自動で適用されます。\n" +
            "元のプレハブ(3D10 など)は変更しません。", MessageType.Info);
        stageIds = EditorGUILayout.TextField(new GUIContent("ステージID(カンマ区切り)"), stageIds);
        recopy = EditorGUILayout.ToggleLeft("すでにあるステージ別プレハブも、元のプレハブからコピーし直す(手で直した所は消える)", recopy);
        rewriteConfig = EditorGUILayout.ToggleLeft("StageConfig.csv の 3D_Name を、作ったプレハブの名前に書き換える(メインで使うのに必要)", rewriteConfig);
        if (rewriteConfig)
            EditorGUILayout.HelpBox("StageConfig.csv はチーム共通のデータです。書き換えたらチームに伝えてください。", MessageType.Warning);
        if (GUILayout.Button("作る / 更新する", GUILayout.Height(30)))
        {
            try { Build(); }
            catch (System.Exception e) { Debug.LogException(e); log += "\nエラー: " + e.Message; }
            GUIUtility.ExitGUI();
        }
        if (GUILayout.Button("StageConfig.csv を元のフィールド名に戻す(ステージ別プレハブを使わない)"))
        {
            RestoreConfig();
            GUIUtility.ExitGUI();
        }
        using (var sv = new EditorGUILayout.ScrollViewScope(scroll))
        {
            scroll = sv.scrollPosition;
            EditorGUILayout.HelpBox(string.IsNullOrEmpty(log) ? "(まだ何もしていません)" : log, MessageType.None);
        }
    }

    // ---------------------------------------------------------------- 作る

    private void Build()
    {
        log = "";
        Dictionary<string, string> fieldOf = ReadConfigFields(out _);
        TextAsset chara = AssetDatabase.LoadAssetAtPath<TextAsset>(CharaCsvPath);
        var chipSets = new List<TileChipSet>();
        foreach (string g in AssetDatabase.FindAssets("t:TileChipSet"))
        {
            var c = AssetDatabase.LoadAssetAtPath<TileChipSet>(AssetDatabase.GUIDToAssetPath(g));
            if (c != null) chipSets.Add(c);
        }
        // シーンに StageTileMapApplier があれば、CSVの読み方などの設定をまねる
        StageTileMapApplier sceneApplier = FindAnyObjectByType<StageTileMapApplier>();

        var renamed = new Dictionary<string, string>();
        foreach (string raw in stageIds.Split(','))
        {
            string id = raw.Trim();
            if (id.Length == 0) continue;
            if (!fieldOf.TryGetValue(id, out string field))
            {
                log += $"\nStageID {id}: StageConfig.csv にありません。";
                continue;
            }
            string baseField = BaseFieldName(field);
            string srcPath = $"{StagesFolder}/{baseField}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(srcPath) == null)
            {
                log += $"\nStageID {id}: 元のプレハブ {srcPath} がありません。";
                continue;
            }
            TextAsset layout = FindLayout(id);
            if (layout == null) log += $"\nStageID {id}: タイル配置CSV(Stage{id}_TileLayout)が見つかりません(通行不可なしで作ります)。";

            string name = $"{baseField}_Stage{id}";
            string dstPath = $"{StagesFolder}/{name}.prefab";
            bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(dstPath) != null;
            if (!exists || recopy)
            {
                if (exists) AssetDatabase.DeleteAsset(dstPath);
                if (!AssetDatabase.CopyAsset(srcPath, dstPath)) { log += $"\nStageID {id}: コピーに失敗しました。"; continue; }
            }

            GameObject root = PrefabUtility.LoadPrefabContents(dstPath);
            try
            {
                root.name = name;
                StageTileMapApplier ap = root.GetComponent<StageTileMapApplier>();
                if (ap == null) ap = root.AddComponent<StageTileMapApplier>();
                if (sceneApplier != null) EditorUtility.CopySerialized(sceneApplier, ap);
                var so = new SerializedObject(ap);
                SerializedProperty lp = so.FindProperty("layouts");
                lp.arraySize = layout != null ? 1 : 0;
                if (layout != null)
                {
                    SerializedProperty e = lp.GetArrayElementAtIndex(0);
                    e.FindPropertyRelative("stageId").stringValue = id;
                    e.FindPropertyRelative("csv").objectReferenceValue = layout;
                }
                // 城のCSVに柱(3)があれば、地形プレハブの太い柱を隠してCSVの位置に柱を立てる
                SerializedProperty hp = so.FindProperty("hideFieldPillars");
                if (hp != null) hp.boolValue = layout != null && baseField == "3D10" && HasValue(layout, 3);
                SerializedProperty cp = so.FindProperty("chipSets");
                cp.arraySize = chipSets.Count;
                for (int i = 0; i < chipSets.Count; i++) cp.GetArrayElementAtIndex(i).objectReferenceValue = chipSets[i];
                so.ApplyModifiedPropertiesWithoutUndo();

                StageAutoSetup setup = root.GetComponent<StageAutoSetup>();
                if (setup == null) setup = root.AddComponent<StageAutoSetup>();
                setup.Configure(id, baseField, chara);
                PrefabUtility.SaveAsPrefabAsset(root, dstPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }

            renamed[id] = name;
            log += $"\nStageID {id}: {dstPath} を{(exists && !recopy ? "更新" : "作成")}しました(タイル配置: {(layout != null ? layout.name : "なし")})。";
        }
        AssetDatabase.SaveAssets();

        if (rewriteConfig && renamed.Count > 0) RewriteConfig(renamed);
        Debug.Log("ステージ別のプレハブ:" + log);
    }

    // 「3D10_Stage6」→「3D10」(一度書き換えたあとに作り直すとき用)
    private static string BaseFieldName(string field)
    {
        int i = field.IndexOf("_Stage", System.StringComparison.Ordinal);
        return i > 0 ? field.Substring(0, i) : field;
    }

    private static bool HasValue(TextAsset csv, int value)
    {
        try
        {
            int[,] t = StageTileMapApplier.Parse(csv.text);
            foreach (int v in t) if (v == value) return true;
        }
        catch (System.Exception) { }
        return false;
    }

    private static TextAsset FindLayout(string id)
    {
        string want = id == "61" ? "Stage6_2_TileLayout" : $"Stage{id}_TileLayout";
        foreach (string g in AssetDatabase.FindAssets($"{want} t:TextAsset"))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p) == want) return AssetDatabase.LoadAssetAtPath<TextAsset>(p);
        }
        return null;
    }

    // ---------------------------------------------------------------- StageConfig.csv

    private static Dictionary<string, string> ReadConfigFields(out string[] lines)
    {
        var map = new Dictionary<string, string>();
        string text = File.ReadAllText(ConfigCsvPath, Encoding.UTF8);
        lines = text.Replace("\r\n", "\n").Split('\n');
        foreach (string line in lines)
        {
            string[] c = line.Split(',');
            if (c.Length < 4) continue;
            string id = c[0].Trim().TrimStart('﻿');
            if (id.Length == 0 || id == "StageID" || id == "ステージID") continue;
            map[id] = c[3].Trim();
        }
        return map;
    }

    private void RewriteConfig(Dictionary<string, string> newNames)
    {
        string text = File.ReadAllText(ConfigCsvPath, Encoding.UTF8);
        bool crlf = text.Contains("\r\n");
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        int changed = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string[] c = lines[i].Split(',');
            if (c.Length < 4) continue;
            string id = c[0].Trim().TrimStart('﻿');
            if (!newNames.TryGetValue(id, out string n) || c[3].Trim() == n) continue;
            c[3] = n;
            lines[i] = string.Join(",", c);
            changed++;
        }
        string outText = string.Join(crlf ? "\r\n" : "\n", lines);
        File.WriteAllText(ConfigCsvPath, outText, new UTF8Encoding(true)); // BOM 付きのまま
        AssetDatabase.ImportAsset(ConfigCsvPath);
        log += $"\nStageConfig.csv: {changed} 行の 3D_Name を書き換えました。";
    }

    private void RestoreConfig()
    {
        string text = File.ReadAllText(ConfigCsvPath, Encoding.UTF8);
        bool crlf = text.Contains("\r\n");
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        int changed = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string[] c = lines[i].Split(',');
            if (c.Length < 4) continue;
            string b = BaseFieldName(c[3].Trim());
            if (b == c[3].Trim()) continue;
            c[3] = b;
            lines[i] = string.Join(",", c);
            changed++;
        }
        File.WriteAllText(ConfigCsvPath, string.Join(crlf ? "\r\n" : "\n", lines), new UTF8Encoding(true));
        AssetDatabase.ImportAsset(ConfigCsvPath);
        log = $"StageConfig.csv: {changed} 行を元のフィールド名に戻しました。";
        Debug.Log(log);
    }
}
