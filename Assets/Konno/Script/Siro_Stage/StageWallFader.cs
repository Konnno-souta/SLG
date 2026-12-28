using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// カメラが部屋(城の広間)の壁より外側に出たとき、その辺の壁と壁際の飾りを半透明にする。
/// 部屋の内側から見ているときは普通の壁のまま。外から見たときだけ透けて、ユニットの位置が分かる。
/// Castle Stage Generator がステージのルートに自動で付ける(部屋の範囲も自動で設定)。
///
/// 仕組み: 開始時に、指定した子(Walls など)の Renderer を、位置から「左・右・奥・手前」のどの辺の物かに分ける。
/// 毎フレーム、カメラが部屋のどの辺より外にいるかを調べ、その辺の Renderer だけ半透明のマテリアルに差し替える。
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
[DisallowMultipleComponent]
public sealed class StageWallFader : MonoBehaviour
{
    [Header("部屋の範囲(このオブジェクトのローカル座標・XZ)")]
    [SerializeField] private Vector2 roomMin;
    [SerializeField] private Vector2 roomMax;

    [Header("透かす辺(壁がある辺だけオンにする)")]
    [SerializeField] private bool fadeWest = true;
    [SerializeField] private bool fadeEast = true;
    [SerializeField] private bool fadeNorth = true;
    [SerializeField] private bool fadeSouth = false;

    [Tooltip("部屋の縁からこの距離(m)内側までにある物も「壁際の飾り」として一緒に透かす")]
    [SerializeField, Min(0f)] private float insideBand = 1.2f;

    [Tooltip("カメラが壁の線からこの距離(m)以上外に出たら透かす")]
    [SerializeField, Min(0f)] private float outsideMargin = 0.3f;

    [Header("透かし方")]
    [SerializeField, Range(0f, 1f)] private float fadeAlpha = 0.2f;
    [Tooltip("オン: 半透明ではなく完全に消す")]
    [SerializeField] private bool hideCompletely = true;

    [Header("柱")]
    [Tooltip("カメラからユニットが柱に隠れたら、その柱を消す(開始時に StageOccluderFader を自動で付ける)")]
    [SerializeField] private bool hidePillarsBlockingUnits = true;
    [Tooltip("柱が入っている子オブジェクトの名前")]
    [SerializeField] private string pillarGroup = "Pillars";
    [Tooltip("オン: 柱を完全に消す / オフ: 半透明にする")]
    [SerializeField] private bool pillarHideCompletely = false;

    [Header("対象にする子オブジェクトの名前")]
    [SerializeField] private List<string> targetChildren = new List<string> { "Walls", "InteriorDecor", "Props", "Outer", "Pillars", "Furniture" };

    private const int West = 0, East = 1, North = 2, South = 3;
    private readonly List<Renderer>[] sides = { new List<Renderer>(), new List<Renderer>(), new List<Renderer>(), new List<Renderer>() };
    private readonly Dictionary<Renderer, Material[]> originals = new Dictionary<Renderer, Material[]>();
    private readonly Dictionary<Material, Material> fadedCache = new Dictionary<Material, Material>();
    private readonly bool[] faded = new bool[4];
    private Camera cam;

    /// <summary>生成ツールから設定する。</summary>
    public void Configure(Vector2 min, Vector2 max, float band, bool west, bool east, bool north, bool south)
    {
        roomMin = min;
        roomMax = max;
        insideBand = band;
        fadeWest = west;
        fadeEast = east;
        fadeNorth = north;
        fadeSouth = south;
    }

    private void Start()
    {
        Classify();
        // 柱は「Pillars」の中(部屋の角)と、マップチップで置いた柱(TileChips の中)の両方にある
        if (hidePillarsBlockingUnits && GetComponent<StageOccluderFader>() == null)
            gameObject.AddComponent<StageOccluderFader>().SetupForPillars(roomMin, roomMax, pillarHideCompletely, pillarGroup);
    }

    // 対象の Renderer を、位置から左右奥手前に分ける(部屋の内側の物は対象外)
    private void Classify()
    {
        foreach (List<Renderer> l in sides) l.Clear();
        foreach (string childName in targetChildren)
        {
            Transform child = transform.Find(childName);
            if (child == null) continue;
            foreach (Renderer r in child.GetComponentsInChildren<Renderer>(true))
            {
                if (r is ParticleSystemRenderer) continue; // 炎などのパーティクルはそのまま
                Vector3 c = transform.InverseTransformPoint(r.bounds.center);
                bool w = c.x < roomMin.x + insideBand;
                bool e = c.x > roomMax.x - insideBand;
                bool s = c.z < roomMin.y + insideBand;
                bool n = c.z > roomMax.y - insideBand;
                if (w) sides[West].Add(r);
                if (e) sides[East].Add(r);
                if (n) sides[North].Add(r);
                if (s) sides[South].Add(r);
            }
        }
    }

    private void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        // スペクターモード中は、そのカメラの位置で判定する
        Camera use = SpectatorCamera.ActiveCamera != null ? SpectatorCamera.ActiveCamera : cam;
        if (use == null) return;

        Vector3 p = transform.InverseTransformPoint(use.transform.position);
        bool[] want =
        {
            fadeWest && p.x < roomMin.x - outsideMargin,
            fadeEast && p.x > roomMax.x + outsideMargin,
            fadeNorth && p.z > roomMax.y + outsideMargin,
            fadeSouth && p.z < roomMin.y - outsideMargin,
        };

        bool changed = false;
        for (int i = 0; i < 4; i++)
            if (want[i] != faded[i]) { faded[i] = want[i]; changed = true; }
        if (changed) Apply();
    }

    // 透かす辺の Renderer だけ半透明にし、ほかは元に戻す(角の物は、どちらかの辺が透けていれば透ける)
    private void Apply()
    {
        var shouldFade = new HashSet<Renderer>();
        for (int i = 0; i < 4; i++)
            if (faded[i]) foreach (Renderer r in sides[i]) if (r != null) shouldFade.Add(r);

        // 元に戻す
        var restore = new List<Renderer>();
        foreach (var kv in originals)
            if (!shouldFade.Contains(kv.Key)) restore.Add(kv.Key);
        foreach (Renderer r in restore)
        {
            if (r != null)
            {
                r.sharedMaterials = originals[r];
                r.enabled = true;
            }
            originals.Remove(r);
        }

        // 透かす
        foreach (Renderer r in shouldFade)
        {
            if (originals.ContainsKey(r)) continue;
            originals[r] = r.sharedMaterials;
            if (hideCompletely)
            {
                r.enabled = false;
                continue;
            }
            Material[] mats = r.sharedMaterials;
            for (int k = 0; k < mats.Length; k++)
                if (mats[k] != null) mats[k] = Faded(mats[k]);
            r.sharedMaterials = mats;
        }
    }

    // 元のマテリアルを半透明にした複製(マテリアルごとに1つだけ作って使い回す)
    private Material Faded(Material src)
    {
        if (fadedCache.TryGetValue(src, out Material m)) return m;
        m = CanBeTransparent(src) ? new Material(src) : ToUrpLit(src);
        m.name = src.name + "_Faded";
        if (m.HasProperty("_Surface"))
        {
            // URP Lit / Unlit を「透明・アルファブレンド」にする
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            if (m.HasProperty("_SrcBlendAlpha")) m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            if (m.HasProperty("_DstBlendAlpha")) m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.DisableKeyword("_ALPHATEST_ON");
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetShaderPassEnabled("ShadowCaster", false);
        }
        m.renderQueue = (int)RenderQueue.Transparent;
        foreach (string prop in new[] { "_BaseColor", "_Color" })
        {
            if (!m.HasProperty(prop)) continue;
            Color c = m.GetColor(prop);
            c.a = fadeAlpha;
            m.SetColor(prop, c);
        }
        fadedCache[src] = m;
        return m;
    }

    // URP 標準のシェーダーなら、そのまま「透明」に切り替えられる
    private static bool CanBeTransparent(Material src)
    {
        string n = src.shader != null ? src.shader.name : "";
        return n == "Universal Render Pipeline/Lit" || n == "Universal Render Pipeline/Simple Lit"
            || n == "Universal Render Pipeline/Unlit" || n == "Universal Render Pipeline/Complex Lit"
            || n == "Universal Render Pipeline/Baked Lit";
    }

    // シェーダーグラフ(ダンジョンの柱など)は透明に切り替えられないので、
    // 見た目(色の画像・法線・色)を写した URP Lit のマテリアルを作って、それを透かす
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
        Texture baseTex = Tex("_BaseMap", "_MainTex", "_Color_Texture", "_BaseColorMap", "_Albedo", "_AlbedoMap");
        if (baseTex == null)
        {
            // 名前が分からないときは、最初に見つかった画像を色の画像として使う
            foreach (string n in src.GetTexturePropertyNames())
            {
                Texture t = src.GetTexture(n);
                if (t != null && !n.ToLower().Contains("normal") && !n.ToLower().Contains("bump")) { baseTex = t; break; }
            }
        }
        if (baseTex != null)
        {
            m.SetTexture("_BaseMap", baseTex);
            m.SetTexture("_MainTex", baseTex);
        }
        Texture normal = Tex("_BumpMap", "_Normal_Texture", "_NormalMap", "_Normal");
        if (normal != null)
        {
            m.SetTexture("_BumpMap", normal);
            m.EnableKeyword("_NORMALMAP");
        }
        Color c = Color.white;
        if (src.HasProperty("_BaseColor")) c = src.GetColor("_BaseColor");
        else if (src.HasProperty("_Color")) c = src.GetColor("_Color");
        m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.2f);
        return m;
    }

    private void OnDisable()
    {
        // 透かしを解除しておく
        for (int i = 0; i < 4; i++) faded[i] = false;
        Apply();
    }

    private void OnDestroy()
    {
        foreach (Material m in fadedCache.Values)
            if (m != null) Destroy(m);
        fadedCache.Clear();
    }

    private void OnDrawGizmosSelected()
    {
        // 部屋の範囲を表示
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.6f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Vector3 c = new Vector3((roomMin.x + roomMax.x) * 0.5f, 0.05f, (roomMin.y + roomMax.y) * 0.5f);
        Gizmos.DrawWireCube(c, new Vector3(roomMax.x - roomMin.x, 0.1f, roomMax.y - roomMin.y));
    }
}
