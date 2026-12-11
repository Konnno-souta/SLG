using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// 2つのステージをつなぐ道
// ・From のステージがクリアされると道が開く
// ・道は「1マス分のプレハブ」を並べて作るので、見た目はプレハブを差し替えるだけで変えられる
// ・長さはステージの位置から自動で計算する
// ・Connect をオンにすると、マスを道の向きに伸ばして隙間なくつなげる
// ・Bend Points（曲がり角）を置くと、そこを通るように道が曲がる（Player もその道に沿って歩く）
// ・Pieces Root の子に置いた画像（カーブなどの部品）も、道の一部として一緒に開く
// ・Ribbon Material を入れると、道の画像を「帯」として道の形に沿って曲げて貼る（カーブも自動）
//   → 自動のマス（Segment Prefab）と手で並べた部品は、どちらか片方だけでも、両方でも使える
public class StageRoad : MonoBehaviour
{
    [Header("つなぐステージ")]
    [SerializeField] StagePoint from;   // このステージをクリアすると開く
    [SerializeField] StagePoint to;

    [Header("曲がり角")]
    [Tooltip("道が通る曲がり角（From → 曲がり角 → To の順に通る）。Road の「︙」→「曲がり角を追加」で作れる")]
    [SerializeField] List<Transform> bendPoints = new List<Transform>();
    [Tooltip("オンにすると、曲がり角をなめらかなカーブでつなぐ。オフならカクッと曲がる")]
    [SerializeField] bool smoothCurve = true;
    [Tooltip("カーブのなめらかさ（大きいほどなめらか）")]
    [SerializeField, Range(4, 32)] int curveResolution = 12;

    [Header("見た目")]
    [Tooltip("開いた道の1マス（Quad、Cube、画像を貼った板など何でもOK）。手で並べた部品だけで作るなら空でOK")]
    [SerializeField] GameObject segmentPrefab;
    [Tooltip("手で並べた道の部品（カーブの画像など）の親。この子オブジェクトが、道が開いたときに From 側から順番に出てくる")]
    [SerializeField] Transform piecesRoot;

    [Header("帯（道の画像を道の形に沿って貼る）")]
    [Tooltip("道の画像を貼ったマテリアル。入れると、道の形（カーブも）に沿って画像を曲げて貼る。空なら使わない")]
    [SerializeField] Material ribbonMaterial;
    [Tooltip("道の幅")]
    [SerializeField] float ribbonWidth = 0.6f;
    [Tooltip("画像1枚分の長さ。0 なら画像の縦横比から自動で決める")]
    [SerializeField] float ribbonTileLength = 0f;
    [Tooltip("カーブを細かく分ける間隔。小さいほどなめらか")]
    [SerializeField] float ribbonStep = 0.05f;
    [Tooltip("開くときに、道が伸びていく時間（秒）")]
    [SerializeField] float ribbonRevealDuration = 1.2f;
    [Tooltip("オン：ゆっくり出始めて、ゆっくり止まる　オフ：一定の速さで伸びる")]
    [SerializeField] bool ribbonEaseInOut = true;
    [Tooltip("まだ開いていない道の1マス。空なら未開放のときは何も表示しない")]
    [SerializeField] GameObject lockedSegmentPrefab;
    [Tooltip("マスの間隔")]
    [SerializeField] float spacing = 1f;
    [Tooltip("ステージから道をどれだけ離して始めるか")]
    [SerializeField] float startOffset = 1f;
    [SerializeField] float endOffset = 1f;
    [Tooltip("道の高さ（地面に埋まらないよう少し浮かせる）")]
    [SerializeField] float roadY = 0.02f;
    [Tooltip("マスを道の向きに合わせて回転させる")]
    [SerializeField] bool alignToDirection = true;

    [Header("つなげる")]
    [Tooltip("オンにすると、マスを道の向きに伸ばして隙間なくつなげる")]
    [SerializeField] bool connect = true;
    [Tooltip("つなぎ目に線が見えるときに少し重ねる量（マスの長さに対する割合）。カーブでは少し大きめがおすすめ")]
    [SerializeField, Range(0f, 0.3f)] float overlap = 0.02f;

    [Header("開放演出")]
    [SerializeField] float openDelay = 0.3f;       // 演出が始まるまでの待ち
    [SerializeField] float appearInterval = 0.08f; // 1マスずつ出る間隔
    [SerializeField] float popDuration = 0.25f;    // 1マスが出きるまでの時間

    // 開放演出中の道の数（演出中は操作を止めるため）
    public static int OpeningCount { get; private set; }
    public static bool AnyOpening => OpeningCount > 0;

    // 道の1部品（自動のマス、または手で並べた画像）
    class Piece
    {
        public GameObject open;     // 開いたときに出すもの
        public GameObject locked;   // 開く前に出しておくもの（なければ null）
        public Vector3 baseScale;
        public float distance;      // From からの道のりの距離（出てくる順番に使う）
    }
    readonly List<Piece> pieces = new List<Piece>();

    // 帯
    MeshFilter ribbonFilter;
    MeshRenderer ribbonRenderer;
    Mesh ribbonMesh;
    readonly List<Vector3> ribbonPoints = new List<Vector3>();   // 中心線（道のりの順）
    readonly List<Vector3> ribbonDirs = new List<Vector3>();
    readonly List<float> ribbonDist = new List<float>();         // 帯の始まりからの距離
    bool opened;
    bool animating;

    string RoadKey => $"{from.stageId}_{to.stageId}";
    bool ShouldBeOpen => from != null && from.IsCleared;

    // ほかのスクリプトから道のつながりを調べるため
    public StagePoint From => from;
    public StagePoint To => to;
    public bool IsOpen => ShouldBeOpen;

    // 道を通れるか：両側のステージが解放されていれば通れる
    // （クリア以外の方法で解放した場合でも、行き来できるようにするため）
    public bool IsWalkable => from != null && to != null && from.IsUnlocked && to.IsUnlocked;

    // stage から、この道を通って行ける先（通れない・つながっていなければ null）
    public StagePoint GetOtherSide(StagePoint stage)
    {
        if (!IsWalkable) return null;
        if (stage == from) return to;
        if (stage == to) return from;
        return null;
    }

    // start のステージから道に沿って distance だけ進んだ位置（道がどちらへ伸びているかを調べるため）
    public Vector3 GetLeavePoint(StagePoint start, float distance)
    {
        List<Vector3> line = GetPathLine();
        if (start == to) line.Reverse();

        var cum = new List<float> { 0f };
        for (int i = 1; i < line.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(line[i - 1], line[i]));

        // 道が短いときは、道の長さの半分まで
        float d = Mathf.Min(distance, cum[cum.Count - 1] * 0.5f);
        Sample(line, cum, d, out Vector3 pos, out _);
        return pos;
    }

    // start のステージから反対側のステージまで、道に沿って歩くための通過点
    // （最後の点は行き先の Stand Position）
    public List<Vector3> GetWalkPath(StagePoint start)
    {
        var result = new List<Vector3>();
        StagePoint goal = start == from ? to : from;

        List<Vector3> line = GetPathLine();
        if (start == to) line.Reverse();

        // 最初（出発地点）と最後（到着地点）を除いた、途中の点
        for (int i = 1; i < line.Count - 1; i++) result.Add(line[i]);
        result.Add(goal.StandPosition);
        return result;
    }

    void OnEnable() { StageProgress.OnCleared += HandleCleared; }
    void OnDisable() { StageProgress.OnCleared -= HandleCleared; }

    void Start()
    {
        if (from == null || to == null || (segmentPrefab == null && piecesRoot == null && ribbonMaterial == null))
        {
            Debug.LogWarning($"[StageRoad] {name}: From / To と、Segment Prefab・Pieces Root・Ribbon Material のどれかを設定してください", this);
            return;
        }

        Build();

        if (!ShouldBeOpen) return;

        if (StageProgress.IsRoadShown(RoadKey)) ShowOpenedImmediately();
        else StartCoroutine(OpenAnimation());   // クリア後はじめてマップに来たときだけ演出
    }

    // プレイ中にクリアされた場合（デバッグ用のクリアなど）
    void HandleCleared(int stageId)
    {
        if (from != null && stageId == from.stageId && !opened && (pieces.Count > 0 || ribbonMesh != null))
            StartCoroutine(OpenAnimation());
    }

    // ---- 道の形 ----

    // From → 曲がり角 → To の点（高さは roadY）
    List<Vector3> GetControlPoints()
    {
        var pts = new List<Vector3>();
        pts.Add(Flat(from.transform.position));
        foreach (var b in bendPoints) if (b != null) pts.Add(Flat(b.position));
        pts.Add(Flat(to.transform.position));
        return pts;
    }

    Vector3 Flat(Vector3 p) { p.y = roadY; return p; }

    // 道の中心線（カーブの場合は細かく分けた折れ線）
    List<Vector3> GetPathLine()
    {
        List<Vector3> cp = GetControlPoints();
        if (!smoothCurve || cp.Count < 3) return cp;

        // Catmull-Rom 曲線：すべての曲がり角を通る、なめらかなカーブ
        var line = new List<Vector3>();
        for (int i = 0; i < cp.Count - 1; i++)
        {
            Vector3 p0 = i > 0 ? cp[i - 1] : cp[i] * 2f - cp[i + 1];
            Vector3 p1 = cp[i];
            Vector3 p2 = cp[i + 1];
            Vector3 p3 = i + 2 < cp.Count ? cp[i + 2] : cp[i + 1] * 2f - cp[i];

            for (int s = 0; s < curveResolution; s++)
            {
                float t = s / (float)curveResolution;
                line.Add(CatmullRom(p0, p1, p2, p3, t));
            }
        }
        line.Add(cp[cp.Count - 1]);
        return line;
    }

    static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
    {
        float t2 = t * t, t3 = t2 * t;
        return 0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    // 中心線上で、始点から distance だけ進んだ位置と向き
    static void Sample(List<Vector3> line, List<float> cum, float distance, out Vector3 pos, out Vector3 dir)
    {
        int i = 1;
        while (i < line.Count - 1 && cum[i] < distance) i++;

        float segLen = cum[i] - cum[i - 1];
        float t = segLen > 0.0001f ? (distance - cum[i - 1]) / segLen : 0f;
        pos = Vector3.Lerp(line[i - 1], line[i], Mathf.Clamp01(t));
        dir = line[i] - line[i - 1];
        dir = dir.sqrMagnitude > 0.000001f ? dir.normalized : Vector3.forward;
    }

    // マスを置く位置・向きを計算する（両端の余白を除いた区間に、道に沿って均等に並べる）
    void GetSegments(List<Vector3> positions, List<Quaternion> rotations, out float step)
    {
        step = 0f;

        List<Vector3> line = GetPathLine();
        var cum = new List<float> { 0f };
        for (int i = 1; i < line.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(line[i - 1], line[i]));
        float total = cum[cum.Count - 1];

        float usable = total - startOffset - endOffset;
        if (usable < 0f || line.Count < 2) return;

        int count;
        float firstDist;
        if (connect)
        {
            // つなげる場合：区間をちょうど埋めるように、マスの中心を並べる
            count = Mathf.Max(1, Mathf.RoundToInt(usable / Mathf.Max(0.01f, spacing)));
            step = usable / count;
            firstDist = startOffset + step * 0.5f;
        }
        else
        {
            count = Mathf.Max(1, Mathf.FloorToInt(usable / Mathf.Max(0.01f, spacing)) + 1);
            step = count > 1 ? usable / (count - 1) : 0f;
            firstDist = count > 1 ? startOffset : total * 0.5f;
        }

        for (int i = 0; i < count; i++)
        {
            Sample(line, cum, firstDist + step * i, out Vector3 pos, out Vector3 dir);
            positions.Add(pos);
            rotations.Add(alignToDirection ? Quaternion.LookRotation(dir, Vector3.up) : Quaternion.identity);
        }
    }

    // ---- 道を作る ----
    void Build()
    {
        List<Vector3> line = GetPathLine();

        // 1. 自動で並べるマス
        if (segmentPrefab != null)
        {
            var positions = new List<Vector3>();
            var rotations = new List<Quaternion>();
            GetSegments(positions, rotations, out float step);

            for (int i = 0; i < positions.Count; i++)
            {
                GameObject seg = CreateSegment(segmentPrefab, positions[i], rotations[i], step, $"Segment_{i}");
                GameObject locked = lockedSegmentPrefab != null
                    ? CreateSegment(lockedSegmentPrefab, positions[i], rotations[i], step, $"Locked_{i}")
                    : null;

                pieces.Add(new Piece
                {
                    open = seg,
                    locked = locked,
                    baseScale = seg.transform.localScale,
                    distance = DistanceAlong(line, positions[i]),
                });
                seg.SetActive(false);
            }
        }

        // 2. 手で並べた部品（Pieces Root の子）
        if (piecesRoot != null)
        {
            foreach (Transform child in piecesRoot)
            {
                pieces.Add(new Piece
                {
                    open = child.gameObject,
                    baseScale = child.localScale,
                    distance = DistanceAlong(line, child.position),
                });
                child.gameObject.SetActive(false);   // 開くまでは隠す
            }
        }

        // From に近いものから順番に出るように並べ替える
        pieces.Sort((a, b) => a.distance.CompareTo(b.distance));

        // 3. 帯
        if (ribbonMaterial != null) BuildRibbon(line);
    }

    // ---- 帯（道の画像を道の形に沿って貼る） ----
    void BuildRibbon(List<Vector3> line)
    {
        var cum = new List<float> { 0f };
        for (int i = 1; i < line.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(line[i - 1], line[i]));
        float total = cum[cum.Count - 1];

        float startD = startOffset;
        float endD = total - endOffset;
        if (endD <= startD) return;

        // 中心線を細かく区切る
        float step = Mathf.Max(0.01f, ribbonStep);
        for (float d = startD; ; d += step)
        {
            bool last = d >= endD;
            float dd = last ? endD : d;
            Sample(line, cum, dd, out Vector3 pos, out Vector3 dir);
            ribbonPoints.Add(pos);
            ribbonDirs.Add(dir);
            ribbonDist.Add(dd - startD);
            if (last) break;
        }

        var go = new GameObject("Ribbon");
        go.transform.SetParent(transform, false);
        ribbonFilter = go.AddComponent<MeshFilter>();
        ribbonRenderer = go.AddComponent<MeshRenderer>();
        ribbonRenderer.sharedMaterial = ribbonMaterial;
        ribbonRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        ribbonMesh = new Mesh { name = "RoadRibbon" };
        ribbonMesh.MarkDynamic();
        ribbonFilter.sharedMesh = ribbonMesh;

        SetRibbonLength(0f);   // 開くまでは見せない
    }

    // 画像1枚分の長さ（0 なら画像の縦横比から決める）
    float RibbonTileLength()
    {
        if (ribbonTileLength > 0f) return ribbonTileLength;
        Texture tex = ribbonMaterial != null ? ribbonMaterial.mainTexture : null;
        if (tex != null && tex.width > 0) return ribbonWidth * tex.height / tex.width;
        return ribbonWidth;
    }

    // 帯を From 側から length の長さまで作る（開くときに伸ばしていくのに使う）
    void SetRibbonLength(float length)
    {
        if (ribbonMesh == null) return;

        ribbonMesh.Clear();
        if (length <= 0f || ribbonPoints.Count < 2)
        {
            ribbonRenderer.enabled = false;
            return;
        }
        ribbonRenderer.enabled = true;

        var verts = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        float half = ribbonWidth * 0.5f;
        float tile = Mathf.Max(0.001f, RibbonTileLength());

        for (int i = 0; i < ribbonPoints.Count; i++)
        {
            float d = ribbonDist[i];
            Vector3 p = ribbonPoints[i];
            Vector3 dir = ribbonDirs[i];

            // 伸ばしている途中：最後の点は、ちょうど length の位置にする
            bool end = d >= length;
            if (end && i > 0)
            {
                float t = Mathf.InverseLerp(ribbonDist[i - 1], d, length);
                p = Vector3.Lerp(ribbonPoints[i - 1], p, t);
                d = length;
            }

            Vector3 right = Vector3.Cross(Vector3.up, dir).normalized * half;
            verts.Add(transform.InverseTransformPoint(p - right));   // 左
            verts.Add(transform.InverseTransformPoint(p + right));   // 右
            uvs.Add(new Vector2(0f, d / tile));
            uvs.Add(new Vector2(1f, d / tile));

            if (i > 0)
            {
                int a = verts.Count - 4;   // 前の左
                tris.Add(a); tris.Add(a + 2); tris.Add(a + 3);
                tris.Add(a); tris.Add(a + 3); tris.Add(a + 1);
            }
            if (end) break;
        }

        ribbonMesh.SetVertices(verts);
        ribbonMesh.SetUVs(0, uvs);
        ribbonMesh.SetTriangles(tris, 0);
        ribbonMesh.RecalculateNormals();
        ribbonMesh.RecalculateBounds();
    }

    float RibbonTotal => ribbonDist.Count > 0 ? ribbonDist[ribbonDist.Count - 1] : 0f;

    IEnumerator RevealRibbon()
    {
        float total = RibbonTotal;
        SetRibbonLength(0f);
        yield return null;   // 待ち時間のあとの最初のフレームで、一気に進まないようにする

        float t = 0f;
        while (t < 1f)
        {
            // 1フレームで進みすぎないように、経過時間に上限をつける
            float dt = Mathf.Min(Time.deltaTime, 1f / 30f);
            t += dt / Mathf.Max(0.01f, ribbonRevealDuration);

            float x = Mathf.Clamp01(t);
            float e = ribbonEaseInOut
                ? x * x * (3f - 2f * x)   // ゆっくり出始めて、ゆっくり止まる
                : x;                      // 一定の速さ
            SetRibbonLength(total * e);
            yield return null;
        }
        SetRibbonLength(total);
    }

    // 道の中心線上で、point に一番近い場所が From から何メートル進んだところか
    static float DistanceAlong(List<Vector3> line, Vector3 point)
    {
        point.y = line[0].y;
        float best = float.MaxValue, bestDist = 0f, walked = 0f;

        for (int i = 1; i < line.Count; i++)
        {
            Vector3 a = line[i - 1], b = line[i];
            Vector3 ab = b - a;
            float len = ab.magnitude;
            float t = len > 0.0001f ? Mathf.Clamp01(Vector3.Dot(point - a, ab) / (len * len)) : 0f;
            float d = (a + ab * t - point).sqrMagnitude;
            if (d < best)
            {
                best = d;
                bestDist = walked + len * t;
            }
            walked += len;
        }
        return bestDist;
    }

    // 1マスを作る
    // 入れ物（holder）の中にプレハブを入れ、入れ物を道の向きに伸ばす。
    // こうするとプレハブの向き（Quadを寝かせているなど）に関係なく、道の方向に伸ばせる
    GameObject CreateSegment(GameObject prefab, Vector3 pos, Quaternion rot, float step, string objName)
    {
        GameObject holder = new GameObject(objName);
        holder.transform.SetParent(transform, false);
        holder.transform.position = pos;
        holder.transform.rotation = Quaternion.identity;

        GameObject body = Instantiate(prefab, holder.transform);
        body.transform.localPosition = Vector3.zero;
        body.transform.localRotation = prefab.transform.rotation;

        if (connect && step > 0f)
        {
            // 道の向き（Z）の長さを測って、マスの間隔ぴったりに伸ばす
            float length = MeasureLengthZ(holder);
            if (length > 0.0001f)
            {
                Vector3 s = holder.transform.localScale;
                s.z = step * (1f + overlap) / length;
                holder.transform.localScale = s;
            }
        }

        holder.transform.rotation = rot;
        return holder;
    }

    // 回転させる前の状態で、Z方向の長さを測る
    static float MeasureLengthZ(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return 0f;

        Bounds b = renderers[0].bounds;
        for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
        return b.size.z;
    }

    // ---- 表示 ----
    void ShowOpenedImmediately()
    {
        opened = true;
        foreach (var p in pieces)
        {
            if (p.locked != null) p.locked.SetActive(false);
            p.open.SetActive(true);
        }
        SetRibbonLength(RibbonTotal);
    }

    IEnumerator OpenAnimation()
    {
        opened = true;
        animating = true;
        OpeningCount++;

        // カメラ演出が終わるのを待ってから始める
        CameraIntro cam = FindFirstObjectByType<CameraIntro>();
        while (cam != null && cam.IsPlaying) yield return null;
        yield return new WaitForSeconds(openDelay);

        // 帯は From 側から伸びていく
        Coroutine ribbon = ribbonMesh != null ? StartCoroutine(RevealRibbon()) : null;

        // From 側から1つずつ出す（自動のマスも、手で並べた部品も、道に沿った順番で）
        foreach (var p in pieces)
        {
            if (p.locked != null) p.locked.SetActive(false);
            StartCoroutine(Pop(p.open, p.baseScale));
            yield return new WaitForSeconds(appearInterval);
        }
        yield return new WaitForSeconds(popDuration);
        if (ribbon != null) yield return ribbon;

        StageProgress.SetRoadShown(RoadKey);
        animating = false;
        OpeningCount--;
    }

    IEnumerator Pop(GameObject seg, Vector3 baseScale)
    {
        seg.SetActive(true);
        float t = 0f;
        while (t < 1f)
        {
            t += Time.deltaTime / popDuration;
            float x = Mathf.Clamp01(t);
            // 少し大きくなってから戻る（ポンっと出る）
            float e = 1f + 2.7f * Mathf.Pow(x - 1f, 3f) + 1.7f * Mathf.Pow(x - 1f, 2f);
            seg.transform.localScale = baseScale * e;
            yield return null;
        }
        seg.transform.localScale = baseScale;
    }

    void OnDestroy()
    {
        // 演出途中でシーンを抜けたときにカウントが残らないようにする
        if (animating) OpeningCount--;
        if (ribbonMesh != null) Destroy(ribbonMesh);
    }

#if UNITY_EDITOR
    // 道の設定と、行き先のステージの Required Stage が食い違っていないか確認する
    // （道は開いたのにステージが開放されない、というずれを防ぐ）
    void OnValidate()
    {
        if (from == null || to == null) return;

        if (from == to)
            Debug.LogWarning($"[StageRoad] {name}: From と To が同じステージになっています", this);
        else if (to.requiredStage != from)
            Debug.LogWarning($"[StageRoad] {name}: 道は {from.name} → {to.name} ですが、{to.name} の Required Stage が " +
                             $"{(to.requiredStage != null ? to.requiredStage.name : "空")} になっています。{from.name} にしてください", to);
    }

    // Inspector の「︙」から実行：曲がり角を1つ追加する（To の手前、最後の区間の真ん中に作る）
    [ContextMenu("曲がり角を追加")]
    void AddBendPoint()
    {
        if (from == null || to == null)
        {
            Debug.LogWarning("[StageRoad] 先に From と To を設定してください", this);
            return;
        }

        bendPoints.RemoveAll(b => b == null);
        Vector3 prev = bendPoints.Count > 0 ? bendPoints[bendPoints.Count - 1].position : from.transform.position;
        Vector3 mid = (prev + to.transform.position) * 0.5f;

        var go = new GameObject($"Bend_{bendPoints.Count + 1}");
        UnityEditor.Undo.RegisterCreatedObjectUndo(go, "曲がり角を追加");
        UnityEditor.Undo.RecordObject(this, "曲がり角を追加");
        go.transform.SetParent(transform, true);
        go.transform.position = mid;
        bendPoints.Add(go.transform);
        UnityEditor.Selection.activeGameObject = go; // すぐ動かせるように選択する
    }
#endif

    // ---- Sceneビューで道の形とマスの位置を確認できるようにする ----
    void OnDrawGizmos()
    {
        if (from == null || to == null || Application.isPlaying) return;

        // 中心線
        List<Vector3> line = GetPathLine();
        Gizmos.color = Color.cyan;
        for (int i = 1; i < line.Count; i++) Gizmos.DrawLine(line[i - 1], line[i]);

        // 帯の幅（Ribbon Material を使うとき）
        if (ribbonMaterial != null)
        {
            var cum = new List<float> { 0f };
            for (int i = 1; i < line.Count; i++) cum.Add(cum[i - 1] + Vector3.Distance(line[i - 1], line[i]));
            float total = cum[cum.Count - 1];
            Gizmos.color = new Color(1f, 0.6f, 0.2f);
            Vector3 prevL = Vector3.zero, prevR = Vector3.zero;
            bool first = true;
            for (float d = startOffset; d <= total - endOffset + 0.0001f; d += Mathf.Max(0.05f, ribbonStep * 2f))
            {
                Sample(line, cum, d, out Vector3 p, out Vector3 dir);
                Vector3 r = Vector3.Cross(Vector3.up, dir).normalized * ribbonWidth * 0.5f;
                if (!first) { Gizmos.DrawLine(prevL, p - r); Gizmos.DrawLine(prevR, p + r); }
                prevL = p - r; prevR = p + r; first = false;
            }
        }

        // 曲がり角
        Gizmos.color = Color.magenta;
        foreach (var b in bendPoints) if (b != null) Gizmos.DrawWireSphere(Flat(b.position), 0.15f);

        // マス（Segment Prefab を使うときだけ）
        if (segmentPrefab == null) return;
        var positions = new List<Vector3>();
        var rotations = new List<Quaternion>();
        GetSegments(positions, rotations, out float step);
        float len = connect ? step : 0.4f;

        Gizmos.color = Color.yellow;
        for (int i = 0; i < positions.Count; i++)
        {
            Gizmos.matrix = Matrix4x4.TRS(positions[i], rotations[i], Vector3.one);
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(0.4f, 0.05f, len));
        }
        Gizmos.matrix = Matrix4x4.identity;
    }
}