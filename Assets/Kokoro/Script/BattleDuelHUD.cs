using System.Collections.Generic;
using TMPro;
using UnityEngine;

[DefaultExecutionOrder(1000)]
public sealed class BattleDuelHUD : MonoBehaviour
{
    [Header("編集可能な戦闘UI")]
    [SerializeField]
    private BattleDuelHUDView hudView;

    [Header("日本語フォント")]
    [SerializeField]
    private TMP_FontAsset textFont;

    [Header("戦闘中に隠す通常UI")]
    [SerializeField]
    private GameObject[] hideDuringBattle;

    [Header("HP減少演出")]
    [SerializeField, Min(0f)]
    private float hpDrainDuration = 0.35f;

    [Header("ダメージ数値")]
    [SerializeField, Min(0.1f)]
    private float damageDuration = 0.9f;

    [SerializeField]
    private float damageHeight = 1.8f;

    [SerializeField]
    private float damageRise = 55f;

    [SerializeField]
    private float damageFontSize = 64f;

    [Header("テンプレート生成時のカラー")]
    [SerializeField]
    private Color allyColor =
        new Color(0.25f, 0.48f, 0.7f);

    [SerializeField]
    private Color enemyColor =
        new Color(0.7f, 0.32f, 0.32f);

    [SerializeField]
    private Color panelColor =
        new Color(0.055f, 0.075f, 0.12f, 0.94f);

    [SerializeField]
    private Color goldColor =
        new Color(0.8f, 0.67f, 0.45f);

    // ========================================
    // 内部データ
    // ========================================

    private class UnitPanel
    {
        public BattleDuelHUDView.Side View;

        public UnitView Unit;
        public UnitBattleStats Stats;

        public float ShownHP;
        public float AnimationStartHP;
        public float AnimationTargetHP;
        public float AnimationElapsed;

        public int LastHP;

        public float DamageElapsed;
    }

    private class HiddenUIState
    {
        public CanvasGroup Group;
        public float Alpha;
        public bool Interactable;
        public bool BlocksRaycasts;
    }

    private BattleDuelHUDView runtimeView;

    private bool ownsRuntimeView;

    private UnitPanel allyPanel;
    private UnitPanel enemyPanel;

    private Camera battleCamera;

    private BattleCombatCameraController
        cameraController;

    private bool isShowing;

    private readonly List<HiddenUIState> hiddenUI =
        new List<HiddenUIState>();

    private readonly Dictionary<UnitBattleStats, int>
        startingHP =
            new Dictionary<UnitBattleStats, int>();

    // ========================================
    // 起動時
    // ========================================

    private void Awake()
    {
        // シーンに配置したUIは戦闘開始まで隠す。
        if (hudView != null &&
            hudView.gameObject.scene.IsValid())
        {
            hudView.gameObject.SetActive(false);
        }
    }

    // ========================================
    // 戦闘UI開始
    // ========================================

    public void Begin(
        UnitView attacker,
        UnitView target,
        Camera camera,
        BattleCombatCameraController controller)
    {
        End();

        if (attacker == null ||
            target == null ||
            attacker.State == null ||
            target.State == null ||
            attacker.State.CombatStats == null ||
            target.State.CombatStats == null)
        {
            return;
        }

        if (attacker.State.Team == target.State.Team)
        {
            return;
        }

        if (!PrepareView())
        {
            return;
        }

        battleCamera = camera;
        cameraController = controller;

        UnitView[] units =
            FindObjectsByType<UnitView>(
                FindObjectsSortMode.None
            );

        foreach (UnitView unit in units)
        {
            if (unit == null ||
                unit.State == null ||
                unit.State.CombatStats == null)
            {
                continue;
            }

            UnitBattleStats stats =
                unit.State.CombatStats;

            startingHP[stats] =
                stats.CurrentHP;
        }

        UnitView ally =
            attacker.State.Team == UnitTeam.Ally
                ? attacker
                : target;

        UnitView enemy =
            attacker.State.Team == UnitTeam.Enemy
                ? attacker
                : target;

        BindUnit(
            allyPanel,
            ally,
            ally.State.CombatStats.CurrentHP
        );

        BindUnit(
            enemyPanel,
            enemy,
            enemy.State.CombatStats.CurrentHP
        );

        HideNormalUI();

        runtimeView.gameObject.SetActive(true);

        isShowing = true;
    }

    // ========================================
    // UI参照の準備
    // ========================================

    private bool PrepareView()
    {
        if (runtimeView != null)
        {
            return true;
        }

        if (hudView != null)
        {
            // シーンに配置済みなら直接利用。
            if (hudView.gameObject.scene.IsValid())
            {
                runtimeView = hudView;

                ownsRuntimeView = false;
            }
            else
            {
                // Prefabが指定されている場合。
                runtimeView = Instantiate(hudView);

                ownsRuntimeView = true;
            }
        }
        else
        {
            // 未設定の場合は自動生成。
            runtimeView =
                BattleDuelHUDView.CreateDefault(
                    textFont,
                    allyColor,
                    enemyColor,
                    panelColor,
                    goldColor,
                    damageFontSize
                );

            ownsRuntimeView = true;
        }

        if (!runtimeView.IsValid)
        {
            Debug.LogWarning(
                "BattleDuelHUDViewの参照が不足しています。",
                this
            );

            runtimeView.gameObject.SetActive(false);

            if (ownsRuntimeView)
            {
                Destroy(runtimeView.gameObject);
            }

            runtimeView = null;
            ownsRuntimeView = false;

            return false;
        }

        allyPanel = new UnitPanel
        {
            View = runtimeView.Ally
        };

        enemyPanel = new UnitPanel
        {
            View = runtimeView.Enemy
        };

        runtimeView.gameObject.SetActive(false);

        return true;
    }

    // ========================================
    // ユニット表示設定
    // ========================================

    private void BindUnit(
        UnitPanel panel,
        UnitView unit,
        int initialHP)
    {
        panel.Unit = unit;

        panel.Stats =
            unit.State.CombatStats;

        panel.View.nameText.text =
            panel.Stats.CharacterName;

        panel.View.classText.text =
            panel.Stats.CurrentClassName;

        panel.LastHP = initialHP;
        panel.ShownHP = initialHP;

        panel.AnimationStartHP = initialHP;
        panel.AnimationTargetHP = initialHP;

        panel.AnimationElapsed = hpDrainDuration;

        panel.View.damageText.gameObject
            .SetActive(false);

        UpdateHPDisplay(panel);
    }

    // ========================================
    // 庇うなどによる被弾対象変更
    // ========================================

    public void SetHitTarget(UnitView target)
    {
        if (!isShowing ||
            target == null ||
            target.State == null ||
            target.State.CombatStats == null)
        {
            return;
        }

        UnitPanel panel =
            target.State.Team == UnitTeam.Ally
                ? allyPanel
                : enemyPanel;

        UnitBattleStats stats =
            target.State.CombatStats;

        if (panel.Stats != stats)
        {
            int initialHP =
                startingHP.TryGetValue(
                    stats,
                    out int hp
                )
                ? hp
                : stats.CurrentHP;

            BindUnit(
                panel,
                target,
                initialHP
            );
        }

        TickPanel(panel, 0f);
    }

    // ========================================
    // 毎フレーム更新
    // ========================================

    private void LateUpdate()
    {
        if (!isShowing)
        {
            return;
        }

        float dt = Time.unscaledDeltaTime;

        TickPanel(allyPanel, dt);
        TickPanel(enemyPanel, dt);

        foreach (HiddenUIState state in hiddenUI)
        {
            if (state.Group == null)
            {
                continue;
            }

            state.Group.alpha = 0f;
            state.Group.interactable = false;
            state.Group.blocksRaycasts = false;
        }
    }

    private void TickPanel(
        UnitPanel panel,
        float dt)
    {
        if (panel == null ||
            panel.Stats == null)
        {
            return;
        }

        int currentHP =
            panel.Stats.CurrentHP;

        if (currentHP != panel.LastHP)
        {
            int difference =
                currentHP - panel.LastHP;

            panel.AnimationStartHP =
                panel.ShownHP;

            panel.AnimationTargetHP =
                currentHP;

            panel.AnimationElapsed = 0f;

            panel.LastHP = currentHP;

            ShowDamageNumber(
                panel,
                difference
            );
        }

        panel.AnimationElapsed += dt;

        float t = hpDrainDuration > 0f
            ? Mathf.Clamp01(
                panel.AnimationElapsed /
                hpDrainDuration
            )
            : 1f;

        t = Mathf.SmoothStep(0f, 1f, t);

        panel.ShownHP = Mathf.Lerp(
            panel.AnimationStartHP,
            panel.AnimationTargetHP,
            t
        );

        UpdateHPDisplay(panel);

        UpdateDamageNumber(panel, dt);
    }

    // ========================================
    // HPゲージ表示
    // ========================================

    private void UpdateHPDisplay(UnitPanel panel)
    {
        int maxHP =
            Mathf.Max(1, panel.Stats.MaxHP);

        float rate = Mathf.Clamp01(
            panel.ShownHP / maxHP
        );

        RectTransform fill =
            panel.View.hpFill;

        UnityEngine.UI.Image fillImage =
            fill.GetComponent<UnityEngine.UI.Image>();

        // デザイナー制作のゲージ画像に対応。
        if (fillImage != null &&
            fillImage.sprite != null &&
            fillImage.type == UnityEngine.UI.Image.Type.Filled)
        {
            fill.anchorMax = Vector2.one;

            fillImage.fillAmount = rate;
        }
        else
        {
            // 現在の仮デザイン。
            fill.anchorMax =
                new Vector2(rate, 1f);

            if (fillImage != null)
            {
                fillImage.fillAmount = 1f;
            }
        }

        int displayHP = Mathf.Clamp(
            Mathf.RoundToInt(panel.ShownHP),
            0,
            maxHP
        );

        panel.View.hpText.text =
            $"{displayHP} / {maxHP}";
    }

    // ========================================
    // ダメージ表示
    // ========================================

    private void ShowDamageNumber(
        UnitPanel panel,
        int difference)
    {
        if (difference == 0)
        {
            return;
        }

        panel.DamageElapsed = 0f;

        TMP_Text text =
            panel.View.damageText;

        if (difference < 0)
        {
            text.text =
                Mathf.Abs(difference).ToString();

            text.color =
                new Color(1f, 0.82f, 0.55f);
        }
        else
        {
            text.text =
                $"+{difference}";

            text.color =
                new Color(0.45f, 1f, 0.55f);
        }

        text.alpha = 1f;

        text.gameObject.SetActive(true);
    }

    private void UpdateDamageNumber(
        UnitPanel panel,
        float dt)
    {
        TMP_Text text =
            panel.View.damageText;

        if (!text.gameObject.activeSelf)
        {
            return;
        }

        panel.DamageElapsed += dt;

        float t = Mathf.Clamp01(
            panel.DamageElapsed /
            Mathf.Max(0.1f, damageDuration)
        );

        if (t >= 1f)
        {
            text.gameObject.SetActive(false);
            return;
        }

        RectTransform rect =
            text.rectTransform;

        RectTransform parent =
            rect.parent as RectTransform;

        if (parent == null)
        {
            return;
        }

        Vector2 localPosition = Vector2.zero;

        bool hasWorldPosition = false;

        if (panel.Unit != null &&
            battleCamera != null &&
            cameraController != null)
        {
            Transform actor =
                cameraController.GetEffectTransform(
                    panel.Unit
                );

            if (actor != null)
            {
                Vector3 screen =
                    battleCamera.WorldToScreenPoint(
                        actor.position +
                        Vector3.up * damageHeight
                    );

                if (screen.z > 0f)
                {
                    hasWorldPosition =
                        RectTransformUtility
                            .ScreenPointToLocalPointInRectangle(
                                parent,
                                new Vector2(
                                    screen.x,
                                    screen.y
                                ),
                                null,
                                out localPosition
                            );
                }
            }
        }

        if (!hasWorldPosition)
        {
            RectTransform panelRoot =
                panel.View.root;

            Vector3 world =
                panelRoot.TransformPoint(
                    panelRoot.rect.center +
                    Vector2.up *
                    panelRoot.rect.height * 0.75f
                );

            localPosition =
                (Vector2)parent.InverseTransformPoint(
                    world
                );
        }

        rect.localPosition =
            new Vector3(
                localPosition.x,
                localPosition.y + damageRise * t,
                0f
            );

        float scale = t < 0.18f
            ? Mathf.Lerp(
                1.35f,
                1f,
                t / 0.18f
            )
            : 1f;

        rect.localScale =
            Vector3.one * scale;

        text.alpha =
            1f - Mathf.InverseLerp(
                0.45f,
                1f,
                t
            );
    }

    // ========================================
    // 通常マップUIを非表示
    // ========================================

    private void HideNormalUI()
    {
        if (hideDuringBattle == null)
        {
            return;
        }

        HashSet<CanvasGroup> registered =
            new HashSet<CanvasGroup>();

        foreach (GameObject obj in hideDuringBattle)
        {
            if (obj == null)
            {
                continue;
            }

            CanvasGroup group =
                obj.GetComponent<CanvasGroup>();

            if (group == null)
            {
                group =
                    obj.AddComponent<CanvasGroup>();
            }

            if (!registered.Add(group))
            {
                continue;
            }

            hiddenUI.Add(new HiddenUIState
            {
                Group = group,
                Alpha = group.alpha,
                Interactable = group.interactable,
                BlocksRaycasts = group.blocksRaycasts
            });

            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }
    }

    // ========================================
    // 戦闘UI終了
    // ========================================

    public void End()
    {
        isShowing = false;

        if (runtimeView != null)
        {
            runtimeView.gameObject.SetActive(false);
        }

        foreach (HiddenUIState state in hiddenUI)
        {
            if (state.Group == null)
            {
                continue;
            }

            state.Group.alpha =
                state.Alpha;

            state.Group.interactable =
                state.Interactable;

            state.Group.blocksRaycasts =
                state.BlocksRaycasts;
        }

        hiddenUI.Clear();

        startingHP.Clear();

        battleCamera = null;
        cameraController = null;
    }

    private void OnDisable()
    {
        End();
    }

    private void OnDestroy()
    {
        // 自動生成・Prefab複製したものだけ削除。
        if (ownsRuntimeView &&
            runtimeView != null)
        {
            Destroy(runtimeView.gameObject);
        }
    }

    // ========================================
    // エディターでUIテンプレートを生成
    // ========================================

#if UNITY_EDITOR

    [ContextMenu("戦闘UIテンプレートを作成")]
    private void CreateUITemplate()
    {
        if (Application.isPlaying)
        {
            Debug.LogWarning(
                "Playを停止してから実行してください。",
                this
            );

            return;
        }

        if (hudView != null)
        {
            Debug.LogWarning(
                "既存のUIが登録されています。" +
                "既存UIを直接編集してください。",
                this
            );

            return;
        }

        UnityEditor.Undo.RecordObject(
            this,
            "戦闘UIテンプレート作成"
        );

        hudView =
            BattleDuelHUDView.CreateDefault(
                textFont,
                allyColor,
                enemyColor,
                panelColor,
                goldColor,
                damageFontSize
            );

        if (hudView.gameObject.scene != gameObject.scene)
        {
            UnityEngine.SceneManagement.SceneManager
                .MoveGameObjectToScene(
                    hudView.gameObject,
                    gameObject.scene
                );
        }

        UnityEditor.Undo.RegisterCreatedObjectUndo(
            hudView.gameObject,
            "戦闘UIテンプレート作成"
        );

        UnityEditor.EditorUtility.SetDirty(this);

        UnityEditor.PrefabUtility
            .RecordPrefabInstancePropertyModifications(this);

        UnityEditor.SceneManagement.EditorSceneManager
            .MarkSceneDirty(gameObject.scene);

        UnityEditor.Selection.activeGameObject =
            hudView.gameObject;

        Debug.Log(
            "戦闘UIテンプレートを作成しました。",
            this
        );
    }

#endif
}