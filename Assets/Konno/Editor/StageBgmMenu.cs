using UnityEditor;
using UnityEngine;

/// <summary>Tools > SLG > ステージBGMの設定: 設定ファイル(Resources/StageBgmSettings)を開く。無ければ作る。</summary>
public static class StageBgmMenu
{
    private const string AssetPath = "Assets/Konno/Resources/StageBgmSettings.asset";

    [MenuItem("Tools/SLG/ステージBGMの設定")]
    private static void Open()
    {
        var s = AssetDatabase.LoadAssetAtPath<StageBgmSettings>(AssetPath);
        if (s == null)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Konno/Resources")) AssetDatabase.CreateFolder("Assets/Konno", "Resources");
            s = ScriptableObject.CreateInstance<StageBgmSettings>();
            AudioClip C(string f) => AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Konno/BGM/" + f);
            s.fields.Add(new StageBgmSettings.FieldEntry { fieldName = "3D10", memo = "城", clip = C("bgm_castle.mp3") });
            s.fields.Add(new StageBgmSettings.FieldEntry { fieldName = "3D11", memo = "市街地", clip = C("bgm_town.mp3") });
            s.fields.Add(new StageBgmSettings.FieldEntry { fieldName = "3D12", memo = "平原", clip = C("bgm_arena.ogg") });
            s.fields.Add(new StageBgmSettings.FieldEntry { fieldName = "3D13", memo = "森", clip = C("bgm_forest.ogg") });
            s.stages.Add(new StageBgmSettings.StageEntry { stageId = "61", memo = "城内中枢・ボス戦(グレイス)", clip = C("bgm_serious.mp3") });
            s.stages.Add(new StageBgmSettings.StageEntry { stageId = "9", memo = "城・総合戦・ボス戦", clip = C("bgm_dark.mp3") });
            AssetDatabase.CreateAsset(s, AssetPath);
            AssetDatabase.SaveAssets();
        }
        Selection.activeObject = s;
        EditorGUIUtility.PingObject(s);
    }
}
