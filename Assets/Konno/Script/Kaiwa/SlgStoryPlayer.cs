using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Conversation
{
    /// <summary>
    /// 「SLG_ストーリー会話テキスト」の CSV（IntroText / AfterText）を、会話パートで流す。
    ///   PlayIntro(1) … ステージ1の前の会話
    ///   PlayAfter(1) … ステージ1のクリア後の会話
    /// 立ち絵（2D_ilust_ID）は 左・真ん中・右 に出し、リアクション（Reaction_ID）は頭の上の記号にする。
    /// ConversationPlayer と同じシーンに置いて使う。
    /// </summary>
    public class SlgStoryPlayer : MonoBehaviour
    {
        [Header("つなぐもの")]
        [Tooltip("会話を流す ConversationPlayer（空なら自動で探す）")]
        public ConversationPlayer player;

        [Header("CSV（Excel で「CSV UTF-8」で保存したもの）")]
        [Tooltip("ステージ前の会話（IntroText_ID の表）")]
        public TextAsset introCsv;
        [Tooltip("クリア後の会話（AfterText_ID の表）")]
        public TextAsset afterCsv;
        [Tooltip("2Dイラスト一覧（2D01,クラン_通常 …）。空なら Intro / After の CSV の右側に貼ってある表を使う")]
        public TextAsset illustListCsv;
        [Tooltip("リアクション一覧（Rea1,！マーク …）。空なら Reaction Emotes の設定だけを使う")]
        public TextAsset reactionListCsv;

        [Header("立ち絵の位置（DisplayChara1, 2, 3）")]
        [Tooltip("left / center / right、または 0〜1 の数字（画面の左端が 0、右端が 1）")]
        public string[] slotPositions = { "left", "center", "right" };

        [Header("リアクション → 頭の上の記号")]
        public List<SlgReactionEmote> reactionEmotes = new List<SlgReactionEmote>
        {
            new SlgReactionEmote("Rea1", "!"),
            new SlgReactionEmote("Rea2", "?"),
            new SlgReactionEmote("Rea3", "♪"),
            new SlgReactionEmote("Rea4", "☆"),
            new SlgReactionEmote("Rea5", ""),   // 非表示
        };

        [Header("名前")]
        [Tooltip("この名前の行は、名前なしのナレーションにする（Chara_ID が空の行も）")]
        public List<string> narratorNames = new List<string> { "ログ", "ナレーション" };
        [Tooltip("CSV の名前と Database のキャラID が違う時だけ設定する（同じなら空でいい）")]
        public List<SlgNameAlias> nameAliases = new List<SlgNameAlias>();
        [Tooltip("本文の中の改行の印")]
        public List<string> newlineMarks = new List<string> { "/n", "n/" };

        [Header("本文に書かれた演出メモ")]
        [Tooltip("上から順に調べて、最初に当てはまったルールを使う。セリフにしたくない行（画面暗転・〇〇エフェクト など）はここで消す")]
        public List<SlgDirectionRule> directionRules = new List<SlgDirectionRule>
        {
            new SlgDirectionRule("画面暗転", SlgDirectionRule.MatchMode.Exact, "@fade out 0.5 | @fade in 0.5"),
            new SlgDirectionRule("目を覚ます", SlgDirectionRule.MatchMode.Exact, "@fade out 0 | @fade in 1.2"),
            new SlgDirectionRule("", SlgDirectionRule.MatchMode.Contains, "", "サウンド"),
            new SlgDirectionRule("エフェクト", SlgDirectionRule.MatchMode.Contains, ""),
            new SlgDirectionRule("地鳴り", SlgDirectionRule.MatchMode.Contains, ""),
            new SlgDirectionRule("出現", SlgDirectionRule.MatchMode.Contains, ""),
            new SlgDirectionRule("画面右端へ", SlgDirectionRule.MatchMode.Contains, ""),
            new SlgDirectionRule("敵ゾロゾロ", SlgDirectionRule.MatchMode.Exact, ""),
            new SlgDirectionRule("市街地へ", SlgDirectionRule.MatchMode.Exact, ""),
        };

        [Header("背景（Database の Backgrounds の名前）")]
        [Tooltip("CSV に背景の列が無いので、ステージごとの最初の背景と、場所の表示の行での切り替えをここで決める")]
        public bool useBackgrounds = true;
        [Tooltip("ステージごとの最初の背景")]
        public List<SlgStageBackground> stageBackgrounds = new List<SlgStageBackground>
        {
            new SlgStageBackground(1, "castle", "castle"),   // イカロス王国の城 / 宝物庫の後
            new SlgStageBackground(2, "forest", "town"),     // 旅の途中 → ブルーノ / 市街地の戦いの後
            new SlgStageBackground(3, "castle", "castle"),   // エスメラルダの関所（王都の門）
            new SlgStageBackground(4, "forest", "forest"),   // 森へ向かう道 / 森
            new SlgStageBackground(5, "town", "town"),       // 領主の街
            new SlgStageBackground(6, "town", "castle"),     // 帝国領内 / 帝国の城
            new SlgStageBackground(7, "forest", "forest"),   // 遺跡（遠くに遺跡が見える森の道）
        };
        [Tooltip("本文がこれと同じ行で背景を切り替える（～ と ~ と 〜 は同じ扱い）")]
        public List<SlgBackgroundRule> backgroundRules = new List<SlgBackgroundRule>
        {
            new SlgBackgroundRule("～城内～", "castle"),
            new SlgBackgroundRule("～宝物庫にて～", "castle"),
            new SlgBackgroundRule("ブルーノ市街地", "town"),
            new SlgBackgroundRule("～闘技場～", "arena"),
            new SlgBackgroundRule("市街地へ", "town"),
            new SlgBackgroundRule("～○○の森～", "forest"),
            new SlgBackgroundRule("～帝国領内～", "town"),
            new SlgBackgroundRule("～エスメラルダ城～", "castle"),
            new SlgBackgroundRule("～森の川辺～", "forest"),
        };
        [Tooltip("背景を切り替える時のフェード時間（秒）")]
        public float backgroundFadeTime = 0.6f;

        [Header("BGM（Database の Bgms の名前）")]
        [Tooltip("会話中に BGM を流す")]
        public bool useBgm = true;
        [Tooltip("背景ごとの BGM。背景が切り替わると BGM も切り替わる（stop で止める）")]
        public List<SlgBackgroundBgm> backgroundBgms = new List<SlgBackgroundBgm>
        {
            new SlgBackgroundBgm("castle", "castle"),
            new SlgBackgroundBgm("town", "town"),
            new SlgBackgroundBgm("forest", "forest"),
            new SlgBackgroundBgm("arena", "arena"),
        };
        [Tooltip("ステージごとの最初の BGM。空なら最初の背景に合わせる（上の Background Bgms）")]
        public List<SlgStageBgm> stageBgms = new List<SlgStageBgm>
        {
            new SlgStageBgm(1), new SlgStageBgm(2), new SlgStageBgm(3), new SlgStageBgm(4),
            new SlgStageBgm(5), new SlgStageBgm(6), new SlgStageBgm(7),
        };
        [Tooltip("本文がこれと同じ行で BGM を切り替える（背景より優先。例：～翌日～ → stop）")]
        public List<SlgBgmRule> bgmRules = new List<SlgBgmRule>();
        [Tooltip("BGM を切り替える時のフェード時間（秒）")]
        public float bgmFadeTime = 1f;

        [Header("リアクションの SE（Database の Ses の名前）")]
        [Tooltip("リアクション（Rea1 など）が出た時に SE を鳴らす")]
        public bool useReactionSe = true;
        [Tooltip("リアクションの SE 全体の音量（1 = そのまま。0.5 で半分）。1つずつ変える時は下の Reaction Ses の Volume")]
        [Range(0f, 1f)] public float reactionSeVolume = 1f;
        [Tooltip("リアクションごとの SE。空なら鳴らさない")]
        public List<SlgReactionSe> reactionSes = new List<SlgReactionSe>
        {
            new SlgReactionSe("Rea1", "exclaim"),   // ！マーク
            new SlgReactionSe("Rea2", "question"),  // ？マーク
            new SlgReactionSe("Rea3", "cheer"),     // 快活マーク
            new SlgReactionSe("Rea4", "sparkle"),   // キラキラ
        };

        [Header("その他")]
        [Tooltip("会話の最初に、前の会話で出ていたキャラを全員消す")]
        public bool clearCharactersAtStart = true;
        [Tooltip("「～城内～」のように ～ で囲んだ本文は、話者が書いてあっても名前なしのナレーションにする")]
        public bool placeCardAsNarration = true;
        [Tooltip("DisplayChara が空欄でも、話者が画面にいなければ出す。空いている位置に出し、3人とも埋まっていたら一番長く話していないキャラと入れ替える（同じ位置に重ならない）")]
        public bool autoShowSpeakers = true;
        [Tooltip("変換した結果（会話スクリプト）をコンソールに出す。うまく出ない時の確認用")]
        public bool logScript = false;

        [Header("ゲーム開始時に自動で流す（ステージのシーンに置く時など）")]
        public bool playOnStart = false;
        public SlgStoryKind startKind = SlgStoryKind.Intro;
        public int startStageId = 1;

        [Header("確認用（画面左下にボタンを出す）")]
        [Tooltip("オンにすると画面左下に Stage < > / Intro / After の確認用ボタンを出す（ふだんはオフ）")]
        public bool showStoryTestButtons = false;
        [Tooltip("デバッグ画面（ほかの会話・途中のセリフへ飛ぶ）を開くキー。エディタと Development Build だけで使える")]
        public KeyCode debugPanelKey = KeyCode.F9;
        [HideInInspector] public bool showTestButtons = false; // 古い設定（使わない）
        public float testButtonScale = 1.5f;

        [Header("イベント")]
        [Tooltip("会話が終わった時")]
        public UnityEvent onFinished;

        /// <summary>会話を流している最中か</summary>
        public bool IsPlaying => player && player.IsPlaying;
        public ConversationPlayer Player => player;

        int testStage = 1;
        bool waitingEnd;
        bool restoreAutoShow = true;

        // =====================================================================
        // 公開API
        // =====================================================================

        /// <summary>ステージ前の会話を流す</summary>
        public bool PlayIntro(int stageId) => Play(SlgStoryKind.Intro, stageId);

        /// <summary>クリア後の会話を流す</summary>
        public bool PlayAfter(int stageId) => Play(SlgStoryKind.After, stageId);

        /// <summary>会話を流す。流せなかった時（CSV が無い・その Stage_ID が無い）は false</summary>
        public bool Play(SlgStoryKind kind, int stageId) => PlayFromLine(kind, stageId, 0);

        /// <summary>デバッグ用：lineIndex 番目（0 から）のセリフから会話を流す（前のセリフは一気に進める）</summary>
        public bool PlayFromLine(SlgStoryKind kind, int stageId, int lineIndex)
        {
            if (!player) player = FindAnyObjectByType<ConversationPlayer>(FindObjectsInactive.Include);
            if (!player) { Debug.LogWarning("[SlgStory] ConversationPlayer が見つかりません", this); return false; }

            string script = BuildScript(kind, stageId);
            if (string.IsNullOrEmpty(script)) return false;

            if (!player.gameObject.activeInHierarchy) player.gameObject.SetActive(true);
            if (!player.enabled) player.enabled = true;
            // 位置は CSV（とこちらの自動配置）で決めるので、ConversationPlayer の自動登場は会話中だけ止める
            // （止めないと、ConversationPlayer が別の位置に勝手に出して、同じ位置に重なることがある）
            if (!waitingEnd) restoreAutoShow = player.autoShowSpeakers;
            player.autoShowSpeakers = false;
            player.PlayFromLine(ConversationScript.Parse(script), lineIndex);
            waitingEnd = true;
            return true;
        }

        /// <summary>CSV から会話スクリプト（文字）を作る。セリフが無ければ null</summary>
        public string BuildScript(SlgStoryKind kind, int stageId)
        {
            var csv = kind == SlgStoryKind.Intro ? introCsv : afterCsv;
            string label = kind == SlgStoryKind.Intro ? "IntroText" : "AfterText";
            if (!csv) { Debug.LogWarning($"[SlgStory] {label} の CSV が入っていません", this); return null; }

            var conv = new SlgStoryConverter
            {
                slotPositions = slotPositions != null && slotPositions.Length >= 3 ? slotPositions : new[] { "left", "center", "right" },
                narratorNames = narratorNames,
                newlineMarks = newlineMarks,
                reactionEmotes = reactionEmotes,
                nameAliases = nameAliases,
                directionRules = directionRules,
                clearCharactersAtStart = clearCharactersAtStart,
                placeCardAsNarration = placeCardAsNarration,
                startBackground = useBackgrounds ? StartBackground(kind, stageId) : "",
                backgroundRules = useBackgrounds ? backgroundRules : null,
                backgroundFade = backgroundFadeTime,
                startBgm = useBgm ? StartBgm(kind, stageId) : "",
                backgroundBgms = useBgm ? backgroundBgms : null,
                bgmRules = useBgm ? bgmRules : null,
                bgmFade = bgmFadeTime,
                knownBgms = KnownBgms(),
                reactionSes = useReactionSe ? reactionSes : null,
                reactionSeVolume = reactionSeVolume,
                knownSes = KnownSes(),
                autoShowSpeakers = autoShowSpeakers,
                knownCharacters = KnownCharacters(),
                knownEmotes = KnownEmotes(),
            };

            // 2Dイラスト一覧（別の CSV が無ければ、会話の CSV の右側の表から読む）
            if (illustListCsv) conv.LoadIllustList(illustListCsv.text);
            else
            {
                if (introCsv) conv.LoadIllustList(introCsv.text);
                if (afterCsv) conv.LoadIllustList(afterCsv.text);
            }
            if (reactionListCsv) conv.LoadReactionList(reactionListCsv.text);
            else
            {
                if (introCsv) conv.LoadReactionList(introCsv.text);
                if (afterCsv) conv.LoadReactionList(afterCsv.text);
            }

            // CSVの表記揺れに対応。
            string normalizedCsv = csv.text
                .Replace(" IntroText_ID", "IntroText_ID")
                .Replace("AfterText＿ID", "AfterText_ID");

            var rows = conv.ParseStory(
                normalizedCsv,
                label
            );
            string script = conv.BuildScript(rows, stageId.ToString(), label);

            foreach (var w in conv.warnings) Debug.LogWarning("[SlgStory] " + w, this);
            if (logScript) Debug.Log($"[SlgStory] {label} Stage {stageId}\n{script}", this);

            bool hasLine = false;
            foreach (var line in script.Split('\n'))
                if (line.Length > 0 && !line.StartsWith("@")) { hasLine = true; break; }
            return hasLine ? script : null;
        }

        /// <summary>Database にいるキャラのID</summary>
        string StartBgm(SlgStoryKind kind, int stageId)
        {
            if (stageBgms == null) return "";
            foreach (var b in stageBgms)
                if (b != null && b.stageId == stageId)
                    return (kind == SlgStoryKind.Intro ? b.intro : b.after) ?? "";
            return "";
        }

        HashSet<string> KnownSes()
        {
            var set = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            if (player && player.database && player.database.ses != null)
                foreach (var e in player.database.ses)
                    if (e != null && e.clip && !string.IsNullOrEmpty(e.name)) set.Add(e.name.Trim());
            return set;
        }

        HashSet<string> KnownBgms()
        {
            var set = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            if (player && player.database && player.database.bgms != null)
                foreach (var b in player.database.bgms)
                    if (b != null && b.clip && !string.IsNullOrEmpty(b.name)) set.Add(b.name.Trim());
            return set;
        }

        string StartBackground(SlgStoryKind kind, int stageId)
        {
            if (stageBackgrounds == null) return "";
            foreach (var b in stageBackgrounds)
                if (b != null && b.stageId == stageId)
                    return (kind == SlgStoryKind.Intro ? b.intro : b.after) ?? "";
            return "";
        }

        HashSet<string> KnownEmotes()
        {
            var set = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            if (player && player.database && player.database.emotes != null)
                foreach (var e in player.database.emotes)
                    if (e != null && e.sprite && !string.IsNullOrEmpty(e.name)) set.Add(e.name.Trim());
            return set;
        }

        HashSet<string> KnownCharacters()
        {
            var set = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            if (player && player.database)
                foreach (var c in player.database.characters)
                    if (c != null && !string.IsNullOrEmpty(c.id)) set.Add(c.id.Trim());
            return set;
        }

        // =====================================================================
        // Unity
        // =====================================================================

        void Start()
        {
            testStage = Mathf.Max(1, startStageId);
            if (playOnStart) Play(startKind, startStageId);
        }

        void Update()
        {
            if (waitingEnd && player && !player.IsPlaying)
            {
                waitingEnd = false;
                player.autoShowSpeakers = restoreAutoShow;
                onFinished?.Invoke();
            }
        }

        // ---- デバッグ画面（ほかの会話を見る） ----
        bool debugPanel;
        SlgStoryKind debugKind = SlgStoryKind.After;
        int debugStage = 1;
        List<string> debugLines;
        SlgStoryKind debugLinesKind;
        int debugLinesStage = -1;
        Vector2 debugScroll;

        bool DebugAllowed => Application.isEditor || Debug.isDebugBuild;

        /// <summary>選んだ会話のセリフ一覧（「名前：最初の文字」）を作り直す</summary>
        void RefreshDebugLines()
        {
            debugLinesKind = debugKind;
            debugLinesStage = debugStage;
            debugLines = new List<string>();
            string script = BuildScript(debugKind, debugStage);
            if (string.IsNullOrEmpty(script)) return;
            var parsed = ConversationScript.Parse(script);
            foreach (var c in parsed.commands)
            {
                if (c.type != CommandType.Line) continue;
                string who = !string.IsNullOrEmpty(c.displayName) ? c.displayName : (string.IsNullOrEmpty(c.speaker) ? "（ナレーション）" : c.speaker);
                string text = (c.text ?? "").Replace("\n", " ");
                if (text.Length > 26) text = text.Substring(0, 26) + "…";
                debugLines.Add($"{debugLines.Count + 1,3}. {who}：{text}");
            }
        }

        void PlayDebug(int line)
        {
            PlayFromLine(debugKind, debugStage, Mathf.Max(0, line));
        }

        void OnGUI()
        {
            if (DebugAllowed && Event.current.type == EventType.KeyDown && Event.current.keyCode == debugPanelKey)
            {
                debugPanel = !debugPanel;
                Event.current.Use();
            }

            var old = GUI.matrix;
            float s = testButtonScale;
            GUI.matrix = Matrix4x4.Scale(new Vector3(s, s, 1f));

            if (showStoryTestButtons)
            {
                float y = Screen.height / s - 50f;
                if (GUI.Button(new Rect(10, y, 36, 40), "<")) testStage = Mathf.Max(1, testStage - 1);
                GUI.Box(new Rect(48, y, 90, 40), "Stage " + testStage);
                if (GUI.Button(new Rect(140, y, 36, 40), ">")) testStage++;
                if (GUI.Button(new Rect(182, y, 90, 40), "Intro")) PlayIntro(testStage);
                if (GUI.Button(new Rect(276, y, 90, 40), "After")) PlayAfter(testStage);
                if (DebugAllowed && GUI.Button(new Rect(370, y, 110, 40), debugPanel ? "一覧を閉じる" : "会話一覧"))
                {
                    debugPanel = !debugPanel;
                    debugStage = testStage;
                }
            }

            if (debugPanel && DebugAllowed) DrawDebugPanel(s);

            GUI.matrix = old;
        }

        void DrawDebugPanel(float s)
        {
            float w = 430f, h = Mathf.Min(560f, Screen.height / s - 70f);
            float x = Screen.width / s - w - 10f, y = 10f;
            GUI.Box(new Rect(x, y, w, h), "会話デバッグ（" + debugPanelKey + " で開閉）");
            float cy = y + 26f;

            // 戦闘前 / 戦闘後
            if (GUI.Toggle(new Rect(x + 10, cy, 100, 28), debugKind == SlgStoryKind.Intro, "戦闘前", "Button")) debugKind = SlgStoryKind.Intro;
            if (GUI.Toggle(new Rect(x + 114, cy, 100, 28), debugKind == SlgStoryKind.After, "戦闘後", "Button")) debugKind = SlgStoryKind.After;

            // ステージ
            if (GUI.Button(new Rect(x + 230, cy, 32, 28), "<")) debugStage = Mathf.Max(1, debugStage - 1);
            GUI.Label(new Rect(x + 266, cy + 4, 90, 24), "Stage " + debugStage);
            if (GUI.Button(new Rect(x + 340, cy, 32, 28), ">")) debugStage++;
            cy += 34f;

            if (debugLines == null || debugLinesKind != debugKind || debugLinesStage != debugStage) RefreshDebugLines();

            // 今のセリフの前後へ
            int cur = player ? player.CurrentLineIndex : -1;
            bool playingThis = player && player.IsPlaying && cur >= 0;
            if (GUI.Button(new Rect(x + 10, cy, 100, 28), "最初から")) PlayDebug(0);
            GUI.enabled = playingThis;
            if (GUI.Button(new Rect(x + 114, cy, 100, 28), "◀ 前のセリフ")) PlayDebug(cur - 1);
            if (GUI.Button(new Rect(x + 218, cy, 100, 28), "次のセリフ ▶")) PlayDebug(cur + 1);
            GUI.enabled = playingThis && player && !player.IsLogOpen;
            if (GUI.Button(new Rect(x + 322, cy, 98, 28), "ログを開く")) player.OpenLog();
            GUI.enabled = true;
            cy += 34f;

            if (debugLines == null || debugLines.Count == 0)
            {
                GUI.Label(new Rect(x + 10, cy, w - 20, 24), "この会話にはセリフがありません");
                return;
            }

            GUI.Label(new Rect(x + 10, cy, w - 20, 22), $"セリフ {debugLines.Count} 個（押すとそこから流れる）" + (playingThis ? $"　今：{cur + 1}" : ""));
            cy += 24f;

            Rect view = new Rect(x + 6, cy, w - 12, h - (cy - y) - 8f);
            Rect content = new Rect(0, 0, view.width - 20, debugLines.Count * 26f);
            debugScroll = GUI.BeginScrollView(view, debugScroll, content);
            var style = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.MiddleLeft, fontSize = 13 };
            for (int i = 0; i < debugLines.Count; i++)
            {
                var r = new Rect(0, i * 26f, content.width, 24f);
                var prev = GUI.color;
                if (playingThis && i == cur) GUI.color = new Color(1f, 0.85f, 0.4f);
                if (GUI.Button(r, debugLines[i], style)) PlayDebug(i);
                GUI.color = prev;
            }
            GUI.EndScrollView();
        }
    }
}