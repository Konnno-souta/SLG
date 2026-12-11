using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(100)]
public sealed class BattleMapViewCamera : MonoBehaviour
{
    [Header("参照")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private BattleGrid grid;
    [SerializeField] private GridClickInput gridInput;
    [SerializeField] private UnitSelectionController selectionController;
    [SerializeField] private BattleCombatCameraController combatCamera;
    [SerializeField] private TurnManager turnManager;

    [Header("初期カメラ")]
    [SerializeField]
    private bool focusProtagonistOnStart = true;

    [SerializeField]
    private bool focusProtagonistOnLoad = true;

    [SerializeField]
    private string protagonistCharacterId = "1";

    [SerializeField]
    private bool showFocusLogs = true;

    [Header("マップ視点")]
    [SerializeField, Range(30f, 85f)]
    private float pitch = 40f;

    [SerializeField]
    private float yaw = 15f;

    [SerializeField]
    private bool usePerspectiveMap = true;

    [SerializeField, Range(15f, 60f)]
    private float mapFieldOfView = 28f;

    [SerializeField, Min(1f)]
    private float cameraDistance = 25f;

    [Header("ズーム")]
    [SerializeField, Min(1f)]
    private float initialZoom = 5f;

    [SerializeField, Min(1f)]
    private float minZoom = 3.5f;

    [SerializeField, Min(1f)]
    private float maxZoom = 10f;

    [SerializeField, Min(0.1f)]
    private float zoomStep = 0.75f;

    [SerializeField]
    private bool enableWheelZoom = true;

    [Header("追従")]
    [SerializeField, Min(0.01f)]
    private float followSmoothTime = 0.12f;

    [SerializeField, Min(0.01f)]
    private float zoomSmoothTime = 0.12f;

    [Header("敵フェーズの追従")]
    [SerializeField]
    private bool followEnemy = true;

    [SerializeField, Min(0.01f)]
    private float enemyFollowSmoothTime = 0.10f;

    [Tooltip("画面外の敵は即座にカメラを合わせる")]
    [SerializeField]
    private bool snapToOffscreenEnemy = true;

    private UnitView previousEnemy;

    private bool initialized;

    private Vector3 focus;
    private Vector3 focusVelocity;

    public Camera TargetCamera => targetCamera;

    public Vector3 FocusPosition => focus;

    private float zoom;
    private float desiredZoom;
    private float zoomVelocity;

    // =====================================
    // 初期化
    // =====================================

    private void Awake()
    {
        if (targetCamera == null)
            targetCamera = GetComponent<Camera>();

        if (targetCamera == null)
            targetCamera = Camera.main;

        if (gridInput == null)
        {
            gridInput =
                FindFirstObjectByType<GridClickInput>();
        }

        if (turnManager == null)
        {
            turnManager =
                FindFirstObjectByType<TurnManager>();
        }

        if (combatCamera == null)
        {
            combatCamera =
                FindFirstObjectByType
                    <BattleCombatCameraController>();
        }

        if (grid == null)
        {
            grid =
                FindFirstObjectByType<BattleGrid>();
        }

        if (selectionController == null)
        {
            selectionController =
                FindFirstObjectByType
                    <UnitSelectionController>();
        }
    }

    // =====================================
    // 戦闘開始時のカメラ
    // =====================================

    public void InitializeBattleFocus()
    {
        if (!focusProtagonistOnStart)
        {
            return;
        }

        if (BattleLaunchSession.HasContinuePending)
        {
            // CONTINUEでは初期配置ではなく、
            // 保存データの復元完了後に合わせる。
            return;
        }

        FocusOnProtagonist(true);
    }

    // =====================================
    // ロード完了時のカメラ
    // =====================================

    public void RestoreBattleFocus()
    {
        if (!focusProtagonistOnLoad)
        {
            return;
        }

        FocusOnProtagonist(true);
    }

    // =====================================
    // 主人公を検索
    // =====================================

    public bool FocusOnProtagonist(
        bool resetZoom = false)
    {
        if (turnManager == null)
        {
            return false;
        }

        foreach (UnitView unit in turnManager.BattleUnits)
        {
            if (!BattleUnitLife.IsAlive(unit) ||
                unit.MasterData == null)
            {
                continue;
            }

            if (unit.State.Team != UnitTeam.Ally)
            {
                continue;
            }

            if (unit.MasterData.Id !=
                protagonistCharacterId)
            {
                continue;
            }

            bool success = SnapToUnit(
                unit,
                resetZoom
            );

            if (success && showFocusLogs)
            {
                Debug.Log(
                    "【カメラ初期位置】" +
                    unit.State.CombatStats.CharacterName +
                    $" / 座標：{unit.State.Position}",
                    unit
                );
            }

            return success;
        }

        if (showFocusLogs)
        {
            Debug.LogWarning(
                "BattleMapViewCamera: " +
                "生存している主人公が見つかりません。",
                this
            );
        }

        return false;
    }

    // =====================================
    // 指定ユニットへ即座にカメラを移動
    // =====================================

    public bool SnapToUnit(
        UnitView unit,
        bool resetZoom = false)
    {
        if (targetCamera == null ||
            grid == null ||
            gridInput == null ||
            !BattleUnitLife.IsAlive(unit))
        {
            return false;
        }

        if (combatCamera != null &&
            combatCamera.IsInCombat)
        {
            return false;
        }

        Vector2Int position =
            unit.State.Position;

        if (!grid.IsInside(position))
        {
            return false;
        }

        // カーソルの位置も同期する。
        if (!gridInput.TrySetCursorPosition(position))
        {
            return false;
        }

        // カメラの注視位置を即座に変更。
        focus =
            grid.CellToWorld(position);

        focusVelocity =
            Vector3.zero;

        previousEnemy = null;

        // ズームの初期化。
        if (!initialized || resetZoom)
        {
            InitializeZoom();
        }

        initialized = true;

        // LateUpdateを待たずに反映する。
        ApplyCameraTransform();

        return true;
    }

    // =====================================
    // ズーム初期化
    // =====================================

    private void InitializeZoom()
    {
        float lower =
            Mathf.Max(1f, minZoom);

        float upper =
            Mathf.Max(lower, maxZoom);

        zoom = desiredZoom =
            Mathf.Clamp(
                initialZoom,
                lower,
                upper
            );

        zoomVelocity = 0f;
    }

    // =====================================
    // 毎フレーム更新
    // =====================================

    private void LateUpdate()
    {
        if (targetCamera == null || grid == null)
            return;

        // 戦闘演出中は既存のカメラを使用。
        if (combatCamera != null &&
            combatCamera.IsInCombat)
        {
            return;
        }

        if (Time.deltaTime <= 0f)
            return;

        // 敵フェーズか確認。
        bool enemyPhase =
            followEnemy &&
            turnManager != null &&
            turnManager.CurrentPhase ==
                BattlePhase.Enemy;

        UnitView activeEnemy =
            enemyPhase
                ? turnManager.ActiveEnemyUnit
                : null;

        Vector3 destination =
            GetFocus(enemyPhase, activeEnemy);

        float lower = Mathf.Max(1f, minZoom);
        float upper = Mathf.Max(lower, maxZoom);

        if (!initialized)
        {
            focus = destination;

            InitializeZoom();

            initialized = true;
        }

        // =================================
        // マウスホイールによるズーム
        // =================================

        if (enableWheelZoom && Mouse.current != null)
        {
            float wheel =
                Mouse.current.scroll.ReadValue().y;

            if (Mathf.Abs(wheel) > 0.01f)
            {
                desiredZoom -=
                    Mathf.Sign(wheel) * zoomStep;
            }
        }

        desiredZoom =
            Mathf.Clamp(
                desiredZoom,
                lower,
                upper
            );

        // =================================
        // 画面外の敵への即時追従
        // =================================

        if (activeEnemy != null &&
            activeEnemy != previousEnemy &&
            snapToOffscreenEnemy &&
            !IsVisible(activeEnemy.transform.position))
        {
            focus = destination;

            focusVelocity = Vector3.zero;
        }

        previousEnemy = activeEnemy;

        float smoothTime =
            activeEnemy != null
                ? enemyFollowSmoothTime
                : followSmoothTime;

        // =================================
        // 滑らかなカメラ追従
        // =================================

        focus = Vector3.SmoothDamp(
            focus,
            destination,
            ref focusVelocity,
            smoothTime
        );

        zoom = Mathf.SmoothDamp(
            zoom,
            desiredZoom,
            ref zoomVelocity,
            zoomSmoothTime
        );

        ApplyCameraTransform();
    }

    // =====================================
    // カメラの位置・角度・投影方式を反映
    // =====================================

    private void ApplyCameraTransform()
    {
        Quaternion rotation = Quaternion.Euler(
            pitch,
            grid.transform.eulerAngles.y + yaw,
            0f
        );

        float cellSize =
            grid.CellSize;

        float halfViewSize =
            zoom * cellSize;

        targetCamera.orthographicSize =
            halfViewSize;

        float distance;

        if (usePerspectiveMap)
        {
            targetCamera.orthographic = false;

            float fov =
                Mathf.Clamp(
                    mapFieldOfView,
                    15f,
                    60f
                );

            targetCamera.fieldOfView = fov;

            float halfAngle =
                fov * 0.5f * Mathf.Deg2Rad;

            distance =
                halfViewSize /
                Mathf.Tan(halfAngle);
        }
        else
        {
            targetCamera.orthographic = true;

            distance =
                cameraDistance * cellSize;
        }

        targetCamera.transform.SetPositionAndRotation(
            focus -
            rotation * Vector3.forward * distance,
            rotation
        );
    }

    // =====================================
    // 画面内に敵がいるか確認
    // =====================================

    private bool IsVisible(
        Vector3 worldPosition)
    {
        Vector3 v =
            targetCamera.WorldToViewportPoint(
                worldPosition +
                Vector3.up * grid.CellSize * 0.5f
            );

        return v.z > 0f &&
               v.x >= 0.08f &&
               v.x <= 0.92f &&
               v.y >= 0.08f &&
               v.y <= 0.92f;
    }

    // =====================================
    // カメラの追従対象を取得
    // =====================================

    private Vector3 GetFocus(
        bool enemyPhase,
        UnitView activeEnemy)
    {
        Vector3 world;

        // 敵フェーズ中は行動中の敵を優先。
        if (activeEnemy != null)
        {
            world =
                activeEnemy.transform.position;
        }
        else if (enemyPhase && initialized)
        {
            // 次の敵が決まるまで位置を維持。
            world = focus;
        }
        else if (gridInput != null &&
                 gridInput.HasCursor &&
                 grid.IsInside(gridInput.CursorPosition))
        {
            world =
                grid.CellToWorld(
                    gridInput.CursorPosition
                );
        }
        else if (selectionController != null &&
                 selectionController.SelectedUnit != null)
        {
            world =
                selectionController.SelectedUnit
                    .transform.position;
        }
        else if (initialized)
        {
            world = focus;
        }
        else
        {
            world =
                grid.CellToWorld(
                    new Vector2Int(
                        grid.Width / 2,
                        grid.Height / 2
                    )
                );
        }

        // =================================
        // マップの範囲内に制限
        // =================================

        Vector3 local =
            grid.transform.InverseTransformPoint(
                world
            );

        float half =
            grid.CellSize * 0.5f;

        local.x = Mathf.Clamp(
            local.x,
            half,
            grid.Width * grid.CellSize - half
        );

        local.z = Mathf.Clamp(
            local.z,
            half,
            grid.Height * grid.CellSize - half
        );

        local.y = 0f;

        return grid.transform.TransformPoint(local);
    }
}