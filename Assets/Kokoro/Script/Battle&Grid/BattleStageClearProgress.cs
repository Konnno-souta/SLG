using System;
using UnityEngine;

public sealed class BattleStageClearProgress : MonoBehaviour
{
    [Header("システム参照")]
    [SerializeField]
    private TurnManager turnManager;

    [SerializeField]
    private BattleStageLoader stageLoader;

    private bool recorded;

    // 戦闘からマップへ戻ることを記録
    private static bool directClearReturnPending;

    [RuntimeInitializeOnLoadMethod(
        RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetDirectClearReturn()
    {
        directClearReturnPending = false;
    }

    // ========================================
    // デバッグ時の進行引き継ぎ
    // ========================================

    public static void MarkDirectMapReturn()
    {
        if (BattleLaunchSession.Mode ==
            BattleLaunchMode.Direct)
        {
            directClearReturnPending = true;
        }
    }

    public static bool ConsumeDirectClearReturn()
    {
        bool pending = directClearReturnPending;

        directClearReturnPending = false;

        return pending;
    }

    // ========================================
    // クリア記録
    // ========================================

    public void RecordClear()
    {
        // 二重記録防止
        if (recorded)
            return;

        // 参照の自動取得
        if (turnManager == null)
        {
            turnManager =
                FindFirstObjectByType<TurnManager>();
        }

        if (stageLoader == null)
        {
            stageLoader =
                FindFirstObjectByType<BattleStageLoader>();
        }

        if (turnManager == null ||
            stageLoader == null)
        {
            Debug.LogError(
                "クリア記録：参照が不足しています。",
                this);

            return;
        }

        // 実際に勝利したか確認
        if (!IsActualVictory())
        {
            Debug.LogWarning(
                "戦闘勝利時のみクリアを記録します。",
                this);

            return;
        }

        if (stageLoader.CurrentStage == null)
        {
            Debug.LogError(
                "クリア記録：ステージが取得できません。",
                this);

            return;
        }

        // CSVから実際に戦闘したIDを取得
        string id =
            (Convert.ToString(
                stageLoader.CurrentStage.StageId) ?? "")
            .Trim();

        if (id.StartsWith(
            "ST",
            StringComparison.OrdinalIgnoreCase))
        {
            id = id.Substring(2);
        }

        if (!int.TryParse(id, out int stageId))
        {
            Debug.LogError(
                $"クリア記録：不正なStageID={id}",
                this);

            return;
        }

        Debug.Log(
            $"【戦闘クリア判定】StageID={stageId}",
            this);

        // ====================================
        // ステージ6の連戦
        // ====================================

        // 前哨戦では正式クリアにしない
        if (stageId == 6)
        {
            Debug.Log(
                "【連戦】第1戦クリア。" +
                "第2戦終了まで正式クリアを保留します。",
                this);

            return;
        }

        // 第2戦の勝利でステージ6をクリア
        if (stageId == 61)
        {
            stageId = 6;

            Debug.Log(
                "【連戦】第2戦クリア。" +
                "ステージ6を正式クリアにします。",
                this);
        }

        if (stageId < 1 || stageId > 6)
        {
            Debug.LogError(
                $"クリア記録：対象外のStageID={stageId}",
                this);

            return;
        }

        // ====================================
        // Directモード
        // ====================================

        if (BattleLaunchSession.Mode ==
            BattleLaunchMode.Direct)
        {
            if (StageProgress.Data == null)
            {
                StageProgress.ResetAll();
            }

            StageProgress.CurrentStageId = stageId;

            // クリアフラグを追加
            StageProgress.SetCleared(stageId);

            // マップ帰還時にリセットしない
            MarkDirectMapReturn();

            recorded = true;

            Debug.Log(
                $"【デバッグクリア記録成功】Stage{stageId}" +
                "\nクリア済み：" +
                string.Join(
                    ", ",
                    StageProgress.Data.clearedStages) +
                "\nマップへ進行情報を引き継ぎます。",
                this);

            return;
        }

        // ====================================
        // 通常のセーブデータ
        // ====================================

        int slot = BattleLaunchSession.CurrentSlot;

        if (slot < 1 || slot > 3)
        {
            Debug.LogError(
                "クリア記録：セーブスロットが不正です。",
                this);

            return;
        }

        if (!StageProgressSaveSystem.RecordStageClear(
            slot,
            stageId))
        {
            Debug.LogError(
                "ステージクリアの保存に失敗しました。",
                this);

            return;
        }

        recorded = true;

        Debug.Log(
            "【ステージクリア記録成功】" +
            $"\nDATA：{slot}" +
            $"\nクリアStage：{stageId}" +
            "\nクリア済み：" +
            string.Join(
                ", ",
                StageProgress.Data.clearedStages),
            this);
    }

    // ========================================
    // 勝利確認
    // ========================================

    private bool IsActualVictory()
    {
        if (turnManager == null ||
            !turnManager.IsBattleFinished)
        {
            return false;
        }

        bool protagonistAlive = false;

        foreach (UnitView unit in turnManager.BattleUnits)
        {
            if (!BattleUnitLife.IsAlive(unit))
                continue;

            // 生存している敵がいたら勝利ではない
            if (unit.State.Team == UnitTeam.Enemy)
            {
                return false;
            }

            // 主人公の生存確認
            if (unit.State.Team == UnitTeam.Ally &&
                unit.MasterData != null &&
                unit.MasterData.Id == "1")
            {
                protagonistAlive = true;
            }
        }

        return protagonistAlive;
    }
}