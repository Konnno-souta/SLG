#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// 魔法陣エフェクト（光の玉・虹色の後光・地面の光の輪・きらめき・のぼる光の筋）を
// 「画像・マテリアル・プレハブ」のアセットとして書き出すツール
//
// メニュー：Tools → FE Effects → 魔法陣エフェクトを作る
//
// 書き出し先（Output Folder が Assets/FEEffects/Generated/MagicCircle の場合）
//   Textures/  … 光の画像（PNG）
//   Materials/ … 加算マテリアル（URP/Particles/Unlit）
//   Prefabs/   … エフェクトのプレハブ（子にパーティクルが並ぶ）
//
// プレハブはパーティクルだけで動くので、再生用のスクリプトは不要
// プロジェクトに FEEffect があれば、ほかのエフェクトと同じようにルートに付ける
public class MagicCircleGenerator : EditorWindow
{
    string effectId = "MAGIC_CIRCLE_GREEN";
    string displayName = "魔法陣（緑）";
    string outputFolder = "Assets/FEEffects/Generated/MagicCircle";
    Color mainColor = new Color(0.35f, 1f, 0.45f, 1f);
    Color coreColor = Color.white;
    float size = 1f;

    // 明るい背景でも見えるようにする設定
    float glowIntensity = 2.5f;     // 加算の光の強さ（1 = 元の明るさ）
    bool useColorBase = true;       // 光の下に、色を塗る層（加算ではない）を敷く
    float baseStrength = 0.55f;     // 色の層の濃さ
    float streakWidth = 0.09f;      // 縦の線の太さ
    float streakLength = 1.4f;      // 縦の線の長さ
    float streakRate = 9f;          // 縦の線の数（1秒あたり）

    [MenuItem("Tools/FE Effects/魔法陣エフェクトを作る")]
    static void Open()
    {
        var w = GetWindow<MagicCircleGenerator>("魔法陣エフェクト");
        w.minSize = new Vector2(360, 260);
    }

    void OnGUI()
    {
        EditorGUILayout.LabelField("魔法陣エフェクトの生成", EditorStyles.boldLabel);
        effectId = EditorGUILayout.TextField("Effect Id（プレハブ名）", effectId);
        displayName = EditorGUILayout.TextField("Display Name", displayName);
        outputFolder = EditorGUILayout.TextField("Output Folder", outputFolder);
        EditorGUILayout.Space();
        mainColor = EditorGUILayout.ColorField("Main Color", mainColor);
        coreColor = EditorGUILayout.ColorField("Core Color", coreColor);
        size = EditorGUILayout.FloatField("Size", size);
        EditorGUILayout.Space();

        EditorGUILayout.LabelField("見え方（明るい背景向け）", EditorStyles.boldLabel);
        glowIntensity = EditorGUILayout.Slider("Glow Intensity（光の強さ）", glowIntensity, 0.5f, 6f);
        useColorBase = EditorGUILayout.Toggle("Color Base（色の下地）", useColorBase);
        using (new EditorGUI.DisabledScope(!useColorBase))
            baseStrength = EditorGUILayout.Slider("Base Strength（下地の濃さ）", baseStrength, 0f, 1f);
        streakWidth = EditorGUILayout.Slider("Streak Width（縦線の太さ）", streakWidth, 0.02f, 0.3f);
        streakLength = EditorGUILayout.Slider("Streak Length（縦線の長さ）", streakLength, 0.3f, 3f);
        streakRate = EditorGUILayout.Slider("Streak Rate（縦線の数）", streakRate, 1f, 30f);
        EditorGUILayout.Space();

        EditorGUILayout.HelpBox("同じ Effect Id で作り直すと、マテリアルとプレハブは上書きされます。", MessageType.Info);

        if (GUILayout.Button("生成する", GUILayout.Height(32)))
        {
            Generate();
        }
    }

    // ================================================================
    // 生成
    // ================================================================
    void Generate()
    {
        string texDir = $"{outputFolder}/Textures";
        string matDir = $"{outputFolder}/Materials";
        string prefabDir = $"{outputFolder}/Prefabs";
        EnsureFolder(texDir);
        EnsureFolder(matDir);
        EnsureFolder(prefabDir);

        // 1. 画像（色は付けず白で作り、パーティクルの色で着色する。後光だけ虹色）
        Texture2D orbTex = SaveTexture(texDir, "MC_Orb", 256, 256, Orb);
        Texture2D haloTex = SaveTexture(texDir, "MC_Halo", 256, 256, Halo);
        Texture2D ringTex = SaveTexture(texDir, "MC_Ring", 512, 512, Ring);
        Texture2D ring2Tex = SaveTexture(texDir, "MC_RingDouble", 512, 512, RingDouble);
        Texture2D sparkleTex = SaveTexture(texDir, "MC_Sparkle", 128, 128, Sparkle);
        Texture2D streakTex = SaveTexture(texDir, "MC_Streak", 32, 256, Streak);

        // 2. マテリアル
        // 光（加算）：Glow Intensity の分だけ明るくする
        Material orbMat = SaveMaterial(matDir, $"{effectId}_Orb", orbTex, true, glowIntensity);
        Material haloMat = SaveMaterial(matDir, $"{effectId}_Halo", haloTex, true, Mathf.Max(1f, glowIntensity * 0.6f));
        Material ringMat = SaveMaterial(matDir, $"{effectId}_Ring", ringTex, true, glowIntensity);
        Material ring2Mat = SaveMaterial(matDir, $"{effectId}_RingDouble", ring2Tex, true, glowIntensity);
        Material sparkleMat = SaveMaterial(matDir, $"{effectId}_Sparkle", sparkleTex, true, glowIntensity);
        Material streakMat = SaveMaterial(matDir, $"{effectId}_Streak", streakTex, true, glowIntensity);

        // 色の下地（加算ではなく、上から色を塗る）：明るい背景でも色がはっきり乗る
        Material ringBaseMat = useColorBase ? SaveMaterial(matDir, $"{effectId}_RingBase", ring2Tex, false, 1f) : null;
        Material glowBaseMat = useColorBase ? SaveMaterial(matDir, $"{effectId}_GroundBase", orbTex, false, 1f) : null;
        Material streakBaseMat = useColorBase ? SaveMaterial(matDir, $"{effectId}_StreakBase", streakTex, false, 1f) : null;
        Color baseColor = BaseColorOf(mainColor, baseStrength);

        // 3. プレハブ
        var root = new GameObject(effectId);
        try
        {
            float s = size;
            float orbY = s * 0.35f;

            // 色の下地（先に描かれる）
            if (useColorBase)
            {
                Color groundColor = baseColor; groundColor.a *= 0.55f;
                BuildRing(root.transform, "GroundBase", glowBaseMat, s * 2.1f, 0f, groundColor);
                BuildRing(root.transform, "GroundRingBase", ringBaseMat, s * 2.0f, 25f, baseColor);
                BuildStreaks(root.transform, "VerticalStreaksBase", streakBaseMat, s, baseColor,
                             streakWidth * 1.4f, streakLength, streakRate * 0.6f);
            }

            // 光（加算）
            BuildAura(root.transform, "OuterAura", haloMat, new Vector3(0, orbY, 0), s * 2.2f, Color.white, 0.35f, 2.4f);
            BuildRing(root.transform, "GroundRing", ring2Mat, s * 2.0f, 25f, mainColor);
            BuildRing(root.transform, "InnerRing", ringMat, s * 1.5f, -40f, mainColor);
            BuildAura(root.transform, "MainOrb", orbMat, new Vector3(0, orbY, 0), s * 1.2f, mainColor, 1f, 1.0f);
            BuildAura(root.transform, "Core", orbMat, new Vector3(0, orbY, 0), s * 0.45f, coreColor, 1f, 0.8f);
            BuildStreaks(root.transform, "VerticalStreaks", streakMat, s, mainColor,
                         streakWidth, streakLength, streakRate);
            BuildSparkles(root.transform, "Sparkles", sparkleMat, new Vector3(0, orbY, 0), s, mainColor);

            AttachFEEffect(root);

            string prefabPath = $"{prefabDir}/{effectId}.prefab";
            PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            AssetDatabase.SaveAssets();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            EditorGUIUtility.PingObject(prefab);
            Selection.activeObject = prefab;
            Debug.Log($"[MagicCircleGenerator] 生成しました：{prefabPath}");
        }
        finally
        {
            DestroyImmediate(root);
        }
    }

    // ================================================================
    // パーティクル
    // ================================================================

    // 光の玉・後光：重ねて出し続けて、ゆっくり脈打つように見せる（カメラの方を向く）
    static void BuildAura(Transform parent, string name, Material mat, Vector3 pos, float sz, Color color, float alpha, float lifetime)
    {
        var ps = NewSystem(parent, name, mat, pos);
        var main = ps.main;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = sz;
        Color c = color; c.a *= alpha;
        main.startColor = c;
        main.maxParticles = 10;

        var emission = ps.emission;
        emission.rateOverTime = 2f / lifetime;   // 常に2枚が重なる

        var shape = ps.shape;
        shape.enabled = false;

        // ふわっと現れて、ふわっと消える（重なって、脈打つように見える）
        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = AlphaGradient(new[] { 0f, 0.5f, 1f }, new[] { 0f, 0.8f, 0f });

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.9f, 1f, 1.1f));
    }

    // 地面の光の輪：地面に寝かせて、ゆっくり回る
    static void BuildRing(Transform parent, string name, Material mat, float sz, float spinDegPerSec, Color color)
    {
        var ps = NewSystem(parent, name, mat, new Vector3(0, 0.02f, 0));
        const float lifetime = 4f;
        var main = ps.main;
        main.startLifetime = lifetime;
        main.startSpeed = 0f;
        main.startSize = sz;
        main.startColor = color;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.maxParticles = 10;

        var emission = ps.emission;
        emission.rateOverTime = 2f / lifetime;

        var shape = ps.shape;
        shape.enabled = false;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = AlphaGradient(new[] { 0f, 0.5f, 1f }, new[] { 0f, 0.8f, 0f });

        var rot = ps.rotationOverLifetime;
        rot.enabled = true;
        rot.z = spinDegPerSec * Mathf.Deg2Rad;

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.HorizontalBillboard;   // 地面に寝かせる
    }

    // のぼる光の筋
    static void BuildStreaks(Transform parent, string name, Material mat, float s, Color mainColor,
                             float width, float length, float rate)
    {
        var ps = NewSystem(parent, name, mat, new Vector3(0, 0.02f, 0));
        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 1.6f);
        main.startSpeed = 0f;
        main.startSize3D = true;
        main.startSizeX = new ParticleSystem.MinMaxCurve(width * 0.7f * s, width * s);
        main.startSizeY = new ParticleSystem.MinMaxCurve(length * 0.6f * s, length * s);
        main.startSizeZ = 1f;
        main.startColor = mainColor;

        var emission = ps.emission;
        emission.rateOverTime = rate;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.6f * s;
        shape.rotation = new Vector3(90f, 0f, 0f);

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.y = new ParticleSystem.MinMaxCurve(0.6f * s, 0.9f * s);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = AlphaGradient(new[] { 0f, 0.25f, 0.7f, 1f }, new[] { 0f, 1f, 0.8f, 0f });

        var r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.VerticalBillboard;
    }

    // きらめき
    static void BuildSparkles(Transform parent, string name, Material mat, Vector3 pos, float s, Color mainColor)
    {
        var ps = NewSystem(parent, name, mat, pos);

        var main = ps.main;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.3f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f * s, 0.12f * s);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f * s, 0.18f * s);
        main.startColor = new ParticleSystem.MinMaxGradient(mainColor, Color.Lerp(mainColor, Color.white, 0.6f));
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 0.25f);

        var emission = ps.emission;
        emission.rateOverTime = 18f;

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.7f * s;

        var vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.x = new ParticleSystem.MinMaxCurve(0f, 0f);
        vel.y = new ParticleSystem.MinMaxCurve(0.05f * s, 0.2f * s);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        var col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = AlphaGradient(new[] { 0f, 0.15f, 0.35f, 0.55f, 0.8f, 1f }, new[] { 0f, 1f, 0.3f, 1f, 0.6f, 0f });

        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.2f), new Keyframe(0.25f, 1f), new Keyframe(1f, 0.3f)));
    }

    // 共通：パーティクルの基本設定（ずっと出し続ける・最初から出ている状態で始まる）
    static ParticleSystem NewSystem(Transform parent, string name, Material mat, Vector3 localPos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;

        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.playOnAwake = true;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;   // プレハブの Scale で全体の大きさを変えられる
        main.maxParticles = 200;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        return ps;
    }

    // 色の下地の色：同じ色合いで、少し濃く・鮮やかにする
    static Color BaseColorOf(Color main, float strength)
    {
        Color.RGBToHSV(main, out float h, out float sat, out float val);
        Color c = Color.HSVToRGB(h, Mathf.Clamp01(sat * 1.15f + 0.1f), Mathf.Clamp01(val * 0.8f));
        c.a = strength;
        return c;
    }

    static Gradient AlphaGradient(float[] times, float[] alphas)
    {
        var keys = new GradientAlphaKey[times.Length];
        for (int i = 0; i < times.Length; i++) keys[i] = new GradientAlphaKey(alphas[i], times[i]);
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, keys);
        return g;
    }

    // ================================================================
    // FEEffect（ほかのエフェクトと同じ形にする）
    // ================================================================
    void AttachFEEffect(GameObject root)
    {
        Type feType = AppDomain.CurrentDomain.GetAssemblies()
            .SelectMany(a => { try { return a.GetTypes(); } catch { return Type.EmptyTypes; } })
            .FirstOrDefault(t => t.Name == "FEEffect" && typeof(Component).IsAssignableFrom(t));

        if (feType == null)
        {
            Debug.Log("[MagicCircleGenerator] FEEffect が見つからないので、パーティクルだけで作りました");
            return;
        }

        var comp = root.AddComponent(feType);
        var so = new SerializedObject(comp);

        // 名前は推測なので、見つかった項目だけ設定する
        SetString(so, effectId, "effectId", "m_EffectId", "_effectId");
        SetString(so, displayName, "displayName", "m_DisplayName", "_displayName");
        SetBool(so, true, "playOnEnable", "m_PlayOnEnable", "_playOnEnable");
        SetBool(so, false, "destroyOnFinish", "m_DestroyOnFinish", "_destroyOnFinish");   // ずっと出し続けるエフェクトなので消さない
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    static void SetString(SerializedObject so, string value, params string[] names)
    {
        foreach (var n in names) { var p = so.FindProperty(n); if (p != null && p.propertyType == SerializedPropertyType.String) { p.stringValue = value; return; } }
    }

    static void SetBool(SerializedObject so, bool value, params string[] names)
    {
        foreach (var n in names) { var p = so.FindProperty(n); if (p != null && p.propertyType == SerializedPropertyType.Boolean) { p.boolValue = value; return; } }
    }

    // ================================================================
    // アセットの書き出し
    // ================================================================
    static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = $"{current}/{parts[i]}";
            if (!AssetDatabase.IsValidFolder(next)) AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    static Texture2D SaveTexture(string dir, string name, int w, int h, Func<float, float, Color> pixel)
    {
        string path = $"{dir}/{name}.png";
        if (!File.Exists(path))
        {
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    px[y * w + x] = pixel((x + 0.5f) / w, (y + 0.5f) / h);
            tex.SetPixels(px);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
        }

        // 取り込み設定
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        importer.textureType = TextureImporterType.Default;
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.sRGBTexture = true;
        importer.SaveAndReimport();

        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // additive = true：加算（光）、false：アルファブレンド（色を塗る下地）
    // intensity：光の強さ（Base Color に掛ける。1 より大きくすると明るくなる）
    static Material SaveMaterial(string dir, string name, Texture2D tex, bool additive, float intensity)
    {
        string path = $"{dir}/{name}.mat";
        var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = mat == null;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (isNew) mat = new Material(shader);
        else mat.shader = shader;

        // 透明
        mat.SetFloat("_Surface", 1f);
        mat.SetOverrideTag("RenderType", "Transparent");
        mat.SetFloat("_ZWrite", 0f);
        mat.SetFloat("_Cull", (float)CullMode.Off);
        mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");

        if (additive)
        {
            // 加算：重なるほど明るく光る
            mat.SetFloat("_Blend", 2f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.One);
            mat.renderQueue = (int)RenderQueue.Transparent + 10;   // 下地より後に描く
        }
        else
        {
            // アルファブレンド：上から色を塗る（明るい背景でも色が見える）
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            mat.renderQueue = (int)RenderQueue.Transparent;        // 先に描く
        }

        mat.SetTexture("_BaseMap", tex);
        Color bc = Color.white * intensity;
        bc.a = 1f;
        mat.SetColor("_BaseColor", bc);

        if (isNew) AssetDatabase.CreateAsset(mat, path);
        else EditorUtility.SetDirty(mat);
        return mat;
    }

    // ================================================================
    // 光の画像の描き方（u, v は 0〜1）
    // ================================================================
    static float R(float u, float v) { float x = u * 2f - 1f, y = v * 2f - 1f; return Mathf.Sqrt(x * x + y * y); }
    static Color W(float a) => new Color(1f, 1f, 1f, Mathf.Clamp01(a));
    static float Sq(float x) => x * x;

    // 光の玉：白い芯 ＋ ふんわりした光
    static Color Orb(float u, float v)
    {
        float r = R(u, v);
        return W(Sq(Mathf.Clamp01(1f - r / 0.25f)) + Mathf.Pow(Mathf.Clamp01(1f - r), 2.5f) * 0.8f);
    }

    // 虹色の後光：内側は透明、ふちの色が 緑→水色→紫→橙
    static Color Halo(float u, float v)
    {
        float r = R(u, v);
        float band = Mathf.Exp(-Sq((r - 0.78f) / 0.16f));
        float fade = Mathf.Clamp01((r - 0.35f) / 0.3f);
        Color c = Color.HSVToRGB(Mathf.Repeat(0.33f + Mathf.Clamp01((r - 0.55f) / 0.45f) * 0.75f, 1f), 0.55f, 1f);
        c.a = Mathf.Clamp01(band * fade) * 0.9f;
        return c;
    }

    // 細い光の輪
    static Color Ring(float u, float v)
    {
        float d = Mathf.Abs(R(u, v) - 0.92f);
        return W(Mathf.Exp(-Sq(d / 0.012f)) + Mathf.Exp(-Sq(d / 0.05f)) * 0.35f);
    }

    // 二重の輪 ＋ 点線
    static Color RingDouble(float u, float v)
    {
        float r = R(u, v);
        float ang = Mathf.Atan2(v - 0.5f, u - 0.5f);
        return W(Mathf.Exp(-Sq((r - 0.92f) / 0.010f))
               + Mathf.Exp(-Sq((r - 0.80f) / 0.008f)) * 0.8f
               + Mathf.Exp(-Sq((r - 0.70f) / 0.012f)) * Mathf.Pow(Mathf.Cos(ang * 48f) * 0.5f + 0.5f, 6f)
               + Mathf.Exp(-Sq((r - 0.85f) / 0.12f)) * 0.18f);
    }

    // 十字のきらめき
    static Color Sparkle(float u, float v)
    {
        float x = (u - 0.5f) * 2f, y = (v - 0.5f) * 2f;
        float r = Mathf.Sqrt(x * x + y * y);
        float rays = Sq(Mathf.Clamp01(1f - Mathf.Abs(x) * 14f)) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(y)), 1.5f)
                   + Sq(Mathf.Clamp01(1f - Mathf.Abs(y) * 14f)) * Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(x)), 1.5f);
        return W(rays + Sq(Mathf.Clamp01(1f - r * 2.5f)));
    }

    // 縦の光の線
    static Color Streak(float u, float v)
    {
        float side = Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(u * 2f - 1f)), 3f);
        float along = Mathf.Pow(Mathf.Sin(Mathf.Clamp01(v) * Mathf.PI), 1.5f);
        return W(side * along);
    }
}
#endif