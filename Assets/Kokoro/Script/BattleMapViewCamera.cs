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

    private float zoom;
    private float desiredZoom;
    private float zoomVelocity;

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
                FindFirstObjectByType<BattleCombatCameraController>();
        }
    }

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

            zoom = desiredZoom =
                Mathf.Clamp(initialZoom, lower, upper);

            initialized = true;
        }

        // マウスホイールでズーム。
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
            Mathf.Clamp(desiredZoom, lower, upper);

        // 行動する敵が画面外にいる場合、
        // 移動を見逃さないようすぐに映す。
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

        // カメラ追従。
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

        Quaternion rotation = Quaternion.Euler(
            pitch,
            grid.transform.eulerAngles.y + yaw,
            0f
        );

        float cellSize = grid.CellSize;
        float halfViewSize = zoom * cellSize;

        targetCamera.orthographicSize =
            halfViewSize;

        float distance;

        // 投影方式切り替え。
        if (usePerspectiveMap)
        {
            targetCamera.orthographic = false;

            float fov =
                Mathf.Clamp(mapFieldOfView, 15f, 60f);

            targetCamera.fieldOfView = fov;

            float halfAngle =
                fov * 0.5f * Mathf.Deg2Rad;

            distance =
                halfViewSize / Mathf.Tan(halfAngle);
        }
        else
        {
            targetCamera.orthographic = true;

            distance =
                cameraDistance * cellSize;
        }

        targetCamera.transform.SetPositionAndRotation(
            focus - rotation * Vector3.forward * distance,
            rotation
        );
    }

    // =====================================
    // 画面内に敵がいるか確認
    // =====================================

    private bool IsVisible(Vector3 worldPosition)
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
            world = activeEnemy.transform.position;
        }
        else if (enemyPhase && initialized)
        {
            // 次の敵が決まるまでカメラ位置を維持。
            world = focus;
        }
        else if (gridInput != null &&
                 gridInput.HasCursor &&
                 grid.IsInside(gridInput.CursorPosition))
        {
            world =
                grid.CellToWorld(gridInput.CursorPosition);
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
            world = grid.CellToWorld(
                new Vector2Int(
                    grid.Width / 2,
                    grid.Height / 2
                )
            );
        }

        // マップの範囲内に制限。
        Vector3 local =
            grid.transform.InverseTransformPoint(world);

        float half = grid.CellSize * 0.5f;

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