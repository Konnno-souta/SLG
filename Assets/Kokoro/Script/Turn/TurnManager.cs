using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

public enum BattlePhase
{
    None,
    Player,
    Enemy
}

public sealed class TurnManager : MonoBehaviour
{
    [Header("システム参照")]
    [SerializeField] private GridClickInput gridInput;

    [SerializeField]
    private UnitSelectionController selectionController;

    [Header("フェーズ表示（任意）")]
    [SerializeField] private TMP_Text phaseText;

    [Header("敵フェーズ")]
    [SerializeField, Min(0f)]
    private float enemyActionDelay = 0.3f;

    [Header("敵AI")]
    [SerializeField]
    private EnemyAiMovementController enemyAiMovementController;

    [Header("戦闘結果UI")]
    [SerializeField] private GameObject stageClearPanel;
    [SerializeField] private GameObject gameOverPanel;

    [Header("クリア演出")]
    [SerializeField]
    private StageClearPanel stageClearPresentation;

    [Header("戦闘開始演出")]
    [SerializeField] private BattleStartIntro battleStartIntro;

    private bool hasPlayedBattleIntro;

    [Header("戦闘カメラ")]
    [SerializeField]
    private BattleCombatCameraController combatCamera;

    [Header("昼夜切り替え演出")]
    [SerializeField] private DayNightWheelUI dayNightWheelUI;

    [Header("フェーズ切り替え演出")]
    [SerializeField] private PhaseTransitionUI phaseTransitionUI;

    private const string ProtagonistCharacterId = "1";

    public BattlePhase CurrentPhase { get; private set; } =
        BattlePhase.None;

    public int TurnNumber { get; private set; } = 1;

    private bool isChangingPhase;
    private bool isBattleFinished;

    public bool IsBattleFinished => isBattleFinished;

    private readonly List<UnitView> battleUnits =
        new List<UnitView>();

    public IReadOnlyList<UnitView> BattleUnits =>
        battleUnits.AsReadOnly();

    public event Action<BattlePhase, int> PhaseChanged;

    public UnitView ActiveEnemyUnit { get; private set; }

    // ========================================
    // 初期化
    // ========================================

    private void Awake()
    {
        if (stageClearPanel != null)
            stageClearPanel.SetActive(false);

        if (gameOverPanel != null)
            gameOverPanel.SetActive(false);
    }

    private IEnumerator Start()
    {
        if (gridInput == null ||
            selectionController == null)
        {
            Debug.LogError(
                "TurnManagerの参照が不足しています。",
                this);

            enabled = false;
            yield break;
        }

        SetPlayerControlEnabled(false);

        // ユニット生成を待つ
        yield return null;

        BattleStatsInitializer initializer =
            FindFirstObjectByType<BattleStatsInitializer>();

        if (initializer != null)
        {
            initializer.InitializeExistingUnits();
        }

        RefreshUnits();

        // ====================================
        // 連戦の引き継ぎ
        // ====================================

        int startTurn = 1;

        if (BattleChainSession.HasPending)
        {
            BattleStageLoader loader =
                FindFirstObjectByType<BattleStageLoader>();

            if (loader == null ||
                loader.CurrentStage == null ||
                !BattleChainSession.TryApply(
                    loader.CurrentStage.StageId,
                    battleUnits,
                    out startTurn))
            {
                Debug.LogError(
                    "連戦データの復元に失敗しました。",
                    this);

                SetPlayerControlEnabled(false);

                enabled = false;
                yield break;
            }

            RefreshUnits();
        }

        int allyCount = CountUnits(UnitTeam.Ally);
        int enemyCount = CountUnits(UnitTeam.Enemy);

        if (allyCount == 0)
        {
            Debug.LogError(
                "TurnManager: 味方ユニットがいません。",
                this);

            enabled = false;
            yield break;
        }

        if (!HasProtagonist())
        {
            Debug.LogError(
                "TurnManager: 主人公のクラン" +
                "（Character_ID=1）が見つかりません。" +
                "Stage_CharaLayout.csvを確認してください。",
                this);

            enabled = false;
            yield break;
        }

        Debug.Log(
            $"ターン管理開始 / 味方:{allyCount}体 " +
            $"敵:{enemyCount}体",
            this);

        isBattleFinished = false;

        // 通常戦闘は1、連戦は前のターンを維持
        TurnNumber = startTurn;

        BattleMapViewCamera mapCamera =
            FindFirstObjectByType<BattleMapViewCamera>();

        if (mapCamera != null)
        {
            mapCamera.InitializeBattleFocus();
        }

        BeginPlayerPhase();
    }

    // ========================================
    // 毎フレーム処理
    // ========================================

    private void Update()
    {
        if (CurrentPhase == BattlePhase.None ||
            isBattleFinished ||
            Twilight.Training.StageStoryTutorial.IsPresenting)
        {
            return;
        }

        if (BattleCounterAttack.IsResolving ||
            (selectionController != null &&
             selectionController.IsAttacking) ||
            (combatCamera != null &&
             combatCamera.IsInCombat))
        {
            return;
        }

        UpdateUnitVisuals();

        if (TryFinishBattle())
            return;

        if (CurrentPhase != BattlePhase.Player)
            return;

        if (isChangingPhase ||
            (selectionController != null &&
             selectionController.IsSkillSelectionActive))
        {
            return;
        }

        if (AreAllAlliesFinished())
        {
            StartCoroutine(EnemyPhaseRoutine());
        }
    }

    // ========================================
    // ユニット管理
    // ========================================

    public void RefreshUnits()
    {
        battleUnits.Clear();

        UnitView[] foundUnits;

#if UNITY_2022_2_OR_NEWER
        foundUnits = FindObjectsByType<UnitView>(
            FindObjectsSortMode.None);
#else
        foundUnits = FindObjectsOfType<UnitView>();
#endif

        foreach (UnitView unit in foundUnits)
        {
            if (unit == null ||
                unit.State == null ||
                !unit.gameObject.activeInHierarchy)
            {
                continue;
            }

            battleUnits.Add(unit);
        }

        UpdateUnitVisuals();
    }

    private int CountUnits(UnitTeam team)
    {
        int count = 0;

        foreach (UnitView unit in battleUnits)
        {
            if (!IsValidUnit(unit))
                continue;

            if (unit.State.Team == team)
            {
                count++;
            }
        }

        return count;
    }

    private bool IsValidUnit(UnitView unit)
    {
        return BattleUnitLife.IsAlive(unit);
    }

    private bool AreAllAlliesFinished()
    {
        int allyCount = 0;

        foreach (UnitView unit in battleUnits)
        {
            if (!IsValidUnit(unit))
                continue;

            if (unit.State.Team != UnitTeam.Ally)
                continue;

            allyCount++;

            if (!unit.State.HasActed)
                return false;
        }

        return allyCount > 0;
    }

    private bool HasProtagonist()
    {
        foreach (UnitView unit in battleUnits)
        {
            if (unit == null ||
                unit.State == null ||
                unit.MasterData == null)
            {
                continue;
            }

            if (unit.State.Team == UnitTeam.Ally &&
                unit.MasterData.Id == ProtagonistCharacterId)
            {
                return true;
            }
        }

        return false;
    }

    private bool IsProtagonistAlive()
    {
        foreach (UnitView unit in battleUnits)
        {
            if (unit == null ||
                unit.State == null ||
                unit.MasterData == null)
            {
                continue;
            }

            if (unit.State.Team != UnitTeam.Ally ||
                unit.MasterData.Id != ProtagonistCharacterId)
            {
                continue;
            }

            // 運搬中は GameObject が非アクティブになり、通常の選択・占有判定
            // から外れる。しかし HP は維持されており、戦闘不能ではない。
            // 主人公の敗北判定のみ HP を基準にする。
            return unit.State.CombatStats != null &&
                   unit.State.CombatStats.CurrentHP > 0;
        }

        return false;
    }

    // ========================================
    // 勝利・敗北判定
    // ========================================

    private bool TryFinishBattle()
    {
        if (isBattleFinished)
            return true;

        // 練習中の一時的なHP・非表示・配置変更で勝敗を確定しない。
        // チュートリアル側の復元完了後、通常の判定に戻る。
        if (Twilight.Training.StageStoryTutorial.IsPresenting)
            return false;

        if (selectionController != null &&
            selectionController.IsSkillSelectionActive)
        {
            return false;
        }

        if (!IsProtagonistAlive())
        {
            FinishBattle(false);
            return true;
        }

        if (CountUnits(UnitTeam.Enemy) == 0)
        {
            FinishBattle(true);
            return true;
        }

        return false;
    }

    private void FinishBattle(bool isVictory)
    {
        if (isBattleFinished)
            return;

        isBattleFinished = true;
        isChangingPhase = false;

        ActiveEnemyUnit = null;
        CurrentPhase = BattlePhase.None;

        SetPlayerControlEnabled(false);

        if (stageClearPanel != null)
            stageClearPanel.SetActive(isVictory);

        if (gameOverPanel != null)
            gameOverPanel.SetActive(!isVictory);

        if (isVictory)
        {
            if (stageClearPresentation != null)
            {
                stageClearPresentation.SetValue(
                    "TURN",
                    TurnNumber.ToString());

                stageClearPresentation.Play();
            }
            else
            {
                Debug.LogWarning(
                    "StageClearPanelの演出参照が設定されていません。",
                    this);
            }
        }

        if (phaseText != null)
        {
            phaseText.text =
                $"TURN {TurnNumber}  " +
                (isVictory ? "STAGE CLEAR" : "GAME OVER");
        }

        if (isVictory)
        {
            Debug.Log(
                "【STAGE CLEAR】\n" +
                "すべての敵ユニットを撃破しました。",
                this);
        }
        else
        {
            Debug.Log(
                "【GAME OVER】\n" +
                "主人公クランが戦闘不能になりました。",
                this);
        }
    }

    // ========================================
    // PLAYER PHASE
    // ========================================

    private void BeginPlayerPhase()
    {
        if (isBattleFinished)
            return;

        isChangingPhase = true;

        SetPlayerControlEnabled(false);

        ActiveEnemyUnit = null;

        CurrentPhase = BattlePhase.Player;

        foreach (UnitView unit in battleUnits)
        {
            if (!IsValidUnit(unit))
                continue;

            if (unit.State.Team == UnitTeam.Ally)
            {
                unit.State.ResetAction();
            }
        }

        UpdateUnitVisuals();
        UpdatePhaseText();

        Debug.Log(
            $"TURN {TurnNumber} : PLAYER PHASE");

        // 昼夜・クラス・危険範囲更新
        PhaseChanged?.Invoke(
            CurrentPhase,
            TurnNumber);

        // スキル効果時間更新
        SkillManager.Instance?.NotifyPhaseStarted(
            CurrentPhase,
            TurnNumber);

        StartCoroutine(WaitForDayNightWheel());
    }

    // ========================================
    // ENEMY PHASE
    // ========================================

    private IEnumerator EnemyPhaseRoutine()
    {
        if (isBattleFinished ||
            TryFinishBattle())
        {
            yield break;
        }

        isChangingPhase = true;

        CurrentPhase = BattlePhase.Enemy;

        if (enemyAiMovementController != null)
        {
            enemyAiMovementController.ResetAttackCounts();
        }

        SetPlayerControlEnabled(false);

        UpdatePhaseText();

        Debug.Log(
            $"TURN {TurnNumber} : ENEMY PHASE");

        PhaseChanged?.Invoke(
            CurrentPhase,
            TurnNumber);

        foreach (UnitView unit in battleUnits)
        {
            if (!IsValidUnit(unit))
                continue;

            if (unit.State.Team == UnitTeam.Enemy)
            {
                unit.State.ResetAction();
            }
        }

        UpdateUnitVisuals();

        SkillManager.Instance?.NotifyPhaseStarted(
            CurrentPhase,
            TurnNumber);

        if (phaseTransitionUI != null)
        {
            yield return phaseTransitionUI.Play(
                BattlePhase.Enemy,
                TurnNumber);
        }

        if (isBattleFinished)
            yield break;

        foreach (UnitView unit in battleUnits)
        {
            if (TryFinishBattle())
                yield break;

            if (!IsValidUnit(unit) ||
                unit.State.Team != UnitTeam.Enemy)
            {
                continue;
            }

            while (IsValidUnit(unit) &&
                   !unit.State.HasActed)
            {
                ActiveEnemyUnit = unit;

                yield return new WaitForSeconds(
                    enemyActionDelay);

                if (TryFinishBattle())
                    yield break;

                if (!IsValidUnit(unit))
                    continue;

                if (enemyAiMovementController != null)
                {
                    yield return StartCoroutine(
                        enemyAiMovementController
                            .ExecuteAction(unit));
                }

                if (TryFinishBattle())
                    yield break;

                if (!IsValidUnit(unit))
                    continue;

                if (!SkillBattleAPI.TryCompleteAction(unit) &&
                    !unit.State.HasActed)
                {
                    break;
                }

                Debug.Log(
                    $"{unit.name}: 敵の行動終了");

                UpdateUnitVisuals();
            }
        }

        if (TryFinishBattle())
            yield break;

        EndTurn();
    }

    // ========================================
    // ターン終了
    // ========================================

    private void EndTurn()
    {
        if (isBattleFinished ||
            TryFinishBattle())
        {
            return;
        }

        Debug.Log($"TURN {TurnNumber} 終了");

        TurnNumber++;

        BeginPlayerPhase();
    }

    private void SetPlayerControlEnabled(bool value)
    {
        if (gridInput != null)
        {
            gridInput.SetGridInputEnabled(value);
        }

        if (selectionController != null)
        {
            selectionController.enabled = value;
        }
    }

    private void UpdateUnitVisuals()
    {
        foreach (UnitView unit in battleUnits)
        {
            if (!IsValidUnit(unit))
                continue;

            UnitActionVisual actionVisual =
                unit.GetComponent<UnitActionVisual>();

            if (actionVisual == null)
                continue;

            actionVisual.SetDimmed(unit.State.HasActed);
        }
    }

    private void UpdatePhaseText()
    {
        if (phaseText == null)
            return;

        string phaseName = "";

        switch (CurrentPhase)
        {
            case BattlePhase.Player:
                phaseName = "PLAYER PHASE";
                break;

            case BattlePhase.Enemy:
                phaseName = "ENEMY PHASE";
                break;
        }

        phaseText.text =
            $"TURN {TurnNumber}  {phaseName}";
    }

    // ========================================
    // セーブ・ロード時のターン復元
    // ========================================

    public bool TryRestorePlayerTurnForLoad(
        int restoredTurnNumber)
    {
        if (restoredTurnNumber < 1)
        {
            Debug.LogError(
                "ロード失敗：ターン番号が不正です。",
                this);

            return false;
        }

        if (isBattleFinished ||
            CurrentPhase != BattlePhase.Player)
        {
            Debug.LogWarning(
                "戦闘終了後またはPLAYER PHASE以外では" +
                "ロードできません。",
                this);

            return false;
        }

        TurnNumber = restoredTurnNumber;

        PhaseChanged?.Invoke(
            BattlePhase.Player,
            TurnNumber);

        SkillManager.Instance?.NotifyBattleRestored(
            TurnNumber);

        UpdateUnitVisuals();
        UpdatePhaseText();

        Debug.Log(
            $"【ターン復元】TURN {TurnNumber}" +
            " / PLAYER PHASE",
            this);

        return true;
    }

    // ========================================
    // 戦闘開始・昼夜・フェーズ演出
    // ========================================

    private IEnumerator WaitForDayNightWheel()
    {
        bool firstPhase = !hasPlayedBattleIntro;

        bool isContinue =
            firstPhase &&
            BattleLaunchSession.HasContinuePending;

        if (firstPhase)
        {
            hasPlayedBattleIntro = true;

            if (isContinue)
            {
                BattleContinueStartup continueStartup =
                    FindFirstObjectByType<BattleContinueStartup>();

                if (continueStartup != null)
                {
                    const int MaxWaitFrames = 310;

                    int frames = 0;

                    while (!continueStartup.IsRestoreFinished &&
                           !isBattleFinished &&
                           frames < MaxWaitFrames)
                    {
                        frames++;
                        yield return null;
                    }

                    if (!continueStartup.RestoreSucceeded)
                    {
                        Debug.LogWarning(
                            "戦闘開始時のロード復元に成功していません。",
                            this);
                    }
                }
                else
                {
                    Debug.LogError(
                        "BattleContinueStartupが見つかりません。",
                        this);
                }
            }

            if (isBattleFinished)
            {
                battleStartIntro?.UnlockBattleUI();
                yield break;
            }

            if (battleStartIntro != null)
            {
                yield return battleStartIntro.Play(isContinue);
            }
        }

        while (dayNightWheelUI != null &&
               dayNightWheelUI.IsPlaying &&
               !isBattleFinished)
        {
            yield return null;
        }

        if (isBattleFinished)
        {
            battleStartIntro?.UnlockBattleUI();
            yield break;
        }

        if (firstPhase &&
            battleStartIntro != null)
        {
            yield return battleStartIntro.RevealBattleUI();
        }

        if (isBattleFinished)
        {
            battleStartIntro?.UnlockBattleUI();
            yield break;
        }

        if (phaseTransitionUI != null &&
            !isContinue)
        {
            yield return phaseTransitionUI.Play(
                BattlePhase.Player,
                TurnNumber);
        }

        if (isBattleFinished)
        {
            battleStartIntro?.UnlockBattleUI();
            yield break;
        }

        if (firstPhase)
        {
            if (gridInput != null)
            {
                gridInput.SuppressMouseHoverUntilMoved(6f);
            }

            if (battleStartIntro != null)
            {
                battleStartIntro.UnlockBattleUI();
            }
        }

        // 通常ステージのチュートリアルとST03の実際の昼夜反転。入力解禁前に完了を待つ。
        yield return Twilight.Training.StageStoryTutorial.SafePlay(this, firstPhase, isContinue);
        if (isBattleFinished) yield break;

        SetPlayerControlEnabled(true);

        isChangingPhase = false;
    }
}
