using System.Collections;
using UnityEngine;

/// <summary>
/// 反撃の可否。予測と実行で同じ射程判定を使う。
/// </summary>
public enum BattleCounterStatus
{
    Available,
    Defeated,
    OutOfRange,
    Unavailable
}

/// <summary>
/// 通常攻撃1回と、それに対する反撃1回の予測。
/// </summary>
public struct BattleExchangePreview
{
    public BattleAttackPreview FirstAttack { get; }

    public BattleAttackPreview CounterAttack { get; }

    public BattleCounterStatus CounterStatus { get; }

    public bool HasCounter =>
        CounterStatus == BattleCounterStatus.Available;

    // 通常命中で倒せるが、外した場合には反撃される。
    public bool CounterOnMissOnly =>
        HasCounter && FirstAttack.RemainingHP <= 0;

    public BattleExchangePreview(
        BattleAttackPreview firstAttack,
        BattleAttackPreview counterAttack,
        BattleCounterStatus counterStatus)
    {
        FirstAttack = firstAttack;
        CounterAttack = counterAttack;
        CounterStatus = counterStatus;
    }
}

/// <summary>
/// 通常攻撃後の反撃。
/// 既存のダメージ計算・スキルAPIを使用する。
/// </summary>
public static class BattleCounterAttack
{
    // カメラがない場合も反撃演出中は
    // ターン・勝敗判定を待機。
    public static bool IsResolving { get; private set; }

    [RuntimeInitializeOnLoadMethod(
        RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetState()
    {
        IsResolving = false;
    }

    /// <summary>
    /// HPやスキル使用回数を書き換えずに予測する。
    /// </summary>
    public static bool TryPreviewExchange(
        BattleGrid grid,
        UnitView attacker,
        UnitView defender,
        out BattleExchangePreview exchange)
    {
        exchange = default;

        if (!BattleAttackExecutor.TryPreview(
            attacker,
            defender,
            out var first))
        {
            return false;
        }

        // かばう発動時は実際に被弾した側が反撃する。
        UnitView actualDefender =
            first.ActualDefender ?? defender;

        BattleAttackPreview counter = default;

        BattleCounterStatus status =
            first.RemainingHP <= 0 && first.HitRate >= 100
                ? BattleCounterStatus.Defeated
                : TryPreviewCounter(
                    grid,
                    actualDefender,
                    attacker,
                    out counter);

        exchange = new BattleExchangePreview(
            first,
            counter,
            status);

        return true;
    }

    private static BattleCounterStatus CheckRange(
        BattleGrid grid,
        UnitView counterAttacker,
        UnitView target)
    {
        if (!BattleUnitLife.IsAlive(counterAttacker) ||
            !BattleUnitLife.IsAlive(target))
        {
            return BattleCounterStatus.Defeated;
        }

        if (grid == null ||
            counterAttacker == target ||
            counterAttacker.State.Team == target.State.Team ||
            counterAttacker.State.CombatStats == null ||
            target.State.CombatStats == null ||
            !grid.IsInside(counterAttacker.State.Position) ||
            !grid.IsInside(target.State.Position))
        {
            return BattleCounterStatus.Unavailable;
        }

        // 現在クラスの最小・最大射程とRangeTypeを反映。
        var range = AttackRangeCalculator.Calculate(
            grid,
            counterAttacker.State.Position,
            counterAttacker.State.CombatStats);

        return AttackRangeCalculator.Contains(
            range,
            target.State.Position)
            ? BattleCounterStatus.Available
            : BattleCounterStatus.OutOfRange;
    }

    public static BattleCounterStatus TryPreviewCounter(
        BattleGrid grid,
        UnitView counterAttacker,
        UnitView target,
        out BattleAttackPreview counter)
    {
        counter = default;

        BattleCounterStatus status =
            CheckRange(grid, counterAttacker, target);

        if (status != BattleCounterStatus.Available)
        {
            return status;
        }

        return BattleAttackExecutor.TryPreview(
            counterAttacker,
            target,
            out counter)
            ? BattleCounterStatus.Available
            : BattleCounterStatus.Unavailable;
    }

    /// <summary>
    /// 最初の攻撃と被弾表示の更新後に呼ぶ。
    /// 反撃側の行動済みフラグは操作しない。
    /// 反撃への反撃も行わない。
    /// </summary>
    public static IEnumerator ExecuteRoutine(
        BattleGrid grid,
        UnitView originalAttacker,
        UnitView actualDefender,
        BattleCombatCameraController combatCamera,
        BattleCombatEffectPlayer effectPlayer)
    {
        if (IsResolving ||
            TryPreviewCounter(
                grid,
                actualDefender,
                originalAttacker,
                out _) != BattleCounterStatus.Available)
        {
            yield break;
        }

        IsResolving = true;

        try
        {
            if (combatCamera != null &&
                combatCamera.IsInCombat)
            {
                yield return combatCamera.PrepareCounterAttack(
                    actualDefender,
                    originalAttacker);
            }
            else
            {
                yield return new WaitForSecondsRealtime(0.65f);
            }

            // スキル・撃破などによる状態変化を
            // 演出直前にも確認。
            if (TryPreviewCounter(
                grid,
                actualDefender,
                originalAttacker,
                out _) != BattleCounterStatus.Available)
            {
                yield break;
            }

            float delay = effectPlayer != null
                ? effectPlayer.PlayAttack(
                    actualDefender,
                    originalAttacker)
                : 0.18f;

            yield return new WaitForSeconds(
                Mathf.Max(0.12f, delay));

            if (CheckRange(
                grid,
                actualDefender,
                originalAttacker) != BattleCounterStatus.Available)
            {
                yield break;
            }

            // 既存の通常攻撃・スキルフックを維持する。
            // 反撃に対する反撃は呼ばない。
            if (!BattleAttackExecutor.TryExecute(
                actualDefender,
                originalAttacker,
                out BattleAttackPreview result))
            {
                Debug.LogWarning(
                    "【反撃中止】ダメージを適用できませんでした。");

                yield break;
            }

            UnitView hitTarget =
                result.ActualDefender ?? originalAttacker;

            if (hitTarget != null)
            {
                // 命中・回避・クリティカル演出
                BattleAttackFeedback.Play(
                    effectPlayer,
                    combatCamera,
                    actualDefender,
                    hitTarget,
                    result);

                var visual =
                    hitTarget.GetComponent<BattleUnitDefeatVisual>();

                if (visual != null)
                {
                    visual.Refresh();
                }

                if (hitTarget.State != null &&
                    hitTarget.State.CombatStats != null)
                {
                    Debug.Log(
                        $"【反撃結果】{actualDefender.name}" +
                        $" → {hitTarget.name}" +
                        $" {result.OutcomeText}" +
                        $" ダメージ:{result.AppliedDamage}" +
                        $" 残HP:{hitTarget.State.CombatStats.CurrentHP}",
                        hitTarget);
                }
            }

            if (combatCamera == null ||
                !combatCamera.IsInCombat)
            {
                yield return new WaitForSecondsRealtime(0.8f);
            }
        }
        finally
        {
            IsResolving = false;
        }
    }
}