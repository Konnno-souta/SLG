using System;

public enum BattleClassMode
{
    Light,
    Dark
}

/// <summary>
/// CSV・昼夜クラス・スキル補正を反映した戦闘能力値。
/// </summary>
public sealed class UnitBattleStats
{
    public CharacterData Character { get; }

    public ClassData LightClass { get; }

    public ClassData DarkClass { get; }

    public ClassData CurrentClass { get; private set; }

    public BattleClassMode ClassMode { get; private set; }

    // ========================================
    // HP
    // ========================================

    public int MaxHP { get; private set; }

    public int CurrentHP { get; private set; }

    public bool IsDead => CurrentHP <= 0;

    // ========================================
    // スキル状態
    // ========================================

    public SkillRuntimeState Skills { get; } =
        new SkillRuntimeState();

    // ========================================
    // 能力値
    // ========================================

    private float baseAttack;
    private float baseMagic;
    private float baseAttackDefense;
    private float baseMagicDefense;
    private float baseSpeed;
    private float baseHit;
    private float baseEvasion;

    public float Attack =>
        baseAttack +
        Skills.GetModifier(SkillStat.Attack);

    public float Magic =>
        baseMagic +
        Skills.GetModifier(SkillStat.Magic);

    public float AttackDefense =>
        baseAttackDefense +
        Skills.GetModifier(SkillStat.AttackDefense);

    public float MagicDefense =>
        baseMagicDefense +
        Skills.GetModifier(SkillStat.MagicDefense);

    public float Speed =>
        baseSpeed +
        Skills.GetModifier(SkillStat.Speed);

    public float Hit =>
        baseHit +
        Skills.GetModifier(SkillStat.Hit);

    public float Evasion =>
        baseEvasion +
        Skills.GetModifier(SkillStat.Evasion);

    // 既存のクリティカル補正値取得APIを維持する。
    public float CriticalBonus =>
        Skills.GetModifier(SkillStat.Critical);

    // 基礎クリティカル率 × クラス補正 ＋ スキル補正
    public float Critical =>
        Character.BaseCritical *
        CurrentClass.CriticalRatio +
        CriticalBonus;

    // ========================================
    // 攻撃範囲・移動力
    // ========================================

    public int MinAttackRange { get; private set; }

    public int MaxAttackRange { get; private set; }

    public string RangeType { get; private set; }

    public int MoveRange { get; private set; }

    // ========================================
    // 表示用
    // ========================================

    public string CharacterId => Character.Id;

    public string CharacterName => Character.Name;

    public string CurrentClassId => CurrentClass.Id;

    public string CurrentClassName => CurrentClass.Name;

    // ========================================
    // 生成
    // ========================================

    public UnitBattleStats(
        CharacterData character,
        ClassData lightClass,
        ClassData darkClass,
        BattleClassMode initialMode)
    {
        Character = character ??
            throw new ArgumentNullException(
                nameof(character));

        LightClass = lightClass ??
            throw new ArgumentNullException(
                nameof(lightClass));

        DarkClass = darkClass ??
            throw new ArgumentNullException(
                nameof(darkClass));

        MaxHP = Character.BaseHP;

        CurrentHP = MaxHP;

        SetClassMode(initialMode);
    }

    // ========================================
    // 昼夜クラス変更
    // ========================================

    public void SetClassMode(BattleClassMode mode)
    {
        ClassMode = mode;

        CurrentClass =
            mode == BattleClassMode.Light
                ? LightClass
                : DarkClass;

        RecalculateStats();
    }

    // ========================================
    // 能力値の再計算
    // ========================================

    private void RecalculateStats()
    {
        baseAttack =
            Character.BaseAttack *
            CurrentClass.AttackRatio;

        baseMagic =
            Character.BaseMagic *
            CurrentClass.MagicRatio;

        baseAttackDefense =
            Character.BaseAttackDefense *
            CurrentClass.AttackDefenseRatio;

        baseMagicDefense =
            Character.BaseMagicDefense *
            CurrentClass.MagicDefenseRatio;

        baseSpeed =
            Character.BaseSpeed *
            CurrentClass.SpeedRatio;

        baseHit =
            Character.BaseHit *
            CurrentClass.HitRatio;

        baseEvasion =
            Character.BaseEvasion *
            CurrentClass.EvasionRatio;

        MinAttackRange =
            CurrentClass.MinAttackRange;

        MaxAttackRange =
            CurrentClass.MaxAttackRange;

        RangeType =
            CurrentClass.RangeType;

        MoveRange =
            CurrentClass.MaxMovementRange;
    }

    // ========================================
    // HP復元
    // ========================================

    public bool TryRestoreCurrentHP(int hp)
    {
        if (hp < 0 || hp > MaxHP)
        {
            return false;
        }

        CurrentHP = hp;

        return true;
    }

    // ========================================
    // ダメージ適用
    // ========================================

    public bool TryTakeDamage(
        int requestedDamage,
        out int appliedDamage)
    {
        appliedDamage = 0;

        if (requestedDamage < 0 ||
            CurrentHP <= 0)
        {
            return false;
        }

        int previousHP = CurrentHP;

        CurrentHP = Math.Max(
            0,
            CurrentHP - requestedDamage
        );

        appliedDamage =
            previousHP - CurrentHP;

        return true;
    }
}