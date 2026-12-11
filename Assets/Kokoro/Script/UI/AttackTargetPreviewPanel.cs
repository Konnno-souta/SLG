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

    // 反撃で減る部分は実行時に自動生成する。
    private Image attackerDamageFill;

    [Header("防御側HPバー（既存の予測バーを再利用）")]
    [SerializeField] private GameObject forecastBarRoot;
    [SerializeField] private Image currentHpFill;
    [SerializeField] private Image remainingHpFill;

    [Header("予測ダメージ部分の色")]
    [SerializeField]
    private Color damageColor =
        new Color32(231, 194, 122, 255);

    public bool IsOpen =>
        panelRoot != null && panelRoot.activeSelf;

    private void Awake()
    {
        if (panelRoot == null || informationText == null)
        {
            Debug.LogError(
                "AttackTargetPreviewPanelの参照が不足しています。",
                this);

            enabled = false;
            return;
        }

        if (attackerBarRoot == null || attackerHpFill == null ||
            forecastBarRoot == null || currentHpFill == null ||
            remainingHpFill == null)
        {
            Debug.LogWarning(
                "攻撃予測HPバーの参照が不足しています。戦闘UIセットアップを実行してください。",
                this);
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
        {
            targetName =
                target.State.CombatStats.CharacterName;
        }

        ShowMessage(
            "【攻撃範囲外】\n" +
            $"{targetName}\n" +
            "強調表示された敵を選択してください。");
    }

    // ========================================
    // 通常攻撃予測
    // ========================================

    public void ShowCandidate(
        UnitView attacker,
        UnitView target)
    {
        ShowCandidateInternal(attacker, target, 1, true);
    }

    // 戦技の反撃ルールは従来どおり。
    // 連撃は1発分の予測を表示する。
    public void ShowSkillCandidate(
        UnitView attacker,
        UnitView target,
        int count)
    {
        ShowCandidateInternal(
            attacker,
            target,
            Mathf.Max(1, count),
            false);
    }

    private static string Rates(BattleAttackPreview attack)
    {
        return
            $"<size=22>命中 {attack.HitRate}%　" +
            $"必殺 {attack.CriticalRate}%</size>";
    }

    private void ShowCandidateInternal(
        UnitView attacker,
        UnitView target,
        int attackCount,
        bool allowCounter)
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

        BattleExchangePreview exchange;

        if (allowCounter)
        {
            if (!BattleCounterAttack.TryPreviewExchange(
                grid, attacker, target, out exchange))
            {
                ShowMessage(
                    "【攻撃予測なし】\n攻撃情報を取得できません。");

                ShowCharacterCards(
                    attacker, target, null, null, false, false);

                return;
            }
        }
        else
        {
            if (!BattleAttackExecutor.TryPreview(
                attacker, target, out var single))
            {
                ShowMessage(
                    "【攻撃予測なし】\n攻撃情報を取得できません。");

                return;
            }

            exchange = new BattleExchangePreview(
                single,
                default,
                BattleCounterStatus.Unavailable);
        }

        BattleAttackPreview first = exchange.FirstAttack;

        UnitView actualTarget =
            first.ActualDefender ?? target;

        if (!BattleUnitLife.IsAlive(actualTarget))
        {
            ShowSearching();
            return;
        }

        int? attackerRemainingHP = null;

        string firstLine =
            $"<size=28>先攻 → <b><color=#9A3535>{first.AppliedDamage}</color></b></size>" +
            (attackCount > 1
                ? $" <size=20>×{attackCount}</size>"
                : "") +
            "\n" + Rates(first);

        string counterLine;

        if (exchange.HasCounter)
        {
            BattleAttackPreview counter =
                exchange.CounterAttack;

            UnitView counterHitTarget =
                counter.ActualDefender ?? attacker;

            counterLine =
                $"<size=28><b><color=#9A3535>{counter.AppliedDamage}</color></b> ← 反撃</size>" +
                "\n" + Rates(counter);

            if (exchange.CounterOnMissOnly)
            {
                counterLine +=
                    "\n<size=18>先攻が外れた場合のみ</size>";
            }
            else
            {
                counterLine +=
                    "\n<size=18>防御側が生存した場合</size>";
            }

            if (counterHitTarget == attacker &&
                !exchange.CounterOnMissOnly)
            {
                attackerRemainingHP =
                    counter.RemainingHP;
            }
            else if (counterHitTarget != attacker &&
                     counterHitTarget != null &&
                     counterHitTarget.State != null &&
                     counterHitTarget.State.CombatStats != null)
            {
                counterLine +=
                    $"\n<size=18>かばう：{counterHitTarget.State.CombatStats.CharacterName}" +
                    $" HP {counter.RemainingHP}</size>";
            }
        }
        else
        {
            string reason =
                !allowCounter
                    ? "戦技"
                    : exchange.CounterStatus == BattleCounterStatus.Defeated
                        ? "命中時に撃破"
                        : exchange.CounterStatus == BattleCounterStatus.OutOfRange
                            ? "射程外"
                            : "反撃不可";

            counterLine =
                $"<size=22>反撃なし（{reason}）</size>";
        }

        informationText.text =
            firstLine + "\n" + counterLine +
            (attackCount > 1
                ? "\n<size=18>HPは1発分の命中時予測</size>"
                : "\n<size=18>HPは通常命中時（必殺100%は必殺時）／必殺は命中後</size>");

        // 新しい中央の攻撃・反撃表示。
        BattleForecastRows.Show(
            informationText,
            exchange,
            attackCount,
            allowCounter,
            attacker
        );

        // 既存のキャラクターカードとHPバー。
        ShowCharacterCards(
            attacker,
            actualTarget,
            attackerRemainingHP,
            first.RemainingHP,
            actualTarget != target,
            exchange.HasCounter);
    }

    // ========================================
    // キャラクターカード
    // ========================================

    private void ShowCharacterCards(
        UnitView attacker,
        UnitView defender,
        int? attackerRemainingHP,
        int? defenderRemainingHP,
        bool redirected,
        bool hasCounter)
    {
        if (characterCards != null)
            characterCards.SetActive(true);

        SetCard(
            attacker,
            attackerPortrait,
            attackerInfo,
            "先攻",
            attackerRemainingHP);

        string defenderRole =
            hasCounter ? "後攻" : "防御側";

        if (redirected)
            defenderRole += "（対象変更）";

        SetCard(
            defender,
            defenderPortrait,
            defenderInfo,
            defenderRole,
            defenderRemainingHP);

        UpdateAttackerBar(attacker, attackerRemainingHP);
        UpdateDefenderBar(defender, defenderRemainingHP);
    }

    private void SetCard(
        UnitView unit,
        Image portrait,
        TMP_Text info,
        string role,
        int? remainingHP)
    {
        Sprite sprite = portraitSource != null
            ? portraitSource.GetPortrait(unit)
            : null;

        if (portrait != null)
        {
            portrait.sprite = sprite;
            portrait.preserveAspect = true;
            portrait.raycastTarget = false;
            portrait.enabled = sprite != null;
        }

        if (info == null)
            return;

        if (unit == null ||
            unit.State == null ||
            unit.State.CombatStats == null)
        {
            info.text = "";
            return;
        }

        UnitBattleStats stats =
            unit.State.CombatStats;

        string color =
            unit.State.Team == UnitTeam.Ally
                ? "#285A97"
                : "#9A3535";

        string hpText = remainingHP.HasValue
            ? $"HP {stats.CurrentHP} → {remainingHP.Value} / {stats.MaxHP}"
            : $"HP {stats.CurrentHP} / {stats.MaxHP}";

        info.text =
            $"<color={color}>{role}</color>\n" +
            $"<b>{stats.CharacterName}</b>\n" +
            $"{stats.CurrentClassName}\n" +
            $"<b>{hpText}</b>";

        if (remainingHP.HasValue &&
            remainingHP.Value <= 0)
        {
            info.text +=
                "\n<size=20><color=#9A3535>戦闘不能予測</color></size>";
        }
    }

    // ========================================
    // 攻撃側HPバー
    // ========================================

    private void UpdateAttackerBar(
        UnitView attacker,
        int? remainingHP)
    {
        if (attackerBarRoot == null ||
            attackerHpFill == null)
        {
            return;
        }

        if (attacker == null ||
            attacker.State == null ||
            attacker.State.CombatStats == null)
        {
            attackerBarRoot.SetActive(false);
            return;
        }

        UnitBattleStats stats =
            attacker.State.CombatStats;

        if (stats.MaxHP <= 0)
        {
            attackerBarRoot.SetActive(false);
            return;
        }

        ShowBar(attackerBarRoot);

        int hpAfter =
            remainingHP ?? stats.CurrentHP;

        hpAfter = Mathf.Clamp(
            hpAfter, 0, stats.CurrentHP);

        // 元の青HPバーの下に金色の予測ダメージを重ねる。
        if (hpAfter < stats.CurrentHP)
        {
            Image layer = GetAttackerDamageFill();

            if (layer != null)
            {
                layer.color = damageColor;

                SetFill(
                    layer,
                    (float)stats.CurrentHP / stats.MaxHP);
            }
        }
        else if (attackerDamageFill != null)
        {
            attackerDamageFill.gameObject.SetActive(false);
        }

        SetFill(
            attackerHpFill,
            (float)hpAfter / stats.MaxHP);
    }

    private Image GetAttackerDamageFill()
    {
        if (attackerDamageFill != null)
            return attackerDamageFill;

        if (attackerHpFill == null ||
            attackerHpFill.transform.parent == null)
        {
            return null;
        }

        Transform parent =
            attackerHpFill.transform.parent;

        Transform existing =
            parent.Find("CounterDamageFill");

        if (existing != null)
        {
            attackerDamageFill =
                existing.GetComponent<Image>();
        }

        if (attackerDamageFill == null)
        {
            // 既存Imageと光沢の子を複製。
            // Scene・Prefabは変更しない。
            GameObject copy = Instantiate(
                attackerHpFill.gameObject,
                parent,
                false);

            copy.name = "CounterDamageFill";

            attackerDamageFill =
                copy.GetComponent<Image>();

            copy.transform.SetSiblingIndex(
                attackerHpFill.transform.GetSiblingIndex());

            foreach (Image image in
                copy.GetComponentsInChildren<Image>(true))
            {
                image.raycastTarget = false;
            }
        }

        if (attackerDamageFill.transform.GetSiblingIndex() >
            attackerHpFill.transform.GetSiblingIndex())
        {
            attackerDamageFill.transform.SetSiblingIndex(
                attackerHpFill.transform.GetSiblingIndex());
        }

        return attackerDamageFill;
    }

    // ========================================
    // 防御側HPバー
    // ========================================

    private void UpdateDefenderBar(
        UnitView defender,
        int? remainingHP)
    {
        if (forecastBarRoot == null ||
            currentHpFill == null ||
            remainingHpFill == null)
        {
            return;
        }

        if (defender == null ||
            defender.State == null ||
            defender.State.CombatStats == null)
        {
            forecastBarRoot.SetActive(false);
            return;
        }

        UnitBattleStats stats =
            defender.State.CombatStats;

        if (stats.MaxHP <= 0)
        {
            forecastBarRoot.SetActive(false);
            return;
        }

        int hpAfter =
            remainingHP ?? stats.CurrentHP;

        ShowBar(forecastBarRoot);

        // 下層：現在HPの長さに金色のバーを描く。
        currentHpFill.color = damageColor;

        SetFill(
            currentHpFill,
            (float)stats.CurrentHP / stats.MaxHP);

        // 上層：攻撃後の残りHP。
        SetFill(
            remainingHpFill,
            (float)hpAfter / stats.MaxHP);
    }

    private void ShowBar(GameObject root)
    {
        root.SetActive(true);
        root.transform.SetAsLastSibling();

        // 旧簡易バーは再度有効にしない。
        Transform frame =
            root.transform.Find("HPFrame");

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

        // RectTransformでHPバーを縮める。
        image.type = Image.Type.Simple;

        RectTransform rect = image.rectTransform;

        rect.anchorMin = Vector2.zero;

        rect.anchorMax = new Vector2(
            Mathf.Clamp01(ratio),
            1f);

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        // 区切り線の描画順は変更しない。
    }

    private void ShowMessage(string message)
    {
        HideForecastWidgets();

        if (informationText != null)
            informationText.text = message;
    }

    private void HideForecastWidgets()
    {
        // 新しい攻撃・反撃表示を非表示にする。
        BattleForecastRows.Hide(informationText);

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