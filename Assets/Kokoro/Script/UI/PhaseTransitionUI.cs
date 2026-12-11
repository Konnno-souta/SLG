using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// PLAYER PHASE / ENEMY PHASEの切り替え演出。
/// UIのデザインはPrefab側で管理する。
/// </summary>
[DisallowMultipleComponent]
public sealed class PhaseTransitionUI : MonoBehaviour
{
    [Header("プレイヤー側UI")]
    [SerializeField] private RectTransform playerPanel;
    [SerializeField] private TMP_Text playerTurnText;

    [Header("敵側UI")]
    [SerializeField] private RectTransform enemyPanel;
    [SerializeField] private TMP_Text enemyTurnText;

    [Header("演出時間")]
    [SerializeField, Min(0.01f)]
    private float enterDuration = 0.20f;

    [SerializeField, Min(0f)]
    private float holdDuration = 0.55f;

    [SerializeField, Min(0.01f)]
    private float exitDuration = 0.25f;

    [Header("回転・移動設定")]
    [SerializeField]
    private bool reverseEnemyDirection = true;

    [SerializeField, Min(0f)]
    private float extraTravelDistance = 40f;

    [Header("演出カーブ")]
    [SerializeField]
    private AnimationCurve enterCurve =
        new AnimationCurve(
            new Keyframe(0f, 0f, 3f, 3f),
            new Keyframe(1f, 1f, 0f, 0f)
        );

    [SerializeField]
    private AnimationCurve exitCurve =
        new AnimationCurve(
            new Keyframe(0f, 0f, 0f, 0f),
            new Keyframe(1f, 1f, 3f, 3f)
        );

    [Header("ターン表示")]
    [SerializeField]
    private string turnPrefix = "TURN ";

    [Header("SE（任意）")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip playerPhaseSE;
    [SerializeField] private AudioClip enemyPhaseSE;

    [SerializeField, Range(0f, 1f)]
    private float seVolume = 1f;

    public bool IsPlaying { get; private set; }

    private RectTransform rootRect;

    private Vector2 playerBasePosition;
    private Vector2 enemyBasePosition;

    // ========================================
    // 初期化
    // ========================================

    private void Awake()
    {
        rootRect = GetComponent<RectTransform>();

        if (playerPanel != null)
        {
            playerBasePosition =
                playerPanel.anchoredPosition;
        }

        if (enemyPanel != null)
        {
            enemyBasePosition =
                enemyPanel.anchoredPosition;
        }

        HidePanels();
    }

    // ========================================
    // フェーズ演出
    // ========================================

    public IEnumerator Play(
        BattlePhase phase,
        int turnNumber)
    {
        if (!isActiveAndEnabled ||
            IsPlaying ||
            rootRect == null ||
            phase == BattlePhase.None)
        {
            yield break;
        }

        bool isPlayer =
            phase == BattlePhase.Player;

        RectTransform panel =
            isPlayer ? playerPanel : enemyPanel;

        TMP_Text turnText =
            isPlayer
                ? playerTurnText
                : enemyTurnText;

        Vector2 basePosition =
            isPlayer
                ? playerBasePosition
                : enemyBasePosition;

        if (panel == null)
        {
            yield break;
        }

        HidePanels();

        IsPlaying = true;

        try
        {
            // タイトル文字はPrefab側の設定を維持。
            // ターン番号だけ更新する。
            if (turnText != null)
            {
                turnText.text =
                    turnPrefix + turnNumber;
            }

            CanvasGroup group =
                panel.GetComponent<CanvasGroup>();

            if (group == null)
            {
                group =
                    panel.gameObject
                        .AddComponent<CanvasGroup>();
            }

            group.interactable = false;
            group.blocksRaycasts = false;
            group.alpha = 0f;

            transform.SetAsLastSibling();

            panel.gameObject.SetActive(true);

            Canvas.ForceUpdateCanvases();

            // 解像度が変わっても画面外から登場する。
            float distance =
                (rootRect.rect.width +
                 panel.rect.width) * 0.5f +
                extraTravelDistance +
                Mathf.Abs(basePosition.x);

            // 味方は左から、敵は右から登場。
            float direction =
                !isPlayer && reverseEnemyDirection
                    ? -1f
                    : 1f;

            float startX =
                -distance * direction;

            float endX =
                distance * direction;

            panel.anchoredPosition =
                basePosition +
                new Vector2(startX, 0f);

            PlaySE(isPlayer);

            // =================================
            // 1. 勢いよく中央へ移動
            // =================================

            float enter =
                Mathf.Max(0.01f, enterDuration);

            float elapsed = 0f;

            while (elapsed < enter)
            {
                if (!isActiveAndEnabled)
                    yield break;

                elapsed += Time.unscaledDeltaTime;

                float progress =
                    Mathf.Clamp01(elapsed / enter);

                float eased =
                    enterCurve != null
                        ? Mathf.Clamp01(
                            enterCurve.Evaluate(progress))
                        : 1f -
                          Mathf.Pow(1f - progress, 3f);

                panel.anchoredPosition =
                    basePosition +
                    new Vector2(
                        Mathf.Lerp(startX, 0f, eased),
                        0f
                    );

                group.alpha =
                    Mathf.Clamp01(progress * 3f);

                yield return null;
            }

            panel.anchoredPosition =
                basePosition;

            group.alpha = 1f;

            // =================================
            // 2. 中央で表示
            // =================================

            elapsed = 0f;

            while (elapsed < holdDuration)
            {
                if (!isActiveAndEnabled)
                    yield break;

                elapsed += Time.unscaledDeltaTime;

                yield return null;
            }

            // =================================
            // 3. 反対側へ抜ける
            // =================================

            float exit =
                Mathf.Max(0.01f, exitDuration);

            elapsed = 0f;

            while (elapsed < exit)
            {
                if (!isActiveAndEnabled)
                    yield break;

                elapsed += Time.unscaledDeltaTime;

                float progress =
                    Mathf.Clamp01(elapsed / exit);

                float eased =
                    exitCurve != null
                        ? Mathf.Clamp01(
                            exitCurve.Evaluate(progress))
                        : Mathf.Pow(progress, 3f);

                panel.anchoredPosition =
                    basePosition +
                    new Vector2(
                        Mathf.Lerp(0f, endX, eased),
                        0f
                    );

                group.alpha =
                    1f - Mathf.Clamp01(
                        (progress - 0.35f) / 0.65f
                    );

                yield return null;
            }
        }
        finally
        {
            HidePanels();

            IsPlaying = false;
        }
    }

    // ========================================
    // SE再生
    // ========================================

    private void PlaySE(bool isPlayer)
    {
        if (audioSource == null)
            return;

        AudioClip clip =
            isPlayer
                ? playerPhaseSE
                : enemyPhaseSE;

        if (clip != null)
        {
            audioSource.PlayOneShot(
                clip,
                seVolume
            );
        }
    }

    // ========================================
    // 非表示
    // ========================================

    private void HidePanels()
    {
        if (playerPanel != null)
        {
            playerPanel.anchoredPosition =
                playerBasePosition;

            playerPanel.gameObject.SetActive(false);
        }

        if (enemyPanel != null)
        {
            enemyPanel.anchoredPosition =
                enemyBasePosition;

            enemyPanel.gameObject.SetActive(false);
        }
    }

    private void OnDisable()
    {
        HidePanels();

        IsPlaying = false;
    }
}