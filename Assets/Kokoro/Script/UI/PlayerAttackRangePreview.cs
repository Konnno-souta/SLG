
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 攻撃コマンドを押す前に、
/// 現在地・移動予定地からの攻撃範囲を表示する。
/// </summary>
public sealed class PlayerAttackRangePreview : MonoBehaviour
{
    [Header("必須参照")]
    [SerializeField]
    private BattleGrid grid;

    [SerializeField]
    private GridClickInput gridInput;

    [SerializeField]
    private UnitSelectionController selectionController;

    [SerializeField]
    private AttackRangeOverlay previewOverlay;

    [Header("表示設定")]
    [SerializeField]
    private bool showPreview = true;

    [Tooltip("移動先のカーソルに合わせて攻撃範囲を表示する")]
    [SerializeField]
    private bool previewMoveDestination = true;

    // 前回の表示情報
    private UnitView lastUnit;
    private Vector2Int lastOrigin;
    private string lastClassId;
    private string lastRangeType;

    private int lastMinRange;
    private int lastMaxRange;

    private int lastGridWidth;
    private int lastGridHeight;

    private bool isVisible;

    private void Start()
    {
        if (grid == null ||
            gridInput == null ||
            selectionController == null ||
            previewOverlay == null)
        {
            Debug.LogError(
                "PlayerAttackRangePreview: " +
                "Inspectorの参照を設定してください。",
                this
            );

            enabled = false;
        }
    }

    private void LateUpdate()
    {
        // 表示できる状態か確認
        if (!showPreview ||
            !selectionController.CanShowAttackRangePreview)
        {
            HidePreview();
            return;
        }

        UnitView unit =
            selectionController.SelectedUnit;

        if (unit == null ||
            unit.State == null ||
            unit.State.CombatStats == null)
        {
            HidePreview();
            return;
        }

        UnitBattleStats stats =
            unit.State.CombatStats;

        // 基本は現在地からの攻撃範囲
        Vector2Int origin =
            unit.State.Position;

        // 移動可能なマスにカーソルがある場合、
        // 移動予定地からの攻撃範囲を計算する
        if (previewMoveDestination &&
            gridInput.InputEnabled &&
            gridInput.HasCursor)
        {
            Vector2Int cursor =
                gridInput.CursorPosition;

            if (selectionController
                .CanPreviewMoveDestination(cursor))
            {
                origin = cursor;
            }
        }

        // 前回と同じ条件なら再描画しない
        if (isVisible &&
            lastUnit == unit &&
            lastOrigin == origin &&
            lastClassId == stats.CurrentClassId &&
            lastRangeType == stats.RangeType &&
            lastMinRange == stats.MinAttackRange &&
            lastMaxRange == stats.MaxAttackRange &&
            lastGridWidth == grid.Width &&
            lastGridHeight == grid.Height)
        {
            return;
        }

        // 攻撃可能範囲を計算
        HashSet<Vector2Int> attackRange =
            AttackRangeCalculator.Calculate(
                grid,
                origin,
                stats
            );

        // 攻撃範囲を表示
        previewOverlay.ShowRange(attackRange);

        // 表示情報を保存
        lastUnit = unit;
        lastOrigin = origin;
        lastClassId = stats.CurrentClassId;
        lastRangeType = stats.RangeType;

        lastMinRange = stats.MinAttackRange;
        lastMaxRange = stats.MaxAttackRange;

        lastGridWidth = grid.Width;
        lastGridHeight = grid.Height;

        isVisible = true;
    }

    /// <summary>
    /// 攻撃範囲の予測表示を解除する。
    /// </summary>
    public void HidePreview()
    {
        if (!isVisible)
        {
            return;
        }

        if (previewOverlay != null)
        {
            previewOverlay.Clear();
        }

        lastUnit = null;
        isVisible = false;
    }

    private void OnDisable()
    {
        HidePreview();
    }
}
