using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class ClassChangeEffectGenerator
{
    private const string Menu =
        "Tools/Class Change Effects/";

    private const string Root =
        "Assets/FEEffects/Generated/ClassChange";

    private const string MatDir =
        Root + "/Materials";

    private const string PrefabDir =
        Root + "/Prefabs";

    private const string LightPath =
        PrefabDir + "/CLASS_CHANGE_LIGHT.prefab";

    private const string DarkPath =
        PrefabDir + "/CLASS_CHANGE_DARK.prefab";

    // ========================================
    // メニュー
    // ========================================

    [MenuItem(Menu + "1. Generate Prefabs")]
    public static void GeneratePrefabs()
    {
        bool exists =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                LightPath) != null ||
            AssetDatabase.LoadAssetAtPath<GameObject>(
                DarkPath) != null;

        if (exists &&
            !EditorUtility.DisplayDialog(
                "クラスチェンジエフェクト",
                "既存のPrefabとMaterialを初期設定で上書きしますか？",
                "上書き",
                "キャンセル"))
        {
            return;
        }

        Generate();
    }

    [MenuItem(Menu + "2. Preview Light")]
    private static void PreviewLight()
    {
        PlacePreview(LightPath);
    }

    [MenuItem(Menu + "3. Preview Dark")]
    private static void PreviewDark()
    {
        PlacePreview(DarkPath);
    }

    // ========================================
    // Prefab生成
    // ========================================

    private static void Generate()
    {
        Shader columnShader =
            Shader.Find("FE/Column");

        Shader particleShader =
            Shader.Find("FE/Particle");

        if (columnShader == null ||
            particleShader == null)
        {
            Debug.LogError(
                "FE/Column または FE/Particle が見つかりません。");

            return;
        }

        Directory.CreateDirectory(MatDir);
        Directory.CreateDirectory(PrefabDir);

        AssetDatabase.Refresh();

        BuildEffect(
            false,
            columnShader,
            particleShader,
            LightPath
        );

        BuildEffect(
            true,
            columnShader,
            particleShader,
            DarkPath
        );

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        EditorGUIUtility.PingObject(
            AssetDatabase.LoadAssetAtPath<GameObject>(
                LightPath)
        );

        Debug.Log(
            "【ClassChangeFX】朝・夜エフェクトを生成しました。");
    }

    // ========================================
    // エフェクト本体
    // ========================================

    private static void BuildEffect(
        bool dark,
        Shader columnShader,
        Shader particleShader,
        string path)
    {
        string effectName =
            dark
                ? "CLASS_CHANGE_DARK"
                : "CLASS_CHANGE_LIGHT";

        GameObject root =
            new GameObject(effectName);

        root.SetActive(false);

        try
        {
            FEEffect fx =
                root.AddComponent<FEEffect>();

            fx.effectId = effectName;

            fx.displayName =
                dark
                    ? "夜のクラスチェンジ"
                    : "朝のクラスチェンジ";

            fx.lifetime = 1.65f;
            fx.playOnEnable = true;
            fx.destroyOnFinish = true;
            fx.playbackSpeed = 1f;

            // 同時に複数体が変身しても
            // カメラ振動やヒットストップを発生させない。
            fx.shakeAmplitude = 0f;
            fx.hitStopDuration = 0f;

            // =================================
            // 色設定
            // =================================

            Color core = dark
                ? new Color(0.015f, 0.005f, 0.025f)
                : new Color(1.4f, 1.4f, 1.2f);

            Color main = dark
                ? new Color(0.08f, 0.015f, 0.15f)
                : new Color(1.3f, 0.95f, 0.45f);

            Color edge = dark
                ? new Color(0.75f, 0.18f, 1.3f)
                : new Color(1.2f, 0.8f, 0.22f);

            Color glow = dark
                ? new Color(1.15f, 0.25f, 1.5f, 0.8f)
                : new Color(1.5f, 1.2f, 0.65f, 0.8f);

            // =================================
            // Material生成
            // =================================

            Material beamMat = CreateMaterial(
                columnShader,
                effectName + "_Beam",
                core, main, edge, glow,
                false,
                1.6f
            );

            beamMat.SetFloat("_Fill", 1.1f);
            beamMat.SetFloat("_FillSoft", 0.08f);
            beamMat.SetFloat("_NoiseAmt", 0.65f);
            beamMat.SetFloat("_EdgeNoise", 0.3f);
            beamMat.SetFloat("_BottomSoft", 0.08f);
            beamMat.SetFloat("_TopSoft", 0.2f);
            beamMat.SetFloat("_Twist", dark ? 1.8f : 0.35f);
            beamMat.SetFloat("_SpokeCount", 8f);
            beamMat.SetFloat("_SpokeAmt", 0.3f);

            beamMat.SetVector(
                "_NoiseScale",
                new Vector4(7f, 2f, 3f, 0f)
            );

            Material auraMat = CreateMaterial(
                columnShader,
                effectName + "_Aura",
                Color.white,
                edge,
                edge,
                glow,
                true,
                1.3f
            );

            auraMat.SetFloat("_Fill", 1.1f);
            auraMat.SetFloat("_BottomSoft", 0.25f);
            auraMat.SetFloat("_TopSoft", 0.3f);
            auraMat.SetFloat("_Fresnel", 0.8f);
            auraMat.SetFloat("_NoiseAmt", 0.55f);

            Material ringMat = CreateMaterial(
                columnShader,
                effectName + "_Ring",
                Color.white,
                edge,
                edge,
                glow,
                true,
                1.8f
            );

            ringMat.SetFloat("_Fill", 1.1f);
            ringMat.SetFloat("_SpokeCount", 16f);
            ringMat.SetFloat("_SpokeAmt", 0.65f);
            ringMat.SetFloat("_NoiseAmt", 0.25f);

            Material streakMat = CreateMaterial(
                particleShader,
                effectName + "_Streak",
                core, main, edge, glow,
                !dark,
                1.6f
            );

            streakMat.SetFloat("_Shape", 1f);

            Material sparkleMat = CreateMaterial(
                particleShader,
                effectName + "_Sparkle",
                Color.white,
                edge,
                edge,
                glow,
                true,
                2f
            );

            sparkleMat.SetFloat("_Shape", 5f);

            // Materialを永続化する。
            beamMat = SaveMaterial(beamMat);
            auraMat = SaveMaterial(auraMat);
            ringMat = SaveMaterial(ringMat);
            streakMat = SaveMaterial(streakMat);
            sparkleMat = SaveMaterial(sparkleMat);

            // =================================
            // メインの光柱
            // =================================

            CreateBeam(
                root.transform,
                "MainBeam",
                beamMat,
                dark,
                0.10f,
                1.05f,
                0.40f,
                0.60f,
                3.4f
            );

            // 光柱の外側に発光を重ねる。
            CreateBeam(
                root.transform,
                "OuterAura",
                auraMat,
                dark,
                0.15f,
                1.0f,
                0.55f,
                0.78f,
                3.4f
            );

            // =================================
            // 足元の魔法陣
            // =================================

            CreateRing(
                root.transform,
                "GroundRing",
                ringMat,
                0f,
                1.2f,
                0.43f,
                0.65f,
                dark ? -95f : 65f,
                false
            );

            CreateRing(
                root.transform,
                "InnerRing",
                ringMat,
                0.08f,
                1.15f,
                0.25f,
                0.38f,
                dark ? 100f : -75f,
                false
            );

            // 切り替え成立時の波紋。
            CreateRing(
                root.transform,
                "ImpactRing",
                ringMat,
                0.45f,
                0.65f,
                0.38f,
                0.47f,
                0f,
                true
            );

            // =================================
            // 上下に流れる光・闇の粒子
            // =================================

            CreateStreaks(
                root.transform,
                streakMat,
                dark
            );

            // 細かい光の粒子。
            CreateSparkles(
                root.transform,
                sparkleMat,
                dark
            );

            root.SetActive(true);

            PrefabUtility.SaveAsPrefabAsset(
                root,
                path
            );
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ========================================
    // 光柱
    // ========================================

    private static void CreateBeam(
        Transform parent,
        string objectName,
        Material material,
        bool dark,
        float delay,
        float duration,
        float bottomRadius,
        float topRadius,
        float height)
    {
        GameObject go =
            new GameObject(objectName);

        go.transform.SetParent(
            parent,
            false
        );

        if (dark)
        {
            // 夜：足元を始点として上に伸ばす。
            go.transform.localPosition =
                Vector3.zero;

            go.transform.localRotation =
                Quaternion.identity;
        }
        else
        {
            // 朝：上空を始点として下に伸ばす。
            go.transform.localPosition =
                Vector3.up * height;

            go.transform.localRotation =
                Quaternion.Euler(0f, 0f, 180f);
        }

        FEMeshPart part =
            go.AddComponent<FEMeshPart>();

        part.kind =
            FEMeshPart.Kind.Tube;

        part.bottomRadius = bottomRadius;
        part.topRadius = topRadius;
        part.height = height;

        part.segments = 48;

        part.delay = delay;
        part.duration = duration;

        // 光柱の太さ。
        part.scaleX = new AnimationCurve(
            new Keyframe(0f, 0.35f),
            new Keyframe(0.20f, 1f),
            new Keyframe(0.5f, 1.15f),
            new Keyframe(0.8f, 0.9f),
            new Keyframe(1f, 0.1f)
        );

        part.scaleZ =
            part.scaleX;

        // 縦方向に伸びる動き。
        part.scaleY = new AnimationCurve(
            new Keyframe(0f, 0.02f),
            new Keyframe(0.28f, 1f),
            new Keyframe(0.8f, 1f),
            new Keyframe(1f, 1f)
        );

        part.spinSpeed =
            dark ? -120f : 35f;

        part.spinAxis =
            Vector3.up;

        part.tracks.Add(
            new FEMeshPart.FloatTrack
            {
                property = "_Dissolve",

                curve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(0.65f, 0f),
                    new Keyframe(1f, 1f)
                )
            }
        );

        SetupRenderer(
            go.GetComponent<MeshRenderer>(),
            material
        );
    }

    // ========================================
    // 足元リング
    // ========================================

    private static void CreateRing(
        Transform parent,
        string objectName,
        Material material,
        float delay,
        float duration,
        float innerRadius,
        float outerRadius,
        float spin,
        bool expand)
    {
        GameObject go =
            new GameObject(objectName);

        go.transform.SetParent(
            parent,
            false
        );

        go.transform.localPosition =
            new Vector3(
                0f,
                expand ? 0.055f : 0.035f,
                0f
            );

        FEMeshPart part =
            go.AddComponent<FEMeshPart>();

        part.kind =
            FEMeshPart.Kind.Ring;

        part.innerRadius = innerRadius;
        part.outerRadius = outerRadius;

        part.segments = 64;

        part.delay = delay;
        part.duration = duration;

        part.spinSpeed = spin;

        if (expand)
        {
            part.scaleX =
                AnimationCurve.EaseInOut(
                    0f, 0.3f,
                    1f, 1.9f
                );
        }
        else
        {
            part.scaleX =
                new AnimationCurve(
                    new Keyframe(0f, 0.05f),
                    new Keyframe(0.2f, 1f),
                    new Keyframe(0.8f, 1f),
                    new Keyframe(1f, 1.1f)
                );
        }

        part.scaleZ = part.scaleX;

        part.tracks.Add(
            new FEMeshPart.FloatTrack
            {
                property = "_Dissolve",

                curve = new AnimationCurve(
                    new Keyframe(0f, 0f),
                    new Keyframe(
                        expand ? 0.2f : 0.7f,
                        0f
                    ),
                    new Keyframe(1f, 1f)
                )
            }
        );

        SetupRenderer(
            go.GetComponent<MeshRenderer>(),
            material
        );
    }

    // ========================================
    // 光・闇の流線
    // ========================================

    private static void CreateStreaks(
        Transform parent,
        Material material,
        bool dark)
    {
        ParticleSystem ps =
            CreateParticleSystem(
                parent,
                "VerticalStreaks",
                material,
                dark
                    ? new Vector3(0f, 0.1f, 0f)
                    : new Vector3(0f, 3.1f, 0f),
                dark,
                0.08f,
                0.45f
            );

        var main = ps.main;

        main.startLifetime =
            new ParticleSystem.MinMaxCurve(
                0.45f,
                0.7f
            );

        main.startSpeed =
            new ParticleSystem.MinMaxCurve(
                2.6f,
                4f
            );

        main.startSize =
            new ParticleSystem.MinMaxCurve(
                0.10f,
                0.22f
            );

        var shape = ps.shape;

        shape.enabled = true;

        shape.shapeType =
            ParticleSystemShapeType.Cone;

        shape.radius = 0.5f;
        shape.angle = 5f;

        var emission = ps.emission;

        emission.rateOverTime = 38f;

        emission.SetBursts(
            new[]
            {
                new ParticleSystem.Burst(
                    0f,
                    (short)16
                )
            }
        );

        SetParticleFade(ps, 0.65f);

        ParticleSystemRenderer renderer =
            ps.GetComponent<ParticleSystemRenderer>();

        renderer.renderMode =
            ParticleSystemRenderMode.Stretch;

        renderer.lengthScale = 3.2f;
        renderer.velocityScale = 0.12f;
    }

    // ========================================
    // 光の粒子
    // ========================================

    private static void CreateSparkles(
        Transform parent,
        Material material,
        bool dark)
    {
        ParticleSystem ps =
            CreateParticleSystem(
                parent,
                "Sparkles",
                material,
                new Vector3(
                    0f,
                    dark ? 0.15f : 2.8f,
                    0f
                ),
                dark,
                0.25f,
                0.4f
            );

        var main = ps.main;

        main.startLifetime =
            new ParticleSystem.MinMaxCurve(
                0.45f,
                0.8f
            );

        main.startSpeed =
            new ParticleSystem.MinMaxCurve(
                1.2f,
                2.8f
            );

        main.startSize =
            new ParticleSystem.MinMaxCurve(
                0.06f,
                0.14f
            );

        var shape = ps.shape;

        shape.enabled = true;

        shape.shapeType =
            ParticleSystemShapeType.Cone;

        shape.radius = 0.4f;
        shape.angle = 18f;

        var emission = ps.emission;

        emission.rateOverTime = 22f;

        emission.SetBursts(
            new[]
            {
                new ParticleSystem.Burst(
                    0f,
                    (short)12
                )
            }
        );

        SetParticleFade(ps, 0.45f);

        var size = ps.sizeOverLifetime;

        size.enabled = true;

        size.size =
            new ParticleSystem.MinMaxCurve(
                1f,
                new AnimationCurve(
                    new Keyframe(0f, 0.1f),
                    new Keyframe(0.2f, 1f),
                    new Keyframe(0.6f, 0.8f),
                    new Keyframe(1f, 0f)
                )
            );
    }

    // ========================================
    // ParticleSystem共通生成
    // ========================================

    private static ParticleSystem CreateParticleSystem(
        Transform parent,
        string objectName,
        Material material,
        Vector3 position,
        bool upward,
        float delay,
        float duration)
    {
        GameObject go =
            new GameObject(objectName);

        go.transform.SetParent(
            parent,
            false
        );

        go.transform.localPosition =
            position;

        // ParticleSystemの+Z方向を
        // 上向き・下向きに変更する。
        go.transform.localRotation =
            Quaternion.Euler(
                upward ? -90f : 90f,
                0f,
                0f
            );

        ParticleSystem ps =
            go.AddComponent<ParticleSystem>();

        ps.Stop(
            true,
            ParticleSystemStopBehavior
                .StopEmittingAndClear
        );

        var main = ps.main;

        main.loop = false;
        main.playOnAwake = false;
        main.duration = duration;
        main.startDelay = delay;

        main.simulationSpace =
            ParticleSystemSimulationSpace.Local;

        main.scalingMode =
            ParticleSystemScalingMode.Hierarchy;

        main.startColor = Color.white;

        main.maxParticles = 100;

        var emission = ps.emission;

        emission.enabled = true;
        emission.rateOverTime = 0f;

        ParticleSystemRenderer renderer =
            ps.GetComponent<ParticleSystemRenderer>();

        renderer.renderMode =
            ParticleSystemRenderMode.Billboard;

        renderer.sharedMaterial = material;

        renderer.shadowCastingMode =
            ShadowCastingMode.Off;

        renderer.receiveShadows = false;

        return ps;
    }

    // ========================================
    // 粒子のフェード
    // ========================================

    private static void SetParticleFade(
        ParticleSystem ps,
        float hold)
    {
        Gradient gradient =
            new Gradient();

        gradient.SetKeys(
            new[]
            {
                new GradientColorKey(
                    Color.white, 0f),

                new GradientColorKey(
                    Color.white, 1f)
            },

            new[]
            {
                new GradientAlphaKey(
                    0f, 0f),

                new GradientAlphaKey(
                    1f, 0.12f),

                new GradientAlphaKey(
                    1f, hold),

                new GradientAlphaKey(
                    0f, 1f)
            }
        );

        var color =
            ps.colorOverLifetime;

        color.enabled = true;

        color.color =
            new ParticleSystem.MinMaxGradient(
                gradient
            );
    }

    // ========================================
    // Material生成
    // ========================================

    private static Material CreateMaterial(
        Shader shader,
        string materialName,
        Color core,
        Color main,
        Color edge,
        Color glow,
        bool additive,
        float intensity)
    {
        Material material =
            new Material(shader);

        material.name = materialName;

        material.SetColor(
            "_CoreColor", core);

        material.SetColor(
            "_MainColor", main);

        material.SetColor(
            "_MainColor2",
            Color.Lerp(main, core, 0.45f));

        material.SetColor(
            "_OutlineColor", edge);

        material.SetColor(
            "_GlowColor", glow);

        material.SetFloat(
            "_CoreTh", 0.65f);

        material.SetFloat(
            "_MainTh", 0.35f);

        material.SetFloat(
            "_OutlineTh", 0.12f);

        material.SetFloat(
            "_Intensity", intensity);

        // 黒色を表示するため、
        // 夜の本体には通常の透明合成を使う。
        material.SetFloat(
            "_Additive",
            additive ? 1f : 0f
        );

        material.SetFloat(
            "_Dissolve", 0f);

        return material;
    }

    // ========================================
    // Material保存
    // ========================================

    private static Material SaveMaterial(
        Material material)
    {
        string path =
            MatDir + "/" +
            material.name + ".mat";

        Material existing =
            AssetDatabase.LoadAssetAtPath<Material>(
                path
            );

        if (existing != null)
        {
            EditorUtility.CopySerialized(
                material,
                existing
            );

            EditorUtility.SetDirty(existing);

            Object.DestroyImmediate(material);

            return existing;
        }

        AssetDatabase.CreateAsset(
            material,
            path
        );

        return material;
    }

    // ========================================
    // Renderer設定
    // ========================================

    private static void SetupRenderer(
        MeshRenderer renderer,
        Material material)
    {
        renderer.sharedMaterial =
            material;

        renderer.shadowCastingMode =
            ShadowCastingMode.Off;

        renderer.receiveShadows =
            false;
    }

    // ========================================
    // プレビュー用配置
    // ========================================

    private static void PlacePreview(
        string prefabPath)
    {
        GameObject prefab =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                prefabPath
            );

        if (prefab == null)
        {
            Debug.LogWarning(
                "先にGenerate Prefabsを実行してください。");

            return;
        }

        Transform selected =
            Selection.activeTransform;

        Vector3 position =
            selected != null
                ? selected.position
                : Vector3.zero;

        GameObject instance =
            PrefabUtility.InstantiatePrefab(
                prefab
            ) as GameObject;

        if (instance == null)
        {
            return;
        }

        instance.transform.position =
            position;

        Undo.RegisterCreatedObjectUndo(
            instance,
            "Preview Class Change FX"
        );

        Selection.activeGameObject =
            instance;

        Debug.Log(
            "プレビューを配置しました。" +
            "Playモードで再生してください。");
    }
}