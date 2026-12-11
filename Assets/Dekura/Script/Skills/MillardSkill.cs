using System.Collections.Generic;
using UnityEngine;

// ミリアルド パワーチャージ: 次の攻撃が強化される(2ターンに1回)
public static class MillardSkill
{
    public const string Id = "millard.charge";

    private const string CdKey = "millard.charge.cd";
    private const string ChargedKey = "millard.charged";

    private const float Rate = 2f;   // TODO: プランナー確認(仮)

    public static void Register(SkillManager m)
    {
        m.Register(new SkillData(
            Id,
            "パワーチャージ",
            isAvailable: u => SkillIds.IsCharacter(u, SkillIds.Millard),
            canUse: CanUse,
            execute: Execute));

        // 自分自身が対象。自分のマスを2回クリックで確定
        SkillTargetRules.Register(Id, new SkillTargetRule
        {
            GetValidCells = (u, mgr) =>
                new HashSet<Vector2Int> { u.State.Position },

            GetAffectedCells = (u, c) =>
                new HashSet<Vector2Int> { c },

            ResolveTargets = (u, c, mgr) =>
                new List<UnitView> { u }
        });
    }

    private static bool CanUse(SkillContext c) =>
        c.Runtime.GetValue(CdKey, 0) <= c.Turn;

    private static bool Execute(SkillContext c)
    {
        c.Runtime.SetValue(
            CdKey,
            c.Turn + 2
        );

        c.Runtime.SetValue(
            ChargedKey,
            c.Turn + 2
        );

        //追加
        // パワーチャージ成功時に
        // 上昇エフェクトを再生する。
        SkillStatEffectPlayer.PlayUp(c.User);

        Debug.Log(
            $"SkillPlay_Millard : Charge (2t)"
        );

        return true;
    }

    // 攻撃計算前: 倍率のみ掛ける
    public static void OnAttackPreparing(SkillAttackContext a)
    {
        if (!SkillIds.IsCharacter(a.Attacker, SkillIds.Millard))
            return;

        if (a.Attacker.State.CombatStats.Skills.GetValue(ChargedKey, 0) > 0)
        {
            a.DamageMultiplier *= Rate;
        }
    }

    // 攻撃完了後: 溜めを消費
    public static void OnAttackResolved(
        SkillAttackContext a,
        BattleAttackPreview r)
    {
        if (a.IsPreview) return;

        if (!SkillIds.IsCharacter(a.Attacker, SkillIds.Millard))
            return;

        Debug.Log($"Millard : ChargeTerminate");

        a.Attacker.State.CombatStats.Skills.RemoveValue(ChargedKey);
    }

    // ターン開始時: 有効期限のターン番号に達したら溜めを消す
    public static void OnTurnStarted(int turn)
    {
        foreach (var u in SkillManager.Instance.AllUnits)
        {
            if (!SkillIds.IsCharacter(u, SkillIds.Millard))
                continue;

            var rt = u.State.CombatStats.Skills;

            // 修正：残りターン数ではなく有効期限として判定する
            int expiresAt = rt.GetValue(ChargedKey, 0);

            if (expiresAt > 0 && expiresAt <= turn)
            {
                rt.RemoveValue(ChargedKey);
            }

            int cd = rt.GetValue(CdKey, 0);

            if (cd > 0 && cd <= turn)
            {
                rt.RemoveValue(CdKey);
            }
        }
    }
}