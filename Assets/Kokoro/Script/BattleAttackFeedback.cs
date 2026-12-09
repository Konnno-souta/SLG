using TMPro;
using UnityEngine;

/// <summary>
/// 命中・回避・クリティカルの表示を
/// 全攻撃で共通化する。
/// </summary>
public static class BattleAttackFeedback
{
    public static void Play(
        BattleCombatEffectPlayer effectPlayer,
        BattleCombatCameraController combatCamera,
        UnitView attacker,
        UnitView target,
        BattleAttackPreview result)
    {
        if (attacker == null ||
            target == null)
        {
            return;
        }

        // ========================================
        // 命中した場合
        // ========================================

        if (result.IsHit)
        {
            if (effectPlayer != null)
            {
                effectPlayer.PlayHit(
                    attacker,
                    target,
                    result.IsCritical
                );
            }
            else if (combatCamera != null)
            {
                combatCamera.GetEffectTransform(
                    target,
                    true
                );
            }

            // クリティカル表示
            if (result.IsCritical)
            {
                ShowLabel(
                    combatCamera,
                    target,
                    "CRITICAL",
                    new Color(
                        1f,
                        0.8f,
                        0.2f
                    )
                );
            }
        }

        // ========================================
        // 回避された場合
        // ========================================

        else
        {
            // 被弾エフェクトは再生しない。
            ShowLabel(
                combatCamera,
                target,
                "MISS",
                new Color(
                    0.85f,
                    0.95f,
                    1f
                )
            );
        }

        // ========================================
        // 攻撃結果ログ
        // ========================================

        Debug.Log(
            $"【{result.OutcomeText}】" +
            $"{attacker.name} → {target.name}" +
            $" 命中:{result.HitRate}%" +
            $" 必殺:{result.CriticalRate}%" +
            $" ダメージ:{result.AppliedDamage}",
            target
        );
    }

    // ========================================
    // 戦闘結果の文字表示
    // ========================================

    private static void ShowLabel(
        BattleCombatCameraController combatCamera,
        UnitView target,
        string label,
        Color color)
    {
        Transform actor =
            combatCamera != null
                ? combatCamera.GetEffectTransform(
                    target,
                    true
                )
                : target.transform;

        if (actor == null)
        {
            return;
        }

        Camera camera = Camera.main;

        if (camera == null)
        {
            return;
        }

        // ========================================
        // フォントを取得
        // ========================================

        TMP_FontAsset font = FindFont();

        if (font == null)
        {
            Debug.LogWarning(
                "戦闘結果表示用のフォントがありません。"
            );

            return;
        }

        GameObject root = null;

        try
        {
            // ========================================
            // 文字表示オブジェクトを生成
            // ========================================

            root = new GameObject(
                "BattleResult_" + label,
                typeof(RectTransform)
            );

            // 戦闘演出ステージ内に生成する。
            if (combatCamera != null &&
                combatCamera.EffectParent != null)
            {
                root.transform.SetParent(
                    combatCamera.EffectParent,
                    false
                );
            }

            // キャラクターの頭上に表示。
            root.transform.SetPositionAndRotation(
                actor.position + Vector3.up * 2.4f,
                camera.transform.rotation
            );

            // ========================================
            // TextMeshProの初期化
            // ========================================

            // 有効なGameObjectに追加する。
            TextMeshPro text =
                root.AddComponent<TextMeshPro>();

            text.font = font;

            text.text = label;

            text.fontSize = 3.5f;

            text.color = color;

            text.alignment =
                TextAlignmentOptions.Center;

            text.fontStyle =
                FontStyles.Bold;

            text.enableWordWrapping = false;

            text.rectTransform.sizeDelta =
                new Vector2(
                    5f,
                    1f
                );

            // メッシュを更新する。
            text.ForceMeshUpdate();

            // outlineWidthは直接変更しない。
            // フォントの既存マテリアルを使用する。

            // ========================================
            // 表示時間
            // ========================================

            // FEEffectを使用することで、
            // 戦闘演出終了待ちにも対応する。
            FEEffect lifetime =
                root.AddComponent<FEEffect>();

            lifetime.lifetime = 0.6f;

            lifetime.playOnEnable = true;

            lifetime.destroyOnFinish = true;
        }
        catch (System.Exception exception)
        {
            // 文字表示に失敗しても、
            // 攻撃・反撃・ターン処理を止めない。
            if (root != null)
            {
                Object.Destroy(root);
            }

            Debug.LogWarning(
                "戦闘結果の文字表示に失敗しました。\n" +
                exception.Message
            );
        }
    }

    // ========================================
    // 使用可能なフォントを取得
    // ========================================

    private static TMP_FontAsset FindFont()
    {
        // TextMeshProの標準フォントを優先する。
        TMP_FontAsset font =
            TMP_Settings.defaultFontAsset;

        if (font != null)
        {
            return font;
        }

        // 標準フォントがなければ、
        // 既存のUIからフォントを取得する。
        TMP_Text[] texts =
            Object.FindObjectsByType<TMP_Text>(
                FindObjectsSortMode.None
            );

        foreach (TMP_Text text in texts)
        {
            if (text != null &&
                text.font != null)
            {
                return text.font;
            }
        }

        return null;
    }
}