
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 連続戦闘の味方情報をシーン間で引き継ぐ。
/// </summary>
public static class BattleChainSession
{
    private sealed class CarryUnit
    {
        public int CurrentHP;
        public int MaxHP;

        public SkillRuntimeState.Snapshot SkillState;
    }

    private static readonly Dictionary<string, CarryUnit>
        carriedUnits = new();

    private static string targetStageId;
    private static int targetSlot;
    private static int carriedTurn;

    private static bool hasPending;

    public static bool HasPending => hasPending;

    [RuntimeInitializeOnLoadMethod(
        RuntimeInitializeLoadType.SubsystemRegistration)]
    public static void Clear()
    {
        carriedUnits.Clear();

        targetStageId = "";
        targetSlot = 0;
        carriedTurn = 1;

        hasPending = false;
    }

    // ========================================
    // 戦闘状態を保存
    // ========================================

    public static bool TryCapture(
        TurnManager turnManager,
        string currentStageId,
        string nextStageId)
    {
        if (turnManager == null ||
            !turnManager.IsBattleFinished)
        {
            return false;
        }

        // 今回はステージ6の連戦を対象とする
        if (currentStageId != "6" ||
            nextStageId != "61")
        {
            return false;
        }

        Clear();

        bool protagonistAlive = false;

        foreach (UnitView unit in turnManager.BattleUnits)
        {
            if (unit == null ||
                unit.State == null ||
                unit.State.CombatStats == null)
            {
                Clear();
                return false;
            }

            if (unit.State.Team == UnitTeam.Enemy)
            {
                // 敵が残っている場合は遷移しない
                if (BattleUnitLife.IsAlive(unit))
                {
                    Clear();
                    return false;
                }

                continue;
            }

            UnitBattleStats stats =
                unit.State.CombatStats;

            string characterId = stats.CharacterId;

            int hp = stats.CurrentHP;

            // 生存者のみ最大HPの20%回復
            if (hp > 0)
            {
                int recovery = Mathf.FloorToInt(
                    stats.MaxHP * 0.2f);

                hp = Mathf.Min(
                    stats.MaxHP,
                    hp + recovery);
            }

            if (characterId == "1" && hp > 0)
            {
                protagonistAlive = true;
            }

            if (carriedUnits.ContainsKey(characterId))
            {
                Debug.LogError(
                    $"【連戦】キャラクターID重複: {characterId}");

                Clear();
                return false;
            }

            carriedUnits.Add(
                characterId,
                new CarryUnit
                {
                    CurrentHP = hp,
                    MaxHP = stats.MaxHP,

                    SkillState =
                        stats.Skills.CaptureSnapshot()
                });

            Debug.Log(
                $"【連戦保存】{stats.CharacterName}" +
                $" HP:{stats.CurrentHP} → {hp}" +
                $"/{stats.MaxHP}");
        }

        if (!protagonistAlive ||
            carriedUnits.Count == 0)
        {
            Clear();
            return false;
        }

        targetStageId = nextStageId;
        targetSlot = BattleLaunchSession.CurrentSlot;
        carriedTurn = turnManager.TurnNumber;

        hasPending = true;

        Debug.Log(
            $"【連戦準備完了】" +
            $"Stage {currentStageId} → {nextStageId}" +
            $" / TURN {carriedTurn}" +
            $" / 味方 {carriedUnits.Count}体");

        return true;
    }

    // ========================================
    // 次の戦闘で状態を復元
    // ========================================

    public static bool TryApply(
        string stageId,
        IEnumerable<UnitView> units,
        out int startTurn)
    {
        startTurn = 1;

        // 通常の戦闘では何もしない
        if (!hasPending)
            return true;

        if (stageId != targetStageId ||
            targetSlot != BattleLaunchSession.CurrentSlot)
        {
            Debug.LogError(
                "【連戦】ステージまたはスロットが一致しません。");

            return false;
        }

        Dictionary<string, UnitView> destinationUnits =
            new();

        // 先に全員のデータを確認
        foreach (UnitView unit in units)
        {
            if (unit == null ||
                unit.State == null)
            {
                continue;
            }

            if (unit.State.Team != UnitTeam.Ally)
                continue;

            UnitBattleStats stats =
                unit.State.CombatStats;

            if (stats == null)
                return false;

            string id = stats.CharacterId;

            if (!carriedUnits.TryGetValue(
                id, out CarryUnit saved))
            {
                Debug.LogError(
                    $"【連戦】引継ぎデータなし: {id}");

                return false;
            }

            if (stats.MaxHP != saved.MaxHP ||
                saved.CurrentHP < 0 ||
                saved.CurrentHP > stats.MaxHP ||
                destinationUnits.ContainsKey(id) ||
                !SkillRuntimeState.ValidateSnapshot(
                    saved.SkillState))
            {
                Debug.LogError(
                    $"【連戦】引継ぎデータ不一致: {id}");

                return false;
            }

            destinationUnits.Add(id, unit);
        }

        if (destinationUnits.Count != carriedUnits.Count)
        {
            Debug.LogError(
                "【連戦】味方ユニット数が一致しません。");

            return false;
        }

        // ====================================
        // 復元を実行
        // ====================================

        foreach (var pair in destinationUnits)
        {
            UnitView unit = pair.Value;
            CarryUnit saved = carriedUnits[pair.Key];

            UnitBattleStats stats =
                unit.State.CombatStats;

            stats.TryRestoreCurrentHP(
                saved.CurrentHP);

            stats.Skills.TryRestoreSnapshot(
                saved.SkillState);

            // 新しいマップでは全員が行動可能
            unit.State.ResetAction();

            // HP0の場合は戦闘不能表示にする
            BattleUnitDefeatVisual visual =
                unit.GetComponent<BattleUnitDefeatVisual>();

            if (visual != null)
            {
                visual.Refresh();
            }

            Debug.Log(
                $"【連戦復元】{stats.CharacterName}" +
                $" HP:{stats.CurrentHP}/{stats.MaxHP}");
        }

        startTurn = carriedTurn;

        Debug.Log(
            $"【連戦引継ぎ完了】" +
            $"Stage {stageId} / TURN {startTurn}");

        // 二重適用を防止
        Clear();

        return true;
    }
}
