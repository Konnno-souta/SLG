using System.Collections;
using UnityEngine;

public sealed class BattleContinueStartup
    : MonoBehaviour
{
    [Header("必須参照")]
    [SerializeField]
    private TurnManager turnManager;

    [SerializeField]
    private UnitSelectionController selectionController;

    [SerializeField]
    private BattleLoadRestorer loadRestorer;

    // 復元処理が終了したか。
    public bool IsRestoreFinished
    {
        get;
        private set;
    }

    // 復元処理に成功したか。
    public bool RestoreSucceeded
    {
        get;
        private set;
    }

    private IEnumerator Start()
    {
        IsRestoreFinished = false;
        RestoreSucceeded = false;

        try
        {
            // 新規開始ならロードしない。
            if (!BattleLaunchSession.HasContinuePending)
            {
                yield break;
            }

            int slot =
                BattleLaunchSession.CurrentSlot;

            Debug.Log(
                $"【CONTINUE準備開始】DATA{slot}",
                this
            );

            if (turnManager == null ||
                selectionController == null ||
                loadRestorer == null)
            {
                Debug.LogError(
                    "BattleContinueStartupの" +
                    "Inspector参照が不足しています。",
                    this
                );

                yield break;
            }

            // CSV配置とターン管理の初期化を待つ。
            const int MaxWaitFrames = 300;

            for (int i = 0;
                 i < MaxWaitFrames;
                 i++)
            {
                if (turnManager.CurrentPhase ==
                        BattlePhase.Player &&
                    !turnManager.IsBattleFinished &&
                    selectionController.CanRestoreBattleState)
                {
                    bool success =
                        loadRestorer.RestoreSlot(slot);

                    RestoreSucceeded = success;

                    if (success)
                    {
                        BattleLaunchSession
                            .NotifyContinueRestored();

                        Debug.Log(
                            $"【CONTINUE復元成功】DATA{slot}" +
                            $"\nTURN {turnManager.TurnNumber}",
                            this
                        );
                    }
                    else
                    {
                        Debug.LogError(
                            $"【CONTINUE復元失敗】DATA{slot}" +
                            "\nセーブデータのステージID・" +
                            "配置情報・ロード条件を" +
                            "確認してください。",
                            this
                        );
                    }

                    yield break;
                }

                yield return null;
            }

            Debug.LogError(
                "【CONTINUE復元失敗】" +
                "戦闘Sceneの初期化が完了しませんでした。",
                this
            );
        }
        finally
        {
            // 失敗時にも待機処理を終了させる。
            IsRestoreFinished = true;
        }
    }
}