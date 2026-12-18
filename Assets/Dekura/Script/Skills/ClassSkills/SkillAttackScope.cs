// 攻撃型スキルの選択・実行中だけ、使用者の攻撃ダメージに倍率を掛ける。
// 予測(TryPreview)にも同じ倍率が掛かるので、ダメージ予測パネルが
// スキルのダメージで表示される(パネル側の変更は不要)。
public static class SkillAttackScope
{
    private static UnitView user;
    private static float multiplier = 1f;

    public static void Begin(UnitView attacker, float rate)
    {
        user = attacker;
        multiplier = rate <= 0f ? 1f : rate;
    }

    public static void End()
    {
        user = null;
        multiplier = 1f;
    }

    // SkillManager.AttackPreparing に購読する
    public static void OnAttackPreparing(SkillAttackContext a)
    {
        if (user != null && a.Attacker == user && !a.IsFollowUp)
        {
            a.DamageMultiplier *= multiplier;
        }
    }
}
