using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// メニュー (Tools/Stat Stripe FX)
///   1. プレハブを作る            … StatStripe_Up / StatStripe_Down を作る (あれば上書きするか確認)
///   2. 上昇をシーンに置く / 低下をシーンに置く … 調整用に今のシーンに置く
///   3. デモをシーンに作る        … カメラ・床・仮キャラ・ボタンを配置
///   4. 書き出し (.unitypackage)  … 別のプロジェクトに渡す用
/// </summary>
public static class StatStripeFXMenu
{
    const string Menu = "Tools/Stat Stripe FX/";

    /// このパッケージのフォルダ (例: Assets/StatStripeFX)。どこに置いても動くようにスクリプトの場所から探す
    static string Root
    {
        get
        {
            foreach (var guid in AssetDatabase.FindAssets("StatStripeFX t:MonoScript"))
            {
                var p = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
                if (p.EndsWith("/Scripts/StatStripeFX.cs")) return p.Substring(0, p.Length - "/Scripts/StatStripeFX.cs".Length);
            }
            return "Assets/StatStripeFX";
        }
    }

    static string PrefabDir { get { return Root + "/Prefabs"; } }
    static string UpPath { get { return PrefabDir + "/StatStripe_Up.prefab"; } }
    static string DownPath { get { return PrefabDir + "/StatStripe_Down.prefab"; } }

    [MenuItem(Menu + "1. プレハブを作る", false, 1)]
    public static void CreatePrefabs()
    {
        bool exists = AssetDatabase.LoadAssetAtPath<GameObject>(UpPath) != null || AssetDatabase.LoadAssetAtPath<GameObject>(DownPath) != null;
        if (exists && !EditorUtility.DisplayDialog("プレハブを作る",
                "StatStripe_Up / StatStripe_Down はもうあります。\n初期値で上書きしますか？ (調整した数値は消えます)", "上書きする", "やめる"))
            return;
        Directory.CreateDirectory(PrefabDir);
        AssetDatabase.Refresh();
        SavePrefab(true, UpPath);
        SavePrefab(false, DownPath);
        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<GameObject>(UpPath));
        Debug.Log("[StatStripeFX] プレハブを作りました: " + PrefabDir);
    }

    static void EnsurePrefabs()
    {
        Directory.CreateDirectory(PrefabDir);
        AssetDatabase.Refresh();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(UpPath) == null) SavePrefab(true, UpPath);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(DownPath) == null) SavePrefab(false, DownPath);
        AssetDatabase.SaveAssets();
    }

    static void SavePrefab(bool up, string path)
    {
        var go = new GameObject(Path.GetFileNameWithoutExtension(path));
        var fx = go.AddComponent<StatStripeFX>();
        fx.ApplyPreset(up);
        fx.FindShaders();
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
    }

    [MenuItem(Menu + "2. 上昇をシーンに置く (調整用)", false, 20)]
    public static void PlaceUp() { Place(UpPath); }

    [MenuItem(Menu + "2. 低下をシーンに置く (調整用)", false, 21)]
    public static void PlaceDown() { Place(DownPath); }

    static void Place(string path)
    {
        EnsurePrefabs();
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        var sel = Selection.activeTransform;
        go.transform.position = sel != null ? sel.position : Vector3.zero;
        Undo.RegisterCreatedObjectUndo(go, "Place StatStripeFX");
        Selection.activeGameObject = go;
        Debug.Log("[StatStripeFX] 置きました。Inspector の「▶ プレビュー」で確認できます。調整したら Inspector 上の Overrides → Apply All でプレハブに保存");
    }

    [MenuItem(Menu + "3. デモをシーンに作る", false, 40)]
    public static void SetupDemo()
    {
        EnsurePrefabs();

        var cam = Camera.main;
        if (cam == null)
        {
            var cgo = new GameObject("Main Camera");
            cgo.tag = "MainCamera";
            cam = cgo.AddComponent<Camera>();
            Undo.RegisterCreatedObjectUndo(cgo, "StatStripeFX Demo");
        }
        Undo.RecordObject(cam.transform, "StatStripeFX Demo");
        Undo.RecordObject(cam, "StatStripeFX Demo");
        cam.transform.position = new Vector3(0f, 1.6f, -4.2f);
        cam.transform.LookAt(new Vector3(0f, 1.1f, 0f));
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.16f, 0.18f, 0.24f);
        cam.allowHDR = true;

        if (Object.FindObjectOfType<Light>() == null)
        {
            var lgo = new GameObject("Directional Light");
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Directional;
            lgo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            Undo.RegisterCreatedObjectUndo(lgo, "StatStripeFX Demo");
        }
        if (GameObject.Find("StatStripe_Ground") == null)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Plane);
            g.name = "StatStripe_Ground";
            Undo.RegisterCreatedObjectUndo(g, "StatStripeFX Demo");
        }
        var chara = GameObject.Find("StatStripe_Character");
        if (chara == null)
        {
            chara = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            chara.name = "StatStripe_Character";
            chara.transform.position = new Vector3(0f, 1f, 0f);
            Undo.RegisterCreatedObjectUndo(chara, "StatStripeFX Demo");
        }
        // 足元 (カプセルの中心は高さ 1m なので、その 1m 下)
        var feet = chara.transform.Find("Feet");
        if (feet == null)
        {
            var f = new GameObject("Feet");
            f.transform.SetParent(chara.transform, false);
            f.transform.localPosition = new Vector3(0f, -1f, 0f);
            Undo.RegisterCreatedObjectUndo(f, "StatStripeFX Demo");
            feet = f.transform;
        }

        var demoGo = GameObject.Find("StatStripe_Demo");
        if (demoGo == null)
        {
            demoGo = new GameObject("StatStripe_Demo");
            Undo.RegisterCreatedObjectUndo(demoGo, "StatStripeFX Demo");
        }
        var demo = demoGo.GetComponent<StatStripeDemo>();
        if (demo == null) demo = Undo.AddComponent<StatStripeDemo>(demoGo);
        Undo.RecordObject(demo, "StatStripeFX Demo");
        demo.prefabUp = AssetDatabase.LoadAssetAtPath<StatStripeFX>(UpPath);
        demo.prefabDown = AssetDatabase.LoadAssetAtPath<StatStripeFX>(DownPath);
        demo.target = feet;
        demo.tintTargets = new[] { chara.GetComponent<Renderer>() };
        EditorUtility.SetDirty(demo);

        EditorSceneManager.MarkSceneDirty(demoGo.scene);
        Selection.activeGameObject = demoGo;
        Debug.Log("[StatStripeFX] デモを作りました。再生 → 左上のボタン、または U / D キー");
    }

    [MenuItem(Menu + "4. 書き出し (.unitypackage)", false, 60)]
    public static void Export()
    {
        EnsurePrefabs();
        Directory.CreateDirectory("StatStripeFX_Export");
        const string outPath = "StatStripeFX_Export/StatStripeFX.unitypackage";
        AssetDatabase.ExportPackage(Root, outPath, ExportPackageOptions.Recurse);
        var full = Path.GetFullPath("StatStripeFX_Export");
        Debug.Log("[StatStripeFX] 書き出しました: " + full);
        EditorUtility.RevealInFinder(full);
    }
}
