using System.IO;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

/// <summary>
/// 城・フィールドのジェネレーターから「ステージ別のプレハブ(例 3D10_Stage6)」に保存するための補助。
/// 保存先にすでにあるプレハブから StageTileMapApplier と StageAutoSetup を引き継ぐので、
/// 見た目だけを作り直しても壁・障害物やユニットの設定は消えない。
/// </summary>
public static class StageVariantSave
{
    public static readonly string[] Targets = { "共通(ベース)", "6", "61", "7", "8", "9" };

    public static string PathFor(string rootName, string stage)
    {
        string name = string.IsNullOrEmpty(stage) || stage == Targets[0] ? rootName : $"{rootName}_Stage{stage}";
        return $"Assets/Resources/Stages/{name}.prefab";
    }

    /// <summary>ステージ別プレハブに保存する。true=保存した</summary>
    public static bool Save(GameObject root, string rootName, string stage, string title)
    {
        string path = PathFor(rootName, stage);
        GameObject old = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (old == null)
        {
            EditorUtility.DisplayDialog(title,
                $"{path} がまだありません。\n先に「共通(ベース)」で保存してから、Tools > SLG > ステージ別のプレハブを作る で作ってください。", "OK");
            return false;
        }
        if (!EditorUtility.DisplayDialog(title, $"{path} の見た目を、いまのシーンの内容で上書きしますか?\n(壁・障害物・ユニットの設定はそのまま引き継ぎます)", "上書き", "やめる"))
            return false;

        GameObject clone = Object.Instantiate(root);
        clone.name = Path.GetFileNameWithoutExtension(path);
        try
        {
            CopyIfAny<StageTileMapApplier>(old, clone);
            CopyIfAny<StageAutoSetup>(old, clone);
            PrefabUtility.SaveAsPrefabAsset(clone, path);
        }
        finally
        {
            Object.DestroyImmediate(clone);
        }
        Debug.Log($"{title}: ステージ別プレハブに保存しました {path}");
        return true;
    }

    private static void CopyIfAny<T>(GameObject from, GameObject to) where T : Component
    {
        T src = from.GetComponent<T>();
        if (src == null) return;
        T dst = to.GetComponent<T>();
        if (dst != null) Object.DestroyImmediate(dst);
        ComponentUtility.CopyComponent(src);
        ComponentUtility.PasteComponentAsNew(to);
    }
}
