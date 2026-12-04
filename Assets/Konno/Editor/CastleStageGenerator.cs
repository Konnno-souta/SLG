#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// SRPG風の城(屋内)ステージを、床・壁・絨毯・柱のプレハブから自動で組み立てるエディタ拡張。
/// メニュー: Tools > Castle Stage Generator
/// ・プレハブの大きさを自動で測って1マスに合わせる(パックの寸法が分からなくても使える)
/// ・床の明るさムラ(3段階)、中央の赤い絨毯、壁、四隅の柱、扉、壁際の小物
/// ・「プレハブとして保存」で Assets/Resources/Stages/{名前}.prefab を作る(BattleStageLoaderが読む)
/// このファイルは「Editor」という名前のフォルダの中に置くこと。
/// 生成の基準点(ルートの位置)= マス(0,0)の角。ルートは(0,0,0)に置いたまま使う。
/// </summary>
public sealed class CastleStageGenerator : EditorWindow
{
    private const string MatSuffix = "_CS";

    // ------------------------------------------------------------ 設定
    [SerializeField] private string rootName = "3D10";

    [SerializeField] private int gridWidth = 20;
    [SerializeField] private int gridHeight = 30;
    [SerializeField] private float cellSize = 1f;
    [SerializeField] private int outerFloorCells = 2;
    [SerializeField] private float floorTop = -0.03f;

    [SerializeField] private List<GameObject> floorPrefabs = new List<GameObject>();
    [SerializeField] private bool autoFitFloor = true;
    [SerializeField] private bool randomRotateFloor = true;

    [SerializeField] private GameObject wallPrefab;
    [SerializeField] private int wallSegmentCells = 2;
    [SerializeField] private float wallHeightMul = 1f;
    [SerializeField] private bool flipWall = false;
    [SerializeField] private bool wallNorth = true;
    [SerializeField] private bool wallSouth = false;
    [SerializeField] private bool wallEast = true;
    [SerializeField] private bool wallWest = true;
    [SerializeField] private GameObject doorPrefab;
    [SerializeField] private float doorOpeningCells = 2f;
    [SerializeField] private float doorSideGap = 0f;
    [SerializeField] private bool doorFitWallHeight = true;
    [SerializeField] private float doorHeightMul = 1f;
    [SerializeField] private bool doorFitWallThickness = true;
    [SerializeField] private float doorThicknessMul = 1f;
    [SerializeField, Range(-1f, 1f)] private float doorDepthAlign = 0f;
    [SerializeField] private float doorOffset = 0f;


    [SerializeField] private GameObject pillarPrefab;
    [SerializeField] private float pillarSizeCells = 0.8f;
    [SerializeField] private bool cornerPillars = true;
    [SerializeField] private bool interiorPillars = false;
    [SerializeField] private int pillarSpacing = 4;
    [SerializeField] private int pillarDistanceFromCarpet = 2;

    [SerializeField] private bool carpet = true;
    [SerializeField] private int carpetWidthCells = 2;
    [SerializeField] private Color carpetColor = new Color(0.55f, 0.07f, 0.08f);
    [SerializeField] private Color carpetBorderColor = new Color(0.85f, 0.65f, 0.2f);

    [SerializeField] private List<GameObject> wallProps = new List<GameObject>();
    [SerializeField] private int propEverySegments = 2;
    [SerializeField] private float propHeight = 0f;
    [SerializeField] private float propScale = 1f;
    [SerializeField] private bool torchFire = true;
    [SerializeField] private Vector3 flameOffset = Vector3.zero;
    [SerializeField] private float flameSize = 1f;
    [SerializeField] private bool torchLights = true;
    [SerializeField] private int lightEveryTorches = 1;

    [SerializeField] private bool tint = true;
    [SerializeField] private Color floorTint = new Color(1.2f, 1.15f, 1.05f);
    [SerializeField] private Color wallTint = new Color(1.1f, 1.05f, 1f);
    [SerializeField] private float floorVariation = 0.12f;
    [SerializeField] private float variationScale = 5f;
    [SerializeField] private string outputFolder = "Assets/Konno/CastleMaterials";

    // 障害物の壁(盤面内。通行不可になる)
    [System.Serializable]
    private sealed class ObstacleSpec
    {
        [Tooltip("左下(手前・左)のマス")] public Vector2Int cell = new Vector2Int(2, 10);
        [Tooltip("横(X)×縦(Z)のマス数")] public Vector2Int size = new Vector2Int(3, 2);
        [Tooltip("壁の高さ(部屋の壁に対する倍率)")] public float heightMul = 1f;
    }
    [SerializeField] private List<ObstacleSpec> obstacles = new List<ObstacleSpec> { new ObstacleSpec() };
    [SerializeField] private bool obstacleCollider = true;

    // マップチップ(タイル配置CSV用)
    [SerializeField] private string chipFolder = "Assets/Konno/MapChips";
    [SerializeField] private float chipWallHeightMul = 1f;
    [SerializeField] private float chipObstacleHeightMul = 0.45f;
    [Tooltip("オン: 盤面のふち(CSVの外周の1・2)にはチップを置かない(通れないのはCSVどおり)")]
    [SerializeField] private bool hideChipsOnBoardEdge = true;

    // 外周(カメラに映る部屋の外側)
    [SerializeField] private bool buildOuter = true;
    [SerializeField] private int outerMarginCells = 12;
    [SerializeField] private int outerTileCells = 2;
    [SerializeField] private Color outerTint = new Color(0.78f, 0.75f, 0.72f);
    [SerializeField] private bool outerFloorWhereNoWall = true;
    [SerializeField] private bool voidGround = true;
    [SerializeField] private Color voidColor = new Color(0.06f, 0.055f, 0.05f);

    // 屋内(城の中の広間)
    [Tooltip("オン: 城の中の広間として作る(壁の外は暗闇、壁を高く、付け柱と垂れ幕、手前に列柱、黒いもや)\nオフ: 屋外(壁の向こうに城の棟・塔、手前にテラスと大階段)")]
    [SerializeField] private bool interiorMode = true;
    [Tooltip("屋内のとき、壁の高さに掛ける倍率")]
    [SerializeField] private float interiorWallBoost = 1.8f;
    [SerializeField] private Color interiorDarkColor = new Color(0.015f, 0.015f, 0.02f);
    [Tooltip("壁沿いに付け柱と垂れ幕を交互に並べる")]
    [SerializeField] private bool wallPilasters = true;
    [SerializeField] private bool wallBanners = true;
    [SerializeField] private Color bannerColor = new Color(0.5f, 0.06f, 0.08f);
    [SerializeField] private int pilasterSpacingCells = 8;
    [SerializeField] private int bannerSpacingCells = 8;
    [Tooltip("垂れ幕の長さ(壁の高さに対する割合)")]
    [SerializeField, Range(0.15f, 0.6f)] private float bannerHeightRatio = 0.32f;
    [Tooltip("壁のない手前に、柱の列(列柱)を立てる。カメラ側の盤面を隠しやすいので初期値はオフ")]
    [SerializeField] private bool frontColonnade = false;
    [SerializeField] private Color interiorFogColor = new Color(0.02f, 0.02f, 0.025f);
    [SerializeField] private float interiorFogStart = 22f;
    [SerializeField] private float interiorFogEnd = 60f;
    [Tooltip("カメラが壁より外に出たら、その辺の壁と壁際の飾りを半透明にする(StageWallFader)")]
    [SerializeField] private bool fadeWallsFromOutside = true;

    // 外周の建築(屋外のとき。壁の向こうが平らな面に見えないように)
    [Tooltip("壁の上に胸壁、壁の向こうに城の棟(屋根付き)と塔を建てる")]
    [SerializeField] private bool castleSkyline = true;
    [SerializeField] private float hallHeightMin = 2.5f;
    [SerializeField] private float hallHeightMax = 6f;
    [SerializeField] private Color castleRoofColor = new Color(0.22f, 0.27f, 0.38f);
    [Tooltip("壁のない手前に、手すりのテラスと下りの大階段を作る")]
    [SerializeField] private bool southTerrace = true;
    [SerializeField] private int terraceCells = 3;
    [SerializeField] private int stairSteps = 10;
    [Tooltip("ステージにもやを付ける(StageAtmosphere)。遠くの外周をかすませる")]
    [SerializeField] private bool castleFog = true;
    [SerializeField] private Color castleFogColor = new Color(0.6f, 0.62f, 0.66f);
    [SerializeField] private float castleFogStart = 30f;
    [SerializeField] private float castleFogEnd = 80f;

    [SerializeField] private bool removeColliders = true;
    [SerializeField] private int seed = 1;

    private Vector2 scroll;
    private readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();

    /// <summary>Castle Door Builder が、作った城門を「扉」欄に入れるために呼ぶ。</summary>
    public void SetDoorPrefab(GameObject prefab)
    {
        doorPrefab = prefab;
        Repaint();
    }

    [MenuItem("Tools/Castle Stage Generator")]
    private static void Open() => GetWindow<CastleStageGenerator>("Castle Stage Generator");

    // ------------------------------------------------------------ GUI

    private void OnGUI()
    {
        SerializedObject so = new SerializedObject(this);
        so.Update();
        scroll = EditorGUILayout.BeginScrollView(scroll);

        Header("ステージ");
        Prop(so, "rootName", "プレハブ名(CSVの3D_Name)");
        Prop(so, "gridWidth", "Width(マス)");
        Prop(so, "gridHeight", "Height(マス)");
        Prop(so, "cellSize", "Cell Size");
        Prop(so, "outerFloorCells", "盤面の外の床(マス)");
        Prop(so, "floorTop", "床の上面の高さ(m)");

        Header("床");
        Prop(so, "floorPrefabs", "床タイルのプレハブ(複数可)");
        Prop(so, "autoFitFloor", "1マスの大きさに自動で合わせる");
        Prop(so, "randomRotateFloor", "90度単位でランダムに回す");

        Header("壁(南=カメラ側は初期値オフ)");
        Prop(so, "wallPrefab", "壁のプレハブ");
        Prop(so, "wallSegmentCells", "壁1枚の長さ(マス)");
        Prop(so, "wallHeightMul", "壁の高さ(倍率)");
        Prop(so, "flipWall", "壁の表裏を反転");
        Prop(so, "wallNorth", "北(奥)");
        Prop(so, "wallEast", "東(右)");
        Prop(so, "wallWest", "西(左)");
        Prop(so, "wallSouth", "南(手前)");
        Prop(so, "doorPrefab", "扉(北の壁の中央。任意)");
        if (GUILayout.Button("城門を作る(Castle Door Builder を開く)")) CastleDoorBuilder.OpenWindow();
        Prop(so, "doorOpeningCells", "扉の横幅(マス)。左右の壁はこの幅だけ空ける");
        Prop(so, "doorSideGap", "扉と左右の壁のすき間(m)");
        Prop(so, "doorFitWallHeight", "扉の高さを壁に合わせる");
        Prop(so, "doorHeightMul", "扉の高さ(倍率)");
        Prop(so, "doorFitWallThickness", "扉の厚みを壁に合わせる");
        Prop(so, "doorThicknessMul", "扉の厚み(倍率)");
        Prop(so, "doorDepthAlign", "扉の前後(-1=内側の面に揃える 1=外側の面に揃える)");
        Prop(so, "doorOffset", "扉の前後の微調整(m。+で奥へ)");

        Header("柱");
        Prop(so, "pillarPrefab", "柱のプレハブ");
        Prop(so, "pillarSizeCells", "柱の太さ(マス)");
        Prop(so, "cornerPillars", "四隅に置く");
        Prop(so, "interiorPillars", "絨毯の両側に並べる(盤面内)");
        Prop(so, "pillarSpacing", "柱の間隔(マス)");
        Prop(so, "pillarDistanceFromCarpet", "絨毯からの距離(マス)");

        Header("絨毯");
        Prop(so, "carpet", "中央に絨毯を敷く");
        Prop(so, "carpetWidthCells", "絨毯の幅(マス)");
        Prop(so, "carpetColor", "絨毯の色");
        Prop(so, "carpetBorderColor", "縁取りの色");

        Header("壁際の小物(たいまつ等。任意)");
        Prop(so, "wallProps", "小物のプレハブ");
        Prop(so, "propEverySegments", "何枚の壁ごとに置くか");
        Prop(so, "propHeight", "置く高さ(m)");
        Prop(so, "propScale", "大きさ(倍率)");
        Prop(so, "torchFire", "松明に火を付ける(TorchFlame)");
        Prop(so, "flameOffset", "火の位置の調整(m。X=右 Y=上 Z=部屋側)");
        Prop(so, "flameSize", "火の大きさ(倍率)");
        Prop(so, "torchLights", "灯り(点光源)も付ける");
        Prop(so, "lightEveryTorches", "灯りは何本に1つ(重いときは2〜3)");

        Header("色(明るいマテリアルを別ファイルで作成)");
        Prop(so, "tint", "色を調整する");
        Prop(so, "floorTint", "床の色(乗算)");
        Prop(so, "wallTint", "壁・柱の色(乗算)");
        Prop(so, "floorVariation", "床の明るさムラ");
        Prop(so, "variationScale", "ムラの大きさ(マス)");
        Prop(so, "outputFolder", "保存先フォルダ");

        Header("障害物の壁(盤面内・通行不可)");
        Prop(so, "obstacles", "障害物(マス・大きさ・高さ)");
        Prop(so, "obstacleCollider", "コライダー(物理の当たり判定)も付ける");

        Header("マップチップ(タイル配置CSV: 1=壁 2=障害物)");
        Prop(so, "chipFolder", "保存先フォルダ");
        Prop(so, "chipWallHeightMul", "壁チップの高さ(倍率)");
        Prop(so, "chipObstacleHeightMul", "障害物チップの高さ(倍率)");
        Prop(so, "hideChipsOnBoardEdge", "盤面のふち(CSVの外周)には置かない");

        Header("外周(上からのカメラに映る部屋の外側)");
        Prop(so, "buildOuter", "外周を作る");
        Prop(so, "outerMarginCells", "外周の広さ(マス)");
        Prop(so, "outerTileCells", "外周のタイル1枚の大きさ(マス。大きいほど軽い)");
        Prop(so, "outerTint", "外周の色(乗算。暗めにすると部屋が目立つ)");
        Prop(so, "outerFloorWhereNoWall", "壁のない側は床の高さで延ばす(カメラ側を塞がない)");
        Prop(so, "voidGround", "さらに外側を暗い地面で覆う");
        Prop(so, "voidColor", "暗い地面の色");

        Header("屋内/屋外");
        Prop(so, "interiorMode", "城の中の広間として作る(屋内)");
        Prop(so, "castleFog", "もやを付ける");
        if (interiorMode)
        {
            Prop(so, "interiorWallBoost", "壁の高さの倍率(屋内)");
            Prop(so, "interiorDarkColor", "壁の外の暗闇の色");
            Prop(so, "wallPilasters", "壁沿いに付け柱");
            Prop(so, "wallBanners", "壁沿いに垂れ幕");
            Prop(so, "bannerColor", "垂れ幕の色");
            Prop(so, "pilasterSpacingCells", "付け柱の間隔(マス)");
            Prop(so, "bannerSpacingCells", "垂れ幕の間隔(マス)");
            Prop(so, "bannerHeightRatio", "垂れ幕の長さ(壁の高さに対する割合)");
            Prop(so, "frontColonnade", "手前に柱の列(盤面を隠しやすい)");
            if (GUILayout.Button("装飾を控えめにする(松明・柱・垂れ幕を減らす)"))
            {
                Undo.RecordObject(this, "装飾を控えめにする");
                propEverySegments = Mathf.Max(propEverySegments, 4);
                lightEveryTorches = Mathf.Max(lightEveryTorches, 2);
                pillarSpacing = Mathf.Max(pillarSpacing, 6);
                pilasterSpacingCells = 8;
                bannerSpacingCells = 8;
                bannerHeightRatio = 0.32f;
                frontColonnade = false;
                so.Update();
                Debug.Log("Castle Stage Generator: 装飾を控えめにしました(松明=壁4枚ごと・灯りは2本に1つ、盤面の中の柱=6マス以上の間隔、付け柱・垂れ幕=8マスおき、手前の列柱なし)。「生成」で反映されます。");
            }
            Prop(so, "interiorFogColor", "もやの色(屋内)");
            Prop(so, "interiorFogStart", "もやが始まる距離(m)");
            Prop(so, "interiorFogEnd", "完全にもやになる距離(m)");
            Prop(so, "fadeWallsFromOutside", "カメラが壁の外に出たら壁を透かす");
        }
        else
        {
            Header("外周の建築(屋外: 壁の向こうを城の建物でふさぐ)");
            Prop(so, "castleSkyline", "胸壁・城の棟・塔を建てる");
            Prop(so, "hallHeightMin", "棟の高さ 最小(壁の上から・m)");
            Prop(so, "hallHeightMax", "棟の高さ 最大(壁の上から・m)");
            Prop(so, "castleRoofColor", "屋根の色");
            Prop(so, "southTerrace", "手前に手すりのテラスと大階段");
            Prop(so, "terraceCells", "テラスの奥行き(マス)");
            Prop(so, "stairSteps", "階段の段数");
            Prop(so, "castleFogColor", "もやの色");
            Prop(so, "castleFogStart", "もやが始まる距離(m)");
            Prop(so, "castleFogEnd", "完全にもやになる距離(m)");
        }

        Header("その他");
        Prop(so, "removeColliders", "コライダーを外す(マスのクリック判定を邪魔しない)");
        Prop(so, "seed", "シード(変えると模様が変わる)");

        so.ApplyModifiedProperties();

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "同じ名前のオブジェクトがシーンにあれば、作り直します(Ctrl+Zで戻せます)。\n" +
            "グリッドと位置を合わせるため、生成されたルートは(0,0,0)のまま動かさないでください。",
            MessageType.Info);

        using (new EditorGUI.DisabledScope(floorPrefabs.TrueForAll(p => p == null)))
        {
            if (GUILayout.Button("生成", GUILayout.Height(32))) Generate();
        }
        if (GUILayout.Button("プレハブとして保存(Resources/Stages)", GUILayout.Height(26))) SaveAsPrefab();
        using (new EditorGUI.DisabledScope(wallPrefab == null))
        {
            if (GUILayout.Button("城のマップチップを作る(壁・障害物)", GUILayout.Height(26))) BuildMapChips();
        }

        EditorGUILayout.EndScrollView();
    }

    private static void Header(string label)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
    }

    private static void Prop(SerializedObject so, string name, string label) =>
        EditorGUILayout.PropertyField(so.FindProperty(name), new GUIContent(label), true);

    // ------------------------------------------------------------ 生成

    private void Generate()
    {
        // 屋内のときは壁を高くする(生成中だけ倍率を掛け、終わったら戻す)
        float savedMul = wallHeightMul;
        if (interiorMode) wallHeightMul *= Mathf.Max(1f, interiorWallBoost);
        try
        {
            GenerateInner();
        }
        finally
        {
            wallHeightMul = savedMul;
        }
    }

    private void GenerateInner()
    {
        gridWidth = Mathf.Max(1, gridWidth);
        gridHeight = Mathf.Max(1, gridHeight);
        cellSize = Mathf.Max(0.1f, cellSize);
        outerFloorCells = Mathf.Max(0, outerFloorCells);
        wallSegmentCells = Mathf.Max(1, wallSegmentCells);
        pillarSpacing = Mathf.Max(1, pillarSpacing);
        propEverySegments = Mathf.Max(1, propEverySegments);
        carpetWidthCells = Mathf.Clamp(carpetWidthCells, 1, gridWidth);
        materialCache.Clear();
        torchIndex = 0;
        lightEveryTorches = Mathf.Max(1, lightEveryTorches);

        GameObject old = GameObject.Find(rootName);
        if (old != null) Undo.DestroyObjectImmediate(old);

        GameObject root = new GameObject(rootName);
        Undo.RegisterCreatedObjectUndo(root, "Castle Stage Generator");
        if (castleFog)
        {
            if (interiorMode)
                root.AddComponent<StageAtmosphere>().Configure(interiorFogColor, interiorFogStart, interiorFogEnd, true);
            else
                root.AddComponent<StageAtmosphere>().Configure(castleFogColor, castleFogStart, castleFogEnd, true);
        }
        Transform floorParent = Child(root, "Floor");
        Transform carpetParent = Child(root, "Carpet");
        Transform wallParent = Child(root, "Walls");
        Transform pillarParent = Child(root, "Pillars");
        Transform propParent = Child(root, "Props");

        if (tint) EnsureFolder(outputFolder);

        System.Random rng = new System.Random(seed);
        StringBuilder log = new StringBuilder();

        BuildFloor(floorParent, rng);
        if (carpet) BuildCarpet(carpetParent);
        float wallThickness = BuildWalls(wallParent, propParent, rng);
        BuildPillars(pillarParent, wallThickness, log);
        if (interiorMode) BuildInteriorDecor(Child(root, "InteriorDecor"), wallThickness);
        if (fadeWallsFromOutside && wallPrefab != null)
        {
            // 部屋の範囲 = 部屋の床の端(盤面+盤面の外の床)
            Vector2 rmin = new Vector2(-outerFloorCells * cellSize, -outerFloorCells * cellSize);
            Vector2 rmax = new Vector2((gridWidth + outerFloorCells) * cellSize, (gridHeight + outerFloorCells) * cellSize);
            root.AddComponent<StageWallFader>().Configure(rmin, rmax, 1.2f * cellSize, wallWest, wallEast, wallNorth, wallSouth);
        }
        BuildObstacles(Child(root, "Obstacles"), log);
        if (buildOuter) BuildOuter(Child(root, "Outer"), wallThickness, rng);

        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root;
        Debug.Log($"Castle Stage Generator: 生成完了 {rootName} 盤面={gridWidth}x{gridHeight} cell={cellSize}{log}", root);
    }

    private void BuildFloor(Transform parent, System.Random rng)
    {
        List<Piece> tiles = new List<Piece>();
        foreach (GameObject p in floorPrefabs)
            if (p != null) tiles.Add(Measure(p, false));
        if (tiles.Count == 0) return;

        float offset = seed * 7.31f;
        for (int x = -outerFloorCells; x < gridWidth + outerFloorCells; x++)
        {
            for (int z = -outerFloorCells; z < gridHeight + outerFloorCells; z++)
            {
                Piece piece = tiles[rng.Next(tiles.Count)];
                Vector3 scale = Vector3.one;
                if (autoFitFloor)
                {
                    float sx = cellSize / Mathf.Max(0.001f, piece.bounds.size.x);
                    float sz = cellSize / Mathf.Max(0.001f, piece.bounds.size.z);
                    scale = new Vector3(sx, Mathf.Min(sx, sz), sz);
                }
                float yaw = randomRotateFloor ? rng.Next(4) * 90f : 0f;
                Vector3 pos = new Vector3((x + 0.5f) * cellSize, floorTop, (z + 0.5f) * cellSize);

                // 3段階の明るさムラ(0=普通 1=暗い 2=明るい)
                int variant = 0;
                if (tint && floorVariation > 0f)
                {
                    float n = Mathf.PerlinNoise(x / variationScale + offset, z / variationScale - offset);
                    variant = n < 0.38f ? 1 : n > 0.66f ? 2 : 0;
                }
                Color c = floorTint * (variant == 1 ? 1f - floorVariation : variant == 2 ? 1f + floorVariation * 0.6f : 1f);
                c.a = 1f;

                Place(piece, parent, pos, yaw, scale, true, tint ? $"Floor{variant}" : null, c);
            }
        }
    }

    private void BuildCarpet(Transform parent)
    {
        Material red = GetFlatMaterial("Carpet", carpetColor);
        Material gold = GetFlatMaterial("CarpetBorder", carpetBorderColor);

        float centerX = gridWidth * 0.5f * cellSize;
        float width = carpetWidthCells * cellSize;
        float z0 = -outerFloorCells * cellSize;
        float z1 = (gridHeight + outerFloorCells) * cellSize;
        float length = z1 - z0;
        float centerZ = (z0 + z1) * 0.5f;
        const float thick = 0.01f;
        float y = floorTop + thick * 0.5f + 0.002f; // 床のすぐ上。グリッド(高さ0)よりは下
        float border = 0.08f * cellSize;

        Strip(parent, "Carpet", red, new Vector3(centerX, y, centerZ), new Vector3(width - border * 2f, thick, length));
        Strip(parent, "Border_L", gold, new Vector3(centerX - width * 0.5f + border * 0.5f, y, centerZ), new Vector3(border, thick, length));
        Strip(parent, "Border_R", gold, new Vector3(centerX + width * 0.5f - border * 0.5f, y, centerZ), new Vector3(border, thick, length));
    }

    private void Strip(Transform parent, string name, Material mat, Vector3 pos, Vector3 size)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    // 壁を建て、壁の厚み(m)を返す(柱の配置に使う)。
    private float wallTopY;

    private float BuildWalls(Transform wallParent, Transform propParent, System.Random rng)
    {
        wallTopY = floorTop;
        if (wallPrefab == null) return 0.3f * cellSize;

        Piece wall = Measure(wallPrefab, true);
        Piece door = doorPrefab != null ? Measure(doorPrefab, true) : null;
        List<GameObject> props = wallProps.FindAll(p => p != null);

        float x0 = -outerFloorCells * cellSize;
        float x1 = (gridWidth + outerFloorCells) * cellSize;
        float z0 = -outerFloorCells * cellSize;
        float z1 = (gridHeight + outerFloorCells) * cellSize;
        float flip = flipWall ? 180f : 0f;

        float length = Mathf.Max(0.001f, wall.bounds.size.x);
        float thickRaw = Mathf.Max(0.001f, wall.bounds.size.z);
        float wantSeg = wallSegmentCells * cellSize;
        float s = wantSeg / length;
        float thick = thickRaw * s;
        wallTopY = floorTop + wall.bounds.size.y * s * wallHeightMul;

        // 辺ごと: 始点, 方向, 長さ, 壁の向き(内側を向く回転), 外側へのずらし
        // from〜to(辺の始点からの距離m)の区間に壁を並べる。propCounterは小物の間隔用
        int propCounter = 0;
        void WallRun(Vector3 start, Vector3 dir, float from, float to, float yaw, Vector3 outward)
        {
            float len = to - from;
            if (len <= 0.01f) return;
            int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
            float seg = len / count;
            float segScale = seg / length;
            // 高さは辺ごとに変わらないよう、基準の長さ(wantSeg)の倍率で決める
            Vector3 scale = new Vector3(segScale, s * wallHeightMul, s);

            for (int i = 0; i < count; i++)
            {
                Vector3 pos = start + dir * (from + (i + 0.5f) * seg) + outward * (thick * 0.5f);
                pos.y = floorTop;
                Place(wall, wallParent, pos, yaw + flip, scale, false, tint ? "Wall" : null, wallTint);

                if (props.Count > 0 && propCounter++ % propEverySegments == propEverySegments / 2)
                {
                    GameObject prop = props[rng.Next(props.Count)];
                    Piece pp = Measure(prop, false);
                    Vector3 pPos = start + dir * (from + (i + 0.5f) * seg) - outward * 0.15f * cellSize;
                    pPos.y = floorTop + propHeight;
                    GameObject torch = Place(pp, propParent, pPos, yaw, Vector3.one * propScale, false, null, Color.white);
                    if (torchFire) AddFlame(torch, pp);
                }
            }
        }

        void Side(bool on, Vector3 start, Vector3 dir, float len, float yaw, Vector3 outward, bool hasDoor)
        {
            if (!on) return;
            propCounter = 0;

            if (!hasDoor || door == null)
            {
                WallRun(start, dir, 0f, len, yaw, outward);
                return;
            }

            // 扉を辺の中央(=絨毯の正面)に置き、残りを左右の壁で埋める
            // 扉の外枠の幅 = 扉の横幅。左右の壁は「扉の端+すき間」で止めるので、扉にかぶらない
            float opening = Mathf.Clamp(doorOpeningCells * cellSize, 0.1f, len);
            float gap = Mathf.Max(0f, doorSideGap);
            float doorFrom = (len - opening) * 0.5f;
            float doorTo = doorFrom + opening;
            WallRun(start, dir, 0f, doorFrom - gap, yaw, outward);
            WallRun(start, dir, doorTo + gap, len, yaw, outward);

            // 扉の大きさ: 横=扉の横幅ちょうど、縦=(壁の高さに合わせる or 横と同じ比率)×倍率
            float sx = opening / Mathf.Max(0.001f, door.bounds.size.x);
            float sy = doorFitWallHeight
                ? wall.bounds.size.y * s * wallHeightMul / Mathf.Max(0.001f, door.bounds.size.y)
                : sx;
            bool movableDoor = door.prefab.GetComponentInChildren<CastleDoubleDoor>(true) != null;
            float sz = doorFitWallThickness && !movableDoor
                ? thick / Mathf.Max(0.001f, door.bounds.size.z)
                : sx;
            Vector3 dScale = new Vector3(sx, sy * doorHeightMul, sz * doorThicknessMul);
            // 開閉する扉(CastleDoubleDoor)は、縦横を別々に伸ばすと開くときに形が歪むので等倍で拡大する。
            // 向きも壁の表裏反転とは関係なく、正面(+Z)を部屋の内側に向ける。
            if (movableDoor) dScale = Vector3.one * sx;
            float doorYaw = movableDoor ? yaw : yaw + flip;

            float doorThick = door.bounds.size.z * dScale.z;
            Vector3 dPos = start + dir * (len * 0.5f)
                + outward * (thick * 0.5f)
                + outward * ((doorThick - thick) * 0.5f) * doorDepthAlign
                + outward * doorOffset;
            dPos.y = floorTop;
            Place(door, wallParent, dPos, doorYaw, dScale, false, tint ? "Wall" : null, wallTint);
        }

        // 西(左): Z方向に伸び、+X(内側)を向く
        Side(wallWest, new Vector3(x0, 0f, z0), Vector3.forward, z1 - z0, 90f, Vector3.left, false);
        // 東(右)
        Side(wallEast, new Vector3(x1, 0f, z0), Vector3.forward, z1 - z0, -90f, Vector3.right, false);
        // 北(奥): X方向に伸び、-Z(内側)を向く。扉はここ
        Side(wallNorth, new Vector3(x0, 0f, z1), Vector3.right, x1 - x0, 180f, Vector3.forward, true);
        // 南(手前)
        Side(wallSouth, new Vector3(x0, 0f, z0), Vector3.right, x1 - x0, 0f, Vector3.back, false);

        return thick;
    }

    // 部屋の外側を埋める。壁のある側は壁の上端の高さに石の面を敷き詰め(城の上面)、
    // 壁のない側は床の高さで床を延ばす。さらに外側は暗い地面で覆う。
    private void BuildOuter(Transform parent, float wallThickness, System.Random rng)
    {
        List<Piece> tiles = new List<Piece>();
        foreach (GameObject p in floorPrefabs)
            if (p != null) tiles.Add(Measure(p, false));
        if (tiles.Count == 0) return;

        bool hasWalls = wallPrefab != null;
        float margin = Mathf.Max(1, outerMarginCells) * cellSize;
        float tileSize = Mathf.Max(1, outerTileCells) * cellSize;
        float t = hasWalls ? wallThickness : 0f;

        // 部屋の床の端
        float rx0 = -outerFloorCells * cellSize, rx1 = (gridWidth + outerFloorCells) * cellSize;
        float rz0 = -outerFloorCells * cellSize, rz1 = (gridHeight + outerFloorCells) * cellSize;
        // 内側の矩形(部屋+壁の外面)。壁のない辺は床の端そのまま
        float ix0 = rx0 - (hasWalls && wallWest ? t : 0f);
        float ix1 = rx1 + (hasWalls && wallEast ? t : 0f);
        float iz0 = rz0 - (hasWalls && wallSouth ? t : 0f);
        float iz1 = rz1 + (hasWalls && wallNorth ? t : 0f);
        // 外側の矩形
        float ox0 = ix0 - margin, ox1 = ix1 + margin, oz0 = iz0 - margin, oz1 = iz1 + margin;

        // その辺を「城の上面(壁の高さ)」にするか「床の高さ」にするか
        bool High(bool sideHasWall) => hasWalls && (sideHasWall || !outerFloorWhereNoWall);
        bool westHigh = High(wallWest), eastHigh = High(wallEast);
        bool northHigh = High(wallNorth), southHigh = High(wallSouth);
        float TopOf(bool high) => high ? wallTopY : floorTop;

        // 屋内: 壁の外は暗闇。壁のない辺だけ床を延ばし(暗いもやに溶ける)、手前に列柱
        if (interiorMode)
        {
            Material darkTop = GetFlatMaterial("InteriorDark", interiorDarkColor);
            void DarkSlab(float x0, float x1, float z0, float z1)
            {
                if (x1 - x0 <= 0.01f || z1 - z0 <= 0.01f) return;
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Darkness";
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3((x0 + x1) * 0.5f, wallTopY + 0.02f, (z0 + z1) * 0.5f);
                go.transform.localScale = new Vector3(x1 - x0, 0.04f, z1 - z0);
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = darkTop;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
            if (hasWalls)
            {
                // 壁の天端の外側を黒い面でふさぐ(角は東西が受け持つ)
                float dz0 = wallSouth ? oz0 : iz0, dz1 = wallNorth ? oz1 : iz1;
                if (wallWest) DarkSlab(ox0, ix0, dz0, dz1);
                if (wallEast) DarkSlab(ix1, ox1, dz0, dz1);
                if (wallNorth) DarkSlab(ix0, ix1, iz1, oz1);
                if (wallSouth) DarkSlab(ix0, ix1, oz0, iz0);
            }
            // 壁のない辺は床を少しだけ延ばす(部屋の幅のまま。先は暗いもやに溶ける)
            float ext = Mathf.Min(margin, 6f * cellSize);
            if (!(hasWalls && wallSouth)) OuterStrip(ix0, ix1, iz0 - ext, iz0, floorTop, "South");
            if (!(hasWalls && wallNorth)) OuterStrip(ix0, ix1, iz1, iz1 + ext, floorTop, "North");
            if (!(hasWalls && wallWest)) OuterStrip(ix0 - ext, ix0, iz0, iz1, floorTop, "West");
            if (!(hasWalls && wallEast)) OuterStrip(ix1, ix1 + ext, iz0, iz1, floorTop, "East");
            if (frontColonnade && !(hasWalls && wallSouth)) Colonnade(parent, ix0, ix1, iz0 - 1.5f * cellSize);
            if (voidGround)
            {
                Material dark = GetFlatMaterial("InteriorVoid", interiorDarkColor);
                GameObject vg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                vg.name = "VoidGround";
                DestroyImmediate(vg.GetComponent<Collider>());
                vg.transform.SetParent(parent, false);
                float big = margin * 4f;
                vg.transform.localPosition = new Vector3((ox0 + ox1) * 0.5f, floorTop - 0.3f, (oz0 + oz1) * 0.5f);
                vg.transform.localScale = new Vector3(ox1 - ox0 + big * 2f, 0.1f, oz1 - oz0 + big * 2f);
                vg.GetComponent<MeshRenderer>().sharedMaterial = dark;
                vg.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(vg, StaticEditorFlags.BatchingStatic);
            }
            return;
        }

        // 4つの帯に分けて敷く。高い帯どうしは角を東西が受け持ち、
        // 床の高さの南北の帯は横幅いっぱいに広げる(手前が開けて見える)
        float wz0 = southHigh ? oz0 : iz0;
        float wz1 = northHigh ? oz1 : iz1;
        OuterStrip(ox0, ix0, wz0, wz1, TopOf(westHigh), "West");
        OuterStrip(ix1, ox1, wz0, wz1, TopOf(eastHigh), "East");
        OuterStrip(northHigh ? ix0 : ox0, northHigh ? ix1 : ox1, iz1, oz1, TopOf(northHigh), "North");
        float stairDrop = 0f;
        if (!southHigh && southTerrace)
        {
            // 手前: 床の高さのテラス → 手すり → 下りの大階段(その先はもや)
            float zBal = iz0 - Mathf.Max(1, terraceCells) * cellSize;
            OuterStrip(ox0, ox1, zBal, iz0, floorTop, "South");
            stairDrop = BuildTerraceAndStairs(parent, ox0, ox1, zBal, oz0, rng);
        }
        else
        {
            OuterStrip(southHigh ? ix0 : ox0, southHigh ? ix1 : ox1, oz0, iz0, TopOf(southHigh), "South");
        }

        // 床の高さの辺では、左右の「城の上面」の端が宙に浮くので、そこに壁を立てて塞ぐ
        if (hasWalls)
        {
            Piece wall = Measure(wallPrefab, true);
            float flip = flipWall ? 180f : 0f;
            if (!southHigh)
            {
                if (westHigh) CapWall(wall, ox0, ix0, iz0, -1f, 180f + flip);
                if (eastHigh) CapWall(wall, ix1, ox1, iz0, -1f, 180f + flip);
            }
            if (!northHigh)
            {
                if (westHigh) CapWall(wall, ox0, ix0, iz1, 1f, flip);
                if (eastHigh) CapWall(wall, ix1, ox1, iz1, 1f, flip);
            }
        }

        // 壁の上の胸壁と、壁の向こうの城の棟・塔
        if (castleSkyline && hasWalls)
        {
            Transform sky = new GameObject("Skyline").transform;
            sky.SetParent(parent, false);
            // 左右の列は、城の上面がある向き(奥・手前が高い場合)にだけ角まで延ばす
            float extS = southHigh ? 2f * cellSize : 0f, extN = northHigh ? 2f * cellSize : 0f;
            if (westHigh) SideSkyline(sky, new Vector3(ix0, 0f, iz0), Vector3.forward, iz1 - iz0, Vector3.left, ix0 - ox0, extS, extN, rng);
            if (eastHigh) SideSkyline(sky, new Vector3(ix1, 0f, iz0), Vector3.forward, iz1 - iz0, Vector3.right, ox1 - ix1, extS, extN, rng);
            if (northHigh) SideSkyline(sky, new Vector3(ix0, 0f, iz1), Vector3.right, ix1 - ix0, Vector3.forward, oz1 - iz1, 0f, 0f, rng);
            if (southHigh) SideSkyline(sky, new Vector3(ix0, 0f, iz0), Vector3.right, ix1 - ix0, Vector3.back, iz0 - oz0, 0f, 0f, rng);
            // 部屋の四隅の外側に大きな塔
            Material stone = SkylineStone();
            Material roof = GetFlatMaterial("CastleRoof", castleRoofColor);
            Mesh cone = SaveMeshAsset(ConeMesh(16), "CastleCone");
            float cr = 2.2f * cellSize;
            if (westHigh && northHigh) Tower(sky, new Vector3(ix0 - cr, 0f, iz1 + cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
            if (eastHigh && northHigh) Tower(sky, new Vector3(ix1 + cr, 0f, iz1 + cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
            if (westHigh && southHigh) Tower(sky, new Vector3(ix0 - cr, 0f, iz0 - cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
            if (eastHigh && southHigh) Tower(sky, new Vector3(ix1 + cr, 0f, iz0 - cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
        }

        if (voidGround)
        {
            Material dark = GetFlatMaterial("OuterVoid", voidColor);
            float big = margin * 4f;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "VoidGround";
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3((ox0 + ox1) * 0.5f, floorTop - 0.3f - stairDrop, (oz0 + oz1) * 0.5f);
            go.transform.localScale = new Vector3(ox1 - ox0 + big * 2f, 0.1f, oz1 - oz0 + big * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = dark;
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // X方向 x0〜x1 に、z の線上へ壁を並べる。outward=-1 なら南向き(手前)に外へずらす
        void CapWall(Piece wall, float x0, float x1, float z, float outward, float yaw)
        {
            float len = x1 - x0;
            if (len <= 0.01f) return;
            float length = Mathf.Max(0.001f, wall.bounds.size.x);
            float wantSeg = wallSegmentCells * cellSize;
            int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
            float seg = len / count;
            float sc = seg / length;
            float th = wall.bounds.size.z * sc;
            Transform group = new GameObject("CapWall").transform;
            group.SetParent(parent, false);
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = new Vector3(x0 + (i + 0.5f) * seg, floorTop, z + outward * th * 0.5f);
                Place(wall, group, pos, yaw, new Vector3(sc, sc * wallHeightMul, sc), false,
                    tint ? "Wall" : null, wallTint);
            }
        }

        void OuterStrip(float x0, float x1, float z0, float z1, float top, string name)
        {
            float w = x1 - x0, d = z1 - z0;
            if (w <= 0.01f || d <= 0.01f) return;
            Transform group = new GameObject(name).transform;
            group.SetParent(parent, false);

            int nx = Mathf.Max(1, Mathf.RoundToInt(w / tileSize));
            int nz = Mathf.Max(1, Mathf.RoundToInt(d / tileSize));
            float tx = w / nx, tz = d / nz;
            float offset = seed * 3.17f;

            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    Piece piece = tiles[rng.Next(tiles.Count)];
                    float sx = tx / Mathf.Max(0.001f, piece.bounds.size.x);
                    float sz = tz / Mathf.Max(0.001f, piece.bounds.size.z);
                    Vector3 pos = new Vector3(x0 + (ix + 0.5f) * tx, top, z0 + (iz + 0.5f) * tz);
                    // 回転は180度単位だけ(縦横の長さが違うタイルでも隙間が出ないように)
                    float yaw = randomRotateFloor ? rng.Next(2) * 180f : 0f;

                    int variant = 0;
                    if (tint && floorVariation > 0f)
                    {
                        float n = Mathf.PerlinNoise(pos.x / (variationScale * cellSize) + offset,
                                                    pos.z / (variationScale * cellSize) - offset);
                        variant = n < 0.45f ? 1 : 0;
                    }
                    Color c = outerTint * (variant == 1 ? 1f - floorVariation : 1f);
                    c.a = 1f;
                    Place(piece, group, pos, yaw, new Vector3(sx, Mathf.Min(sx, sz), sz), true,
                        tint ? $"Outer{variant}" : null, c);
                }
            }
        }
    }

    // 盤面内に壁のかたまりを作る。四方を壁で囲み、上面をタイルでふさぎ、
    // GridObstacle(覆うマスを通行不可にする)とコライダーを付ける。
    private void BuildObstacles(Transform parent, StringBuilder log)
    {
        if (obstacles == null || obstacles.Count == 0) return;

        Piece wall = wallPrefab != null ? Measure(wallPrefab, true) : null;
        List<Piece> tops = new List<Piece>();
        foreach (GameObject p in floorPrefabs)
            if (p != null) tops.Add(Measure(p, false));
        System.Random rng = new System.Random(seed + 101);
        float flip = flipWall ? 180f : 0f;
        int carpetLeft = (gridWidth - carpetWidthCells) / 2;

        foreach (ObstacleSpec o in obstacles)
        {
            if (o == null) continue;
            Vector2Int c = o.cell;
            Vector2Int size = new Vector2Int(Mathf.Max(1, o.size.x), Mathf.Max(1, o.size.y));
            if (c.x < 0 || c.y < 0 || c.x + size.x > gridWidth || c.y + size.y > gridHeight)
            {
                Debug.LogWarning($"Castle Stage Generator: 障害物 ({c.x},{c.y}) {size.x}x{size.y} が盤面からはみ出すので作りません。");
                continue;
            }
            if (carpet && c.x < carpetLeft + carpetWidthCells && c.x + size.x > carpetLeft)
                Debug.LogWarning($"Castle Stage Generator: 障害物 ({c.x},{c.y}) が絨毯の上に重なっています。");

            GameObject block = new GameObject($"Obstacle_{c.x}_{c.y}_{size.x}x{size.y}");
            block.transform.SetParent(parent, false);

            float x0 = c.x * cellSize, x1 = (c.x + size.x) * cellSize;
            float z0 = c.y * cellSize, z1 = (c.y + size.y) * cellSize;
            float heightMul = Mathf.Max(0.05f, o.heightMul);
            float height;

            if (wall != null)
            {
                float baseScale = wallSegmentCells * cellSize / Mathf.Max(0.001f, wall.bounds.size.x);
                height = wall.bounds.size.y * baseScale * wallHeightMul * heightMul;
                // 4面。壁の正面(+Z)を外側へ向ける: 北=0 南=180 東=90 西=-90
                Face(new Vector3(x0, 0f, z1), Vector3.right, x1 - x0, 0f, Vector3.back);
                Face(new Vector3(x0, 0f, z0), Vector3.right, x1 - x0, 180f, Vector3.forward);
                Face(new Vector3(x1, 0f, z0), Vector3.forward, z1 - z0, 90f, Vector3.left);
                Face(new Vector3(x0, 0f, z0), Vector3.forward, z1 - z0, -90f, Vector3.right);
            }
            else
            {
                // 壁のプレハブが無いときは石の箱
                height = 2f * cellSize * heightMul;
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = "Block";
                DestroyImmediate(box.GetComponent<Collider>());
                box.transform.SetParent(block.transform, false);
                box.transform.localPosition = new Vector3((x0 + x1) * 0.5f, floorTop + height * 0.5f, (z0 + z1) * 0.5f);
                box.transform.localScale = new Vector3(x1 - x0, height, z1 - z0);
                box.GetComponent<MeshRenderer>().sharedMaterial = GetFlatMaterial("ObstacleStone", outerTint * 0.7f);
            }

            // 上面をタイルでふさぐ(上からのカメラで中が空洞に見えないように)
            if (tops.Count > 0)
            {
                Transform capGroup = new GameObject("Top").transform;
                capGroup.SetParent(block.transform, false);
                for (int x = 0; x < size.x; x++)
                    for (int z = 0; z < size.y; z++)
                    {
                        Piece piece = tops[rng.Next(tops.Count)];
                        float sx = cellSize / Mathf.Max(0.001f, piece.bounds.size.x);
                        float sz = cellSize / Mathf.Max(0.001f, piece.bounds.size.z);
                        Vector3 pos = new Vector3(x0 + (x + 0.5f) * cellSize, floorTop + height, z0 + (z + 0.5f) * cellSize);
                        Color col = outerTint; col.a = 1f;
                        Place(piece, capGroup, pos, rng.Next(4) * 90f, new Vector3(sx, Mathf.Min(sx, sz), sz), true,
                            tint ? "Outer0" : null, col);
                    }
            }

            if (obstacleCollider)
            {
                BoxCollider bc = block.AddComponent<BoxCollider>();
                bc.center = new Vector3((x0 + x1) * 0.5f, floorTop + height * 0.5f, (z0 + z1) * 0.5f);
                bc.size = new Vector3(x1 - x0, height, z1 - z0);
            }
            block.AddComponent<GridObstacle>().Configure(c, size);
            log.Append($" 障害物=({c.x},{c.y})から{size.x}x{size.y}");

            // edgeStart から dir 方向に len の長さの面を、壁を並べて作る。inward は内側(箱の中心側)
            void Face(Vector3 edgeStart, Vector3 dir, float len, float yaw, Vector3 inward)
            {
                float wantSeg = wallSegmentCells * cellSize;
                int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
                float seg = len / count;
                float sc = seg / Mathf.Max(0.001f, wall.bounds.size.x);
                float sy = height / Mathf.Max(0.001f, wall.bounds.size.y);
                float th = wall.bounds.size.z * sc;
                for (int i = 0; i < count; i++)
                {
                    // 壁の外側の面がマスの境目にそろうよう、厚みの半分だけ内側へ
                    Vector3 pos = edgeStart + dir * ((i + 0.5f) * seg) + inward * (th * 0.5f);
                    pos.y = floorTop;
                    Place(wall, block.transform, pos, yaw + flip, new Vector3(sc, sy, sc), false,
                        tint ? "Wall" : null, wallTint);
                }
            }
        }
    }

    // ------------------------------------------------------------ マップチップ

    // 1マス分の壁ブロック(1)と低い石垣(2)をプレハブにし、マップチップセットに登録する。
    // 原点 = マスの中心・グリッドの高さ。四面は Face_N/S/E/W(隣が同じチップなら実行時に消える)。
    private void BuildMapChips()
    {
        materialCache.Clear();
        EnsureFolder(chipFolder);
        if (tint) EnsureFolder(outputFolder);

        GameObject wallChip = SaveChip(BuildChip("Castle_Wall", chipWallHeightMul));
        GameObject obstacleChip = SaveChip(BuildChip("Castle_Obstacle", chipObstacleHeightMul));

        string setPath = $"{chipFolder}/{rootName}_TileChips.asset";
        TileChipSet set = AssetDatabase.LoadAssetAtPath<TileChipSet>(setPath);
        if (set == null)
        {
            set = CreateInstance<TileChipSet>();
            AssetDatabase.CreateAsset(set, setPath);
        }
        set.EditorSet(rootName, cellSize, new List<TileChipSet.Chip>
        {
            new TileChipSet.Chip { value = 1, note = "通行不可(壁)", prefab = wallChip, hideOnBoardEdge = hideChipsOnBoardEdge },
            new TileChipSet.Chip { value = 2, note = "障害物(低い石垣)", prefab = obstacleChip, hideOnBoardEdge = hideChipsOnBoardEdge },
        });
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(set);
        Debug.Log($"Castle Stage Generator: マップチップを作りました {setPath}", set);
    }

    private GameObject BuildChip(string name, float heightMul)
    {
        Piece wall = Measure(wallPrefab, true);
        float flip = flipWall ? 180f : 0f;
        float h = cellSize * 0.5f;
        float baseScale = wallSegmentCells * cellSize / Mathf.Max(0.001f, wall.bounds.size.x);
        float height = wall.bounds.size.y * baseScale * wallHeightMul * Mathf.Max(0.05f, heightMul);
        float sc = cellSize / Mathf.Max(0.001f, wall.bounds.size.x); // 壁1枚 = 1マス
        float sy = height / Mathf.Max(0.001f, wall.bounds.size.y);
        float th = wall.bounds.size.z * sc;

        GameObject root = new GameObject(name);
        Face("Face_N", new Vector3(0f, 0f, h), 0f, Vector3.back);
        Face("Face_S", new Vector3(0f, 0f, -h), 180f, Vector3.forward);
        Face("Face_E", new Vector3(h, 0f, 0f), 90f, Vector3.left);
        Face("Face_W", new Vector3(-h, 0f, 0f), -90f, Vector3.right);

        // 上面(上からのカメラで中が空洞に見えないように)
        GameObject top = floorPrefabs.Find(p => p != null);
        if (top != null)
        {
            Piece piece = Measure(top, false);
            float sx = cellSize / Mathf.Max(0.001f, piece.bounds.size.x);
            float sz = cellSize / Mathf.Max(0.001f, piece.bounds.size.z);
            Transform g = new GameObject("Top").transform;
            g.SetParent(root.transform, false);
            Color col = outerTint; col.a = 1f;
            Place(piece, g, new Vector3(0f, floorTop + height, 0f), 0f, new Vector3(sx, Mathf.Min(sx, sz), sz), true,
                tint ? "Outer0" : null, col);
        }
        return root;

        void Face(string faceName, Vector3 edgeCenter, float yaw, Vector3 inward)
        {
            Transform g = new GameObject(faceName).transform;
            g.SetParent(root.transform, false);
            Vector3 pos = edgeCenter + inward * (th * 0.5f);
            pos.y = floorTop;
            Place(wall, g, pos, yaw + flip, new Vector3(sc, sy, sc), false, tint ? "Wall" : null, wallTint);
        }
    }

    private GameObject SaveChip(GameObject temp)
    {
        string path = $"{chipFolder}/{temp.name}.prefab";
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, path);
        DestroyImmediate(temp);
        return saved;
    }

    // ------------------------------------------------------------ 屋内の装飾

    // 壁沿いに、天井まで届く付け柱と垂れ幕を交互に並べる(壁のある辺だけ)
    private void BuildInteriorDecor(Transform parent, float wallThickness)
    {
        float x0 = -outerFloorCells * cellSize, x1 = (gridWidth + outerFloorCells) * cellSize;
        float z0 = -outerFloorCells * cellSize, z1 = (gridHeight + outerFloorCells) * cellSize;
        float wallH = Mathf.Max(1f, wallTopY - floorTop);
        Material cloth = GetFlatMaterial("Banner", bannerColor);
        Material gold = GetFlatMaterial("CarpetBorder", carpetBorderColor);
        GameObject post = pillarPrefab;
        Piece pp = post != null ? Measure(post, false) : null;

        // 辺ごと: 始点, 向き, 長さ, 内側へ向かう向き, 垂れ幕の回転
        int pilEvery = Mathf.Max(2, pilasterSpacingCells);
        int banEvery = Mathf.Max(2, bannerSpacingCells);
        void Side(bool on, Vector3 start, Vector3 dir, float len, Vector3 inward)
        {
            if (!on) return;
            // 付け柱
            if (wallPilasters && pp != null)
            {
                float foot = Mathf.Max(0.001f, Mathf.Max(pp.bounds.size.x, pp.bounds.size.z));
                float sx = 0.7f * cellSize / foot;
                float sy = wallH / Mathf.Max(0.001f, pp.bounds.size.y);
                for (float a = pilEvery * cellSize; a < len - 0.5f * cellSize; a += pilEvery * cellSize)
                {
                    Vector3 pos = start + dir * a + inward * (0.3f * cellSize);
                    pos.y = floorTop;
                    Place(pp, parent, pos, 0f, new Vector3(sx, sy, sx), false, tint ? "Wall" : null, wallTint);
                }
            }
            // 垂れ幕(付け柱と付け柱の間の真ん中)
            if (wallBanners)
            {
                float bh = wallH * bannerHeightRatio, bw = 1.1f * cellSize;
                float cy = floorTop + wallH * 0.66f;
                for (float a = banEvery * cellSize * 0.5f; a < len - 0.5f * cellSize; a += banEvery * cellSize)
                {
                    Vector3 b = start + dir * a + inward * 0.06f * cellSize;
                    Vector3 size = Mathf.Abs(dir.x) > 0.5f ? new Vector3(bw, bh, 0.05f) : new Vector3(0.05f, bh, bw);
                    Vector3 bar = Mathf.Abs(dir.x) > 0.5f ? new Vector3(bw * 1.15f, 0.08f, 0.08f) : new Vector3(0.08f, 0.08f, bw * 1.15f);
                    Vector3 trim = Mathf.Abs(dir.x) > 0.5f ? new Vector3(bw, 0.12f, 0.06f) : new Vector3(0.06f, 0.12f, bw);
                    Block(parent, "Banner", new Vector3(b.x, cy, b.z), size, cloth);
                    Block(parent, "BannerBar", new Vector3(b.x, cy + bh * 0.5f + 0.04f, b.z) + inward * 0.03f, bar, gold);
                    Block(parent, "BannerTrim", new Vector3(b.x, cy - bh * 0.5f + 0.06f, b.z) + inward * 0.01f, trim, gold);
                }
            }
        }

        if (wallPrefab == null) return;
        Side(wallWest, new Vector3(x0, 0f, z0), Vector3.forward, z1 - z0, Vector3.right);
        Side(wallEast, new Vector3(x1, 0f, z0), Vector3.forward, z1 - z0, Vector3.left);
        Side(wallNorth, new Vector3(x0, 0f, z1), Vector3.right, x1 - x0, Vector3.back);
        Side(wallSouth, new Vector3(x0, 0f, z0), Vector3.right, x1 - x0, Vector3.forward);
    }

    // 手前の列柱(壁と同じ高さの柱を等間隔に)
    private void Colonnade(Transform parent, float x0, float x1, float z)
    {
        GameObject post = pillarPrefab;
        if (post == null) return;
        Piece pp = Measure(post, false);
        float wallH = Mathf.Max(1f, wallTopY - floorTop);
        float foot = Mathf.Max(0.001f, Mathf.Max(pp.bounds.size.x, pp.bounds.size.z));
        float sx = 0.9f * cellSize / foot;
        float sy = wallH / Mathf.Max(0.001f, pp.bounds.size.y);
        Transform g = new GameObject("Colonnade").transform;
        g.SetParent(parent, false);
        int n = Mathf.Max(2, Mathf.RoundToInt((x1 - x0) / (4f * cellSize)) + 1);
        for (int i = 0; i < n; i++)
        {
            float x = Mathf.Lerp(x0 + 0.5f * cellSize, x1 - 0.5f * cellSize, i / (n - 1f));
            Place(pp, g, new Vector3(x, floorTop, z), 0f, new Vector3(sx, sy, sx), false, tint ? "Wall" : null, wallTint);
        }
    }

    // ------------------------------------------------------------ 外周の建築

    // 1辺ぶんの建築。origin から along 方向に length、outward は部屋から離れる向き、depth は使える奥行き
    // extStart / extEnd: 列の始まり・終わりを角の方へ延ばす長さ(そこにも城の上面があるときだけ)
    private void SideSkyline(Transform parent, Vector3 origin, Vector3 along, float length, Vector3 outward, float depth,
        float extStart, float extEnd, System.Random rng)
    {
        Material stone = SkylineStone();
        Material roof = GetFlatMaterial("CastleRoof", castleRoofColor);
        Mesh pyramid = SaveMeshAsset(PyramidMesh(), "CastlePyramid");
        Mesh cone = SaveMeshAsset(ConeMesh(16), "CastleCone");
        float top = wallTopY;
        float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
        Vector3 P(float u, float o, float y) => origin + along * u + outward * o + Vector3.up * y;

        // 胸壁: 壁の外面のすぐ外側、壁の天端の上に並ぶ凹凸
        float step = 1.3f * cellSize;
        for (float a = step * 0.5f; a < length; a += step)
            Block(parent, "Merlon", P(a, 0.3f * cellSize, top + 0.35f * cellSize),
                Orient(along, new Vector3(0.65f * cellSize, 0.7f * cellSize, 0.5f * cellSize)), stone);
        // 胸壁の下の細い歩廊の縁
        Block(parent, "Parapet", P(length * 0.5f, 0.3f * cellSize, top + 0.05f * cellSize),
            Orient(along, new Vector3(length, 0.1f * cellSize, 0.6f * cellSize)), stone);

        // 城の棟(箱+四角錐の屋根)を2列。列の間と棟の間に少し隙間
        float rowStart = 2f * cellSize;
        for (int row = 0; row < 2; row++)
        {
            float d = R(4f, 6f) * cellSize;
            if (rowStart + d > depth) break;
            float a = -extStart + R(0f, 1f) * cellSize;
            float end = length + extEnd;
            while (a < end)
            {
                float l = R(5f, 8f) * cellSize;
                if (a + l > end)
                {
                    l = end - a;                       // 列の終わりに合わせて短くする
                    if (l < 2.5f * cellSize) break;    // 短すぎる棟は置かない
                }
                float h = R(hallHeightMin, hallHeightMax) * (row == 0 ? 1f : 1.35f);
                float center = rowStart + d * 0.5f;
                Vector3 c = P(a + l * 0.5f, center, top + h * 0.5f);
                Vector3 size = Orient(along, new Vector3(l, h, d));
                Block(parent, "Hall", c, size, stone);
                Roof(parent, "HallRoof", pyramid, roof, P(a + l * 0.5f, center, top + h),
                    new Vector3(size.x * 1.08f, Mathf.Min(l, d) * 0.45f, size.z * 1.08f));
                a += l + R(0.6f, 1.4f) * cellSize;

                // ときどき棟の間に塔
                if (rng.NextDouble() < 0.35)
                {
                    float r = R(1.1f, 1.6f) * cellSize;
                    Vector3 tp = P(a - 0.3f * cellSize, rowStart + r, 0f);
                    Tower(parent, tp, r, (top - floorTop) + h + R(2f, 4f), stone, roof, cone);
                }
            }
            rowStart += d + 1.5f * cellSize;
        }
    }

    // 手前のテラスの手すり・柱と、下りの大階段。階段で下がった高さを返す
    private float BuildTerraceAndStairs(Transform parent, float x0, float x1, float zBal, float zEnd, System.Random rng)
    {
        Transform g = new GameObject("TerraceStairs").transform;
        g.SetParent(parent, false);
        Material stone = SkylineStone();

        // 下りの大階段(横幅いっぱい)
        int n = Mathf.Max(1, stairSteps);
        float rise = 0.22f * cellSize, tread = 0.6f * cellSize;
        float drop = n * rise;
        float bottom = floorTop - drop - 0.3f;
        for (int i = 0; i < n; i++)
        {
            float zFront = zBal - (i + 1) * tread, zBack = zBal - i * tread;
            float y = floorTop - (i + 1) * rise;
            Block(g, "Step", new Vector3((x0 + x1) * 0.5f, (y + bottom) * 0.5f, (zFront + zBack) * 0.5f),
                new Vector3(x1 - x0, y - bottom, tread + 0.01f), stone);
        }
        // 階段の下の踊り場(その先はもや)
        float zLanding = zBal - n * tread;
        if (zLanding > zEnd)
            Block(g, "Landing", new Vector3((x0 + x1) * 0.5f, (floorTop - drop + bottom) * 0.5f, (zLanding + zEnd) * 0.5f),
                new Vector3(x1 - x0, floorTop - drop - bottom, zLanding - zEnd), stone);

        // 手すり(中央は階段の降り口として空ける)と柱
        GameObject rail = FindPrefabByName("Handrail_A");
        GameObject post = pillarPrefab != null ? pillarPrefab : FindPrefabByName("Pillar_A");
        float cx = gridWidth * cellSize * 0.5f;
        float gap = Mathf.Max(4f, gridWidth * 0.4f) * cellSize;
        if (rail != null)
        {
            Piece rp = Measure(rail, true);
            float len = Mathf.Max(0.001f, rp.bounds.size.x);
            void RailRun(float a, float b)
            {
                float span = b - a;
                if (span < 0.5f * cellSize) return;
                int cnt = Mathf.Max(1, Mathf.RoundToInt(span / (2f * cellSize)));
                float seg = span / cnt, sc = seg / len;
                for (int i = 0; i < cnt; i++)
                    Place(rp, g, new Vector3(a + (i + 0.5f) * seg, floorTop, zBal + 0.15f * cellSize), 0f,
                        new Vector3(sc, sc, sc), false, tint ? "Wall" : null, wallTint);
            }
            RailRun(x0, cx - gap * 0.5f);
            RailRun(cx + gap * 0.5f, x1);
        }
        if (post != null)
        {
            Piece pp = Measure(post, false);
            float s = 1.6f * cellSize / Mathf.Max(0.001f, pp.bounds.size.y);
            foreach (float x in new[] { cx - gap * 0.5f, cx + gap * 0.5f })
                Place(pp, g, new Vector3(x, floorTop, zBal + 0.15f * cellSize), 0f, Vector3.one * s, false, tint ? "Wall" : null, wallTint);
            for (float x = x0 + 3f * cellSize; x < cx - gap * 0.5f - cellSize; x += 6f * cellSize)
                Place(pp, g, new Vector3(x, floorTop, zBal + 0.15f * cellSize), 0f, Vector3.one * s * 0.85f, false, tint ? "Wall" : null, wallTint);
            for (float x = x1 - 3f * cellSize; x > cx + gap * 0.5f + cellSize; x -= 6f * cellSize)
                Place(pp, g, new Vector3(x, floorTop, zBal + 0.15f * cellSize), 0f, Vector3.one * s * 0.85f, false, tint ? "Wall" : null, wallTint);
        }
        return drop;
    }

    // along が X 方向なら size そのまま、Z 方向なら X と Z を入れ替える
    private static Vector3 Orient(Vector3 along, Vector3 sizeAlongX) =>
        Mathf.Abs(along.x) > 0.5f ? sizeAlongX : new Vector3(sizeAlongX.z, sizeAlongX.y, sizeAlongX.x);

    // 外周の建築用の石: 壁のプレハブのマテリアルを複製して繰り返しを細かくしたもの
    private Material SkylineStone()
    {
        string path = $"{outputFolder}/CastleSkylineStone{MatSuffix}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        Material src = null;
        if (wallPrefab != null)
        {
            Renderer r = wallPrefab.GetComponentInChildren<Renderer>();
            if (r != null) src = r.sharedMaterial;
        }
        EnsureFolder(outputFolder);
        mat = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        Color c = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
        c = new Color(c.r * outerTint.r, c.g * outerTint.g, c.b * outerTint.b, 1f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        Vector2 tiling = new Vector2(2f, 2f);
        if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling);
        if (mat.HasProperty("_BumpMap")) mat.SetTextureScale("_BumpMap", tiling);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private void Block(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    // 円柱の塔+張り出し+円錐の屋根。basePos の y は無視して床の高さから建てる
    private void Tower(Transform parent, Vector3 basePos, float radius, float height, Material stone, Material roof, Mesh cone)
    {
        Transform t = new GameObject("Tower").transform;
        t.SetParent(parent, false);
        t.localPosition = new Vector3(basePos.x, floorTop, basePos.z);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.name = "Body";
        DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(t, false);
        body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
        body.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        body.GetComponent<MeshRenderer>().sharedMaterial = stone;
        GameObjectUtility.SetStaticEditorFlags(body, StaticEditorFlags.BatchingStatic);

        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "Ring";
        DestroyImmediate(ring.GetComponent<Collider>());
        ring.transform.SetParent(t, false);
        ring.transform.localPosition = new Vector3(0f, height + 0.15f * cellSize, 0f);
        ring.transform.localScale = new Vector3(radius * 2.3f, 0.15f * cellSize, radius * 2.3f);
        ring.GetComponent<MeshRenderer>().sharedMaterial = stone;
        GameObjectUtility.SetStaticEditorFlags(ring, StaticEditorFlags.BatchingStatic);

        Roof(t, "Roof", cone, roof, new Vector3(0f, height + 0.3f * cellSize, 0f),
            new Vector3(radius * 2.5f, radius * 2.4f, radius * 2.5f));
    }

    private void Roof(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    private Mesh SaveMeshAsset(Mesh mesh, string name)
    {
        EnsureFolder(outputFolder);
        string path = $"{outputFolder}/{name}{MatSuffix}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            DestroyImmediate(mesh);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // 底面の半径0.5・高さ1・底が原点の円錐
    private static Mesh ConeMesh(int segments)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
            int b = verts.Count;
            verts.Add(new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f);
            verts.Add(Vector3.up);
            verts.Add(new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f);
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
        }
        return FinishOutward(verts, tris, "Cone");
    }

    // 底面が1×1・高さ1・底が原点の四角錐
    private static Mesh PyramidMesh()
    {
        Vector3[] c = { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            int b = verts.Count;
            verts.Add(c[i]); verts.Add(Vector3.up); verts.Add(c[(i + 1) % 4]);
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
        }
        return FinishOutward(verts, tris, "Pyramid");
    }

    // 面が外(中心軸から離れる向き)を向くように三角形の並びをそろえてメッシュにする
    private static Mesh FinishOutward(List<Vector3> v, List<int> t, string name)
    {
        for (int i = 0; i < t.Count; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            Vector3 center = (a + b + c) / 3f;
            if (Vector3.Dot(n, new Vector3(center.x, 0f, center.z)) < 0f)
            {
                int tmp = t[i + 1];
                t[i + 1] = t[i + 2];
                t[i + 2] = tmp;
            }
        }
        Mesh m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static GameObject FindPrefabByName(string exactName)
    {
        foreach (string guid in AssetDatabase.FindAssets($"{exactName} t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == exactName)
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }

    private void BuildPillars(Transform parent, float wallThickness, StringBuilder log)
    {
        if (pillarPrefab == null) return;
        Piece pillar = Measure(pillarPrefab, false);
        float foot = Mathf.Max(0.001f, Mathf.Max(pillar.bounds.size.x, pillar.bounds.size.z));

        if (cornerPillars)
        {
            float size = Mathf.Max(pillarSizeCells * cellSize, wallThickness * 1.3f);
            float s = size / foot;
            float x0 = -outerFloorCells * cellSize - wallThickness * 0.5f;
            float x1 = (gridWidth + outerFloorCells) * cellSize + wallThickness * 0.5f;
            float z0 = -outerFloorCells * cellSize - wallThickness * 0.5f;
            float z1 = (gridHeight + outerFloorCells) * cellSize + wallThickness * 0.5f;

            if (wallNorth || wallWest) Place(pillar, parent, new Vector3(x0, floorTop, z1), 0f, Vector3.one * s, false, tint ? "Wall" : null, wallTint);
            if (wallNorth || wallEast) Place(pillar, parent, new Vector3(x1, floorTop, z1), 0f, Vector3.one * s, false, tint ? "Wall" : null, wallTint);
            if (wallSouth || wallWest) Place(pillar, parent, new Vector3(x0, floorTop, z0), 0f, Vector3.one * s, false, tint ? "Wall" : null, wallTint);
            if (wallSouth || wallEast) Place(pillar, parent, new Vector3(x1, floorTop, z0), 0f, Vector3.one * s, false, tint ? "Wall" : null, wallTint);
        }

        if (interiorPillars)
        {
            float s = pillarSizeCells * cellSize / foot;
            int carpetLeft = (gridWidth - carpetWidthCells) / 2;
            int leftX = carpetLeft - 1 - pillarDistanceFromCarpet;
            int rightX = carpetLeft + carpetWidthCells + pillarDistanceFromCarpet;
            List<Vector2Int> cells = new List<Vector2Int>();

            for (int z = pillarSpacing / 2; z < gridHeight; z += pillarSpacing)
            {
                if (leftX >= 0) cells.Add(new Vector2Int(leftX, z));
                if (rightX < gridWidth) cells.Add(new Vector2Int(rightX, z));
            }
            foreach (Vector2Int c in cells)
            {
                Vector3 pos = new Vector3((c.x + 0.5f) * cellSize, floorTop, (c.y + 0.5f) * cellSize);
                GameObject holder = Place(pillar, parent, pos, 0f, Vector3.one * s, false, tint ? "Wall" : null, wallTint);
                // どのマスの柱かを覚えておく(CSVで障害物が置かれたマスの柱は再生時に自動で隠れる)
                if (holder != null) holder.AddComponent<GridDecor>().Configure(c, Vector2Int.one);
            }
            if (cells.Count > 0)
            {
                log.Append(" 柱のマス(グリッド座標・通行不可にする場合はCSV側で)=");
                foreach (Vector2Int c in cells) log.Append($"({c.x},{c.y}) ");
            }
        }
    }

    // ------------------------------------------------------------ 配置の共通処理

    private sealed class Piece
    {
        public GameObject prefab;
        public float alignYaw;   // 長い辺をX方向に揃えるための回転
        public Bounds bounds;    // alignYaw適用後、原点に置いたときの見た目の範囲
    }

    // プレハブを一時的に原点へ置き、見た目の大きさを測る。
    private static Piece Measure(GameObject prefab, bool alignLongSideToX)
    {
        float yaw = 0f;
        Bounds b = MeasureAt(prefab, 0f);
        if (alignLongSideToX && b.size.z > b.size.x)
        {
            yaw = 90f;
            b = MeasureAt(prefab, 90f);
        }
        return new Piece { prefab = prefab, alignYaw = yaw, bounds = b };
    }

    private static Bounds MeasureAt(GameObject prefab, float yaw)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetPositionAndRotation(
            Vector3.zero, Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation);

        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        Bounds b = new Bounds(Vector3.zero, Vector3.one);
        bool first = true;
        foreach (Renderer r in renderers)
        {
            if (r is ParticleSystemRenderer) continue;
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        DestroyImmediate(go);
        return b;
    }

    /// <summary>
    /// 空の親(holder)を作って位置・向き・大きさを持たせ、その子にプレハブを置く。
    /// topAnchor=true なら上面の中心、false なら底面の中心が pos に来る。
    /// </summary>
    private GameObject Place(Piece piece, Transform parent, Vector3 pos, float yaw, Vector3 scale,
        bool topAnchor, string tintKind, Color tintColor)
    {
        GameObject holder = new GameObject(piece.prefab.name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = pos;
        holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.transform.localScale = scale;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(piece.prefab, holder.transform);
        Vector3 anchor = new Vector3(
            piece.bounds.center.x,
            topAnchor ? piece.bounds.max.y : piece.bounds.min.y,
            piece.bounds.center.z);
        inst.transform.localRotation = Quaternion.Euler(0f, piece.alignYaw, 0f) * piece.prefab.transform.rotation;
        inst.transform.localPosition = -anchor;
        inst.transform.localScale = piece.prefab.transform.localScale;

        if (removeColliders)
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
                DestroyImmediate(c);

        if (tintKind != null)
        {
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null) mats[i] = GetTinted(mats[i], tintKind, tintColor);
                r.sharedMaterials = mats;
            }
        }

        // 開け閉めする扉はStaticにすると動かなくなるので外す
        if (inst.GetComponentInChildren<CastleDoubleDoor>(true) != null) return holder;
        GameObjectUtility.SetStaticEditorFlags(holder, StaticEditorFlags.BatchingStatic);
        foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        return holder;
    }

    // ------------------------------------------------------------ 松明の火

    private int torchIndex;

    // 小物(松明)のてっぺんに TorchFlame を付ける。holderの+Zは部屋側を向いている
    private void AddFlame(GameObject holder, Piece piece)
    {
        GameObject go = new GameObject("TorchFlame");
        go.transform.SetParent(holder.transform, false);
        float sc = Mathf.Max(0.001f, propScale);
        go.transform.localPosition = new Vector3(0f, piece.bounds.size.y, 0f) + flameOffset / sc;

        bool withLight = torchLights && torchIndex % lightEveryTorches == 0;
        torchIndex++;
        TorchFlame flame = go.AddComponent<TorchFlame>();
        flame.Configure(GetTorchFlameMaterial(), flameSize, withLight);
    }

    // 炎用の加算合成マテリアルとテクスチャをアセットとして保存する(ビルドでも確実に表示されるように)
    private Material GetTorchFlameMaterial()
    {
        EnsureFolder(outputFolder);
        string matPath = $"{outputFolder}/TorchFlame{MatSuffix}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat != null) return mat;

        string texPath = $"{outputFolder}/TorchGlow{MatSuffix}.png";
        Texture2D tmp = TorchFlame.CreateGlowTexture(128);
        File.WriteAllBytes(texPath, tmp.EncodeToPNG());
        DestroyImmediate(tmp);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
        {
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        mat = TorchFlame.CreateFlameMaterial(tex);
        if (mat == null) return null;
        AssetDatabase.CreateAsset(mat, matPath);
        return mat;
    }

    private static Transform Child(GameObject root, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        return go.transform;
    }

    // ------------------------------------------------------------ マテリアル

    // 元のマテリアルをコピーして色を掛けた別ファイルを作る(元は書き換えない)。
    private Material GetTinted(Material src, string kind, Color mul)
    {
        if (src.name.Contains(MatSuffix)) return src;
        string key = src.GetInstanceID() + kind;
        if (materialCache.TryGetValue(key, out Material cached)) return cached;

        string path = $"{outputFolder}/{Sanitize(src.name)}{MatSuffix}_{kind}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(src);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = src.shader;
            mat.CopyPropertiesFromMaterial(src);
        }

        string prop = mat.HasProperty("_BaseColor") ? "_BaseColor" : mat.HasProperty("_Color") ? "_Color" : null;
        if (prop != null)
        {
            Color c = src.GetColor(prop);
            mat.SetColor(prop, new Color(c.r * mul.r, c.g * mul.g, c.b * mul.b, c.a));
        }
        EditorUtility.SetDirty(mat);
        materialCache[key] = mat;
        return mat;
    }

    // 絨毯用の単色マテリアル(URP Lit)。
    private Material GetFlatMaterial(string kind, Color color)
    {
        EnsureFolder(outputFolder);
        string path = $"{outputFolder}/{kind}{MatSuffix}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
    }


    // ------------------------------------------------------------ 保存

    private void SaveAsPrefab()
    {
        GameObject root = GameObject.Find(rootName);
        if (root == null)
        {
            EditorUtility.DisplayDialog("Castle Stage Generator",
                $"シーンに「{rootName}」がありません。先に生成してください。", "OK");
            return;
        }
        if (root.transform.position != Vector3.zero)
        {
            if (!EditorUtility.DisplayDialog("Castle Stage Generator",
                "ルートの位置が(0,0,0)ではありません。グリッドとずれますが保存しますか?", "保存", "やめる"))
                return;
        }

        EnsureFolder("Assets/Resources/Stages");
        string path = $"Assets/Resources/Stages/{rootName}.prefab";
        if (File.Exists(path) &&
            !EditorUtility.DisplayDialog("Castle Stage Generator", $"{path} を上書きしますか?", "上書き", "やめる"))
            return;

        PrefabUtility.SaveAsPrefabAssetAndConnect(root, path, InteractionMode.UserAction);
        Debug.Log($"Castle Stage Generator: 保存しました {path}", root);
    }
}
#endif
