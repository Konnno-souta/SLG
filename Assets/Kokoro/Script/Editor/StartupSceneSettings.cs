#if UNITY_EDITOR

using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class StartupSceneSettings
{
    private const string TitlePath =
        "Assets/Dekura/@Scene/title_pre2.unity";

    [MenuItem("SLG/起動設定/タイトルから起動")]
    public static void SetTitleScene()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogWarning("Playモードを終了してください。");
            return;
        }

        SceneAsset title =
            AssetDatabase.LoadAssetAtPath<SceneAsset>(
                TitlePath
            );

        if (title == null)
        {
            Debug.LogError(
                $"タイトルシーンが見つかりません：{TitlePath}"
            );

            return;
        }

        // 現在のビルド設定を取得
        var scenes =
            new List<EditorBuildSettingsScene>(
                EditorBuildSettings.scenes
            );

        // タイトルが重複しないようにする
        scenes.RemoveAll(
            scene => scene.path == TitlePath
        );

        // ビルドの起動シーンをタイトルに設定
        scenes.Insert(
            0,
            new EditorBuildSettingsScene(
                TitlePath,
                true
            )
        );

        EditorBuildSettings.scenes = scenes.ToArray();

        // UnityのPlay開始シーンもタイトルに設定
        EditorSceneManager.playModeStartScene = title;

        AssetDatabase.SaveAssets();

        Debug.Log(
            "【起動設定完了】title_pre2"
        );

        ShowSettings();
    }

    [MenuItem("SLG/起動設定/現在の設定を確認")]
    public static void ShowSettings()
    {
        int index = 0;

        foreach (var scene in EditorBuildSettings.scenes)
        {
            if (!scene.enabled)
                continue;

            Debug.Log(
                $"Build Index {index}: {scene.path}"
            );

            index++;
        }

        SceneAsset start =
            EditorSceneManager.playModeStartScene;

        Debug.Log(
            "Play開始シーン：" +
            (start != null
                ? start.name
                : "現在開いているシーン")
        );
    }

    [MenuItem("SLG/起動設定/Play開始シーンの固定を解除")]
    public static void ClearPlayStartScene()
    {
        EditorSceneManager.playModeStartScene = null;

        Debug.Log("Play開始シーンの固定を解除しました。");
    }
}

#endif