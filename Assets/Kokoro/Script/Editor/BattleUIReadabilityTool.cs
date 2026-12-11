using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

public sealed class BattleUIReadabilityTool : EditorWindow
{
    private const string MaterialFolder =
        "Assets/Kokoro/Material/UIReadability";

    // ========================================
    // 対象UI
    // ========================================

    private GameObject targetRoot;

    private TextMeshProUGUI[] texts =
        new TextMeshProUGUI[0];

    private Image[] images =
        new Image[0];

    private readonly HashSet<TextMeshProUGUI>
        selectedTexts = new HashSet<TextMeshProUGUI>();

    private readonly HashSet<Image>
        selectedImages = new HashSet<Image>();

    // ========================================
    // 文字設定
    // ========================================

    private bool applyTextOutline = true;

    private Color textOutlineColor =
        Color.black;

    private float textOutlineWidth = 0.18f;

    private bool autoContrast = true;

    private Color lightOutlineColor =
        new Color(1f, 1f, 1f, 0.9f);

    private bool individualMaterials = false;

    // ========================================
    // 画像アウトライン設定
    // ========================================

    private bool applyImageOutline = true;

    private Color imageOutlineColor =
        new Color(0f, 0f, 0f, 0.9f);

    private Vector2 imageOutlineDistance =
        new Vector2(2f, 2f);

    // ========================================
    // 画像の影設定
    // ========================================

    private bool applyImageShadow = true;

    private Color imageShadowColor =
        new Color(0f, 0f, 0f, 0.55f);

    private Vector2 imageShadowDistance =
        new Vector2(4f, -4f);

    // ========================================
    // EditorWindow表示設定
    // ========================================

    private Vector2 scrollPosition;

    private bool showTextList = false;
    private bool showImageList = false;

    private string resultMessage = "";

    // ========================================
    // メニュー
    // ========================================

    [MenuItem(
        "Tools/Twilight Chronicle/UI視認性改善ツール")]
    private static void Open()
    {
        BattleUIReadabilityTool window =
            GetWindow<BattleUIReadabilityTool>(
                "UI視認性改善"
            );

        window.minSize =
            new Vector2(420f, 500f);

        window.SetTarget(
            Selection.activeGameObject
        );

        window.Show();
    }

    // ========================================
    // EditorWindow
    // ========================================

    private void OnGUI()
    {
        scrollPosition =
            EditorGUILayout.BeginScrollView(
                scrollPosition
            );

        EditorGUILayout.Space(8);

        EditorGUILayout.LabelField(
            "戦闘UI 視認性改善ツール",
            EditorStyles.boldLabel
        );

        EditorGUILayout.HelpBox(
            "既存の画像やレイアウトを維持したまま、" +
            "文字のアウトラインとUIの影を設定します。",
            MessageType.Info
        );

        DrawTargetSettings();

        EditorGUILayout.Space(12);

        DrawTextSettings();

        EditorGUILayout.Space(12);

        DrawImageSettings();

        EditorGUILayout.Space(12);

        DrawTargetLists();

        EditorGUILayout.Space(16);

        using (new EditorGUI.DisabledScope(
                   targetRoot == null ||
                   EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button(
                    "選択したUIに一括適用",
                    GUILayout.Height(42)))
            {
                ApplySettings();
            }
        }

        if (!string.IsNullOrEmpty(resultMessage))
        {
            EditorGUILayout.HelpBox(
                resultMessage,
                MessageType.Info
            );
        }

        EditorGUILayout.EndScrollView();
    }

    // ========================================
    // 対象設定
    // ========================================

    private void DrawTargetSettings()
    {
        EditorGUILayout.LabelField(
            "対象UI",
            EditorStyles.boldLabel
        );

        GameObject newRoot =
            (GameObject)EditorGUILayout.ObjectField(
                "対象オブジェクト",
                targetRoot,
                typeof(GameObject),
                true
            );

        if (newRoot != targetRoot)
        {
            SetTarget(newRoot);
        }

        if (GUILayout.Button(
                "Hierarchyで選択中のUIを取得"))
        {
            SetTarget(
                Selection.activeGameObject
            );
        }

        if (GUILayout.Button("対象を再検索"))
        {
            ScanTargets();
        }

        EditorGUILayout.LabelField(
            $"文字：{selectedTexts.Count} / {texts.Length}"
        );

        EditorGUILayout.LabelField(
            $"画像：{selectedImages.Count} / {images.Length}"
        );
    }

    private void SetTarget(GameObject root)
    {
        // Project内のPrefabアセットを
        // 直接変更しないようにする。
        if (root != null &&
            (EditorUtility.IsPersistent(root) ||
             !root.scene.IsValid()))
        {
            Debug.LogWarning(
                "Hierarchy内のUIを選択してください。"
            );

            return;
        }

        targetRoot = root;

        ScanTargets();
    }

    // ========================================
    // 文字の設定
    // ========================================

    private void DrawTextSettings()
    {
        EditorGUILayout.LabelField(
            "文字アウトライン",
            EditorStyles.boldLabel
        );

        applyTextOutline =
            EditorGUILayout.Toggle(
                "文字に適用",
                applyTextOutline
            );

        using (new EditorGUI.DisabledScope(
                   !applyTextOutline))
        {
            textOutlineColor =
                EditorGUILayout.ColorField(
                    "アウトライン色",
                    textOutlineColor
                );

            textOutlineWidth =
                EditorGUILayout.Slider(
                    "アウトラインの太さ",
                    textOutlineWidth,
                    0f,
                    0.5f
                );

            autoContrast =
                EditorGUILayout.Toggle(
                    "暗い文字は明るい縁取り",
                    autoContrast
                );

            if (autoContrast)
            {
                lightOutlineColor =
                    EditorGUILayout.ColorField(
                        "明るいアウトライン色",
                        lightOutlineColor
                    );
            }

            individualMaterials =
                EditorGUILayout.Toggle(
                    "文字ごとに別マテリアル",
                    individualMaterials
                );

            EditorGUILayout.HelpBox(
                "元のフォントマテリアルは変更しません。\n" +
                "設定を複製した専用マテリアルを使用します。",
                MessageType.None
            );
        }
    }

    // ========================================
    // 画像の設定
    // ========================================

    private void DrawImageSettings()
    {
        EditorGUILayout.LabelField(
            "UI画像アウトライン",
            EditorStyles.boldLabel
        );

        applyImageOutline =
            EditorGUILayout.Toggle(
                "アウトラインを適用",
                applyImageOutline
            );

        using (new EditorGUI.DisabledScope(
                   !applyImageOutline))
        {
            imageOutlineColor =
                EditorGUILayout.ColorField(
                    "アウトライン色",
                    imageOutlineColor
                );

            imageOutlineDistance =
                EditorGUILayout.Vector2Field(
                    "アウトラインの幅",
                    imageOutlineDistance
                );
        }

        EditorGUILayout.Space(8);

        EditorGUILayout.LabelField(
            "UI画像ドロップシャドウ",
            EditorStyles.boldLabel
        );

        applyImageShadow =
            EditorGUILayout.Toggle(
                "影を適用",
                applyImageShadow
            );

        using (new EditorGUI.DisabledScope(
                   !applyImageShadow))
        {
            imageShadowColor =
                EditorGUILayout.ColorField(
                    "影の色",
                    imageShadowColor
                );

            imageShadowDistance =
                EditorGUILayout.Vector2Field(
                    "影の位置",
                    imageShadowDistance
                );
        }
    }

    // ========================================
    // 対象検索
    // ========================================

    private void ScanTargets()
    {
        selectedTexts.Clear();

        selectedImages.Clear();

        resultMessage = "";

        if (targetRoot == null)
        {
            texts = new TextMeshProUGUI[0];
            images = new Image[0];

            return;
        }

        // 非表示のパネルも検索対象に含める。
        texts =
            targetRoot.GetComponentsInChildren
                <TextMeshProUGUI>(true);

        images =
            targetRoot.GetComponentsInChildren
                <Image>(true);

        // 文字は全選択。
        foreach (TextMeshProUGUI text in texts)
        {
            if (text != null)
            {
                selectedTexts.Add(text);
            }
        }

        // 画像はパネルや背景だけ自動選択。
        foreach (Image image in images)
        {
            if (IsRecommendedImage(image))
            {
                selectedImages.Add(image);
            }
        }
    }

    // ========================================
    // 画像の自動選択判定
    // ========================================

    private bool IsRecommendedImage(Image image)
    {
        if (image == null ||
            image.color.a <= 0.05f)
        {
            return false;
        }

        string objectName =
            image.gameObject.name.ToLowerInvariant();

        // 立ち絵やゲージの中身は除外する。
        string[] excludedNames =
        {
            "portrait",
            "icon",
            "fill",
            "arrow",
            "line",
            "decoration",
            "cursor",
            "fade",
            "wheel",
            "sun",
            "moon",
            "dial"
        };

        foreach (string excluded in excludedNames)
        {
            if (objectName.Contains(excluded))
            {
                return false;
            }
        }

        // フェーズ演出の背景や装飾は
        // 既存のデザインを維持する。
        if (IsInsidePhaseTransition(
                image.transform))
        {
            return false;
        }

        string[] recommendedNames =
        {
            "background",
            "panel",
            "frame",
            "button",
            "haikei",
            "背景",
            "パネル",
            "ボタン",
            "枠"
        };

        foreach (string recommended
                 in recommendedNames)
        {
            if (objectName.Contains(recommended))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsInsidePhaseTransition(
        Transform target)
    {
        Transform current = target;

        while (current != null)
        {
            if (current.name == "PhaseTransitionUI")
            {
                return true;
            }

            current = current.parent;
        }

        return false;
    }

    // ========================================
    // 適用対象の一覧
    // ========================================

    private void DrawTargetLists()
    {
        showTextList =
            EditorGUILayout.Foldout(
                showTextList,
                $"文字の適用対象（{selectedTexts.Count}）",
                true
            );

        if (showTextList)
        {
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("全選択"))
            {
                foreach (TextMeshProUGUI text in texts)
                {
                    if (text != null)
                    {
                        selectedTexts.Add(text);
                    }
                }
            }

            if (GUILayout.Button("全解除"))
            {
                selectedTexts.Clear();
            }

            EditorGUILayout.EndHorizontal();

            foreach (TextMeshProUGUI text in texts)
            {
                if (text == null)
                    continue;

                bool selected =
                    selectedTexts.Contains(text);

                bool next =
                    EditorGUILayout.ToggleLeft(
                        GetHierarchyPath(text.transform),
                        selected
                    );

                if (next)
                    selectedTexts.Add(text);
                else
                    selectedTexts.Remove(text);
            }
        }

        EditorGUILayout.Space(5);

        showImageList =
            EditorGUILayout.Foldout(
                showImageList,
                $"画像の適用対象（{selectedImages.Count}）",
                true
            );

        if (showImageList)
        {
            EditorGUILayout.BeginHorizontal();

            if (GUILayout.Button("おすすめ"))
            {
                selectedImages.Clear();

                foreach (Image image in images)
                {
                    if (IsRecommendedImage(image))
                    {
                        selectedImages.Add(image);
                    }
                }
            }

            if (GUILayout.Button("全選択"))
            {
                foreach (Image image in images)
                {
                    if (image != null)
                    {
                        selectedImages.Add(image);
                    }
                }
            }

            if (GUILayout.Button("全解除"))
            {
                selectedImages.Clear();
            }

            EditorGUILayout.EndHorizontal();

            foreach (Image image in images)
            {
                if (image == null)
                    continue;

                bool selected =
                    selectedImages.Contains(image);

                bool next =
                    EditorGUILayout.ToggleLeft(
                        GetHierarchyPath(image.transform),
                        selected
                    );

                if (next)
                    selectedImages.Add(image);
                else
                    selectedImages.Remove(image);
            }
        }
    }

    private string GetHierarchyPath(
        Transform target)
    {
        if (targetRoot == null)
            return target.name;

        string path =
            AnimationUtility.CalculateTransformPath(
                target,
                targetRoot.transform
            );

        return string.IsNullOrEmpty(path)
            ? target.name
            : path;
    }

    // ========================================
    // 一括適用
    // ========================================

    private void ApplySettings()
    {
        if (targetRoot == null ||
            EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        if (!EditorUtility.DisplayDialog(
                "UI視認性改善",
                $"対象：{targetRoot.name}\n\n" +
                $"文字：{selectedTexts.Count}個\n" +
                $"画像：{selectedImages.Count}個\n\n" +
                "設定を適用しますか？",
                "適用する",
                "キャンセル"))
        {
            return;
        }

        Undo.IncrementCurrentGroup();

        int undoGroup =
            Undo.GetCurrentGroup();

        Undo.SetCurrentGroupName(
            "UI視認性改善"
        );

        int textCount = 0;
        int imageCount = 0;
        int skippedCount = 0;

        // 同じフォント・同じ設定の文字は
        // マテリアルを共有して負荷を抑える。
        Dictionary<string, Material> materialCache =
            new Dictionary<string, Material>();

        try
        {
            // =================================
            // 文字にアウトラインを適用
            // =================================

            if (applyTextOutline)
            {
                EnsureFolder(MaterialFolder);

                foreach (TextMeshProUGUI text
                         in selectedTexts)
                {
                    if (text == null)
                        continue;

                    if (ApplyText(
                            text,
                            materialCache))
                    {
                        textCount++;
                    }
                    else
                    {
                        skippedCount++;
                    }
                }
            }

            // =================================
            // 画像にアウトライン・影を適用
            // =================================

            if (applyImageOutline ||
                applyImageShadow)
            {
                foreach (Image image
                         in selectedImages)
                {
                    if (image == null)
                        continue;

                    if (applyImageOutline)
                    {
                        ApplyOutline(image);
                    }

                    if (applyImageShadow)
                    {
                        ApplyShadow(image);
                    }

                    imageCount++;
                }
            }

            EditorSceneManager.MarkSceneDirty(
                targetRoot.scene
            );

            AssetDatabase.SaveAssets();

            resultMessage =
                $"適用完了！\n" +
                $"文字：{textCount}個\n" +
                $"画像：{imageCount}個\n" +
                $"非対応マテリアル：{skippedCount}個";

            Debug.Log(
                "【UI視認性改善】" + resultMessage,
                targetRoot
            );
        }
        finally
        {
            Undo.CollapseUndoOperations(
                undoGroup
            );
        }
    }

    // ========================================
    // TextMeshProのアウトライン
    // ========================================

    private bool ApplyText(
        TextMeshProUGUI text,
        Dictionary<string, Material> cache)
    {
        Material original =
            text.fontSharedMaterial;

        if (original == null ||
            !original.HasProperty("_OutlineColor") ||
            !original.HasProperty("_OutlineWidth"))
        {
            Debug.LogWarning(
                $"{text.name}：アウトライン非対応の" +
                "マテリアルです。",
                text
            );

            return false;
        }

        Color outlineColor =
            textOutlineColor;

        // 暗い文字に黒いアウトラインを
        // 付けると潰れる場合がある。
        float brightness =
            text.color.r * 0.299f +
            text.color.g * 0.587f +
            text.color.b * 0.114f;

        if (autoContrast &&
            brightness < 0.4f)
        {
            outlineColor = lightOutlineColor;
        }

        string key =
            original.GetInstanceID() +
            "_" + outlineColor.ToString("F4") +
            "_" + textOutlineWidth.ToString("F4");

        if (individualMaterials)
        {
            key += "_" + text.GetInstanceID();
        }

        if (!cache.TryGetValue(
                key,
                out Material material))
        {
            // 同じ設定なら既存の
            // マテリアルをそのまま利用。
            bool sameWidth =
                Mathf.Approximately(
                    original.GetFloat("_OutlineWidth"),
                    textOutlineWidth
                );

            bool sameColor =
                original.GetColor("_OutlineColor")
                    == outlineColor;

            bool outlineEnabled =
                original.IsKeywordEnabled(
                    "OUTLINE_ON"
                );

            if (!individualMaterials &&
                sameWidth &&
                sameColor &&
                (outlineEnabled ||
                 textOutlineWidth <= 0f))
            {
                material = original;
            }
            else
            {
                // フォントやアトラス情報を維持。
                material =
                    new Material(original);

                material.name =
                    text.name + "_Outline";

                material.SetColor(
                    "_OutlineColor",
                    outlineColor
                );

                material.SetFloat(
                    "_OutlineWidth",
                    textOutlineWidth
                );

                if (textOutlineWidth > 0f)
                {
                    material.EnableKeyword(
                        "OUTLINE_ON"
                    );
                }
                else
                {
                    material.DisableKeyword(
                        "OUTLINE_ON"
                    );
                }

                string path =
                    AssetDatabase.GenerateUniqueAssetPath(
                        MaterialFolder +
                        "/" +
                        SafeFileName(material.name) +
                        ".mat"
                    );

                AssetDatabase.CreateAsset(
                    material,
                    path
                );
            }

            cache[key] = material;
        }

        Undo.RecordObject(
            text,
            "文字アウトライン設定"
        );

        text.fontSharedMaterial = material;

        // 太い縁取りが文字の端で
        // 切れてしまうことを軽減する。
        text.extraPadding = true;

        text.UpdateMeshPadding();

        text.SetAllDirty();

        EditorUtility.SetDirty(text);

        PrefabUtility
            .RecordPrefabInstancePropertyModifications(
                text
            );

        return true;
    }

    // ========================================
    // UI画像アウトライン
    // ========================================

    private void ApplyOutline(Image image)
    {
        Outline outline =
            image.GetComponent<Outline>();

        // 既存コンポーネントを再利用する。
        if (outline == null)
        {
            outline =
                Undo.AddComponent<Outline>(
                    image.gameObject
                );
        }

        Undo.RecordObject(
            outline,
            "UIアウトライン設定"
        );

        outline.enabled = true;

        outline.effectColor =
            imageOutlineColor;

        outline.effectDistance =
            imageOutlineDistance;

        outline.useGraphicAlpha = true;

        EditorUtility.SetDirty(outline);

        PrefabUtility
            .RecordPrefabInstancePropertyModifications(
                outline
            );
    }

    // ========================================
    // UI画像ドロップシャドウ
    // ========================================

    private void ApplyShadow(Image image)
    {
        Shadow shadow = null;

        // OutlineはShadowを継承しているため、
        // 通常のShadowだけを検索する。
        foreach (Shadow effect
                 in image.GetComponents<Shadow>())
        {
            if (effect.GetType() == typeof(Shadow))
            {
                shadow = effect;
                break;
            }
        }

        if (shadow == null)
        {
            shadow =
                Undo.AddComponent<Shadow>(
                    image.gameObject
                );
        }

        Undo.RecordObject(
            shadow,
            "UIシャドウ設定"
        );

        shadow.enabled = true;

        shadow.effectColor =
            imageShadowColor;

        shadow.effectDistance =
            imageShadowDistance;

        shadow.useGraphicAlpha = true;

        EditorUtility.SetDirty(shadow);

        PrefabUtility
            .RecordPrefabInstancePropertyModifications(
                shadow
            );
    }

    // ========================================
    // フォルダ作成
    // ========================================

    private static void EnsureFolder(string path)
    {
        string[] parts = path.Split('/');

        string current = parts[0];

        for (int i = 1;
             i < parts.Length;
             i++)
        {
            string next =
                current + "/" + parts[i];

            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(
                    current,
                    parts[i]
                );
            }

            current = next;
        }
    }

    private static string SafeFileName(string value)
    {
        foreach (char c
                 in System.IO.Path
                     .GetInvalidFileNameChars())
        {
            value = value.Replace(c, '_');
        }

        return value;
    }
}