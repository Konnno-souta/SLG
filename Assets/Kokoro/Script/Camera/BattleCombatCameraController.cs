using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

public sealed class BattleCombatCameraController : MonoBehaviour
{
    [Header("カメラ")]
    [SerializeField]
    private Camera targetCamera;

    [SerializeField]
    private Behaviour[] temporarilyDisabledScripts;

    [Header("戦闘演出用ステージ")]
    [SerializeField]
    private bool useDuelStage = true;

    [SerializeField]
    private BattleDuelActors duelActors;

    [SerializeField]
    private Transform duelCameraPoint;

    [Header("戦闘時のカメラ位置")]
    [SerializeField, Min(0.1f)]
    private float backDistance = 3.5f;

    [SerializeField]
    private float sideDistance = 1.3f;

    [SerializeField, Min(0.1f)]
    private float cameraHeight = 2.8f;

    [SerializeField]
    private float focusHeight = 1.0f;

    [Header("戦闘時の画角")]
    [SerializeField]
    private bool usePerspectiveForCombat = true;

    [SerializeField, Range(15f, 90f)]
    private float combatFieldOfView = 48f;

    [SerializeField, Min(0.5f)]
    private float combatOrthographicSize = 2.8f;

    [Header("切り替え時間")]
    [SerializeField, Min(0f)]
    private float enterDuration = 0.6f;

    [SerializeField, Min(0f)]
    private float exitDuration = 0.5f;

    [Header("攻撃前の待機時間")]
    [SerializeField, Min(0f)]
    private float holdBeforeAttack = 1f;

    [Header("近接攻撃演出")]
    [SerializeField]
    private bool enableMeleeApproach = true;

    [SerializeField, Min(0.1f)]
    private float approachSpeed = 15f;

    [SerializeField, Min(0.1f)]
    private float meleeStopDistance = 1.35f;

    [Header("攻撃後の後退演出")]
    [SerializeField, Min(0f)]
    private float hitPauseBeforeRetreat = 0.12f;

    [SerializeField, Min(0f)]
    private float retreatDistance = 1f;

    [SerializeField, Min(0.1f)]
    private float retreatSpeed = 9f;

    [Header("被弾後のカメラ保持")]
    [SerializeField, Min(0f)]
    private float holdAfterHit = 0.8f;

    [Header("攻撃・反撃エフェクトの終了待ち")]
    [Tooltip("被弾してから次の動作へ移るまでの最短時間（実時間秒）")]
    [SerializeField, Min(0f)]
    private float minimumStrikeHold = 0.45f;

    [Tooltip("先攻の後退が完了してから反撃を開始するまでの間（実時間秒）")]
    [SerializeField, Min(0f)]
    private float counterReadyPause = 0.15f;

    [Tooltip("無限ループなどに備えたエフェクト終了待ちの上限（実時間秒）")]
    [SerializeField, Min(0.1f)]
    private float maximumEffectWait = 6f;

    [Header("戦闘専用UI")]
    [SerializeField]
    private BattleDuelHUD duelHud;

    // ====================================
    // 元のカメラ状態
    // ====================================

    private Vector3 savedPosition;
    private Quaternion savedRotation;

    private float savedFieldOfView;
    private float savedOrthographicSize;
    private bool savedOrthographic;

    private bool hasSavedState;
    private bool usingDuelStage;

    private bool[] previousScriptStates;

    // ====================================
    // 演出用
    // ====================================

    private GameObject fadeRoot;
    private CanvasGroup fadeGroup;

    private GameObject duelEffectRoot;

    // 近接攻撃の移動状態
    private Transform movingActor;
    private Vector3 approachStartPosition;
    private Vector3 approachDirection;

    public bool IsInCombat => hasSavedState;

    public bool IsUsingDuelStage =>
        hasSavedState && usingDuelStage;

    public Transform EffectParent =>
        IsUsingDuelStage && duelEffectRoot != null
            ? duelEffectRoot.transform
            : null;

    private void Awake()
    {
        if (targetCamera == null)
        {
            targetCamera = GetComponent<Camera>();
        }

        if (targetCamera == null)
        {
            targetCamera = Camera.main;
        }

        if (targetCamera == null)
        {
            Debug.LogError(
                "戦闘カメラ：Cameraが設定されていません。",
                this
            );
        }
    }

    // ====================================
    // 戦闘カメラへ移行
    // ====================================

    public IEnumerator EnterCombat(
        UnitView attacker,
        UnitView target)
    {
        if (targetCamera == null ||
            attacker == null ||
            target == null ||
            hasSavedState)
        {
            yield break;
        }

        SaveCameraState();
        SuspendCameraScripts();

        hasSavedState = true;
        movingActor = null;

        // ====================================
        // 戦闘演出用ステージ
        // ====================================

        if (TryPrepareDuelStage(attacker, target))
        {
            usingDuelStage = true;

            // 暗転
            yield return FadeTo(
                1f,
                enterDuration * 0.5f
            );

            if (!hasSavedState ||
                targetCamera == null)
            {
                RestoreImmediately();
                yield break;
            }

            ApplyCombatProjection();

            targetCamera.transform.SetPositionAndRotation(
                duelCameraPoint.position,
                duelCameraPoint.rotation
            );

            targetCamera.fieldOfView =
                combatFieldOfView;

            // 戦闘専用UIを開始
            if (duelHud == null && duelActors != null)
            {
                duelHud =
                    duelActors.GetComponent<BattleDuelHUD>();
            }

            if (duelHud != null &&
                duelHud.isActiveAndEnabled)
            {
                duelHud.Begin(
                    attacker,
                    target,
                    targetCamera,
                    this
                );
            }

            // 明転
            yield return FadeTo(
                0f,
                enterDuration * 0.5f
            );

            // キャラクターを見せる
            if (holdBeforeAttack > 0f)
            {
                yield return new WaitForSecondsRealtime(
                    holdBeforeAttack
                );
            }

            // 近接攻撃の場合だけ接近
            if (IsUsingDuelStage &&
                enableMeleeApproach &&
                IsMeleeAttacker(attacker))
            {
                yield return ApproachTarget(
                    attacker,
                    target
                );
            }

            yield break;
        }

        // ====================================
        // 従来の戦闘カメラ処理
        // ====================================

        Vector3 attackerPosition =
            attacker.transform.position;

        Vector3 targetPosition =
            target.transform.position;

        Vector3 forward =
            targetPosition - attackerPosition;

        forward.y = 0f;

        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = attacker.transform.forward;
            forward.y = 0f;
        }

        if (forward.sqrMagnitude < 0.0001f)
        {
            forward = Vector3.forward;
        }

        forward.Normalize();

        Vector3 right =
            Vector3.Cross(
                Vector3.up,
                forward
            ).normalized;

        Vector3 focusPoint =
            (attackerPosition + targetPosition) * 0.5f
            + Vector3.up * focusHeight;

        Vector3 desiredPosition =
            focusPoint
            - forward * backDistance
            + right * sideDistance
            + Vector3.up * cameraHeight;

        Quaternion desiredRotation =
            Quaternion.LookRotation(
                focusPoint - desiredPosition,
                Vector3.up
            );

        ApplyCombatProjection();

        yield return AnimateCamera(
            desiredPosition,
            desiredRotation,
            combatFieldOfView,
            enterDuration
        );
    }

    // ====================================
    // 反撃開始前の準備
    // ====================================

    public IEnumerator PrepareCounterAttack(
        UnitView counterAttacker,
        UnitView target)
    {
        if (!hasSavedState ||
            !BattleUnitLife.IsAlive(counterAttacker) ||
            !BattleUnitLife.IsAlive(target))
        {
            yield break;
        }

        // 先攻の攻撃・被弾エフェクトが
        // 終了するまで待つ。
        yield return WaitForStrikeEffects();

        if (!IsInCombat)
        {
            yield break;
        }

        // 最初の攻撃側を元の位置へ戻す。
        if (IsUsingDuelStage && movingActor != null)
        {
            yield return MoveActor(
                movingActor,
                approachStartPosition,
                retreatSpeed
            );
        }

        movingActor = null;

        // 後退が完了してから一拍置く。
        if (counterReadyPause > 0f)
        {
            yield return new WaitForSecondsRealtime(
                counterReadyPause
            );
        }

        if (!IsInCombat ||
            !BattleUnitLife.IsAlive(counterAttacker) ||
            !BattleUnitLife.IsAlive(target))
        {
            yield break;
        }

        if (!IsUsingDuelStage || duelActors == null)
        {
            yield break;
        }

        Transform counterActor =
            duelActors.GetActorTransform(counterAttacker);

        Transform targetActor =
            duelActors.GetActorTransform(target);

        // かばうなどで演出モデルが存在しない場合
        if (counterActor == null ||
            targetActor == null ||
            counterActor == counterAttacker.transform ||
            targetActor == target.transform)
        {
            yield return ExitCombat(false);

            if (BattleUnitLife.IsAlive(counterAttacker) &&
                BattleUnitLife.IsAlive(target))
            {
                yield return EnterCombat(
                    counterAttacker,
                    target
                );
            }

            yield break;
        }

        // 近接キャラクターは相手へ接近。
        // 弓・魔法は現在位置から反撃する。
        if (enableMeleeApproach &&
            IsMeleeAttacker(counterAttacker))
        {
            yield return ApproachTarget(
                counterAttacker,
                target
            );
        }
    }

    // ====================================
    // 攻撃エフェクトの終了待ち
    // ====================================

    private IEnumerator WaitForStrikeEffects()
    {
        float minimum = Mathf.Max(
            0f,
            Mathf.Max(
                minimumStrikeHold,
                hitPauseBeforeRetreat
            )
        );

        float timeout = Mathf.Max(
            minimum,
            maximumEffectWait
        );

        float start = Time.unscaledTime;

        while (IsInCombat)
        {
            float elapsed =
                Time.unscaledTime - start;

            bool playing =
                HasPlayingDuelEffects();

            // 最低待機時間を過ぎ、
            // エフェクトも終了している場合。
            if (elapsed >= minimum && !playing)
            {
                yield break;
            }

            // 無限待機を防ぐ。
            if (elapsed >= timeout)
            {
                if (playing)
                {
                    Debug.LogWarning(
                        "戦闘FXの終了待ちが上限に達しました。" +
                        "Prefabのlifetimeやループ設定を確認してください。",
                        this
                    );
                }

                yield break;
            }

            yield return null;
        }
    }

    // ====================================
    // エフェクトが再生中か確認
    // ====================================

    private bool HasPlayingDuelEffects()
    {
        if (!IsUsingDuelStage ||
            duelEffectRoot == null)
        {
            return false;
        }

        // FEEffectの再生状態を確認。
        FEEffect[] effects =
            duelEffectRoot.GetComponentsInChildren<FEEffect>(
                false
            );

        foreach (FEEffect effect in effects)
        {
            if (effect != null &&
                effect.isActiveAndEnabled &&
                effect.IsPlaying)
            {
                return true;
            }
        }

        // FEEffectを使用していない
        // ParticleSystemにも対応。
        ParticleSystem[] particles =
            duelEffectRoot.GetComponentsInChildren<ParticleSystem>(
                false
            );

        foreach (ParticleSystem particle in particles)
        {
            if (particle == null ||
                particle.GetComponentInParent<FEEffect>() != null)
            {
                continue;
            }

            // ループする装飾は待機対象から除外。
            if (!particle.main.loop &&
                particle.IsAlive(false))
            {
                return true;
            }
        }

        return false;
    }

    // ====================================
    // 近接クラス判定
    // ====================================

    private bool IsMeleeAttacker(UnitView attacker)
    {
        if (attacker == null ||
            attacker.State == null ||
            attacker.State.CombatStats == null)
        {
            return false;
        }

        string rangeType =
            attacker.State.CombatStats.RangeType;

        if (string.IsNullOrWhiteSpace(rangeType))
        {
            return false;
        }

        switch (rangeType.Trim().ToUpperInvariant())
        {
            case "BRAVER":
            case "TRIDENT":
            case "SPARTAN":
            case "PHALANX":
            case "CAVALIER":
            case "PALADIN":
                return true;

            case "ARTEMIS":
            case "LIGHT SORCERER":
            case "DARK WIZARD":
                return false;

            default:
                return false;
        }
    }

    // ====================================
    // 近接攻撃：敵へ素早く接近
    // ====================================

    private IEnumerator ApproachTarget(
        UnitView attacker,
        UnitView target)
    {
        if (duelActors == null)
        {
            yield break;
        }

        Transform attackerActor =
            duelActors.GetActorTransform(attacker);

        Transform targetActor =
            duelActors.GetActorTransform(target);

        // 本物のユニットは動かさない。
        if (attackerActor == null ||
            targetActor == null ||
            attackerActor == attacker.transform ||
            targetActor == target.transform)
        {
            yield break;
        }

        Vector3 direction =
            targetActor.position -
            attackerActor.position;

        direction.y = 0f;

        float distance = direction.magnitude;

        if (distance <= meleeStopDistance)
        {
            yield break;
        }

        direction.Normalize();

        // 後退用の情報を保存。
        movingActor = attackerActor;

        approachStartPosition =
            attackerActor.position;

        approachDirection = direction;

        Vector3 destination =
            targetActor.position
            - direction * meleeStopDistance;

        destination.y =
            attackerActor.position.y;

        attackerActor.rotation =
            Quaternion.LookRotation(
                direction,
                Vector3.up
            );

        // スピード感を維持して接近。
        yield return MoveActor(
            attackerActor,
            destination,
            approachSpeed
        );
    }

    // ====================================
    // 攻撃後：少し後退
    // ====================================

    private IEnumerator RetreatAfterHit()
    {
        if (movingActor == null ||
            !IsUsingDuelStage)
        {
            yield break;
        }

        float movedDistance = Vector3.Dot(
            movingActor.position -
            approachStartPosition,
            approachDirection
        );

        // 元の位置より後ろには下がらない。
        float distance = Mathf.Min(
            retreatDistance,
            Mathf.Max(0f, movedDistance)
        );

        if (distance <= 0.001f)
        {
            yield break;
        }

        Vector3 destination =
            movingActor.position -
            approachDirection * distance;

        yield return MoveActor(
            movingActor,
            destination,
            retreatSpeed
        );
    }

    // ====================================
    // 演出用モデルの移動
    // ====================================

    private IEnumerator MoveActor(
        Transform actor,
        Vector3 destination,
        float speed)
    {
        speed = Mathf.Max(0.1f, speed);

        while (actor != null &&
               IsUsingDuelStage &&
               (actor.position - destination)
                   .sqrMagnitude > 0.0001f)
        {
            actor.position =
                Vector3.MoveTowards(
                    actor.position,
                    destination,
                    speed * Time.unscaledDeltaTime
                );

            yield return null;
        }

        if (actor != null &&
            IsUsingDuelStage)
        {
            actor.position = destination;
        }
    }

    // ====================================
    // 戦闘ステージ準備
    // ====================================

    private bool TryPrepareDuelStage(
        UnitView attacker,
        UnitView target)
    {
        if (!useDuelStage)
        {
            return false;
        }

        if (duelActors == null)
        {
            duelActors =
                FindFirstObjectByType<BattleDuelActors>();
        }

        if (duelActors == null ||
            !duelActors.isActiveAndEnabled)
        {
            return false;
        }

        if (duelCameraPoint == null)
        {
            duelCameraPoint =
                duelActors.transform.Find("CameraPoint");
        }

        if (duelCameraPoint == null)
        {
            Debug.LogWarning(
                "CameraPointが設定されていません。",
                this
            );

            return false;
        }

        try
        {
            if (!duelActors.TryPrepare(attacker, target))
            {
                return false;
            }

            duelEffectRoot =
                new GameObject("DuelEffects");

            duelEffectRoot.transform.SetParent(
                duelActors.transform,
                false
            );

            return true;
        }
        catch (Exception ex)
        {
            Debug.LogException(ex, this);

            ClearDuelStage();

            return false;
        }
    }

    // ====================================
    // エフェクト再生位置の取得
    // ====================================

    public Transform GetEffectTransform(
        UnitView unit,
        bool isHitTarget = false)
    {
        if (unit == null)
        {
            return null;
        }

        if (IsUsingDuelStage &&
            duelActors != null)
        {
            if (isHitTarget)
            {
                Transform actor =
                    duelActors.GetHitActorTransform(unit);

                if (duelHud != null)
                {
                    duelHud.SetHitTarget(unit);
                }

                return actor;
            }

            return duelActors.GetActorTransform(unit);
        }

        return unit.transform;
    }

    // ====================================
    // 投影方式
    // ====================================

    private void ApplyCombatProjection()
    {
        if (usePerspectiveForCombat)
        {
            targetCamera.orthographic = false;
        }
        else
        {
            targetCamera.orthographic =
                savedOrthographic;

            if (targetCamera.orthographic)
            {
                targetCamera.orthographicSize =
                    combatOrthographicSize;
            }
        }
    }

    // ====================================
    // 通常カメラへ復帰
    // ====================================

    public IEnumerator ExitCombat(
        bool waitAfterHit = true)
    {
        if (!hasSavedState)
        {
            yield break;
        }

        if (targetCamera == null)
        {
            RestoreImmediately();
            yield break;
        }

        if (waitAfterHit)
        {
            // 最後の攻撃エフェクトが終了するまで待つ。
            // 反撃した場合は反撃エフェクトも待機する。
            yield return WaitForStrikeEffects();

            if (!hasSavedState)
            {
                yield break;
            }

            // 攻撃演出終了後に後退。
            if (IsUsingDuelStage &&
                movingActor != null)
            {
                yield return RetreatAfterHit();
            }

            // HP減少などの戦闘結果を見せる。
            if (holdAfterHit > 0f)
            {
                yield return new WaitForSecondsRealtime(
                    holdAfterHit
                );
            }
        }

        if (!hasSavedState)
        {
            yield break;
        }

        // ====================================
        // 元のマップへ戻る
        // ====================================

        if (usingDuelStage)
        {
            yield return FadeTo(
                1f,
                exitDuration * 0.5f
            );

            if (!hasSavedState)
            {
                yield break;
            }

            RestoreCameraView();

            ClearDuelStage();

            yield return FadeTo(
                0f,
                exitDuration * 0.5f
            );
        }
        else
        {
            yield return AnimateCamera(
                savedPosition,
                savedRotation,
                savedFieldOfView,
                exitDuration
            );

            RestoreCameraView();
        }

        RestoreCameraScripts();

        hasSavedState = false;

        HideFade();
    }

    // ====================================
    // 戦闘ステージ削除
    // ====================================

    private void ClearDuelStage()
    {
        if (duelHud != null)
        {
            duelHud.End();
        }

        movingActor = null;

        if (duelEffectRoot != null)
        {
            duelEffectRoot.SetActive(false);

            Destroy(duelEffectRoot);

            duelEffectRoot = null;
        }

        if (duelActors != null)
        {
            duelActors.ClearPresentation();
        }

        usingDuelStage = false;
    }

    // ====================================
    // 暗転用Canvasの生成
    // ====================================

    private void CreateFadeCanvas()
    {
        if (fadeRoot != null)
        {
            return;
        }

        fadeRoot = new GameObject(
            "BattleDuelTransition",
            typeof(RectTransform),
            typeof(Canvas),
            typeof(CanvasGroup)
        );

        Canvas canvas =
            fadeRoot.GetComponent<Canvas>();

        canvas.renderMode =
            RenderMode.ScreenSpaceOverlay;

        canvas.sortingOrder = 32000;

        fadeGroup =
            fadeRoot.GetComponent<CanvasGroup>();

        fadeGroup.alpha = 0f;
        fadeGroup.interactable = false;
        fadeGroup.blocksRaycasts = false;

        GameObject blackScreen =
            new GameObject(
                "BlackScreen",
                typeof(RectTransform),
                typeof(Image)
            );

        blackScreen.transform.SetParent(
            fadeRoot.transform,
            false
        );

        RectTransform rect =
            blackScreen.GetComponent<RectTransform>();

        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;

        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;

        Image image =
            blackScreen.GetComponent<Image>();

        image.color = Color.black;
        image.raycastTarget = false;

        fadeRoot.SetActive(false);
    }

    // ====================================
    // 暗転・明転
    // ====================================

    private IEnumerator FadeTo(
        float destination,
        float duration)
    {
        CreateFadeCanvas();

        fadeRoot.SetActive(true);

        float start = fadeGroup.alpha;
        float elapsed = 0f;

        while (elapsed < duration)
        {
            if (!hasSavedState ||
                fadeGroup == null)
            {
                yield break;
            }

            elapsed += Time.unscaledDeltaTime;

            float t = Mathf.Clamp01(
                elapsed / duration
            );

            fadeGroup.alpha = Mathf.Lerp(
                start,
                destination,
                t
            );

            yield return null;
        }

        if (fadeGroup == null ||
            !hasSavedState)
        {
            yield break;
        }

        fadeGroup.alpha = destination;

        if (destination <= 0f)
        {
            HideFade();
        }
    }

    private void HideFade()
    {
        if (fadeGroup != null)
        {
            fadeGroup.alpha = 0f;
        }

        if (fadeRoot != null)
        {
            fadeRoot.SetActive(false);
        }
    }

    // ====================================
    // 滑らかなカメラ移動
    // ====================================

    private IEnumerator AnimateCamera(
        Vector3 destination,
        Quaternion destinationRotation,
        float destinationFov,
        float duration)
    {
        if (targetCamera == null)
        {
            yield break;
        }

        Transform cameraTransform =
            targetCamera.transform;

        Vector3 startPosition =
            cameraTransform.position;

        Quaternion startRotation =
            cameraTransform.rotation;

        float startFov =
            targetCamera.fieldOfView;

        float elapsed = 0f;

        while (elapsed < duration)
        {
            if (!hasSavedState ||
                targetCamera == null)
            {
                yield break;
            }

            elapsed += Time.unscaledDeltaTime;

            float t = Mathf.Clamp01(
                elapsed / duration
            );

            t = Mathf.SmoothStep(0f, 1f, t);

            cameraTransform.position =
                Vector3.Lerp(
                    startPosition,
                    destination,
                    t
                );

            cameraTransform.rotation =
                Quaternion.Slerp(
                    startRotation,
                    destinationRotation,
                    t
                );

            if (!targetCamera.orthographic)
            {
                targetCamera.fieldOfView =
                    Mathf.Lerp(
                        startFov,
                        destinationFov,
                        t
                    );
            }

            yield return null;
        }

        if (targetCamera == null ||
            !hasSavedState)
        {
            yield break;
        }

        cameraTransform.SetPositionAndRotation(
            destination,
            destinationRotation
        );

        if (!targetCamera.orthographic)
        {
            targetCamera.fieldOfView =
                destinationFov;
        }
    }

    // ====================================
    // 元のカメラ状態を保存
    // ====================================

    private void SaveCameraState()
    {
        savedPosition =
            targetCamera.transform.position;

        savedRotation =
            targetCamera.transform.rotation;

        savedFieldOfView =
            targetCamera.fieldOfView;

        savedOrthographicSize =
            targetCamera.orthographicSize;

        savedOrthographic =
            targetCamera.orthographic;
    }

    private void RestoreCameraView()
    {
        if (targetCamera == null)
        {
            return;
        }

        targetCamera.transform.SetPositionAndRotation(
            savedPosition,
            savedRotation
        );

        targetCamera.orthographic =
            savedOrthographic;

        targetCamera.orthographicSize =
            savedOrthographicSize;

        targetCamera.fieldOfView =
            savedFieldOfView;
    }

    // ====================================
    // 通常カメラ操作を一時停止
    // ====================================

    private void SuspendCameraScripts()
    {
        if (temporarilyDisabledScripts == null)
        {
            return;
        }

        previousScriptStates =
            new bool[temporarilyDisabledScripts.Length];

        for (int i = 0;
            i < temporarilyDisabledScripts.Length;
            i++)
        {
            Behaviour script =
                temporarilyDisabledScripts[i];

            if (script == null ||
                script == this ||
                script == targetCamera)
            {
                continue;
            }

            previousScriptStates[i] =
                script.enabled;
        }

        for (int i = 0;
            i < temporarilyDisabledScripts.Length;
            i++)
        {
            Behaviour script =
                temporarilyDisabledScripts[i];

            if (script == null ||
                script == this ||
                script == targetCamera)
            {
                continue;
            }

            script.enabled = false;
        }
    }

    private void RestoreCameraScripts()
    {
        if (temporarilyDisabledScripts == null ||
            previousScriptStates == null)
        {
            return;
        }

        int count = Mathf.Min(
            temporarilyDisabledScripts.Length,
            previousScriptStates.Length
        );

        for (int i = 0; i < count; i++)
        {
            Behaviour script =
                temporarilyDisabledScripts[i];

            if (script == null ||
                script == this ||
                script == targetCamera)
            {
                continue;
            }

            script.enabled =
                previousScriptStates[i];
        }

        previousScriptStates = null;
    }

    // ====================================
    // 中断時の復帰
    // ====================================

    private void RestoreImmediately()
    {
        if (!hasSavedState)
        {
            HideFade();
            return;
        }

        RestoreCameraView();

        if (usingDuelStage)
        {
            ClearDuelStage();
        }

        RestoreCameraScripts();

        hasSavedState = false;

        HideFade();
    }

    private void OnDisable()
    {
        RestoreImmediately();
    }

    private void OnDestroy()
    {
        if (fadeRoot != null)
        {
            Destroy(fadeRoot);
        }
    }
}