using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 昼夜切り替え用の回転時計盤。
/// 通常時は画面下に半分だけ表示する。
/// 昼夜変更時は拡大・回転・振動演出を行う。
/// </summary>
[DisallowMultipleComponent]
public sealed class DayNightWheelUI : MonoBehaviour
{
    [Header("昼夜・ターン管理")]
    [SerializeField]
    private BattleTimeOfDayController timeController;

    [SerializeField]
    private TurnManager turnManager;

    [Header("戦闘状態の確認")]
    [SerializeField]
    private UnitSelectionController selectionController;

    [SerializeField]
    private AttackTargetPreviewPanel attackPreviewPanel;

    [SerializeField]
    private BattleCombatCameraController combatCamera;

    [Header("画像素材")]
    [SerializeField] private Sprite sunSprite;
    [SerializeField] private Sprite moonSprite;

    // 未設定なら時計盤を自動生成する。
    [SerializeField] private Sprite dialSprite;

    [Header("表示設定（昼夜反転自体には影響しない）")]
    [SerializeField] private bool showBeforeUnlock = false;
    [SerializeField] private bool showAfterUnlock = true;

    public void SetWheelVisibility(bool beforeUnlock, bool afterUnlock)
    {
        showBeforeUnlock = beforeUnlock;
        showAfterUnlock = afterUnlock;
        SetVisible(IsPlaying || ShouldShowNormal());
    }

    [Header("通常時のサイズ")]
    [SerializeField, Min(100f)]
    private float wheelSize = 260f;

    [SerializeField, Min(10f)]
    private float iconSize = 65f;

    [SerializeField, Min(0f)]
    private float iconDistance = 85f;

    [SerializeField]
    private float bottomOffset = 0f;

    [Header("切り替え時のサイズ・位置")]
    [SerializeField, Min(1f)]
    private float expandedScale = 1.45f;


    [SerializeField, Min(0f)]
    private float liftHeight = 75f;

    [Header("演出時間")]
    [SerializeField, Min(0f)]
    private float expandDuration = 0.25f;

    [SerializeField, Min(0.01f)]
    private float rotateDuration = 0.65f;

    [SerializeField, Min(0f)]
    private float impactDuration = 0.15f;

    [SerializeField, Min(0f)]
    private float holdDuration = 0.35f;

    [SerializeField, Min(0f)]
    private float returnDuration = 0.25f;

    [Header("停止時の振動")]
    [SerializeField, Min(0f)]
    private float impactShake = 8f;

    [SerializeField, Min(1f)]
    private float shakeFrequency = 2f;

    [Header("回転設定")]
    [SerializeField]
    private bool keepIconsUpright = true;

    [Header("アイコンの角度")]
    [SerializeField, Range(-180f, 180f)]
    private float sunIconRotation = 0f;

    [SerializeField, Range(-180f, 180f)]
    private float moonIconRotation = 0f;

    [SerializeField]
    private AnimationCurve rotationCurve =
        AnimationCurve.EaseInOut(
            0f, 0f,
            1f, 1f
        );

    [Header("時計盤の色")]
    [SerializeField]
    private Color dialColor =
        new Color32(25, 32, 45, 230);

    [SerializeField]
    private Color goldColor =
        new Color32(210, 184, 125, 255);

    [Header("クラスチェンジ演出")]
    [SerializeField]
    private ClassChangeEffectPlayer classChangeEffectPlayer;

    [Header("SE（任意）")]
    [SerializeField]
    private AudioSource audioSource;

    [SerializeField]
    private AudioClip rotateSE;

    [SerializeField]
    private AudioClip impactSE;

    [SerializeField, Range(0f, 1f)]
    private float seVolume = 1f;

    // ========================================
    // UI参照
    // ========================================

    private RectTransform viewport;
    private RectTransform wheelRoot;
    private RectTransform wheel;

    private RectTransform sunIcon;
    private RectTransform moonIcon;

    private CanvasGroup canvasGroup;

    // ========================================
    // 自動生成素材
    // ========================================

    private Texture2D generatedTexture;
    private Sprite generatedSprite;

    // ========================================
    // 演出管理
    // ========================================

    private Coroutine transitionRoutine;

    private float currentAngle;
    private float currentLift;
    private float currentScale = 1f;

    public bool IsPlaying
    {
        get;
        private set;
    }

    // ========================================
    // 初期化
    // ========================================

    private void Awake()
    {
        ResolveReferences();

        if (timeController == null ||
            turnManager == null ||
            selectionController == null ||
            attackPreviewPanel == null ||
            sunSprite == null ||
            moonSprite == null)
        {
            Debug.LogError(
                "DayNightWheelUI: " +
                "必須参照またはアイコンが不足しています。",
                this
            );

            enabled = false;

            return;
        }

        if (GetComponentInParent<Canvas>() == null)
        {
            Debug.LogError(
                "DayNightWheelUIはCanvas内に配置してください。",
                this
            );

            enabled = false;

            return;
        }

        BuildUI();

        SnapToCurrentMode();
    }

    private void ResolveReferences()
    {
        if (timeController == null)
        {
            timeController =
                FindFirstObjectByType
                    <BattleTimeOfDayController>();
        }

        if (turnManager == null)
        {
            turnManager =
                FindFirstObjectByType<TurnManager>();
        }

        if (selectionController == null)
        {
            selectionController =
                FindFirstObjectByType
                    <UnitSelectionController>(
                        FindObjectsInactive.Include
                    );
        }

        if (attackPreviewPanel == null)
        {
            attackPreviewPanel =
                FindFirstObjectByType
                    <AttackTargetPreviewPanel>(
                        FindObjectsInactive.Include
                    );
        }

        if (combatCamera == null)
        {
            combatCamera =
                FindFirstObjectByType
                    <BattleCombatCameraController>();
        }
    }

    private void Start()
    {
        if (!IsPlaying)
        {
            SnapToCurrentMode();
        }
    }

    private void OnEnable()
    {
        if (timeController != null &&
            viewport != null)
        {
            timeController.ModeChanged +=
                OnModeChanged;

            SnapToCurrentMode();
        }
    }

    private void OnDisable()
    {
        if (timeController != null)
        {
            timeController.ModeChanged -=
                OnModeChanged;
        }

        StopTransition();

        SetVisible(false);
    }

    // ========================================
    // 毎フレーム処理
    // ========================================

    private void LateUpdate()
    {
        if (viewport == null)
        {
            return;
        }

        // 戦闘終了時には時計盤を消す。
        if (turnManager.IsBattleFinished)
        {
            if (IsPlaying)
            {
                StopTransition();
            }

            SetVisible(false);

            return;
        }

        // 昼夜切り替え演出中は常に表示する。
        if (IsPlaying)
        {
            SetVisible(true);

            return;
        }

        SetVisible(ShouldShowNormal());
    }

    // ========================================
    // 通常時の表示判定
    // ========================================

    private bool ShouldShowNormal()
    {
        if (turnManager == null ||
            turnManager.IsBattleFinished ||
            turnManager.CurrentPhase !=
                BattlePhase.Player)
        {
            return false;
        }

        // 攻撃演出中は非表示。
        if (selectionController != null &&
            selectionController.IsAttacking)
        {
            return false;
        }

        // スキル選択中は非表示。
        if (selectionController != null &&
            selectionController.IsSkillSelectionActive)
        {
            return false;
        }

        // 戦闘確認UIが開いている場合は非表示。
        if (attackPreviewPanel != null &&
            attackPreviewPanel.IsOpen)
        {
            return false;
        }

        // 戦闘カメラ演出中は非表示。
        if (combatCamera != null &&
            combatCamera.IsInCombat)
        {
            return false;
        }

        // プレイヤーフェーズの
        // 通常操作・移動先選択・コマンド選択では表示。
        return true;
    }

    // ========================================
    // UI自動生成
    // ========================================

    private void BuildUI()
    {
        // ====================================
        // 画面外の部分を隠す領域
        // ====================================

        viewport = CreateRect(
            "DayNightViewport",
            transform
        );

        viewport.anchorMin = Vector2.zero;
        viewport.anchorMax = Vector2.one;

        viewport.offsetMin = Vector2.zero;
        viewport.offsetMax = Vector2.zero;

        viewport.gameObject
            .AddComponent<RectMask2D>();

        canvasGroup =
            viewport.gameObject
                .AddComponent<CanvasGroup>();

        canvasGroup.alpha = 1f;
        canvasGroup.interactable = false;
        canvasGroup.blocksRaycasts = false;

        // ====================================
        // 拡大・移動用の親
        // ====================================

        wheelRoot = CreateRect(
            "WheelRoot",
            viewport
        );

        wheelRoot.anchorMin =
            new Vector2(0.5f, 0f);

        wheelRoot.anchorMax =
            new Vector2(0.5f, 0f);

        wheelRoot.pivot =
            new Vector2(0.5f, 0.5f);

        wheelRoot.sizeDelta =
            new Vector2(
                wheelSize,
                wheelSize
            );

        wheelRoot.anchoredPosition =
            new Vector2(
                0f,
                bottomOffset
            );

        // ====================================
        // 回転用の親
        // ====================================

        wheel = CreateRect(
            "Wheel",
            wheelRoot
        );

        wheel.anchorMin = Vector2.zero;
        wheel.anchorMax = Vector2.one;

        wheel.pivot =
            new Vector2(0.5f, 0.5f);

        wheel.offsetMin = Vector2.zero;
        wheel.offsetMax = Vector2.zero;

        // ====================================
        // 時計盤
        // ====================================

        Sprite backgroundSprite =
            dialSprite != null
                ? dialSprite
                : GenerateDialSprite();

        Image dialImage = CreateImage(
            "Dial",
            wheel,
            backgroundSprite
        );

        RectTransform dialRect =
            dialImage.rectTransform;

        dialRect.anchorMin = Vector2.zero;
        dialRect.anchorMax = Vector2.one;

        dialRect.offsetMin = Vector2.zero;
        dialRect.offsetMax = Vector2.zero;

        // ====================================
        // 太陽アイコン
        // ====================================

        Image sun = CreateImage(
            "SunIcon",
            wheel,
            sunSprite
        );

        sunIcon = sun.rectTransform;

        SetIconPosition(
            sunIcon,
            new Vector2(
                0f,
                iconDistance
            )
        );

        // ====================================
        // 月アイコン
        // ====================================

        Image moon = CreateImage(
            "MoonIcon",
            wheel,
            moonSprite
        );

        moonIcon = moon.rectTransform;

        SetIconPosition(
            moonIcon,
            new Vector2(
                0f,
                -iconDistance
            )
        );

        // ====================================
        // 時間帯を示す固定マーカー
        // ====================================

        // WheelではなくWheelRootの子にする。
        // 拡大・移動はするが回転はしない。
        Image pointer = CreateImage(
            "FixedPointer",
            wheelRoot,
            null
        );

        pointer.color = goldColor;

        RectTransform pointerRect =
            pointer.rectTransform;

        pointerRect.anchorMin =
            new Vector2(0.5f, 0.5f);

        pointerRect.anchorMax =
            new Vector2(0.5f, 0.5f);

        pointerRect.pivot =
            new Vector2(0.5f, 0.5f);

        pointerRect.anchoredPosition =
            new Vector2(
                0f,
                wheelSize * 0.5f + 8f
            );

        pointerRect.sizeDelta =
            new Vector2(12f, 12f);

        pointerRect.localRotation =
            Quaternion.Euler(
                0f, 0f, 45f
            );
    }

    // ========================================
    // 昼夜変更イベント
    // ========================================

    private void OnModeChanged(
        BattleClassMode mode)
    {
        if (!isActiveAndEnabled ||
            viewport == null)
        {
            return;
        }

        // デバッグ操作などで戦闘中に切り替えた場合は
        // 演出を重ねず、角度だけ更新する。
        if (turnManager.CurrentPhase !=
                BattlePhase.Player ||
            selectionController.IsAttacking ||
            selectionController.IsSkillSelectionActive ||
            (combatCamera != null &&
             combatCamera.IsInCombat))
        {
            SnapToCurrentMode();

            return;
        }

        StopTransition();

        IsPlaying = true;

        transitionRoutine =
            StartCoroutine(
                TransitionRoutine(mode)
            );
    }

    // ========================================
    // 昼夜切り替え演出
    // ========================================

    private IEnumerator TransitionRoutine(
        BattleClassMode mode)
    {
        viewport.SetAsLastSibling();

        SetVisible(true);

        float targetAngle =
            mode == BattleClassMode.Light
                ? 0f
                : -180f;

        float startAngle =
            currentAngle;

        // 朝→夜、夜→朝のどちらも時計回り。
        float distance = Mathf.Repeat(
            startAngle - targetAngle,
            360f
        );

        if (distance > 359.99f)
        {
            distance = 0f;
        }

        float endAngle =
            startAngle - distance;

        // ====================================
        // 1. 拡大しながらせり上がる
        // ====================================

        float initialLift =
            currentLift;

        float initialScale =
            currentScale;

        yield return Animate(
            expandDuration,
            progress =>
            {
                float t = Mathf.SmoothStep(
                    0f, 1f, progress
                );

                ApplyPose(
                    Mathf.Lerp(
                        initialLift,
                        liftHeight,
                        t
                    ),
                    Mathf.Lerp(
                        initialScale,
                        expandedScale,
                        t
                    )
                );
            }
        );
        // ====================================
        // 2. 引っ掛かりから一気に半回転
        // ====================================

        PlaySE(rotateSE);

        yield return Animate(
            Mathf.Max(0.01f, rotateDuration),
            progress =>
            {
                float t;

                if (progress < 0.55f)
                {
                    // ギギギ……と少しずつ動く。
                    float p = progress / 0.55f;

                    float resistance =
                        Mathf.Sin(p * Mathf.PI * 6f)
                        * 0.008f
                        * Mathf.Sin(p * Mathf.PI);

                    t = p * 0.05f + resistance;
                }
                else if (progress < 0.78f)
                {
                    // ガコン！と一気に回転する。
                    float p =
                        (progress - 0.55f) / 0.23f;

                    t = Mathf.Lerp(
                        0.05f,
                        1.03f,
                        Mathf.Pow(p, 1.6f)
                    );
                }
                else
                {
                    // ギッ……と小さく反動して固定。
                    float p =
                        (progress - 0.78f) / 0.22f;

                    float recoil =
                        Mathf.Cos(p * Mathf.PI * 3f)
                        * Mathf.Pow(1f - p, 2f);

                    t = 1f + recoil * 0.03f;
                }

                ApplyRotation(
                    Mathf.LerpUnclamped(
                        startAngle,
                        endAngle,
                        t
                    )
                );
            }
        );

        ApplyRotation(targetAngle);

        // ====================================
        // 3. 重い衝撃と停止時の反動
        // ====================================

        PlaySE(impactSE);
        // 時計盤が停止した瞬間に
        // クラスチェンジエフェクトを再生。
        if (classChangeEffectPlayer != null)
        {
            classChangeEffectPlayer.PlayForUnits(
                timeController.LastChangedUnits,
                mode
            );
        }

        yield return Animate(
            impactDuration,
            progress =>
            {
                // 振動を徐々に減衰させる。
                float decay =
                    Mathf.Pow(1f - progress, 2f);

                // 左右への振動。
                float shakeX =
                    Mathf.Sin(
                        progress *
                        Mathf.PI *
                        2f *
                        shakeFrequency
                    ) * impactShake * decay;

                // 衝撃で時計盤が下へ沈む。
                float impactY =
                    -Mathf.Sin(
                        progress * Mathf.PI
                    ) * 12f * decay;

                // 停止時に少し逆回転する反動。
                float recoil =
                    Mathf.Sin(
                        progress * Mathf.PI
                    ) * 5f * decay;

                ApplyRotation(
                    targetAngle + recoil
                );

                ApplyPose(
                    liftHeight + impactY,
                    expandedScale,
                    shakeX
                );
            }
        );

        // 完全に固定する。
        ApplyRotation(targetAngle);

        ApplyPose(
            liftHeight,
            expandedScale
        );

        // ====================================
        // 4. 新しい時間帯を見せる
        // ====================================

        if (holdDuration > 0f)
        {
            yield return new WaitForSecondsRealtime(
                holdDuration
            );
        }

        // ====================================
        // 5. 元の位置へ戻る
        // ====================================

        yield return Animate(
            returnDuration,
            progress =>
            {
                float t = Mathf.SmoothStep(
                    0f, 1f, progress
                );

                ApplyPose(
                    Mathf.Lerp(
                        liftHeight,
                        0f,
                        t
                    ),
                    Mathf.Lerp(
                        expandedScale,
                        1f,
                        t
                    )
                );
            }
        );
        ApplyPose(0f, 1f);

        ApplyRotation(targetAngle);

        // 時計盤が元の位置に戻った後も、
        // クラスチェンジエフェクトが終わるまで待つ。
        while (classChangeEffectPlayer != null &&
               classChangeEffectPlayer.IsPlaying &&
               !turnManager.IsBattleFinished)
        {
            yield return null;
        }

        IsPlaying = false;

        transitionRoutine = null;

        SetVisible(ShouldShowNormal());
    }

    // ========================================
    // 共通アニメーション処理
    // ========================================

    private IEnumerator Animate(
        float duration,
        Action<float> update)
    {
        if (duration <= 0f)
        {
            update?.Invoke(1f);

            yield break;
        }

        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed +=
                Time.unscaledDeltaTime;

            float progress =
                Mathf.Clamp01(
                    elapsed / duration
                );

            update?.Invoke(progress);

            yield return null;
        }

        update?.Invoke(1f);
    }

    // ========================================
    // 時計盤の位置・拡大率
    // ========================================

    private void ApplyPose(
        float lift,
        float scale,
        float shakeX = 0f)
    {
        currentLift = lift;
        currentScale = scale;

        wheelRoot.anchoredPosition =
            new Vector2(
                shakeX,
                bottomOffset + lift
            );

        wheelRoot.localScale =
            Vector3.one * scale;
    }

    // ========================================
    // 時計盤の回転
    // ========================================

    private void ApplyRotation(float angle)
    {
        currentAngle = angle;

        wheel.localRotation =
            Quaternion.Euler(
                0f, 0f, angle
            );

        float correction =
            keepIconsUpright ? -angle : 0f;

        // 太陽アイコンの角度
        sunIcon.localRotation =
            Quaternion.Euler(
                0f,
                0f,
                correction + sunIconRotation
            );

        // 月アイコンの角度
        moonIcon.localRotation =
            Quaternion.Euler(
                0f,
                0f,
                correction + moonIconRotation
            );
    }

    // ========================================
    // 現在の昼夜に即座に合わせる
    // ========================================

    public void SnapToCurrentMode()
    {
        if (timeController == null ||
            wheel == null)
        {
            return;
        }

        StopTransition();

        float angle =
            timeController.CurrentMode ==
                BattleClassMode.Light
                    ? 0f
                    : -180f;

        ApplyRotation(angle);

        ApplyPose(0f, 1f);

        SetVisible(ShouldShowNormal());
    }

    // ========================================
    // 表示・非表示
    // ========================================

    private void SetVisible(bool visible)
    {
        if (viewport == null)
        {
            return;
        }

        // 時計盤だけを隠す。既存のクラス変更エフェクトや待機時間は維持する。
        visible = visible && timeController != null &&
            (timeController.IsDayNightUnlocked ? showAfterUnlock : showBeforeUnlock);
        if (viewport.gameObject.activeSelf != visible)
        {
            viewport.gameObject.SetActive(
                visible
            );
        }
    }

    // ========================================
    // 演出停止
    // ========================================


    private void StopTransition()
    {
        if (transitionRoutine != null)
        {
            StopCoroutine(
                transitionRoutine
            );

            transitionRoutine = null;
        }

        if (classChangeEffectPlayer != null)
        {
            classChangeEffectPlayer.StopEffects();
        }

        IsPlaying = false;
    }

    // ========================================
    // SE再生
    // ========================================

    private void PlaySE(
        AudioClip clip)
    {
        if (audioSource == null ||
            clip == null)
        {
            return;
        }

        audioSource.PlayOneShot(
            clip,
            seVolume
        );
    }

    // ========================================
    // RectTransform生成
    // ========================================

    private RectTransform CreateRect(
        string objectName,
        Transform parent)
    {
        GameObject go =
            new GameObject(
                objectName,
                typeof(RectTransform)
            );

        go.layer =
            gameObject.layer;

        go.transform.SetParent(
            parent,
            false
        );

        return go.GetComponent<RectTransform>();
    }

    // ========================================
    // Image生成
    // ========================================

    private Image CreateImage(
        string objectName,
        Transform parent,
        Sprite sprite)
    {
        RectTransform rect =
            CreateRect(
                objectName,
                parent
            );

        Image image =
            rect.gameObject
                .AddComponent<Image>();

        image.sprite = sprite;

        image.preserveAspect = true;

        image.raycastTarget = false;

        return image;
    }

    // ========================================
    // アイコン配置
    // ========================================

    private void SetIconPosition(
        RectTransform rect,
        Vector2 position)
    {
        rect.anchorMin =
            new Vector2(0.5f, 0.5f);

        rect.anchorMax =
            new Vector2(0.5f, 0.5f);

        rect.pivot =
            new Vector2(0.5f, 0.5f);

        rect.anchoredPosition =
            position;

        rect.sizeDelta =
            new Vector2(
                iconSize,
                iconSize
            );
    }

    // ========================================
    // 時計盤の自動生成
    // ========================================

    private Sprite GenerateDialSprite()
    {
        const int resolution = 512;

        generatedTexture =
            new Texture2D(
                resolution,
                resolution,
                TextureFormat.RGBA32,
                false
            );

        generatedTexture.name =
            "RuntimeDayNightDial";

        generatedTexture.filterMode =
            FilterMode.Bilinear;

        generatedTexture.wrapMode =
            TextureWrapMode.Clamp;

        Color32[] pixels =
            new Color32[
                resolution * resolution
            ];

        float center =
            (resolution - 1) * 0.5f;

        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
            {
                float px =
                    (x - center) / center;

                float py =
                    (y - center) / center;

                float radius =
                    Mathf.Sqrt(
                        px * px + py * py
                    );

                Color color =
                    Color.clear;

                if (radius <= 0.98f)
                {
                    color = dialColor;

                    // 外周リング
                    if (radius >= 0.95f)
                    {
                        color = goldColor;
                    }

                    // 内側の細いリング
                    else if (
                        Mathf.Abs(
                            radius - 0.90f
                        ) < 0.007f)
                    {
                        color = goldColor;
                    }

                    // 内周リング
                    else if (
                        Mathf.Abs(
                            radius - 0.60f
                        ) < 0.009f)
                    {
                        color = goldColor;
                    }

                    // =========================
                    // 時計の目盛り
                    // =========================

                    if (radius > 0.78f &&
                        radius < 0.90f)
                    {
                        float angle =
                            Mathf.Atan2(py, px) *
                            Mathf.Rad2Deg;

                        float nearestTick =
                            Mathf.Round(
                                angle / 15f
                            ) * 15f;

                        float difference =
                            Mathf.Abs(
                                Mathf.DeltaAngle(
                                    angle,
                                    nearestTick
                                )
                            );

                        int tickIndex =
                            Mathf.RoundToInt(
                                nearestTick / 15f
                            );

                        bool majorTick =
                            tickIndex % 3 == 0;

                        if (majorTick)
                        {
                            if (difference < 1.5f)
                            {
                                color = goldColor;
                            }
                        }
                        else if (
                            radius > 0.84f &&
                            difference < 0.7f)
                        {
                            color = goldColor;
                        }
                    }

                    // =========================
                    // 時計盤中央
                    // =========================

                    if (radius < 0.16f)
                    {
                        color = goldColor;
                    }

                    if (radius < 0.10f)
                    {
                        color = dialColor;
                    }
                }

                pixels[y * resolution + x] =
                    color;
            }
        }

        generatedTexture.SetPixels32(
            pixels
        );

        generatedTexture.Apply(
            false,
            true
        );

        generatedSprite =
            Sprite.Create(
                generatedTexture,
                new Rect(
                    0f,
                    0f,
                    resolution,
                    resolution
                ),
                new Vector2(
                    0.5f,
                    0.5f
                ),
                100f,
                0,
                SpriteMeshType.FullRect
            );

        return generatedSprite;
    }

    // ========================================
    // 破棄処理
    // ========================================

    private void OnDestroy()
    {
        if (viewport != null)
        {
            Destroy(
                viewport.gameObject
            );
        }

        if (generatedSprite != null)
        {
            Destroy(generatedSprite);
        }

        if (generatedTexture != null)
        {
            Destroy(generatedTexture);
        }
    }
}
