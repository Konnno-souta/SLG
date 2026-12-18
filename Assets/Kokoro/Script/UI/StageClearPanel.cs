using System;
using System.Collections;
using System.Collections.Generic;
using Conversation;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// ステージクリア画面（パネル）。
///   ・画面を暗くする
///   ・上に横長の帯 ＋ 金色の線 ＋ 後ろで回る魔法陣 ＋「STAGE CLEAR」の文字 ＋ キラキラ
///   ・左下にキャラクター（メインのバトルで最後に敵を倒したキャラを自動で選ぶ）
///   ・右下に項目（TURN など。好きなだけ増やせる）
///   ・出きったら右下に「閉じる」ボタン（会話パートの ログ／スキップ と同じ見た目）。押すとパネルを閉じる
///   ・ボタン（または決定ボタン）でフェードして閉じて、次のシーンへ
/// 画像や部品は自動で作るので、空の GameObject に付けるだけで動く。
/// 魔法陣・キラキラなどは、自分の画像に差し替えることもできる。
/// </summary>
public class StageClearPanel : MonoBehaviour
{
    public enum CloseMode
    {
        WaitForInput,
        AutoClose,
        Manual
    }

    public enum ConversationTiming
    {
        AfterClose,
        Immediately
    }

    [Serializable]
    public class StatRow
    {
        [Tooltip("項目名（TURN など）")]
        public string label = "TURN";
        [Tooltip("値（コードから SetValue で変えられる）")]
        public string value = "";
    }

    // ========================================
    // Inspector設定
    // ========================================

    [Header("再生")]
    public bool playOnStart = false;
    public CloseMode closeMode = CloseMode.WaitForInput;
    public float autoCloseTime = 3f;
    public bool skipIntroWithInput = true;
    public bool pauseGame = false;

    [Header("表示する場所")]
    public RectTransform buildInto;
    public bool hidePanelOnClose = true;
    public int sortingOrder = 220;

    [Header("フォント")]
    public TMP_FontAsset titleFont;
    public TMP_FontAsset textFont;

    [Header("背景")]
    public Color dimColor =
        new Color(0.12f, 0.08f, 0.03f, 0.55f);

    public bool smoke = true;

    public Color smokeColor =
        new Color(0.25f, 0.2f, 0.08f, 0.7f);

    [Header("背景の絵（そのステージの場所）")]
    [Tooltip("ステージの場所の絵（城・森・街など）を一番後ろに出す。オフなら今までどおりバトル画面が透けて見える")]
    public bool useStageBackground = true;

    [Tooltip("ここに絵を入れると、どのステージでもこの絵を出す。空なら自動で選ぶ（SlgStoryPlayer の Stage Backgrounds のクリア後の背景）")]
    public Sprite stageBackground;

    [Tooltip("背景の絵の色。灰色にすると暗くなる（上に Dim Color も重なる）")]
    public Color stageBackgroundColor = Color.white;

    [Header("タイトル（STAGE CLEAR）")]
    public string title = "STAGE CLEAR";

    public Vector2 titlePosition =
        new Vector2(0f, 250f);

    public float titleSize = 120f;

    public Color titleColor =
        new Color(1f, 0.94f, 0.80f, 1f);

    public bool titleItalic = true;
    public bool titleBold = true;
    public bool titleGlow = true;

    public Color titleGlowColor =
        new Color(1f, 0.75f, 0.25f, 0.8f);

    public bool titleFlash = true;

    [Header("帯")]
    public float bandHeight = 190f;

    public Color bandColor =
        new Color(0.08f, 0.06f, 0.03f, 0.55f);

    public Color lineColor =
        new Color(1f, 0.85f, 0.55f, 0.95f);

    public float lineThickness = 4f;
    public float lineLength = 1500f;
    public bool lineOrnaments = true;

    [Header("魔法陣")]
    public bool emblem = true;
    public Sprite emblemSprite;
    public float emblemSize = 440f;

    public Color emblemColor =
        new Color(1f, 0.85f, 0.5f, 0.75f);

    public float emblemRotateSpeed = 6f;

    [Header("キラキラ")]
    public bool sparkles = true;
    public Sprite sparkleSprite;
    public int sparkleCount = 10;

    public Color sparkleColor =
        new Color(1f, 0.85f, 0.35f, 1f);

    public Vector2 sparkleArea =
        new Vector2(1300f, 520f);

    public Vector2 sparkleSizeRange =
        new Vector2(24f, 64f);

    /// <summary>キャラ名 → ステージクリア画面に出す画像</summary>
    [Serializable]
    public class CharacterImage
    {
        [Tooltip("キャラ名（Character.csv の Name。クラン など）。Character_ID（1 など）でもいい")]
        public string name = "";
        [Tooltip("出す画像。空なら会話の立ち絵（Character Database）から探す")]
        public Sprite sprite;
        [Tooltip("このキャラだけ左右反転する")]
        public bool flipX = false;
    }

    [Header("キャラクター")]
    [Tooltip("自動で選ばれなかった時に出す画像")]
    public Sprite character;

    public Vector2 characterPosition =
        new Vector2(-470f, -210f);

    public float characterHeight = 480f;
    public bool characterFlipX = false;

    [Header("キャラクターの自動選択（最後に敵を倒したキャラ）")]
    [Tooltip("メインのバトルで最後に敵を倒したキャラを、左下に出す")]
    public bool autoCharacter = true;
    [Tooltip("キャラごとの画像。ここに入れた画像が一番優先される")]
    public List<CharacterImage> characterImages = new List<CharacterImage>
    {
        new CharacterImage { name = "クラン" },
        new CharacterImage { name = "ミリアルド" },
        new CharacterImage { name = "ビット" },
        new CharacterImage { name = "リオン" },
        new CharacterImage { name = "エア" },
        new CharacterImage { name = "レイ" },
        new CharacterImage { name = "カルマ" },
        new CharacterImage { name = "グレイス" },
    };
    [Tooltip("上の一覧に画像が無い時、会話の立ち絵から探す")]
    public bool useConversationPortrait = true;
    [Tooltip("立ち絵を探す Database（空なら ConversationPlayer の Database）")]
    public ConversationDatabase characterDatabase;
    [Tooltip("使う表情の名前（空なら1つ目の表情）")]
    public string portraitExpression = "";

    [Header("項目")]
    public List<StatRow> rows = new List<StatRow>
    {
        new StatRow
        {
            label = "TURN",
            value = "6"
        }
    };

    // 前の版で入っていた MVP の行を消したかどうか（1 = 消した）
    [SerializeField, HideInInspector] private int rowsVersion = 0;

    public Vector2 rowsPosition =
        new Vector2(-150f, -158f);

    public float rowWidth = 720f;
    public float rowSpacing = 122f;
    public float rowTextSize = 40f;
    public float valueX = 510f;

    public Color labelColor =
        new Color(1f, 0.96f, 0.88f, 1f);

    public Color valueColor = Color.white;

    public Color bulletColor =
        new Color(1f, 0.92f, 0.75f, 1f);

    public Color rowLineColor =
        new Color(1f, 0.92f, 0.75f, 0.6f);

    [Header("出てくるタイミング")]
    public float dimTime = 0.3f;
    public float bandStart = 0.1f;
    public float bandTime = 0.35f;
    public float emblemStart = 0.2f;
    public float emblemTime = 0.6f;
    public float titleStart = 0.35f;
    public float titleTime = 0.4f;
    public float titleSlide = 80f;
    public float sparkleStart = 0.6f;
    public float characterStart = 0.7f;
    public float characterTime = 0.45f;
    public float characterSlide = 160f;
    public float rowsStart = 0.9f;
    public float rowStagger = 0.15f;
    public float rowTime = 0.35f;
    public float rowSlide = 50f;

    [Header("閉じる")]
    public float closeTime = 0.3f;

    [Header("確認用")]
    public bool showTestButton = true;
    public float testButtonScale = 1.5f;

    [Header("閉じるボタン")]
    public bool showNextButton = true;
    public string nextSceneName = "";
    public string nextLabel = "閉じる";
    public string nextKeyLabel = "B";
    public Sprite nextButtonIcon;
    public float nextButtonDelay = 0.2f;
    public bool clickOnlyOnButton = true;

    public Color uiBarColor =
        new Color(0f, 0f, 0f, 0.55f);

    public Color uiBarHoverColor =
        new Color(0.2f, 0.35f, 0.5f, 0.75f);

    public float uiBarHeight = 56f;
    public float uiItemWidth = 190f;

    public Vector2 uiBarMargin =
        new Vector2(24f, 20f);

    public float uiTextSize = 24f;
    public Color uiTextColor = Color.white;

    public Color uiBadgeColor =
        new Color(1f, 1f, 1f, 0.9f);

    public Color uiBadgeTextColor =
        new Color(0.1f, 0.15f, 0.25f);

    [Header("閉じた後の会話")]
    public bool playConversationOnClose = true;

    public ConversationPlayer conversationPlayer;

    public string conversationStoryId =
        "story_clear_001";

    public TextAsset conversationCsv;

    public ConversationTiming conversationTiming =
        ConversationTiming.AfterClose;

    public SlgStoryPlayer slgStory;

    public int slgStageId = 1;

    [Header("イベント")]
    public UnityEvent onShown;
    public UnityEvent onClosed;
    public UnityEvent onNext;
    public UnityEvent onConversationFinished;

    [Header("戦闘ステージ連携")]
    [SerializeField] private BattleStageLoader stageLoader;

    public bool IsPlaying { get; private set; }

    // ========================================
    // 内部変数
    // ========================================

    private class Row
    {
        public RectTransform rt;
        public CanvasGroup group;
        public TextMeshProUGUI label;
        public TextMeshProUGUI value;
        public Image bullet;
        public Image line;
    }

    private class Sparkle
    {
        public RectTransform rt;
        public Image image;
        public float age;
        public float life;
        public float size;
        public float spin;
    }

    private Canvas canvas;
    private RectTransform root;
    private CanvasGroup rootGroup;

    private Image dim;
    private Image stageBgImage;
    private AspectRatioFitter stageBgFitter;
    private Sprite currentStageBg;
    private Image smokeImage;
    private Image bandImage;
    private Image lineTop;
    private Image lineBottom;
    private Image emblemOuter;
    private Image emblemInner;
    private Image characterImage;

    private readonly List<Image> ornaments =
        new List<Image>();

    private TextMeshProUGUI titleText;
    private TextMeshProUGUI flashText;

    private readonly List<Row> rowUis =
        new List<Row>();

    private readonly List<Sparkle> sparkleUis =
        new List<Sparkle>();

    private Sprite lineSprite;
    private Sprite bandSprite;
    private Sprite smokeSprite;
    private Sprite diamondSprite;
    private Sprite bulletSprite;
    private Sprite autoSparkleSprite;
    private Sprite autoEmblemOuter;
    private Sprite autoEmblemInner;

    private float t;
    private float introEnd;
    private float closeTimer = -1f;
    private float shownTimer;

    private bool shownInvoked;
    private bool goNext;

    private Coroutine conversationRoutine;

    private RectTransform nextBar;
    private CanvasGroup nextGroup;
    private Image nextBarImage;
    private TextMeshProUGUI nextKeyText;
    private TextMeshProUGUI nextLabelText;
    private Image nextBadge;

    private Sprite circleSprite;
    private Sprite roundSprite;

    private float emblemAngle;
    private bool characterFlipAuto;   // 自動で選んだキャラの左右反転

    private static float Dt => Time.unscaledDeltaTime;

    // ========================================
    // 公開API
    // ========================================

    [ContextMenu("再生（Play）")]
    public void Play()
    {
        if (buildInto &&
            !buildInto.gameObject.activeSelf)
        {
            buildInto.gameObject.SetActive(true);
        }

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (autoCharacter)
            PickDefeaterCharacter();

        currentStageBg =
            useStageBackground ? FindStageBackground() : null;

        Build();
        Apply();
        ApplyStageBackground();

        root.gameObject.SetActive(true);

        if (canvas)
            canvas.gameObject.SetActive(true);

        rootGroup.alpha = 1f;

        t = 0f;
        closeTimer = -1f;
        shownTimer = 0f;
        shownInvoked = false;
        emblemAngle = 0f;

        foreach (var s in sparkleUis)
        {
            s.age = 0f;
            s.life = 0f;
            s.image.enabled = false;
        }

        goNext = false;

        IsPlaying = true;

        if (pauseGame)
            Time.timeScale = 0f;

        Pose();
    }

    /// <summary>
    /// そのステージの場所の絵を探す。
    ///   1. Stage Background に入っている絵
    ///   2. SlgStoryPlayer の Stage Backgrounds の、そのステージのクリア後（After）の背景
    ///      （空なら戦闘前（Intro）の背景）を、会話の Database の Backgrounds から探す
    /// </summary>
    private Sprite FindStageBackground()
    {
        if (stageBackground)
            return stageBackground;

        if (stageLoader == null)
            stageLoader = FindFirstObjectByType<BattleStageLoader>();

        int stageId = slgStageId;
        if (stageLoader != null && stageLoader.CurrentStage != null)
            stageId = stageLoader.CurrentStage.StoryId;

        var story = slgStory
            ? slgStory
            : FindAnyObjectByType<SlgStoryPlayer>(FindObjectsInactive.Include);
        if (!story || story.stageBackgrounds == null)
            return null;

        string bgName = "";
        foreach (var b in story.stageBackgrounds)
        {
            if (b == null || b.stageId != stageId) continue;
            bgName = !string.IsNullOrWhiteSpace(b.after) ? b.after : b.intro;
            break;
        }
        if (string.IsNullOrWhiteSpace(bgName))
        {
            Debug.Log($"[StageClearPanel] Stage_ID {stageId} の背景が SlgStoryPlayer の Stage Backgrounds にないので、背景の絵は出しません", this);
            return null;
        }

        ConversationDatabase db = null;
        if (story.Player) db = story.Player.database;
        if (!db && conversationPlayer) db = conversationPlayer.database;
        if (!db || db.backgrounds == null)
            return null;

        foreach (var e in db.backgrounds)
        {
            if (e != null && e.sprite &&
                string.Equals(e.name?.Trim(), bgName.Trim(), StringComparison.OrdinalIgnoreCase))
                return e.sprite;
        }

        Debug.LogWarning($"[StageClearPanel] 背景「{bgName}」が ConversationDB の Backgrounds にありません", this);
        return null;
    }

    private void ApplyStageBackground()
    {
        if (!stageBgImage)
            return;

        bool show = currentStageBg != null;
        stageBgImage.enabled = show;
        if (!show)
            return;

        stageBgImage.sprite = currentStageBg;
        var r = currentStageBg.rect;
        stageBgFitter.aspectRatio = r.height > 0f ? r.width / r.height : 16f / 9f;
    }

    private string GetNextBattleStageId()
    {
        if (stageLoader == null)
        {
            stageLoader =
                FindFirstObjectByType<BattleStageLoader>();
        }

        if (stageLoader == null ||
            stageLoader.CurrentStage == null)
        {
            return "";
        }

        switch (stageLoader.CurrentStage.StageId)
        {
            case "6":
                return "61";

            case "7":
                return "8";

            case "8":
                return "9";

            default:
                return "";
        }
    }

    [ContextMenu("閉じる（Close）")]
    public void Close()
    {
        if (!IsPlaying || closeTimer >= 0f)
            return;

        t = Mathf.Max(t, introEnd);

        closeTimer = 0f;
    }

    public void GoNext()
    {
        if (!IsPlaying || closeTimer >= 0f)
            return;

        string nextBattleId = GetNextBattleStageId();

        // 連戦に進む前に味方情報を取得
        if (nextBattleId == "61")
        {
            Scene currentScene =
                SceneManager.GetActiveScene();

            if (currentScene.buildIndex < 0 ||
                !Application.CanStreamedLevelBeLoaded(
                    currentScene.buildIndex))
            {
                Debug.LogError(
                    "戦闘SceneがBuild Profilesに登録されていません。",
                    this);

                return;
            }

            TurnManager turnManager =
                FindFirstObjectByType<TurnManager>();

            if (!BattleChainSession.TryCapture(
                turnManager,
                "6",
                "61"))
            {
                Debug.LogError(
                    "連戦データの保存に失敗しました。",
                    this);

                return;
            }
        }

        goNext = true;

        onNext?.Invoke();

        Close();

        if (WillPlayConversation() &&
            conversationTiming == ConversationTiming.Immediately)
        {
            StartConversation();
        }
    }

    // ========================================
    // 戦闘後会話
    // ========================================

    private bool WillPlayConversation()
    {
        // 中間マップでは会話を再生しない
        if (!string.IsNullOrEmpty(GetNextBattleStageId()))
        {
            return false;
        }

        if (!playConversationOnClose)
        {
            Debug.LogWarning(
                "Play Conversation On CloseがOFFです。",
                this);

            return false;
        }

        if (stageLoader != null &&
            stageLoader.CurrentStage != null)
        {
            slgStageId =
                stageLoader.CurrentStage.StoryId;
        }

        if (slgStory == null)
        {
            slgStory =
                FindAnyObjectByType<SlgStoryPlayer>(
                    FindObjectsInactive.Include);
        }

        if (UseSlg())
        {
            Debug.Log(
                $"【戦闘後会話再生準備】Stage_ID={slgStageId}",
                this);

            return true;
        }

        if (string.IsNullOrEmpty(conversationStoryId))
            return false;

        if (!conversationPlayer)
        {
            conversationPlayer =
                FindAnyObjectByType<ConversationPlayer>(
                    FindObjectsInactive.Include);
        }

        if (!conversationPlayer)
        {
            Debug.LogWarning(
                "ConversationPlayerが見つかりません。",
                this);

            return false;
        }

        return true;
    }

    private bool UseSlg()
    {
        return slgStory && slgStageId > 0;
    }

    private void StartConversation()
    {
        if (conversationRoutine != null)
            return;

        conversationRoutine =
            StartCoroutine(ConversationRoutine());
    }

    private IEnumerator ConversationRoutine()
    {
        if (pauseGame)
            Time.timeScale = 1f;

        string storyName = conversationStoryId;

        if (UseSlg())
        {
            slgStory.PlayAfter(slgStageId);

            conversationPlayer = slgStory.Player;

            storyName = "AfterText Stage_ID " + slgStageId;
        }
        else
        {
            if (!conversationPlayer.gameObject.activeInHierarchy)
            {
                conversationPlayer.gameObject.SetActive(true);
            }

            if (conversationCsv)
            {
                conversationPlayer.PlayStory(
                    conversationCsv,
                    conversationStoryId);
            }
            else
            {
                conversationPlayer.PlayStory(
                    conversationStoryId);
            }
        }

        if (!conversationPlayer)
        {
            conversationRoutine = null;

            while (IsPlaying)
                yield return null;

            if (buildInto && hidePanelOnClose)
                buildInto.gameObject.SetActive(false);

            LoadNextScene();

            yield break;
        }

        float wait = 0f;

        while (!conversationPlayer.IsPlaying &&
               wait < 0.5f)
        {
            wait += Time.unscaledDeltaTime;

            yield return null;
        }

        if (!conversationPlayer.IsPlaying)
        {
            Debug.LogWarning(
                $"[StageClearPanel] 会話「{storyName}」が始まりませんでした。",
                this);
        }

        while (conversationPlayer.IsPlaying)
            yield return null;

        while (IsPlaying)
            yield return null;

        conversationRoutine = null;

        onConversationFinished?.Invoke();

        if (buildInto && hidePanelOnClose)
            buildInto.gameObject.SetActive(false);

        LoadNextScene();
    }

    // ========================================
    // 連戦・シーン遷移
    // ========================================

    private void LoadNextScene()
    {
        string nextBattleId =
            GetNextBattleStageId();

        if (!string.IsNullOrEmpty(nextBattleId))
        {
            Scene currentScene =
                SceneManager.GetActiveScene();

            if (currentScene.buildIndex < 0 ||
                !Application.CanStreamedLevelBeLoaded(
                    currentScene.buildIndex))
            {
                Debug.LogError(
                    "戦闘Sceneが登録されていません。",
                    this);

                return;
            }

            // 61へ移動する際は連戦データを必須とする
            if (nextBattleId == "61" &&
                !BattleChainSession.HasPending)
            {
                Debug.LogError(
                    "連戦データが存在しないため遷移を中止します。",
                    this);

                return;
            }

            if (!BattleLaunchSession.SelectBattleStage(
                nextBattleId))
            {
                BattleChainSession.Clear();

                return;
            }

            Debug.Log(
                $"【次の戦闘へ】StageID={nextBattleId}",
                this);

            Time.timeScale = 1f;

            SceneManager.LoadScene(
                currentScene.buildIndex);

            return;
        }

        if (string.IsNullOrEmpty(nextSceneName))
            return;

        Time.timeScale = 1f;

        SceneManager.LoadScene(nextSceneName);
    }

    public void HideImmediately()
    {
        IsPlaying = false;

        closeTimer = -1f;

        if (root)
            root.gameObject.SetActive(false);

        if (pauseGame)
            Time.timeScale = 1f;
    }

    public void SetValue(int index, string value)
    {
        if (index < 0 || index >= rows.Count)
            return;

        rows[index].value = value;

        if (index < rowUis.Count)
        {
            rowUis[index].value.text = value;
        }
    }

    public void SetValue(string label, string value)
    {
        for (int i = 0; i < rows.Count; i++)
        {
            if (rows[i].label == label)
            {
                SetValue(i, value);
            }
        }
    }

    public void SetCharacter(Sprite sprite)
    {
        character = sprite;
        characterFlipAuto = false;

        if (characterImage)
            ApplyCharacter();
    }

    /// <summary>キャラ名（または Character_ID）で画像を変える。見つかれば true</summary>
    public bool SetCharacterByName(string nameOrId)
    {
        if (!FindCharacterSprite(nameOrId, nameOrId, out var sprite, out bool flip)) return false;
        character = sprite;
        characterFlipAuto = flip;
        if (characterImage) ApplyCharacter();
        return true;
    }

    /// <summary>最後に敵を倒したキャラの画像にする（見つからなければ今の画像のまま）</summary>
    public void PickDefeaterCharacter()
    {
        var data = BattleLastDefeatTracker.LastDefeaterData;
        if (data == null)
        {
            // F8 の強制クリアなど、攻撃で倒していないとき: 生きている味方からランダムに1人選ぶ
            if (PickRandomAllyCharacter()) return;
            Debug.Log("[StageClearPanel] 最後に敵を倒したキャラが分からないので、Character の画像を出します", this);
            return;
        }
        if (FindCharacterSprite(data.Name, data.Id, out var sprite, out bool flip))
        {
            character = sprite;
            characterFlipAuto = flip;
        }
        else
        {
            Debug.LogWarning($"[StageClearPanel] 「{data.Name}」の画像がありません。Character Images に入れてください", this);
        }
    }

    /// <summary>生きている味方(画像のあるキャラ)からランダムに選んで画像にする。選べたら true</summary>
    bool PickRandomAllyCharacter()
    {
        var candidates = new List<(Sprite sprite, bool flip)>();
        foreach (var u in FindObjectsByType<UnitView>(FindObjectsSortMode.None))
        {
            if (!u || u.State == null || u.MasterData == null) continue;
            if (u.State.Team != UnitTeam.Ally || !BattleUnitLife.IsAlive(u)) continue;
            if (FindCharacterSprite(u.MasterData.Name, u.MasterData.Id, out var sp, out bool fl) && sp)
                candidates.Add((sp, fl));
        }
        if (candidates.Count == 0) return false;
        var pick = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        character = pick.sprite;
        characterFlipAuto = pick.flip;
        return true;
    }

    bool FindCharacterSprite(string name, string id, out Sprite sprite, out bool flip)
    {
        sprite = null;
        flip = false;
        name = name?.Trim() ?? "";
        id = id?.Trim() ?? "";

        // 1. Character Images
        if (characterImages != null)
            foreach (var c in characterImages)
            {
                if (c == null || !c.sprite || string.IsNullOrWhiteSpace(c.name)) continue;
                string n = c.name.Trim();
                if (n == name || (id.Length > 0 && n == id))
                {
                    sprite = c.sprite;
                    flip = c.flipX;
                    return true;
                }
            }

        // 2. 会話の立ち絵
        if (!useConversationPortrait) return false;
        var db = characterDatabase;
        if (!db)
        {
            var cp = conversationPlayer ? conversationPlayer : FindAnyObjectByType<ConversationPlayer>(FindObjectsInactive.Include);
            if (cp) db = cp.database;
        }
        if (!db || db.characters == null) return false;
        foreach (var ch in db.characters)
        {
            if (ch == null || ch.expressions == null || ch.expressions.Count == 0) continue;
            if (ch.id?.Trim() != name && ch.displayName?.Trim() != name) continue;
            CharacterExpression pick = ch.expressions[0];
            if (!string.IsNullOrEmpty(portraitExpression))
                foreach (var e in ch.expressions)
                    if (e != null && string.Equals(e.name, portraitExpression, StringComparison.OrdinalIgnoreCase)) { pick = e; break; }
            if (pick != null && pick.sprite)
            {
                sprite = pick.sprite;
                return true;
            }
        }
        return false;
    }

    // ========================================
    // Unity
    // ========================================

    private void Awake()
    {
        RemoveOldMvpRow();
    }

    private void OnValidate()
    {
        RemoveOldMvpRow();
    }

    // 前の版の MVP の行を1回だけ消す（シーンに保存されている分も）
    private void RemoveOldMvpRow()
    {
        if (rowsVersion >= 1)
            return;

        if (rows != null)
            rows.RemoveAll(r => r != null && r.label != null && r.label.Trim() == "MVP");

        rowsVersion = 1;
    }

    private void Start()
    {
        if (IsPlaying)
            return;

        Build();

        if (playOnStart)
        {
            Play();
        }
        else
        {
            HideImmediately();

            if (buildInto && hidePanelOnClose)
            {
                buildInto.gameObject.SetActive(false);
            }
        }
    }

    private void OnDisable()
    {
        if (IsPlaying && pauseGame)
            Time.timeScale = 1f;
    }

    private void Update()
    {
        if (!IsPlaying)
            return;

        float dt = Dt;

        t += dt;

        emblemAngle += emblemRotateSpeed * dt;

        bool keyPressed = DecideKeyPressed();

        bool clicked = MouseClicked(out Vector2 mousePos);

        bool overButton =
            NextButtonVisible() &&
            IsOverNextButton(mousePos);

        bool pressed;

        if (t < introEnd)
        {
            if ((keyPressed || clicked) &&
                skipIntroWithInput)
            {
                t = introEnd;
            }

            pressed = false;
        }
        else if (showNextButton)
        {
            pressed =
                NextButtonVisible() &&
                (keyPressed ||
                 (clicked &&
                  (overButton || !clickOnlyOnButton)));
        }
        else
        {
            pressed = keyPressed || clicked;
        }

        if (nextBarImage)
        {
            nextBarImage.color =
                overButton && closeTimer < 0f
                    ? uiBarHoverColor
                    : uiBarColor;
        }

        if (t >= introEnd && !shownInvoked)
        {
            shownInvoked = true;

            onShown?.Invoke();
        }

        if (closeTimer < 0f && t >= introEnd)
        {
            shownTimer += dt;

            if (pressed && showNextButton)
            {
                GoNext();
            }
            else if (closeMode == CloseMode.WaitForInput &&
                     pressed)
            {
                Close();
            }
            else if (closeMode == CloseMode.AutoClose &&
                     shownTimer >= autoCloseTime)
            {
                Close();
            }
        }

        Pose();

        UpdateSparkles(dt);

        if (closeTimer >= 0f)
        {
            closeTimer += dt;

            float k =
                Mathf.Clamp01(
                    closeTimer / Mathf.Max(0.01f, closeTime));

            rootGroup.alpha = 1f - k;

            root.localScale =
                Vector3.one * Mathf.Lerp(1f, 1.02f, k);

            if (k >= 1f)
                Finish();
        }
    }

    private void Finish()
    {
        IsPlaying = false;

        closeTimer = -1f;

        root.gameObject.SetActive(false);

        root.localScale = Vector3.one;

        if (pauseGame)
            Time.timeScale = 1f;

        onClosed?.Invoke();

        bool next = goNext;

        goNext = false;

        if (next &&
            (conversationRoutine != null ||
             WillPlayConversation()))
        {
            StartConversation();

            return;
        }

        if (buildInto && hidePanelOnClose)
        {
            buildInto.gameObject.SetActive(false);
        }

        if (next)
            LoadNextScene();
    }

    private void OnGUI()
    {
        if (!showTestButton)
            return;

        var old = GUI.matrix;

        GUI.matrix = Matrix4x4.Scale(
            new Vector3(
                testButtonScale,
                testButtonScale,
                1f));

        if (GUI.Button(
            new Rect(10, 60, 180, 40),
            "STAGE CLEAR 確認"))
        {
            Play();
        }

        GUI.matrix = old;
    }

    // ========================================
    // 入力
    // ========================================

    private bool DecideKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;

        if (kb != null &&
            (kb.enterKey.wasPressedThisFrame ||
             kb.numpadEnterKey.wasPressedThisFrame ||
             kb.spaceKey.wasPressedThisFrame ||
             kb.zKey.wasPressedThisFrame))
        {
            return true;
        }

        foreach (var pad in Gamepad.all)
        {
            if (pad.buttonEast.wasPressedThisFrame)
                return true;
        }

        return false;
#else
        return Input.GetKeyDown(KeyCode.Return) ||
               Input.GetKeyDown(KeyCode.Space) ||
               Input.GetKeyDown(KeyCode.Z) ||
               Input.GetKeyDown(KeyCode.JoystickButton1);
#endif
    }

    private bool MouseClicked(out Vector2 pos)
    {
#if ENABLE_INPUT_SYSTEM
        var mouse = Mouse.current;

        if (mouse == null)
        {
            pos = new Vector2(-9999f, -9999f);

            return false;
        }

        pos = mouse.position.ReadValue();

        return mouse.leftButton.wasPressedThisFrame &&
               !OverTestButton(pos);
#else
        pos = Input.mousePosition;

        return Input.GetMouseButtonDown(0) &&
               !OverTestButton(pos);
#endif
    }

    private bool NextButtonVisible()
    {
        return showNextButton &&
               nextGroup &&
               nextGroup.alpha > 0.5f;
    }

    private bool IsOverNextButton(Vector2 screenPos)
    {
        if (!nextBar)
            return false;

        var c = nextBar.GetComponentInParent<Canvas>();

        Camera cam = null;

        if (c)
        {
            c = c.rootCanvas;

            if (c.renderMode != RenderMode.ScreenSpaceOverlay)
                cam = c.worldCamera;
        }

        return RectTransformUtility.RectangleContainsScreenPoint(
            nextBar,
            screenPos,
            cam);
    }

    private bool OverTestButton(Vector2 screenPos)
    {
        if (!showTestButton)
            return false;

        float s = testButtonScale;

        float x = screenPos.x;
        float y = Screen.height - screenPos.y;

        return x >= 10f * s &&
               x <= 190f * s &&
               y >= 60f * s &&
               y <= 100f * s;
    }

    // ========================================
    // アニメーション
    // ========================================

    private static float P(
        float time,
        float start,
        float dur)
    {
        return Mathf.Clamp01(
            (time - start) / Mathf.Max(0.01f, dur));
    }

    private static float EaseOutCubic(float k)
    {
        k = Mathf.Clamp01(k);

        float u = 1f - k;

        return 1f - u * u * u;
    }

    private void Pose()
    {
        float kd = EaseOutCubic(P(t, 0f, dimTime));

        dim.color = new Color(
            dimColor.r,
            dimColor.g,
            dimColor.b,
            dimColor.a * kd);

        if (stageBgImage && stageBgImage.enabled)
        {
            stageBgImage.color = new Color(
                stageBackgroundColor.r,
                stageBackgroundColor.g,
                stageBackgroundColor.b,
                stageBackgroundColor.a * kd);
        }

        if (smokeImage)
        {
            smokeImage.color = new Color(
                smokeColor.r,
                smokeColor.g,
                smokeColor.b,
                smokeColor.a *
                EaseOutCubic(
                    P(t, characterStart - 0.1f, characterTime)));
        }

        // 帯と線
        float kb =
            EaseOutCubic(P(t, bandStart, bandTime));

        bandImage.rectTransform.localScale =
            new Vector3(1f, kb, 1f);

        bandImage.color = new Color(
            bandColor.r,
            bandColor.g,
            bandColor.b,
            bandColor.a * kb);

        float kl =
            EaseOutCubic(P(t, bandStart, bandTime * 1.4f));

        foreach (var l in new[] { lineTop, lineBottom })
        {
            l.rectTransform.sizeDelta =
                new Vector2(lineLength * kl, lineThickness);

            l.color = new Color(
                lineColor.r,
                lineColor.g,
                lineColor.b,
                lineColor.a * Mathf.Clamp01(kl * 2f));
        }

        foreach (var o in ornaments)
        {
            o.color = new Color(
                lineColor.r,
                lineColor.g,
                lineColor.b,
                lineColor.a *
                P(t, bandStart + bandTime, 0.2f));
        }

        // 魔法陣
        if (emblemOuter)
        {
            float ke = P(t, emblemStart, emblemTime);

            float s =
                Mathf.Lerp(1.4f, 1f, EaseOutCubic(ke));

            var c = new Color(
                emblemColor.r,
                emblemColor.g,
                emblemColor.b,
                emblemColor.a * ke);

            emblemOuter.color = c;

            emblemOuter.rectTransform.localScale =
                Vector3.one * s;

            emblemOuter.rectTransform.localRotation =
                Quaternion.Euler(0f, 0f, emblemAngle);

            if (emblemInner)
            {
                emblemInner.color = c;

                emblemInner.rectTransform.localScale =
                    Vector3.one * s;

                emblemInner.rectTransform.localRotation =
                    Quaternion.Euler(
                        0f,
                        0f,
                        -emblemAngle * 1.6f);
            }
        }

        // タイトル
        float kt = P(t, titleStart, titleTime);

        float et = EaseOutCubic(kt);

        titleText.rectTransform.anchoredPosition =
            titlePosition +
            new Vector2(
                Mathf.Lerp(-titleSlide, 0f, et),
                0f);

        titleText.rectTransform.localScale =
            Vector3.one * Mathf.Lerp(1.15f, 1f, et);

        titleText.alpha = kt;

        if (flashText)
        {
            float kf =
                P(t, titleStart + titleTime * 0.7f, 0.5f);

            bool on =
                titleFlash && kf > 0f && kf < 1f;

            flashText.gameObject.SetActive(on);

            if (on)
            {
                flashText.rectTransform.localScale =
                    Vector3.one *
                    Mathf.Lerp(1f, 1.3f, EaseOutCubic(kf));

                flashText.alpha = 0.8f * (1f - kf);
            }
        }

        // キャラクター
        if (characterImage.enabled)
        {
            float kc =
                P(t, characterStart, characterTime);

            var rt = characterImage.rectTransform;

            rt.anchoredPosition =
                characterPosition +
                new Vector2(
                    Mathf.Lerp(
                        -characterSlide,
                        0f,
                        EaseOutCubic(kc)),
                    0f);

            var cc = characterImage.color;

            cc.a = kc;

            characterImage.color = cc;
        }

        // 項目
        for (int i = 0; i < rowUis.Count; i++)
        {
            var r = rowUis[i];

            float kr =
                P(t, rowsStart + i * rowStagger, rowTime);

            float er = EaseOutCubic(kr);

            r.group.alpha = kr;

            r.rt.anchoredPosition =
                RowPosition(i) +
                new Vector2(
                    Mathf.Lerp(rowSlide, 0f, er),
                    0f);

            r.line.fillAmount =
                EaseOutCubic(
                    P(
                        t,
                        rowsStart + i * rowStagger,
                        rowTime * 1.5f));
        }

        PoseNextButton();
    }

    private void PoseNextButton()
    {
        if (!nextBar)
            return;

        float k =
            showNextButton
                ? EaseOutCubic(
                    P(t, introEnd + nextButtonDelay, 0.25f))
                : 0f;

        nextGroup.alpha = k;

        nextBar.anchoredPosition = new Vector2(
            -uiBarMargin.x,
            uiBarMargin.y + Mathf.Lerp(-12f, 0f, k));
    }

    private Vector2 RowPosition(int i)
    {
        return rowsPosition +
               new Vector2(0f, -rowSpacing * i);
    }

    private void UpdateSparkles(float dt)
    {
        bool active =
            sparkles &&
            t >= sparkleStart &&
            closeTimer < 0f;

        foreach (var s in sparkleUis)
        {
            if (s.life <= 0f || s.age >= s.life)
            {
                if (!active)
                {
                    s.image.enabled = false;

                    continue;
                }

                if (UnityEngine.Random.value > 0.08f)
                {
                    s.image.enabled = false;
                    s.life = 0f;

                    continue;
                }

                s.age = 0f;

                s.life =
                    UnityEngine.Random.Range(0.5f, 1.2f);

                s.size =
                    UnityEngine.Random.Range(
                        sparkleSizeRange.x,
                        sparkleSizeRange.y);

                s.spin =
                    UnityEngine.Random.Range(-40f, 40f);

                s.rt.anchoredPosition =
                    titlePosition +
                    new Vector2(
                        UnityEngine.Random.Range(-0.5f, 0.5f)
                        * sparkleArea.x,

                        UnityEngine.Random.Range(-0.5f, 0.5f)
                        * sparkleArea.y);

                s.rt.localRotation = Quaternion.identity;

                s.image.enabled = true;
            }

            s.age += dt;

            float k = Mathf.Clamp01(s.age / s.life);

            float a = Mathf.Sin(k * Mathf.PI);

            s.rt.sizeDelta =
                Vector2.one *
                s.size *
                Mathf.Lerp(0.4f, 1f, a);

            s.rt.localRotation =
                Quaternion.Euler(0f, 0f, s.spin * s.age);

            s.image.color = new Color(
                sparkleColor.r,
                sparkleColor.g,
                sparkleColor.b,
                sparkleColor.a * a);
        }
    }

    // ========================================
    // 表示設定
    // ========================================

    private void Apply()
    {
        introEnd = Mathf.Max(
            dimTime,
            bandStart + bandTime * 1.4f,
            emblemStart + emblemTime,
            titleStart + titleTime + 0.5f,
            characterStart + characterTime,
            rowsStart +
            Mathf.Max(0, rows.Count - 1) * rowStagger +
            rowTime * 1.5f);

        if (smokeImage)
        {
            smokeImage.gameObject.SetActive(smoke);

            smokeImage.rectTransform.anchoredPosition =
                characterPosition + new Vector2(60f, -40f);
        }

        bandImage.rectTransform.anchoredPosition =
            titlePosition;

        bandImage.rectTransform.sizeDelta =
            new Vector2(2400f, bandHeight);

        lineTop.rectTransform.anchoredPosition =
            titlePosition +
            new Vector2(0f, bandHeight * 0.5f);

        lineBottom.rectTransform.anchoredPosition =
            titlePosition -
            new Vector2(0f, bandHeight * 0.5f);

        float ox = lineLength * 0.36f;

        var orn = new[]
        {
            new Vector2(-ox, 1f),
            new Vector2(ox, 1f),
            new Vector2(-ox, -1f),
            new Vector2(ox, -1f)
        };

        for (int i = 0; i < ornaments.Count; i++)
        {
            ornaments[i].gameObject.SetActive(lineOrnaments);

            ornaments[i].rectTransform.anchoredPosition =
                titlePosition +
                new Vector2(
                    orn[i].x,
                    orn[i].y * bandHeight * 0.5f);
        }

        emblemOuter.gameObject.SetActive(emblem);

        emblemInner.gameObject.SetActive(
            emblem && !emblemSprite);

        emblemOuter.sprite =
            emblemSprite ? emblemSprite : autoEmblemOuter;

        emblemOuter.rectTransform.anchoredPosition =
            emblemInner.rectTransform.anchoredPosition =
                titlePosition;

        emblemOuter.rectTransform.sizeDelta =
            Vector2.one * emblemSize;

        emblemInner.rectTransform.sizeDelta =
            Vector2.one * emblemSize * 0.62f;

        foreach (var tt in new[] { titleText, flashText })
        {
            if (titleFont)
                tt.font = titleFont;

            tt.text = title;
            tt.fontSize = titleSize;

            tt.fontStyle =
                (titleBold ? FontStyles.Bold : FontStyles.Normal) |
                (titleItalic ? FontStyles.Italic : FontStyles.Normal);

            tt.rectTransform.anchoredPosition =
                titlePosition;
        }

        titleText.color = titleColor;

        flashText.color = Color.white;

        ApplyTitleGlow();

        while (sparkleUis.Count < sparkleCount)
        {
            var img = NewImage(
                "Sparkle",
                root,
                Vector2.zero,
                Vector2.one * 40f,
                null,
                Color.clear);

            img.rectTransform.SetSiblingIndex(
                titleText.rectTransform.GetSiblingIndex() + 1);

            sparkleUis.Add(new Sparkle
            {
                rt = img.rectTransform,
                image = img
            });
        }

        for (int i = 0; i < sparkleUis.Count; i++)
        {
            sparkleUis[i].image.sprite =
                sparkleSprite ? sparkleSprite : autoSparkleSprite;

            sparkleUis[i].rt.gameObject.SetActive(
                i < sparkleCount);
        }

        ApplyCharacter();
        ApplyRows();
        ApplyNextButton();
    }

    private void ApplyNextButton()
    {
        nextBar.gameObject.SetActive(showNextButton);

        nextBar.sizeDelta =
            new Vector2(uiItemWidth + 16f, uiBarHeight);

        nextBarImage.color = uiBarColor;

        float bs = uiBarHeight - 22f;

        var b = nextBadge.rectTransform;

        b.anchoredPosition =
            new Vector2(
                8f + uiBarHeight * 0.5f - 4f,
                0f);

        b.sizeDelta = new Vector2(bs, bs);

        nextBadge.sprite =
            nextButtonIcon ? nextButtonIcon : circleSprite;

        nextBadge.color =
            nextButtonIcon ? Color.white : uiBadgeColor;

        nextKeyText.gameObject.SetActive(!nextButtonIcon);

        nextKeyText.text = "<b>B</b>";

        nextKeyText.fontSize = bs * 0.42f;

        nextKeyText.color = uiBadgeTextColor;

        // 中間マップは「次へ」と表示
        nextLabelText.text =
            string.IsNullOrEmpty(GetNextBattleStageId())
                ? nextLabel
                : "次へ";

        nextLabelText.fontSize = uiTextSize;

        nextLabelText.color = uiTextColor;

        nextLabelText.rectTransform.offsetMin =
            new Vector2(8f + uiBarHeight + 2f, 0f);

        nextLabelText.rectTransform.offsetMax =
            new Vector2(-6f, 0f);

        foreach (var tx in new[] { nextKeyText, nextLabelText })
        {
            if (textFont)
                tx.font = textFont;
        }
    }

    private void ApplyTitleGlow()
    {
        var m = titleText.fontMaterial;

        if (titleGlow)
        {
            m.EnableKeyword("UNDERLAY_ON");

            m.SetColor("_UnderlayColor", titleGlowColor);

            m.SetFloat("_UnderlayOffsetX", 0f);
            m.SetFloat("_UnderlayOffsetY", 0f);
            m.SetFloat("_UnderlayDilate", 0.5f);
            m.SetFloat("_UnderlaySoftness", 0.8f);
        }
        else
        {
            m.DisableKeyword("UNDERLAY_ON");
        }
    }

    private void ApplyCharacter()
    {
        characterImage.enabled = character;

        if (!character)
            return;

        characterImage.sprite = character;

        float aspect =
            character.rect.height > 0f
                ? character.rect.width / character.rect.height
                : 1f;

        characterImage.rectTransform.sizeDelta =
            new Vector2(
                characterHeight * aspect,
                characterHeight);

        characterImage.rectTransform.localScale =
            new Vector3(
                characterFlipX != characterFlipAuto ? -1f : 1f,
                1f,
                1f);

        characterImage.color = Color.white;
    }

    private void ApplyRows()
    {
        while (rowUis.Count < rows.Count)
        {
            rowUis.Add(NewRow());
        }

        for (int i = 0; i < rowUis.Count; i++)
        {
            var r = rowUis[i];

            bool use = i < rows.Count;

            r.rt.gameObject.SetActive(use);

            if (!use)
                continue;

            r.rt.sizeDelta =
                new Vector2(rowWidth, rowTextSize * 1.6f);

            r.label.text = rows[i].label;
            r.value.text = rows[i].value;

            foreach (var tx in new[] { r.label, r.value })
            {
                if (textFont)
                    tx.font = textFont;

                tx.fontSize = rowTextSize;
            }

            r.label.color = labelColor;
            r.value.color = valueColor;
            r.bullet.color = bulletColor;
            r.line.color = rowLineColor;

            float h = rowTextSize * 1.6f;

            r.bullet.rectTransform.anchoredPosition =
                new Vector2(rowTextSize * 0.4f, 0f);

            r.bullet.rectTransform.sizeDelta =
                Vector2.one * rowTextSize * 0.8f;

            r.label.rectTransform.anchoredPosition =
                new Vector2(rowTextSize * 0.95f, 0f);

            r.label.rectTransform.sizeDelta =
                new Vector2(valueX - rowTextSize, h);

            r.value.rectTransform.anchoredPosition =
                new Vector2(valueX, 0f);

            r.value.rectTransform.sizeDelta =
                new Vector2(
                    Mathf.Max(100f, (rowWidth - valueX) * 2f),
                    h);

            r.line.rectTransform.anchoredPosition =
                new Vector2(0f, -h * 0.5f - 6f);

            r.line.rectTransform.sizeDelta =
                new Vector2(rowWidth, 3f);
        }
    }

    // ========================================
    // UI生成
    // ========================================

    private void Build()
    {
        if (root)
            return;

        lineSprite = MakeLineSprite();
        bandSprite = MakeBandSprite();
        smokeSprite = MakeSmokeSprite();
        diamondSprite = MakeDiamondSprite();
        bulletSprite = MakeStarSprite(8, 64, 0.18f);
        autoSparkleSprite = MakeStarSprite(4, 64, 0.08f);
        autoEmblemOuter = MakeEmblemSprite(512, false);
        autoEmblemInner = MakeEmblemSprite(256, true);

        Transform parent;

        if (buildInto)
        {
            parent = buildInto;
        }
        else
        {
            var cgo = new GameObject(
                "StageClearCanvas",
                typeof(RectTransform));

            cgo.transform.SetParent(transform, false);

            canvas = cgo.AddComponent<Canvas>();

            canvas.renderMode =
                RenderMode.ScreenSpaceOverlay;

            canvas.sortingOrder = sortingOrder;

            var scaler = cgo.AddComponent<CanvasScaler>();

            scaler.uiScaleMode =
                CanvasScaler.ScaleMode.ScaleWithScreenSize;

            scaler.referenceResolution =
                new Vector2(1920f, 1080f);

            scaler.matchWidthOrHeight = 0.5f;

            parent = cgo.transform;
        }

        var go = new GameObject(
            "StageClear",
            typeof(RectTransform));

        root = (RectTransform)go.transform;

        root.SetParent(parent, false);

        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;

        rootGroup = go.AddComponent<CanvasGroup>();

        rootGroup.blocksRaycasts = false;
        rootGroup.interactable = false;

        // そのステージの場所の絵（一番後ろ。画面いっぱいに、縦横比はそのまま）
        stageBgImage = NewImage(
            "StageBackground", root,
            Vector2.zero, Vector2.zero,
            null, Color.clear);

        stageBgImage.rectTransform.anchorMin =
            stageBgImage.rectTransform.anchorMax =
            new Vector2(0.5f, 0.5f);

        stageBgFitter =
            stageBgImage.gameObject.AddComponent<AspectRatioFitter>();

        stageBgFitter.aspectMode =
            AspectRatioFitter.AspectMode.EnvelopeParent;

        stageBgImage.enabled = false;

        dim = NewImage(
            "Dim", root,
            Vector2.zero, Vector2.zero,
            null, Color.clear);

        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.sizeDelta = Vector2.zero;

        smokeImage = NewImage(
            "Smoke", root,
            characterPosition + new Vector2(60f, -40f),
            new Vector2(1100f, 600f),
            smokeSprite, Color.clear);

        bandImage = NewImage(
            "Band", root,
            Vector2.zero, Vector2.zero,
            bandSprite, Color.clear);

        emblemOuter = NewImage(
            "Emblem", root,
            Vector2.zero, Vector2.zero,
            null, Color.clear);

        emblemInner = NewImage(
            "EmblemInner", root,
            Vector2.zero, Vector2.zero,
            autoEmblemInner, Color.clear);

        lineTop = NewImage(
            "LineTop", root,
            Vector2.zero, Vector2.zero,
            lineSprite, Color.clear);

        lineBottom = NewImage(
            "LineBottom", root,
            Vector2.zero, Vector2.zero,
            lineSprite, Color.clear);

        for (int i = 0; i < 4; i++)
        {
            ornaments.Add(
                NewImage(
                    "Ornament", root,
                    Vector2.zero,
                    new Vector2(22f, 22f),
                    diamondSprite,
                    Color.clear));
        }

        flashText = NewText(
            "TitleFlash",
            root,
            new Vector2(1600f, 260f),
            TextAlignmentOptions.Center);

        titleText = NewText(
            "Title",
            root,
            new Vector2(1600f, 260f),
            TextAlignmentOptions.Center);

        characterImage = NewImage(
            "Character", root,
            Vector2.zero, Vector2.zero,
            null, Color.white);

        characterImage.preserveAspect = true;

        circleSprite = MakeCircleSprite();
        roundSprite = MakeRoundRectSprite();

        nextBarImage = NewImage(
            "CloseButton", root,
            Vector2.zero, Vector2.zero,
            roundSprite, Color.clear);

        nextBarImage.type = Image.Type.Sliced;

        nextBar = nextBarImage.rectTransform;

        nextBar.anchorMin =
            nextBar.anchorMax =
                new Vector2(1f, 0f);

        nextBar.pivot = new Vector2(1f, 0f);

        nextGroup =
            nextBar.gameObject.AddComponent<CanvasGroup>();

        nextGroup.alpha = 0f;

        nextBadge = NewImage(
            "Badge", nextBar,
            Vector2.zero, Vector2.zero,
            null, Color.white);

        nextBadge.preserveAspect = true;

        var br = nextBadge.rectTransform;

        br.anchorMin =
            br.anchorMax =
                new Vector2(0f, 0.5f);

        br.pivot = new Vector2(0.5f, 0.5f);

        nextKeyText = NewText(
            "Key",
            br,
            Vector2.zero,
            TextAlignmentOptions.Center);

        var kr = nextKeyText.rectTransform;

        kr.anchorMin = Vector2.zero;
        kr.anchorMax = Vector2.one;
        kr.offsetMin = kr.offsetMax = Vector2.zero;

        nextLabelText = NewText(
            "Label",
            nextBar,
            Vector2.zero,
            TextAlignmentOptions.MidlineLeft);

        var lr = nextLabelText.rectTransform;

        lr.anchorMin = Vector2.zero;
        lr.anchorMax = Vector2.one;
    }

    private Row NewRow()
    {
        var rt = NewRect(
            "Row", root,
            Vector2.zero, Vector2.zero);

        rt.pivot = new Vector2(0f, 0.5f);

        var r = new Row
        {
            rt = rt,
            group = rt.gameObject.AddComponent<CanvasGroup>()
        };

        r.bullet = NewImage(
            "Bullet", rt,
            Vector2.zero, Vector2.zero,
            bulletSprite, Color.white);

        r.label = NewText(
            "Label", rt,
            Vector2.zero,
            TextAlignmentOptions.Left);

        r.value = NewText(
            "Value", rt,
            Vector2.zero,
            TextAlignmentOptions.Center);

        r.line = NewImage(
            "Line", rt,
            Vector2.zero, Vector2.zero,
            lineSprite, Color.white);

        r.line.type = Image.Type.Filled;

        r.line.fillMethod = Image.FillMethod.Horizontal;

        r.line.fillOrigin = 0;

        foreach (var c in new RectTransform[]
        {
            r.bullet.rectTransform,
            r.label.rectTransform,
            r.line.rectTransform
        })
        {
            c.anchorMin =
                c.anchorMax =
                    new Vector2(0f, 0.5f);

            c.pivot = new Vector2(
                c == r.bullet.rectTransform ? 0.5f : 0f,
                0.5f);
        }

        r.value.rectTransform.anchorMin =
            r.value.rectTransform.anchorMax =
                new Vector2(0f, 0.5f);

        r.value.rectTransform.pivot =
            new Vector2(0.5f, 0.5f);

        return r;
    }

    private static RectTransform NewRect(
        string n,
        Transform parent,
        Vector2 pos,
        Vector2 size)
    {
        var go = new GameObject(
            n, typeof(RectTransform));

        var rt = (RectTransform)go.transform;

        rt.SetParent(parent, false);

        rt.anchorMin =
            rt.anchorMax =
            rt.pivot =
                new Vector2(0.5f, 0.5f);

        rt.anchoredPosition = pos;

        rt.sizeDelta = size;

        return rt;
    }

    private static Image NewImage(
        string n,
        Transform parent,
        Vector2 pos,
        Vector2 size,
        Sprite sprite,
        Color color)
    {
        var img = NewRect(
            n, parent, pos, size)
            .gameObject.AddComponent<Image>();

        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;

        return img;
    }

    private TextMeshProUGUI NewText(
        string n,
        Transform parent,
        Vector2 size,
        TextAlignmentOptions align)
    {
        var tx = NewRect(
            n, parent, Vector2.zero, size)
            .gameObject.AddComponent<TextMeshProUGUI>();

        tx.alignment = align;

        tx.textWrappingMode = TextWrappingModes.NoWrap;

        tx.overflowMode = TextOverflowModes.Overflow;

        tx.raycastTarget = false;

        return tx;
    }

    // ========================================
    // 画像の自動生成
    // ========================================

    private static Texture2D NewTex(int w, int h)
    {
        return new Texture2D(
            w, h, TextureFormat.RGBA32, false)
        {
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear
        };
    }

    private static Sprite ToSprite(
        Texture2D tex,
        Color32[] px)
    {
        tex.SetPixels32(px);
        tex.Apply();

        return Sprite.Create(
            tex,
            new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f));
    }

    private static Color32 White(float a)
    {
        return new Color32(
            255, 255, 255,
            (byte)(Mathf.Clamp01(a) * 255f));
    }

    private static Sprite MakeLineSprite()
    {
        const int w = 256;
        const int h = 8;

        var tex = NewTex(w, h);
        var px = new Color32[w * h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1);

                float ends =
                    Mathf.Clamp01(
                        Mathf.Min(u, 1f - u) / 0.25f);

                float v =
                    Mathf.Abs(
                        (y + 0.5f) / h - 0.5f) * 2f;

                px[y * w + x] =
                    White(
                        ends *
                        Mathf.Clamp01(1.4f - v * 1.4f));
            }
        }

        return ToSprite(tex, px);
    }

    private static Sprite MakeBandSprite()
    {
        const int w = 128;
        const int h = 64;

        var tex = NewTex(w, h);
        var px = new Color32[w * h];

        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float u = x / (float)(w - 1);
                float v = y / (float)(h - 1);

                float sides =
                    Mathf.Clamp01(
                        Mathf.Min(u, 1f - u) / 0.2f);

                float edge =
                    Mathf.Clamp01(
                        Mathf.Min(v, 1f - v) / 0.12f);

                px[y * w + x] =
                    White(sides * edge);
            }
        }

        return ToSprite(tex, px);
    }

    private static Sprite MakeSmokeSprite()
    {
        const int s = 128;

        var tex = NewTex(s, s);

        var px = new Color32[s * s];

        var rnd = new System.Random(3);

        var blobs = new Vector3[7];

        for (int i = 0; i < blobs.Length; i++)
        {
            blobs[i] = new Vector3(
                (float)rnd.NextDouble() * 0.6f + 0.2f,
                (float)rnd.NextDouble() * 0.5f + 0.25f,
                (float)rnd.NextDouble() * 0.15f + 0.15f);
        }

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float u = x / (float)(s - 1);
                float v = y / (float)(s - 1);

                float a = 0f;

                foreach (var b in blobs)
                {
                    float dx = u - b.x;
                    float dy = v - b.y;

                    a += Mathf.Exp(
                        -(dx * dx + dy * dy) /
                        (b.z * b.z));
                }

                px[y * s + x] =
                    White(Mathf.Clamp01(a * 0.5f));
            }
        }

        return ToSprite(tex, px);
    }

    private static Sprite MakeRoundRectSprite()
    {
        const int s = 64;
        const int r = 16;

        var tex = NewTex(s, s);

        var px = new Color32[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float cx =
                    Mathf.Clamp(x + 0.5f, r, s - r);

                float cy =
                    Mathf.Clamp(y + 0.5f, r, s - r);

                float dx = x + 0.5f - cx;
                float dy = y + 0.5f - cy;

                px[y * s + x] =
                    White(
                        r -
                        Mathf.Sqrt(dx * dx + dy * dy) +
                        0.5f);
            }
        }

        tex.SetPixels32(px);
        tex.Apply();

        return Sprite.Create(
            tex,
            new Rect(0, 0, s, s),
            new Vector2(0.5f, 0.5f),
            100f,
            0,
            SpriteMeshType.FullRect,
            new Vector4(r, r, r, r));
    }

    private static Sprite MakeCircleSprite()
    {
        const int s = 64;

        var tex = NewTex(s, s);
        var px = new Color32[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float dx = x + 0.5f - s * 0.5f;
                float dy = y + 0.5f - s * 0.5f;

                px[y * s + x] =
                    White(
                        s * 0.5f -
                        Mathf.Sqrt(dx * dx + dy * dy));
            }
        }

        return ToSprite(tex, px);
    }

    private static Sprite MakeDiamondSprite()
    {
        const int s = 32;

        var tex = NewTex(s, s);
        var px = new Color32[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float d =
                    Mathf.Abs(x + 0.5f - s * 0.5f) +
                    Mathf.Abs(y + 0.5f - s * 0.5f);

                px[y * s + x] =
                    White(s * 0.5f - d);
            }
        }

        return ToSprite(tex, px);
    }

    private static Sprite MakeStarSprite(
        int points,
        int s,
        float core)
    {
        var tex = NewTex(s, s);

        var px = new Color32[s * s];

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f) / s * 2f - 1f;
                float dy = (y + 0.5f) / s * 2f - 1f;

                float r =
                    Mathf.Sqrt(dx * dx + dy * dy);

                float ang = Mathf.Atan2(dy, dx);

                float spike =
                    Mathf.Pow(
                        Mathf.Abs(
                            Mathf.Cos(ang * points * 0.5f)),
                        6f);

                float limit =
                    Mathf.Lerp(0.18f, 1f, spike);

                float a =
                    Mathf.Clamp01(
                        (limit - r) * s * 0.25f);

                a = Mathf.Max(
                    a,
                    Mathf.Exp(-r * r / (core * core)));

                px[y * s + x] = White(a);
            }
        }

        return ToSprite(tex, px);
    }

    private static Sprite MakeEmblemSprite(
        int s,
        bool inner)
    {
        var tex = NewTex(s, s);

        var px = new Color32[s * s];

        float pxSize = 2f / s;

        for (int y = 0; y < s; y++)
        {
            for (int x = 0; x < s; x++)
            {
                float dx = (x + 0.5f) / s * 2f - 1f;
                float dy = (y + 0.5f) / s * 2f - 1f;

                float r =
                    Mathf.Sqrt(dx * dx + dy * dy);

                float ang =
                    Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;

                float a = 0f;

                if (!inner)
                {
                    a = Mathf.Max(
                        a, Ring(r, 0.97f, 0.012f, pxSize));

                    a = Mathf.Max(
                        a, Ring(r, 0.90f, 0.006f, pxSize));

                    a = Mathf.Max(
                        a,
                        Ring(r, 0.80f, 0.004f, pxSize) * 0.8f);

                    if (r > 0.905f && r < 0.965f)
                    {
                        float m = Mathf.Repeat(ang, 5f);

                        float d =
                            Mathf.Min(m, 5f - m) *
                            Mathf.Deg2Rad * r;

                        a = Mathf.Max(
                            a,
                            Mathf.Clamp01(
                                1f - (d - 0.004f) / pxSize)
                            * 0.9f);
                    }

                    {
                        float m = Mathf.Repeat(ang, 15f);

                        float da =
                            Mathf.Min(m, 15f - m) *
                            Mathf.Deg2Rad * 0.85f;

                        float dr = r - 0.85f;

                        float d =
                            Mathf.Sqrt(da * da + dr * dr);

                        a = Mathf.Max(
                            a,
                            Mathf.Clamp01(
                                1f - (d - 0.012f) / pxSize));
                    }

                    a = Mathf.Max(
                        a,
                        Square(dx, dy, 0.56f, 0f, pxSize)
                        * 0.85f);

                    a = Mathf.Max(
                        a,
                        Square(dx, dy, 0.56f, 45f, pxSize)
                        * 0.85f);
                }
                else
                {
                    a = Mathf.Max(
                        a, Ring(r, 0.95f, 0.02f, pxSize));

                    a = Mathf.Max(
                        a, Ring(r, 0.75f, 0.012f, pxSize));

                    if (r > 0.3f && r < 0.75f)
                    {
                        float m = Mathf.Repeat(ang, 30f);

                        float d =
                            Mathf.Min(m, 30f - m) *
                            Mathf.Deg2Rad * r;

                        a = Mathf.Max(
                            a,
                            Mathf.Clamp01(
                                1f - (d - 0.006f) / pxSize)
                            * 0.7f);
                    }

                    a = Mathf.Max(
                        a, Ring(r, 0.3f, 0.012f, pxSize));
                }

                px[y * s + x] =
                    White(
                        a * Mathf.Lerp(1f, 0.75f, r));
            }
        }

        return ToSprite(tex, px);
    }

    private static float Ring(
        float r,
        float radius,
        float halfWidth,
        float aa)
    {
        float d =
            Mathf.Abs(r - radius) - halfWidth;

        return Mathf.Clamp01(1f - d / aa);
    }

    private static float Square(
        float x,
        float y,
        float size,
        float angle,
        float aa)
    {
        float rad = angle * Mathf.Deg2Rad;

        float c = Mathf.Cos(rad);
        float s = Mathf.Sin(rad);

        float rx = x * c + y * s;
        float ry = -x * s + y * c;

        float d =
            Mathf.Abs(
                Mathf.Max(
                    Mathf.Abs(rx),
                    Mathf.Abs(ry)) - size)
            - 0.004f;

        return Mathf.Clamp01(1f - d / aa);
    }
}