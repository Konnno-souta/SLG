using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Twilight.BattleUI
{
    // コマンド → 戦技一覧までを担当。マス選択・攻撃・行動終了は既存の担当に渡す。
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-20)]
    public sealed class GoldBattleMenu : MonoBehaviour
    {
        [Header("表示サイズ（1 = 旧バージョンと同じ大きさ）")]
        [SerializeField, Range(1f, 1.5f), Tooltip("コマンドと戦技一覧の倍率。画面に収まる範囲で拡大します。")]
        float menuScale = 1.20f;

        [SerializeField, Range(1f, 1.5f), Tooltip("画面右下のコントローラーガイドの倍率。")]
        float guideScale = 1.25f;

        [Header("既存の戦闘コマンド")]
        [SerializeField] UnitSelectionController selection;
        [SerializeField] BattleCommandPanel commands;
        [SerializeField] Button skillRequest;
        [SerializeField] Button back;
        [SerializeField] Button wait;

        [Header("コマンドと戦技一覧")]
        [SerializeField] CanvasGroup commandGroup;
        [SerializeField] Button open;
        [SerializeField] GameObject skillPanel;
        [SerializeField] Button[] choices;
        [SerializeField] TMP_Text[] titles;
        [SerializeField] TMP_Text heading;
        [SerializeField] TMP_Text status;
        [SerializeField] TMP_Text description;
        [SerializeField] TMP_Text confirmHint;
        [SerializeField] TMP_Text backHint;

        [Header("スキル説明データ")]
        [SerializeField] TextAsset characterSkills;
        [SerializeField] TextAsset classSkills;
        [SerializeField] TextAsset bindings;

        static readonly Color Ivory =
            new Color32(255, 247, 222, 255);

        static readonly Color Muted =
            new Color32(185, 199, 224, 255);

        static readonly Color Gold =
            new Color32(255, 222, 139, 255);

        BattleSkillCatalog catalog;
        BattleSkillCatalog.Entry[] entries;

        UnitView owner;
        GameObject lastCommand;

        int row = -1;
        int openedFrame;

        bool releaseAtEndOfFrame;
        bool backRequested;

        Texture2D buttonFace;
        bool layoutDirty;

        RectTransform phase;
        Vector2 originalPhasePosition;

        bool phaseMoved;
        bool browsing;

        // ========================================
        // 初期化
        // ========================================

        void Awake()
        {
            try
            {
                catalog = new BattleSkillCatalog(
                    characterSkills,
                    classSkills,
                    bindings
                );
            }
            catch (Exception e)
            {
                Debug.LogError(
                    $"戦技データを読み込めません。{e.Message}",
                    this
                );
            }

            // コントローラーガイドを作成する。
            // キーボードで操作しても表記は切り替えない。
            buttonFace = CreateButtonFace();

            SetHint(
                confirmHint,
                "B",
                "決定",
                new Color32(255, 163, 154, 255)
            );

            SetHint(
                backHint,
                "A",
                "戻る",
                new Color32(132, 241, 186, 255)
            );

            open.onClick.AddListener(OpenSkills);
            back.onClick.AddListener(RequestBack);

            for (int i = 0; i < choices.Length; i++)
            {
                int slot = i;

                choices[i].onClick.AddListener(
                    () => Confirm(slot)
                );
            }
        }

        // ========================================
        // コマンド表示時
        // ========================================

        void OnEnable()
        {
            // グリッドで決定した入力が、そのまま
            // 「待機」に入るのを防ぐ。
            commandGroup.interactable = false;
            releaseAtEndOfFrame = true;

            if (browsing &&
                selection.IsSkillSelectionActive &&
                selection.SelectedUnit == owner)
            {
                releaseAtEndOfFrame = false;
                backRequested = false;

                ApplyLayout();

                Focus(choices[row].gameObject);

                return;
            }

            browsing = false;
            lastCommand = wait.gameObject;

            skillPanel.SetActive(false);

            ApplyLayout();
        }

        // ========================================
        // 戦技一覧を開く
        // ========================================

        void OpenSkills()
        {
            if (browsing ||
                !commands.IsOpen ||
                !selection.CanBeginSkillSelection)
            {
                return;
            }

            UnitView unit = selection.SelectedUnit;

            var stats = unit.State.CombatStats;

            entries = catalog?.Get(
                stats.CharacterId,
                stats.CurrentClassId
            ) ?? new BattleSkillCatalog.Entry[3];

            // 戦技選択中は移動取り消しを防ぐ。
            if (!selection.TryBeginSkillSelection())
                return;

            owner = unit;

            browsing = true;
            backRequested = false;
            openedFrame = Time.frameCount;

            commandGroup.interactable = false;

            heading.text =
                stats.CharacterName +
                "　/　" +
                stats.CurrentClassName;

            for (int i = 0; i < entries.Length; ++i)
            {
                titles[i].text =
                    entries[i].Name ?? "未設定";

                titles[i].color =
                    string.IsNullOrEmpty(entries[i].RuntimeId)
                        ? Muted
                        : Ivory;
                UpdateCount(i);
            }

            skillPanel.SetActive(true);

            ApplyLayout();

            ShowRow(0);

            Focus(choices[0].gameObject);
        }

        // ========================================
        // 戦技が使用可能か判定
        // ========================================

        bool CanRoute(int index, out string reason)
        {
            var item = entries[index];

            string id = item.RuntimeId;

            reason = catalog == null
                ? "戦技データを読み込めません"
                : "説明のみ";

            if (owner != null && BattleSkillLimits.Empty(owner.State, id))
            {
                reason = "残り回数なし";
                return false;
            }
            var manager = SkillManager.Instance;

            if (string.IsNullOrEmpty(id) ||
                !skillRequest.interactable ||
                manager == null ||
                owner == null ||
                selection.SelectedUnit != owner ||
                !selection.IsSkillSelectionActive)
            {
                return false;
            }

            // 未実装のクラス技が固有技として
            // 発動することを防ぐ。
            SkillData first =
                manager.GetSkills(owner).Find(s => s.IsActive);

            if (first == null ||
                first.Id != id ||
                !SkillTargetRules.TryGet(id, out var rule) ||
                rule.GetValidCells == null)
            {
                return false;
            }

            reason = "今は使用できません";

            if (!manager.CanUse(
                id,
                new SkillContext(manager, owner)))
            {
                return false;
            }

            if (rule.GetValidCells(owner, manager).Count == 0)
            {
                reason = "範囲内に対象がいません";

                return false;
            }

            reason = "使用可能";

            return true;
        }

        // ========================================
        // 選択中の戦技情報更新
        // ========================================

        bool ShowRow(int index)
        {
            row = index;

            bool available = CanRoute(
                row,
                out string message
            );

            status.text = message;

            status.color = available
                ? Gold
                : Muted;

            description.text =
                entries[row].Explanation
                ?? "戦技が設定されていません。";

            return available;
        }

        // ========================================
        // 戦技決定
        // ========================================

        void Confirm(int index)
        {
            if (!browsing ||
                backRequested ||
                CancelPressed() ||
                Time.frameCount == openedFrame)
            {
                return;
            }

            if (!ShowRow(index))
                return;

            // 一覧用の選択ロックを解除してから
            // 登録済みの発動処理へ渡す。
            if (LeaveSkills() &&
                skillRequest.interactable &&
                commands.IsOpen)
            {
                skillRequest.onClick.Invoke();
            }
        }

        // ========================================
        // 戦技一覧を閉じる
        // ========================================

        bool LeaveSkills()
        {
            browsing = false;
            backRequested = false;

            skillPanel.SetActive(false);

            ApplyLayout();

            commandGroup.interactable = true;

            owner = null;

            if (!selection.TryEndSkillSelection(false, false) ||
                !commands.IsOpen)
            {
                return false;
            }

            lastCommand = open.gameObject;

            Focus(lastCommand);

            return true;
        }

        // ========================================
        // 戻る入力要求
        // ========================================

        void RequestBack()
        {
            if (browsing)
                backRequested = true;
        }

        // ========================================
        // 選択状態の更新
        // ========================================

        void LateUpdate()
        {
            if (layoutDirty)
                ApplyLayout();

            if (releaseAtEndOfFrame)
            {
                commandGroup.interactable = true;
                releaseAtEndOfFrame = false;
            }

            if (browsing &&
                (backRequested || CancelPressed()))
            {
                LeaveSkills();

                return;
            }

            var es = EventSystem.current;

            if (es == null)
                return;

            var selected = es.currentSelectedGameObject;

            if (selected == null ||
                selected == back.gameObject)
            {
                Focus(
                    browsing
                        ? choices[row].gameObject
                        : lastCommand
                );

                return;
            }

            // 別ウィンドウにフォーカスがある間は
            // 選択を奪わない。
            if (!browsing)
            {
                if (selected.transform.IsChildOf(
                    commandGroup.transform))
                {
                    lastCommand = selected;
                }

                return;
            }

            for (int i = 0; i < choices.Length; ++i)
            {
                if (choices[i].gameObject == selected &&
                    row != i)
                {
                    ShowRow(i);
                }
            }
        }

        // ========================================
        // キャンセル入力
        // ========================================

        static bool CancelPressed()
        {
            return GameInput.CancelPressed ||
                (Mouse.current?.rightButton
                    .wasPressedThisFrame ?? false);
        }

        // ========================================
        // 選択対象設定
        // ========================================

        static void Focus(GameObject target)
        {
            var es = EventSystem.current;

            if (es != null &&
                !es.alreadySelecting &&
                target != null &&
                target.activeInHierarchy)
            {
                es.SetSelectedGameObject(target);
            }
        }

        // ========================================
        // コントローラーボタンの円形画像生成
        // ========================================

        static Texture2D CreateButtonFace()
        {
            const int n = 96;

            var texture = new Texture2D(
                n,
                n,
                TextureFormat.RGBA32,
                false
            )
            {
                name = "Battle Guide Button",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave
            };

            var pixels = new Color32[n * n];

            var center =
                Vector2.one * ((n - 1) * 0.5f);

            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    float r = Vector2.Distance(
                        new Vector2(x, y),
                        center
                    );

                    float fill = Mathf.Lerp(
                        0.14f,
                        1f,
                        Mathf.InverseLerp(38f, 41f, r)
                    );

                    float edge =
                        1f - Mathf.InverseLerp(44f, 47f, r);

                    pixels[y * n + x] = new Color32(
                        255,
                        255,
                        255,
                        (byte)(255 * fill * edge)
                    );
                }
            }

            texture.SetPixels32(pixels);

            texture.Apply(false, true);

            return texture;
        }

        // ========================================
        // コントローラー操作ガイド生成
        // ========================================

        void SetHint(
            TMP_Text hint,
            string key,
            string action,
            Color tint)
        {
            if (!hint)
                return;

            hint.margin = new Vector4(44, 0, 0, 0);

            hint.alignment =
                TextAlignmentOptions.Center;

            hint.text = action;

            // 円形背景
            var face = new GameObject(
                "Pad " + key,
                typeof(RectTransform),
                typeof(RawImage)
            );

            face.layer = hint.gameObject.layer;

            var image = face.GetComponent<RawImage>();

            var rect = image.rectTransform;

            rect.SetParent(
                hint.rectTransform,
                false
            );

            rect.anchorMin =
                rect.anchorMax =
                rect.pivot =
                new Vector2(0.5f, 0.5f);

            rect.anchoredPosition =
                new Vector2(-32, 0);

            rect.sizeDelta =
                new Vector2(36, 36);

            image.texture = buttonFace;
            image.color = tint;
            image.raycastTarget = false;

            // ボタンのアルファベット
            var glyph = new GameObject(
                "Key",
                typeof(RectTransform),
                typeof(TextMeshProUGUI)
            );

            glyph.layer = face.layer;

            var letter =
                glyph.GetComponent<TextMeshProUGUI>();

            var box = letter.rectTransform;

            box.SetParent(rect, false);

            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;

            box.offsetMin =
                box.offsetMax =
                Vector2.zero;

            letter.font = hint.font;
            letter.fontSize = 22;
            letter.fontStyle = FontStyles.Bold;

            letter.alignment =
                TextAlignmentOptions.Center;

            letter.color = tint;
            letter.raycastTarget = false;

            letter.text = key;
        }

        // ========================================
        // 生成画像の破棄
        // ========================================

        void OnDestroy()
        {
            if (buttonFace)
                Destroy(buttonFace);
        }

        // ========================================
        // 解像度・Inspector変更検知
        // ========================================

        void OnRectTransformDimensionsChange()
        {
            layoutDirty = true;
        }

        void OnValidate()
        {
            layoutDirty = true;
        }

        // ========================================
        // UIサイズ・配置調整
        // ========================================

        [SerializeField, Min(40f)] float countWidth = 76f;
        [SerializeField, Min(10f)] float countFontSize = 23f;
        TMP_Text[] counters;

        void UpdateCount(int index)
        {
            if (counters == null) counters = new TMP_Text[titles.Length];
            var title = titles[index];
            var counter = counters[index];
            if (!counter)
            {
                var go = new GameObject("SkillRemaining", typeof(RectTransform));
                go.layer = title.gameObject.layer;
                var rect = (RectTransform)go.transform;
                rect.SetParent(title.transform, false);
                rect.anchorMin = new Vector2(1f, 0f);
                rect.anchorMax = Vector2.one;
                rect.pivot = new Vector2(1f, 0.5f);
                rect.anchoredPosition = Vector2.zero;
                counter = go.AddComponent<TextMeshProUGUI>();
                counters[index] = counter;
                counter.font = title.font;
                counter.fontSharedMaterial = title.fontSharedMaterial;
                counter.alignment = TextAlignmentOptions.Right;
                counter.raycastTarget = false;
                counter.textWrappingMode = TextWrappingModes.NoWrap;
                counter.enableAutoSizing = true;
                counter.fontSizeMin = 10f;
                title.enableAutoSizing = true;
                title.fontSizeMax = title.fontSize;
                title.fontSizeMin = Mathf.Min(14f, title.fontSize);
                title.textWrappingMode = TextWrappingModes.NoWrap;
                title.overflowMode = TextOverflowModes.Ellipsis;
            }
            var entry = entries[index];
            string label = BattleSkillLimits.Label(owner?.State, entry.LimitKey);
            counter.text = label.Replace("残り ", "").Replace(" 回", "");
            counter.rectTransform.sizeDelta = new Vector2(countWidth, 0f);
            counter.fontSizeMax = countFontSize;
            counter.color = BattleSkillLimits.Empty(owner?.State, entry.RuntimeId)
                ? new Color(1f, 0.47f, 0.42f) : Gold;
            var margin = title.margin;
            margin.z = label.Length == 0 ? 0f : countWidth + 5f;
            title.margin = margin;
        }

        void ApplyLayout()
        {
            layoutDirty = false;

            if (!commandGroup ||
                !skillPanel ||
                !confirmHint)
            {
                return;
            }

            var host =
                (RectTransform)transform;

            var left =
                commandGroup.transform.parent
                as RectTransform;

            var right =
                skillPanel.transform
                as RectTransform;

            var guide =
                confirmHint.transform.parent
                as RectTransform;

            if (!left ||
                !right ||
                !guide ||
                left.parent != host ||
                right.parent != host ||
                guide.parent != host)
            {
                return;
            }

            Vector2 size = host.rect.size;

            if (size.x <= 0 || size.y <= 0)
            {
                size = new Vector2(1920, 1080);
            }

            const float gap = 14f;
            const float edge = 32f;
            const float statusWidth = 440f;

            // コマンドと戦技一覧の縦方向の位置関係
            const float offset = 74f;

            // ----------------------------------------
            // 右下の操作ガイド
            // ----------------------------------------

            float g = Mathf.Min(
                Mathf.Clamp(guideScale, 1f, 1.5f),
                Mathf.Max(
                    0.1f,
                    (size.x - edge * 2) / guide.rect.width
                )
            );

            float guideHeight =
                guide.rect.height * g;

            // 横長画面でキャラ情報と重なる場合は
            // ガイドを左側に移動する。
            float inset =
                size.y - edge - guideHeight < 696f
                    ? statusWidth
                    : edge;

            guide.localScale =
                new Vector3(g, g, 1f);

            guide.anchoredPosition = new Vector2(
                -inset - guide.rect.width * g,
                edge + guideHeight
            );

            // ----------------------------------------
            // 攻撃・戦技・待機と戦技一覧
            // ----------------------------------------

            Vector2 origin = left.anchoredPosition;

            float reserved = Mathf.Max(
                statusWidth,
                inset + guide.rect.width * g + gap
            );

            float fitWidth =
                (size.x - origin.x - gap - reserved) /
                (left.rect.width + right.rect.width);

            float fitHeight =
                (size.y + origin.y - edge) /
                (offset + right.rect.height);

            float scale = Mathf.Clamp(
                menuScale,
                1f,
                1.5f
            );

            scale = Mathf.Max(
                0.1f,
                Mathf.Min(
                    scale,
                    Mathf.Min(fitWidth, fitHeight)
                )
            );

            // ウィンドウごと拡大するため
            // 文字・背景・金色の光・判定も一緒に拡大される。
            left.localScale =
                right.localScale =
                new Vector3(scale, scale, 1f);

            right.anchoredPosition =
                origin + new Vector2(
                    left.rect.width * scale + gap,
                    -offset * scale
                );

            if (Application.isPlaying &&
                isActiveAndEnabled)
            {
                KeepPhaseVisible(
                    host,
                    left,
                    right
                );
            }
        }

        // ========================================
        // ターン表示との重なり防止
        // ========================================

        void KeepPhaseVisible(
            RectTransform host,
            RectTransform left,
            RectTransform right)
        {
            if (!phase &&
                host.parent &&
                host.parent.parent)
            {
                phase = host.parent.parent.Find(
                    "BattlePhaseText"
                ) as RectTransform;
            }

            if (!phase ||
                !phase.gameObject.activeInHierarchy)
            {
                return;
            }

            if (phaseMoved)
            {
                phase.anchoredPosition =
                    originalPhasePosition;
            }

            phaseMoved = false;

            var bounds = RectInHost(
                host,
                phase
            );

            bool overCommands =
                bounds.Overlaps(
                    RectInHost(host, left)
                );

            bool overSkills =
                right.gameObject.activeSelf &&
                bounds.Overlaps(
                    RectInHost(host, right)
                );

            if (!overCommands && !overSkills)
                return;

            originalPhasePosition =
                phase.anchoredPosition;

            var top = new Vector2(
                host.rect.xMin + 36 + bounds.width * 0.5f,
                host.rect.yMax - 60
            );

            phase.anchoredPosition +=
                top - bounds.center;

            phaseMoved = true;
        }

        // ========================================
        // 同じ座標系でUIの矩形を取得
        // ========================================

        static Rect RectInHost(
            RectTransform host,
            RectTransform target)
        {
            Vector2 min =
                host.InverseTransformPoint(
                    target.TransformPoint(target.rect.min)
                );

            Vector2 max =
                host.InverseTransformPoint(
                    target.TransformPoint(target.rect.max)
                );

            return Rect.MinMaxRect(
                min.x,
                min.y,
                max.x,
                max.y
            );
        }

        // ========================================
        // コマンド非表示時
        // ========================================

        void OnDisable()
        {
            if (phaseMoved && phase)
            {
                phase.anchoredPosition =
                    originalPhasePosition;
            }

            phaseMoved = false;
        }
    }
}
