using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 攻撃側と防御側の情報・HPバー、中央の攻撃方向と予測ダメージを表示。
/// 実際のHPや戦闘計算には変更を加えない。
/// </summary>
public sealed class AttackTargetPreviewPanel : MonoBehaviour
{
    [Header("反撃の射程判定（空なら自動検索）")]
    [SerializeField] private BattleGrid grid;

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
    // 前回のHPバーを再利用。反撃で減る部分は実行時に自動生成する。
    private Image attackerDamageFill;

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

        if (grid == null)
            grid = FindFirstObjectByType<BattleGrid>();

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

        if (grid == null)
            grid = FindFirstObjectByType<BattleGrid>();

        if (!BattleCounterAttack.TryPreviewExchange(
            grid, attacker, target, out BattleExchangePreview exchange))
        {
            ShowMessage("【攻撃予測なし】\n攻撃情報を取得できません。");
            ShowCharacterCards(attacker, target, null, null, false, false);
            return;
        }

        BattleAttackPreview first = exchange.FirstAttack;
        UnitView actualTarget = first.ActualDefender != null
            ? first.ActualDefender : target;

        if (!BattleUnitLife.IsAlive(actualTarget))
        {
            ShowSearching();
            return;
        }

        int? attackerRemainingHP = null;

        // 中央に先攻・反撃の方向とダメージを2段で表示。
        string firstLine =
            $"<size=30>先攻</size>  <size=40><b>→</b></size>  " +
            $"<size=36><b><color=#9A3535>{first.AppliedDamage}</color></b></size>";

        string counterLine;
        if (exchange.HasCounter)
        {
            BattleAttackPreview counter = exchange.CounterAttack;
            UnitView counterHitTarget = counter.ActualDefender ?? attacker;

            counterLine =
                $"<size=36><b><color=#9A3535>{counter.AppliedDamage}</color></b></size>  " +
                "<size=40><b>←</b></size>  <size=30>反撃</size>";

            if (counterHitTarget == attacker)
                attackerRemainingHP = counter.RemainingHP;
            else if (counterHitTarget != null &&
                     counterHitTarget.State != null &&
                     counterHitTarget.State.CombatStats != null)
            {
                // 別の味方がかばう場合、左側のHPを誤って減らさない。
                counterLine +=
                    $"\n<size=20>かばう：{counterHitTarget.State.CombatStats.CharacterName}" +
                    $" HP {counter.RemainingHP}</size>";
            }
        }
        else
        {
            string reason;
            switch (exchange.CounterStatus)
            {
                case BattleCounterStatus.Defeated:
                    reason = "撃破予測";
                    break;
                case BattleCounterStatus.OutOfRange:
                    reason = "射程外";
                    break;
                default:
                    reason = "反撃不可";
                    break;
            }
            counterLine = $"<size=25>反撃なし（{reason}）</size>";
        }

        informationText.text =
            firstLine + "\n" + counterLine +
            "\n<size=18>通常攻撃・反撃の予測</size>";

        ShowCharacterCards(attacker, actualTarget, attackerRemainingHP,
            first.RemainingHP, actualTarget != target, exchange.HasCounter);
    }

    private void ShowCharacterCards(
        UnitView attacker, UnitView defender,
        int? attackerRemainingHP, int? defenderRemainingHP,
        bool redirected, bool hasCounter)
    {
        if (characterCards != null)
            characterCards.SetActive(true);

        SetCard(attacker, attackerPortrait, attackerInfo, "先攻", attackerRemainingHP);
        string defenderRole = hasCounter ? "後攻" : "防御側";
        if (redirected) defenderRole += "（対象変更）";
        SetCard(defender, defenderPortrait, defenderInfo,
            defenderRole, defenderRemainingHP);

        UpdateAttackerBar(attacker, attackerRemainingHP);
        UpdateDefenderBar(defender, defenderRemainingHP);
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

    private void UpdateAttackerBar(UnitView attacker, int? remainingHP)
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

        int hpAfter = remainingHP ?? stats.CurrentHP;
        hpAfter = Mathf.Clamp(hpAfter, 0, stats.CurrentHP);

        // 元の青HPバーの下に金色の予測ダメージを重ねる。
        if (hpAfter < stats.CurrentHP)
        {
            Image layer = GetAttackerDamageFill();
            if (layer != null)
            {
                layer.color = damageColor;
                SetFill(layer, (float)stats.CurrentHP / stats.MaxHP);
            }
        }
        else if (attackerDamageFill != null)
        {
            attackerDamageFill.gameObject.SetActive(false);
        }

        SetFill(attackerHpFill, (float)hpAfter / stats.MaxHP);
    }

    private Image GetAttackerDamageFill()
    {
        if (attackerDamageFill != null)
            return attackerDamageFill;

        if (attackerHpFill == null || attackerHpFill.transform.parent == null)
            return null;

        Transform parent = attackerHpFill.transform.parent;
        Transform existing = parent.Find("CounterDamageFill");
        if (existing != null)
        {
            attackerDamageFill = existing.GetComponent<Image>();
        }

        if (attackerDamageFill == null)
        {
            // 既存のImageと光沢の子を複製。Scene・Prefabは変更しない。
            GameObject copy = Instantiate(attackerHpFill.gameObject, parent, false);
            copy.name = "CounterDamageFill";
            attackerDamageFill = copy.GetComponent<Image>();
            copy.transform.SetSiblingIndex(attackerHpFill.transform.GetSiblingIndex());

            foreach (Image image in copy.GetComponentsInChildren<Image>(true))
                image.raycastTarget = false;
        }

        if (attackerDamageFill.transform.GetSiblingIndex() >
            attackerHpFill.transform.GetSiblingIndex())
            attackerDamageFill.transform.SetSiblingIndex(
                attackerHpFill.transform.GetSiblingIndex());

        return attackerDamageFill;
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
