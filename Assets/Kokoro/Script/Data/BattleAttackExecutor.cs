using UnityEngine;

/// <summary>
/// 攻撃予測・実際の攻撃結果。
/// </summary>
public struct BattleAttackPreview
{
    public UnitView ActualDefender
    {
        get;
        private set;
    }

    public BattleDamageType DamageType
    {
        get;
        private set;
    }

    public int CalculatedDamage
    {
        get;
        private set;
    }

    public int AppliedDamage
    {
        get;
        private set;
    }

    public int RemainingHP
    {
        get;
        private set;
    }

    // 命中率
    public int HitRate
    {
        get;
        private set;
    }

    // クリティカル率
    public int CriticalRate
    {
        get;
        private set;
    }

    // 命中したか
    public bool IsHit
    {
        get;
        private set;
    }

    // クリティカルが発生したか
    public bool IsCritical
    {
        get;
        private set;
    }

    public string OutcomeText =>
        !IsHit
            ? "MISS"
            : IsCritical
                ? "CRITICAL"
                : "HIT";

    public BattleAttackPreview(
        BattleDamageType damageType,
        int calculatedDamage,
        int appliedDamage,
        int remainingHP,
        UnitView actualDefender = null,
        int hitRate = 100,
        int criticalRate = 0,
        bool isHit = true,
        bool isCritical = false)
    {
        DamageType = damageType;

        CalculatedDamage = calculatedDamage;

        AppliedDamage = appliedDamage;

        RemainingHP = remainingHP;

        ActualDefender = actualDefender;

        HitRate = hitRate;

        CriticalRate = criticalRate;

        IsHit = isHit;

        IsCritical = isCritical;
    }
}

// ========================================
// 戦闘計算
// ========================================

public static class BattleAttackExecutor
{
    // 暫定仕様。
    // クリティカルの倍率を変更する場合はここを変更。
    public const float CriticalDamageMultiplier = 3f;

    private static int resolvingDepth;

    // ========================================
    // 最終命中率
    // ========================================

    public static int CalculateHitRate(
        UnitBattleStats attacker,
        UnitBattleStats defender)
    {
        return ToPercent(
            attacker.Hit - defender.Evasion
        );
    }

    // ========================================
    // 最終クリティカル率
    // ========================================

    public static int CalculateCriticalRate(
        UnitBattleStats attacker)
    {
        return ToPercent(attacker.Critical);
    }

    // ========================================
    // 確率を0～100に制限
    // ========================================

    private static int ToPercent(float value)
    {
        if (float.IsNaN(value))
        {
            return 0;
        }

        return Mathf.FloorToInt(
            Mathf.Clamp(value, 0f, 100f)
        );
    }

    // ========================================
    // 確率による抽選
    // ========================================

    private static bool Roll(int rate)
    {
        // 0%は絶対に発生しない。
        if (rate <= 0)
        {
            return false;
        }

        // 100%は必ず発生する。
        if (rate >= 100)
        {
            return true;
        }

        int randomValue = Random.Range(0, 100);

        return randomValue < rate;
    }

    // ========================================
    // 通常攻撃の予測
    // ========================================

    public static bool TryPreview(
        UnitView attacker,
        UnitView defender,
        out BattleAttackPreview preview)
    {
        return TryPreview(
            attacker,
            defender,
            out preview,
            1f,
            true
        );
    }

    // ========================================
    // 倍率指定攻撃の予測
    // ========================================

    public static bool TryPreview(
        UnitView attacker,
        UnitView defender,
        out BattleAttackPreview preview,
        float damageMultiplier,
        bool useSkillHooks = true)
    {
        return TryBuildAttack(
            attacker,
            defender,
            damageMultiplier,
            useSkillHooks,
            true,
            false,
            out _,
            out preview
        );
    }

    // ========================================
    // 攻撃対象の有効判定
    // ========================================

    private static bool IsValidPair(
        UnitView attacker,
        UnitView defender)
    {
        return attacker != null &&
               defender != null &&
               attacker != defender &&
               attacker.State != null &&
               defender.State != null &&
               attacker.State.Team !=
                   defender.State.Team &&
               attacker.State.CombatStats != null &&
               defender.State.CombatStats != null &&
               attacker.State.CombatStats.CurrentHP > 0 &&
               defender.State.CombatStats.CurrentHP > 0;
    }

    // ========================================
    // 共通攻撃計算
    // ========================================

    private static bool TryBuildAttack(
        UnitView attacker,
        UnitView defender,
        float multiplier,
        bool useSkillHooks,
        bool isPreview,
        bool isFollowUp,
        out SkillAttackContext context,
        out BattleAttackPreview preview)
    {
        context = null;

        preview = default;

        if (!IsValidPair(attacker, defender))
        {
            return false;
        }

        context = new SkillAttackContext(
            attacker,
            defender,
            multiplier,
            isPreview,
            isFollowUp
        );

        SkillManager manager =
            useSkillHooks
                ? SkillManager.Instance
                : null;

        // ====================================
        // 攻撃前のスキル処理
        // ====================================

        manager?.NotifyAttackPreparing(context);

        // かばう等による対象変更を反映。
        defender = context.Defender;

        if (!IsValidPair(attacker, defender) ||
            float.IsNaN(context.DamageMultiplier) ||
            float.IsInfinity(context.DamageMultiplier) ||
            context.DamageMultiplier < 0f)
        {
            return false;
        }

        if (defender != context.OriginalDefender &&
            (manager == null ||
             !SkillBattleAPI.ContainsUnit(
                 manager.AllUnits,
                 defender)))
        {
            return false;
        }

        UnitBattleStats attackStats =
            attacker.State.CombatStats;

        UnitBattleStats defenseStats =
            defender.State.CombatStats;

        // ====================================
        // 物理・魔法の判定
        // ====================================

        if (!TryGetDamageType(
            attackStats.RangeType,
            out BattleDamageType damageType))
        {
            Debug.LogWarning(
                $"未対応のRangeType: {attackStats.RangeType}",
                attacker
            );

            return false;
        }

        // ====================================
        // 基本ダメージ計算
        // ====================================

        float rawDamage =
            BattleDamageCalculator.CalculateDamage(
                attackStats,
                defenseStats,
                damageType
            ) * context.DamageMultiplier;

        if (float.IsNaN(rawDamage) ||
            float.IsInfinity(rawDamage))
        {
            return false;
        }

        int normalDamage = Mathf.Max(
            0,
            Mathf.FloorToInt(rawDamage)
        );

        // ====================================
        // 命中率・クリティカル率
        // ====================================

        int hitRate =
            CalculateHitRate(
                attackStats,
                defenseStats
            );

        int criticalRate =
            CalculateCriticalRate(
                attackStats
            );

        context.DamageType = damageType;

        // ====================================
        // 命中判定
        // ====================================

        // 攻撃予測時は乱数を使用しない。
        // 命中率が0%の場合だけ外れる予測にする。
        bool hit =
            isPreview
                ? hitRate > 0
                : Roll(hitRate);

        // ====================================
        // クリティカル判定
        // ====================================

        // 命中した場合のみクリティカル判定。
        // 予測時はクリティカル率100%のみ反映。
        bool critical =
            hit &&
            (isPreview
                ? criticalRate >= 100
                : Roll(criticalRate));

        // ====================================
        // 回避された場合
        // ====================================

        if (!hit)
        {
            context.RequestedDamage = 0;

            preview = new BattleAttackPreview(
                damageType,
                0,
                0,
                defenseStats.CurrentHP,
                defender,
                hitRate,
                criticalRate,
                false,
                false
            );

            // MISSも正常に成立した攻撃。
            return true;
        }

        // ====================================
        // クリティカルダメージ
        // ====================================

        int calculatedDamage =
            critical
                ? (int)System.Math.Min(
                    int.MaxValue,
                    (double)normalDamage *
                    CriticalDamageMultiplier
                )
                : normalDamage;

        context.RequestedDamage =
            calculatedDamage;

        // ====================================
        // ダメージ適用前のスキル通知
        // ====================================

        // ダメージ軽減・即死耐えなどに対応。
        // MISSの場合は呼ばない。
        manager?.NotifyDamagePreparing(context);

        if (context.Defender != defender ||
            context.RequestedDamage < 0)
        {
            return false;
        }

        // HP0未満にならないようにする。
        int appliedDamage = Mathf.Min(
            context.RequestedDamage,
            defenseStats.CurrentHP
        );

        preview = new BattleAttackPreview(
            damageType,
            calculatedDamage,
            appliedDamage,
            defenseStats.CurrentHP - appliedDamage,
            defender,
            hitRate,
            criticalRate,
            true,
            critical
        );

        return true;
    }

    // ========================================
    // 通常攻撃実行
    // ========================================

    public static bool TryExecute(
        UnitView attacker,
        UnitView defender,
        out BattleAttackPreview preview)
    {
        return TryExecute(
            attacker,
            defender,
            out preview,
            1f,
            true
        );
    }

    // ========================================
    // 倍率指定攻撃・追加攻撃
    // ========================================

    public static bool TryExecute(
        UnitView attacker,
        UnitView defender,
        out BattleAttackPreview preview,
        float damageMultiplier,
        bool useSkillHooks = true,
        bool isFollowUp = false)
    {
        preview = default;

        // 無限追加攻撃を防止。
        if (resolvingDepth >= 2 ||
            (resolvingDepth > 0 && !isFollowUp))
        {
            return false;
        }

        if (!TryBuildAttack(
            attacker,
            defender,
            damageMultiplier,
            useSkillHooks,
            false,
            isFollowUp,
            out SkillAttackContext context,
            out preview))
        {
            return false;
        }

        UnitView actual = context.Defender;

        UnitBattleStats stats =
            actual.State.CombatStats;

        int applied = 0;

        // ====================================
        // 実際のHP減少
        // ====================================

        // 命中した場合のみHPを減らす。
        if (preview.IsHit &&
            !stats.TryTakeDamage(
                preview.AppliedDamage,
                out applied))
        {
            return false;
        }

        if (applied != preview.AppliedDamage)
        {
            Debug.LogError(
                "計算結果と実際のHP減少量が一致しません。",
                actual
            );

            return false;
        }

        preview = new BattleAttackPreview(
            preview.DamageType,
            preview.CalculatedDamage,
            applied,
            stats.CurrentHP,
            actual,
            preview.HitRate,
            preview.CriticalRate,
            preview.IsHit,
            preview.IsCritical
        );

        // ====================================
        // 攻撃完了後のスキル通知
        // ====================================

        // パワーチャージ等はMISSでも消費する。
        if (useSkillHooks)
        {
            resolvingDepth++;

            try
            {
                SkillManager.Instance?
                    .NotifyAttackResolved(
                        context,
                        preview
                    );
            }
            finally
            {
                resolvingDepth--;
            }
        }

        // MISSでも攻撃処理自体は成功。
        // 行動権は消費される。
        return true;
    }

    // ========================================
    // 物理・魔法攻撃の分類
    // ========================================

    private static bool TryGetDamageType(
        string rangeType,
        out BattleDamageType damageType)
    {
        damageType = BattleDamageType.Physical;

        switch ((rangeType ?? "").Trim())
        {
            case "Braver":
            case "Trident":
            case "Spartan":
            case "Phalanx":
            case "Cavalier":
            case "Artemis":

                damageType =
                    BattleDamageType.Physical;

                return true;

            case "Light Sorcerer":
            case "Dark Wizard":

                damageType =
                    BattleDamageType.Magic;

                return true;

            default:

                return false;
        }
    }
}