using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// スキルによるステータス上昇・低下演出を管理する。
/// 既存のStatStripeFXを利用する。
/// </summary>
[DisallowMultipleComponent]
public sealed class SkillStatEffectPlayer : MonoBehaviour
{
    public static SkillStatEffectPlayer Instance
    {
        get;
        private set;
    }

    [Header("エフェクトPrefab")]
    [SerializeField]
    private StatStripeFX statUpPrefab;

    [SerializeField]
    private StatStripeFX statDownPrefab;

    [Header("表示設定")]
    [SerializeField, Min(0.01f)]
    private float effectScale = 1f;

    [SerializeField]
    private float heightOffset = 0.02f;

    [SerializeField]
    private bool followUnit = true;

    [SerializeField]
    private bool showLogs = true;

    // ユニットごとに再生中のエフェクトを管理。
    private sealed class ActiveEffect
    {
        public StatStripeFX Effect;
        public bool IsUp;
    }

    private readonly Dictionary<UnitView, ActiveEffect>
        activeEffects =
            new Dictionary<UnitView, ActiveEffect>();

    private readonly List<UnitView> removeTargets =
        new List<UnitView>();

    // ========================================
    // 初期化
    // ========================================

    private void Awake()
    {
        if (Instance != null &&
            Instance != this)
        {
            Debug.LogWarning(
                "SkillStatEffectPlayerが重複しています。",
                this
            );

            enabled = false;

            return;
        }

        Instance = this;
    }

    // ========================================
    // 外部から呼び出す処理
    // ========================================

    public static void PlayUp(UnitView target)
    {
        if (Instance != null)
        {
            Instance.PlayEffect(
                target,
                true
            );
        }
    }

    public static void PlayDown(UnitView target)
    {
        if (Instance != null)
        {
            Instance.PlayEffect(
                target,
                false
            );
        }
    }

    // ========================================
    // エフェクト再生
    // ========================================

    public void PlayEffect(
        UnitView target,
        bool isUp)
    {
        if (!isActiveAndEnabled ||
            !BattleUnitLife.IsAlive(target))
        {
            return;
        }

        StatStripeFX prefab =
            isUp
                ? statUpPrefab
                : statDownPrefab;

        if (prefab == null)
        {
            Debug.LogWarning(
                "ステータスエフェクトPrefabが未設定です。",
                this
            );

            return;
        }

        // ====================================
        // エフェクトの重複防止
        // ====================================

        if (activeEffects.TryGetValue(
                target,
                out ActiveEffect previous))
        {
            if (previous.Effect != null)
            {
                // 同じ種類の演出が再生中なら
                // 新たに重ねて生成しない。
                if (previous.IsUp == isUp &&
                    previous.Effect.IsPlaying)
                {
                    return;
                }

                // 異なる種類の場合は切り替える。
                DestroyEffect(previous.Effect);
            }

            activeEffects.Remove(target);
        }

        // ====================================
        // 足元にエフェクト生成
        // ====================================

        Vector3 position =
            GetEffectPosition(target);

        StatStripeFX effect = Instantiate(
            prefab,
            position,
            Quaternion.identity
        );

        // 再生設定。
        effect.statUp = isUp;
        effect.loop = false;
        effect.destroyOnFinish = true;

        effect.characterScale *=
            effectScale;

        // キャラクターのマテリアルを
        // 他の演出と競合させない。
        effect.tintTargets = null;

        if (!effect.gameObject.activeSelf)
        {
            effect.gameObject.SetActive(true);
        }

        effect.enabled = true;

        // サイズ変更後に反映して再生。
        effect.Play();

        activeEffects[target] =
            new ActiveEffect
            {
                Effect = effect,
                IsUp = isUp
            };

        if (showLogs)
        {
            string effectName =
                isUp
                    ? "ステータス上昇"
                    : "ステータス低下";

            Debug.Log(
                $"【{effectName}演出】" +
                target.State.CombatStats.CharacterName,
                target
            );
        }
    }

    // ========================================
    // 毎フレーム更新
    // ========================================

    private void LateUpdate()
    {
        removeTargets.Clear();

        foreach (var pair in activeEffects)
        {
            UnitView target = pair.Key;

            StatStripeFX effect =
                pair.Value.Effect;

            if (effect == null)
            {
                removeTargets.Add(target);

                continue;
            }

            // 戦闘不能になった場合は演出終了。
            if (!BattleUnitLife.IsAlive(target))
            {
                DestroyEffect(effect);

                removeTargets.Add(target);

                continue;
            }

            // 再生終了済みのエフェクトを除外。
            if (!effect.IsPlaying)
            {
                DestroyEffect(effect);

                removeTargets.Add(target);

                continue;
            }

            // ユニットが移動しても追従する。
            if (followUnit)
            {
                effect.transform.position =
                    GetEffectPosition(target);
            }
        }

        foreach (UnitView target in removeTargets)
        {
            activeEffects.Remove(target);
        }
    }

    // ========================================
    // エフェクトの座標
    // ========================================

    private Vector3 GetEffectPosition(
        UnitView target)
    {
        return target.transform.position +
               Vector3.up * heightOffset;
    }

    // ========================================
    // エフェクト破棄
    // ========================================

    private void DestroyEffect(
        StatStripeFX effect)
    {
        if (effect == null)
        {
            return;
        }

        effect.Stop();

        effect.gameObject.SetActive(false);

        Destroy(effect.gameObject);
    }

    public void StopAllEffects()
    {
        foreach (ActiveEffect active
                 in activeEffects.Values)
        {
            DestroyEffect(active.Effect);
        }

        activeEffects.Clear();
    }

    private void OnDisable()
    {
        StopAllEffects();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }
}