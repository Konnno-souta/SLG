using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 既存の戦闘確認UIの中央情報だけを再配置する。
/// 背景・キャラクターカード・HPバーは変更しない。
/// </summary>
public sealed class BattleForecastRows : MonoBehaviour
{
    private const string RootName = "StructuredForecast";

    private static readonly Color AttackColor =
        new Color32(40, 90, 151, 255);

    private static readonly Color CounterColor =
        new Color32(154, 53, 53, 255);

    private static readonly Color TextColor =
        new Color32(35, 43, 55, 255);

    private static readonly Color DisabledColor =
        new Color32(110, 110, 110, 255);

    private TMP_Text attackTitle;
    private TMP_Text attackHit;
    private TMP_Text attackCritical;
    private TMP_Text attackDamage;

    private TMP_Text counterTitle;
    private TMP_Text counterHit;
    private TMP_Text counterCritical;
    private TMP_Text counterDamage;

    private TMP_Text noticeText;

    private GameObject attackArrow;
    private GameObject counterArrow;

    private TMP_FontAsset font;

    // ========================================
    // 表示
    // ========================================

    public static void Show(
        TMP_Text source,
        BattleExchangePreview exchange,
        int attackCount,
        bool allowCounter,
        UnitView attacker)
    {
        if (source == null ||
            source.font == null)
        {
            return;
        }

        RectTransform parent =
            source.transform.parent as RectTransform;

        if (parent == null)
        {
            return;
        }

        BattleForecastRows layout = null;

        Transform existing =
            parent.Find(RootName);

        if (existing != null)
        {
            layout =
                existing.GetComponent<BattleForecastRows>();
        }

        // 初回のみ生成する。
        if (layout == null)
        {
            GameObject root = new GameObject(
                RootName,
                typeof(RectTransform)
            );

            root.layer = source.gameObject.layer;

            root.transform.SetParent(
                parent,
                false
            );

            RectTransform rect =
                root.GetComponent<RectTransform>();

            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;

            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            layout =
                root.AddComponent<BattleForecastRows>();

            layout.Build(source.font);
        }

        // 元のテキストは削除せず、
        // 攻撃予測中だけ非表示にする。
        source.enabled = false;

        layout.gameObject.SetActive(true);

        layout.UpdateValues(
            exchange,
            attackCount,
            allowCounter,
            attacker
        );
    }

    // ========================================
    // 非表示
    // ========================================

    public static void Hide(TMP_Text source)
    {
        if (source == null)
        {
            return;
        }

        // 対象選択などの元の案内文を復元。
        source.enabled = true;

        if (source.transform.parent == null)
        {
            return;
        }

        Transform root =
            source.transform.parent.Find(RootName);

        if (root != null)
        {
            root.gameObject.SetActive(false);
        }
    }

    // ========================================
    // UI生成
    // ========================================

    private void Build(TMP_FontAsset sourceFont)
    {
        font = sourceFont;

        RectTransform root =
            GetComponent<RectTransform>();

        // ====================================
        // 攻撃側
        // ====================================

        attackTitle = CreateText(
            root,
            "AttackTitle",
            0.03f, 0.60f,
            0.20f, 0.87f,
            32f,
            AttackColor
        );

        attackHit = CreateText(
            root,
            "AttackHit",
            0.21f, 0.60f,
            0.39f, 0.87f,
            30f,
            TextColor
        );

        attackCritical = CreateText(
            root,
            "AttackCritical",
            0.40f, 0.60f,
            0.58f, 0.87f,
            30f,
            TextColor
        );

        attackDamage = CreateText(
            root,
            "AttackDamage",
            0.70f, 0.60f,
            0.97f, 0.87f,
            42f,
            CounterColor
        );

        // 左から右へ向かう長い矢印。
        attackArrow = CreateArrow(
            root,
            "AttackArrow",
            0.56f,
            true,
            AttackColor
        );

        // ====================================
        // 反撃側
        // ====================================

        counterDamage = CreateText(
            root,
            "CounterDamage",
            0.03f, 0.22f,
            0.30f, 0.49f,
            42f,
            CounterColor
        );

        counterHit = CreateText(
            root,
            "CounterHit",
            0.41f, 0.22f,
            0.59f, 0.49f,
            30f,
            TextColor
        );

        counterCritical = CreateText(
            root,
            "CounterCritical",
            0.60f, 0.22f,
            0.78f, 0.49f,
            30f,
            TextColor
        );

        counterTitle = CreateText(
            root,
            "CounterTitle",
            0.79f, 0.22f,
            0.97f, 0.49f,
            32f,
            CounterColor
        );

        // 右から左へ向かう長い矢印。
        counterArrow = CreateArrow(
            root,
            "CounterArrow",
            0.18f,
            false,
            CounterColor
        );

        // ====================================
        // 補足情報
        // ====================================

        noticeText = CreateText(
            root,
            "NoticeText",
            0.03f, 0.02f,
            0.97f, 0.14f,
            16f,
            TextColor
        );

        // 最上段は既存の有利・不利表示用に空ける。
    }

    // ========================================
    // 攻撃予測の数値更新
    // ========================================

    private void UpdateValues(
        BattleExchangePreview exchange,
        int attackCount,
        bool allowCounter,
        UnitView attacker)
    {
        BattleAttackPreview first =
            exchange.FirstAttack;

        // ====================================
        // 攻撃
        // ====================================

        attackTitle.text =
            attackCount > 1
                ? $"<b>攻撃</b>\n<size=18>×{attackCount}</size>"
                : "<b>攻撃</b>";

        attackHit.text = FormatValue(
            "命中",
            $"{first.HitRate}%"
        );

        attackCritical.text = FormatValue(
            "必殺",
            $"{first.CriticalRate}%"
        );

        attackDamage.text = FormatValue(
            "ダメージ",
            first.AppliedDamage.ToString()
        );

        attackArrow.SetActive(true);

        noticeText.text =
            attackCount > 1
                ? "ダメージは1回分の予測"
                : "";

        // ====================================
        // 反撃
        // ====================================

        bool hasCounter =
            allowCounter && exchange.HasCounter;

        counterArrow.SetActive(hasCounter);

        counterTitle.color =
            hasCounter
                ? CounterColor
                : DisabledColor;

        counterDamage.color =
            hasCounter
                ? CounterColor
                : DisabledColor;

        if (hasCounter)
        {
            BattleAttackPreview counter =
                exchange.CounterAttack;

            counterTitle.text = "<b>反撃</b>";

            counterHit.text = FormatValue(
                "命中",
                $"{counter.HitRate}%"
            );

            counterCritical.text = FormatValue(
                "必殺",
                $"{counter.CriticalRate}%"
            );

            counterDamage.text = FormatValue(
                "ダメージ",
                counter.AppliedDamage.ToString()
            );

            if (exchange.CounterOnMissOnly)
            {
                noticeText.text =
                    "先攻が外れた場合のみ反撃";
            }
            else
            {
                noticeText.text =
                    "敵が生存した場合に反撃";
            }

            // かばうなどで被弾対象が変化した場合。
            if (counter.ActualDefender != null &&
                counter.ActualDefender != attacker &&
                counter.ActualDefender.State != null &&
                counter.ActualDefender.State.CombatStats != null)
            {
                string name =
                    counter.ActualDefender.State
                        .CombatStats.CharacterName;

                noticeText.text =
                    $"かばう：{name}";
            }
        }
        else
        {
            counterTitle.text =
                "<size=24><b>反撃なし</b></size>";

            counterHit.text =
                FormatValue("命中", "―");

            counterCritical.text =
                FormatValue("必殺", "―");

            counterDamage.text =
                FormatValue("ダメージ", "―");

            if (!allowCounter)
            {
                noticeText.text =
                    attackCount > 1
                        ? "1回分の予測・戦技は反撃なし"
                        : "戦技は反撃なし";
            }
            else if (
                exchange.CounterStatus ==
                BattleCounterStatus.OutOfRange)
            {
                noticeText.text =
                    "敵の攻撃射程外";
            }
            else if (
                exchange.CounterStatus ==
                BattleCounterStatus.Defeated)
            {
                noticeText.text =
                    "先攻で撃破予定";
            }
            else
            {
                noticeText.text =
                    "反撃不可";
            }
        }
    }

    private static string FormatValue(
        string label,
        string value)
    {
        return
            $"<size=18><color=#454545>{label}</color></size>\n" +
            $"<b>{value}</b>";
    }

    // ========================================
    // テキスト生成
    // ========================================

    private TMP_Text CreateText(
        RectTransform parent,
        string objectName,
        float minX,
        float minY,
        float maxX,
        float maxY,
        float size,
        Color color)
    {
        GameObject go = new GameObject(
            objectName,
            typeof(RectTransform)
        );

        go.layer = parent.gameObject.layer;

        go.transform.SetParent(parent, false);

        RectTransform rect =
            go.GetComponent<RectTransform>();

        rect.anchorMin =
            new Vector2(minX, minY);

        rect.anchorMax =
            new Vector2(maxX, maxY);

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        TextMeshProUGUI text =
            go.AddComponent<TextMeshProUGUI>();

        text.font = font;

        text.fontSize = size;

        text.color = color;

        text.richText = true;

        text.alignment =
            TextAlignmentOptions.Center;

        text.enableWordWrapping = false;

        text.raycastTarget = false;

        text.margin = Vector4.zero;

        return text;
    }

    // ========================================
    // 長い矢印を生成
    // ========================================

    private GameObject CreateArrow(
        RectTransform parent,
        string objectName,
        float height,
        bool pointRight,
        Color color)
    {
        GameObject arrow = new GameObject(
            objectName,
            typeof(RectTransform)
        );

        arrow.layer = parent.gameObject.layer;

        arrow.transform.SetParent(
            parent,
            false
        );

        RectTransform arrowRect =
            arrow.GetComponent<RectTransform>();

        arrowRect.anchorMin = Vector2.zero;
        arrowRect.anchorMax = Vector2.one;

        arrowRect.offsetMin = Vector2.zero;
        arrowRect.offsetMax = Vector2.zero;

        // ====================================
        // 矢印の長い軸
        // ====================================

        Image shaft = CreateImage(
            arrowRect,
            "Shaft",
            color
        );

        RectTransform shaftRect =
            shaft.rectTransform;

        shaftRect.anchorMin =
            new Vector2(0.04f, height);

        shaftRect.anchorMax =
            new Vector2(0.96f, height);

        shaftRect.offsetMin =
            new Vector2(0f, -2f);

        shaftRect.offsetMax =
            new Vector2(0f, 2f);

        // ====================================
        // 矢印の先端
        // ====================================

        float headX =
            pointRight ? 0.96f : 0.04f;

        CreateArrowHead(
            arrowRect,
            "HeadUpper",
            headX,
            height,
            pointRight,
            35f,
            color
        );

        CreateArrowHead(
            arrowRect,
            "HeadLower",
            headX,
            height,
            pointRight,
            -35f,
            color
        );

        return arrow;
    }

    // ========================================
    // 矢印の先端部分
    // ========================================

    private void CreateArrowHead(
        RectTransform parent,
        string objectName,
        float x,
        float y,
        bool pointRight,
        float angle,
        Color color)
    {
        Image head = CreateImage(
            parent,
            objectName,
            color
        );

        RectTransform rect =
            head.rectTransform;

        rect.anchorMin =
            new Vector2(x, y);

        rect.anchorMax =
            new Vector2(x, y);

        rect.pivot = new Vector2(
            pointRight ? 1f : 0f,
            0.5f
        );

        rect.anchoredPosition =
            Vector2.zero;

        rect.sizeDelta =
            new Vector2(23f, 4f);

        rect.localRotation =
            Quaternion.Euler(
                0f,
                0f,
                angle
            );
    }

    // ========================================
    // 矢印描画用Image
    // ========================================

    private Image CreateImage(
        RectTransform parent,
        string objectName,
        Color color)
    {
        GameObject go = new GameObject(
            objectName,
            typeof(RectTransform),
            typeof(Image)
        );

        go.layer = parent.gameObject.layer;

        go.transform.SetParent(
            parent,
            false
        );

        Image image =
            go.GetComponent<Image>();

        image.color = color;

        image.raycastTarget = false;

        return image;
    }
}