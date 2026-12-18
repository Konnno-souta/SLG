#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// ユニットに武器を持たせる設定をまとめて行うエディタ拡張と、UnitWeaponHolder のインスペクター。
/// メニュー: Tools > SLG > ユニットに武器を持たせる設定をする
///  1) Assets/Konno/Weapon/WeaponSet.asset(クラス → 武器の表)を作る(あれば使う)
///  2) 武器のプレハブ(Weapon_Sword など)を名前で探して、表の空いている所に入れる
///  3) UnitView の付いたユニットのプレハブ(UnitBase)に UnitWeaponHolder を付けて、表をつなぐ
/// このファイルは「Editor」という名前のフォルダの中に置くこと。
/// </summary>
public static class UnitWeaponSetup
{
    public const string SetPath = "Assets/Konno/Weapon/WeaponSet.asset";

    // クラスの種類 → (右手, 左手) の武器のプレハブ名
    private static readonly Dictionary<string, (string right, string left)> DefaultWeapons =
        new Dictionary<string, (string, string)>
        {
            { "Braver", ("Weapon_Sword", null) },
            { "Trident", ("Weapon_Lance", null) },
            { "Spartan", (null, null) },                       // 篭手はまだ無い
            { "Phalanx", ("Weapon_Lance", "Weapon_Shield") },
            { "Cavalier", ("Weapon_Sword", "Weapon_Shield") },
            { "Artemis", (null, "Weapon_Bow") },
            { "Light Sorcerer", ("Weapon_MagicStaff", null) },
            { "Dark Wizard", (null, "Weapon_Grimoire") },
        };

    // 武器の長さの目安(m。身長 1.7m くらいのキャラが持つ想定)。初めて表に入れるときだけ、この長さになるよう大きさを合わせる
    private static readonly Dictionary<string, float> DefaultLength = new Dictionary<string, float>
    {
        { "Weapon_Sword", 1.0f },
        { "Weapon_Lance", 2.0f },
        { "Weapon_Axe", 1.1f },
        { "Weapon_Shield", 0.75f },
        { "Weapon_MagicStaff", 1.5f },
        { "Weapon_Grimoire", 0.3f },
        { "Weapon_Bow", 1.3f },
    };

    [MenuItem("Tools/SLG/ユニットに武器を持たせる設定をする")]
    public static void Setup()
    {
        // 1) 表
        WeaponSet set = AssetDatabase.LoadAssetAtPath<WeaponSet>(SetPath);
        if (set == null)
        {
            EnsureFolder(Path.GetDirectoryName(SetPath).Replace('\\', '/'));
            set = ScriptableObject.CreateInstance<WeaponSet>();
            set.EditorResetTable();
            AssetDatabase.CreateAsset(set, SetPath);
        }

        // 2) 武器のプレハブを名前で探して、空いている所に入れる
        int filled = 0;
        var missing = new SortedSet<string>();
        Undo.RecordObject(set, "武器セットの自動設定");
        foreach (WeaponSet.Entry e in set.Entries)
        {
            if (e == null || !DefaultWeapons.TryGetValue(e.rangeType?.Trim() ?? "", out var w)) continue;
            filled += Fill(e.rightHand, w.right, missing);
            filled += Fill(e.leftHand, w.left, missing);
        }
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();

        // 3) ユニットのプレハブに UnitWeaponHolder を付ける
        int units = 0;
        foreach (string g in AssetDatabase.FindAssets("t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(g);
            if (!path.StartsWith("Assets/")) continue;
            GameObject asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null || asset.GetComponent<UnitView>() == null) continue;
            GameObject root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                UnitWeaponHolder h = root.GetComponent<UnitWeaponHolder>();
                if (h == null) h = root.AddComponent<UnitWeaponHolder>();
                if (h.WeaponSet == null) h.EditorSetup(set);
                PrefabUtility.SaveAsPrefabAsset(root, path);
                units++;
                Debug.Log($"ユニットに武器ホルダーを付けました: {path}", asset);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        string msg = $"武器セット: {SetPath}\n武器を入れた欄: {filled} / 武器ホルダーを付けたユニット: {units}";
        if (missing.Count > 0)
            msg += "\n\n見つからなかった武器のプレハブ:\n  " + string.Join("\n  ", missing) +
                   "\n(Tripo の FBX を Assets/Konno/Model/Props/Weapons/ に入れて、Tools > SLG > Meshyモデルを一括でプレハブにする を実行してから、もう一度このメニューを実行してください)";
        if (units == 0) msg += "\n\nUnitView の付いたプレハブが見つかりませんでした。";
        Debug.Log("ユニットに武器を持たせる設定: " + msg.Replace("\n", " "));
        EditorUtility.DisplayDialog("ユニットに武器を持たせる設定", msg, "OK");
        Selection.activeObject = set;
    }

    public const string DebugScenePath = "Assets/Konno/Scene/WeaponDebug.unity";

    /// <summary>
    /// デバッグ用シーン(Konno のステージに、武器を持った仮のキャラを全クラス分並べ、持ち方を画面で調整する)を作る。
    /// </summary>
    [MenuItem("Tools/SLG/武器のデバッグシーンを作る")]
    public static void CreateDebugScene()
    {
        if (File.Exists(DebugScenePath) &&
            !EditorUtility.DisplayDialog("武器のデバッグシーン", $"{DebugScenePath} はもうあります。作り直しますか?\n(作り直さない場合は、そのシーンを開きます)", "作り直す", "開く"))
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorSceneManager.OpenScene(DebugScenePath);
            return;
        }
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

        WeaponSet set = AssetDatabase.LoadAssetAtPath<WeaponSet>(SetPath);
        if (set == null)
        {
            Setup();
            set = AssetDatabase.LoadAssetAtPath<WeaponSet>(SetPath);
        }

        // ステージ: 城(3D10)があればそれ、無ければ Resources/Stages の最初のもの
        string stage = "";
        var stages = new List<string>();
        foreach (GameObject g in Resources.LoadAll<GameObject>("Stages")) stages.Add(g.name);
        stages.Sort();
        if (stages.Contains("3D10")) stage = "3D10";
        else if (stages.Count > 0) stage = stages[0];

        var scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
        GameObject go = new GameObject("WeaponDebugStage");
        go.AddComponent<WeaponDebugStage>().EditorSetup(set, stage);
        EnsureFolder(Path.GetDirectoryName(DebugScenePath).Replace('\\', '/'));
        EditorSceneManager.SaveScene(scene, DebugScenePath);
        Selection.activeGameObject = go;
        Debug.Log($"武器のデバッグシーンを作りました: {DebugScenePath}(ステージ={stage})。再生すると仮のキャラが並びます。", go);
    }

    private static int Fill(WeaponSet.Grip grip, string prefabName, SortedSet<string> missing)
    {
        if (grip == null || string.IsNullOrEmpty(prefabName) || grip.prefab != null) return 0;
        foreach (string g in AssetDatabase.FindAssets($"{prefabName} t:Prefab"))
        {
            string p = AssetDatabase.GUIDToAssetPath(g);
            if (Path.GetFileNameWithoutExtension(p) != prefabName) continue;
            grip.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(p);
            grip.scale = 1f;
            float size = MeasureLongest(grip.prefab);
            if (size > 0.0001f && DefaultLength.TryGetValue(prefabName, out float len)) grip.scale = len / size;
            return 1;
        }
        missing.Add(prefabName);
        return 0;
    }

    // プレハブを一時的に置いて、いちばん長い辺の長さを測る
    private static float MeasureLongest(GameObject prefab)
    {
        GameObject tmp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        try
        {
            Renderer[] rs = tmp.GetComponentsInChildren<Renderer>(true);
            if (rs.Length == 0) return 0f;
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            return Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
        }
        finally
        {
            Object.DestroyImmediate(tmp);
        }
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }
}

[CustomEditor(typeof(UnitWeaponHolder))]
public sealed class UnitWeaponHolderEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var h = (UnitWeaponHolder)target;

        // プレビューする種類を表から選ぶ
        if (h.WeaponSet != null && h.WeaponSet.Entries.Count > 0)
        {
            var names = new List<string>();
            foreach (WeaponSet.Entry e in h.WeaponSet.Entries) names.Add(e?.rangeType ?? "");
            SerializedProperty prop = serializedObject.FindProperty("previewRangeType");
            int idx = Mathf.Max(0, names.IndexOf(prop.stringValue));
            int ni = EditorGUILayout.Popup("確認する種類(一覧から選ぶ)", idx, names.ToArray());
            if (ni != idx || names.IndexOf(prop.stringValue) < 0)
            {
                prop.stringValue = names[ni];
                serializedObject.ApplyModifiedProperties();
                if (!Application.isPlaying && (h.RightWeapon != null || h.LeftWeapon != null)) h.EditorPreview(true);
            }
        }

        EditorGUILayout.Space();
        if (Application.isPlaying)
        {
            EditorGUILayout.LabelField("今のクラスの種類", string.IsNullOrEmpty(h.CurrentRangeType) ? "(なし)" : h.CurrentRangeType);
            EditorGUILayout.HelpBox(
                "ヒエラルキーで Weapon_R_〜 / Weapon_L_〜 を選んで、位置・向き・大きさを合わせてから下のボタンを押すと、" +
                "その持ち方が武器セットに保存されます(再生を止めても残ります)。", MessageType.Info);
        }
        else
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("プレビューを出す")) h.EditorPreview(true);
                if (GUILayout.Button("プレビューを消す")) h.EditorClearPreview();
            }
            EditorGUILayout.HelpBox(
                "プレビューの武器はシーンやプレハブには保存されません。動かしてから下のボタンで持ち方を保存できます。",
                MessageType.None);
        }

        using (new EditorGUI.DisabledScope(h.WeaponSet == null || (h.RightWeapon == null && h.LeftWeapon == null)))
        {
            if (GUILayout.Button("今の持ち方を武器セットに保存", GUILayout.Height(26)))
            {
                int n = h.EditorSaveGrips();
                AssetDatabase.SaveAssets();
                Debug.Log($"武器の持ち方を保存しました({h.CurrentRangeType}: {n}本)", h.WeaponSet);
            }
        }
    }

}

/// <summary>再生を始める前に、エディタのプレビュー武器を片付ける。</summary>
[InitializeOnLoad]
internal static class UnitWeaponPreviewCleaner
{
    static UnitWeaponPreviewCleaner()
    {
        EditorApplication.playModeStateChanged += s =>
        {
            if (s != PlayModeStateChange.ExitingEditMode) return;
            foreach (UnitWeaponHolder h in Object.FindObjectsByType<UnitWeaponHolder>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                h.EditorClearPreview();
        };
    }
}
#endif
