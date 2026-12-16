using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class BattleLoadRestorer : MonoBehaviour
{
    [Header("セーブ管理")]
    [SerializeField] private BattleSaveManager saveManager;

    [Header("ステージ")]
    [SerializeField] private BattleStageLoader stageLoader;
    [SerializeField] private BattleGrid grid;

    [Header("ターン・昼夜")]
    [SerializeField] private TurnManager turnManager;
    [SerializeField]
    private BattleTimeOfDayController timeOfDayController;

    [Header("味方操作")]
    [SerializeField]
    private UnitSelectionController selectionController;

    [Header("敵危険範囲")]
    [SerializeField]
    private EnemyThreatRangeController threatController;

    [Header("ターン表示（任意）")]
    [SerializeField] private TMP_Text phaseText;

    [Header("開発用キー")]
    [SerializeField] private bool enableDebugLoadKey = true;

    [SerializeField, Min(1)]
    private int debugSlotNumber = 1;

    [Header("デバッグログ")]
    [SerializeField] private bool showLogs = true;

    private sealed class RestorePair
    {
        public UnitView Unit;
        public BattleSavedUnit Saved;
    }

    // ========================================
    // 開発用入力
    // ========================================

    private void Update()
    {
        if (!enableDebugLoadKey)
            return;

        Keyboard keyboard = Keyboard.current;

        if (keyboard == null)
            return;

        if (keyboard.f10Key.wasPressedThisFrame)
        {
            if (!BattleLaunchSession.CanDebugLoad)
            {
                Debug.LogWarning(
                    "新規開始後、まだ保存していません。" +
                    " F5で保存してからF10を使用してください。",
                    this);

                return;
            }

            int slot =
                BattleLaunchSession.Mode == BattleLaunchMode.Direct
                    ? debugSlotNumber
                    : BattleLaunchSession.CurrentSlot;

            RestoreSlot(slot);
        }
    }

    // ========================================
    // ロード実行
    // ========================================

    public bool RestoreSlot(int slotNumber)
    {
        if (saveManager == null ||
            stageLoader == null ||
            grid == null ||
            turnManager == null ||
            timeOfDayController == null ||
            selectionController == null)
        {
            Debug.LogError(
                "BattleLoadRestorer: Inspectorの参照が不足しています。",
                this);

            return false;
        }

        if (turnManager.CurrentPhase != BattlePhase.Player)
        {
            Debug.LogWarning(
                "ロードはPLAYER PHASE中のみ可能です。",
                this);

            return false;
        }

        if (!selectionController.CanRestoreBattleState)
        {
            Debug.LogWarning(
                "ロードする前にユニットの選択を解除してください。",
                this);

            return false;
        }

        if (!saveManager.TryReadSlot(
            slotNumber,
            out BattleSaveData data))
        {
            Debug.LogWarning(
                "ロードするセーブデータを読み込めませんでした。",
                this);

            return false;
        }

        // 復元前に全データを検証
        if (!TryBuildRestorePlan(
            data,
            out List<RestorePair> pairs,
            out BattleClassMode savedMode))
        {
            return false;
        }

        timeOfDayController.SetMode(savedMode);

        foreach (RestorePair pair in pairs)
        {
            UnitView unit = pair.Unit;

            BattleSavedUnit saved = pair.Saved;

            UnitState state = unit.State;

            UnitBattleStats stats = state.CombatStats;

            stats.SetClassMode(savedMode);

            // HP復元
            if (!stats.TryRestoreCurrentHP(saved.currentHP))
            {
                Debug.LogError(
                    $"{unit.name}: HP復元に失敗しました。",
                    unit);

                return false;
            }

            // スキル状態復元
            if (!stats.Skills.TryRestoreSnapshot(
                saved.skillState))
            {
                Debug.LogError(
                    $"{unit.name}: スキル状態復元に失敗しました。",
                    unit);

                return false;
            }

            Vector2Int savedPosition =
                new Vector2Int(saved.x, saved.y);

            // 座標・移動力・行動状態
            if (!state.RestoreFromSave(
                savedPosition,
                saved.moveRange,
                saved.hasMoved,
                saved.hasActed))
            {
                Debug.LogError(
                    $"{unit.name}: 状態復元に失敗しました。",
                    unit);

                return false;
            }

            unit.SyncPosition(grid);

            BattleUnitDefeatVisual defeatVisual =
                unit.GetComponent<BattleUnitDefeatVisual>();

            if (defeatVisual != null)
                defeatVisual.Refresh();

            if (showLogs)
            {
                Debug.Log(
                    "【ユニット復元】" +
                    $"\n名前：{stats.CharacterName}" +
                    $"\nSpawnId：{unit.SpawnId}" +
                    $"\n座標：({saved.x + 1},{saved.y + 1})" +
                    $"\nHP：{stats.CurrentHP}/{stats.MaxHP}" +
                    $"\nクラス：{stats.CurrentClassId}" +
                    $"\n移動力：{state.MoveRange}" +
                    $"\n移動済み：{state.HasMoved}" +
                    $"\n行動済み：{state.HasActed}" +
                    $"\nスキル状態：{stats.Skills.HasState}",
                    unit);
            }
        }

        // ターン復元
        if (!turnManager.TryRestorePlayerTurnForLoad(
            data.turnNumber))
        {
            Debug.LogError(
                "ターン番号の復元に失敗しました。",
                this);

            return false;
        }

        // 保存された昼夜状態を維持
        if (timeOfDayController.CurrentMode != savedMode)
        {
            Debug.LogWarning(
                "保存時の昼夜と現在のターン設定が一致しません。" +
                "セーブされた時間帯を適用します。",
                this);

            timeOfDayController.SetMode(savedMode);
        }

        if (phaseText != null)
        {
            phaseText.text =
                $"TURN {data.turnNumber}\nPLAYER PHASE";
        }

        if (threatController != null)
        {
            threatController.RefreshUnits();
        }

        BattleMapViewCamera mapCamera =
            FindFirstObjectByType<BattleMapViewCamera>();

        if (mapCamera != null)
        {
            mapCamera.RestoreBattleFocus();
        }

        Debug.Log(
            "【戦闘ロード成功】" +
            $"\nスロット：{slotNumber}" +
            $"\nステージ：{data.stageId}" +
            $"\nターン：{data.turnNumber}" +
            $"\n昼夜：{savedMode}" +
            $"\nユニット：{pairs.Count}体" +
            "\n戦闘状態を復元しました。",
            this);

        return true;
    }

    // ========================================
    // 復元計画とデータ検証
    // ========================================

    private bool TryBuildRestorePlan(
        BattleSaveData data,
        out List<RestorePair> pairs,
        out BattleClassMode savedMode)
    {
        pairs = new List<RestorePair>();

        savedMode = BattleClassMode.Light;

        if (data == null ||
            stageLoader.CurrentStage == null)
        {
            return LoadError(
                "ステージまたは保存データがありません。");
        }

        string currentStageId =
            stageLoader.CurrentStage.StageId;

        if (data.stageId != currentStageId)
        {
            return LoadError(
                $"現在のステージは{currentStageId}、" +
                $"保存データは{data.stageId}です。" +
                "別ステージへのロードは未対応です。");
        }

        if (data.gridWidth != grid.Width ||
            data.gridHeight != grid.Height)
        {
            return LoadError(
                "保存時と現在のグリッドサイズが違います。");
        }

        if (data.battlePhase != BattlePhase.Player.ToString())
        {
            return LoadError(
                "ENEMY PHASEの保存データには対応していません。");
        }

        if (data.turnNumber < 1)
        {
            return LoadError(
                "ターン番号が不正です。");
        }

        if (!Enum.TryParse(data.classMode, out savedMode))
        {
            return LoadError(
                "昼夜の保存値が不正です。");
        }

        UnitView[] currentUnits = FindCurrentUnits();

        Dictionary<string, UnitView> unitMap =
            new Dictionary<string, UnitView>(
                StringComparer.Ordinal);

        foreach (UnitView unit in currentUnits)
        {
            if (unit == null ||
                !unit.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (unit.State == null ||
                unit.MasterData == null ||
                unit.State.CombatStats == null ||
                string.IsNullOrWhiteSpace(unit.SpawnId))
            {
                return LoadError(
                    "現在のユニットに未初期化データがあります。");
            }

            if (unitMap.ContainsKey(unit.SpawnId))
            {
                return LoadError(
                    "現在のユニットのSpawnIdが重複：" +
                    unit.SpawnId);
            }

            unitMap.Add(unit.SpawnId, unit);
        }

        if (data.units == null ||
            data.units.Count != unitMap.Count)
        {
            return LoadError(
                "保存時と現在のユニット数が違います。" +
                "配置CSVの変更を確認してください。");
        }

        HashSet<string> usedIds =
            new HashSet<string>(StringComparer.Ordinal);

        HashSet<Vector2Int> usedPositions =
            new HashSet<Vector2Int>();

        foreach (BattleSavedUnit saved in data.units)
        {
            if (saved == null ||
                string.IsNullOrWhiteSpace(saved.spawnId))
            {
                return LoadError(
                    "保存ユニットのIDが不正です。");
            }

            if (!SkillRuntimeState.ValidateSnapshot(
                saved.skillState))
            {
                return LoadError(
                    "保存されたスキル状態が不正です：" +
                    saved.spawnId);
            }

            if (!usedIds.Add(saved.spawnId))
            {
                return LoadError(
                    "保存SpawnIdの重複：" + saved.spawnId);
            }

            if (!unitMap.TryGetValue(
                saved.spawnId,
                out UnitView unit))
            {
                return LoadError(
                    "保存時のユニットが見つかりません：" +
                    saved.spawnId);
            }

            UnitState state = unit.State;

            UnitBattleStats stats = state.CombatStats;

            if (unit.MasterData.Id != saved.characterId ||
                state.Team.ToString() != saved.team)
            {
                return LoadError(
                    $"{saved.spawnId}: キャラクターIDまたはTeamが違います。");
            }

            ClassData expectedClass =
                savedMode == BattleClassMode.Light
                    ? stats.LightClass
                    : stats.DarkClass;

            if (expectedClass == null ||
                expectedClass.Id != saved.currentClassId)
            {
                return LoadError(
                    $"{saved.spawnId}: クラスIDが現在のCSVと一致しません。");
            }

            if (saved.maxHP != stats.MaxHP ||
                saved.currentHP < 0 ||
                saved.currentHP > stats.MaxHP)
            {
                return LoadError(
                    $"{saved.spawnId}: HPが不正、" +
                    "またはCharacter.csvが更新されています。");
            }

            if (saved.moveRange !=
                expectedClass.MaxMovementRange)
            {
                return LoadError(
                    $"{saved.spawnId}: 移動力が現在のCSVと一致しません。");
            }

            if (saved.hasMoved && !saved.hasActed)
            {
                return LoadError(
                    $"{saved.spawnId}: 移動後の行動が未確定です。");
            }

            Vector2Int position =
                new Vector2Int(saved.x, saved.y);

            if (!grid.IsWalkable(position))
            {
                return LoadError(
                    $"{saved.spawnId}: 保存座標がグリッド外または通行不可です。");
            }

            // HP0のユニットは座標重複を許可
            if (saved.currentHP > 0 &&
                !usedPositions.Add(position))
            {
                return LoadError(
                    "生存ユニットの保存座標が重複：" +
                    position);
            }

            pairs.Add(new RestorePair
            {
                Unit = unit,
                Saved = saved
            });
        }

        return true;
    }

    private UnitView[] FindCurrentUnits()
    {
#if UNITY_2022_2_OR_NEWER
        return FindObjectsByType<UnitView>(
            FindObjectsSortMode.None);
#else
        return FindObjectsOfType<UnitView>();
#endif
    }

    private bool LoadError(string message)
    {
        Debug.LogError(
            "【戦闘ロード中止】\n" +
            message +
            "\n現在の戦闘状態は変更していません。",
            this);

        return false;
    }
}