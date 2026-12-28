using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > SLG > ステージをCSVどおりに組み立てる
/// StageConfig.csv の全ステージについて、ステージ別プレハブ(例 3D11_Stage2)を開き、
/// Assets/Konno/Stage_CSV のタイル配置CSVどおりに壁・障害物・柱などのオブジェクトを並べて保存する(焼き込み)。
/// ゲーム中は、CSVが同じなら焼き込んだものをそのまま使い、CSVが変わっていれば自動で作り直す。
/// あわせて、同じ名前の古いファイル(どちらが読まれるか分からなくなる原因)を消す。
/// </summary>
public static class StageBakeMenu
{
    private const string CsvFolder = "Assets/Konno/Stage_CSV";
    private const string ConfigPath = "Assets/Resources/StageConfig.csv";

    private static readonly string[] OldDuplicates =
    {
        "Assets/Konno/Script/StageTiles",
        "Assets/Konno/Resources/Stages",
        "Assets/Konno/Resources/StageConfig.csv",
        "Assets/Konno/Resources/Stage_CharaLayout.csv",
    };

    [MenuItem("Tools/SLG/ステージをCSVどおりに組み立てる")]
    internal static void BakeAll()
    {
        // 1) 古い重複ファイルを消す
        var found = new List<string>();
        foreach (string p in OldDuplicates)
            if (AssetDatabase.IsValidFolder(p) || File.Exists(p)) found.Add(p);
        if (found.Count > 0)
        {
            if (EditorUtility.DisplayDialog("ステージを組み立てる",
                "同じ名前の古いファイルがあります。残っていると古い配置が読まれることがあるので消します。\n\n" +
                string.Join("\n", found), "消して続ける", "消さずに続ける"))
            {
                foreach (string p in found) AssetDatabase.DeleteAsset(p);
                AssetDatabase.Refresh();
            }
        }

        // 1.5) ユニット配置: Stage_CSV/Stage_CharaLayout_Plan.csv の座標をゲームが読む Stage_CharaLayout.csv に反映する
        string unitLog = MergeUnitPositions();

        // 2) StageConfig を読む
        if (!File.Exists(ConfigPath)) { EditorUtility.DisplayDialog("ステージを組み立てる", $"{ConfigPath} がありません。", "OK"); return; }
        var rows = new List<(string id, int w, int h, string field)>();
        foreach (string line in File.ReadAllText(ConfigPath, Encoding.UTF8).Replace("\r\n", "\n").Split('\n'))
        {
            string[] c = line.TrimStart('\uFEFF').Split(',');
            if (c.Length < 4) continue;
            string id = c[0].Trim();
            if (id.Length == 0 || !char.IsDigit(id[0])) continue;
            int.TryParse(c[1].Trim(), out int w);
            int.TryParse(c[2].Trim(), out int h);
            rows.Add((id, w > 0 ? w : 20, h > 0 ? h : 30, c[3].Trim()));
        }

        // 3) ステージ別プレハブを使っていない行(3D10 など)は、ステージ別プレハブ(3D10_Stage1 など)を用意して StageConfig を書き換える
        var log = new StringBuilder();
        bool configChanged = false;
        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            if (r.field.Contains("_Stage")) continue;
            string variant = $"{r.field}_Stage{r.id}";
            string msg = EnsureVariant(r.id, r.field, variant);
            if (msg != null) { log.AppendLine($"StageID {r.id}: {msg}"); continue; }
            ReplaceConfigField(r.id, r.field, variant);
            rows[i] = (r.id, r.w, r.h, variant);
            configChanged = true;
        }
        if (configChanged) AssetDatabase.ImportAsset(ConfigPath);

        int ok = 0;
        try
        {
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                EditorUtility.DisplayProgressBar("ステージを組み立てる", $"StageID {r.id}: {r.field}", (float)i / rows.Count);
                string msg = BakeOne(r.id, r.w, r.h, r.field);
                log.AppendLine($"StageID {r.id} ({r.field}): {msg}");
                if (msg.StartsWith("OK")) ok++;
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }
        AssetDatabase.SaveAssets();
        if (!string.IsNullOrEmpty(unitLog)) log.AppendLine(unitLog);
        Debug.Log("ステージを組み立てる:\n" + log);
        EditorUtility.DisplayDialog("ステージを組み立てる", $"{ok} / {rows.Count} ステージを組み立てました。\n\n{log}", "OK");
    }

    // ステージ別プレハブが無ければ、元の地形プレハブを複製して StageTileMapApplier と StageAutoSetup を付ける
    private static string EnsureVariant(string id, string baseField, string variant)
    {
        string path = $"Assets/Resources/Stages/{variant}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) != null) return null;
        string basePath = $"Assets/Resources/Stages/{baseField}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(basePath) == null) return $"スキップ({basePath} がありません)";
        if (!AssetDatabase.CopyAsset(basePath, path)) return $"失敗({path} を作れませんでした)";

        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            root.name = variant;
            StageTileMapApplier ap = root.GetComponent<StageTileMapApplier>();
            if (ap == null) ap = root.AddComponent<StageTileMapApplier>();
            var so = new SerializedObject(ap);
            SerializedProperty cp = so.FindProperty("chipSets");
            var sets = new List<TileChipSet>();
            foreach (string g in AssetDatabase.FindAssets("t:TileChipSet"))
            {
                var c = AssetDatabase.LoadAssetAtPath<TileChipSet>(AssetDatabase.GUIDToAssetPath(g));
                if (c != null) sets.Add(c);
            }
            // フィールド名が合う「FieldChips」を先に(BuildChips は最初に見つかったものを使う)
            sets = System.Linq.Enumerable.ToList(System.Linq.Enumerable.OrderByDescending(sets,
                c => c.name.Contains("FieldChips") ? 2 : c.name.Contains("_TileChips") ? 1 : 0));
            cp.arraySize = sets.Count;
            for (int i = 0; i < sets.Count; i++) cp.GetArrayElementAtIndex(i).objectReferenceValue = sets[i];
            SerializedProperty hp = so.FindProperty("hideFieldPillars");
            if (hp != null) hp.boolValue = baseField == "3D10";
            SerializedProperty rp = so.FindProperty("reuseFieldPillars");
            if (rp != null) rp.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            StageAutoSetup auto = root.GetComponent<StageAutoSetup>();
            if (auto == null) auto = root.AddComponent<StageAutoSetup>();
            var ao = new SerializedObject(auto);
            ao.FindProperty("stageId").stringValue = id;
            ao.FindProperty("fieldName").stringValue = baseField;
            string chara = null;
            foreach (string g in AssetDatabase.FindAssets("Stage_CharaLayout t:TextAsset"))
            {
                string p = AssetDatabase.GUIDToAssetPath(g);
                if (p.StartsWith("Assets/Resources/")) chara = p;
            }
            if (chara != null) ao.FindProperty("charaLayoutCsv").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>(chara);
            ao.ApplyModifiedPropertiesWithoutUndo();

            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            return "失敗(" + ex.Message + ")";
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
        return null;
    }

    // StageConfig.csv の該当行の 3D_Name だけを書き換える(BOM・改行コードはそのまま)
    private static void ReplaceConfigField(string id, string oldField, string newField)
    {
        byte[] bytes = File.ReadAllBytes(ConfigPath);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            string[] c = lines[i].Split(',');
            if (c.Length > 3 && c[0].Trim() == id && c[3].Trim() == oldField)
            {
                c[3] = newField;
                lines[i] = string.Join(",", c);
            }
        }
        File.WriteAllText(ConfigPath, string.Join(nl, lines), new UTF8Encoding(bom));
    }

    private const string CharaPath = "Assets/Resources/Stage_CharaLayout.csv";
    private const string CharaPlanPath = CsvFolder + "/Stage_CharaLayout_Plan.csv";

    // 同じ StageID・CharacterID・Team の行の X,Y だけを案の座標に書き換える(ほかの列・ほかの行はそのまま)
    private static string MergeUnitPositions()
    {
        if (!File.Exists(CharaPlanPath) || !File.Exists(CharaPath)) return null;
        var plan = new Dictionary<string, (string x, string y)>();
        foreach (string line in File.ReadAllText(CharaPlanPath, Encoding.UTF8).Replace("\r\n", "\n").Split('\n'))
        {
            string[] c = line.TrimStart('\uFEFF').Split(',');
            if (c.Length < 6 || c[0].Trim().Length == 0 || !char.IsDigit(c[0].Trim()[0])) continue;
            plan[$"{c[0].Trim()}|{c[1].Trim()}|{c[3].Trim()}"] = (c[4].Trim(), c[5].Trim());
        }

        byte[] bytes = File.ReadAllBytes(CharaPath);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        int changed = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string[] c = lines[i].Split(',');
            if (c.Length < 6) continue;
            string key = $"{c[0].Trim()}|{c[1].Trim()}|{c[3].Trim()}";
            if (!plan.TryGetValue(key, out var p)) continue;
            if (c[4].Trim() == p.x && c[5].Trim() == p.y) continue;
            c[4] = p.x; c[5] = p.y;
            lines[i] = string.Join(",", c);
            changed++;
        }
        if (changed == 0) return "ユニット配置: 変更なし";
        File.WriteAllText(CharaPath, string.Join(nl, lines), new UTF8Encoding(bom));
        AssetDatabase.ImportAsset(CharaPath);
        return $"ユニット配置: {changed} 体の座標を案の位置にしました({CharaPath})";
    }

    // 盤面の外の小物(木箱・樽・岩)で、同じ高さで大きくめり込み合っているものを1つ残して消す
    private static int RemoveOverlappingProps(GameObject root)
    {
        var kept = new List<Bounds>();
        int removed = 0;
        foreach (GeneratedProp gp in root.GetComponentsInChildren<GeneratedProp>(true))
        {
            if (gp == null) continue;
            if (gp.kind != GeneratedProp.Kind.木箱 && gp.kind != GeneratedProp.Kind.樽 && gp.kind != GeneratedProp.Kind.岩) continue;
            Renderer[] rs = gp.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) continue;
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);

            bool overlap = false;
            foreach (Bounds k in kept)
            {
                float ox = Mathf.Min(b.max.x, k.max.x) - Mathf.Max(b.min.x, k.min.x);
                float oz = Mathf.Min(b.max.z, k.max.z) - Mathf.Max(b.min.z, k.min.z);
                float oy = Mathf.Min(b.max.y, k.max.y) - Mathf.Max(b.min.y, k.min.y);
                if (ox <= 0f || oz <= 0f || oy <= 0f) continue;
                float small = Mathf.Min(b.size.x * b.size.z, k.size.x * k.size.z);
                float lowH = Mathf.Min(b.size.y, k.size.y);
                // 横に25%以上めり込み、かつ同じ高さに並んでいる(積み上げではない)
                if (small > 0f && ox * oz > small * 0.25f && oy > lowH * 0.5f) { overlap = true; break; }
            }
            if (overlap)
            {
                GameObject go = gp.gameObject;
                if (PrefabUtility.IsPartOfPrefabInstance(go))
                {
                    GameObject outer = PrefabUtility.GetOutermostPrefabInstanceRoot(go);
                    if (outer != null && outer != root) go = outer;
                }
                if (go != root) { Object.DestroyImmediate(go); removed++; }
            }
            else kept.Add(b);
        }
        return removed;
    }

    // 地形(Terrain)だけのフィールド(平原・森)には、戦闘画面が地面として使える板(メッシュ)が無い。
    // そのままだと戦闘画面の地面が灰色の帯や色付きのマスになるので、草の板を盤面の下に敷いておく。
    private const string DuelGroundName = "DuelGround";

    private static void EnsureDuelGround(GameObject root, int w, int h, string baseField)
    {
        Terrain terrain = root.GetComponentInChildren<Terrain>(true);
        Transform old = root.transform.Find(DuelGroundName);
        if (terrain == null || terrain.terrainData == null)
        {
            if (old != null) Object.DestroyImmediate(old.gameObject);
            return;
        }

        // 材質: 地形のいちばん下の層(草)のテクスチャ
        TerrainLayer layer = null;
        TerrainLayer[] layers = terrain.terrainData.terrainLayers;
        if (layers != null) foreach (TerrainLayer l in layers) if (l != null && l.diffuseTexture != null) { layer = l; break; }
        string matPath = $"Assets/Konno/FieldStages/{baseField}_DuelGround.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            mat = new Material(sh);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        if (layer != null)
        {
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", layer.diffuseTexture);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", layer.diffuseTexture);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
            Vector2 tile = layer.tileSize.x > 0.01f ? layer.tileSize : new Vector2(4f, 4f);
            mat.mainTextureScale = new Vector2(1f / tile.x, 1f / tile.y);
        }
        EditorUtility.SetDirty(mat);

        // 板: 盤面より少し広い1枚(UVはメートル単位。材質のタイリングで草が繰り返す)
        const float margin = 0f; // 盤面の外は地形をそのまま見せる
        string meshPath = "Assets/Konno/FieldStages/DuelGround_Mesh.asset";
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(meshPath);
        float x0 = -margin, z0 = -margin, x1 = w + margin, z1 = h + margin;
        if (mesh == null) { mesh = new Mesh { name = "DuelGround" }; AssetDatabase.CreateAsset(mesh, meshPath); }
        mesh.Clear();
        mesh.vertices = new[] { new Vector3(x0, 0, z0), new Vector3(x0, 0, z1), new Vector3(x1, 0, z1), new Vector3(x1, 0, z0) };
        mesh.uv = new[] { new Vector2(x0, z0), new Vector2(x0, z1), new Vector2(x1, z1), new Vector2(x1, z0) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);

        GameObject go = old != null ? old.gameObject : new GameObject(DuelGroundName);
        go.transform.SetParent(root.transform, false);
        go.transform.SetSiblingIndex(0);
        go.transform.localPosition = new Vector3(0f, -0.015f, 0f); // 地形(-0.03)と盤面(0)の間
        go.transform.localRotation = Quaternion.identity;
        go.transform.localScale = Vector3.one;
        MeshFilter mf = go.GetComponent<MeshFilter>();
        if (mf == null) mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = go.GetComponent<MeshRenderer>();
        if (mr == null) mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static string BaseField(string field)
    {
        int i = field.IndexOf("_Stage", System.StringComparison.Ordinal);
        return i > 0 ? field.Substring(0, i) : field;
    }

    private static string LayoutName(string id) => id == "61" ? "Stage6_2_TileLayout" : $"Stage{id}_TileLayout";

    private static string BakeOne(string id, int w, int h, string field)
    {
        string path = $"Assets/Resources/Stages/{field}.prefab";
        if (AssetDatabase.LoadAssetAtPath<GameObject>(path) == null) return $"スキップ({path} がありません)";
        if (!field.Contains("_Stage")) return "スキップ(ステージ別プレハブではありません。Tools > SLG > ステージ別のプレハブを作る で作ってください)";

        TextAsset csv = AssetDatabase.LoadAssetAtPath<TextAsset>($"{CsvFolder}/{LayoutName(id)}.csv");
        if (csv == null) return $"スキップ({CsvFolder}/{LayoutName(id)}.csv がありません)";

        GameObject root = PrefabUtility.LoadPrefabContents(path);
        GameObject gridGo = null;
        try
        {
            StageTileMapApplier ap = root.GetComponent<StageTileMapApplier>();
            if (ap == null) return "スキップ(StageTileMapApplier が付いていません)";

            // タイル配置CSVを Stage_CSV のものに付け替える(古い場所のCSVを見ないように)
            var so = new SerializedObject(ap);
            SerializedProperty lp = so.FindProperty("layouts");
            bool set = false;
            for (int i = 0; i < lp.arraySize; i++)
            {
                SerializedProperty e = lp.GetArrayElementAtIndex(i);
                if ((e.FindPropertyRelative("stageId").stringValue ?? "").Trim() != id) continue;
                e.FindPropertyRelative("csv").objectReferenceValue = csv;
                set = true;
            }
            if (!set)
            {
                lp.arraySize++;
                SerializedProperty e = lp.GetArrayElementAtIndex(lp.arraySize - 1);
                e.FindPropertyRelative("stageId").stringValue = id;
                e.FindPropertyRelative("csv").objectReferenceValue = csv;
            }
            // 敵城(3D14)は盤面のふちの壁も見せる(外壁になる)
            SerializedProperty edge = so.FindProperty("hideAllBoardEdgeChips");
            if (edge != null && BaseField(field) == "3D14") edge.boolValue = false;
            so.ApplyModifiedPropertiesWithoutUndo();

            // ユニット配置CSVは、ゲームが読む Assets/Resources のものにそろえる
            StageAutoSetup auto = root.GetComponent<StageAutoSetup>();
            TextAsset chara = AssetDatabase.LoadAssetAtPath<TextAsset>(CharaPath);
            if (auto != null && chara != null)
            {
                var ao = new SerializedObject(auto);
                ao.FindProperty("charaLayoutCsv").objectReferenceValue = chara;
                ao.ApplyModifiedPropertiesWithoutUndo();
            }

            gridGo = new GameObject("BakeGrid");
            BattleGrid g = gridGo.AddComponent<BattleGrid>();
            g.Initialize(w, h);
            if (!ap.Bake(id, BaseField(field), g, root.transform)) return "失敗(CSVを読めませんでした)";

            // 市街地: 家・屋根がカメラの前に来たら透かす
            StageOccluderFader fader = root.GetComponent<StageOccluderFader>();
            if (fader != null && BaseField(field) == "3D11")
            {
                fader.SetMode(StageOccluderFader.Mode.さえぎる物とカメラの近くの物);
                fader.SetUnitOnlyGroups("Lamps"); // 街灯はユニットを隠すときだけ透かす
            }

            int removed = RemoveOverlappingProps(root);
            EnsureDuelGround(root, w, h, BaseField(field));
            PrefabUtility.SaveAsPrefabAsset(root, path);
            return removed > 0 ? $"OK(重なっていた小物を {removed} 個消しました)" : "OK";
        }
        catch (System.Exception ex)
        {
            Debug.LogException(ex);
            return "失敗(" + ex.Message + ")";
        }
        finally
        {
            if (gridGo != null) Object.DestroyImmediate(gridGo);
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
