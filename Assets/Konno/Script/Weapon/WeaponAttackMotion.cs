using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 攻撃したときに、ユニットが持っている武器を動かす(剣は斬る、槍は突く…)。
/// BattleCombatEffectPlayer.PlayAttack から呼ばれる(自分の攻撃・反撃の両方)。
/// 戦闘の演出用ステージ(BattleDuelActors)の複製にも、名前(Weapon_R_〜 / Weapon_L_〜)で武器を探して動かす。
/// 動きの種類と回す中心は WeaponSet の各手の「motion」「pivot」で決まる。
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
public static class WeaponAttackMotion
{
    /// <summary>
    /// 攻撃の動きを始める。
    /// </summary>
    /// <param name="attacker">攻撃するユニット</param>
    /// <param name="visual">見えているモデル(演出用ステージの複製。無ければユニット自身)</param>
    /// <param name="target">相手(向きを決めるのに使う)</param>
    /// <param name="hitDelay">攻撃が当たるまでの時間(秒)。この瞬間に振り切る</param>
    /// <param name="ranged">弓などの飛び道具(撃った瞬間に反動)</param>
    public static void Play(UnitView attacker, Transform visual, Transform target, float hitDelay, bool ranged)
    {
        if (attacker == null) return;
        UnitWeaponHolder holder = attacker.GetComponent<UnitWeaponHolder>();
        Play(holder, visual != null ? visual : attacker.transform,
             target != null ? target.position : attacker.transform.position + attacker.transform.forward, hitDelay, ranged);
    }

    /// <summary>UnitView の無い仮のキャラ(デバッグ用)でも使える版。</summary>
    public static void Play(UnitWeaponHolder holder, Transform visual, Vector3 targetPos, float hitDelay, bool ranged)
    {
        if (holder == null || holder.WeaponSet == null || visual == null) return;
        WeaponSet.Entry e = holder.WeaponSet.Find(holder.CurrentRangeType);
        if (e == null) return;
        Transform r = FindWeapon(visual, "Weapon_R_");
        Transform l = FindWeapon(visual, "Weapon_L_");
        Runner.Get().Run(r, e.rightHand, true, targetPos, hitDelay, ranged);
        Runner.Get().Run(l, e.leftHand, false, targetPos, hitDelay, ranged);
    }

    /// <summary>武器の名前から動きを決める。</summary>
    public static WeaponSet.Motion Resolve(WeaponSet.Grip grip, string objectName)
    {
        if (grip != null && grip.motion != WeaponSet.Motion.Auto) return grip.motion;
        string n = (grip != null && grip.prefab != null ? grip.prefab.name : objectName ?? "").ToLowerInvariant();
        if (n.Contains("shield")) return WeaponSet.Motion.Shield;
        if (n.Contains("lance") || n.Contains("spear")) return WeaponSet.Motion.Thrust;
        if (n.Contains("bow")) return WeaponSet.Motion.Bow;
        if (n.Contains("staff") || n.Contains("wand")) return WeaponSet.Motion.Staff;
        if (n.Contains("grimoire") || n.Contains("book")) return WeaponSet.Motion.Book;
        return WeaponSet.Motion.Slash;
    }

    private static Transform FindWeapon(Transform root, string prefix)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith(prefix)) return t;
        return null;
    }

    // ------------------------------------------------------------------ 動かす係(見えないオブジェクト)

    private sealed class Runner : MonoBehaviour
    {
        private static Runner instance;
        private readonly Dictionary<Transform, (Coroutine co, Vector3 p, Quaternion r, Vector3 s)> running =
            new Dictionary<Transform, (Coroutine, Vector3, Quaternion, Vector3)>();

        public static Runner Get()
        {
            if (instance != null) return instance;
            GameObject go = new GameObject("WeaponAttackMotion") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<Runner>();
            return instance;
        }

        public void Run(Transform w, WeaponSet.Grip grip, bool right, Vector3 targetPos, float hitDelay, bool ranged)
        {
            if (w == null || grip == null) return;
            WeaponSet.Motion m = Resolve(grip, w.name);
            if (m == WeaponSet.Motion.None) return;

            // 前の動きが途中なら、元の姿勢に戻してから始める
            Vector3 p0 = w.localPosition;
            Quaternion r0 = w.localRotation;
            Vector3 s0 = w.localScale;
            if (running.TryGetValue(w, out var prev))
            {
                if (prev.co != null) StopCoroutine(prev.co);
                p0 = prev.p; r0 = prev.r; s0 = prev.s;
                w.localPosition = p0; w.localRotation = r0; w.localScale = s0;
            }
            Coroutine co = StartCoroutine(Animate(w, grip, m, right, targetPos, hitDelay, ranged, p0, r0, s0));
            running[w] = (co, p0, r0, s0);
        }

        private IEnumerator Animate(Transform w, WeaponSet.Grip grip, WeaponSet.Motion m, bool right, Vector3 targetPos,
                                    float hitDelay, bool ranged, Vector3 p0, Quaternion r0, Vector3 s0)
        {
            Transform parent = w.parent;
            Vector3 pivot = grip.pivot;

            // 手の位置から見た「前」(相手の方向)・「上」・「外側」
            Vector3 fwd = Vector3.forward;
            if (parent != null)
            {
                Vector3 tp = parent.InverseTransformPoint(targetPos) - pivot;
                Vector3 up0 = parent.InverseTransformDirection(Vector3.up).normalized;
                tp -= up0 * Vector3.Dot(tp, up0);
                if (tp.sqrMagnitude > 1e-4f) fwd = tp.normalized;
            }
            Vector3 up = parent != null ? parent.InverseTransformDirection(Vector3.up).normalized : Vector3.up;
            Vector3 outSide = Vector3.Cross(up, fwd).normalized * (right ? 1f : -1f);

            // 武器の先の向き(剣は先が下向きのモデル、ほかは上向き)
            bool tipDown = grip.prefab != null && grip.prefab.name.ToLowerInvariant().Contains("sword");
            Vector3 restTip = (r0 * (tipDown ? Vector3.down : Vector3.up)).normalized;

            // 時間の区切り: 振りかぶる → 振り切る(当たる瞬間) → 止める → 戻す
            float h = Mathf.Clamp(hitDelay, 0.12f, 0.45f);
            if (ranged) h = 0.12f;                                    // 飛び道具は撃った瞬間に動く
            float windEnd = h * 0.6f, strikeEnd = h, holdEnd = h + 0.1f, end = holdEnd + 0.35f;

            for (float t = 0f; t < end; t += Time.deltaTime)
            {
                if (w == null) { running.Remove(w); yield break; }   // 演出用の複製が消えた
                float wind = 0f, strike = 0f, back = 0f;                // それぞれ 0..1
                if (t < windEnd) wind = EaseOut(t / windEnd);
                else if (t < strikeEnd) { wind = 1f; strike = EaseIn((t - windEnd) / (strikeEnd - windEnd)); }
                else if (t < holdEnd) { wind = 1f; strike = 1f; }
                else { wind = 1f; strike = 1f; back = EaseInOut((t - holdEnd) / (end - holdEnd)); }

                Quaternion q = Quaternion.identity;
                Vector3 offset = Vector3.zero;
                float scale = 1f;

                switch (m)
                {
                    case WeaponSet.Motion.Slash:
                    {
                        Vector3 dWind = (up * 1f - fwd * 0.4f + outSide * 0.15f).normalized;     // 頭の上・うしろ
                        Vector3 dHit = (fwd * 1f - up * 0.5f + outSide * 0.1f).normalized;       // 前の下へ振り下ろす
                        Vector3 d = t < windEnd ? Vector3.Slerp(restTip, dWind, wind)
                                  : t < holdEnd ? Vector3.Slerp(dWind, dHit, strike)
                                  : Vector3.Slerp(dHit, restTip, back);
                        q = Quaternion.FromToRotation(restTip, d);
                        offset = fwd * 0.18f * strike * (1f - back);                              // 少し踏み込む
                        break;
                    }
                    case WeaponSet.Motion.Thrust:
                    {
                        Vector3 dReady = (fwd + up * 0.12f).normalized;                          // ほぼ水平に構える
                        Vector3 d = t < holdEnd ? Vector3.Slerp(restTip, dReady, wind)
                                  : Vector3.Slerp(dReady, restTip, back);
                        q = Quaternion.FromToRotation(restTip, d);
                        float reach = -0.35f * wind + 1.05f * strike;                            // 引いてから突く
                        offset = dReady * reach * (1f - back);
                        break;
                    }
                    case WeaponSet.Motion.Bow:
                    {
                        float k = t < 0.3f ? Mathf.Sin(Mathf.PI * t / 0.3f) : 0f;                // 撃った反動
                        offset = (-fwd * 0.08f + up * 0.03f) * k;
                        q = Quaternion.AngleAxis(Mathf.Sin(t * 50f) * 6f * Mathf.Exp(-t * 8f), fwd); // 弦の震え
                        break;
                    }
                    case WeaponSet.Motion.Staff:
                    {
                        Vector3 dHit = (up + fwd * 0.9f).normalized;                             // 相手に向けて振る
                        Vector3 d = t < windEnd ? restTip
                                  : t < holdEnd ? Vector3.Slerp(restTip, dHit, strike)
                                  : Vector3.Slerp(dHit, restTip, back);
                        q = Quaternion.FromToRotation(restTip, d);
                        offset = (up * 0.35f * wind + fwd * 0.15f * strike) * (1f - back);       // 掲げる
                        break;
                    }
                    case WeaponSet.Motion.Book:
                    {
                        float spin = t < holdEnd ? 360f * EaseInOut(t / holdEnd) : 360f;
                        q = Quaternion.AngleAxis(spin, up);                                      // くるっと回る
                        offset = (up * 0.3f * wind + fwd * 0.1f * strike) * (1f - back);         // 浮き上がる
                        scale = 1f + 0.3f * strike * (1f - back);
                        break;
                    }
                    case WeaponSet.Motion.Shield:
                    {
                        offset = (-fwd * 0.1f * wind * (1f - strike) + fwd * 0.3f * strike) * (1f - back); // 押し出す
                        break;
                    }
                }

                w.localRotation = q * r0;
                w.localPosition = pivot + q * (p0 - pivot) + offset;
                w.localScale = s0 * scale;
                yield return null;
            }

            if (w != null)
            {
                w.localPosition = p0;
                w.localRotation = r0;
                w.localScale = s0;
                running.Remove(w);
            }
        }

        private static float EaseOut(float x) { x = Mathf.Clamp01(x); return 1f - (1f - x) * (1f - x) * (1f - x); }
        private static float EaseIn(float x) { x = Mathf.Clamp01(x); return x * x; }
        private static float EaseInOut(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }
    }
}
