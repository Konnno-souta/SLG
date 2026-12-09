using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// カーソル位置のユニットのステータスとバストアップを表示する。
/// 攻撃対象選択中は通常ステータスを非表示にする。
/// </summary>
public sealed class UnitCursorStatusPanel : MonoBehaviour
{
    [Serializable]
    private sealed class PortraitEntry
    {
        public string designId;
        public Sprite sprite;
    }

    [Serializable]
    private sealed class ClassIconEntry
    {
        public string iconId;
        public Sprite sprite;
    }

    [Header("入力参照")]
    [SerializeField] private GridClickInput gridInput;

    [Header("UI参照")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private TMP_Text nameClassText;
    [SerializeField] private TMP_Text classNameText;
    [SerializeField] private Image classIconImage;
    [SerializeField] private Image portraitImage;

    [Header("攻撃予測との連携")]
    [SerializeField]
    private AttackTargetPreviewPanel attackPreviewPanel;

    [Header("立ち絵")]
    [SerializeField] private Sprite fallbackPortrait;
    [SerializeField] private PortraitEntry[] portraits;

    [Header("クラスアイコン（Class.csvのCL_IC）")]
    [SerializeField] private ClassIconEntry[] classIcons;

    private UnitView[] cachedUnits;
    private UnitView displayedUnit;
    private int lastHP;
    private bool lastStatsReady;
    private BattleClassMode lastClassMode;

    private void Awake()
    {
        if (gridInput == null ||
            panelRoot == null ||
            statusText == null)
        {
            Debug.LogError(
                "UnitCursorStatusPanelの参照が不足しています。",
                this);

            enabled = false;
            return;
        }

        panelRoot.SetActive(false);
    }

    private IEnumerator Start()
    {
        if (!enabled)
            yield break;

        gridInput.CursorChanged += OnCursorChanged;

        // CSVからユニットが生成されるのを待つ。
        yield return null;

        RefreshUnits();
    }

    private void OnDestroy()
    {
        if (gridInput != null)
            gridInput.CursorChanged -= OnCursorChanged;
    }

    private void Update()
    {
        UpdatePanel();
    }

    public void RefreshUnits()
    {
#if UNITY_2022_2_OR_NEWER
        cachedUnits = FindObjectsByType<UnitView>(
            FindObjectsSortMode.None);
#else
        cachedUnits = FindObjectsOfType<UnitView>();
#endif

        displayedUnit = null;
        UpdatePanel();
    }

    private void OnCursorChanged(Vector2Int position)
    {
        UpdatePanel();
    }

    private UnitView FindUnitAt(Vector2Int position)
    {
        if (cachedUnits == null)
            return null;

        foreach (UnitView unit in cachedUnits)
        {
            if (unit == null ||
                !unit.gameObject.activeInHierarchy ||
                unit.State == null)
            {
                continue;
            }

            if (unit.State.CombatStats != null &&
                unit.State.CombatStats.CurrentHP <= 0)
            {
                continue;
            }

            if (unit.State.Position == position)
                return unit;
        }

        return null;
    }

    // 通常ステータスと攻撃予測で
    // 同じ立ち絵一覧を使う。
    public Sprite GetPortrait(UnitView unit)
    {
        if (unit == null)
            return null;

        if (unit.MasterData != null && portraits != null)
        {
            string id =
                unit.MasterData.DesignNormal;

            if (!string.IsNullOrWhiteSpace(id))
            {
                foreach (PortraitEntry entry in portraits)
                {
                    if (entry == null ||
                        entry.sprite == null ||
                        string.IsNullOrWhiteSpace(entry.designId))
                    {
                        continue;
                    }

                    if (string.Equals(
                        entry.designId.Trim(),
                        id.Trim(),
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return entry.sprite;
                    }
                }
            }
        }

        return fallbackPortrait;
    }

    private void UpdatePanel()
    {
        if (panelRoot == null || statusText == null)
            return;

        // 攻撃予測を表示している間は通常UIを出さない。
        if ((attackPreviewPanel != null &&
             attackPreviewPanel.IsOpen) ||
            gridInput == null ||
            !gridInput.HasCursor)
        {
            HidePanel();
            return;
        }

        UnitView unit =
            FindUnitAt(gridInput.CursorPosition);

        if (unit == null)
        {
            HidePanel();
            return;
        }

        UnitBattleStats stats =
            unit.State.CombatStats;

        bool statsReady = stats != null;

        int hp =
            statsReady ? stats.CurrentHP : -1;

        BattleClassMode mode =
            statsReady
                ? stats.ClassMode
                : BattleClassMode.Light;

        if (panelRoot.activeSelf &&
            displayedUnit == unit &&
            lastHP == hp &&
            lastStatsReady == statsReady &&
            (!statsReady || lastClassMode == mode))
        {
            return;
        }

        displayedUnit = unit;
        lastHP = hp;
        lastStatsReady = statsReady;
        lastClassMode = mode;

        if (portraitImage != null)
        {
            portraitImage.sprite = GetPortrait(unit);
            portraitImage.preserveAspect = true;
            portraitImage.raycastTarget = false;

            portraitImage.enabled =
                portraitImage.sprite != null;
        }

        if (statsReady)
            ShowFullStatus(unit, stats);
        else
            ShowLoadingStatus(unit);

        panelRoot.SetActive(true);
    }

    private void ShowFullStatus(
        UnitView unit,
        UnitBattleStats stats)
    {
        bool ally =
            unit.State.Team == UnitTeam.Ally;

        string team = ally
            ? "<color=#285A97>味方</color>"
            : "<color=#9A3535>敵</color>";

        string time =
            stats.ClassMode == BattleClassMode.Light
                ? "朝"
                : "夜";

        string identity =
            $"<b>{stats.CharacterName}</b>\n" +
            $"<size=75%>{stats.CurrentClassName}</size>";

        // 名前は上の行、クラスはアイコンと横並び。
        bool separated =
            nameClassText != null &&
            classNameText != null;

        string prefix =
            nameClassText == null
                ? identity + "\n\n"
                : "";

        if (separated)
        {
            nameClassText.text =
                $"<b>{stats.CharacterName}</b>";

            classNameText.text =
                stats.CurrentClassName;

            SetClassIcon(
                stats.CurrentClass != null
                    ? stats.CurrentClass.IconId
                    : null);
        }
        else
        {
            // 新しい参照が未接続なら旧表示に戻す。
            if (nameClassText != null)
                nameClassText.text = identity;

            if (classNameText != null)
                classNameText.text = "";

            SetClassIcon(null);
        }

        // 必殺率を追加。
        statusText.text =
            prefix +
            $"{team} / {time}\n\n" +
            $"<b>HP {stats.CurrentHP} / {stats.MaxHP}</b>\n" +
            $"物攻 {stats.Attack:0.##}　魔攻 {stats.Magic:0.##}\n" +
            $"物防 {stats.AttackDefense:0.##}　魔防 {stats.MagicDefense:0.##}\n" +
            $"素早さ {stats.Speed:0.##}　命中 {stats.Hit:0.##}\n" +
            $"回避 {stats.Evasion:0.##}　必殺 {stats.Critical:0.##}\n" +
            $"射程 {stats.MinAttackRange}～{stats.MaxAttackRange}";
    }

    private void ShowLoadingStatus(UnitView unit)
    {
        string characterName =
            unit.MasterData != null
                ? unit.MasterData.Name
                : unit.name;

        SetClassIcon(null);

        if (nameClassText != null)
        {
            if (classNameText != null)
            {
                nameClassText.text =
                    $"<b>{characterName}</b>";

                classNameText.text = "クラス準備中";
            }
            else
            {
                nameClassText.text =
                    $"<b>{characterName}</b>\n<size=75%>クラス準備中</size>";
            }

            statusText.text = "ステータス初期化待ち";
        }
        else
        {
            if (classNameText != null)
                classNameText.text = "";

            statusText.text =
                $"【{characterName}】\nステータス初期化待ち";
        }
    }

    /// <summary>
    /// Class.csvのCL_ICに登録したSpriteを取得する。
    /// </summary>
    private Sprite ResolveClassIcon(string iconId)
    {
        if (string.IsNullOrWhiteSpace(iconId) ||
            classIcons == null)
        {
            return null;
        }

        string key = NormalizeIconId(iconId);

        foreach (ClassIconEntry entry in classIcons)
        {
            if (entry == null ||
                entry.sprite == null ||
                string.IsNullOrWhiteSpace(entry.iconId))
            {
                continue;
            }

            if (string.Equals(
                NormalizeIconId(entry.iconId),
                key,
                StringComparison.OrdinalIgnoreCase))
            {
                return entry.sprite;
            }
        }

        return null;
    }

    private static string NormalizeIconId(string id)
    {
        string value = id.Trim();

        return int.TryParse(value, out int number)
            ? number.ToString()
            : value;
    }

    private void SetClassIcon(string iconId)
    {
        if (classIconImage == null)
            return;

        Sprite sprite = ResolveClassIcon(iconId);

        classIconImage.sprite = sprite;

        if (sprite != null &&
            !classIconImage.gameObject.activeSelf)
        {
            classIconImage.gameObject.SetActive(true);
        }

        classIconImage.preserveAspect = true;
        classIconImage.raycastTarget = false;

        // 登録がない場合は空の四角を出さない。
        classIconImage.enabled = sprite != null;
    }

    private void HidePanel()
    {
        displayedUnit = null;

        if (panelRoot != null && panelRoot.activeSelf)
            panelRoot.SetActive(false);
    }
}