using System;
using System.Collections.Generic;
using UnityEngine;

// スキルごとの対象選択ルール。
// SkillData を変更せず、スキルIDをキーにして別管理する。
public sealed class SkillTargetRule
{
    // 通常攻撃型スキルの攻撃回数。
    // 1以上: 対象選択・プレビュー・演出を通常攻撃と同じ流れで行い、この回数だけ攻撃する(リオンなど)
    // 0: 通常のスキル(GetValidCells で選んだマスを確定して TryUse)
    public int AttackCount;

    // 攻撃型スキルのダメージ倍率(0以下は1倍)。通常攻撃の1/2なら 0.5f
    public float AttackMultiplier;

    // 攻撃型: 1回ヒットするごとの追加効果(バフ付与・回復など)。引数: 使用者, 対象, 結果, マネージャー
    public Action<UnitView, UnitView, BattleAttackPreview, SkillManager> OnAttackHit;

    // 攻撃型: 全ヒット後(戦闘カメラ終了後)の追加効果(突進による移動など)
    public Action<UnitView, UnitView, SkillManager> AfterAttack;

    // true: ResolveTargets が空のマスでは確定操作を受け付けない(エアなど)
    public bool RequireTarget;

    // 1以上: 対象確定(TryUse成功)後、続けて使用者の移動先を選ばせる(移動力はこの値)。
    // 通常の移動と同じ挙動(範囲表示→クリックで経路移動)。
    public int FollowUpMoveRange;

    // 移動フェーズ中にキャンセルされたときの巻き戻し処理(エアなら運搬の取り消し)。
    // 移動が完了した後はキャンセルできない。
    public Action<UnitView, SkillManager> OnFollowUpCancelled;

    // 移動完了後に続けて「配置マス」を選ばせる(エアの降ろす先)。
    // 引数: 使用者, 中心マス(使用者の位置), マネージャー → 選べるマス。
    // 移動先の絞り込みにも使う(配置マスが0件になる移動先は選べない)。
    public Func<UnitView, Vector2Int, SkillManager, HashSet<Vector2Int>> GetPlaceCells;

    // 配置フェーズで黄色く表示する「もともとの範囲」(省略可)。
    // 引数: 使用者, 中心マス(使用者の位置), マネージャー
    public Func<UnitView, Vector2Int, SkillManager, HashSet<Vector2Int>> GetPlaceRangeCells;

    // 配置マスが確定したときの処理。true で成功(スキル終了)、false なら選択を続ける
    public Func<UnitView, Vector2Int, SkillManager, bool> OnPlace;

    // 黄色く表示する「もともとの選択範囲」(省略可)。
    // GetValidCells(赤枠)は、この範囲のうち実際に選べるマスだけを返す。
    // 例: クランなら射程内の全マス(黄)のうち、味方がいるマスだけが赤枠。
    public Func<UnitView, SkillManager, HashSet<Vector2Int>> GetRangeCells;

    // 実際に選択できるマス(赤枠)。通常攻撃型は攻撃可能範囲
    public Func<UnitView, SkillManager, HashSet<Vector2Int>> GetValidCells;

    // 1回目クリックで表示する影響範囲(単体なら選択マスのみ)
    public Func<UnitView, Vector2Int, HashSet<Vector2Int>> GetAffectedCells;

    // 確定時に SkillContext.Targets へ入れるユニット
    public Func<UnitView, Vector2Int, SkillManager, List<UnitView>> ResolveTargets;
}

public static class SkillTargetRules
{
    private static readonly Dictionary<string, SkillTargetRule> rules =
        new Dictionary<string, SkillTargetRule>();

    public static void Register(string id, SkillTargetRule rule) =>
        rules[id] = rule;

    public static bool TryGet(string id, out SkillTargetRule rule) =>
        rules.TryGetValue(id, out rule);
}
