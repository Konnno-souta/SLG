using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 攻撃側と防御側の情報・HPバー、中央の攻撃方向と予測ダメージを表示。
/// 実際のHPや戦闘計算には変更を加えない。
/// </summary>
public sealed class AttackTargetPreviewPanel : MonoBehaviour
{
    [Header("UI参照")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private TMP_Text informationText;

    [Header("キャラクター表示")]
    [SerializeField] private UnitCursorStatusPanel portraitSource;
    [SerializeField] private GameObject characterCards;
    [SerializeField] private Image attackerPortrait;
    [SerializeField] private Image defenderPortrait;
    [SerializeField] private TMP_Text attackerInfo;
    [SerializeField] private TMP_Text defenderInfo;

    [Header("攻撃側HPバー")]
    [SerializeField] private GameObject attackerBarRoot;
    [SerializeField] private Image attackerHpFill;

    [Header("防御側HPバー（既存の予測バーを再利用）")]
    [SerializeField] private GameObject forecastBarRoot;
    [SerializeField] private Image currentHpFill;
    [SerializeField] private Image remainingHpFill;

    [Header("予測ダメージ部分の色")]
    [SerializeField] private Color damageColor =
        new Color32(231, 194, 122, 255);

    public bool IsOpen =>
        panelRoot != null && panelRoot.activeSelf;

    private void Awake()
    {
        if (panelRoot == null || informationText == null)
        {
            Debug.LogError("AttackTargetPreviewPanelの参照が不足しています。", this);
            enabled = false;
            return;
        }

        if (attackerBarRoot == null || attackerHpFill == null ||
            forecastBarRoot == null || currentHpFill == null ||
            remainingHpFill == null)
        {
            Debug.LogWarning("攻撃予測HPバーの参照が不足しています。戦闘UIセットアップを実行してください。", this);
        }

        Hide();
    }

    public void Show()
    {
        if (!enabled || panelRoot == null)
            return;

        panelRoot.SetActive(true);
        ShowSearching();
    }

    public void ShowSearching()
    {
        ShowMessage(
            "【攻撃対象の選択】\n" +
            "強調表示された敵を選択してください。\n" +
            "決定：攻撃 / キャンセル：戻る");
    }

    public void ShowNoRange(string className, string rangeType)
    {
        ShowMessage(
            "【攻撃範囲なし】\n" +
            $"クラス：{className}\n" +
            $"RangeType：{rangeType}\n" +
            "キャンセル：戻る");
    }

    public void ShowNoTargets()
    {
        ShowMessage(
            "【攻撃可能な敵がいません】\n" +
            "射程内に生存中の敵がいません。\n" +
            "キャンセル：戻る");
    }

    public void ShowOutOfRange(UnitView target)
    {
        string targetName = target != null ? target.name : "";

        if (target != null && target.State != null &&
            target.State.CombatStats != null)
            targetName = target.State.CombatStats.CharacterName;

        ShowMessage(
            "【攻撃範囲外】\n" +
            $"{targetName}\n" +
            "強調表示された敵を選択してください。");
    }

    public void ShowCandidate(UnitView attacker, UnitView target)
    {
        if (informationText == null)
            return;

        if (!BattleUnitLife.IsAlive(attacker) ||
            !BattleUnitLife.IsAlive(target))
        {
            ShowSearching();
            return;
        }

        if (!BattleAttackExecutor.TryPreview(
            attacker, target, out BattleAttackPreview preview))
        {
            ShowMessage("【攻撃予測なし】\n攻撃情報を取得できません。");
            ShowCharacterCards(attacker, target, null, false);
            return;
        }

        UnitView actualTarget = preview.ActualDefender != null
            ? preview.ActualDefender : target;

        if (!BattleUnitLife.IsAlive(actualTarget))
        {
            ShowSearching();
            return;
        }

        // 中央は攻撃方向と予測ダメージだけを表示する。
        informationText.text =
            "<size=60><b>→</b></size>\n" +
            $"<size=36><b><color=#9A3535>{preview.AppliedDamage}</color></b></size>\n" +
            "<size=22>ダメージ</size>";

        // かばう等が発動した場合は、実際に被弾するユニットを表示。
        ShowCharacterCards(
            attacker, actualTarget, preview.RemainingHP,
            actualTarget != target);
    }

    private void ShowCharacterCards(
        UnitView attacker, UnitView defender, int? remainingHP, bool redirected)
    {
        if (characterCards != null)
            characterCards.SetActive(true);

        SetCard(attacker, attackerPortrait, attackerInfo, "攻撃側", null);
        SetCard(defender, defenderPortrait, defenderInfo,
            redirected ? "防御側（対象変更）" : "防御側", remainingHP);

        UpdateAttackerBar(attacker);
        UpdateDefenderBar(defender, remainingHP);
    }

    private void SetCard(
        UnitView unit, Image portrait, TMP_Text info,
        string role, int? remainingHP)
    {
        Sprite sprite = portraitSource != null
            ? portraitSource.GetPortrait(unit) : null;

        if (portrait != null)
        {
            portrait.sprite = sprite;
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            portrait.enabled = sprite != null;
        }

        if (info == null)
            return;

        if (unit == null || unit.State == null ||
            unit.State.CombatStats == null)
        {
            info.text = "";
            return;
        }

        UnitBattleStats stats = unit.State.CombatStats;
        string color = unit.State.Team == UnitTeam.Ally
            ? "#285A97" : "#9A3535";

        string hpText = remainingHP.HasValue
            ? $"HP {stats.CurrentHP} → {remainingHP.Value} / {stats.MaxHP}"
            : $"HP {stats.CurrentHP} / {stats.MaxHP}";

        info.text =
            $"<color={color}>{role}</color>\n" +
            $"<b>{stats.CharacterName}</b>\n" +
            $"{stats.CurrentClassName}\n" +
            $"<b>{hpText}</b>";

        if (remainingHP.HasValue && remainingHP.Value <= 0)
            info.text += "\n<size=20><color=#9A3535>戦闘不能予測</color></size>";
    }

    private void UpdateAttackerBar(UnitView attacker)
    {
        if (attackerBarRoot == null || attackerHpFill == null)
            return;

        if (attacker == null || attacker.State == null ||
            attacker.State.CombatStats == null)
        {
            attackerBarRoot.SetActive(false);
            return;
        }

        UnitBattleStats stats = attacker.State.CombatStats;
        if (stats.MaxHP <= 0)
        {
            attackerBarRoot.SetActive(false);
            return;
        }

        ShowBar(attackerBarRoot);

        // 青色・光沢・区切り線は元のHPFrameから引き継ぐ。
        SetFill(attackerHpFill,
            (float)stats.CurrentHP / stats.MaxHP);
    }

    private void UpdateDefenderBar(UnitView defender, int? remainingHP)
    {
        if (forecastBarRoot == null ||
            currentHpFill == null || remainingHpFill == null)
            return;

        if (defender == null || defender.State == null ||
            defender.State.CombatStats == null)
        {
            forecastBarRoot.SetActive(false);
            return;
        }

        UnitBattleStats stats = defender.State.CombatStats;
        if (stats.MaxHP <= 0)
        {
            forecastBarRoot.SetActive(false);
            return;
        }

        int hpAfter = remainingHP ?? stats.CurrentHP;

        ShowBar(forecastBarRoot);

        // 下層：現在HPの長さに金色のバーを描く。
        currentHpFill.color = damageColor;
        SetFill(currentHpFill,
            (float)stats.CurrentHP / stats.MaxHP);

        // 上層：攻撃後の残りHP。金色との差が予測減少量になる。
        SetFill(remainingHpFill,
            (float)hpAfter / stats.MaxHP);
    }

    private void ShowBar(GameObject root)
    {
        root.SetActive(true);
        root.transform.SetAsLastSibling();

        // 元のHPFrameが有効なことを保証する。
        // 旧簡易バーのBackgroundなどは再度有効にしない。
        Transform frame = root.transform.Find("HPFrame");
        if (frame != null)
            frame.gameObject.SetActive(true);
    }

    private void SetFill(Image image, float ratio)
    {
        if (image == null)
            return;

        image.gameObject.SetActive(true);
        image.enabled = true;
        image.raycastTarget = false;

        // 前回のHPFillにはSpriteがなく、SimpleのImageを
        // RectTransformで縮める方式。光沢の子も一緒に縮む。
        image.type = Image.Type.Simple;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = new Vector2(Mathf.Clamp01(ratio), 1f);
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        // 塗りの描画順は変更しない。区切り線は常に一番上に残す。
    }

    private void ShowMessage(string message)
    {
        HideForecastWidgets();

        if (informationText != null)
            informationText.text = message;
    }

    private void HideForecastWidgets()
    {
        if (attackerBarRoot != null)
            attackerBarRoot.SetActive(false);

        if (forecastBarRoot != null)
            forecastBarRoot.SetActive(false);

        if (characterCards != null)
            characterCards.SetActive(false);
    }

    public void Hide()
    {
        HideForecastWidgets();

        if (panelRoot != null)
            panelRoot.SetActive(false);
    }
}
