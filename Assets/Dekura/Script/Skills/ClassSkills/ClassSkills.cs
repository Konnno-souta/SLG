using System;
using System.Collections.Generic;
using UnityEngine;

// クラススキル(8クラス × 2スキル)。
// 範囲指定のないものは、通常攻撃の範囲(AttackRangeCalculator)を使う。
// 選択〜使用の流れは固有スキルと同じ(SkillTargetRules + SkillSelectionController)。
//
// 数値はクラススキル表(クラススキル_効果表.csv)に従う。
// TODO が付いた値は表だけでは決まらないため仮置き。プランナー確認待ち。
public static class ClassSkills
{
    // ---- スキルID ----
    public const string BraverRengeki = "class.braver.rengeki";
    public const string BraverInzone = "class.braver.inzone";
    public const string TridentShogeki = "class.trident.shogeki";
    public const string TridentInashi = "class.trident.inashi";
    public const string ArtemisSogeki = "class.artemis.sogeki";
    public const string ArtemisChimei = "class.artemis.chimei";
    public const string SpartanJinsei = "class.spartan.jinsei";
    public const string SpartanCover = "class.spartan.cover";
    public const string PaladinMoshin = "class.paladin.moshin";
    public const string PaladinSmasher = "class.paladin.smasher";
    public const string PhalanxKnockback = "class.phalanx.knockback";
    public const string PhalanxHighShield = "class.phalanx.highshield";
    public const string LightMichibiki = "class.light.michibiki";
    public const string LightTaikyaku = "class.light.taikyaku";
    public const string DarkBind = "class.dark.bind";
    public const string DarkSoulHunt = "class.dark.soulhunt";

    // ---- 数値(表に書かれているもの) ----
    private const float HalfDamage = 0.5f;          // 「通常攻撃の1/2ダメージ」
    private const float BuffRate = 0.10f;           // 各種10%バフ
    private const int BuffTurns = 2;                // 継続2ターン
    private const float ReActChance = 0.20f;        // ブレイバー 連撃: 再行動20%
    private const float DotRate = 0.10f;            // トライデント: 攻撃力の10%
    private const int ArtemisRangeBonus = 2;        // ルテミス: 攻撃範囲+2
    private const int KnockbackCells = 1;           // ファランクス: 1マス後退
    private const int BindMovePenalty = 2;          // ダークウィザード: 移動-2
    private const int RetreatMoveBonus = 2;         // ライトソーサラー: 行動範囲+2

    // ---- 仮置き(TODO: プランナー確認) ----
    private const int DotTurns = 2;                 // 持続ダメージのターン数(表に記載なし)
    private const float CriticalBonus = 10f;        // クリティカル+10%。UnitBattleStats.CriticalBonus の単位が未確定
    private const int BindTurns = 1;                // バインドの継続(表に記載なし。カルマと同じ1ターン)
    private const int PullRadius = 1;               // 導き「範囲2×2」: 中心からの半径(奇数サイズにできないため仮)
    private const int BindRadius = 2;               // バインド「効果範囲4×4」: 同上(5×5として仮)

    public static void Register(SkillManager m)
    {
        // ---- ブレイバー ----
        AddAttack(m, BraverRengeki, "連撃", ClassIds.Braver, 1f,
            onHit: (u, t, r, mgr) =>
            {
                // 通常のダメージ + 20%で再行動
                if (UnityEngine.Random.value < ReActChance)
                {
                    ClassSkillSupport.RequestReAct(u);
                }
            });

        AddAttack(m, BraverInzone, "インゾーン", ClassIds.Braver, HalfDamage,
            onHit: (u, t, r, mgr) =>
                BuffSelf(u, "cls.inzone", SkillStat.Speed, BuffRate, mgr));

        // ---- トライデント ----
        AddAttack(m, TridentShogeki, "衝撃槍", ClassIds.Trident, 1f,
            onHit: (u, t, r, mgr) =>
            {
                // 通常のダメージ + 持続ダメージ(使用者の攻撃力の10%)
                UnitView hit = r.ActualDefender != null ? r.ActualDefender : t;
                int amount = Mathf.Max(
                    1, Mathf.FloorToInt(u.State.CombatStats.Attack * DotRate));

                ClassSkillSupport.ApplyDot(hit, amount, mgr.Turn + DotTurns + 1);
            });

        AddAttack(m, TridentInashi, "いなし", ClassIds.Trident, HalfDamage,
            onHit: (u, t, r, mgr) =>
                BuffSelf(u, "cls.inashi", SkillStat.Evasion, BuffRate, mgr));

        // ---- ルテミス ----
        AddAttack(m, ArtemisSogeki, "遠距離狙撃", ClassIds.Artemis, 1f,
            // 通常攻撃の最大射程を+2(射程の形はマンハッタン距離と仮定。TODO: 確認)
            rangeFn: (u, mgr) =>
            {
                UnitBattleStats s = u.State.CombatStats;

                return SkillTargeting.CellsInRange(
                    mgr.Grid, u.State.Position,
                    s.MinAttackRange, s.MaxAttackRange + ArtemisRangeBonus);
            });

        AddAttack(m, ArtemisChimei, "致命の一矢", ClassIds.Artemis, HalfDamage,
            onHit: (u, t, r, mgr) =>
                BuffSelfFlat(u, "cls.chimei", SkillStat.Critical, CriticalBonus, mgr));

        // ---- スパルタン ----
        AddSelf(m, SpartanJinsei, "靱性", ClassIds.Spartan,
            canUse: c => !ClassSkillSupport.HasTough(c.User),
            execute: c =>
            {
                // 攻撃はしない。致死ダメージを一度だけ耐える
                ClassSkillSupport.GrantTough(c.User);
                return true;
            });

        AddAdjacentAlly(m, SpartanCover, "カバームーブ", ClassIds.Spartan,
            execute: c =>
            {
                // 次のターンの初めまで、味方のダメージを半分肩代わりする
                if (c.Targets.Count != 1) return false;

                ClassSkillSupport.ApplyCover(c.User, c.Targets[0], c.Turn + 1);
                return true;
            });

        // ---- パラディン ----
        AddAttack(m, PaladinMoshin, "猛進", ClassIds.Paladin, 1f,
            // 隣接(上下左右)の敵のみ。敵の向こう側が空いていること
            rangeFn: (u, mgr) =>
                SkillTargeting.CellsInRange(mgr.Grid, u.State.Position, 1, 1),
            targetOk: (u, t, mgr) => LungeCell(u, t, mgr).HasValue,
            after: (u, t, mgr) =>
            {
                // 攻撃後、敵を挟んで2マス先へ移動(敵の位置は変わらない)
                Vector2Int? dest = LungeCell(u, t, mgr);

                if (dest.HasValue)
                {
                    SkillBattleAPI.TryMoveUnit(mgr.Grid, mgr.AllUnits, u, dest.Value);
                }
            });

        AddAttack(m, PaladinSmasher, "スマッシャー", ClassIds.Paladin, HalfDamage,
            onHit: (u, t, r, mgr) =>
                BuffSelfFlat(u, "cls.smasher", SkillStat.Critical, CriticalBonus, mgr));

        // ---- ファランクス ----
        AddSingleEnemy(m, PhalanxKnockback, "ノックバック", ClassIds.Phalanx,
            targetOk: (u, t, mgr) => KnockbackCell(u, t, mgr).HasValue,
            execute: c =>
            {
                // 攻撃はしない。敵を使用者と反対方向に1マス後退させる
                if (c.Targets.Count != 1) return false;

                Vector2Int? dest = KnockbackCell(c.User, c.Targets[0], c.Manager);

                return dest.HasValue &&
                    SkillBattleAPI.TryMoveUnit(
                        c.Grid, c.AllUnits, c.Targets[0], dest.Value);
            });

        AddAttack(m, PhalanxHighShield, "ハイシールダー", ClassIds.Phalanx, HalfDamage,
            onHit: (u, t, r, mgr) =>
                BuffSelf(u, "cls.highshield", SkillStat.AttackDefense, BuffRate, mgr));

        // ---- ライトソーサラー ----
        AddArea(m, LightMichibiki, "導き", ClassIds.LightSorcerer, PullRadius,
            execute: c =>
            {
                // 指定した座標を起点に、範囲内の敵を吸引する
                if (!c.TargetCell.HasValue) return false;

                return PullEnemies(c, c.TargetCell.Value, PullRadius) > 0;
            });

        AddAttack(m, LightTaikyaku, "退却術", ClassIds.LightSorcerer, HalfDamage,
            onHit: (u, t, r, mgr) =>
            {
                // 次ターンの行動範囲+2(今ターンの残りには影響しない)
                SkillBattleAPI.TrySetModifier(
                    u, "cls.taikyaku", SkillStat.MoveRange,
                    RetreatMoveBonus, mgr.Turn + 2);
            });

        // ---- ダークウィザード ----
        AddArea(m, DarkBind, "バインド", ClassIds.DarkWizard, BindRadius,
            execute: c =>
            {
                // 範囲内の敵の移動マスを減らす
                int applied = 0;
                string key = "cls.bind." + c.User.State.CombatStats.CharacterId;

                foreach (UnitView t in c.Targets)
                {
                    if (SkillBattleAPI.TrySetModifier(
                            t, key, SkillStat.MoveRange,
                            -BindMovePenalty, c.Turn + BindTurns))
                    {
                        applied++;
                    }
                }

                return applied > 0;
            });

        AddAttack(m, DarkSoulHunt, "ソウルハント", ClassIds.DarkWizard, 1f,
            onHit: (u, t, r, mgr) =>
            {
                // 与えたダメージの半分、HPを回復する
                int heal = r.AppliedDamage / 2;

                if (heal > 0)
                {
                    SkillBattleAPI.TryHeal(u, heal, out _);
                }
            });
    }

    // ========================================
    // 共通ヘルパー
    // ========================================

    private static bool IsEnemy(UnitView u, UnitView t) =>
        SkillBattleAPI.IsAlive(t) && t.State.Team != u.State.Team;

    private static bool IsAlly(UnitView u, UnitView t) =>
        t != u && SkillBattleAPI.IsAlive(t) && t.State.Team == u.State.Team;

    // 通常攻撃の範囲
    private static HashSet<Vector2Int> NormalAttackCells(
        UnitView u, SkillManager mgr) =>
        AttackRangeCalculator.Calculate(
            mgr.Grid, u.State.Position, u.State.CombatStats);

    // 自分への「割合バフ」: 現在値(補正を除いた基礎値)× rate を加算
    private static void BuffSelf(
        UnitView u, string key, SkillStat stat, float rate, SkillManager mgr)
    {
        UnitBattleStats s = u.State.CombatStats;

        float current = 0f;

        switch (stat)
        {
            case SkillStat.Speed: current = s.Speed; break;
            case SkillStat.Evasion: current = s.Evasion; break;
            case SkillStat.AttackDefense: current = s.AttackDefense; break;
            case SkillStat.MagicDefense: current = s.MagicDefense; break;
            case SkillStat.Attack: current = s.Attack; break;
            case SkillStat.Magic: current = s.Magic; break;
        }

        float baseValue = current - s.Skills.GetModifier(stat);

        SkillBattleAPI.TrySetModifier(
            u, key, stat, baseValue * rate, mgr.Turn + BuffTurns);
    }

    // 自分への固定値バフ(クリティカルなど、割合の基準が無いもの)
    private static void BuffSelfFlat(
        UnitView u, string key, SkillStat stat, float amount, SkillManager mgr)
    {
        SkillBattleAPI.TrySetModifier(
            u, key, stat, amount, mgr.Turn + BuffTurns);
    }

    // パラディンの突進先: 敵を挟んで2マス先(使用者→敵の延長線上)。使えないなら null
    private static Vector2Int? LungeCell(UnitView u, UnitView t, SkillManager mgr)
    {
        Vector2Int dir = t.State.Position - u.State.Position;

        if (Mathf.Abs(dir.x) + Mathf.Abs(dir.y) != 1) return null;

        Vector2Int dest = t.State.Position + dir;

        if (!mgr.Grid.IsWalkable(dest) ||
            SkillBattleAPI.IsOccupied(dest, mgr.AllUnits, u))
        {
            return null;
        }

        return dest;
    }

    // ファランクスの後退先: 使用者と反対方向(斜めなら差の大きい軸)に1マス。壁・占有なら null
    private static Vector2Int? KnockbackCell(UnitView u, UnitView t, SkillManager mgr)
    {
        Vector2Int diff = t.State.Position - u.State.Position;

        Vector2Int dir =
            Mathf.Abs(diff.x) >= Mathf.Abs(diff.y)
                ? new Vector2Int(Math.Sign(diff.x), 0)
                : new Vector2Int(0, Math.Sign(diff.y));

        if (dir == Vector2Int.zero) return null;

        Vector2Int dest = t.State.Position + dir * KnockbackCells;

        if (!mgr.Grid.IsWalkable(dest) ||
            SkillBattleAPI.IsOccupied(dest, mgr.AllUnits, t))
        {
            return null;
        }

        return dest;
    }

    // 範囲内の敵を origin に向かって引き寄せる。動かせた数を返す
    private static int PullEnemies(SkillContext c, Vector2Int origin, int radius)
    {
        List<UnitView> list = new List<UnitView>(c.Targets);

        // 起点に近い敵から動かす(後ろの敵が前の敵に詰まるように)
        list.Sort((a, b) =>
            Manhattan(a.State.Position, origin)
                .CompareTo(Manhattan(b.State.Position, origin)));

        int moved = 0;

        foreach (UnitView t in list)
        {
            Vector2Int start = t.State.Position;

            // 起点に着くか、塞がれるまで最大 radius 歩
            for (int i = 0; i < radius; i++)
            {
                Vector2Int pos = t.State.Position;
                Vector2Int diff = origin - pos;

                if (diff == Vector2Int.zero) break;

                Vector2Int step =
                    Mathf.Abs(diff.x) >= Mathf.Abs(diff.y)
                        ? new Vector2Int(Math.Sign(diff.x), 0)
                        : new Vector2Int(0, Math.Sign(diff.y));

                if (!SkillBattleAPI.TryMoveUnit(
                        c.Grid, c.AllUnits, t, pos + step))
                {
                    break;
                }
            }

            if (t.State.Position != start) moved++;
        }

        return moved;
    }

    private static int Manhattan(Vector2Int a, Vector2Int b) =>
        Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y);

    // ========================================
    // 登録ビルダー
    // ========================================

    // 攻撃型: 通常攻撃と同じ操作(予測表示 → 同じ敵をもう一度クリック)。
    // 倍率は SkillAttackScope で予測にも反映される。
    private static void AddAttack(
        SkillManager m, string id, string name, string classId, float multiplier,
        Func<UnitView, SkillManager, HashSet<Vector2Int>> rangeFn = null,
        Func<UnitView, UnitView, SkillManager, bool> targetOk = null,
        Action<UnitView, UnitView, BattleAttackPreview, SkillManager> onHit = null,
        Action<UnitView, UnitView, SkillManager> after = null)
    {
        if (rangeFn == null) rangeFn = NormalAttackCells;

        // 実際に選べるマス: 範囲内の敵のいるマス(targetOk があれば更に絞る)
        Func<UnitView, SkillManager, HashSet<Vector2Int>> valid = (u, mgr) =>
        {
            HashSet<Vector2Int> range = rangeFn(u, mgr);

            if (targetOk == null) return range;

            var cells = new HashSet<Vector2Int>();

            foreach (UnitView t in mgr.AllUnits)
            {
                if (IsEnemy(u, t) &&
                    range.Contains(t.State.Position) &&
                    targetOk(u, t, mgr))
                {
                    cells.Add(t.State.Position);
                }
            }

            return cells;
        };

        Func<SkillContext, bool> canUse = c =>
        {
            HashSet<Vector2Int> cells = valid(c.User, c.Manager);

            foreach (UnitView t in c.AllUnits)
            {
                if (IsEnemy(c.User, t) && cells.Contains(t.State.Position))
                {
                    return true;
                }
            }

            return false;
        };

        // TryUse 経由の同期実行(演出なし)。通常操作では SkillSelectionController が演出付きで行う
        Func<SkillContext, bool> execute = c =>
        {
            if (c.Targets.Count != 1 || !IsEnemy(c.User, c.Targets[0])) return false;

            UnitView target = c.Targets[0];

            if (!valid(c.User, c.Manager).Contains(target.State.Position)) return false;

            SkillAttackScope.Begin(c.User, multiplier);

            try
            {
                if (!BattleAttackExecutor.TryExecute(
                        c.User, target, out BattleAttackPreview r))
                {
                    return false;
                }

                if (onHit != null) onHit(c.User, target, r, c.Manager);

                SkillBattleAPI.RefreshDefeatVisual(r.ActualDefender != null ? r.ActualDefender : target);

                if (after != null) after(c.User, target, c.Manager);

                return true;
            }
            finally
            {
                SkillAttackScope.End();
            }
        };

        m.Register(new SkillData(
            id, name,
            isAvailable: u => ClassIds.IsClass(u, classId),
            canUse: canUse,
            execute: execute));

        SkillTargetRules.Register(id, new SkillTargetRule
        {
            AttackCount = 1,
            AttackMultiplier = multiplier,
            OnAttackHit = onHit,
            AfterAttack = after,
            GetRangeCells = rangeFn,
            GetValidCells = valid,
            GetAffectedCells = (u, c) => new HashSet<Vector2Int> { c },
            ResolveTargets = (u, c, mgr) =>
                SkillTargeting.InSquare(mgr.AllUnits, c, 0, t => IsEnemy(u, t))
        });
    }

    // 自分が対象(攻撃しない)
    private static void AddSelf(
        SkillManager m, string id, string name, string classId,
        Func<SkillContext, bool> canUse, Func<SkillContext, bool> execute)
    {
        m.Register(new SkillData(
            id, name,
            isAvailable: u => ClassIds.IsClass(u, classId),
            canUse: canUse,
            execute: execute));

        SkillTargetRules.Register(id, new SkillTargetRule
        {
            GetValidCells = (u, mgr) =>
                new HashSet<Vector2Int> { u.State.Position },
            GetAffectedCells = (u, c) => new HashSet<Vector2Int> { c },
            ResolveTargets = (u, c, mgr) => new List<UnitView> { u }
        });
    }

    // 隣接(上下左右)の味方が対象
    private static void AddAdjacentAlly(
        SkillManager m, string id, string name, string classId,
        Func<SkillContext, bool> execute)
    {
        Func<UnitView, SkillManager, HashSet<Vector2Int>> valid = (u, mgr) =>
        {
            var cells = new HashSet<Vector2Int>();

            foreach (UnitView t in mgr.AllUnits)
            {
                if (IsAlly(u, t) && SkillTargeting.Distance(u, t) == 1)
                {
                    cells.Add(t.State.Position);
                }
            }

            return cells;
        };

        m.Register(new SkillData(
            id, name,
            isAvailable: u => ClassIds.IsClass(u, classId),
            canUse: c => valid(c.User, c.Manager).Count > 0,
            execute: execute));

        SkillTargetRules.Register(id, new SkillTargetRule
        {
            RequireTarget = true,
            GetRangeCells = (u, mgr) =>
                SkillTargeting.CellsInRange(mgr.Grid, u.State.Position, 1, 1),
            GetValidCells = valid,
            GetAffectedCells = (u, c) => new HashSet<Vector2Int> { c },
            ResolveTargets = (u, c, mgr) =>
                SkillTargeting.InSquare(mgr.AllUnits, c, 0, t => IsAlly(u, t))
        });
    }

    // 通常攻撃範囲内の敵1体が対象(攻撃しない)
    private static void AddSingleEnemy(
        SkillManager m, string id, string name, string classId,
        Func<UnitView, UnitView, SkillManager, bool> targetOk,
        Func<SkillContext, bool> execute)
    {
        Func<UnitView, SkillManager, HashSet<Vector2Int>> valid = (u, mgr) =>
        {
            HashSet<Vector2Int> range = NormalAttackCells(u, mgr);
            var cells = new HashSet<Vector2Int>();

            foreach (UnitView t in mgr.AllUnits)
            {
                if (IsEnemy(u, t) &&
                    range.Contains(t.State.Position) &&
                    targetOk(u, t, mgr))
                {
                    cells.Add(t.State.Position);
                }
            }

            return cells;
        };

        m.Register(new SkillData(
            id, name,
            isAvailable: u => ClassIds.IsClass(u, classId),
            canUse: c => valid(c.User, c.Manager).Count > 0,
            execute: execute));

        SkillTargetRules.Register(id, new SkillTargetRule
        {
            RequireTarget = true,
            GetRangeCells = NormalAttackCells,
            GetValidCells = valid,
            GetAffectedCells = (u, c) => new HashSet<Vector2Int> { c },
            ResolveTargets = (u, c, mgr) =>
                SkillTargeting.InSquare(
                    mgr.AllUnits, c, 0,
                    t => IsEnemy(u, t) && targetOk(u, t, mgr))
        });
    }

    // 範囲スキル: 通常攻撃範囲内の好きなマスを中心に選び、範囲内の敵が対象
    private static void AddArea(
        SkillManager m, string id, string name, string classId, int radius,
        Func<SkillContext, bool> execute)
    {
        m.Register(new SkillData(
            id, name,
            isAvailable: u => ClassIds.IsClass(u, classId),
            // 範囲内に、中心にできるマスがあって、その範囲に敵がいること
            canUse: c =>
            {
                foreach (Vector2Int cell in NormalAttackCells(c.User, c.Manager))
                {
                    if (SkillTargeting.InSquare(
                            c.AllUnits, cell, radius, t => IsEnemy(c.User, t)).Count > 0)
                    {
                        return true;
                    }
                }

                return false;
            },
            execute: execute));

        SkillTargetRules.Register(id, new SkillTargetRule
        {
            // 敵がいない範囲は確定できない
            RequireTarget = true,
            GetRangeCells = NormalAttackCells,
            GetValidCells = NormalAttackCells,
            GetAffectedCells = (u, c) =>
                SkillTargeting.SquareCells(SkillManager.Instance.Grid, c, radius),
            ResolveTargets = (u, c, mgr) =>
                SkillTargeting.InSquare(mgr.AllUnits, c, radius, t => IsEnemy(u, t))
        });
    }
}
