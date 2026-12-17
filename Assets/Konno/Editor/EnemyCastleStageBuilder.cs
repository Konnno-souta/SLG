using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Tools > SLG > 敵城ステージ(ステージ6・6-1)を作る
/// ステージ6・6-1(敵城の玉座の間周辺)専用の地形プレハブ 3D14 を作る。
///   ・盤面とまわりに石の床(DungeonModularPack の Tile_A / Tile_B)
///   ・その外は暗い床(何もない所が見えないように)
///   ・壁・柱・樽・木箱は、タイル配置CSVどおりにマップチップ(3D14_TileChips)で並ぶ
///   ・カメラの前に来た壁は半透明になる
/// 作ったあと StageConfig.csv のステージ6・6-1を 3D14 にして、「ステージをCSVどおりに組み立てる」を実行する。
/// </summary>
public static class EnemyCastleStageBuilder
{
    private const string FieldName = "3D14";
    private const string PrefabPath = "Assets/Resources/Stages/" + FieldName + ".prefab";
    private const string ConfigPath = "Assets/Resources/StageConfig.csv";
    private const string MatFolder = "Assets/Konno/FieldStages";
    private static readonly string[] StageIds = { "6", "61" };

    private const int Width = 20, Height = 30;
    private const int FloorMargin = 0;      // 床は盤面の中だけ(外は外壁と暗がり)
    private const float OuterWallHeight = 3.2f; // 盤面を囲む外壁の高さ(m)
    private const float WallHeight = 2.0f;      // 部屋の壁の高さ(m)
    private const float RockHeight = 0.35f;     // 壁の奥(岩盤)の高さ(m)
    private const float FloorTop = -0.03f;  // 床の上面(盤面のマスより少し下)

    [MenuItem("Tools/SLG/敵城ステージ(ステージ6・6-1)を作る")]
    private static void Build()
    {
        if (!EditorUtility.DisplayDialog("敵城ステージを作る",
            $"ステージ6・6-1専用の地形 {FieldName} を作り、StageConfig.csv のステージ6・6-1を {FieldName} に切り替えます。\n" +
            $"(今の 3D10_Stage6 / 3D10_Stage61 は消さずに残します)\n\nそのあと、壁・柱などをCSVどおりに並べます。", "作る", "やめる"))
            return;

        GameObject tileA = Load("Assets/DungeonModularPack/Prefabs/Tile_A.prefab");
        GameObject tileB = Load("Assets/DungeonModularPack/Prefabs/Tile_B.prefab");
        if (tileA == null && tileB == null)
        {
            EditorUtility.DisplayDialog("敵城ステージを作る", "DungeonModularPack の Tile_A / Tile_B が見つかりません。", "OK");
            return;
        }

        var root = new GameObject(FieldName);
        try
        {
            BuildFloor(root.transform, tileA, tileB);
            BuildVoid(root.transform);
            BuildOuterWall(root.transform);

            // カメラの前に来た壁・柱を半透明にする
            StageOccluderFader fader = root.AddComponent<StageOccluderFader>();
            fader.Configure(Vector2.zero, new Vector2(Width, Height));
            fader.SetTargetGroups("OuterWall");
            fader.SetIncludeTileChips(true);
            fader.SetMode(StageOccluderFader.Mode.さえぎる物とカメラの近くの物);

            Directory.CreateDirectory(Path.GetDirectoryName(PrefabPath));
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        }
        finally
        {
            Object.DestroyImmediate(root);
        }

        // マップチップ: 部屋の壁は床に面したマスだけ。奥は低い岩盤にする。ふちの壁も出す
        SetupChips();

        // 前に作ったステージ別プレハブは作り直す(床などが古いままになるので)
        foreach (string id in StageIds)
        {
            string v = $"Assets/Resources/Stages/{FieldName}_Stage{id}.prefab";
            if (AssetDatabase.LoadAssetAtPath<GameObject>(v) != null) AssetDatabase.DeleteAsset(v);
        }

        // StageConfig のステージ6・6-1を 3D14 にする
        int changed = SetConfigField(StageIds, FieldName);
        AssetDatabase.ImportAsset(ConfigPath);
        Debug.Log($"敵城ステージ: {PrefabPath} を作りました。StageConfig の {changed} 行を {FieldName} にしました。");

        // 壁・柱などをCSVどおりに並べる(ステージ別プレハブ 3D14_Stage6 / 3D14_Stage61 もここで作られる)
        StageBakeMenu.BakeAll();
    }

    private static GameObject Load(string path) => AssetDatabase.LoadAssetAtPath<GameObject>(path);

    // 盤面のまわりを1マス外側でぐるりと囲む外壁(城の壁のチップを並べる)
    private static void BuildOuterWall(Transform root)
    {
        GameObject wall = Load("Assets/Konno/MapChips/Castle_Wall.prefab");
        if (wall == null) return;
        var parent = new GameObject("OuterWall").transform;
        parent.SetParent(root, false);
        for (int x = -1; x <= Width; x++)
            for (int z = -1; z <= Height; z++)
            {
                bool ring = x == -1 || x == Width || z == -1 || z == Height;
                if (!ring) continue;
                var go = (GameObject)PrefabUtility.InstantiatePrefab(wall, parent);
                go.name = $"OuterWall_{x}_{z}";
                FitBlock(go, new Vector3(x + 0.5f, FloorTop, z + 0.5f), 1f, OuterWallHeight);
            }
    }

    // 1マスちょうどの広さ・指定の高さにして、底を y にそろえる
    private static void FitBlock(GameObject go, Vector3 bottomCenter, float foot, float height)
    {
        go.transform.localPosition = Vector3.zero;
        Bounds b = WorldBounds(go);
        Vector3 ls = go.transform.localScale;
        if (b.size.x > 0.0001f) ls.x *= foot / b.size.x;
        if (b.size.z > 0.0001f) ls.z *= foot / b.size.z;
        if (b.size.y > 0.0001f) ls.y *= height / b.size.y;
        go.transform.localScale = ls;
        b = WorldBounds(go);
        go.transform.localPosition += new Vector3(bottomCenter.x - b.center.x, bottomCenter.y - b.min.y, bottomCenter.z - b.center.z);
    }

    // 壁の奥に置く低い岩盤(暗い石の箱)のプレハブ
    private static GameObject RockPrefab()
    {
        const string path = "Assets/Konno/MapChips/3D14_Rock.prefab";
        GameObject p = Load(path);
        if (p != null) return p;
        string matPath = $"{MatFolder}/{FieldName}_Rock.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("Standard");
            mat = new Material(sh);
            Color c = new Color(0.16f, 0.15f, 0.15f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
            Directory.CreateDirectory(MatFolder);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
        cube.name = "3D14_Rock";
        Object.DestroyImmediate(cube.GetComponent<Collider>());
        cube.GetComponent<MeshRenderer>().sharedMaterial = mat;
        p = PrefabUtility.SaveAsPrefabAsset(cube, path);
        Object.DestroyImmediate(cube);
        return p;
    }

    private static void SetupChips()
    {
        var set = AssetDatabase.LoadAssetAtPath<TileChipSet>("Assets/Konno/MapChips/3D14_TileChips.asset");
        if (set == null) { Debug.LogWarning("敵城ステージ: 3D14_TileChips がありません。"); return; }
        GameObject rock = RockPrefab();
        var so = new SerializedObject(set);
        SerializedProperty chips = so.FindProperty("chips");
        for (int i = 0; i < chips.arraySize; i++)
        {
            SerializedProperty c = chips.GetArrayElementAtIndex(i);
            c.FindPropertyRelative("hideOnBoardEdge").boolValue = false; // ふちのマスにも置く
            if (c.FindPropertyRelative("value").intValue != 1) continue;
            c.FindPropertyRelative("fitToCell").boolValue = true;
            c.FindPropertyRelative("fitFootprint").floatValue = 1f;
            c.FindPropertyRelative("fitHeight").floatValue = WallHeight;
            c.FindPropertyRelative("onlyNextToFloor").boolValue = true;
            c.FindPropertyRelative("innerPrefab").objectReferenceValue = rock;
            c.FindPropertyRelative("innerHeight").floatValue = RockHeight;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
    }

    // 石の床を盤面とそのまわりに敷く(1マスに1枚。2種類を市松に混ぜ、向きを少しずつ変える)
    private static void BuildFloor(Transform root, GameObject a, GameObject b)
    {
        var floor = new GameObject("Floor").transform;
        floor.SetParent(root, false);
        var rng = new System.Random(1416);
        var pieces = new List<GameObject>();
        if (a != null) pieces.Add(a);
        if (b != null) pieces.Add(b);
        var size = new Dictionary<GameObject, Bounds>();
        foreach (GameObject p in pieces) size[p] = Measure(p);

        for (int x = -FloorMargin; x < Width + FloorMargin; x++)
            for (int z = -FloorMargin; z < Height + FloorMargin; z++)
            {
                GameObject prefab = pieces[rng.Next(pieces.Count)];
                Bounds bb = size[prefab];
                var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, floor);
                go.name = $"Tile_{x}_{z}";
                float sx = 1f / Mathf.Max(0.001f, bb.size.x);
                float sz = 1f / Mathf.Max(0.001f, bb.size.z);
                go.transform.localScale = Vector3.Scale(prefab.transform.localScale, new Vector3(sx, Mathf.Min(sx, sz), sz));
                go.transform.localRotation = Quaternion.Euler(0f, rng.Next(4) * 90f, 0f);
                go.transform.localPosition = Vector3.zero;
                // 見た目の中心をマスの中心に、上面を FloorTop に合わせる
                Bounds w = WorldBounds(go);
                go.transform.localPosition = new Vector3((x + 0.5f) - w.center.x, FloorTop - w.max.y, (z + 0.5f) - w.center.z);
            }
    }

    // 床の外側: 暗い大きな板(何もない空間が見えないように)
    private static void BuildVoid(Transform root)
    {
        string matPath = $"{MatFolder}/{FieldName}_Void.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            mat = new Material(sh);
            Color c = new Color(0.04f, 0.035f, 0.04f);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
            Directory.CreateDirectory(MatFolder);
            AssetDatabase.CreateAsset(mat, matPath);
        }
        GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        plane.name = "VoidGround";
        Object.DestroyImmediate(plane.GetComponent<Collider>());
        plane.transform.SetParent(root, false);
        plane.transform.localPosition = new Vector3(Width * 0.5f, FloorTop - 0.3f, Height * 0.5f);
        plane.transform.localScale = new Vector3(30f, 1f, 30f); // 300m 四方
        var mr = plane.GetComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private static Bounds Measure(GameObject prefab)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Bounds b = WorldBounds(go);
        Object.DestroyImmediate(go);
        return b;
    }

    private static Bounds WorldBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // StageConfig.csv の指定のステージの 3D_Name を書き換える(BOM・改行はそのまま)
    private static int SetConfigField(string[] ids, string field)
    {
        byte[] bytes = File.ReadAllBytes(ConfigPath);
        bool bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
        string text = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
        string nl = text.Contains("\r\n") ? "\r\n" : "\n";
        string[] lines = text.Replace("\r\n", "\n").Split('\n');
        int n = 0;
        var want = new HashSet<string>(ids);
        for (int i = 0; i < lines.Length; i++)
        {
            string[] c = lines[i].Split(',');
            if (c.Length > 3 && want.Contains(c[0].Trim()) && c[3].Trim() != field)
            {
                c[3] = field;
                lines[i] = string.Join(",", c);
                n++;
            }
        }
        File.WriteAllText(ConfigPath, string.Join(nl, lines), new UTF8Encoding(bom));
        return n;
    }
}
