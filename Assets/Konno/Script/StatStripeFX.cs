using System;
using System.Collections.Generic;
using UnityEngine;
using MMC = UnityEngine.ParticleSystem.MinMaxCurve;

/// <summary>
/// ステータス上昇 / 低下エフェクト (縞タイプ) 。このコンポーネント1つで全部できている。
///
/// ・置く (Instantiate する) と自動で再生して、終わると消える。位置 = キャラの足元
/// ・Inspector の数値を変えると、すぐ見た目に反映される
///   (再生中でも OK。「ループ再生」をオンにすると調整しやすい)
/// ・再生しなくても Inspector の「▶ プレビュー」でシーンビューに表示できる
///
/// 中身 (再生時に自動で作る。プレハブには数値だけ入る)
///   足元のリング / 縞模様の筒 (外側・内側) / 矢印 / キラキラ
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class StatStripeFX : MonoBehaviour
{
    // ======================================================================= 設定
    [Serializable]
    public class TubeSettings
    {
        [StatLabel("表示する")] public bool enabled = true;
        [StatLabel("出るタイミング (秒)", 0f, 3f, "再生してから何秒後に出るか")] public float start = 0.05f;
        [StatLabel("表示する長さ (秒)", 0.1f, 5f)] public float length = 1.35f;
        [StatLabel("下の半径", 0.1f, 3f, "足元側の太さ")] public float bottomRadius = 0.62f;
        [StatLabel("上の半径", 0.1f, 3f, "頭側の太さ")] public float topRadius = 0.5f;
        [StatLabel("高さ", 0.2f, 6f)] public float height = 2.3f;
        [StatLabel("縞の数", 0.5f, 12f, "筒の高さの中に並ぶ縞の本数")] public float stripes = 3.5f;
        [StatLabel("縞の太さ", 0.05f, 0.9f)] public float stripeWidth = 0.3f;
        [StatLabel("山形の数", 0f, 16f, "ぐるりと並ぶ「∧」の数。0 でまっすぐな縞")] public float chevrons = 6f;
        [StatLabel("山形の深さ", 0f, 1f, "∧ の尖り具合。0 でまっすぐ")] public float chevronDepth = 0.35f;
        [StatLabel("流れる速さ", 0f, 10f, "縞が1秒に何本ぶん流れるか")] public float flowSpeed = 2.6f;
        [StatLabel("濃さ", 0f, 1.5f)] public float opacity = 1f;
        [StatLabel("正面の透け具合", 0f, 1f, "キャラに重なる正面側を薄くする。1 で正面ほぼ透明")] public float seeThrough = 0.6f;
        [StatLabel("光の強さ (加算)", 0f, 1f, "0 = 普通の半透明 / 1 = 光を足して明るく光る")] public float additive = 0.45f;
        [StatLabel("出始めの太さ", 0.3f, 1.5f, "出た瞬間の太さの倍率。ここから 1 に広がる")] public float popScale = 0.85f;
        [StatLabel("ふわっと出る割合", 0.01f, 0.9f, "表示時間のうち、だんだん濃くなる部分")] public float fadeIn = 0.12f;
        [StatLabel("消え始め", 0.1f, 0.99f, "表示時間のうち、ここから薄くなっていく (0.7 = 70% の所から)")] public float fadeOutStart = 0.72f;
        [StatLabel("回転 (度/秒)", -360f, 360f, "筒をぐるぐる回す。0 で回さない")] public float spin = 0f;
    }

    [Serializable]
    public class ArrowSettings
    {
        [StatLabel("表示する")] public bool enabled = true;
        [StatLabel("出るタイミング (秒)", 0f, 3f)] public float start = 0.1f;
        [StatLabel("出し続ける時間 (秒)", 0.05f, 5f)] public float emitTime = 0.9f;
        [StatLabel("1秒あたりの数", 0f, 100f)] public float rate = 22f;
        [StatLabel("最初にまとめて出す数", 0, 50)] public int burst = 6;
        [StatLabel("大きさ (最小)", 0.05f, 2f)] public float sizeMin = 0.36f;
        [StatLabel("大きさ (最大)", 0.05f, 2f)] public float sizeMax = 0.52f;
        [StatLabel("速さ (最小)", 0f, 10f, "上昇なら上へ、低下なら下へ動く速さ")] public float speedMin = 2.4f;
        [StatLabel("速さ (最大)", 0f, 10f)] public float speedMax = 3.4f;
        [StatLabel("寿命 (最小・秒)", 0.05f, 3f)] public float lifeMin = 0.55f;
        [StatLabel("寿命 (最大・秒)", 0.05f, 3f)] public float lifeMax = 0.75f;
        [StatLabel("出る範囲の半径", 0f, 3f)] public float spawnRadius = 0.45f;
        [StatLabel("出る高さ", -1f, 5f, "上昇は足元 (0.1)、低下は頭上 (2.25) が基本")] public float spawnHeight = 0.1f;
        [StatLabel("光の強さ (加算)", 0f, 1f)] public float additive = 0f;
        [StatLabel("形を保つ割合", 0.05f, 0.95f, "寿命のうち、ここまでは形を保ち、その後ふちから削れて消える")] public float hold = 0.55f;
    }

    [Serializable]
    public class RingSettings
    {
        [StatLabel("表示する")] public bool enabled = true;
        [StatLabel("出るタイミング (秒)", 0f, 3f)] public float start = 0f;
        [StatLabel("リングの数", 1, 6)] public int count = 2;
        [StatLabel("リングの間隔 (秒)", 0f, 2f)] public float interval = 0.45f;
        [StatLabel("1つの寿命 (秒)", 0.05f, 3f)] public float life = 0.5f;
        [StatLabel("最初の大きさ", 0f, 10f, "最初 < 最後 で外へ広がる / 最初 > 最後 で外から縮む")] public float startSize = 0.6f;
        [StatLabel("最後の大きさ", 0f, 10f)] public float endSize = 3.4f;
        [StatLabel("高さ", -1f, 3f, "地面から少し浮かせると、床にめり込まない")] public float height = 0.03f;
        [StatLabel("光の強さ (加算)", 0f, 1f)] public float additive = 0.3f;
    }

    public enum MoteShape { キラキラ, 光の玉 }

    [Serializable]
    public class MoteSettings
    {
        [StatLabel("表示する")] public bool enabled = true;
        [StatLabel("形")] public MoteShape shape = MoteShape.キラキラ;
        [StatLabel("点滅させる", "キラキラと大きさが瞬く")] public bool twinkle = true;
        [StatLabel("出るタイミング (秒)", 0f, 3f)] public float start = 0.15f;
        [StatLabel("出し続ける時間 (秒)", 0.05f, 5f)] public float emitTime = 0.9f;
        [StatLabel("1秒あたりの数", 0f, 100f)] public float rate = 18f;
        [StatLabel("大きさ (最小)", 0.02f, 1f)] public float sizeMin = 0.12f;
        [StatLabel("大きさ (最大)", 0.02f, 1f)] public float sizeMax = 0.22f;
        [StatLabel("速さ (最小)", 0f, 10f)] public float speedMin = 1f;
        [StatLabel("速さ (最大)", 0f, 10f)] public float speedMax = 2f;
        [StatLabel("寿命 (最小・秒)", 0.05f, 3f)] public float lifeMin = 0.5f;
        [StatLabel("寿命 (最大・秒)", 0.05f, 3f)] public float lifeMax = 0.8f;
        [StatLabel("出る範囲の半径", 0f, 3f)] public float spawnRadius = 0.6f;
        [StatLabel("出る高さ", -1f, 5f)] public float spawnHeight = 0.3f;
        [StatLabel("光の強さ (加算)", 0f, 1f)] public float additive = 0.4f;
        [StatLabel("芯の色")] public Color core = Color.white;
        [StatLabel("メインの色")] public Color main = new Color(1.4f, 1.05f, 0.4f, 1f);
        [StatLabel("ふちの色")] public Color outline = new Color(0.9f, 0.35f, 0.05f, 1f);
        [StatLabel("にじみの色", "A (不透明度) = にじみの量")] public Color glow = new Color(1.5f, 0.8f, 0.2f, 0.7f);
    }

    [Header("■ 基本")]
    [StatLabel("上昇", "オン = 上昇 (縞と矢印が上へ) / オフ = 低下 (下へ)。\n色などは下の「初期値にする」ボタンでまとめて切り替え")]
    public bool statUp = true;
    [StatLabel("全体の長さ (秒)", 0.2f, 6f, "この時間で終わる (消える)。これより後に出る部品は表示されない")]
    public float duration = 1.6f;
    [StatLabel("再生速度", 0.05f, 4f, "1 = 普通 / 0.5 = 半分の速さ (スロー)")]
    public float playbackSpeed = 1f;
    [StatLabel("全体の大きさ", 0.1f, 10f, "1 = 身長 約2m のキャラ用")]
    public float characterScale = 1f;
    [StatLabel("置いたら自動で再生")] public bool playOnEnable = true;
    [StatLabel("終わったら消す")] public bool destroyOnFinish = true;
    [StatLabel("ループ再生 (調整用)", "オンにすると繰り返し再生する。数値を調整するとき便利。本番ではオフ")]
    public bool loop = false;
    [StatLabel("ループの間 (秒)", 0f, 3f)] public float loopInterval = 0.4f;

    [Header("■ 色")]
    [StatLabel("芯の色", "縞と矢印の一番明るい所")] public Color coreColor = Color.white;
    [StatLabel("メインの色 (下)", "筒の足元側・矢印の色")] public Color mainColor = new Color(1.25f, 0.32f, 0.12f, 1f);
    [StatLabel("メインの色 (上)", "筒の頭側の色。下から上へグラデーションになる")] public Color topColor = new Color(1.35f, 0.85f, 0.25f, 1f);
    [StatLabel("ふちの色", "矢印・リングの輪郭")] public Color outlineColor = new Color(0.5f, 0.06f, 0.02f, 1f);
    [StatLabel("にじみの色", "矢印・リングの外側のにじみ。A (不透明度) = にじみの量")] public Color glowColor = new Color(1.4f, 0.4f, 0.1f, 0.6f);
    [StatLabel("明るさ", 0f, 5f, "芯の明るさ。ブルームを使っていると光って見える")] public float intensity = 1.8f;

    [Header("■ 部品")]
    [StatLabel("縞の筒 (外側)")] public TubeSettings outerTube = new TubeSettings();
    [StatLabel("縞の筒 (内側)")] public TubeSettings innerTube = InnerDefault();
    [StatLabel("矢印")] public ArrowSettings arrows = new ArrowSettings();
    [StatLabel("足元のリング")] public RingSettings groundRing = new RingSettings();
    [StatLabel("キラキラ / 粒")] public MoteSettings motes = new MoteSettings();

    [Header("■ キャラを光らせる (任意)")]
    [Tooltip("キャラの Renderer を入れると、再生中にその色に一瞬染まる。空なら何もしない")]
    public Renderer[] tintTargets;
    [StatLabel("染める色")] public Color tintColor = new Color(1f, 0.35f, 0.2f, 1f);
    [StatLabel("染める強さ", 0f, 2f)] public float tintStrength = 1f;
    [StatLabel("染まり方のカーブ", "横軸 0〜1 = 全体の長さ")]
    public AnimationCurve tintCurve = new AnimationCurve(
        new Keyframe(0f, 0f), new Keyframe(0.12f, 0.6f), new Keyframe(0.35f, 0.25f),
        new Keyframe(0.55f, 0.5f), new Keyframe(0.8f, 0.1f), new Keyframe(1f, 0f));

    [SerializeField, HideInInspector] Shader columnShader;
    [SerializeField, HideInInspector] Shader particleShader;

    public const string ColumnShaderName = "StatStripeFX/Column";
    public const string ParticleShaderName = "StatStripeFX/Particle";
    const string GenName = "__StatStripeFX (自動生成)";

    // ======================================================================= 再生状態
    public float Elapsed { get; private set; }
    public bool IsPlaying { get; private set; }

    /// <summary>エフェクトを出す。prefab はこのコンポーネントが付いたプレハブ、position はキャラの足元</summary>
    public static StatStripeFX Spawn(StatStripeFX prefab, Vector3 position, Renderer[] tint = null)
    {
        var fx = Instantiate(prefab, position, Quaternion.identity);
        if (tint != null && tint.Length > 0) fx.tintTargets = tint;
        fx.Play();
        return fx;
    }

    // 自動生成したもの
    class TubeRt { public TubeSettings s; public Transform tr; public MeshRenderer mr; public Mesh mesh; }
    GameObject gen;
    readonly List<TubeRt> tubes = new List<TubeRt>();
    readonly List<ParticleSystem> systems = new List<ParticleSystem>();
    readonly List<UnityEngine.Object> owned = new List<UnityEngine.Object>();
    bool dirty = true;
    bool waitingLoop;
    float loopWait;
    MaterialPropertyBlock mpb, tintMpb;

    static readonly int FadeId = Shader.PropertyToID("_Fade");
    static readonly int PhaseId = Shader.PropertyToID("_Phase");
    static readonly int ColorId = Shader.PropertyToID("_Color");
    static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    // ======================================================================= Unity
    void Reset()
    {
        ApplyPreset(true);
        FindShaders();
    }

    void OnValidate()
    {
        dirty = true;
        if (columnShader == null || particleShader == null) FindShaders();
    }

    void OnEnable()
    {
        dirty = true;
        if (Application.isPlaying && playOnEnable) Play();
    }

    void OnDisable()
    {
        // ここでは GameObject を消さない (無効化の途中で消すと Unity がエラーを出す)。次の再生で作り直す
        ClearTint();
        IsPlaying = false;
        waitingLoop = false;
        foreach (var ps in systems) if (ps != null) ps.Clear(false);
        foreach (var t in tubes) if (t.mr != null) t.mr.enabled = false;
        dirty = true;
    }

    void OnDestroy()
    {
        foreach (var o in owned) Kill(o);   // マテリアルとメッシュ (子の GameObject は親と一緒に消える)
        owned.Clear();
    }

    void Update()
    {
        if (!Application.isPlaying) return;

        if (waitingLoop)
        {
            loopWait -= Time.deltaTime * playbackSpeed;
            if (loopWait <= 0f) Play();
            return;
        }
        if (!IsPlaying) return;
        if (dirty) { Play(); return; }        // 再生中に数値が変わったら最初から再生し直す

        Elapsed += Time.deltaTime * playbackSpeed;
        UpdateVisuals();
        if (Elapsed >= duration) Finish();
    }

    // ======================================================================= 再生
    public void Play()
    {
        if (!gameObject.scene.IsValid()) return;      // プレハブのファイル自体では何もしない
        EnsureBuilt();
        waitingLoop = false;
        Elapsed = 0f;
        IsPlaying = true;
        foreach (var ps in systems)
        {
            var main = ps.main;
            main.simulationSpeed = playbackSpeed;
            ps.Clear(false);
            ps.Play(false);
        }
        UpdateVisuals();
    }

    public void Stop()
    {
        IsPlaying = false;
        waitingLoop = false;
        foreach (var ps in systems) if (ps != null) ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        foreach (var t in tubes) if (t.mr != null) t.mr.enabled = false;
        ClearTint();
    }

    void Finish()
    {
        IsPlaying = false;
        foreach (var t in tubes) t.mr.enabled = false;
        ClearTint();
        if (loop) { waitingLoop = true; loopWait = loopInterval; return; }
        if (destroyOnFinish) Destroy(gameObject);
    }

    void UpdateVisuals()
    {
        if (gen != null) gen.transform.localScale = Vector3.one * Mathf.Max(characterScale, 0.01f);
        if (mpb == null) mpb = new MaterialPropertyBlock();
        bool alive = Elapsed < duration;
        foreach (var t in tubes)
        {
            var s = t.s;
            float local = Elapsed - s.start;
            float n = local / Mathf.Max(s.length, 1e-4f);
            bool vis = alive && n >= 0f && n <= 1f;
            if (t.mr.enabled != vis) t.mr.enabled = vis;
            if (!vis) continue;

            float fade = s.opacity * Ease(Seg(n, 0f, s.fadeIn), 2f) * (1f - Ease(Seg(n, s.fadeOutStart, 1f), 1.5f));
            t.mr.GetPropertyBlock(mpb);
            mpb.SetFloat(FadeId, fade);
            mpb.SetFloat(PhaseId, local * s.flowSpeed);
            t.mr.SetPropertyBlock(mpb);

            float sxz = Mathf.Lerp(s.popScale, 1f, Ease(Seg(n, 0f, 0.15f), 3f));
            t.tr.localScale = new Vector3(sxz, 1f, sxz);
            t.tr.localRotation = Quaternion.AngleAxis(s.spin * local, Vector3.up);
        }
        ApplyTint(alive ? Mathf.Clamp01(Elapsed / Mathf.Max(duration, 1e-4f)) : 1f);
    }

    // ======================================================================= 組み立て
    void EnsureBuilt()
    {
        if (!dirty && gen != null) return;
        Rebuild();
    }

    /// <summary>シェーダーの参照を入れる (プレハブに保存されるのでビルドにも入る)</summary>
    public void FindShaders()
    {
        if (columnShader == null) columnShader = Shader.Find(ColumnShaderName);
        if (particleShader == null) particleShader = Shader.Find(ParticleShaderName);
    }

    void Rebuild()
    {
        dirty = false;
        DestroyGenerated();
        FindShaders();

        gen = new GameObject(GenName);
        gen.hideFlags = HideFlags.HideAndDontSave;
        gen.transform.SetParent(transform, false);
        gen.transform.localScale = Vector3.one * Mathf.Max(characterScale, 0.01f);

        float dir = statUp ? 1f : -1f;

        // ---- 足元のリング
        var g = groundRing;
        if (g.enabled)
        {
            var m = ParticleMat("GroundRing", 2, g.additive, coreColor, mainColor, outlineColor, glowColor).StripeTh(0.8f, 0.45f, 0.15f);
            for (int k = 0; k < g.count; k++)
            {
                var ring = PS("GroundRing" + (k + 1), m, new Vector3(0f, g.height, 0f), g.start + k * g.interval, 0.1f);
                Main(ring, g.life, g.life, 1f, 1f);
                Burst(ring, 1);
                FadeOut(ring, 0.35f);
                float a = g.startSize, b = g.endSize, p = b >= a ? 3f : 2.5f;
                SizeLife(ring, t => Mathf.Lerp(a, b, Ease(t, p)));
                ring.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
            }
        }

        // ---- キラキラ / 粒
        var mo = motes;
        if (mo.enabled)
        {
            var m = ParticleMat("Motes", mo.shape == MoteShape.キラキラ ? 1 : 3, mo.additive, mo.core, mo.main, mo.outline, mo.glow);
            var ps = PS("Motes", m, new Vector3(0f, mo.spawnHeight, 0f), mo.start, mo.emitTime);
            Main(ps, mo.lifeMin, mo.lifeMax, mo.sizeMin, mo.sizeMax);
            ShapeDisc(ps, mo.spawnRadius);
            Rate(ps, mo.rate);
            VelY(ps, dir * mo.speedMin, dir * mo.speedMax);
            FadeOut(ps, 0.5f);
            if (mo.twinkle) SizeLife(ps, t => (0.35f + 0.65f * Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2.5f))) * (1f - 0.4f * t));
        }

        // ---- 縞模様の筒
        BuildTube("Column_Outer", outerTube, dir);
        BuildTube("Column_Inner", innerTube, dir);

        // ---- 矢印
        var ar = arrows;
        if (ar.enabled)
        {
            var m = ParticleMat("Arrow", 0, ar.additive, coreColor, mainColor, outlineColor, glowColor);
            var ps = PS("Arrows", m, new Vector3(0f, ar.spawnHeight, 0f), ar.start, ar.emitTime);
            Main(ps, ar.lifeMin, ar.lifeMax, ar.sizeMin, ar.sizeMax);
            var main = ps.main; main.startRotation = statUp ? 0f : Mathf.PI;   // 低下は下向き
            ShapeDisc(ps, ar.spawnRadius);
            Rate(ps, ar.rate);
            Burst(ps, ar.burst);
            VelY(ps, dir * ar.speedMin, dir * ar.speedMax);
            FadeOut(ps, ar.hold);
            SizeLife(ps, t => Mathf.Min(1f, 0.4f + t * 6f) * (1f - 0.25f * t));
        }

        foreach (var ps in systems) ps.gameObject.hideFlags = HideFlags.HideAndDontSave;
    }

    void BuildTube(string name, TubeSettings s, float dir)
    {
        if (!s.enabled) return;
        var m = NewMat(columnShader, name);
        m.SetColor("_CoreColor", coreColor);
        m.SetColor("_MainColor", mainColor);
        m.SetColor("_MainColor2", topColor);
        m.StripeF("_Dir", dir).StripeF("_Bands", s.stripes).StripeF("_Duty", s.stripeWidth).StripeF("_Chevrons", Mathf.Round(s.chevrons))
         .StripeF("_ChevronAmt", s.chevronDepth).StripeF("_Rim", s.seeThrough).StripeF("_Additive", s.additive).StripeF("_Intensity", intensity);

        var go = new GameObject(name);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.transform.SetParent(gen.transform, false);
        var mesh = TubeMesh(s.bottomRadius, s.topRadius, s.height, 48, 8);
        owned.Add(mesh);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = m;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.enabled = false;
        tubes.Add(new TubeRt { s = s, tr = go.transform, mr = mr, mesh = mesh });
    }

    void DestroyGenerated()
    {
        tubes.Clear();
        systems.Clear();
        foreach (var o in owned) Kill(o);
        owned.Clear();
        if (gen != null) Kill(gen);
        gen = null;
        // スクリプトの再読み込みなどで残ったものも消す
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            var c = transform.GetChild(i);
            if (c.name == GenName) Kill(c.gameObject);
        }
    }

    static void Kill(UnityEngine.Object o)
    {
        if (o == null) return;
        if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
    }

    // ======================================================================= エディタでのプレビュー
#if UNITY_EDITOR
    /// <summary>エディタ用: 再生せずに time 秒の見た目にする</summary>
    public void EditorShowAt(float time)
    {
        if (!gameObject.scene.IsValid()) return;
        EnsureBuilt();
        Elapsed = Mathf.Max(time, 0f);
        IsPlaying = Elapsed < duration;
        uint seed = 1234;
        foreach (var ps in systems)
        {
            var main = ps.main;
            main.simulationSpeed = 1f;
            if (ps.useAutoRandomSeed) { ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear); ps.useAutoRandomSeed = false; }
            ps.randomSeed = seed++;
            ps.Simulate(Mathf.Min(Elapsed, duration), false, true, false);
        }
        UpdateVisuals();
        if (!IsPlaying) foreach (var ps in systems) ps.Clear(false);
    }

    /// <summary>エディタ用: プレビューを消す</summary>
    public void EditorStopPreview()
    {
        IsPlaying = false;
        ClearTint();
        DestroyGenerated();
        dirty = true;
    }
#endif

    // ======================================================================= キャラの色
    void ApplyTint(float t)
    {
        if (tintTargets == null || tintTargets.Length == 0) return;
        if (tintMpb == null) tintMpb = new MaterialPropertyBlock();
        float k = (tintCurve != null && tintCurve.length > 0 ? tintCurve.Evaluate(t) : 0f) * tintStrength;
        foreach (var r in tintTargets)
        {
            if (r == null) continue;
            r.GetPropertyBlock(tintMpb);
            tintMpb.SetColor(EmissionId, tintColor * (k * 1.5f));
            var baseCol = Color.Lerp(Color.white, tintColor, Mathf.Clamp01(k));
            tintMpb.SetColor(ColorId, baseCol);
            tintMpb.SetColor(BaseColorId, baseCol);
            r.SetPropertyBlock(tintMpb);
        }
    }

    void ClearTint()
    {
        if (tintTargets == null) return;
        foreach (var r in tintTargets) if (r != null) r.SetPropertyBlock(null);
    }

    // ======================================================================= 初期値 (上昇 / 低下)
    /// <summary>全部の数値を上昇 (true) / 低下 (false) の初期値にする</summary>
    public void ApplyPreset(bool up)
    {
        statUp = up;
        duration = 1.6f;
        outerTube = new TubeSettings();
        innerTube = InnerDefault();
        arrows = new ArrowSettings { spawnHeight = up ? 0.1f : 2.25f };
        groundRing = new RingSettings { startSize = up ? 0.6f : 3.6f, endSize = up ? 3.4f : 0.6f };
        motes = new MoteSettings();

        if (up)
        {
            coreColor = Color.white;
            mainColor = new Color(1.25f, 0.32f, 0.12f, 1f);
            topColor = new Color(1.35f, 0.85f, 0.25f, 1f);
            outlineColor = new Color(0.5f, 0.06f, 0.02f, 1f);
            glowColor = new Color(1.4f, 0.4f, 0.1f, 0.6f);
            tintColor = new Color(1f, 0.35f, 0.2f, 1f);
        }
        else
        {
            coreColor = new Color(0.85f, 0.95f, 1.2f, 1f);
            mainColor = new Color(0.15f, 0.4f, 1.25f, 1f);
            topColor = new Color(0.45f, 0.75f, 1.3f, 1f);
            outlineColor = new Color(0.03f, 0.08f, 0.35f, 1f);
            glowColor = new Color(0.2f, 0.5f, 1.4f, 0.6f);
            tintColor = new Color(0.3f, 0.5f, 1f, 1f);
            motes.shape = MoteShape.光の玉;
            motes.twinkle = false;
            motes.spawnHeight = 2f;
            motes.sizeMin = 0.1f; motes.sizeMax = 0.18f;
            // 暗い粒は半透明にして、キャラを隠しすぎないようにする
            motes.core = new Color(0.3f, 0.4f, 0.9f, 1f);
            motes.main = new Color(0.08f, 0.12f, 0.4f, 0.55f);
            motes.outline = new Color(0.02f, 0.02f, 0.1f, 0.8f);
            motes.glow = new Color(0.15f, 0.3f, 1f, 0.5f);
        }
        dirty = true;
    }

    static TubeSettings InnerDefault()
    {
        return new TubeSettings
        {
            start = 0.15f, length = 1.15f, bottomRadius = 0.48f, topRadius = 0.4f, height = 2.1f,
            stripes = 5f, stripeWidth = 0.3f, chevronDepth = 0.25f, flowSpeed = 3.6f, opacity = 0.5f,
            seeThrough = 0.75f, additive = 0.7f, popScale = 1f, fadeIn = 0.15f, fadeOutStart = 0.65f
        };
    }

    // ======================================================================= 部品づくりの道具
    Material NewMat(Shader sh, string name)
    {
        if (sh == null)
        {
            Debug.LogError("[StatStripeFX] シェーダーが見つかりません。StatStripeFX/Shaders フォルダがあるか、コンパイルエラーがないか確認してください");
            sh = Shader.Find("Sprites/Default");
        }
        var m = new Material(sh) { name = name, hideFlags = HideFlags.HideAndDontSave };
        owned.Add(m);
        return m;
    }

    Material ParticleMat(string name, int shape, float additive, Color core, Color main, Color outline, Color glow)
    {
        var m = NewMat(particleShader, name);
        m.SetColor("_CoreColor", core);
        m.SetColor("_MainColor", main);
        m.SetColor("_OutlineColor", outline);
        m.SetColor("_GlowColor", glow);
        return m.StripeTh(0.62f, 0.28f, 0.1f).StripeF("_Shape", shape).StripeF("_Additive", additive).StripeF("_Intensity", intensity);
    }

    ParticleSystem PS(string name, Material mat, Vector3 pos, float delay, float emitTime)
    {
        var go = new GameObject(name);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.transform.SetParent(gen.transform, false);
        go.transform.localPosition = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = Mathf.Max(emitTime, 0.05f);
        main.loop = false;
        main.playOnAwake = false;
        main.startDelay = delay;
        main.maxParticles = 300;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startColor = Color.white;
        main.startSpeed = 0f;
        var em = ps.emission; em.enabled = true; em.rateOverTime = 0f;
        var sh = ps.shape; sh.enabled = false;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        pr.sharedMaterial = mat;
        pr.renderMode = ParticleSystemRenderMode.Billboard;
        pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        pr.receiveShadows = false;
        systems.Add(ps);
        return ps;
    }

    static void Main(ParticleSystem ps, float l0, float l1, float sz0, float sz1)
    {
        var m = ps.main;
        m.startLifetime = new MMC(Mathf.Min(l0, l1), Mathf.Max(l0, l1));
        m.startSize = new MMC(Mathf.Min(sz0, sz1), Mathf.Max(sz0, sz1));
    }

    static void Burst(ParticleSystem ps, int count)
    {
        var em = ps.emission;
        if (count <= 0) { em.SetBursts(new ParticleSystem.Burst[0]); return; }
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count, (short)count) });
    }

    static void Rate(ParticleSystem ps, float r) { var em = ps.emission; em.rateOverTime = r; }

    // α = 侵食。hold までは形を保ち、その後ふちから削れて消える
    static void FadeOut(ParticleSystem ps, float hold)
    {
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, Mathf.Clamp(hold, 0.001f, 0.99f)), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
    }

    static void SizeLife(ParticleSystem ps, Func<float, float> f)
    {
        var s = ps.sizeOverLifetime; s.enabled = true; s.size = new MMC(1f, Fn(f));
    }

    static void VelY(ParticleSystem ps, float a, float b)
    {
        var v = ps.velocityOverLifetime;
        v.enabled = true;
        v.space = ParticleSystemSimulationSpace.Local;
        v.x = new MMC(0f, 0f); v.y = new MMC(Mathf.Min(a, b), Mathf.Max(a, b)); v.z = new MMC(0f, 0f);
    }

    // 足元の円盤 (XZ 平面) から出す
    static void ShapeDisc(ParticleSystem ps, float r)
    {
        var sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Circle;
        sh.radius = Mathf.Max(r, 0.0001f); sh.radiusThickness = 1f; sh.arc = 360f;
        sh.rotation = new Vector3(90f, 0f, 0f);
    }

    static AnimationCurve Fn(Func<float, float> f, int n = 32)
    {
        var keys = new Keyframe[n + 1];
        for (int i = 0; i <= n; i++) { float t = (float)i / n; keys[i] = new Keyframe(t, f(t)); }
        for (int i = 0; i <= n; i++)
        {
            int a = Mathf.Max(i - 1, 0), b = Mathf.Min(i + 1, n);
            float tan = (keys[b].value - keys[a].value) / (keys[b].time - keys[a].time);
            keys[i].inTangent = tan; keys[i].outTangent = tan;
        }
        return new AnimationCurve(keys);
    }

    static float Seg(float t, float a, float b) { return Mathf.Clamp01((t - a) / Mathf.Max(b - a, 1e-4f)); }
    static float Ease(float x, float p) { return 1f - Mathf.Pow(1f - Mathf.Clamp01(x), p); }

    // 筒メッシュ: UV.x = 周方向, UV.y = 高さ (0 = 足元)
    static Mesh TubeMesh(float r0, float r1, float h, int segU, int segV)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var uvs = new List<Vector2>();
        var tris = new List<int>();
        for (int j = 0; j <= segV; j++)
        {
            float v = (float)j / segV;
            float r = Mathf.Lerp(r0, r1, v);
            for (int i = 0; i <= segU; i++)
            {
                float u = (float)i / segU;
                float a = u * Mathf.PI * 2f;
                var n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                verts.Add(new Vector3(n.x * r, v * h, n.z * r));
                norms.Add(n);
                uvs.Add(new Vector2(u, v));
            }
        }
        int row = segU + 1;
        for (int j = 0; j < segV; j++)
            for (int i = 0; i < segU; i++)
            {
                int a = j * row + i, b = a + 1, c = a + row, d = c + 1;
                tris.Add(a); tris.Add(c); tris.Add(b);
                tris.Add(b); tris.Add(c); tris.Add(d);
            }
        var mesh = new Mesh { name = "StatStripeTube", hideFlags = HideFlags.HideAndDontSave };
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }
}

static class StatStripeMaterialHelper
{
    public static Material StripeF(this Material m, string n, float v) { m.SetFloat(n, v); return m; }
    public static Material StripeTh(this Material m, float core, float main, float outline)
    {
        m.SetFloat("_CoreTh", core); m.SetFloat("_MainTh", main); m.SetFloat("_OutlineTh", outline);
        return m;
    }
}
