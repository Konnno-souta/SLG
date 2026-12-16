using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// メインのバトルで、最後に敵を倒した味方を覚えておく。
/// SkillManager の AttackResolved（通常攻撃・反撃・追加攻撃）を見て、
/// 攻撃で敵の HP が 0 になった時の攻撃側を記録する。
/// シーンに置かなくても、ゲーム開始時に自動で動く。
/// StageClearPanel が LastDefeaterData を見て、左下のキャラの画像を選ぶ。
/// </summary>
public static class BattleLastDefeatTracker
{
    /// <summary>最後に敵を倒した味方（まだいなければ null）</summary>
    public static UnitView LastDefeater { get; private set; }

    /// <summary>最後に敵を倒した味方のデータ（Character.csv の1行）</summary>
    public static CharacterData LastDefeaterData { get; private set; }

    static SkillManager subscribed;
    static bool sceneHooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Init()
    {
        Clear();
        subscribed = null;

        var go = new GameObject("[BattleLastDefeatTracker]");
        go.hideFlags = HideFlags.HideInHierarchy;
        Object.DontDestroyOnLoad(go);
        go.AddComponent<Watcher>();

        if (!sceneHooked)
        {
            sceneHooked = true;
            SceneManager.sceneLoaded += (scene, mode) =>
            {
                if (mode == LoadSceneMode.Single) Clear();
            };
        }
    }

    /// <summary>記録を消す（バトル開始時など）</summary>
    public static void Clear()
    {
        LastDefeater = null;
        LastDefeaterData = null;
    }

    static void OnAttackResolved(SkillAttackContext context, BattleAttackPreview result)
    {
        if (context == null || context.IsPreview) return;
        if (!result.IsHit || result.RemainingHP > 0) return;

        UnitView defender = result.ActualDefender ? result.ActualDefender : context.Defender;
        UnitView attacker = context.Attacker;
        if (!defender || defender.State == null || defender.State.Team != UnitTeam.Enemy) return;
        if (!attacker || attacker.State == null || attacker.State.Team != UnitTeam.Ally) return;

        LastDefeater = attacker;
        LastDefeaterData = attacker.MasterData;
    }

    // SkillManager が出てきたら、そのイベントにつなぐ
    sealed class Watcher : MonoBehaviour
    {
        void Update()
        {
            var sm = SkillManager.Instance;
            if (ReferenceEquals(sm, subscribed)) return;
            if (!ReferenceEquals(subscribed, null)) subscribed.AttackResolved -= OnAttackResolved;
            subscribed = sm;
            if (sm) sm.AttackResolved += OnAttackResolved;
        }

        void OnDestroy()
        {
            if (!ReferenceEquals(subscribed, null)) subscribed.AttackResolved -= OnAttackResolved;
            subscribed = null;
        }
    }
}
