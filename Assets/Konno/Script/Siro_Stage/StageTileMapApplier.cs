using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// プランナーの「StageN_TileLayout.csv」(0=通行可、1=通行不可、2=障害物)を読み、
/// ・BattleGrid の通行可否を設定する
/// ・フィールドに合ったマップチップ(壁・障害物の見た目)を並べる
/// BattleStageLoader から呼ばれる(Awake で Apply、Start のユニット配置前に ResolveUnitConflicts)。
/// 床・部屋の壁・絨毯などステージ共通の部分は地形Prefab(Resources/Stages/3D10 など)のまま。
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
public sealed class StageTileMapApplier : MonoBehaviour
{
    [Serializable]
    public sealed class StageTileEntry
    {
        [Tooltip("StageConfig.csv の StageID(例: 1、61)")]
        public string stageId;
        public TextAsset csv;
    }

    [Header("ステージごとのタイル配置CSV(右上の︙ >「CSVを名前から自動で割り当て」)")]
    [SerializeField] private List<StageTileEntry> layouts = new List<StageTileEntry>();

    [Header("フィールドごとの見た目(マップチップセット)")]
    [SerializeField] private List<TileChipSet> chipSets = new List<TileChipSet>();

    [Header("CSVの読み方(プランナーと要確認)")]
    [Tooltip("オン: CSVの1行目 = 手前(y=0・味方側)  オフ: 1行目 = 奥")]
    [SerializeField] private bool firstRowIsFront = true;

    [Tooltip("CSVの(列,行)から内部座標を求めるときに引く値。(0,0)=CSVの左上のマスが内部(0,0)")]
    [SerializeField] private Vector2Int csvOffset = Vector2Int.zero;

    [Tooltip("通行できる値。これ以外は通行不可")]
    [SerializeField] private List<int> walkableValues = new List<int> { 0 };

    [Header("見た目")]
    [SerializeField] private bool buildVisuals = true;

    [Tooltip("通行不可マスのグリッド表示(GridDebugView)を隠す")]
    [SerializeField] private bool hideGridTilesOnBlocked = true;

    [Tooltip("地形プレハブの飾り(GridDecor の付いた柱など)が、通行不可のマスと重なったら隠す")]
    [SerializeField] private bool hideDecorOnBlocked = true;

    [Header("柱(地形プレハブにある柱をCSVの位置へ並べ直す)")]
    [Tooltip("オン: 地形プレハブの柱(GridDecor の付いたもの)を、CSVで「柱の値」のマスへ並べ直す。足りなければ複製し、余った柱は隠す。\n" +
             "「今ある柱を使う」がオフなら、柱は全部隠してマップチップで置く")]
    [SerializeField] private bool hideFieldPillars = false;

    [Tooltip("今ある柱(地形プレハブの柱)を使う")]
    [SerializeField] private bool reuseFieldPillars = true;

    [Tooltip("柱にするCSVの値(城は3)")]
    [SerializeField] private int pillarValue = 3;

    [Tooltip("柱の太さ(マス)。0なら今の太さのまま")]
    [SerializeField, Min(0f)] private float pillarWidthCells = 0f;

    [Tooltip("柱の高さ(m)。0なら今の高さのまま")]
    [SerializeField, Min(0f)] private float pillarHeight = 0f;

    [Tooltip("柱をマスの中心からずらす量(マス。X=横、Y=奥)")]
    [SerializeField] private Vector2 pillarOffsetCells = Vector2.zero;

    [Tooltip("柱の底の高さ(m)。0=盤面の高さ。床に埋めたいときはマイナス")]
    [SerializeField] private float pillarYOffset = 0f;

    [Tooltip("チップをまとめて描画して軽くする(Static Batching)")]
    [SerializeField] private bool combineMeshes = true;

    [Tooltip("オン: 盤面のふち(CSVの外周)にはチップの見た目を出さない(通行不可のまま)。チップセット側の設定に関係なく効く")]
    [SerializeField] private bool hideAllBoardEdgeChips = true;

    [Header("ユニット配置CSVとの食い違い")]
    [Tooltip("オン: 通行不可マスにユニットが置かれていたら、警告を出してそのマスだけ通行可にする(暫定)\n" +
             "オフ: そのままにする(BattleUnitSpawner がエラーで配置を中止する)")]
    [SerializeField] private bool openBlockedSpawnCells = true;

    private BattleGrid grid;
    private Transform chipRoot;
    private readonly Dictionary<Vector2Int, GameObject> chipObjects = new Dictionary<Vector2Int, GameObject>();
    private readonly Dictionary<int, Material> fallbackMaterials = new Dictionary<int, Material>();
    private readonly HashSet<Vector2Int> unitConflictCells = new HashSet<Vector2Int>();

    /// <summary>ユニット配置CSVで、通行不可マスに置かれていたマスか(ResolveUnitConflicts の結果)。</summary>
    public bool WasBlockedForUnit(Vector2Int p) => unitConflictCells.Contains(p);

    /// <summary>今のステージのタイル値 [x, y](内部座標)。CSVが無ければ null。</summary>
    public int[,] Tiles { get; private set; }

    /// <summary>地形プレハブの柱を全部隠すか(デバッグシーンがステージ別プレハブの設定をまねる用)</summary>
    public bool HideFieldPillarsSetting { get => hideFieldPillars; set => hideFieldPillars = value; }

    /// <summary>柱の設定をほかの StageTileMapApplier からまねる(デバッグシーン用)</summary>
    public void CopyPillarSettingsFrom(StageTileMapApplier other)
    {
        hideFieldPillars = other != null && other.hideFieldPillars;
        if (other == null) return;
        reuseFieldPillars = other.reuseFieldPillars;
        pillarValue = other.pillarValue;
        pillarWidthCells = other.pillarWidthCells;
        pillarHeight = other.pillarHeight;
        pillarOffsetCells = other.pillarOffsetCells;
        pillarYOffset = other.pillarYOffset;
    }

    private bool UsesFieldPillars(Transform fieldRoot) =>
        hideFieldPillars && reuseFieldPillars && fieldRoot != null && fieldRoot.GetComponentInChildren<GridDecor>(true) != null;

    /// <summary>マスのタイル値。範囲外やCSVなしは -1。</summary>
    public int GetTile(Vector2Int p) =>
        Tiles != null && p.x >= 0 && p.y >= 0 && p.x < Tiles.GetLength(0) && p.y < Tiles.GetLength(1)
            ? Tiles[p.x, p.y] : -1;

    // ================================================================ 適用

    /// <summary>
    /// タイル配置を読み込んで通行可否と見た目を設定する。BattleStageLoader.Awake から呼ぶ。
    /// </summary>
    public bool Apply(string stageId, string fieldName, BattleGrid targetGrid, Transform fieldRoot)
    {
        grid = targetGrid;
        Tiles = null;
        unitConflictCells.Clear();
        Clear();
        if (grid == null) return false;

        TextAsset csv = FindCsv(stageId);
        if (csv == null)
        {
            Debug.LogWarning($"StageTileMapApplier: StageID={stageId} のタイル配置CSVが未設定です(全マス通行可のまま)。", this);
            return false;
        }

        int[,] raw;
        try
        {
            raw = Parse(csv.text);
        }
        catch (FormatException ex)
        {
            Debug.LogError($"StageTileMapApplier: {csv.name} の読込エラー: {ex.Message}", this);
            return false;
        }

        int rows = raw.GetLength(0);
        int cols = raw.GetLength(1);
        if (cols != grid.Width || rows != grid.Height)
            Debug.LogWarning($"StageTileMapApplier: {csv.name} は {cols}×{rows} マス、ステージは {grid.Width}×{grid.Height} マスです。", this);

        Tiles = new int[grid.Width, grid.Height]; // データの無いマスは 0(通行可)
        int blocked = 0;
        for (int r = 0; r < rows; r++)
        {
            int csvY = firstRowIsFront ? r : rows - 1 - r;
            for (int c = 0; c < cols; c++)
            {
                Vector2Int p = new Vector2Int(c - csvOffset.x, csvY - csvOffset.y);
                if (!grid.IsInside(p)) continue;
                int v = raw[r, c];
                Tiles[p.x, p.y] = v;
                bool walk = walkableValues.Contains(v);
                grid.SetWalkable(p, walk);
                if (!walk) blocked++;
            }
        }
        Debug.Log($"タイル配置: {csv.name} を適用(通行不可 {blocked} マス)", this);
        ApplyVisuals(fieldName, fieldRoot);
        return true;
    }

    private void ApplyVisuals(string fieldName, Transform fieldRoot)
    {
        if (buildVisuals)
        {
            // プレハブに焼き込み済み(同じCSV・同じフィールド)なら、それをそのまま使う
            Transform baked = FindBaked(fieldRoot);
            string want = BakedPrefix + TilesHash(Tiles, fieldName);
            if (baked != null && baked.name == want)
            {
                Debug.Log("タイル配置: プレハブに焼き込み済みの壁・障害物を使います。", this);
            }
            else
            {
                if (baked != null) Kill(baked.gameObject); // CSVが変わっていたら作り直す
                BuildChips(fieldName, fieldRoot);
            }
        }
        if (hideFieldPillars) HideFieldPillars(fieldRoot);
        if (UsesFieldPillars(fieldRoot))
        {
            int n = ArrangePillars(fieldRoot, (x, y) => Tiles[x, y], grid.Width, grid.Height, grid.CellSize);
            Debug.Log($"タイル配置: 地形プレハブの柱を {n} か所に並べ直しました。", this);
        }
        else if (hideDecorOnBlocked) HideDecorOnBlocked(fieldRoot);
        if (hideGridTilesOnBlocked && Application.isPlaying && isActiveAndEnabled) StartCoroutine(HideGridTilesNextFrame());
    }

    // ================================================================ 焼き込み(エディタでプレハブに壁・障害物を置いておく)

    public const string BakedPrefix = "TileChips_Baked_";

    private static Transform FindBaked(Transform fieldRoot)
    {
        if (fieldRoot == null) return null;
        foreach (Transform c in fieldRoot)
            if (c.name.StartsWith(BakedPrefix, StringComparison.Ordinal)) return c;
        return null;
    }

    /// <summary>タイル配置とフィールド名から作る目印(CSVが変わったかどうかの判定用)</summary>
    public static string TilesHash(int[,] tiles, string fieldName)
    {
        unchecked
        {
            uint h = 2166136261;
            foreach (char ch in fieldName ?? "") { h ^= ch; h *= 16777619; }
            if (tiles != null)
                foreach (int v in tiles) { h ^= (uint)v; h *= 16777619; }
            return h.ToString("x8");
        }
    }

    /// <summary>
    /// エディタ用: CSVどおりの壁・障害物をプレハブの中に作って残す(焼き込み)。
    /// ゲーム中は、CSVが同じならこれをそのまま使い、変わっていれば作り直す。
    /// </summary>
    public bool Bake(string stageId, string fieldName, BattleGrid g, Transform fieldRoot)
    {
        Transform old = FindBaked(fieldRoot);
        if (old != null) Kill(old.gameObject);
        if (!Apply(stageId, fieldName, g, fieldRoot)) return false;
        FinishBake(fieldName, fieldRoot);
        return true;
    }

    /// <summary>エディタ用: 編集中のタイル配列で焼き込む(ステージエディタで塗ったとき)</summary>
    public void BakeTiles(int[,] tiles, string fieldName, BattleGrid g, Transform fieldRoot)
    {
        Transform old = FindBaked(fieldRoot);
        if (old != null) Kill(old.gameObject);
        chipObjects.Clear();
        chipRoot = null;
        grid = g;
        Tiles = tiles;
        for (int x = 0; x < g.Width; x++)
            for (int y = 0; y < g.Height; y++)
                g.SetWalkable(new Vector2Int(x, y), walkableValues.Contains(tiles[x, y]));
        ApplyVisuals(fieldName, fieldRoot);
        FinishBake(fieldName, fieldRoot);
    }

    private void FinishBake(string fieldName, Transform fieldRoot)
    {
        if (chipRoot != null)
        {
            chipRoot.SetParent(fieldRoot, true);
            chipRoot.name = BakedPrefix + TilesHash(Tiles, fieldName);
        }
        chipRoot = null;          // 次の Apply で消さない
        chipObjects.Clear();
    }

    /// <summary>
    /// ユニット配置CSVの座標が通行不可マスと重なっていないか調べる。BattleStageLoader.Start の配置前に呼ぶ。
    /// </summary>
    public void ResolveUnitConflicts(string stageId, TextAsset charaLayoutCsv)
    {
        if (Tiles == null || grid == null || charaLayoutCsv == null) return;

        List<CsvRow> rows;
        try
        {
            rows = CsvReader.Read(charaLayoutCsv, "StageID");
        }
        catch (Exception)
        {
            return; // 配置CSVのエラーは BattleUnitSpawner 側で報告される
        }

        int conflicts = 0;
        foreach (CsvRow row in rows)
        {
            if (row.Get("StageID") != stageId) continue;
            BattleUnitRecord rec;
            try { rec = BattleUnitRecord.FromCsv(row); }
            catch (Exception) { continue; }

            if (!grid.IsInside(rec.Position) || grid.IsWalkable(rec.Position)) continue;
            conflicts++;
            unitConflictCells.Add(rec.Position);
            string msg = $"タイル配置と配置CSVの食い違い: {rec.Memo} CSV({rec.SourceX},{rec.SourceY}) → 内部{rec.Position} " +
                         $"はタイル値 {GetTile(rec.Position)}(通行不可)です。";
            if (openBlockedSpawnCells)
            {
                grid.SetWalkable(rec.Position, true);
                RemoveChip(rec.Position);
                Debug.LogWarning(msg + " 暫定でこのマスを通行可にしました。", this);
            }
            else
            {
                Debug.LogError(msg, this);
            }
        }
        if (conflicts > 0)
            Debug.LogWarning($"StageID={stageId}: {conflicts}体が通行不可マスに配置されています。" +
                             "タイル配置CSVの向き・ずれの設定か、配置CSVの座標を確認してください。", this);
    }

    // ================================================================ 見た目

    private static void Kill(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    /// <summary>このフィールドに使うチップセット(BuildChips と同じ選び方)</summary>
    public TileChipSet ChipSetFor(string fieldName) => chipSets.Find(s => s != null && s.FieldName == fieldName);

    /// <summary>チップセットを持っていないとき(ステージエディタのプレビュー用)に設定する</summary>
    public void SetChipSetsIfEmpty(List<TileChipSet> sets)
    {
        if (chipSets.Exists(c => c != null)) return;
        chipSets = new List<TileChipSet>(sets);
    }

    /// <summary>
    /// ステージエディタ用: 編集中のタイル配列から、壁・障害物の見た目(マップチップ)をその場で作る。
    /// 作ったものはシーン直下に置き、保存されないようにする。戻り値=プレビューのルート(消すときは DestroyImmediate)
    /// </summary>
    public GameObject BuildPreview(int[,] tiles, string fieldName, BattleGrid previewGrid, Transform fieldRoot)
    {
        grid = previewGrid;
        Tiles = tiles;
        chipObjects.Clear();
        chipRoot = null;
        BuildChips(fieldName, fieldRoot);
        GameObject root = chipRoot != null ? chipRoot.gameObject : null;
        if (root != null)
        {
            root.transform.SetParent(null, true);
            root.name = "TileChips_Preview(保存されません)";
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                t.gameObject.hideFlags = HideFlags.DontSave;
        }
        chipObjects.Clear();
        chipRoot = null;
        return root;
    }

    private void BuildChips(string fieldName, Transform fieldRoot)
    {
        TileChipSet set = chipSets.Find(s => s != null && s.FieldName == fieldName);
        if (set == null)
            Debug.LogWarning($"StageTileMapApplier: フィールド {fieldName} のマップチップセットがありません。仮の箱で表示します。", this);

        GameObject rootGo = new GameObject("TileChips");
        chipRoot = rootGo.transform;
        if (fieldRoot != null) chipRoot.SetParent(fieldRoot, true);
        chipRoot.SetPositionAndRotation(grid.transform.position, grid.transform.rotation);

        float scale = set != null ? grid.CellSize / set.ChipCellSize : 1f;
        System.Random rng = new System.Random((fieldName ?? "").GetHashCode());
        var culled = new List<Vector2Int>();
        innerCells.Clear();
        bool usesPillars = UsesFieldPillars(fieldRoot);

        // 1) 同じ値が N×N で固まっている所に大きなプレハブ(家・大木など)を置く
        if (set != null)
        {
            foreach (TileChipSet.Chip chip in set.Chips)
            {
                if (chip == null || chip.bigPrefab == null || walkableValues.Contains(chip.value)) continue;
                int n = Mathf.Max(2, chip.bigSize);
                for (int y = 0; y + n <= grid.Height; y++)
                for (int x = 0; x + n <= grid.Width; x++)
                {
                    if (!IsFreeBlock(x, y, n, chip.value)) continue;
                    GameObject big = Instantiate(chip.bigPrefab, chipRoot);
                    big.name = $"Big_{x}_{y}_{chip.value}";
                    big.transform.localScale = Vector3.Scale(chip.bigPrefab.transform.localScale, chip.bigScale) * scale;
                    if (chip.bigRandomRotate)
                        big.transform.rotation = Quaternion.Euler(0f, rng.Next(4) * 90f, 0f);
                    Vector3 a = grid.CellToWorld(new Vector2Int(x, y));
                    Vector3 b = grid.CellToWorld(new Vector2Int(x + n - 1, y + n - 1));
                    big.transform.position = (a + b) * 0.5f;
                    if (chip.fitToCell) FitToCell(big, chip, (a + b) * 0.5f, n);
                    for (int dx = 0; dx < n; dx++)
                    for (int dy = 0; dy < n; dy++)
                        chipObjects[new Vector2Int(x + dx, y + dy)] = big;
                }
            }
        }

        // 2) 残りのマスに1マス用のチップを置く
        for (int x = 0; x < grid.Width; x++)
        for (int y = 0; y < grid.Height; y++)
        {
            int v = Tiles[x, y];
            if (walkableValues.Contains(v)) continue; // 通行できる床は地形Prefabの床をそのまま使う

            Vector2Int p = new Vector2Int(x, y);
            if (chipObjects.ContainsKey(p)) continue; // 大きなプレハブで埋まっている
            if (usesPillars && v == pillarValue) continue; // 今ある柱を並べ直して使う

            TileChipSet.Chip chip = set != null ? set.Find(v) : null;
            List<GameObject> candidates = chip != null ? chip.Candidates() : null;
            GameObject go;
            if (chip != null && chip.onlyNextToFloor && !NextToFloor(p))
            {
                // 壁の奥: 壁は置かず、暗い板など(あれば)を床の高さに敷く
                if (chip.innerPrefab != null)
                {
                    go = Instantiate(chip.innerPrefab, chipRoot);
                    go.name = $"Inner_{x}_{y}_{v}";
                    go.transform.position = grid.CellToWorld(p);
                    FitFill(go, grid.CellToWorld(p), chip.innerHeight);
                    chipObjects[p] = go;
                }
                innerCells.Add(p);
                continue;
            }
            if ((hideAllBoardEdgeChips || (chip != null && chip.hideOnBoardEdge)) && IsBoardEdge(p))
                continue; // ふちは見た目なし(通行不可のまま)
            if (chip != null && chip.HasEdge && IsBoardEdge(p))
            {
                go = MakeEdgeChip(chip, p, scale, rng);
                go.name = $"Edge_{x}_{y}_{v}";
                chipObjects[p] = go;
                continue;
            }
            if (candidates != null && candidates.Count > 0)
            {
                GameObject prefab = candidates[rng.Next(candidates.Count)];
                go = Instantiate(prefab, chipRoot);
                float jitter = 1f + ((float)rng.NextDouble() * 2f - 1f) * chip.scaleJitter;
                go.transform.localScale = Vector3.Scale(prefab.transform.localScale, chip.scale) * (scale * jitter);
                if (chip.randomRotate)
                    go.transform.rotation = Quaternion.Euler(0f, rng.Next(4) * 90f, 0f);
                else if (chip.rotationY != 0f)
                    go.transform.rotation = Quaternion.Euler(0f, chip.rotationY, 0f);
                else
                    culled.Add(p);
            }
            else
            {
                go = MakeFallback(v);
                go.transform.SetParent(chipRoot, false);
            }
            go.name = $"Chip_{x}_{y}_{v}";
            go.transform.position = grid.CellToWorld(p);
            if (chip != null && chip.fitToCell && candidates != null && candidates.Count > 0)
                FitToCell(go, chip, grid.CellToWorld(p));
            chipObjects[p] = go;
        }

        // 同じ値のチップが隣り合う面は見えないので消す(子の Face_N / Face_S / Face_E / Face_W)
        foreach (Vector2Int p in culled)
        {
            Transform t = chipObjects[p].transform;
            int v = Tiles[p.x, p.y];
            HideFaceIfSame(t, p + Vector2Int.up, v, "Face_N");
            HideFaceIfSame(t, p + Vector2Int.down, v, "Face_S");
            HideFaceIfSame(t, p + Vector2Int.right, v, "Face_E");
            HideFaceIfSame(t, p + Vector2Int.left, v, "Face_W");
        }

        if (combineMeshes && Application.isPlaying) StaticBatchingUtility.Combine(rootGo);
    }

    // 地形プレハブの柱を全部隠し、柱が通行不可にしていたマスをCSVどおりに戻す
    private void HideFieldPillars(Transform fieldRoot)
    {
        if (fieldRoot == null) return;
        int hidden = 0;
        foreach (GridDecor decor in fieldRoot.GetComponentsInChildren<GridDecor>(true))
        {
            foreach (GridObstacle ob in decor.GetComponentsInChildren<GridObstacle>(true))
            {
                for (int x = ob.Cell.x; x < ob.Cell.x + ob.Size.x; x++)
                for (int y = ob.Cell.y; y < ob.Cell.y + ob.Size.y; y++)
                {
                    Vector2Int p = new Vector2Int(x, y);
                    if (grid.IsInside(p)) grid.SetWalkable(p, walkableValues.Contains(Tiles[x, y]));
                }
                if (!reuseFieldPillars) Kill(ob); // 隠したあとで通行不可にしないように
            }
            decor.gameObject.SetActive(false);
            hidden++;
        }
        if (hidden > 0 && !reuseFieldPillars) Debug.Log($"タイル配置: 地形プレハブの柱を {hidden} 本隠しました(柱はマップチップで置きます)。", this);
    }

    /// <summary>
    /// 地形プレハブの柱を、タイルが pillarValue のマスへ並べ直す(ゲーム中とステージエディタのプレビューの両方で使う)。
    /// 足りない分は1本目を複製し、余った柱は隠す。太さ・高さ・ずれは設定どおりにそろえる。戻り値=並べた本数
    /// </summary>
    public int ArrangePillars(Transform fieldRoot, System.Func<int, int, int> tileAt, int width, int height, float cellSize)
    {
        if (fieldRoot == null) return 0;
        var pillars = new List<GridDecor>(fieldRoot.GetComponentsInChildren<GridDecor>(true));
        if (pillars.Count == 0) return 0;
        GridDecor template = pillars[0];

        var cells = new List<Vector2Int>();
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            if (tileAt(x, y) == pillarValue) cells.Add(new Vector2Int(x, y));

        for (int i = 0; i < Mathf.Max(cells.Count, pillars.Count); i++)
        {
            if (i >= cells.Count) { pillars[i].gameObject.SetActive(false); continue; }
            GridDecor d;
            if (i < pillars.Count) d = pillars[i];
            else
            {
                d = Instantiate(template, template.transform.parent);
                d.name = template.name;
                pillars.Add(d);
            }
            d.gameObject.SetActive(true);
            Vector2Int c = cells[i];
            d.Configure(c, Vector2Int.one);
            GridObstacle ob = d.GetComponent<GridObstacle>();
            if (ob != null) ob.Configure(c, Vector2Int.one);
            PlacePillar(d.transform, fieldRoot, c, cellSize);
        }
        return cells.Count;
    }

    private void PlacePillar(Transform t, Transform fieldRoot, Vector2Int c, float cellSize)
    {
        Renderer[] rs = t.GetComponentsInChildren<Renderer>(true);
        if (rs.Length == 0) return;
        Bounds b = Encapsulate(rs);
        Vector3 ls = t.localScale;
        float foot = Mathf.Max(b.size.x, b.size.z);
        if (pillarWidthCells > 0f && foot > 0.0001f)
        {
            float k = pillarWidthCells * cellSize / foot;
            ls.x *= k; ls.z *= k;
        }
        if (pillarHeight > 0f && b.size.y > 0.0001f) ls.y *= pillarHeight / b.size.y;
        t.localScale = ls;

        Vector3 center = fieldRoot.position + new Vector3(
            (c.x + 0.5f + pillarOffsetCells.x) * cellSize, 0f, (c.y + 0.5f + pillarOffsetCells.y) * cellSize);
        b = Encapsulate(rs);
        float bottom = fieldRoot.position.y + pillarYOffset; // 柱の底 = 盤面の高さ + ずれ
        t.position += new Vector3(center.x - b.center.x, bottom - b.min.y, center.z - b.center.z);
    }

    private static Bounds Encapsulate(Renderer[] rs)
    {
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    // マスに合わせて大きさ・位置をそろえる(TileChipSet の fitToCell)
    private void FitToCell(GameObject go, TileChipSet.Chip chip, Vector3 cellCenter, int cells = 1)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        float foot = Mathf.Max(b.size.x, b.size.z);
        if (foot < 0.0001f) return;
        float k = grid.CellSize * cells * chip.fitFootprint / foot;
        Vector3 ls = go.transform.localScale * k;
        if (chip.fitHeight > 0f && b.size.y > 0.0001f)
            ls.y = go.transform.localScale.y * chip.fitHeight / b.size.y;
        go.transform.localScale = ls;

        b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        go.transform.position += new Vector3(cellCenter.x - b.center.x, cellCenter.y - b.min.y, cellCenter.z - b.center.z);
    }

    // 地形プレハブの飾りのうち、通行不可マス(壁・障害物)と重なるものを隠す
    private void HideDecorOnBlocked(Transform fieldRoot)
    {
        if (fieldRoot == null) return;
        int hidden = 0;
        foreach (GridDecor decor in fieldRoot.GetComponentsInChildren<GridDecor>(true))
        {
            bool blocked = decor.AnyCell(p => grid.IsInside(p) && !grid.IsWalkable(p));
            decor.gameObject.SetActive(!blocked);
            if (blocked) hidden++;
        }
        if (hidden > 0) Debug.Log($"タイル配置: 障害物と重なる飾りを {hidden} 個隠しました。", this);
    }

    private bool IsBoardEdge(Vector2Int p) =>
        p.x == 0 || p.y == 0 || p.x == grid.Width - 1 || p.y == grid.Height - 1;

    // 盤面のふちのマス用。ふちに沿う向きに回し、四隅と一定間隔には柱を置く
    private GameObject MakeEdgeChip(TileChipSet.Chip chip, Vector2Int p, float cellScale, System.Random rng)
    {
        bool left = p.x == 0, right = p.x == grid.Width - 1;
        bool bottom = p.y == 0, top = p.y == grid.Height - 1;
        bool corner = (left || right) && (bottom || top);
        bool horizontal = (bottom || top) && !corner;
        int along = horizontal ? p.x : p.y;

        var walls = chip.edgePrefabs != null ? chip.edgePrefabs.FindAll(g => g != null) : new List<GameObject>();
        bool post = chip.edgePostPrefab != null &&
                    (corner || walls.Count == 0 || (chip.edgePostEvery > 0 && along % chip.edgePostEvery == 0));
        GameObject prefab = post ? chip.edgePostPrefab : walls[rng.Next(walls.Count)];

        // +Z が盤面の内側を向くように回す(下辺=0 上辺=180 左辺=90 右辺=270)
        float yaw = corner ? 0f : bottom ? 0f : top ? 180f : left ? 90f : 270f;

        GameObject go = Instantiate(prefab, chipRoot);
        go.transform.localScale = prefab.transform.localScale * cellScale;
        go.transform.rotation = grid.transform.rotation * Quaternion.Euler(0f, yaw, 0f);
        go.transform.position = grid.CellToWorld(p);
        return go;
    }

    // (x,y) から n×n のマスがすべて value で、まだ何も置かれていないか
    private bool IsFreeBlock(int x, int y, int n, int value)
    {
        for (int dx = 0; dx < n; dx++)
        for (int dy = 0; dy < n; dy++)
        {
            Vector2Int p = new Vector2Int(x + dx, y + dy);
            if (Tiles[p.x, p.y] != value || chipObjects.ContainsKey(p)) return false;
        }
        return true;
    }

    private readonly HashSet<Vector2Int> innerCells = new HashSet<Vector2Int>();

    // 8方向のとなりに通れるマスがあるか
    private bool NextToFloor(Vector2Int p)
    {
        for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0) continue;
                var q = new Vector2Int(p.x + dx, p.y + dy);
                if (grid.IsInside(q) && walkableValues.Contains(Tiles[q.x, q.y])) return true;
            }
        return false;
    }

    // 奥のマスの板: 1マスちょうどの広さ、指定の高さにして、底を床にそろえる
    private void FitFill(GameObject go, Vector3 center, float height)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return;
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        Vector3 ls = go.transform.localScale;
        if (b.size.x > 0.0001f) ls.x *= grid.CellSize / b.size.x;
        if (b.size.z > 0.0001f) ls.z *= grid.CellSize / b.size.z;
        if (b.size.y > 0.0001f) ls.y *= height / b.size.y;
        go.transform.localScale = ls;
        b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        go.transform.position += new Vector3(center.x - b.center.x, center.y - b.min.y, center.z - b.center.z);
    }

    private void HideFaceIfSame(Transform chip, Vector2Int neighbor, int value, string faceName)
    {
        if (GetTile(neighbor) != value || !chipObjects.ContainsKey(neighbor) || innerCells.Contains(neighbor)) return;
        Transform face = FindDeep(chip, faceName);
        if (face != null) face.gameObject.SetActive(false);
    }

    // 子孫の中から名前で探す(Face_N などが孫の階層にあっても見つける)
    private static Transform FindDeep(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            Transform found = FindDeep(child, name);
            if (found != null) return found;
        }
        return null;
    }

    private GameObject MakeFallback(int value)
    {
        float cs = grid.CellSize;
        float h = value == 1 ? 1.6f * cs : 0.7f * cs;
        GameObject holder = new GameObject();
        GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Kill(box.GetComponent<Collider>());
        box.transform.SetParent(holder.transform, false);
        box.transform.localPosition = new Vector3(0f, h * 0.5f - 0.03f, 0f);
        box.transform.localScale = new Vector3(cs * 0.98f, h, cs * 0.98f);
        box.GetComponent<MeshRenderer>().sharedMaterial = FallbackMaterial(value);
        return holder;
    }

    private Material FallbackMaterial(int value)
    {
        if (fallbackMaterials.TryGetValue(value, out Material m)) return m;
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Color c = value == 1 ? new Color(0.35f, 0.34f, 0.33f) : new Color(0.45f, 0.33f, 0.22f);
        m = new Material(shader);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        fallbackMaterials[value] = m;
        return m;
    }

    private void RemoveChip(Vector2Int p)
    {
        if (!chipObjects.TryGetValue(p, out GameObject go)) return;
        // 大きなプレハブは複数マスを覆っているので、覆っているマスの登録もまとめて外す
        var keys = new List<Vector2Int>();
        foreach (var kv in chipObjects) if (kv.Value == go) keys.Add(kv.Key);
        foreach (Vector2Int k in keys) chipObjects.Remove(k);
        if (go != null) Kill(go);
        if (Tiles != null) Tiles[p.x, p.y] = walkableValues.Count > 0 ? walkableValues[0] : 0;
    }

    private IEnumerator HideGridTilesNextFrame()
    {
        yield return null; // GridDebugView.Start がマスを作り終わるのを待つ
        if (grid == null) yield break;
        for (int x = 0; x < grid.Width; x++)
        for (int y = 0; y < grid.Height; y++)
        {
            if (grid.IsWalkable(new Vector2Int(x, y))) continue;
            Transform tile = grid.transform.Find($"GridCell_{x}_{y}");
            if (tile != null) tile.gameObject.SetActive(false);
        }
    }

    private void Clear()
    {
        chipObjects.Clear();
        if (chipRoot != null) Kill(chipRoot.gameObject);
        chipRoot = null;
    }

    private void OnDestroy()
    {
        foreach (Material m in fallbackMaterials.Values)
            if (m != null) Destroy(m);
    }

    // ================================================================ CSV

    private TextAsset FindCsv(string stageId)
    {
        string id = (stageId ?? "").Trim();
        StageTileEntry e = layouts.Find(l => l != null && l.csv != null && (l.stageId ?? "").Trim() == id);
        return e?.csv;
    }

    /// <summary>ヘッダーなしの数字だけのCSVを [行, 列] で読む。空行は無視、短い行は 0 で埋める。</summary>
    public static int[,] Parse(string text)
    {
        var lines = new List<string[]>();
        foreach (string rawLine in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            string line = rawLine.Trim().TrimStart('﻿');
            if (line.Length == 0 || line.Replace(",", "").Trim().Length == 0) continue;
            lines.Add(line.Split(','));
        }
        if (lines.Count == 0) throw new FormatException("中身がありません。");

        int cols = 0;
        foreach (string[] l in lines) cols = Mathf.Max(cols, l.Length);
        int[,] result = new int[lines.Count, cols];
        for (int r = 0; r < lines.Count; r++)
        for (int c = 0; c < lines[r].Length; c++)
        {
            string s = lines[r][c].Trim();
            if (s.Length == 0) continue;
            if (!int.TryParse(s, out int v))
                throw new FormatException($"{r + 1}行{c + 1}列目「{s}」は数字ではありません。");
            result[r, c] = v;
        }
        return result;
    }

#if UNITY_EDITOR
    /// <summary>
    /// プロジェクト内の「StageN_TileLayout」を探して StageID N に割り当てる。
    /// 「Stage6_2_TileLayout」のように名前と StageID が一致しないものは、下の対応表で補正する。
    /// </summary>
    [ContextMenu("CSVを名前から自動で割り当て")]
    private void AutoAssignLayouts()
    {
        // 名前の数字と StageID が一致しないものの対応表(StageConfig.csv に合わせる)
        var special = new Dictionary<string, string> { { "Stage6_2_TileLayout", "61" } };

        string[] guids = UnityEditor.AssetDatabase.FindAssets("_TileLayout t:TextAsset");
        int added = 0;
        foreach (string guid in guids)
        {
            string path = UnityEditor.AssetDatabase.GUIDToAssetPath(guid);
            TextAsset asset = UnityEditor.AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (asset == null || !asset.name.StartsWith("Stage") || !asset.name.EndsWith("_TileLayout")) continue;

            string id = special.TryGetValue(asset.name, out string s)
                ? s
                : asset.name.Substring(5, asset.name.Length - 5 - "_TileLayout".Length);
            if (!int.TryParse(id, out _)) continue;

            StageTileEntry entry = layouts.Find(l => l != null && l.stageId == id);
            if (entry == null) { entry = new StageTileEntry { stageId = id }; layouts.Add(entry); }
            entry.csv = asset;
            added++;
        }
        layouts.Sort((a, b) => string.CompareOrdinal((a?.stageId ?? "").PadLeft(4, '0'), (b?.stageId ?? "").PadLeft(4, '0')));
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"StageTileMapApplier: {added}件のタイル配置CSVを割り当てました。", this);
    }
#endif
}
