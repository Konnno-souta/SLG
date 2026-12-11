using System.Collections;
using UnityEngine;

/// <summary>
/// 戦闘開始時のカメラ演出。
/// ステージ選択画面のCameraIntroと
/// 同じ回り込み処理を使用する。
/// </summary>
[DisallowMultipleComponent]
public sealed class BattleStartIntro : MonoBehaviour
{
    [Header("参照")]
    [SerializeField]
    private BattleMapViewCamera mapCamera;

    [SerializeField]
    private CanvasGroup fadeCanvasGroup;

    [Header("基本設定")]
    [SerializeField]
    private bool playIntro = true;

    [SerializeField]
    private bool playOnContinue = true;

    [Header("演出時間")]
    [SerializeField, Min(0f)]
    private float delay = 0.3f;

    [SerializeField, Min(0.01f)]
    private float duration = 2f;

    [SerializeField, Min(0.01f)]
    private float fadeInDuration = 0.5f;

    [Header("開始位置")]
    [SerializeField]
    private float startDistance = 8f;

    [SerializeField]
    private float startHeight = -3f;

    [SerializeField]
    private float startYaw = 30f;

    [Header("演出カーブ")]
    [SerializeField]
    private bool useCustomCurve = false;

    [Header("戦闘UIの表示演出")]
    [SerializeField]
    private CanvasGroup battleUIGroup;

    [SerializeField, Min(0.01f)]
    private float battleUIFadeDuration = 0.4f;

    private bool battleUIPrepared;
    private float originalUIAlpha;
    private bool originalUIInteractable;
    private bool originalUIBlocksRaycasts;

    [SerializeField]
    private AnimationCurve customCurve =
        AnimationCurve.EaseInOut(
            0f, 0f,
            1f, 1f
        );

    public bool IsPlaying { get; private set; }

    private Camera targetCamera;

    private Vector3 pivot;

    private Vector3 finalPosition;

    private Quaternion finalRotation;

    private bool cameraControlTaken;

    private bool previousCameraEnabled;

    // ========================================
    // 初期化
    // ========================================

    private void Awake()
    {
        if (mapCamera == null)
        {
            mapCamera =
                FindFirstObjectByType
                    <BattleMapViewCamera>();
        }

        // 配置・ロード中の画面を隠す。
        SetFade(1f);

        // 戦闘UIを非表示にする。
        PrepareBattleUI();
    }

    // ========================================
    // 戦闘開始演出
    // ========================================

    public IEnumerator Play(bool isContinue)
    {
        if (IsPlaying)
        {
            yield break;
        }

        if (!isActiveAndEnabled)
        {
            SetFade(0f);

            yield break;
        }

        IsPlaying = true;

        try
        {
            // 演出を無効化している場合も
            // 暗転だけ解除する。
            if (!playIntro ||
                (isContinue && !playOnContinue))
            {
                yield return FadeIn();

                yield break;
            }

            if (mapCamera == null)
            {
                Debug.LogWarning(
                    "BattleStartIntro: " +
                    "MapCameraが未設定です。",
                    this
                );

                yield break;
            }

            // 配置またはロード完了後の
            // 主人公の座標を取得する。
            if (!mapCamera.FocusOnProtagonist(true))
            {
                Debug.LogWarning(
                    "BattleStartIntro: " +
                    "主人公へのカメラ移動に失敗しました。",
                    this
                );

                yield break;
            }

            targetCamera =
                mapCamera.TargetCamera;

            if (targetCamera == null)
            {
                yield break;
            }

            pivot =
                mapCamera.FocusPosition;

            // 通常時のカメラ位置と角度を保存。
            finalPosition =
                targetCamera.transform.position;

            finalRotation =
                targetCamera.transform.rotation;

            // 既存カメラと競合しないように、
            // 演出中のみ追従を停止する。
            previousCameraEnabled =
                mapCamera.enabled;

            mapCamera.enabled = false;

            cameraControlTaken = true;

            // 1フレーム目から演出開始位置へ。
            ApplyPose(0f);

            // ====================================
            // 1. フェードインしながら待機
            // ====================================

            float elapsed = 0f;

            while (elapsed < delay)
            {
                elapsed += Time.unscaledDeltaTime;

                SetFade(
                    1f - Mathf.Clamp01(
                        elapsed /
                        Mathf.Max(0.01f, fadeInDuration)
                    )
                );

                yield return null;
            }

            // ====================================
            // 2. 主人公へ回り込みながら移動
            // ====================================

            float moveElapsed = 0f;

            float moveDuration =
                Mathf.Max(0.01f, duration);

            while (moveElapsed < moveDuration)
            {
                float deltaTime =
                    Time.unscaledDeltaTime;

                moveElapsed += deltaTime;
                elapsed += deltaTime;

                float progress =
                    Mathf.Clamp01(
                        moveElapsed / moveDuration
                    );

                float eased =
                    EvaluateCurve(progress);

                ApplyPose(eased);

                // フェードインはカメラ移動と並行。
                SetFade(
                    1f - Mathf.Clamp01(
                        elapsed /
                        Mathf.Max(0.01f, fadeInDuration)
                    )
                );

                yield return null;
            }

            // ====================================
            // 3. 通常カメラへ接続
            // ====================================

            targetCamera.transform
                .SetPositionAndRotation(
                    finalPosition,
                    finalRotation
                );

            SetFade(0f);

            Debug.Log(
                "【戦闘開始演出】終了",
                this
            );
        }
        finally
        {
            RestoreCameraControl();

            SetFade(0f);

            IsPlaying = false;
        }
    }

    // ========================================
    // カメラの位置・回転計算
    // ========================================

    private void ApplyPose(float eased)
    {
        if (targetCamera == null)
        {
            return;
        }

        // 1 = 開始位置
        // 0 = 通常位置
        float remaining =
            1f - eased;

        Vector3 offset =
            finalPosition - pivot;

        Vector3 flat =
            new Vector3(
                offset.x,
                0f,
                offset.z
            );

        Vector3 direction =
            flat.sqrMagnitude > 0.0001f
                ? flat.normalized
                : -Vector3.forward;

        // 通常位置より遠くから開始。
        offset += direction *
                  (startDistance * remaining);

        // 低い位置から上昇。
        offset.y +=
            startHeight * remaining;

        // 主人公を中心に回り込む。
        offset =
            Quaternion.Euler(
                0f,
                startYaw * remaining,
                0f
            ) * offset;

        Vector3 position =
            pivot + offset;

        // 常に主人公の方向を向く。
        Quaternion look =
            Quaternion.LookRotation(
                pivot - position,
                Vector3.up
            );

        Quaternion lookAtFinal =
            Quaternion.LookRotation(
                pivot - finalPosition,
                Vector3.up
            );

        Quaternion rotation =
            look *
            (Quaternion.Inverse(lookAtFinal) *
             finalRotation);

        targetCamera.transform
            .SetPositionAndRotation(
                position,
                rotation
            );
    }

    // ========================================
    // 加減速カーブ
    // ========================================

    private float EvaluateCurve(float progress)
    {
        if (useCustomCurve &&
            customCurve != null)
        {
            return Mathf.Clamp01(
                customCurve.Evaluate(progress)
            );
        }

        // StageSelectのCameraIntroと
        // 同じEaseInOutCubic。
        return progress < 0.5f
            ? 4f * progress *
              progress * progress
            : 1f - Mathf.Pow(
                -2f * progress + 2f,
                3f
            ) / 2f;
    }

    // ========================================
    // フェードインのみ
    // ========================================

    private IEnumerator FadeIn()
    {
        float elapsed = 0f;

        float fadeDuration =
            Mathf.Max(0.01f, fadeInDuration);

        while (elapsed < fadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;

            SetFade(
                1f - Mathf.Clamp01(
                    elapsed / fadeDuration
                )
            );

            yield return null;
        }

        SetFade(0f);
    }

    private void SetFade(float alpha)
    {
        if (fadeCanvasGroup == null)
        {
            return;
        }

        alpha = Mathf.Clamp01(alpha);

        fadeCanvasGroup.alpha = alpha;

        fadeCanvasGroup.interactable = false;

        fadeCanvasGroup.blocksRaycasts =
            alpha > 0.001f;
    }

    // ========================================
    // 既存カメラに制御を戻す
    // ========================================

    private void RestoreCameraControl()
    {
        if (!cameraControlTaken)
        {
            return;
        }

        if (targetCamera != null)
        {
            targetCamera.transform
                .SetPositionAndRotation(
                    finalPosition,
                    finalRotation
                );
        }

        if (mapCamera != null)
        {
            mapCamera.enabled =
                previousCameraEnabled;
        }

        cameraControlTaken = false;
    }

    // ========================================
    // 戦闘UIの初期化
    // ========================================

    private void PrepareBattleUI()
    {
        if (battleUIGroup == null ||
            battleUIGroup == fadeCanvasGroup)
        {
            return;
        }

        // 元のInspector設定を保存。
        originalUIAlpha =
            battleUIGroup.alpha;

        originalUIInteractable =
            battleUIGroup.interactable;

        originalUIBlocksRaycasts =
            battleUIGroup.blocksRaycasts;

        battleUIPrepared = true;

        // 演出中は非表示・操作不可。
        battleUIGroup.alpha = 0f;

        battleUIGroup.interactable = false;

        battleUIGroup.blocksRaycasts = false;
    }

    // ========================================
    // 戦闘UIのフェードイン
    // ========================================

    public IEnumerator RevealBattleUI()
    {
        if (battleUIGroup == null ||
            !battleUIPrepared)
        {
            yield break;
        }

        float elapsed = 0f;

        float fadeDuration =
            Mathf.Max(
                0.01f,
                battleUIFadeDuration
            );

        float startAlpha =
            battleUIGroup.alpha;

        while (elapsed < fadeDuration)
        {
            if (battleUIGroup == null ||
                !battleUIPrepared)
            {
                yield break;
            }

            elapsed += Time.unscaledDeltaTime;

            float progress =
                Mathf.Clamp01(
                    elapsed / fadeDuration
                );

            float eased =
                Mathf.SmoothStep(
                    0f,
                    1f,
                    progress
                );

            battleUIGroup.alpha =
                Mathf.Lerp(
                    startAlpha,
                    originalUIAlpha,
                    eased
                );

            yield return null;
        }

        battleUIGroup.alpha =
            originalUIAlpha;
    }

    // ========================================
    // 戦闘UIの操作を解禁
    // ========================================

    public void UnlockBattleUI()
    {
        if (!battleUIPrepared ||
            battleUIGroup == null)
        {
            return;
        }

        battleUIGroup.alpha =
            originalUIAlpha;

        battleUIGroup.interactable =
            originalUIInteractable;

        battleUIGroup.blocksRaycasts =
            originalUIBlocksRaycasts;

        battleUIPrepared = false;
    }

    private void OnDisable()
    {
        RestoreCameraControl();

        SetFade(0f);

        UnlockBattleUI();

        IsPlaying = false;
    }
}