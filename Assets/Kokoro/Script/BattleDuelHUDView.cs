using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BattleDuelHUDView : MonoBehaviour
{
    [Serializable]
    public class Side
    {
        public RectTransform root;

        public TMP_Text nameText;
        public TMP_Text classText;
        public TMP_Text hpText;

        public RectTransform hpFill;

        public TMP_Text damageText;

        public bool IsValid =>
            root != null &&
            nameText != null &&
            classText != null &&
            hpText != null &&
            hpFill != null &&
            damageText != null;
    }

    [Header("味方UI")]
    [SerializeField]
    private Side ally = new Side();

    [Header("敵UI")]
    [SerializeField]
    private Side enemy = new Side();

    public Side Ally => ally;
    public Side Enemy => enemy;

    public bool IsValid =>
        ally != null &&
        enemy != null &&
        ally.IsValid &&
        enemy.IsValid;

    // ========================================
    // UIテンプレート生成
    // ========================================

    public static BattleDuelHUDView CreateDefault(
        TMP_FontAsset font,
        Color allyColor,
        Color enemyColor,
        Color panelColor,
        Color goldColor,
        float damageFontSize)
    {
        GameObject root = new GameObject(
            "BattleDuelHUDCanvas",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasScaler),
            typeof(CanvasGroup),
            typeof(BattleDuelHUDView)
        );

        RectTransform canvasRect =
            root.GetComponent<RectTransform>();

        Canvas canvas =
            root.GetComponent<Canvas>();

        canvas.renderMode =
            RenderMode.ScreenSpaceOverlay;

        canvas.sortingOrder = 500;

        CanvasScaler scaler =
            root.GetComponent<CanvasScaler>();

        scaler.uiScaleMode =
            CanvasScaler.ScaleMode.ScaleWithScreenSize;

        scaler.referenceResolution =
            new Vector2(1920f, 1080f);

        scaler.matchWidthOrHeight = 0.5f;

        CanvasGroup group =
            root.GetComponent<CanvasGroup>();

        group.interactable = false;
        group.blocksRaycasts = false;

        BattleDuelHUDView view =
            root.GetComponent<BattleDuelHUDView>();

        view.ally = CreateSide(
            canvasRect,
            true,
            font,
            allyColor,
            panelColor,
            goldColor,
            damageFontSize
        );

        view.enemy = CreateSide(
            canvasRect,
            false,
            font,
            enemyColor,
            panelColor,
            goldColor,
            damageFontSize
        );

        return view;
    }

    // ========================================
    // 左右のパネル生成
    // ========================================

    private static Side CreateSide(
        RectTransform parent,
        bool isAlly,
        TMP_FontAsset font,
        Color accent,
        Color panelColor,
        Color goldColor,
        float damageFontSize)
    {
        Side side = new Side();

        string prefix =
            isAlly ? "Ally" : "Enemy";

        Vector2 anchor =
            isAlly
                ? Vector2.zero
                : new Vector2(1f, 0f);

        RectTransform root = NewRect(
            prefix + "Panel",
            parent,
            anchor,
            anchor,
            new Vector2(
                isAlly ? 55f : -55f,
                35f
            ),
            new Vector2(700f, 144f)
        );

        side.root = root;

        // 金属枠
        AddImage(root, goldColor);

        // 背景
        NewImage(
            "PanelBackground",
            root,
            new Vector2(2f, 2f),
            new Vector2(696f, 140f),
            panelColor
        );

        // 下側のライン
        NewImage(
            "AccentLine",
            root,
            new Vector2(12f, 5f),
            new Vector2(676f, 2f),
            accent
        );

        // 左右のひし形装飾
        CreateDiamond(
            root,
            new Vector2(24f, 144f),
            goldColor
        );

        CreateDiamond(
            root,
            new Vector2(676f, 144f),
            goldColor
        );

        // キャラクター名
        side.nameText = NewText(
            "CharacterName",
            root,
            new Vector2(22f, 91f),
            new Vector2(380f, 43f),
            36f,
            TextAlignmentOptions.MidlineLeft,
            new Color(1f, 0.95f, 0.85f),
            font
        );

        side.nameText.text =
            isAlly ? "クラン" : "敵兵";

        // クラス名
        side.classText = NewText(
            "ClassName",
            root,
            new Vector2(405f, 94f),
            new Vector2(273f, 38f),
            24f,
            TextAlignmentOptions.MidlineRight,
            goldColor,
            font
        );

        side.classText.text =
            isAlly ? "ブレイバー" : "剣士";

        // HPラベル
        NewText(
            "HPLabel",
            root,
            new Vector2(22f, 49f),
            new Vector2(100f, 34f),
            27f,
            TextAlignmentOptions.MidlineLeft,
            goldColor,
            font
        ).text = "HP";

        // HP数値
        side.hpText = NewText(
            "HPValue",
            root,
            new Vector2(300f, 49f),
            new Vector2(378f, 36f),
            32f,
            TextAlignmentOptions.MidlineRight,
            Color.white,
            font
        );

        side.hpText.text = "190 / 190";

        // ========================================
        // HPゲージ
        // ========================================

        RectTransform frame = NewImage(
            "HPFrame",
            root,
            new Vector2(22f, 20f),
            new Vector2(656f, 22f),
            goldColor
        );

        RectTransform track = NewImage(
            "HPBackground",
            frame,
            new Vector2(2f, 2f),
            new Vector2(652f, 18f),
            new Color(0.025f, 0.045f, 0.07f)
        );

        RectTransform fill = NewRect(
            "HPFill",
            track,
            Vector2.zero,
            Vector2.zero,
            Vector2.zero,
            Vector2.zero
        );

        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;

        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;

        AddImage(fill, accent);

        side.hpFill = fill;

        // ゲージ上側の光沢
        RectTransform highlight = NewRect(
            "Highlight",
            fill,
            Vector2.zero,
            Vector2.zero,
            Vector2.zero,
            Vector2.zero
        );

        highlight.anchorMin =
            new Vector2(0f, 0.65f);

        highlight.anchorMax =
            Vector2.one;

        highlight.offsetMin = Vector2.zero;
        highlight.offsetMax = Vector2.zero;

        AddImage(
            highlight,
            new Color(1f, 1f, 1f, 0.3f)
        );

        // HPゲージの区切り
        for (int i = 1; i < 12; i++)
        {
            NewImage(
                $"Division_{i}",
                track,
                new Vector2(
                    652f * i / 12f,
                    0f
                ),
                new Vector2(2f, 18f),
                new Color(0.025f, 0.045f, 0.07f, 0.6f)
            );
        }

        // ========================================
        // 頭上ダメージ数値
        // ========================================

        side.damageText = NewText(
            prefix + "Damage",
            parent,
            Vector2.zero,
            new Vector2(280f, 110f),
            damageFontSize,
            TextAlignmentOptions.Center,
            Color.white,
            font
        );

        RectTransform damageRect =
            side.damageText.rectTransform;

        damageRect.anchorMin =
            damageRect.anchorMax =
                new Vector2(0.5f, 0.5f);

        damageRect.pivot =
            new Vector2(0.5f, 0.5f);

        side.damageText.fontStyle =
            FontStyles.Bold;

        side.damageText.enableAutoSizing = false;

        side.damageText.gameObject.SetActive(false);

        return side;
    }

    // ========================================
    // 装飾
    // ========================================

    private static void CreateDiamond(
        Transform parent,
        Vector2 position,
        Color color)
    {
        RectTransform rect = NewRect(
            "GoldOrnament",
            parent,
            Vector2.zero,
            new Vector2(0.5f, 0.5f),
            position,
            new Vector2(9f, 9f)
        );

        rect.localRotation =
            Quaternion.Euler(0f, 0f, 45f);

        AddImage(rect, color);
    }

    // ========================================
    // UI生成ヘルパー
    // ========================================

    private static RectTransform NewRect(
        string objectName,
        Transform parent,
        Vector2 anchor,
        Vector2 pivot,
        Vector2 position,
        Vector2 size)
    {
        GameObject obj = new GameObject(
            objectName,
            typeof(RectTransform)
        );

        RectTransform rect =
            obj.GetComponent<RectTransform>();

        rect.SetParent(parent, false);

        rect.anchorMin = anchor;
        rect.anchorMax = anchor;
        rect.pivot = pivot;

        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        return rect;
    }

    private static Image AddImage(
        RectTransform rect,
        Color color)
    {
        Image image =
            rect.gameObject.AddComponent<Image>();

        image.color = color;
        image.raycastTarget = false;

        return image;
    }

    private static RectTransform NewImage(
        string objectName,
        Transform parent,
        Vector2 position,
        Vector2 size,
        Color color)
    {
        RectTransform rect = NewRect(
            objectName,
            parent,
            Vector2.zero,
            Vector2.zero,
            position,
            size
        );

        AddImage(rect, color);

        return rect;
    }

    private static TMP_Text NewText(
        string objectName,
        Transform parent,
        Vector2 position,
        Vector2 size,
        float fontSize,
        TextAlignmentOptions alignment,
        Color color,
        TMP_FontAsset font)
    {
        RectTransform rect = NewRect(
            objectName,
            parent,
            Vector2.zero,
            Vector2.zero,
            position,
            size
        );

        TextMeshProUGUI text =
            rect.gameObject
                .AddComponent<TextMeshProUGUI>();

        if (font != null)
        {
            text.font = font;
        }

        text.fontSize = fontSize;

        text.enableAutoSizing = true;
        text.fontSizeMin = fontSize * 0.65f;
        text.fontSizeMax = fontSize;

        text.alignment = alignment;
        text.color = color;

        text.textWrappingMode =
            TextWrappingModes.NoWrap;

        text.raycastTarget = false;

        return text;
    }
}