using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 戦闘で、味方のキャラごとに敵を何体倒したかを数える。
/// どこにも付けなくていい（ゲーム開始時に自動で動き出す）。
///   ・SkillManager の AttackResolved（攻撃が終わった時の通知）を見て数える
///   ・攻撃が当たって、敵の HP が 0 になったら、攻撃した味方の撃破数を 1 増やす
///   ・シーンを読み込み直すと 0 に戻る
/// 毒などの持続ダメージで倒した分は数えない（攻撃した人が分からないため）。
/// </summary>
public static class BattleKillCounter
{
    public sealed class Record
    {
        public UnitView unit;
        public string name;
        /// <summary>倒した数</summary>
        public int kills;
        /// <summary>敵に与えたダメージの合計（倒した数が同じ時に使う）</summary>
        public int damage;
        /// <summary>最初に敵を倒した順番（倒した数もダメージも同じ時に使う）</summary>
        public int firstKillOrder = int.MaxValue;
    }

    static readonly Dictionary<UnitView, Record> records = new Dictionary<UnitView, Record>();
    static SkillManager subscribed;
    static int killOrder;

    /// <summary>数えた結果（倒した数が多い順）</summary>
    public static List<Record> Ranking
    {
        get
        {
            var list = new List<Record>(records.Values);
            list.Sort(Compare);
            return list;
        }
    }

    /// <summary>一番多く倒した味方。だれも倒していなければ null</summary>
    public static Record Top
    {
        get
        {
            Record best = null;
            foreach (var r in records.Values)
                if (r.kills > 0 && (best == null || Compare(r, best) < 0)) best = r;
            return best;
        }
    }

    /// <summary>そのキャラが倒した数</summary>
    public static int GetKills(UnitView unit) =>
        unit != null && records.TryGetValue(unit, out var r) ? r.kills : 0;

    /// <summary>数え直す（0 に戻す）</summary>
    public static void ResetCounts()
    {
        records.Clear();
        killOrder = 0;
    }

    // 倒した数が多い → ダメージが多い → 先に倒した の順
    static int Compare(Record a, Record b)
    {
        if (a.kills != b.kills) return b.kills.CompareTo(a.kills);
        if (a.damage != b.damage) return b.damage.CompareTo(a.damage);
        return a.firstKillOrder.CompareTo(b.firstKillOrder);
    }

    // =========================================================================
    // 自動で動かす
    // =========================================================================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        ResetCounts();
        subscribed = null;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;

        var go = new GameObject("[BattleKillCounter]");
        go.hideFlags = HideFlags.HideInHierarchy;
        Object.DontDestroyOnLoad(go);
        go.AddComponent<Runner>();
    }

    static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (mode == LoadSceneMode.Single) ResetCounts();
    }

    /// <summary>SkillManager が出てきたら（入れ替わったら）通知を受け取るようにする</summary>
    sealed class Runner : MonoBehaviour
    {
        void Update()
        {
            var sm = SkillManager.Instance;
            if (ReferenceEquals(sm, subscribed)) return;
            if (subscribed) subscribed.AttackResolved -= OnAttackResolved;
            subscribed = sm;
            if (sm) sm.AttackResolved += OnAttackResolved;
        }
    }

    static void OnAttackResolved(SkillAttackContext context, BattleAttackPreview result)
    {
        if (context == null || context.IsPreview || !result.IsHit || result.AppliedDamage <= 0) return;

        UnitView attacker = context.Attacker;
        UnitView defender = result.ActualDefender ? result.ActualDefender : context.Defender;
        if (!attacker || !defender || attacker.State == null || defender.State == null) return;

        // 味方が敵に攻撃した時だけ数える
        if (attacker.State.Team != UnitTeam.Ally || defender.State.Team != UnitTeam.Enemy) return;

        if (!records.TryGetValue(attacker, out var r))
        {
            r = new Record
            {
                unit = attacker,
                name = attacker.MasterData != null ? attacker.MasterData.Name : attacker.name,
            };
            records[attacker] = r;
        }

        r.damage += result.AppliedDamage;
        if (result.RemainingHP <= 0)
        {
            r.kills++;
            if (r.firstKillOrder == int.MaxValue) r.firstKillOrder = ++killOrder;
        }
    }
}
