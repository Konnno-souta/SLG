using UnityEngine;

public enum BattleLaunchMode
{
    Direct,
    NewGame,
    Continue
}

public static class BattleLaunchSession
{
    public static BattleLaunchMode Mode
    {
        get;
        private set;
    } = BattleLaunchMode.Direct;

    public static int CurrentSlot
    {
        get;
        private set;
    } = 1;

    public static string StageId
    {
        get;
        private set;
    } = "";

    private static bool continuePending;
    private static bool savedAfterNewGame;

    public static bool HasContinuePending =>
        Mode == BattleLaunchMode.Continue &&
        continuePending;

    public static bool CanDebugLoad =>
        Mode != BattleLaunchMode.NewGame ||
        savedAfterNewGame;

    // =====================================
    // 新規ゲーム
    // =====================================

    public static bool BeginNewGame(int slot)
    {
        if (!IsValidSlot(slot))
        {
            return false;
        }

        if (!StageProgressSaveSystem
            .ResetSlotForNewGame(slot))
        {
            Debug.LogError(
                $"【マップ進行初期化失敗】DATA{slot}"
            );

            return false;
        }

        Mode = BattleLaunchMode.NewGame;
        CurrentSlot = slot;
        StageId = "";

        continuePending = false;
        savedAfterNewGame = false;

        Debug.Log(
            $"【新規ゲーム要求】DATA{slot}"
        );

        return true;
    }

    // =====================================
    // コンテニュー
    // =====================================

    public static bool BeginContinue(
        int slot,
        string stageId)
    {
        if (!IsValidSlot(slot) ||
            string.IsNullOrWhiteSpace(stageId))
        {
            return false;
        }

        Mode = BattleLaunchMode.Continue;
        CurrentSlot = slot;
        StageId = stageId.Trim();

        continuePending = true;
        savedAfterNewGame = false;

        Debug.Log(
            $"【コンテニュー要求】DATA{slot}" +
            $" / StageID={StageId}"
        );

        return true;
    }

    // =====================================
    // 追加：マップ選択から戦闘IDを受け取る
    // =====================================

    public static bool SelectBattleStage(
        string stageId)
    {
        if (string.IsNullOrWhiteSpace(stageId))
        {
            Debug.LogError(
                "ステージIDが指定されていません。"
            );

            return false;
        }

        StageId = stageId.Trim();

        // マップから開始する場合は
        // 戦闘セーブの自動復元を行わない。
        continuePending = false;

        Debug.Log(
            $"【戦闘ステージ選択】StageID={StageId}"
        );

        return true;
    }

    // =====================================
    // セーブ・ロード通知
    // =====================================

    public static void NotifySaveCompleted(
        int slot)
    {
        if (slot == CurrentSlot &&
            Mode == BattleLaunchMode.NewGame)
        {
            savedAfterNewGame = true;
        }
    }

    public static void NotifyContinueRestored()
    {
        continuePending = false;
    }

    public static void Clear()
    {
        Mode = BattleLaunchMode.Direct;
        CurrentSlot = 1;
        StageId = "";

        continuePending = false;
        savedAfterNewGame = false;
    }

    private static bool IsValidSlot(int slot)
    {
        if (slot >= 1 && slot <= 3)
        {
            return true;
        }

        Debug.LogError(
            $"不正なDATA番号：{slot}"
        );

        return false;
    }
}