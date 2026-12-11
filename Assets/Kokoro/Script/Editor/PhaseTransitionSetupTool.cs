using System.IO;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public static class PhaseTransitionSetupTool
{
    private const string Menu =
        "Tools/Twilight Chronicle/Phase Transition/";

    private const string Folder =
        "Assets/Kokoro/Prefab/PhaseTransition";

    private const string PrefabPath =
        Folder + "/PhaseTransitionUI.prefab";

    // ========================================
    // Prefab生成
    // ========================================

    [MenuItem(Menu + "1. Generate Prefab")]
    public static void GeneratePrefab()
    {
        GameObject existing =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                PrefabPath
            );

        if (existing != null)
        {
            bool overwrite =
                EditorUtility.DisplayDialog(
                    "フェーズ演出UI",
                    "既存のPrefabを初期設定で上書きしますか？\n" +
                    "調整したデザインは初期化されます。",
                    "上書きする",
                    "キャンセル"
                );

            if (!overwrite)
                return;
        }

        TMP_FontAsset font = FindFont();

        if (font == null)
        {
            Debug.LogError(
                "TMP Font Assetが見つかりません。" +
                "TextMeshProの設定を確認してください。"
            );

            return;
        }

        Directory.CreateDirectory(Folder);

        AssetDatabase.Refresh();

        GameObject root = new GameObject(
            "PhaseTransitionUI",
            typeof(RectTransform),
            typeof(CanvasGroup)
        );

        root.layer = LayerMask.NameToLayer("UI");

        try
        {
            RectTransform rootRect =
                root.GetComponent<RectTransform>();

            Stretch(rootRect);

            CanvasGroup rootGroup =
                root.GetComponent<CanvasGroup>();

            rootGroup.interactable = false;
            rootGroup.blocksRaycasts = false;

            // =================================
            // プレイヤー側
            // =================================

            RectTransform playerPanel =
                CreatePanel(
                    rootRect,
                    "PlayerPhasePanel",
                    "PLAYER PHASE",
                    new Color32(27, 65, 125, 235),
                    new Color32(145, 200, 255, 255),
                    font,
                    out TMP_Text playerTurn
                );

            // =================================
            // 敵側
            // =================================

            RectTransform enemyPanel =
                CreatePanel(
                    rootRect,
                    "EnemyPhasePanel",
                    "ENEMY PHASE",
                    new Color32(125, 30, 45, 235),
                    new Color32(255, 155, 155, 255),
                    font,
                    out TMP_Text enemyTurn
                );

            // =================================
            // スクリプトの参照設定
            // =================================

            PhaseTransitionUI controller =
                root.AddComponent<PhaseTransitionUI>();

            SerializedObject serialized =
                new SerializedObject(controller);

            serialized.FindProperty("playerPanel")
                .objectReferenceValue = playerPanel;

            serialized.FindProperty("playerTurnText")
                .objectReferenceValue = playerTurn;

            serialized.FindProperty("enemyPanel")
                .objectReferenceValue = enemyPanel;

            serialized.FindProperty("enemyTurnText")
                .objectReferenceValue = enemyTurn;

            serialized.ApplyModifiedPropertiesWithoutUndo();

            // ゲーム開始時は非表示。
            playerPanel.gameObject.SetActive(false);

            enemyPanel.gameObject.SetActive(false);

            // =================================
            // Prefab保存
            // =================================

            GameObject prefab =
                PrefabUtility.SaveAsPrefabAsset(
                    root,
                    PrefabPath
                );

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            if (prefab != null)
            {
                Selection.activeObject = prefab;

                EditorGUIUtility.PingObject(prefab);

                Debug.Log(
                    "【PhaseTransition】Prefab生成完了：" +
                    PrefabPath
                );
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ========================================
    // シーンに配置
    // ========================================

    [MenuItem(Menu + "2. Place In Selected Canvas")]
    public static void PlaceInCanvas()
    {
        GameObject prefab =
            AssetDatabase.LoadAssetAtPath<GameObject>(
                PrefabPath
            );

        if (prefab == null)
        {
            Debug.LogWarning(
                "先にGenerate Prefabを実行してください。"
            );

            return;
        }

        GameObject selected =
            Selection.activeGameObject;

        Canvas canvas =
            selected != null
                ? selected.GetComponentInParent<Canvas>()
                : null;

        if (canvas == null)
        {
            Debug.LogWarning(
                "HierarchyのBattleCanvasを選択してから" +
                "実行してください。"
            );

            return;
        }

        if (!canvas.gameObject.scene.IsValid())
        {
            Debug.LogWarning(
                "シーン内のCanvasを選択してください。"
            );

            return;
        }

        PhaseTransitionUI existing =
            canvas.GetComponentInChildren
                <PhaseTransitionUI>(true);

        if (existing != null)
        {
            Selection.activeGameObject =
                existing.gameObject;

            Debug.LogWarning(
                "PhaseTransitionUIは既に配置されています。"
            );

            return;
        }

        GameObject instance =
            PrefabUtility.InstantiatePrefab(
                prefab,
                canvas.transform
            ) as GameObject;

        if (instance == null)
            return;

        RectTransform rect =
            instance.GetComponent<RectTransform>();

        Stretch(rect);

        rect.localScale = Vector3.one;

        rect.localRotation =
            Quaternion.identity;

        rect.SetAsLastSibling();

        Undo.RegisterCreatedObjectUndo(
            instance,
            "Place PhaseTransitionUI"
        );

        EditorSceneManager.MarkSceneDirty(
            instance.scene
        );

        Selection.activeGameObject =
            instance;

        Debug.Log(
            "【PhaseTransition】Canvasへの配置完了。"
        );
    }

    // ========================================
    // フェーズごとのUI構築
    // ========================================

    private static RectTransform CreatePanel(
        RectTransform parent,
        string panelName,
        string title,
        Color backgroundColor,
        Color lineColor,
        TMP_FontAsset font,
        out TMP_Text turnText)
    {
        RectTransform panel =
            CreateRect(panelName, parent);

        panel.anchorMin =
            new Vector2(0f, 0.5f);

        panel.anchorMax =
            new Vector2(1f, 0.5f);

        panel.pivot =
            new Vector2(0.5f, 0.5f);

        panel.sizeDelta =
            new Vector2(0f, 170f);

        panel.anchoredPosition =
            Vector2.zero;

        CanvasGroup group =
            panel.gameObject
                .AddComponent<CanvasGroup>();

        group.blocksRaycasts = false;
        group.interactable = false;

        // =====================================
        // 背景帯
        // =====================================

        Image background =
            CreateImage(
                "Background",
                panel,
                backgroundColor
            );

        Stretch(background.rectTransform);

        // =====================================
        // 上下の装飾ライン
        // =====================================

        CreateHorizontalLine(
            panel,
            "TopLine",
            1f,
            3f,
            lineColor
        );

        CreateHorizontalLine(
            panel,
            "BottomLine",
            0f,
            3f,
            lineColor
        );

        Color innerLineColor =
            lineColor;

        innerLineColor.a = 0.4f;

        CreateHorizontalLine(
            panel,
            "InnerTopLine",
            0.94f,
            1f,
            innerLineColor
        );

        CreateHorizontalLine(
            panel,
            "InnerBottomLine",
            0.06f,
            1f,
            innerLineColor
        );

        // =====================================
        // 左右の装飾
        // =====================================

        CreateDiamond(
            panel,
            "LeftDecoration",
            0.19f,
            lineColor
        );

        CreateDiamond(
            panel,
            "RightDecoration",
            0.81f,
            lineColor
        );

        // =====================================
        // ターン番号
        // =====================================

        turnText =
            CreateText(
                panel,
                "TurnText",
                "TURN 1",
                font,
                27f,
                lineColor,
                new Vector2(0.25f, 0.66f),
                new Vector2(0.75f, 0.92f)
            );

        turnText.characterSpacing = 6f;

        // =====================================
        // フェーズ名
        // =====================================

        TMP_Text titleText =
            CreateText(
                panel,
                "PhaseText",
                title,
                font,
                65f,
                Color.white,
                new Vector2(0.08f, 0.08f),
                new Vector2(0.92f, 0.68f)
            );

        titleText.fontStyle =
            FontStyles.Bold;

        titleText.characterSpacing = 3f;

        return panel;
    }

    // ========================================
    // 横ライン
    // ========================================

    private static void CreateHorizontalLine(
        RectTransform parent,
        string objectName,
        float anchorY,
        float height,
        Color color)
    {
        Image image =
            CreateImage(
                objectName,
                parent,
                color
            );

        RectTransform rect =
            image.rectTransform;

        rect.anchorMin =
            new Vector2(0f, anchorY);

        rect.anchorMax =
            new Vector2(1f, anchorY);

        rect.offsetMin =
            new Vector2(0f, -height * 0.5f);

        rect.offsetMax =
            new Vector2(0f, height * 0.5f);
    }

    // ========================================
    // ひし形装飾
    // ========================================

    private static void CreateDiamond(
        RectTransform parent,
        string objectName,
        float anchorX,
        Color color)
    {
        Image image =
            CreateImage(
                objectName,
                parent,
                color
            );

        RectTransform rect =
            image.rectTransform;

        rect.anchorMin =
            new Vector2(anchorX, 0.42f);

        rect.anchorMax =
            new Vector2(anchorX, 0.42f);

        rect.pivot =
            new Vector2(0.5f, 0.5f);

        rect.sizeDelta =
            new Vector2(12f, 12f);

        rect.anchoredPosition =
            Vector2.zero;

        rect.localRotation =
            Quaternion.Euler(
                0f, 0f, 45f
            );
    }

    // ========================================
    // TextMeshPro生成
    // ========================================

    private static TMP_Text CreateText(
        RectTransform parent,
        string objectName,
        string value,
        TMP_FontAsset font,
        float fontSize,
        Color color,
        Vector2 anchorMin,
        Vector2 anchorMax)
    {
        RectTransform rect =
            CreateRect(
                objectName,
                parent
            );

        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        TextMeshProUGUI text =
            rect.gameObject
                .AddComponent<TextMeshProUGUI>();

        text.font = font;
        text.text = value;
        text.fontSize = fontSize;
        text.color = color;

        text.alignment =
            TextAlignmentOptions.Center;

        text.enableWordWrapping = false;

        text.enableAutoSizing = true;
        text.fontSizeMin = fontSize * 0.55f;
        text.fontSizeMax = fontSize;

        text.raycastTarget = false;

        return text;
    }

    // ========================================
    // Image生成
    // ========================================

    private static Image CreateImage(
        string objectName,
        RectTransform parent,
        Color color)
    {
        RectTransform rect =
            CreateRect(
                objectName,
                parent
            );

        Image image =
            rect.gameObject.AddComponent<Image>();

        image.color = color;

        image.raycastTarget = false;

        return image;
    }

    // ========================================
    // RectTransform生成
    // ========================================

    private static RectTransform CreateRect(
        string objectName,
        Transform parent)
    {
        GameObject go =
            new GameObject(
                objectName,
                typeof(RectTransform)
            );

        go.layer = parent.gameObject.layer;

        go.transform.SetParent(
            parent,
            false
        );

        return go.GetComponent<RectTransform>();
    }

    private static void Stretch(
        RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;

        rect.anchorMax = Vector2.one;

        rect.offsetMin = Vector2.zero;

        rect.offsetMax = Vector2.zero;
    }

    // ========================================
    // 既存フォント検索
    // ========================================

    private static TMP_FontAsset FindFont()
    {
        // 選択している既存UIのフォントを優先。
        if (Selection.activeGameObject != null)
        {
            TMP_Text selectedText =
                Selection.activeGameObject
                    .GetComponent<TMP_Text>();

            if (selectedText != null &&
                selectedText.font != null)
            {
                return selectedText.font;
            }
        }

        if (TMP_Settings.defaultFontAsset != null)
        {
            return TMP_Settings.defaultFontAsset;
        }

        string[] guids =
            AssetDatabase.FindAssets(
                "t:TMP_FontAsset"
            );

        foreach (string guid in guids)
        {
            TMP_FontAsset font =
                AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                    AssetDatabase.GUIDToAssetPath(guid)
                );

            if (font != null)
                return font;
        }

        return null;
    }
}