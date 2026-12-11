using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 昼夜切り替え時にクラスチェンジエフェクトを再生する。
/// 実際の戦闘能力値やクラス変更処理には干渉しない。
/// </summary>
[DisallowMultipleComponent]
public sealed class ClassChangeEffectPlayer : MonoBehaviour
{
    [Header("クラスチェンジPrefab")]
    [SerializeField]
    private GameObject lightEffectPrefab;

    [SerializeField]
    private GameObject darkEffectPrefab;

    [Header("エフェクト設定")]
    [SerializeField, Min(0.01f)]
    private float effectScale = 1f;

    [SerializeField]
    private float heightOffset = 0.02f;

    [SerializeField]
    private bool showLogs = true;

    private readonly List<FEEffect> activeEffects =
        new List<FEEffect>();

    // ========================================
    // エフェクト再生中の判定
    // ========================================

    public bool IsPlaying
    {
        get
        {
            for (int i = activeEffects.Count - 1;
                 i >= 0;
                 i--)
            {
                FEEffect effect = activeEffects[i];

                if (effect == null ||
                    !effect.gameObject.activeInHierarchy ||
                    !effect.IsPlaying)
                {
                    activeEffects.RemoveAt(i);

                    continue;
                }
            }

            return activeEffects.Count > 0;
        }
    }

    // ========================================
    // 全対象へ一斉再生
    // ========================================

    public void PlayForUnits(
        IReadOnlyList<UnitView> units,
        BattleClassMode mode)
    {
        StopEffects();

        if (units == null || !isActiveAndEnabled)
        {
            return;
        }

        GameObject prefab =
            mode == BattleClassMode.Light
                ? lightEffectPrefab
                : darkEffectPrefab;

        if (prefab == null)
        {
            Debug.LogWarning(
                "ClassChangeEffectPlayer: " +
                "エフェクトPrefabが未設定です。",
                this
            );

            return;
        }

        foreach (UnitView unit in units)
        {
            // 戦闘不能・非表示ユニットは除外。
            if (!BattleUnitLife.IsAlive(unit))
            {
                continue;
            }

            PlayEffect(unit, prefab);
        }
    }

    // ========================================
    // 1体分のエフェクト再生
    // ========================================

    private void PlayEffect(
        UnitView unit,
        GameObject prefab)
    {
        // UnitViewの座標はグリッド上の位置。
        Vector3 position =
            unit.transform.position +
            Vector3.up * heightOffset;

        // キャラの向きやモデルの拡大率に影響されないよう、
        // ユニットの子にはしない。
        GameObject instance = Instantiate(
            prefab,
            position,
            Quaternion.identity
        );

        instance.transform.localScale *=
            effectScale;

        FEEffect effect =
            instance.GetComponent<FEEffect>();

        if (effect == null)
        {
            Debug.LogError(
                "クラスチェンジPrefabに" +
                "FEEffectがありません。",
                prefab
            );

            Destroy(instance);

            return;
        }

        effect.destroyOnFinish = true;

        // 全ユニット同時発動でも画面を揺らさない。
        effect.shakeAmplitude = 0f;
        effect.hitStopDuration = 0f;

        if (!instance.activeSelf)
        {
            instance.SetActive(true);
        }

        if (!effect.IsPlaying)
        {
            effect.Play();
        }

        activeEffects.Add(effect);

        if (showLogs)
        {
            Debug.Log(
                "【クラスチェンジ演出】" +
                unit.State.CombatStats.CharacterName +
                " → " +
                unit.State.CombatStats.CurrentClassName,
                unit
            );
        }
    }

    // ========================================
    // 再生中のエフェクトを停止
    // ========================================

    public void StopEffects()
    {
        foreach (FEEffect effect in activeEffects)
        {
            if (effect == null)
            {
                continue;
            }

            effect.Stop();

            effect.gameObject.SetActive(false);

            Destroy(effect.gameObject);
        }

        activeEffects.Clear();
    }

    private void OnDisable()
    {
        StopEffects();
    }
}