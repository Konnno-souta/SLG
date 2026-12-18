using System.Collections.Generic;
using UnityEngine;

// クラススキルが使う「状態を持つ効果」とイベント処理。
//  - 持続ダメージ(トライデント 衝撃槍)
//  - 即死耐え(スパルタン 靱性)
//  - 肩代わり(スパルタン カバームーブ)
//  - 再行動(ブレイバー 連撃)
// SkillBootstrapper で Reset() を呼び、各イベントを購読する。
public static class ClassSkillSupport
{
    // SkillRuntimeState に残る値。残っている間はセーブ不可になる(仕様)。
    // 期限切れ・消費で必ず RemoveValue すること。
    private const string DotAmountKey = "cls.dot.amount";
    private const string DotUntilKey = "cls.dot.until";
    private const string ToughKey = "cls.tough";
    private const string CoverUntilKey = "cls.cover.until";

    private const string ToughMark = "cls.tough";
    private const string CoverMark = "cls.cover";

    // 肩代わり: 守られる味方 → スパルタン。SkillRuntimeState は int しか持てないので参照はここで持つ
    private static readonly Dictionary<UnitView, UnitView> coveredBy =
        new Dictionary<UnitView, UnitView>();

    // 実攻撃1回ぶんの肩代わりダメージ(攻撃コンテキスト → 肩代わりする人とダメージ)
    private static readonly Dictionary<SkillAttackContext, KeyValuePair<UnitView, int>>
        pendingCover = new Dictionary<SkillAttackContext, KeyValuePair<UnitView, int>>();

    // 行動終了時に再行動させるユニット
    private static readonly HashSet<UnitView> reActPending = new HashSet<UnitView>();

    public static void Reset()
    {
        coveredBy.Clear();
        pendingCover.Clear();
        reActPending.Clear();
    }

    // ========================================
    // 再行動(ブレイバー)
    // ========================================

    // 攻撃ヒット時に抽選して予約。行動終了のタイミングで実際に行動状態を戻す
    public static void RequestReAct(UnitView unit) => reActPending.Add(unit);

    public static void OnActionCompleted(UnitView unit)
    {
        if (reActPending.Remove(unit))
        {
            // 移動済み・行動済みの両方が戻る(UnitState.ResetAction)
            SkillBattleAPI.TryResetAction(unit);
        }
    }

    // ========================================
    // 持続ダメージ(トライデント)
    // ========================================

    // untilTurn: このターンになったら解除。それまでの各ターン開始時にダメージ
    public static void ApplyDot(UnitView target, int amount, int untilTurn)
    {
        if (!SkillBattleAPI.IsAlive(target) || amount <= 0) return;

        SkillRuntimeState s = target.State.CombatStats.Skills;

        // 再付与は上書き(重ねがけで増えない)
        s.SetValue(DotAmountKey, amount);
        s.SetValue(DotUntilKey, untilTurn);
    }

    // ========================================
    // 即死耐え(スパルタン)
    // ========================================

    public static bool HasTough(UnitView u) =>
        u.State.CombatStats.Skills.GetValue(ToughKey, 0) > 0;

    public static void GrantTough(UnitView u) =>
        u.State.CombatStats.Skills.SetValue(ToughKey, 1);

    // ========================================
    // 肩代わり(スパルタン)
    // ========================================

    // untilTurn: このターンの開始時に解除("次のターンの初めまで")
    public static void ApplyCover(UnitView spartan, UnitView ally, int untilTurn)
    {
        coveredBy[ally] = spartan;
        ally.State.CombatStats.Skills.SetValue(CoverUntilKey, untilTurn);
    }

    // ========================================
    // 直接ダメージ(持続・肩代わり用)。即死耐えを尊重する
    // ========================================

    private static void DirectDamage(UnitView target, int amount)
    {
        if (!SkillBattleAPI.IsAlive(target) || amount <= 0) return;

        UnitBattleStats stats = target.State.CombatStats;

        if (HasTough(target) && amount >= stats.CurrentHP)
        {
            amount = stats.CurrentHP - 1;
            stats.Skills.RemoveValue(ToughKey);
        }

        if (amount > 0)
        {
            SkillBattleAPI.TryDamage(target, amount, out _);
        }
    }

    // ========================================
    // イベント: ダメージ適用前(予測でも呼ばれる。状態は変えない)
    // ========================================

    public static void OnDamagePreparing(SkillAttackContext a)
    {
        UnitView d = a.Defender;

        if (d == null || d.State == null || d.State.CombatStats == null) return;

        UnitBattleStats stats = d.State.CombatStats;

        // 1. 肩代わり: 守られている間、ダメージの半分をスパルタンが受ける
        if (stats.Skills.GetValue(CoverUntilKey, 0) > 0 &&
            coveredBy.TryGetValue(d, out UnitView spartan) &&
            spartan != d &&
            SkillBattleAPI.IsAlive(spartan))
        {
            int shared = a.RequestedDamage / 2;

            if (shared > 0)
            {
                a.RequestedDamage -= shared;
                a.Mark(CoverMark);

                // 実際の攻撃のときだけ記録(予測では記録しない)
                if (!a.IsPreview)
                {
                    pendingCover[a] =
                        new KeyValuePair<UnitView, int>(spartan, shared);
                }
            }
        }

        // 2. 即死耐え: 致死ダメージをHP1で耐える
        if (HasTough(d) && a.RequestedDamage >= stats.CurrentHP)
        {
            a.RequestedDamage = Mathf.Max(0, stats.CurrentHP - 1);
            a.Mark(ToughMark);
        }
    }

    // ========================================
    // イベント: 攻撃完了後(実攻撃のみ)
    // ========================================

    public static void OnAttackResolved(
        SkillAttackContext a, BattleAttackPreview r)
    {
        if (a.IsPreview) return;

        // 即死耐えを消費
        if (a.IsMarked(ToughMark) &&
            a.Defender != null &&
            a.Defender.State != null &&
            a.Defender.State.CombatStats != null)
        {
            a.Defender.State.CombatStats.Skills.RemoveValue(ToughKey);
        }

        // 肩代わりのダメージをスパルタンに与える
        if (pendingCover.TryGetValue(a, out var cover))
        {
            pendingCover.Remove(a);
            DirectDamage(cover.Key, cover.Value);
        }
    }

    // ========================================
    // イベント: ターン開始(PLAYER PHASE開始時に1回)
    // ========================================

    public static void OnTurnStarted(int turn)
    {
        pendingCover.Clear();   // 取りこぼし防止

        SkillManager mgr = SkillManager.Instance;

        if (mgr == null) return;

        foreach (UnitView u in mgr.AllUnits)
        {
            if (u == null || u.State == null || u.State.CombatStats == null)
            {
                continue;
            }

            SkillRuntimeState s = u.State.CombatStats.Skills;

            // 持続ダメージ
            int until = s.GetValue(DotUntilKey, 0);

            if (until > 0)
            {
                if (until <= turn)
                {
                    s.RemoveValue(DotUntilKey);
                    s.RemoveValue(DotAmountKey);
                }
                else
                {
                    DirectDamage(u, s.GetValue(DotAmountKey, 0));
                }
            }

            // 肩代わりの期限
            int coverUntil = s.GetValue(CoverUntilKey, 0);

            if (coverUntil > 0 && coverUntil <= turn)
            {
                s.RemoveValue(CoverUntilKey);
                coveredBy.Remove(u);
            }
        }
    }
}
