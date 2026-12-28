using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 平原・森・市街地のステージ用: カメラが盤面の外に出たとき、カメラと盤面の間にある木を半透明にして、
/// プレイヤー・エネミーが見えるようにする(城ステージの壁と同じ考え方)。
/// Field Stage Generator が平原・森のステージのいちばん上に付ける(手で付けてもよい)。
///
/// ・調べる物: 「対象のグループ」(初期値 Trees)の中の木と、盤面の中のマップチップ(TileChips)の木。
/// ・盤面の上に並べた見張り点と、ユニット(タグで探す)に向かってカメラから線を引き、
///   その線をさえぎる木を1本まるごと半透明にする。当たり判定は使わない(見た目の大きさで調べる)。
/// ・さえぎらなくなったら少し待ってから元に戻す(ちらつき防止)。
/// ・木のシェーダーが透明にできない物(シェーダーグラフなど)は、見た目を写した URP Lit を作って透かす。
/// </summary>
[DisallowMultipleComponent]
public sealed class StageOccluderFader : MonoBehaviour
{
    [Header("盤面(このオブジェクトの中の座標。X,Z)")]
    [SerializeField] private Vector2 boardMin = Vector2.zero;
    [SerializeField] private Vector2 boardMax = new Vector2(20f, 30f);

    public enum Mode { カメラが外に出たときだけ, さえぎる木を常に, さえぎる物とカメラの近くの物 }
    [Header("いつ透かすか")]
    [Tooltip("カメラが外に出たときだけ: カメラが盤面の外(その辺の外側)に出たら、その側でカメラより盤面寄りにある木を透かす。\nさえぎる木を常に: カメラの位置に関係なく、盤面やユニットを隠している木を透かす")]
    [SerializeField] private Mode mode = Mode.カメラが外に出たときだけ;
    [Tooltip("盤面の外に出たとみなす距離(m)。この分だけ外に出たら透かし始める")]
    [SerializeField] private float outsideMargin = 0.5f;
    [Tooltip("カメラが外に出たとき透かす辺(西・東・奥・手前)。手前はふだんカメラがいる側なので初期値はオフ")]
    [SerializeField] private bool fadeWest = true;
    [SerializeField] private bool fadeEast = true;
    [SerializeField] private bool fadeNorth = true;
    [SerializeField] private bool fadeSouth = false;
    [Tooltip("外に出たとき、その側の木のうち、カメラと盤面の間にない木(カメラより遠い木)は透かさない")]
    [SerializeField] private bool onlyBetween = true;

    [Header("対象")]
    [Tooltip("透かす物が入っている子オブジェクトの名前(この中の1つ1つを木1本として扱う)")]
    [SerializeField] private List<string> targetGroups = new List<string> { "Trees" };
    [Tooltip("このグループの物は、ユニット(味方・敵)を隠しているときだけ透かす(カメラの近く・盤面の見張り点では透かさない)。市街地の街灯など")]
    [SerializeField] private List<string> unitOnlyGroups = new List<string>();
    [Tooltip("盤面の中のマップチップ(TileChips)の木も透かす")]
    [SerializeField] private bool includeTileChips = false;
    [Tooltip("マップチップはこの高さ(m)以上の物だけ対象にする(0 = すべて)。城の柱だけ透かしたいときは 1.5 など")]
    [SerializeField, Min(0f)] private float tileChipMinHeight = 0f;

    [Header("透かし方")]
    [SerializeField, Range(0f, 1f)] private float fadeAlpha = 0.3f;
    [Tooltip("オン: 半透明ではなく完全に消す(城の柱など)")]
    [SerializeField] private bool hideCompletely = false;
    [Tooltip("調べる間隔(秒)")]
    [SerializeField, Min(0.02f)] private float interval = 0.1f;
    [Tooltip("さえぎらなくなってから元に戻すまでの時間(秒)")]
    [SerializeField, Min(0f)] private float holdTime = 0.4f;

    [Header("見張り点")]
    [Tooltip("盤面の上に並べる見張り点の数(1辺あたり)")]
    [SerializeField, Range(0, 12)] private int grid = 5;
    [Tooltip("見張り点の高さ(m)。ユニットの胸くらい")]
    [SerializeField] private float targetHeight = 0.8f;
    [Tooltip("ユニットを見つけるタグ(登録されていないタグは無視)")]
    [SerializeField] private List<string> unitTags = new List<string> { "Player", "Enemy" };
    [Tooltip("戦闘のユニット(UnitView)を探して見張り点にする(タグが付いていなくても見つかる)")]
    [SerializeField] private bool watchUnits = false;
    [Tooltip("ほかに見えていてほしい物(手で追加)")]
    [SerializeField] private List<Transform> extraTargets = new List<Transform>();

    [Header("カメラの近く(モード: さえぎる物とカメラの近くの物)")]
    [Tooltip("カメラが見ている先(画面の真ん中の地面)も見張り点にする")]
    [SerializeField] private bool watchLookPoint = true;
    [Tooltip("カメラからこの距離(m)より近い物は透かす(屋根がカメラの目の前に来たとき用)")]
    [SerializeField, Min(0f)] private float nearDistance = 7f;

    private sealed class Item
    {
        public Transform root;
        public Renderer[] renderers;
        public Material[][] original;
        public bool faded;
        public float until;
        public Vector3 local; // このオブジェクトの中での木の位置(見た目の中心)
        public bool unitOnly; // ユニットを隠しているときだけ透かす
    }

    private readonly List<Item> items = new List<Item>();
    private readonly List<Vector3> targets = new List<Vector3>();
    private readonly List<Vector3> unitTargets = new List<Vector3>();
    private readonly Dictionary<Material, Material> fadedCache = new Dictionary<Material, Material>();
    private float nextCheck, nextCollect;
    private Camera cam;
    private UnitView[] unitCache = new UnitView[0];

    public void SetMode(Mode m) => mode = m;

    /// <summary>
    /// 城の柱用: カメラからユニットへの視線をさえぎる柱を、まるごと消す(盤面の見張り点は使わない)。
    /// StageWallFader が開始時に自動で付ける。
    /// </summary>
    public void SetupForPillars(Vector2 min, Vector2 max, bool hide, params string[] groups)
    {
        Configure(min, max, groups);
        mode = Mode.さえぎる物とカメラの近くの物;
        grid = 0;
        watchUnits = true;
        watchLookPoint = true;      // 画面の真ん中(カーソルのあたり)を隠す柱も
        nearDistance = 3f;          // カメラの目の前の柱も
        hideCompletely = hide;
        includeTileChips = true;    // マップチップで置いた柱(Chip_○_○_3 など)も対象
        tileChipMinHeight = 1.5f;   // 床・樽・木箱などの低い物は対象外
        targetHeight = 1f;
        if (isActiveAndEnabled) Collect();
    }

    public void Configure(Vector2 min, Vector2 max)
    {
        boardMin = min;
        boardMax = max;
    }

    /// <summary>透かす物のグループ(子オブジェクトの名前)も決める。市街地なら Houses など。</summary>
    public void Configure(Vector2 min, Vector2 max, params string[] groups)
    {
        Configure(min, max);
        targetGroups = new List<string>(groups);
    }

    private void Start() => Collect();

    // 木を集める(マップチップは後から出てくるので、ときどき集め直す)
    private void Collect()
    {
        // 今透けている物は元に戻してから
        foreach (Item it in items) SetFaded(it, false);
        items.Clear();
        var groups = new List<Transform>();
        foreach (string n in targetGroups)
            if (!string.IsNullOrEmpty(n)) FindAll(transform, n, groups);
        int namedCount = groups.Count;
        var unitOnlyRoots = new HashSet<Transform>();
        foreach (string n in unitOnlyGroups)
            if (!string.IsNullOrEmpty(n))
            {
                var tmp = new List<Transform>();
                FindAll(transform, n, tmp);
                foreach (Transform t in tmp) { unitOnlyRoots.Add(t); if (!groups.Contains(t)) groups.Insert(0, t); }
            }
        namedCount = groups.Count;
        if (includeTileChips) FindPrefix(transform, "TileChips", groups); // 焼き込み(TileChips_Baked_…)も含む
        for (int gi = 0; gi < groups.Count; gi++)
            foreach (Transform child in groups[gi])
            {
                Renderer[] rs = child.GetComponentsInChildren<Renderer>(true);
                var list = new List<Renderer>();
                foreach (Renderer r in rs)
                    if (!(r is ParticleSystemRenderer) && !(r is LineRenderer) && !(r is TrailRenderer)) list.Add(r);
                if (list.Count == 0) continue;
                Bounds bb = list[0].bounds;
                foreach (Renderer r in list) bb.Encapsulate(r.bounds);
                if (gi >= namedCount && bb.size.y < tileChipMinHeight) continue; // 低いマップチップは対象外
                var it = new Item { root = child, renderers = list.ToArray(), local = transform.InverseTransformPoint(bb.center), unitOnly = unitOnlyRoots.Contains(groups[gi]) };
                it.original = new Material[it.renderers.Length][];
                for (int i = 0; i < it.renderers.Length; i++) it.original[i] = it.renderers[i].sharedMaterials;
                items.Add(it);
            }
        unitCache = watchUnits || unitOnlyGroups.Count > 0 ? FindObjectsByType<UnitView>(FindObjectsSortMode.None) : new UnitView[0];
        nextCollect = Time.unscaledTime + 3f;
    }

    private static void FindPrefix(Transform t, string prefix, List<Transform> result)
    {
        foreach (Transform c in t)
        {
            if (c.name.StartsWith(prefix, System.StringComparison.Ordinal)) result.Add(c);
            else FindPrefix(c, prefix, result);
        }
    }

    public void SetIncludeTileChips(bool on) => includeTileChips = on;
    public void SetUnitOnlyGroups(params string[] groups) => unitOnlyGroups = new List<string>(groups);
    public void SetTargetGroups(params string[] groups) => targetGroups = new List<string>(groups);

    private static void FindAll(Transform t, string name, List<Transform> result)
    {
        foreach (Transform c in t)
        {
            if (c.name == name) result.Add(c);
            else FindAll(c, name, result);
        }
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + interval;
        if (Time.unscaledTime >= nextCollect) Collect();

        if (cam == null) cam = Camera.main;
        Camera use = SpectatorCamera.ActiveCamera != null ? SpectatorCamera.ActiveCamera : cam;
        if (use == null) return;

        if (mode == Mode.カメラが外に出たときだけ)
        {
            UpdateOutside(use);
            return;
        }

        // 見張り点: 盤面の上 + ユニット
        targets.Clear();
        int g = Mathf.Max(0, grid);
        for (int ix = 0; ix < g; ix++)
            for (int iz = 0; iz < g; iz++)
            {
                float tx = g == 1 ? 0.5f : ix / (float)(g - 1), tz = g == 1 ? 0.5f : iz / (float)(g - 1);
                float x = Mathf.Lerp(boardMin.x + 0.5f, boardMax.x - 0.5f, tx);
                float z = Mathf.Lerp(boardMin.y + 0.5f, boardMax.y - 0.5f, tz);
                targets.Add(transform.TransformPoint(new Vector3(x, targetHeight, z)));
            }
        foreach (string tag in unitTags)
        {
            if (string.IsNullOrEmpty(tag)) continue;
            GameObject[] found;
            try { found = GameObject.FindGameObjectsWithTag(tag); }
            catch (UnityException) { continue; } // タグが登録されていない
            foreach (GameObject u in found) targets.Add(u.transform.position + Vector3.up * targetHeight);
        }
        foreach (Transform t in extraTargets) if (t != null) targets.Add(t.position + Vector3.up * targetHeight);
        unitTargets.Clear();
        foreach (UnitView u in unitCache)
            if (u != null && u.isActiveAndEnabled) unitTargets.Add(u.transform.position + Vector3.up * targetHeight);
        if (watchUnits) targets.AddRange(unitTargets);

        Vector3 eye = use.transform.position;
        bool nearMode = mode == Mode.さえぎる物とカメラの近くの物;
        if (nearMode && watchLookPoint)
        {
            // 画面の真ん中から地面(盤面の高さ)に下ろした点
            Plane ground = new Plane(transform.up, transform.position);
            Ray center = new Ray(eye, use.transform.forward);
            if (ground.Raycast(center, out float enter)) targets.Add(center.GetPoint(enter) + Vector3.up * targetHeight);
        }
        float near2 = nearMode ? nearDistance * nearDistance : -1f;

        float now = Time.unscaledTime;
        foreach (Item it in items)
        {
            if (it.root == null || !it.root.gameObject.activeInHierarchy) continue;
            bool hit = false;
            List<Vector3> look = it.unitOnly ? unitTargets : targets;
            if (near2 > 0f && !it.unitOnly)
                foreach (Renderer r in it.renderers)
                    if (r != null && r.enabled && r.bounds.SqrDistance(eye) < near2) { hit = true; break; }
            if (!hit)
            foreach (Vector3 target in look)
            {
                Vector3 d = target - eye;
                float dist = d.magnitude;
                if (dist < 0.1f) continue;
                Ray ray = new Ray(eye, d / dist);
                foreach (Renderer r in it.renderers)
                {
                    if (r == null || !r.enabled) continue;
                    Bounds b = r.bounds;
                    if (b.Contains(target)) continue;                 // 見張り点を包む物(ユニットのすぐそば)は対象外
                    if (b.IntersectRay(ray, out float h) && h < dist - 0.4f) { hit = true; break; }
                }
                if (hit) break;
            }
            if (hit) it.until = now + holdTime;
            bool want = hit || now < it.until;
            if (want != it.faded) SetFaded(it, want);
        }
    }

    // カメラが盤面のどの辺の外にいるかを見て、その側でカメラと盤面の間にある木を透かす
    private void UpdateOutside(Camera use)
    {
        Vector3 c = transform.InverseTransformPoint(use.transform.position);
        bool outW = fadeWest && c.x < boardMin.x - outsideMargin;
        bool outE = fadeEast && c.x > boardMax.x + outsideMargin;
        bool outN = fadeNorth && c.z > boardMax.y + outsideMargin;
        bool outS = fadeSouth && c.z < boardMin.y - outsideMargin;
        float now = Time.unscaledTime;
        foreach (Item it in items)
        {
            if (it.root == null) continue;
            Vector3 p = it.local;
            bool want =
                (outW && p.x < boardMin.x && (!onlyBetween || p.x > c.x - 1f)) ||
                (outE && p.x > boardMax.x && (!onlyBetween || p.x < c.x + 1f)) ||
                (outN && p.z > boardMax.y && (!onlyBetween || p.z < c.z + 1f)) ||
                (outS && p.z < boardMin.y && (!onlyBetween || p.z > c.z - 1f));
            if (want) it.until = now + holdTime;
            bool on = want || now < it.until;
            if (on != it.faded) SetFaded(it, on);
        }
    }

    private void SetFaded(Item it, bool on)
    {
        it.faded = on;
        for (int i = 0; i < it.renderers.Length; i++)
        {
            Renderer r = it.renderers[i];
            if (r == null) continue;
            if (hideCompletely) { r.forceRenderingOff = on; continue; }   // 完全に消す(マテリアルはそのまま)
            if (!on) { r.sharedMaterials = it.original[i]; continue; }
            Material[] src = it.original[i];
            var mats = new Material[src.Length];
            for (int k = 0; k < src.Length; k++) mats[k] = src[k] != null ? Faded(src[k]) : null;
            r.sharedMaterials = mats;
        }
    }

    private void OnDisable()
    {
        foreach (Item it in items) if (it.faded) SetFaded(it, false);
    }

    private void OnDestroy()
    {
        foreach (Material m in fadedCache.Values) if (m != null) Destroy(m);
        fadedCache.Clear();
    }

    // ------------------------------------------------------------ 半透明のマテリアル

    private Material Faded(Material src)
    {
        if (fadedCache.TryGetValue(src, out Material m)) return m;
        m = CanBeTransparent(src) ? new Material(src) : ToUrpLit(src);
        m.name = src.name + "_Faded";
        // URP Lit を「透明(アルファ)」にする
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        foreach (string p in new[] { "_BaseColor", "_Color" })
            if (m.HasProperty(p))
            {
                Color c = m.GetColor(p);
                c.a = fadeAlpha;
                m.SetColor(p, c);
            }
        fadedCache[src] = m;
        return m;
    }

    private static bool CanBeTransparent(Material src)
    {
        string n = src.shader != null ? src.shader.name : "";
        return n == "Universal Render Pipeline/Lit" || n == "Universal Render Pipeline/Simple Lit"
            || n == "Universal Render Pipeline/Unlit" || n == "Universal Render Pipeline/Complex Lit"
            || n == "Universal Render Pipeline/Baked Lit";
    }

    // シェーダーグラフ(Ultimate Nature の葉など)は透明にできないので、見た目を写した URP Lit を作る。
    // 葉の画像の抜き(アルファ)はそのまま効くので、葉の形は残る。
    private static Material ToUrpLit(Material src)
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) return new Material(src);
        var m = new Material(lit);
        Texture Tex(params string[] names)
        {
            foreach (string n in names)
                if (src.HasProperty(n) && src.GetTexture(n) != null) return src.GetTexture(n);
            return null;
        }
        Texture baseTex = Tex("_BaseMap", "_MainTex", "_BaseColorMap", "_Albedo", "_AlbedoMap", "_Color_Texture", "_Texture", "_Leaves", "_LeafTexture");
        if (baseTex == null)
            foreach (string n in src.GetTexturePropertyNames())
            {
                Texture t = src.GetTexture(n);
                string l = n.ToLower();
                if (t != null && !l.Contains("normal") && !l.Contains("bump") && !l.Contains("mask") && !l.Contains("noise"))
                { baseTex = t; break; }
            }
        if (baseTex != null) { m.SetTexture("_BaseMap", baseTex); m.SetTexture("_MainTex", baseTex); }
        Texture normal = Tex("_BumpMap", "_NormalMap", "_Normal", "_Normal_Texture");
        if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
        Color c = Color.white;
        foreach (string p in new[] { "_BaseColor", "_Color", "_Tint", "_ColorTint", "_Top_Color", "_Leaves_Color" })
            if (src.HasProperty(p)) { c = src.GetColor(p); break; }
        c.a = 1f;
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.1f);
        m.SetFloat("_Cull", 0f); // 葉は両面
        return m;
    }
}
