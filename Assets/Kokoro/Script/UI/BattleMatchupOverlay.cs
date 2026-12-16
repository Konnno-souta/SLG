using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class BattleMatchupOverlay : MonoBehaviour
{
    [Header("必須参照")]
    [SerializeField] private BattleGrid grid;
    [SerializeField] private GridClickInput gridInput;
    [SerializeField] private TurnManager turnManager;
    [SerializeField] private UnitSelectionController selectionController;

    [Header("戦闘確認UI")]
    [SerializeField] private AttackTargetPreviewPanel attackPreviewPanel;
    [SerializeField] private TMP_Text forecastLabel;

    [Header("カメラ")]
    [SerializeField] private Camera mapCamera;
    [SerializeField] private BattleCombatCameraController combatCamera;

    [Header("UI")]
    [SerializeField] private TMP_Text fontSource;

    [Header("表示設定")]
    [SerializeField] private float markerHeight = 2.5f;
    [SerializeField] private float markerWidth = 190f;
    [SerializeField] private float markerHeightUI = 72f;
    [SerializeField] private float fontSize = 22f;
    [SerializeField] private float refreshInterval = 0.2f;

    [Header("有利不利判定")]
    [SerializeField, Min(0f)]
    private float equalThreshold = 5f;

    [Header("表示色")]
    [SerializeField]
    private Color advantageColor =
        new Color32(100, 200, 255, 255);

    [SerializeField]
    private Color equalColor =
        new Color32(255, 220, 120, 255);

    [SerializeField]
    private Color disadvantageColor =
        new Color32(255, 110, 110, 255);

    [SerializeField]
    private Color backgroundColor =
        new Color32(20, 25, 35, 210);

    // ========================================
    // 有利不利の種類
    // ========================================

    public enum MatchupType
    {
        Advantage,
        Equal,
        Disadvantage
    }

    // ========================================
    // 比較結果
    // ========================================

    private struct MatchupResult
    {
        public MatchupType Type;

        public float AttackScore;

        public float DefenseScore;

        public bool HasDamageScores;
    }

    // ========================================
    // 敵の頭上に表示するUI
    // ========================================

    private sealed class Marker
    {
        public UnitView Target;

        public RectTransform Rect;

        public TMP_Text Text;
    }

    private readonly List<Marker> markers =
        new List<Marker>();

    private RectTransform overlayRect;

    private Canvas parentCanvas;

    private UnitView previousUnit;

    private Vector2Int previousCell;

    private Vector2Int previousCursor;

    private bool previousForecastOpen;

    private bool previousHasCursor;

    private bool hasPrevious;

    private float nextRefresh;

    // ========================================
    // 初期化
    // ========================================

    private void Awake()
    {
        overlayRect = GetComponent<RectTransform>();

        parentCanvas = GetComponentInParent<Canvas>();

        if (mapCamera == null)
        {
            mapCamera = Camera.main;
        }

        if (combatCamera == null)
        {
            combatCamera =
                FindFirstObjectByType<BattleCombatCameraController>();
        }

        if (grid == null ||
            gridInput == null ||
            turnManager == null ||
            selectionController == null ||
            overlayRect == null ||
            parentCanvas == null ||
            mapCamera == null ||
            fontSource == null ||
            fontSource.font == null)
        {
            Debug.LogError(
                "BattleMatchupOverlayの参照が不足しています。",
                this
            );

            enabled = false;

            return;
        }

        if (parentCanvas.renderMode ==
            RenderMode.WorldSpace)
        {
            Debug.LogError(
                "BattleMatchupOverlayはScreen Space Canvasに配置してください。",
                this
            );

            enabled = false;

            return;
        }

        HideAll();
    }

    // ========================================
    // 毎フレーム処理
    // ========================================

    private void LateUpdate()
    {
        if (turnManager.CurrentPhase != BattlePhase.Player ||
            turnManager.IsBattleFinished ||
            !selectionController.isActiveAndEnabled ||
            selectionController.IsMoving ||
            selectionController.IsAttacking ||
            selectionController.IsSkillSelectionActive ||
            (combatCamera != null &&
             combatCamera.IsInCombat))
        {
            HideAll();

            return;
        }

        UnitView selected =
            selectionController.SelectedUnit;

        // 味方を選択しているときだけ表示する。
        if (!BattleUnitLife.IsAlive(selected) ||
            selected.State.Team != UnitTeam.Ally ||
            selected.State.HasActed)
        {
            HideAll();

            return;
        }

        Vector2Int selectedCell =
            selected.State.Position;

        bool forecastOpen =
            attackPreviewPanel != null &&
            attackPreviewPanel.IsOpen;

        bool hasCursor = gridInput.HasCursor;

        Vector2Int cursorCell =
            gridInput.CursorPosition;

        // ====================================
        // 移動候補の位置を仮の座標として使用
        // ====================================

        if (!forecastOpen &&
            gridInput.InputEnabled &&
            hasCursor &&
            selectionController.CanPreviewMoveDestination(
                cursorCell))
        {
            selectedCell = cursorCell;
        }

        // ====================================
        // 比較結果の更新判定
        // ====================================

        bool needsRefresh =
            !hasPrevious ||
            previousUnit != selected ||
            previousCell != selectedCell ||
            previousForecastOpen != forecastOpen ||
            previousHasCursor != hasCursor ||
            previousCursor != cursorCell ||
            Time.unscaledTime >= nextRefresh;

        if (needsRefresh)
        {
            previousUnit = selected;

            previousCell = selectedCell;

            previousCursor = cursorCell;

            previousForecastOpen = forecastOpen;

            previousHasCursor = hasCursor;

            hasPrevious = true;

            nextRefresh =
                Time.unscaledTime +
                Mathf.Max(0.05f, refreshInterval);

            RefreshMatchups(
                selected,
                selectedCell,
                forecastOpen
            );
        }

        // カメラ移動中も位置だけは毎フレーム更新。
        UpdateMarkerPositions();
    }

    // ========================================
    // 全敵との有利不利を計算
    // ========================================

    private void RefreshMatchups(
        UnitView ally,
        Vector2Int allyCell,
        bool forecastOpen)
    {
        HideMarkers();

        HideForecast();

        IReadOnlyList<UnitView> units =
            turnManager.BattleUnits;

        UnitBattleStats allyStats =
            ally.State.CombatStats;

        // 味方が仮の移動先から攻撃できる範囲。
        HashSet<Vector2Int> allyRange =
            AttackRangeCalculator.Calculate(
                grid,
                allyCell,
                allyStats
            );

        int markerIndex = 0;

        foreach (UnitView enemy in units)
        {
            if (!BattleUnitLife.IsAlive(enemy) ||
                enemy.State.Team != UnitTeam.Enemy)
            {
                continue;
            }

            if (!TryCalculateMatchup(
                ally,
                enemy,
                out MatchupResult result))
            {
                continue;
            }

            // =================================
            // 現在位置での射程確認
            // =================================

            bool allyCanAttack =
                allyRange.Contains(
                    enemy.State.Position
                );

            HashSet<Vector2Int> enemyRange =
                AttackRangeCalculator.Calculate(
                    grid,
                    enemy.State.Position,
                    enemy.State.CombatStats
                );

            bool enemyCanAttack =
                enemyRange.Contains(allyCell);

            // =================================
            // 敵の頭上に表示
            // =================================

            Marker marker =
                GetMarker(markerIndex++);

            marker.Target = enemy;

            marker.Text.color =
                GetMatchupColor(result.Type);

            string attackRangeText =
                allyCanAttack ? "○" : "×";

            string enemyRangeText =
                enemyCanAttack ? "○" : "×";

            string damageText = result.HasDamageScores
                              ? $"与{result.AttackScore:0}% " +
                              $"被{result.DefenseScore:0}%"
                              : "与― 被―";

            marker.Text.text =
                $"<b>相性：{GetMatchupText(result.Type)}</b>\n" +
                $"<size=75%>{damageText}</size>\n" +
                $"<size=65%>自射程{attackRangeText} " +
                $"敵射程{enemyRangeText}</size>";

            marker.Rect.gameObject.SetActive(true);

            // =================================
            // 戦闘確認画面に表示
            // =================================

            if (forecastOpen &&
                gridInput.HasCursor &&
                allyCanAttack &&
                enemy.State.Position ==
                gridInput.CursorPosition)
            {
                ShowForecast(result);
            }
        }
    }

    // ========================================
    // 有利不利計算
    // ========================================


    private bool TryCalculateMatchup(
        UnitView ally,
        UnitView enemy,
        out MatchupResult result)
    {
        result = default;

        if (!BattleUnitLife.IsAlive(ally) ||
            !BattleUnitLife.IsAlive(enemy))
        {
            return false;
        }

        UnitBattleStats allyStats =
            ally.State.CombatStats;

        UnitBattleStats enemyStats =
            enemy.State.CombatStats;

        if (allyStats == null ||
            enemyStats == null)
        {
            return false;
        }

        // ========================================
        // CSVによる正式なクラス相性判定
        // ========================================

        if (!ClassCompatibility.TryGet(
            allyStats,
            enemyStats,
            out ClassCompatibilityType compatibility))
        {
            return false;
        }

        switch (compatibility)
        {
            case ClassCompatibilityType.Advantage:

                result.Type = MatchupType.Advantage;
                break;

            case ClassCompatibilityType.Disadvantage:

                result.Type = MatchupType.Disadvantage;
                break;

            default:

                result.Type = MatchupType.Equal;
                break;
        }

        // ========================================
        // 味方から敵へのダメージ予測
        // ========================================

        if (!BattleAttackExecutor.TryPreview(
            ally,
            enemy,
            out BattleAttackPreview allyAttack))
        {
            return true;
        }

        // ========================================
        // 敵から味方へのダメージ予測
        // ========================================

        if (!BattleAttackExecutor.TryPreview(
            enemy,
            ally,
            out BattleAttackPreview enemyAttack))
        {
            return true;
        }

        // かばうなどによる攻撃対象変更の確認
        if ((allyAttack.ActualDefender != null &&
             allyAttack.ActualDefender != enemy) ||
            (enemyAttack.ActualDefender != null &&
             enemyAttack.ActualDefender != ally))
        {
            return true;
        }

        // 与えるHP減少割合
        result.AttackScore =
            CalculateDamageScore(
                allyAttack,
                enemyStats.CurrentHP
            );

        // 受けるHP減少割合
        result.DefenseScore =
            CalculateDamageScore(
                enemyAttack,
                allyStats.CurrentHP
            );

        result.HasDamageScores = true;

        return true;
    }


    // ========================================
    // ダメージをHP減少割合に変換
    // ========================================

    private static float CalculateDamageScore(
        BattleAttackPreview attack,
        int targetHP)
    {
        if (targetHP <= 0)
        {
            return 0f;
        }

        float hitProbability =
            Mathf.Clamp01(
                attack.HitRate / 100f
            );

        // 通常命中時の予測ダメージに
        // 命中確率を掛ける。
        //
        // 必殺100%の場合は既存予測に含まれる。
        // それ以外の必殺抽選は比較に含めない。
        float damage =
            attack.AppliedDamage *
            hitProbability;

        return Mathf.Clamp(
            damage / targetHP * 100f,
            0f,
            100f
        );
    }

    // ========================================
    // 表示文字
    // ========================================

    private static string GetMatchupText(
        MatchupType type)
    {
        switch (type)
        {
            case MatchupType.Advantage:
                return "▲ 有利";

            case MatchupType.Disadvantage:
                return "▼ 不利";

            default:
                return "＝ 互角";
        }
    }

    // ========================================
    // 表示色
    // ========================================

    private Color GetMatchupColor(
        MatchupType type)
    {
        switch (type)
        {
            case MatchupType.Advantage:
                return advantageColor;

            case MatchupType.Disadvantage:
                return disadvantageColor;

            default:
                return equalColor;
        }
    }

    // ========================================
    // マーカーの生成・再利用
    // ========================================

    private Marker GetMarker(int index)
    {
        if (index < markers.Count)
        {
            return markers[index];
        }

        GameObject root = new GameObject(
            $"MatchupMarker_{index}",
            typeof(RectTransform),
            typeof(Image)
        );

        root.transform.SetParent(
            overlayRect,
            false
        );

        RectTransform rect =
            root.GetComponent<RectTransform>();

        rect.anchorMin =
            new Vector2(0.5f, 0.5f);

        rect.anchorMax =
            new Vector2(0.5f, 0.5f);

        rect.pivot =
            new Vector2(0.5f, 0.5f);

        rect.sizeDelta =
            new Vector2(
                markerWidth,
                markerHeightUI
            );

        // ====================================
        // 背景
        // ====================================

        Image background =
            root.GetComponent<Image>();

        background.color = backgroundColor;

        // マウス操作の邪魔をしない。
        background.raycastTarget = false;

        // ====================================
        // テキスト生成
        // ====================================

        GameObject textObject = new GameObject(
            "MatchupText",
            typeof(RectTransform)
        );

        textObject.transform.SetParent(
            root.transform,
            false
        );

        TextMeshProUGUI text =
            textObject.AddComponent<TextMeshProUGUI>();

        // 既存の日本語対応フォントを利用。
        text.font = fontSource.font;

        text.fontSize = fontSize;

        text.richText = true;

        text.alignment =
            TextAlignmentOptions.Center;

        text.raycastTarget = false;

        text.enableWordWrapping = false;

        RectTransform textRect =
            text.rectTransform;

        textRect.anchorMin = Vector2.zero;

        textRect.anchorMax = Vector2.one;

        textRect.offsetMin =
            new Vector2(4f, 2f);

        textRect.offsetMax =
            new Vector2(-4f, -2f);

        Marker marker = new Marker
        {
            Rect = rect,
            Text = text
        };

        markers.Add(marker);

        root.SetActive(false);

        return marker;
    }

    // ========================================
    // 敵の頭上へUIを追従
    // ========================================

    private void UpdateMarkerPositions()
    {
        if (mapCamera == null ||
            overlayRect == null)
        {
            return;
        }

        Camera uiCamera =
            parentCanvas.renderMode ==
            RenderMode.ScreenSpaceOverlay
                ? null
                : parentCanvas.worldCamera;

        foreach (Marker marker in markers)
        {
            if (!BattleUnitLife.IsAlive(
                marker.Target))
            {
                marker.Rect.gameObject.SetActive(false);

                continue;
            }

            Vector3 worldPosition =
                marker.Target.transform.position +
                Vector3.up * markerHeight;

            Vector3 viewport =
                mapCamera.WorldToViewportPoint(
                    worldPosition
                );

            // カメラの外にいる敵は表示しない。
            if (viewport.z <= 0f ||
                viewport.x < 0f ||
                viewport.x > 1f ||
                viewport.y < 0f ||
                viewport.y > 1f)
            {
                marker.Rect.gameObject.SetActive(false);

                continue;
            }

            Vector3 screenPosition =
                mapCamera.WorldToScreenPoint(
                    worldPosition
                );

            if (!RectTransformUtility
                .ScreenPointToLocalPointInRectangle(
                    overlayRect,
                    screenPosition,
                    uiCamera,
                    out Vector2 localPoint))
            {
                marker.Rect.gameObject.SetActive(false);

                continue;
            }

            marker.Rect.localPosition =
                new Vector3(
                    localPoint.x,
                    localPoint.y,
                    0f
                );

            marker.Rect.gameObject.SetActive(true);
        }
    }

    // ========================================
    // 戦闘確認画面
    // ========================================

    private void ShowForecast(
    MatchupResult result)
    {
        if (forecastLabel == null)
        {
            return;
        }

        forecastLabel.color =
            GetMatchupColor(result.Type);

        forecastLabel.text =
            $"相性：{GetMatchupText(result.Type)}";

        forecastLabel.raycastTarget = false;

        forecastLabel.gameObject.SetActive(true);
    }

    private void HideForecast()
    {
        if (forecastLabel != null)
        {
            forecastLabel.gameObject.SetActive(false);
        }
    }

    // ========================================
    // 非表示処理
    // ========================================

    private void HideMarkers()
    {
        foreach (Marker marker in markers)
        {
            marker.Target = null;

            if (marker.Rect != null)
            {
                marker.Rect.gameObject.SetActive(false);
            }
        }
    }

    private void HideAll()
    {
        HideMarkers();

        HideForecast();

        previousUnit = null;

        hasPrevious = false;
    }

    private void OnDisable()
    {
        HideAll();
    }
}