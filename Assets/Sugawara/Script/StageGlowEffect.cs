using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// ステージのマスに光のエフェクトを付ける（StagePoint と同じオブジェクトに付ける）
//
// ・後光　　：マスの周りにふんわり光り、ゆっくり脈打つ
// ・光の柱　：未クリアのステージだけ、上にいくほど薄れる淡い光の柱が立つ
// ・光の粒　：未クリアのステージだけ、小さな光の粒がきらめきながら、らせんを描いて舞いのぼる
//
// 光はすべて「加算」で描くので、重なるほど明るく輝く（灰色に濁らない）
// 光の画像やマテリアルを用意しなくても動く（スクリプトの中で作る）
// 進行状況が変わったら（クリアしたら）自動で切り替わる
[RequireComponent(typeof(StagePoint))]
public class StageGlowEffect : MonoBehaviour
{
    [Header("後光")]
    [Tooltip("どの状態のときに後光を出すか")]
    [SerializeField] bool glowWhenLocked = false;
    [SerializeField] bool glowWhenOpen = true;
    [SerializeField] bool glowWhenCleared = true;
    [Tooltip("後光の大きさ（ワールドの大きさ）")]
    [SerializeField] float glowSize = 1.4f;
    [SerializeField] Color glowColor = new Color(1f, 0.95f, 0.8f, 0.55f);
    [Tooltip("脈打つ速さ（1秒あたりの回数）")]
    [SerializeField] float pulseSpeed = 0.6f;
    [Tooltip("脈打つときの大きさの変化（0.1 = ±10%）")]
    [SerializeField, Range(0f, 0.5f)] float pulseScale = 0.08f;
    [Tooltip("脈打つときの濃さの変化")]
    [SerializeField, Range(0f, 1f)] float pulseAlpha = 0.4f;
    [Tooltip("マスからの高さ")]
    [SerializeField] float glowHeight = 0.01f;

    [Header("光の柱（未クリアのときだけ）")]
    [SerializeField] bool useBeam = true;
    [SerializeField] Color beamColor = new Color(0.85f, 0.95f, 1f, 0.45f);
    [Tooltip("柱の太さ")]
    [SerializeField] float beamWidth = 0.7f;
    [Tooltip("柱の高さ")]
    [SerializeField] float beamHeight = 2.2f;
    [Tooltip("明滅の速さ")]
    [SerializeField] float beamFlickerSpeed = 0.9f;
    [Tooltip("明滅の強さ")]
    [SerializeField, Range(0f, 1f)] float beamFlicker = 0.35f;

    [Header("光の粒（未クリアのときだけ）")]
    [SerializeField] bool useMotes = true;
    [Tooltip("粒の色（この2色の間でランダム）")]
    [SerializeField] Color moteColorA = new Color(1f, 0.92f, 0.6f, 1f);   // 淡い金色
    [SerializeField] Color moteColorB = new Color(0.7f, 0.9f, 1f, 1f);    // 淡い水色
    [Tooltip("1秒あたりに出す粒の数")]
    [SerializeField] float moteRate = 10f;
    [Tooltip("粒が出る範囲の半径")]
    [SerializeField] float moteRadius = 0.35f;
    [Tooltip("のぼる速さ")]
    [SerializeField] float moteRiseSpeed = 0.35f;
    [Tooltip("粒が消えるまでの秒数（長いほど高くまでのぼる）")]
    [SerializeField] float moteLifetime = 3f;
    [Tooltip("粒の大きさ（最小〜最大）")]
    [SerializeField] Vector2 moteSize = new Vector2(0.05f, 0.12f);
    [Tooltip("らせんを描く強さ（0 でまっすぐのぼる）")]
    [SerializeField] float moteSpiral = 0.8f;
    [Tooltip("ふわふわ漂う強さ")]
    [SerializeField] float moteDrift = 0.05f;

    [Header("マテリアル（任意）")]
    [Tooltip("光に使う加算マテリアル。空なら自動で作る（ビルドで光らない場合はここに入れる）")]
    [SerializeField] Material effectMaterial;

    StagePoint stage;
    Transform holder;                 // マスの Scale の影響を受けないための入れ物
    MeshRenderer glow;
    MeshRenderer beam;
    ParticleSystem motes;
    MaterialPropertyBlock block;
    float timer;
    float timeOffset;

    static Texture2D softCircleTex, sparkleTex, beamTex;
    static readonly Dictionary<Texture, Material> materials = new Dictionary<Texture, Material>();

    void Awake()
    {
        stage = GetComponent<StagePoint>();
        block = new MaterialPropertyBlock();
        timeOffset = Random.value * 10f;   // ステージごとに明滅のタイミングをずらす

        CreateHolder();
        glow = CreateQuad("Glow", GetSoftCircle(), flat: true);
        glow.transform.localPosition = new Vector3(0f, glowHeight, 0f);

        if (useBeam)
        {
            beam = CreateQuad("Beam", GetBeamTexture(), flat: false);
            beam.transform.localScale = new Vector3(beamWidth, beamHeight, 1f);
        }
        if (useMotes) CreateMotes();
    }

    void OnEnable() { StageProgress.OnCleared += HandleCleared; }
    void OnDisable() { StageProgress.OnCleared -= HandleCleared; }

    void Start() => Refresh();

    void HandleCleared(int stageId) => Refresh();

    // 進行状況に合わせて表示を切り替える
    public void Refresh()
    {
        bool locked = !stage.IsUnlocked;
        bool cleared = stage.IsCleared;
        bool open = !locked && !cleared;

        glow.enabled = (locked && glowWhenLocked) || (open && glowWhenOpen) || (cleared && glowWhenCleared);
        if (beam != null) beam.enabled = open;

        if (motes != null)
        {
            if (open && !motes.isPlaying) motes.Play();
            if (!open && motes.isPlaying) motes.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }
    }

    void Update()
    {
        timer += Time.deltaTime;
        float t = timer + timeOffset;

        // 後光：ゆっくり脈打つ
        if (glow.enabled)
        {
            float wave = Mathf.Sin(t * pulseSpeed * Mathf.PI * 2f) * 0.5f + 0.5f;
            glow.transform.localScale = Vector3.one * glowSize * (1f + pulseScale * (wave * 2f - 1f));
            Color c = glowColor;
            c.a *= 1f - pulseAlpha * (1f - wave);
            SetColor(glow, c);
        }

        // 光の柱：カメラの方を向き、ゆらぐように明滅する
        if (beam != null && beam.enabled)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                Vector3 toCam = cam.transform.position - beam.transform.position;
                toCam.y = 0f;
                if (toCam.sqrMagnitude > 0.0001f) beam.transform.rotation = Quaternion.LookRotation(-toCam.normalized, Vector3.up);
            }

            // 2つの波を重ねて、規則的すぎない明滅にする
            float f = Mathf.Sin(t * beamFlickerSpeed * Mathf.PI * 2f) * 0.6f + Mathf.Sin(t * beamFlickerSpeed * 3.7f) * 0.4f;
            Color c = beamColor;
            c.a *= 1f - beamFlicker * (f * 0.5f + 0.5f);
            SetColor(beam, c);
        }
    }

    // ---- 作る ----

    // マスに Scale がかかっていても、エフェクトの大きさがワールドの大きさどおりになるようにする
    void CreateHolder()
    {
        holder = new GameObject("GlowEffect").transform;
        holder.SetParent(transform, false);
        Vector3 s = transform.lossyScale;
        holder.localScale = new Vector3(
            s.x != 0f ? 1f / s.x : 1f,
            s.y != 0f ? 1f / s.y : 1f,
            s.z != 0f ? 1f / s.z : 1f);
        holder.rotation = Quaternion.identity;
    }

    // 四角い板を作る（flat = true なら地面に寝かせた正方形、false なら下端を足元にした縦長の板）
    MeshRenderer CreateQuad(string objName, Texture2D tex, bool flat)
    {
        var go = new GameObject(objName);
        go.transform.SetParent(holder, false);

        var mesh = new Mesh { name = objName };
        if (flat)
        {
            mesh.vertices = new[] { new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f) };
        }
        else
        {
            mesh.vertices = new[] { new Vector3(-0.5f, 0f, 0f), new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f), new Vector3(0.5f, 0f, 0f) };
        }
        mesh.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
        mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        mesh.RecalculateBounds();

        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = GetMaterial(tex);
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        return mr;
    }

    void CreateMotes()
    {
        var go = new GameObject("Motes");
        go.transform.SetParent(holder, false);
        go.transform.localPosition = new Vector3(0f, 0.05f, 0f);

        motes = go.AddComponent<ParticleSystem>();
        motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = motes.main;
        main.loop = true;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(moteLifetime * 0.7f, moteLifetime);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(moteSize.x, moteSize.y);
        main.startColor = new ParticleSystem.MinMaxGradient(moteColorA, moteColorB);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 150;

        var emission = motes.emission;
        emission.rateOverTime = moteRate;

        // 地面に寝かせた円の中から出す
        var shape = motes.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = moteRadius;
        shape.rotation = new Vector3(90f, 0f, 0f);

        // ゆっくりのぼりながら、らせんを描く
        var vel = motes.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        // x・y・z は同じ形式（最小〜最大）にそろえる必要がある
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.y = new ParticleSystem.MinMaxCurve(moteRiseSpeed * 0.7f, moteRiseSpeed * 1.3f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);
        // らせん（回転）も x・y・z を同じ形式にそろえる
        vel.orbitalX = new ParticleSystem.MinMaxCurve(0f);
        vel.orbitalY = new ParticleSystem.MinMaxCurve(moteSpiral);
        vel.orbitalZ = new ParticleSystem.MinMaxCurve(0f);

        // ふわっと現れ、何度か瞬いて、消える
        var col = motes.colorOverLifetime;
        col.enabled = true;
        var grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[]
            {
                new GradientAlphaKey(0f, 0f),
                new GradientAlphaKey(1f, 0.15f),
                new GradientAlphaKey(0.35f, 0.3f),
                new GradientAlphaKey(1f, 0.45f),
                new GradientAlphaKey(0.4f, 0.62f),
                new GradientAlphaKey(0.9f, 0.78f),
                new GradientAlphaKey(0f, 1f),
            });
        col.color = grad;

        // のぼるにつれて少し小さくなる
        var size = motes.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0.4f));

        // ゆっくり回転してきらめく
        var rot = motes.rotationOverLifetime;
        rot.enabled = true;
        rot.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);

        // ふわふわ漂う
        var noise = motes.noise;
        noise.enabled = moteDrift > 0f;
        noise.strength = moteDrift;
        noise.frequency = 0.5f;
        noise.scrollSpeed = 0.2f;

        var renderer = motes.GetComponent<ParticleSystemRenderer>();
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sharedMaterial = GetMaterial(GetSparkleTexture());
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    void SetColor(Renderer r, Color c)
    {
        Material m = r.sharedMaterial;
        if (m == null) return;
        string prop = m.HasProperty("_BaseColor") ? "_BaseColor" : "_Color";
        r.GetPropertyBlock(block);
        block.SetColor(prop, c);
        r.SetPropertyBlock(block);
    }

    // ---- 加算マテリアル ----

    Material GetMaterial(Texture2D tex)
    {
        if (effectMaterial != null)
        {
            // 指定されたマテリアルをもとに、画像だけ差し替えたものを使う
            var key = (Texture)tex;
            if (!materials.TryGetValue(key, out Material custom) || custom == null)
            {
                custom = new Material(effectMaterial) { name = $"{effectMaterial.name} ({tex.name})" };
                SetTexture(custom, tex);
                materials[key] = custom;
            }
            return custom;
        }

        if (materials.TryGetValue(tex, out Material m) && m != null) return m;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader != null)
        {
            m = new Material(shader) { name = $"Glow Additive ({tex.name})" };
            // 透明・加算にする
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 2f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.One);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", (float)CullMode.Off);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }
        else
        {
            // URP の加算シェーダーが見つからないときの代わり（半透明で描く）
            m = new Material(Shader.Find("Sprites/Default")) { name = $"Glow ({tex.name})" };
        }

        SetTexture(m, tex);
        materials[tex] = m;
        return m;
    }

    static void SetTexture(Material m, Texture tex)
    {
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
    }

    // ---- 光の画像を作る ----

    // ふんわりした丸（後光）
    static Texture2D GetSoftCircle()
    {
        if (softCircleTex != null) return softCircleTex;
        softCircleTex = MakeTexture("SoftCircle", 128, 128, (u, v) =>
        {
            float d = Vector2.Distance(new Vector2(u, v), new Vector2(0.5f, 0.5f)) * 2f;  // 中心0〜端1
            float a = Mathf.Clamp01(1f - d);
            return a * a * (3f - 2f * a) * 0.9f;
        });
        return softCircleTex;
    }

    // きらめく粒（明るい芯 ＋ 細い十字の光）
    static Texture2D GetSparkleTexture()
    {
        if (sparkleTex != null) return sparkleTex;
        sparkleTex = MakeTexture("Sparkle", 64, 64, (u, v) =>
        {
            float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
            float d = Mathf.Sqrt(x * x + y * y);
            float core = Mathf.Pow(Mathf.Clamp01(1f - d), 3f);                       // 明るい芯
            float halo = Mathf.Pow(Mathf.Clamp01(1f - d), 1.5f) * 0.35f;              // まわりのにじみ
            float rays = (Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(x) * 12f), 2f) * Mathf.Clamp01(1f - Mathf.Abs(y))
                        + Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(y) * 12f), 2f) * Mathf.Clamp01(1f - Mathf.Abs(x))) * 0.6f;  // 十字の光
            return Mathf.Clamp01(core + halo + rays);
        });
        return sparkleTex;
    }

    // 光の柱（下が明るく、上にいくほど消える。左右はふんわり）
    static Texture2D GetBeamTexture()
    {
        if (beamTex != null) return beamTex;
        beamTex = MakeTexture("Beam", 64, 256, (u, v) =>
        {
            float side = 1f - Mathf.Abs(u - 0.5f) * 2f;            // 中央1〜端0
            side = Mathf.Pow(Mathf.Clamp01(side), 2.2f);
            float up = Mathf.Pow(1f - v, 1.6f);                     // 下1〜上0
            float foot = Mathf.Clamp01(v * 12f);                    // 足元をくっきり切らない
            return side * up * foot;
        });
        return beamTex;
    }

    static Texture2D MakeTexture(string texName, int w, int h, System.Func<float, float, float> alpha)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            name = texName,
        };
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = new Color(1f, 1f, 1f, alpha((x + 0.5f) / w, (y + 0.5f) / h));
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }
}