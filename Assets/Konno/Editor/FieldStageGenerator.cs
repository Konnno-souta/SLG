#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 市街地(3D11)・平原(3D12)・森(3D13)のステージを作るエディタ拡張。
/// メニュー: Tools > Field Stage Generator
/// ・地面: 市街地=石畳(石畳タイルを真上から撮った画像を敷く)/ 平原・森=Terrain
/// ・盤面の外側に飾り(家・柵・木箱・樽・樫の木・苔岩・下草)を置く。盤面の中には置かない
/// ・マップチップセット(CSVの 1=通行不可 2=障害物)を作り、シーンの StageTileMapApplier に登録
/// ・「プレハブとして保存」で Assets/Resources/Stages/{名前}.prefab
/// 先に Tools > SLG > Meshyモデルを一括でプレハブにする を実行しておくこと。
/// このファイルは「Editor」フォルダに置くこと。
/// </summary>
public sealed class FieldStageGenerator : EditorWindow
{
    private enum FieldType { Town, Plain, Forest }

    private static readonly string[] TypeLabels = { "市街地(3D11)", "平原(3D12)", "森(3D13)" };
    private static readonly string[] TypeRootNames = { "3D11", "3D12", "3D13" };

    [SerializeField] private FieldType type = FieldType.Town;
    [SerializeField] private string rootName = "3D11";

    [SerializeField] private int gridWidth = 20;
    [SerializeField] private int gridHeight = 30;
    [SerializeField] private float cellSize = 1f;
    [SerializeField] private int marginCells = 12;
    [SerializeField] private float groundY = -0.03f;

    // モデル(「自動で探す」で入る)
    [SerializeField] private GameObject pathTile;
    [SerializeField] private GameObject boulder;
    [SerializeField] private GameObject cottage;
    [SerializeField] private GameObject fence;
    [SerializeField] private GameObject crate;
    [SerializeField] private GameObject barrel;
    [SerializeField] private GameObject oak;
    [SerializeField] private GameObject stoneWallChip;
    [SerializeField] private List<GameObject> undergrowth = new List<GameObject>();

    // Terrain(平原・森)
    [SerializeField] private TerrainLayer grassLayer;
    [SerializeField] private TerrainLayer grassLightLayer;
    [SerializeField] private TerrainLayer soilLayer;
    [SerializeField] private float hillHeight = 2.5f;

    // 市街地の地面
    [SerializeField] private bool bakePathTexture = true;
    [SerializeField] private Color outerGroundTint = new Color(0.78f, 0.76f, 0.73f);

    // 飾り
    [SerializeField, Range(0f, 3f)] private float decorDensity = 1f;
    [SerializeField] private bool keepSouthOpen = true;
    [SerializeField] private bool removeColliders = true;
    [SerializeField] private int seed = 1;

    [SerializeField] private string outputFolder = "Assets/Konno/FieldStages";
    [SerializeField] private string chipFolder = "Assets/Konno/MapChips";

    private Vector2 scroll;
    private System.Random rng;
    private readonly List<Vector3> placed = new List<Vector3>();

    [MenuItem("Tools/Field Stage Generator")]
    private static void Open() => GetWindow<FieldStageGenerator>("Field Stage Generator");

    // ================================================================ GUI

    private void OnGUI()
    {
        SerializedObject so = new SerializedObject(this);
        so.Update();
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUI.BeginChangeCheck();
        int t = GUILayout.Toolbar((int)type, TypeLabels);
        if (EditorGUI.EndChangeCheck())
        {
            type = (FieldType)t;
            rootName = TypeRootNames[t];
            AutoFind();
            ApplyTypeDefaults();
            so.Update();
        }

        Header("ステージ");
        Prop(so, "rootName", "プレハブ名(CSVの3D_Name)");
        Prop(so, "gridWidth", "Width(マス)");
        Prop(so, "gridHeight", "Height(マス)");
        Prop(so, "cellSize", "Cell Size");
        Prop(so, "marginCells", "盤面の外の広さ(マス)");
        Prop(so, "groundY", "地面の高さ(m)");

        Header("モデル(Meshyの小物プレハブ)");
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Meshyモデルをプレハブにする(初回)"))
            {
                MeshyPropSetup.BuildAllInPropsFolder();
                sizeCache.Clear();
                AutoFind();
                GUIUtility.ExitGUI(); // 重い処理のあとは画面の組み立てを打ち切る(レイアウトのエラー防止)
            }
            if (GUILayout.Button("モデル・地面の素材を自動で探す")) { AutoFind(); so.Update(); }
        }
        string missing = MissingModels();
        if (missing.Length > 0)
            EditorGUILayout.HelpBox(
                $"見つからないモデル: {missing}\n" +
                $"FBXを {MeshyPropSetup.PropsFolder} に入れて、左のボタンでプレハブにしてください。",
                MessageType.Warning);
        if (type == FieldType.Town)
        {
            Prop(so, "pathTile", "石畳タイル");
            Prop(so, "cottage", "家");
            Prop(so, "fence", "柵");
            Prop(so, "crate", "木箱");
            Prop(so, "barrel", "樽");
            Prop(so, "stoneWallChip", "石壁チップ(CSVの1。城のCastle_Wall)");
            Prop(so, "outerGroundTint", "盤面の外の地面の色");
            Prop(so, "bakePathTexture", "石畳は真上から撮った画像で敷く(軽い)");
        }
        else
        {
            Prop(so, "oak", "樫の木");
            Prop(so, "boulder", "苔岩");
            Prop(so, "fence", "柵(平原のみ)");
            Prop(so, "undergrowth", "下草(TerrainSampleの茂み・シダなど)");
            Prop(so, "grassLayer", "草のレイヤー");
            Prop(so, "grassLightLayer", "明るい草のレイヤー");
            Prop(so, "soilLayer", "土のレイヤー");
            Prop(so, "hillHeight", "外側の丘の高さ(m)");
        }

        Header("飾り(盤面の外だけ)");
        Prop(so, "decorDensity", "密度");
        Prop(so, "keepSouthOpen", "手前(カメラ側)は低い物だけにする");
        Prop(so, "removeColliders", "コライダーを外す");
        Prop(so, "seed", "シード(変えると配置が変わる)");

        Header("保存先");
        Prop(so, "outputFolder", "地面の素材など");
        Prop(so, "chipFolder", "マップチップセット");

        so.ApplyModifiedProperties();

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "同じ名前のオブジェクトがシーンにあれば作り直します(Ctrl+Zで戻せます)。ルートは(0,0,0)のまま動かさないでください。",
            MessageType.Info);
        // 重い処理やダイアログのあとは GUIUtility.ExitGUI() で描画を打ち切る(レイアウトのエラー防止)
        if (GUILayout.Button("生成", GUILayout.Height(32))) { Generate(); GUIUtility.ExitGUI(); }
        if (GUILayout.Button("プレハブとして保存(Resources/Stages)", GUILayout.Height(26))) { SaveAsPrefab(); GUIUtility.ExitGUI(); }
        if (GUILayout.Button("マップチップセットを作ってシーンに登録", GUILayout.Height(26))) { BuildChipSet(); GUIUtility.ExitGUI(); }

        EditorGUILayout.EndScrollView();
    }

    private static void Header(string label)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
    }

    private static void Prop(SerializedObject so, string name, string label) =>
        EditorGUILayout.PropertyField(so.FindProperty(name), new GUIContent(label), true);

    private void OnEnable()
    {
        if (pathTile == null && oak == null && boulder == null) AutoFind();
    }

    // ================================================================ 自動で探す

    private void AutoFind()
    {
        pathTile = FindPrefab("Stone_Path_Tile") ?? pathTile;
        boulder = FindPrefab("Mossy_Boulder") ?? boulder;
        cottage = FindPrefab("Stonehaven_Cottage") ?? cottage;
        fence = FindPrefab("Rustic_Wooden_Fence") ?? fence;
        crate = FindPrefab("Rustic_Wooden_Crate") ?? crate;
        barrel = FindPrefab("Rustic_Wooden_Barrel") ?? barrel;
        oak = FindPrefab("Ancient_Oak_Guardian") ?? oak;
        stoneWallChip = FindPrefab("Castle_Wall") ?? stoneWallChip;

        undergrowth.RemoveAll(g => g == null);
        if (undergrowth.Count == 0)
        {
            string[] names = type == FieldType.Forest
                ? new[] { "Bush_A", "Bush_B", "Fern_A", "Fern_B", "Fern_C", "Plant_A", "Plant_B" }
                : new[] { "Bush_A", "Heather_A", "Heather_B", "Grass_A", "Grass_C" };
            foreach (string n in names)
            {
                GameObject g = FindPrefab(n);
                if (g != null) undergrowth.Add(g);
            }
        }

        if (type == FieldType.Forest)
        {
            grassLayer = FindLayer("Grass_Moss_TerrainLayer") ?? FindLayer("Grass_A_TerrainLayer") ?? grassLayer;
            grassLightLayer = FindLayer("Grass_B_TerrainLayer_TFGrass") ?? FindLayer("Grass_B_TerrainLayer") ?? grassLightLayer;
            soilLayer = FindLayer("Muddy_TerrainLayer") ?? FindLayer("Soil_Rocks_TerrainLayer") ?? soilLayer;
        }
        else
        {
            grassLayer = FindLayer("Grass_B_TerrainLayer_TFGrass") ?? FindLayer("Grass_B_TerrainLayer") ?? grassLayer;
            grassLightLayer = FindLayer("Grass_B_TerrainLayer_TFGrassLight") ?? FindLayer("Grass_A_TerrainLayer") ?? grassLightLayer;
            soilLayer = FindLayer("Tidal_Pools_TerrainLayer_TFSoil") ?? FindLayer("Soil_Rocks_TerrainLayer") ?? soilLayer;
        }
    }

    // このタイプで使うのに見つかっていないモデル名の一覧
    private string MissingModels()
    {
        var names = new List<string>();
        if (type == FieldType.Town)
        {
            if (pathTile == null) names.Add("石畳タイル");
            if (cottage == null) names.Add("家");
            if (fence == null) names.Add("柵");
            if (crate == null) names.Add("木箱");
            if (barrel == null) names.Add("樽");
        }
        else
        {
            if (oak == null) names.Add("樫の木");
            if (boulder == null) names.Add("苔岩");
            if (type == FieldType.Plain && fence == null) names.Add("柵");
        }
        return string.Join("、", names);
    }

    private void ApplyTypeDefaults()
    {
        undergrowth.Clear();
        AutoFind();
        hillHeight = type == FieldType.Forest ? 1.5f : 2.5f;
        decorDensity = 1f;
    }

    private static GameObject FindPrefab(string exactName)
    {
        foreach (string guid in AssetDatabase.FindAssets($"{exactName} t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == exactName)
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }

    private static TerrainLayer FindLayer(string exactName)
    {
        foreach (string guid in AssetDatabase.FindAssets($"{exactName} t:TerrainLayer"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == exactName)
                return AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
        }
        return null;
    }

    // ================================================================ 生成

    private void Generate()
    {
        gridWidth = Mathf.Max(1, gridWidth);
        gridHeight = Mathf.Max(1, gridHeight);
        cellSize = Mathf.Max(0.1f, cellSize);
        marginCells = Mathf.Max(2, marginCells);
        EnsureFolder(outputFolder);

        GameObject old = GameObject.Find(rootName);
        if (old != null) Undo.DestroyObjectImmediate(old);
        GameObject root = new GameObject(rootName);
        Undo.RegisterCreatedObjectUndo(root, "Field Stage Generator");

        rng = new System.Random(seed);
        placed.Clear();
        sizeCache.Clear();

        Terrain terrain = null;
        if (type == FieldType.Town) BuildPavedGround(root.transform);
        else terrain = BuildTerrain(root.transform);

        Transform decor = Child(root.transform, "Decor");
        switch (type)
        {
            case FieldType.Town: DecorateTown(decor); break;
            case FieldType.Plain: DecorateNature(decor, terrain, false); break;
            case FieldType.Forest: DecorateNature(decor, terrain, true); break;
        }

        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root;
        Debug.Log($"Field Stage Generator: {TypeLabels[(int)type]} を生成しました({rootName} 盤面 {gridWidth}×{gridHeight})", root);
    }

    // ---------------------------------------------------------------- 市街地の地面

    private void BuildPavedGround(Transform root)
    {
        Texture2D top = null;
        if (pathTile != null && bakePathTexture)
            top = BakeTopView(pathTile, 512, $"{outputFolder}/{rootName}_PathTop.png");

        Material board = SaveLitMaterial($"{outputFolder}/{rootName}_Ground.mat", Color.white, top);
        Material outer = SaveLitMaterial($"{outputFolder}/{rootName}_GroundOuter.mat", outerGroundTint, top);
        if (top == null)
        {
            // 画像が無いときは石っぽい単色
            SetColor(board, new Color(0.62f, 0.58f, 0.52f));
            SetColor(outer, new Color(0.5f, 0.47f, 0.43f));
        }

        float m = marginCells * cellSize;
        float w = gridWidth * cellSize, h = gridHeight * cellSize;

        if (pathTile != null && !bakePathTexture)
        {
            // 石畳タイルのモデルを盤面に並べる(見た目は良いが重い)
            Transform tiles = Child(root, "PathTiles");
            Vector3 fit = FitScale(pathTile, cellSize, 0f);
            for (int x = 0; x < gridWidth; x++)
            for (int z = 0; z < gridHeight; z++)
            {
                Vector3 pos = new Vector3((x + 0.5f) * cellSize, groundY - 0.06f * fit.y, (z + 0.5f) * cellSize);
                Spawn(pathTile, tiles, pos, rng.Next(4) * 90f, fit);
            }
        }
        else
        {
            Quad(root, "Ground", board, 0f, 0f, w, h, groundY);
        }
        Quad(root, "GroundOuter", outer, -m, -m, w + m, h + m, groundY - 0.01f);
    }

    // 平らな四角形(UVは1マス=1枚)
    private void Quad(Transform parent, string name, Material mat, float x0, float z0, float x1, float z1, float y)
    {
        Mesh mesh = new Mesh { name = $"{rootName}_{name}" };
        mesh.SetVertices(new List<Vector3>
        {
            new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1), new Vector3(x1, 0f, z1), new Vector3(x1, 0f, z0)
        });
        mesh.SetUVs(0, new List<Vector2>
        {
            new Vector2(x0, z0) / cellSize, new Vector2(x0, z1) / cellSize,
            new Vector2(x1, z1) / cellSize, new Vector2(x1, z0) / cellSize
        });
        mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        mesh = SaveAsset(mesh, $"{outputFolder}/{rootName}_{name}.asset");

        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = new Vector3(0f, y, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        MeshRenderer r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    // モデルを真上から正射影で撮影して、1マス分の地面テクスチャにする
    private Texture2D BakeTopView(GameObject prefab, int res, string path)
    {
        GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        temp.transform.position = new Vector3(0f, -5000f, 0f);
        Bounds b = RendererBounds(temp);

        GameObject camGo = new GameObject("BakeCamera");
        Camera cam = camGo.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = Mathf.Max(b.size.x, b.size.z) * 0.5f;
        cam.aspect = 1f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.4f, 0.38f, 0.35f);
        cam.nearClipPlane = 0.01f;
        cam.farClipPlane = b.size.y + 4f;
        camGo.transform.position = b.center + Vector3.up * (b.extents.y + 1f);
        camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // 画像の上 = +Z

        GameObject lightGo = new GameObject("BakeLight");
        Light light = lightGo.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        lightGo.transform.rotation = Quaternion.Euler(65f, -30f, 0f);

        RenderTexture rt = RenderTexture.GetTemporary(res, res, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
        RenderTexture prev = RenderTexture.active;
        Texture2D tex = new Texture2D(res, res, TextureFormat.RGB24, false);
        try
        {
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            DestroyImmediate(tex);
            DestroyImmediate(camGo);
            DestroyImmediate(lightGo);
            DestroyImmediate(temp);
        }

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(path) is TextureImporter ti)
        {
            ti.wrapMode = TextureWrapMode.Repeat;
            ti.maxTextureSize = res;
            ti.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ---------------------------------------------------------------- 平原・森の地面

    private Terrain BuildTerrain(Transform root)
    {
        float m = marginCells * cellSize;
        Vector3 size = new Vector3(gridWidth * cellSize + m * 2f, Mathf.Max(4f, hillHeight * 3f), gridHeight * cellSize + m * 2f);

        string tdPath = $"{outputFolder}/{rootName}_TerrainData.asset";
        TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath);
        if (td == null)
        {
            td = new TerrainData();
            AssetDatabase.CreateAsset(td, tdPath);
        }
        td.heightmapResolution = 129;
        td.alphamapResolution = 256;
        td.size = size;

        float offset = seed * 11.3f;

        // 高さ: 盤面とその周囲2マスは平ら(高さ0)、外へ向かってなだらかな丘
        int hr = td.heightmapResolution;
        float[,] heights = new float[hr, hr];
        for (int iz = 0; iz < hr; iz++)
        for (int ix = 0; ix < hr; ix++)
        {
            float x = ix / (hr - 1f) * size.x - m;
            float z = iz / (hr - 1f) * size.z - m;
            float d = OutsideDistance(x, z);
            float ramp = Smooth(2f * cellSize, m * 0.8f, d);
            if (keepSouthOpen && z < 0f) ramp *= 0.35f; // 手前は低く
            float n = Mathf.PerlinNoise(x / 9f + offset, z / 9f - offset);
            heights[iz, ix] = Mathf.Clamp01(ramp * (0.4f + 0.6f * n) * hillHeight / size.y);
        }
        td.SetHeights(0, 0, heights);

        // 塗り: 草・明るい草・土
        var layers = new List<TerrainLayer>();
        if (grassLayer != null) layers.Add(grassLayer);
        if (grassLightLayer != null) layers.Add(grassLightLayer);
        if (soilLayer != null) layers.Add(soilLayer);
        td.terrainLayers = layers.ToArray();

        if (layers.Count > 0)
        {
            int ar = td.alphamapResolution;
            int lc = td.alphamapLayers;
            float[,,] map = new float[ar, ar, lc];
            bool forest = type == FieldType.Forest;
            for (int iz = 0; iz < ar; iz++)
            for (int ix = 0; ix < ar; ix++)
            {
                float x = (ix + 0.5f) / ar * size.x - m;
                float z = (iz + 0.5f) / ar * size.z - m;
                float n1 = Mathf.PerlinNoise(x / 6f + offset, z / 6f + offset);
                float n2 = Mathf.PerlinNoise(x / 11f - offset, z / 11f + offset * 0.5f);
                float soil = Smooth(forest ? 0.5f : 0.62f, forest ? 0.75f : 0.85f, n1) * (forest ? 0.6f : 0.25f);
                float light = Smooth(0.4f, 0.7f, n2) * (forest ? 0.35f : 0.6f) * (1f - soil);
                float grass = Mathf.Clamp01(1f - soil - light);

                float[] w = new float[lc];
                int li = 0;
                if (grassLayer != null) w[li++] = grass;
                if (grassLightLayer != null) w[li++] = light;
                if (soilLayer != null) w[li++] = soil;
                float sum = 0f;
                foreach (float v in w) sum += v;
                if (sum <= 0.0001f) { w[0] = 1f; sum = 1f; }
                for (int k = 0; k < lc; k++) map[iz, ix, k] = w[k] / sum;
            }
            td.SetAlphamaps(0, 0, map);
        }
        EditorUtility.SetDirty(td);

        GameObject tgo = Terrain.CreateTerrainGameObject(td);
        tgo.name = "Terrain";
        tgo.transform.SetParent(root, false);
        tgo.transform.localPosition = new Vector3(-m, groundY, -m);
        if (removeColliders)
        {
            TerrainCollider tc = tgo.GetComponent<TerrainCollider>();
            if (tc != null) DestroyImmediate(tc);
        }
        Terrain terrain = tgo.GetComponent<Terrain>();
        terrain.drawInstanced = true;
        return terrain;
    }

    // ---------------------------------------------------------------- 飾り(市街地)

    private void DecorateTown(Transform parent)
    {
        Transform houses = Child(parent, "Houses");
        Transform fences = Child(parent, "Fences");
        Transform props = Child(parent, "Props");
        float w = gridWidth * cellSize, h = gridHeight * cellSize, m = marginCells * cellSize;

        // 家並み: 左・右・奥の辺に2列。手前は開けておく
        if (cottage != null)
        {
            float spacing = 3.2f * cellSize / Mathf.Max(0.3f, decorDensity);
            float[] rows = { 2.4f * cellSize, 5.8f * cellSize };
            foreach (float d in rows)
            {
                if (d > m - 1.5f * cellSize) continue;
                HouseRow(houses, props, new Vector3(-d, 0f, -m * 0.5f), Vector3.forward, h + m * 1.5f, spacing, 90f);   // 左
                HouseRow(houses, props, new Vector3(w + d, 0f, -m * 0.5f), Vector3.forward, h + m * 1.5f, spacing, -90f); // 右
                HouseRow(houses, props, new Vector3(-m * 0.5f, 0f, h + d), Vector3.right, w + m, spacing, 180f);        // 奥
                if (!keepSouthOpen)
                    HouseRow(houses, props, new Vector3(-m * 0.5f, 0f, -d), Vector3.right, w + m, spacing, 0f);           // 手前
            }
        }

        // 手前の柵(低いのでカメラの邪魔にならない)
        if (fence != null)
        {
            Vector3 fit = FitScale(fence, cellSize * 1.02f, 0f, true);
            for (float x = 0.5f * cellSize; x < w; x += cellSize)
            {
                if (rng.NextDouble() < 0.18) continue; // ところどころ切れ目
                Spawn(fence, fences, new Vector3(x, groundY, -1.3f * cellSize), 0f, fit);
            }
        }

        // 手前の空き地にも木箱・樽を少し
        int extra = Mathf.RoundToInt(6 * decorDensity);
        for (int i = 0; i < extra; i++)
        {
            Vector3 p = new Vector3(Rand(-m * 0.6f, w + m * 0.6f), groundY, Rand(-m * 0.7f, -2.2f * cellSize));
            PropCluster(props, p, 1 + rng.Next(3));
        }
    }

    private void HouseRow(Transform houses, Transform props, Vector3 start, Vector3 dir, float length, float spacing, float faceYaw)
    {
        for (float s = 0f; s < length; s += spacing * Rand(0.85f, 1.2f))
        {
            Vector3 side = Vector3.Cross(Vector3.up, dir).normalized;
            Vector3 p = start + dir * s + side * Rand(-0.5f, 0.5f) * cellSize;
            p.y = groundY;
            if (OutsideDistance(p.x, p.z) < 1.6f * cellSize) continue;
            if (TooClose(p, 2.1f * cellSize)) continue;

            float fp = Rand(2.1f, 2.7f) * cellSize;
            Vector3 fit = FitScale(cottage, fp, 0f);
            float yaw = faceYaw + (rng.Next(3) - 1) * 90f * (rng.NextDouble() < 0.25 ? 1f : 0f);
            Spawn(cottage, houses, p, yaw, fit);
            placed.Add(p);

            // 家の脇に木箱や樽
            if (rng.NextDouble() < 0.6 * decorDensity)
                PropCluster(props, p + side * fp * 0.75f + dir * Rand(-0.6f, 0.6f) * cellSize, 1 + rng.Next(3));
        }
    }

    private void PropCluster(Transform parent, Vector3 center, int count)
    {
        for (int i = 0; i < count; i++)
        {
            GameObject g = rng.NextDouble() < 0.5 ? crate : barrel;
            if (g == null) g = crate ?? barrel;
            if (g == null) return;
            Vector3 p = center + new Vector3(Rand(-0.6f, 0.6f), 0f, Rand(-0.6f, 0.6f)) * cellSize;
            p.y = groundY;
            if (OutsideDistance(p.x, p.z) < 0.7f * cellSize) continue;
            Spawn(g, parent, p, Rand(0f, 360f), FitScale(g, Rand(0.65f, 0.8f) * cellSize, 0f));
        }
    }

    // ---------------------------------------------------------------- 飾り(平原・森)

    private void DecorateNature(Transform parent, Terrain terrain, bool forest)
    {
        Transform trees = Child(parent, "Trees");
        Transform rocks = Child(parent, "Rocks");
        Transform plants = Child(parent, "Plants");
        float w = gridWidth * cellSize, h = gridHeight * cellSize, m = marginCells * cellSize;
        float area = (w + 2f * m) * (h + 2f * m) - w * h;

        // 木
        if (oak != null)
        {
            int count = Mathf.RoundToInt(area * (forest ? 0.11f : 0.018f) * decorDensity);
            float minDist = (forest ? 1.7f : 3.2f) * cellSize;
            Scatter(count, minDist, forest ? 1.4f : 2.5f, p =>
            {
                bool south = p.z < 0f;
                if (keepSouthOpen && south && OutsideDistance(p.x, p.z) < (forest ? 5f : 7f) * cellSize && rng.NextDouble() < 0.85)
                    return false; // 手前の近くには大きな木を置かない
                float fp = (forest ? Rand(1.8f, 3.2f) : Rand(2f, 3f)) * cellSize;
                float ht = fp * Rand(1.15f, 1.45f);
                Spawn(oak, trees, OnGround(p, terrain), Rand(0f, 360f), FitScale(oak, fp, ht));
                return true;
            });
        }

        // 岩
        if (boulder != null)
        {
            int count = Mathf.RoundToInt(area * (forest ? 0.02f : 0.012f) * decorDensity);
            Scatter(count, 1.3f * cellSize, 0.8f, p =>
            {
                float fp = Rand(0.9f, 2.2f) * cellSize;
                Spawn(boulder, rocks, OnGround(p, terrain) - Vector3.up * 0.05f, Rand(0f, 360f), FitScale(boulder, fp, fp * Rand(0.45f, 0.8f)));
                return true;
            });
        }

        // 下草(盤面のすぐ外から)
        if (undergrowth.Count > 0)
        {
            var list = undergrowth.FindAll(g => g != null);
            int count = Mathf.RoundToInt(area * (forest ? 0.16f : 0.07f) * decorDensity);
            Scatter(count, 0.45f * cellSize, 0.5f, p =>
            {
                GameObject g = list[rng.Next(list.Count)];
                Spawn(g, plants, OnGround(p, terrain), Rand(0f, 360f), Vector3.one * Rand(0.8f, 1.3f));
                return true;
            }, false);
        }

        // 平原: 左右の外側に柵の列
        if (!forest && fence != null)
        {
            Transform fences = Child(parent, "Fences");
            Vector3 fit = FitScale(fence, cellSize * 1.02f, 0f, true);
            foreach (float x in new[] { -2.5f * cellSize, w + 2.5f * cellSize })
            {
                float z0 = Rand(2f, 6f) * cellSize, z1 = h - Rand(2f, 6f) * cellSize;
                for (float z = z0; z < z1; z += cellSize)
                {
                    if (rng.NextDouble() < 0.12) continue;
                    Spawn(fence, fences, OnGround(new Vector3(x, 0f, z), terrain), 90f, fit);
                }
            }
        }
    }

    // 盤面の外にランダムに置く。place が false を返したらその場所は使わない
    private void Scatter(int count, float minDist, float minOutside, System.Func<Vector3, bool> place, bool remember = true)
    {
        float m = marginCells * cellSize;
        float w = gridWidth * cellSize, h = gridHeight * cellSize;
        int done = 0;
        for (int attempt = 0; attempt < count * 25 && done < count; attempt++)
        {
            Vector3 p = new Vector3(Rand(-m, w + m), groundY, Rand(-m, h + m));
            if (OutsideDistance(p.x, p.z) < minOutside * cellSize) continue;
            if (remember && TooClose(p, minDist)) continue;
            if (!place(p)) continue;
            if (remember) placed.Add(p);
            done++;
        }
    }

    // ================================================================ マップチップセット

    private void BuildChipSet()
    {
        EnsureFolder(chipFolder);
        sizeCache.Clear();
        var chips = new List<TileChipSet.Chip>();

        switch (type)
        {
            case FieldType.Town:
            {
                var wall = new TileChipSet.Chip { value = 1, note = "通行不可(石壁・家)" };
                if (stoneWallChip != null)
                {
                    // 市街地の壁は低い石垣にする(城の壁のままだと高すぎて盤面を隠す)
                    wall.prefab = stoneWallChip;
                    wall.scale = FitScale(stoneWallChip, cellSize, 1.3f * cellSize);
                    wall.scale.x = wall.scale.z = 1f; // 横は1マスぴったりのまま
                }
                else if (crate != null) { wall.prefab = crate; wall.randomRotate = true; wall.scale = FitScale(crate, 0.95f * cellSize, 1.5f * cellSize); }
                if (cottage != null)
                {
                    wall.bigPrefab = cottage;
                    wall.bigSize = 2;
                    wall.bigScale = FitScale(cottage, 1.9f * cellSize, 0f);
                    wall.bigRandomRotate = true;
                }
                chips.Add(wall);

                var obstacle = new TileChipSet.Chip { value = 2, note = "障害物(木箱・樽)", randomRotate = true, scaleJitter = 0.08f };
                obstacle.prefab = crate != null ? crate : barrel;
                if (crate != null && barrel != null) obstacle.variants.Add(barrel);
                if (obstacle.prefab != null) obstacle.scale = FitScale(obstacle.prefab, 0.82f * cellSize, 0f);
                chips.Add(obstacle);
                break;
            }
            case FieldType.Plain:
            {
                var rock = new TileChipSet.Chip { value = 1, note = "通行不可(大岩)", prefab = boulder, randomRotate = true, scaleJitter = 0.1f };
                if (boulder != null)
                {
                    rock.scale = FitScale(boulder, 1.2f * cellSize, 0.95f * cellSize);
                    rock.bigPrefab = boulder;
                    rock.bigScale = FitScale(boulder, 2.3f * cellSize, 1.5f * cellSize);
                    rock.bigRandomRotate = true;
                }
                chips.Add(rock);

                var tree = new TileChipSet.Chip { value = 2, note = "障害物(木)", prefab = oak, randomRotate = true, scaleJitter = 0.12f };
                if (oak != null) tree.scale = FitScale(oak, 1.4f * cellSize, 1.8f * cellSize);
                chips.Add(tree);
                break;
            }
            case FieldType.Forest:
            {
                var tree = new TileChipSet.Chip { value = 1, note = "通行不可(木の密集)", prefab = oak, randomRotate = true, scaleJitter = 0.15f };
                if (oak != null)
                {
                    tree.scale = FitScale(oak, 1.6f * cellSize, 2.4f * cellSize);
                    tree.bigPrefab = oak;
                    tree.bigScale = FitScale(oak, 2.8f * cellSize, 3.8f * cellSize);
                    tree.bigRandomRotate = true;
                }
                chips.Add(tree);

                var rock = new TileChipSet.Chip { value = 2, note = "障害物(岩)", prefab = boulder, randomRotate = true, scaleJitter = 0.1f };
                if (boulder != null) rock.scale = FitScale(boulder, 1.0f * cellSize, 0.7f * cellSize);
                chips.Add(rock);
                break;
            }
        }

        string path = $"{chipFolder}/{rootName}_FieldChips.asset";
        TileChipSet set = AssetDatabase.LoadAssetAtPath<TileChipSet>(path);
        if (set == null)
        {
            set = CreateInstance<TileChipSet>();
            AssetDatabase.CreateAsset(set, path);
        }
        set.EditorSet(rootName, cellSize, chips);
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();

        int registered = RegisterToScene(set);
        EditorGUIUtility.PingObject(set);
        Debug.Log($"Field Stage Generator: マップチップセット {path} を作りました" +
                  (registered > 0 ? $"(シーンの StageTileMapApplier {registered}個に登録)" : "(シーンに StageTileMapApplier がないので登録はしていません)"), set);
    }

    // 開いているシーンの StageTileMapApplier に登録する(同じフィールド名の古いセットは外す)
    private static int RegisterToScene(TileChipSet set)
    {
        int count = 0;
        foreach (StageTileMapApplier applier in Object.FindObjectsByType<StageTileMapApplier>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            SerializedObject so = new SerializedObject(applier);
            SerializedProperty list = so.FindProperty("chipSets");
            for (int i = list.arraySize - 1; i >= 0; i--)
            {
                var existing = list.GetArrayElementAtIndex(i).objectReferenceValue as TileChipSet;
                if (existing == null || existing == set || existing.FieldName == set.FieldName)
                    list.DeleteArrayElementAtIndex(i);
            }
            list.arraySize++;
            list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = set;
            so.ApplyModifiedProperties();
            count++;
        }
        return count;
    }

    // ================================================================ 保存

    private void SaveAsPrefab()
    {
        GameObject root = GameObject.Find(rootName);
        if (root == null)
        {
            EditorUtility.DisplayDialog("Field Stage Generator", $"シーンに「{rootName}」がありません。先に生成してください。", "OK");
            return;
        }
        if (root.transform.position != Vector3.zero &&
            !EditorUtility.DisplayDialog("Field Stage Generator", "ルートの位置が(0,0,0)ではありません。グリッドとずれますが保存しますか?", "保存", "やめる"))
            return;

        EnsureFolder("Assets/Resources/Stages");
        string path = $"Assets/Resources/Stages/{rootName}.prefab";
        if (File.Exists(path) &&
            !EditorUtility.DisplayDialog("Field Stage Generator", $"{path} を上書きしますか?", "上書き", "やめる"))
            return;

        PrefabUtility.SaveAsPrefabAssetAndConnect(root, path, InteractionMode.UserAction);
        Debug.Log($"Field Stage Generator: 保存しました {path}", root);
    }

    // ================================================================ 補助

    // プレハブの見た目の大きさ(プレハブ本来の倍率込み)を測り、
    // 横幅 footprint(m)・高さ height(m)になる「プレハブに対する倍率」を返す。
    // height=0 なら縦横同じ倍率。alongX=true なら横幅をX方向の長さで測る(柵など)
    private static Vector3 FitScale(GameObject prefab, float footprint, float height, bool alongX = false)
    {
        Vector3 size = PrefabSize(prefab);
        float baseSize = alongX ? size.x : Mathf.Max(size.x, size.z);
        float s = footprint / Mathf.Max(0.001f, baseSize);
        float sy = height > 0f ? height / Mathf.Max(0.001f, size.y) : s;
        return new Vector3(s, sy, s);
    }

    private static readonly Dictionary<GameObject, Vector3> sizeCache = new Dictionary<GameObject, Vector3>();

    private static Vector3 PrefabSize(GameObject prefab)
    {
        if (sizeCache.TryGetValue(prefab, out Vector3 cached)) return cached;
        GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        Vector3 size = RendererBounds(temp).size;
        DestroyImmediate(temp);
        sizeCache[prefab] = size;
        return size;
    }

    private static Bounds RendererBounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // scale はプレハブ本来の大きさに対する倍率(FitScale の結果など)
    private void Spawn(GameObject prefab, Transform parent, Vector3 localPos, float yaw, Vector3 scale)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        go.transform.localScale = Vector3.Scale(prefab.transform.localScale, scale);
        if (removeColliders)
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
    }

    private Vector3 OnGround(Vector3 p, Terrain terrain)
    {
        if (terrain == null) return new Vector3(p.x, groundY, p.z);
        Vector3 world = terrain.transform.parent.TransformPoint(new Vector3(p.x, 0f, p.z));
        float y = terrain.SampleHeight(world) + terrain.transform.localPosition.y;
        return new Vector3(p.x, y, p.z);
    }

    // 盤面の矩形から外側へ何m離れているか(盤面内は0)
    private float OutsideDistance(float x, float z)
    {
        float w = gridWidth * cellSize, h = gridHeight * cellSize;
        float dx = Mathf.Max(-x, x - w, 0f);
        float dz = Mathf.Max(-z, z - h, 0f);
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    private bool TooClose(Vector3 p, float minDist)
    {
        float sq = minDist * minDist;
        foreach (Vector3 q in placed)
        {
            float dx = p.x - q.x, dz = p.z - q.z;
            if (dx * dx + dz * dz < sq) return true;
        }
        return false;
    }

    private float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    private static float Smooth(float a, float b, float v)
    {
        float t = Mathf.Clamp01((v - a) / (b - a));
        return t * t * (3f - 2f * t);
    }

    private static Transform Child(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static Material SaveLitMaterial(string path, Color color, Texture tex)
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        SetColor(mat, color);
        if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static void SetColor(Material mat, Color c)
    {
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
    }

    private static Mesh SaveAsset(Mesh mesh, string path)
    {
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            existing.Clear();
            EditorUtility.CopySerialized(mesh, existing);
            DestroyImmediate(mesh);
            EditorUtility.SetDirty(existing);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
    }
}
#endif