using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 敵の攻撃可能性を赤い矢印で表示する。
/// 戦闘・移動・AIの処理は変更しない。
/// </summary>
public sealed class EnemyThreatLineOverlay : MonoBehaviour
{
    [Header("必須参照")]
    [SerializeField] private BattleGrid grid;
    [SerializeField] private GridClickInput gridInput;
    [SerializeField] private TurnManager turnManager;
    [SerializeField] private UnitSelectionController selectionController;

    [Header("任意参照")]
    [SerializeField] private BattleCombatCameraController combatCamera;
    [SerializeField] private EnemyThreatRangeController threatController;
    [SerializeField] private Material lineMaterial;

    [Header("表示")]
    [SerializeField] private bool showOnHover = true;
    [SerializeField] private bool syncThreatVisibility = true;
    [SerializeField] private Color directColor =
        new Color(1f, 0.16f, 0.18f, 1f);
    [SerializeField] private Color afterMoveColor =
        new Color(1f, 0.43f, 0.32f, 0.75f);

    [Header("矢印の形（マス単位）")]
    [SerializeField, Min(0.01f)] private float lineWidth = 0.16f;
    [SerializeField, Min(0f)] private float startHeight = 0.85f;
    [SerializeField, Min(0f)] private float endHeight = 0.35f;
    [SerializeField, Min(0f)] private float arcHeight = 0.7f;
    [SerializeField, Range(8, 64)] private int segments = 24;

    [Header("更新間隔（地形変化対応）")]
    [SerializeField, Min(0.05f)] private float refreshInterval = 0.25f;

    private readonly List<LineRenderer> lines = new List<LineRenderer>();
    private readonly HashSet<Vector2Int> occupied = new HashSet<Vector2Int>();
    private Material runtimeMaterial;
    private MaterialPropertyBlock colorBlock;
    private UnitView previousTarget;
    private Vector2Int previousCell;
    private float nextRefresh;
    private bool hasPrevious;

    private void Awake()
    {
        if (grid == null || gridInput == null ||
            turnManager == null || selectionController == null)
        {
            Debug.LogError("EnemyThreatLineOverlay: 必須参照が不足しています。", this);
            enabled = false;
            return;
        }

        if (combatCamera == null)
            combatCamera = FindFirstObjectByType<BattleCombatCameraController>();

        colorBlock = new MaterialPropertyBlock();
        if (lineMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                Debug.LogError("EnemyThreatLineOverlay: Line Materialを設定してください。", this);
                enabled = false;
                return;
            }
            runtimeMaterial = new Material(shader);
            lineMaterial = runtimeMaterial;
        }
    }

    private void LateUpdate()
    {
        if (turnManager.CurrentPhase != BattlePhase.Player ||
            turnManager.IsBattleFinished ||
            !selectionController.isActiveAndEnabled ||
            selectionController.IsMoving ||
            selectionController.IsAttacking ||
            selectionController.IsSkillSelectionActive ||
            (combatCamera != null && combatCamera.IsInCombat) ||
            (syncThreatVisibility && threatController != null &&
                !threatController.IsVisible))
        {
            Hide();
            return;
        }

        IReadOnlyList<UnitView> units = turnManager.BattleUnits;
        UnitView target = selectionController.SelectedUnit;

        // 未選択なら、カーソルが乗っている味方を確認。
        if (target == null && showOnHover && gridInput.HasCursor &&
            gridInput.InputEnabled)
        {
            foreach (UnitView unit in units)
            {
                if (BattleUnitLife.IsAlive(unit) &&
                    unit.State.Team == UnitTeam.Ally &&
                    unit.State.Position == gridInput.CursorPosition)
                {
                    target = unit;
                    break;
                }
            }
        }

        if (!BattleUnitLife.IsAlive(target) ||
            target.State.Team != UnitTeam.Ally)
        {
            Hide();
            return;
        }

        Vector2Int targetCell = target.State.Position;

        // 実際に移動できる候補だけをプレビューする。
        if (target == selectionController.SelectedUnit &&
            gridInput.InputEnabled && gridInput.HasCursor &&
            selectionController.CanPreviewMoveDestination(gridInput.CursorPosition))
        {
            targetCell = gridInput.CursorPosition;
        }

        // カーソル移動は即時反映し、それ以外は一定間隔で更新。
        if (hasPrevious && previousTarget == target &&
            previousCell == targetCell && Time.unscaledTime < nextRefresh)
            return;

        previousTarget = target;
        previousCell = targetCell;
        hasPrevious = true;
        nextRefresh = Time.unscaledTime + Mathf.Max(0.05f, refreshInterval);

        RefreshLines(units, target, targetCell);
    }

    private void RefreshLines(
        IReadOnlyList<UnitView> units, UnitView target, Vector2Int targetCell)
    {
        HideLines();
        occupied.Clear();

        // 移動候補を仮の位置として計算する。
        // 実際のユニットの座標・HP・行動状態は変更しない。
        foreach (UnitView unit in units)
        {
            if (!BattleUnitLife.IsAlive(unit)) continue;
            occupied.Add(unit == target ? targetCell : unit.State.Position);
        }

        int index = 0;
        foreach (UnitView enemy in units)
        {
            if (!BattleUnitLife.IsAlive(enemy) ||
                enemy.State.Team != UnitTeam.Enemy)
                continue;

            UnitBattleStats stats = enemy.State.CombatStats;
            Vector2Int origin = enemy.State.Position;
            if (stats == null || !grid.IsInside(origin)) continue;

            bool direct = AttackRangeCalculator.Calculate(grid, origin, stats)
                .Contains(targetCell);

            if (!direct)
            {
                // 既存の移動範囲計算をそのまま利用。
                var reachable = GridRangeCalculator.Calculate(
                    grid, origin, enemy.State.MoveRange,
                    cell => occupied.Contains(cell) && cell != origin);

                bool canAttackAfterMove = false;
                foreach (Vector2Int cell in reachable)
                {
                    if (AttackRangeCalculator.Calculate(grid, cell, stats)
                        .Contains(targetCell))
                    {
                        canAttackAfterMove = true;
                        break;
                    }
                }
                if (!canAttackAfterMove) continue;
            }

            DrawArrow(GetLine(index++), origin, targetCell,
                direct ? directColor : afterMoveColor);
        }
    }

    private LineRenderer GetLine(int index)
    {
        if (index < lines.Count) return lines[index];

        GameObject go = new GameObject($"EnemyThreatArrow_{index}");
        go.transform.SetParent(transform, false);

        LineRenderer line = go.AddComponent<LineRenderer>();
        line.useWorldSpace = true;
        line.alignment = LineAlignment.View;
        line.sharedMaterial = lineMaterial;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.numCornerVertices = 2;
        line.numCapVertices = 0;

        // 細い軸から矢印の先端に向かって広げる。
        line.widthCurve = new AnimationCurve(
            new Keyframe(0f, 0.35f),
            new Keyframe(0.76f, 0.55f),
            new Keyframe(0.80f, 1.65f),
            new Keyframe(1f, 0f));

        lines.Add(line);
        return line;
    }

    private void DrawArrow(LineRenderer line, Vector2Int from,
        Vector2Int to, Color color)
    {
        float size = grid.CellSize;
        Vector3 up = grid.transform.up;
        Vector3 start = grid.CellToWorld(from) + up * startHeight * size;
        Vector3 end = grid.CellToWorld(to) + up * endHeight * size;

        // キャラや地形に埋もれにくい、緩やかな弧を描く。
        int count = Mathf.Max(8, segments);
        line.positionCount = count + 1;
        line.widthMultiplier = lineWidth * size;

        for (int i = 0; i <= count; i++)
        {
            float t = (float)i / count;
            Vector3 point = Vector3.Lerp(start, end, t);
            point += up * (Mathf.Sin(t * Mathf.PI) * arcHeight * size);
            line.SetPosition(i, point);
        }

        // Materialの種類に応じて色を設定（共有Materialは変更しない）。
        colorBlock.Clear();
        bool tint = lineMaterial.HasProperty("_Color") ||
                    lineMaterial.HasProperty("_BaseColor");
        if (lineMaterial.HasProperty("_Color"))
            colorBlock.SetColor("_Color", Color.white);
        if (lineMaterial.HasProperty("_BaseColor"))
            colorBlock.SetColor("_BaseColor", Color.white);

        if (runtimeMaterial != null)
        {
            // Sprites/Defaultは頂点色に対応。
            Color faded = color;
            faded.a *= 0.45f;
            line.startColor = faded;
            line.endColor = color;
        }
        else if (tint)
        {
            // URPのCustom Materialなど、頂点色非対応でも色を出す。
            if (lineMaterial.HasProperty("_Color"))
                colorBlock.SetColor("_Color", color);
            if (lineMaterial.HasProperty("_BaseColor"))
                colorBlock.SetColor("_BaseColor", color);
            line.startColor = Color.white;
            line.endColor = Color.white;
        }
        else
        {
            line.startColor = color;
            line.endColor = color;
        }

        line.SetPropertyBlock(colorBlock);
        line.gameObject.SetActive(true);
    }

    private void HideLines()
    {
        foreach (LineRenderer line in lines)
            if (line != null) line.gameObject.SetActive(false);
    }

    private void Hide()
    {
        HideLines();
        hasPrevious = false;
        previousTarget = null;
    }

    private void OnDisable() => Hide();

    private void OnDestroy()
    {
        if (runtimeMaterial != null) Destroy(runtimeMaterial);
    }
}
