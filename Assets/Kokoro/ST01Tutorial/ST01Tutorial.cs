using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Twilight.Training
{
    // TurnManager の最初のプレイヤー操作解禁を拾う。既存の戦闘スクリプトを改変しない。
    [DefaultExecutionOrder(-10000)]
    [DisallowMultipleComponent]
    public sealed class ST01Tutorial : MonoBehaviour
    {
        [Header("ステージ1　戦闘訓練")]
        public TextAsset dialogue;
        public TextAsset guideCsv;
        [Range(.4f,2f)] public float holdSeconds = .85f;
        [Range(0f,.9f)] public float dimOpacity = .72f;
        [Range(10,90)] public int charactersPerSecond = 34;
        [Range(.55f,1f)] public float zoomRatio = .76f;
        [Range(.1f,1.2f)] public float cameraSeconds = .53f;
        [Tooltip("エディターでのみ初回フラグを無視します。テスト中は既読を保存しません。")]
        public bool replayInEditor;

        [Header("練習用の配置　現在地からの相対マス")]
        public Vector2Int clanOffset = new Vector2Int(0,2);
        public Vector2Int bitOffset = new Vector2Int(0,2);
        [Tooltip("クランの移動先から見た弓兵の位置")]
        public Vector2Int enemyOffset = new Vector2Int(2,0);
        public string archerId = "119";
        [Min(1)] public int shotDamage = 40;
        [Tooltip("練習用の反撃と回復の量。本戦のビットに合わせた初期値は 10")]
        [Min(1)] public int counterDamage = 10;

        [Header("立ち絵・フォント")]
        public TMP_FontAsset font;
        public Sprite clanPortrait, millardPortrait, bitPortrait;
        [Tooltip("任意の表情差分。空欄なら通常の立ち絵")]
        public Sprite clanSmile, millardSmile, bitSmile, bitTroubled;
        public Sprite frame, lightBand;
        [Header("会話 UI　(デザインは TutorialUI の階層で変更)")]
        [HideInInspector] public Sprite dialogueBackground, dialogueNameBackground;
        [HideInInspector] public Color dialogueTextColor = new Color32(20,29,49,255);
        [HideInInspector, Range(0f,1f)] public float dialogueBackgroundOpacity = .94f;
        public TutorialHud hudTemplate;
        [HideInInspector] public int uiRevision;
        [Header("既存コマンドの表示参照")]
        public GameObject commandRoot;
        public Button[] commandRows;
        public MonoBehaviour goldMenu;
        public CanvasGroup commandGroup;
        public GameObject skillRoot;
        public Button[] skillRows;
        public TMP_Text[] skillTitles;
        public TMP_Text skillHeading, skillAvailability, skillDescription;
        [Header("既存の攻撃予測と範囲")]
        public BattleCombatCameraController combatCamera;
        public BattleCombatEffectPlayer effectPlayer;
        public AttackRangeOverlay attackOverlay;
        public AttackTargetPreviewPanel attackPreview;
        public UnitCursorStatusPanel statusSource;
        public TMP_Text attackInfo, attackerInfo, defenderInfo;
        public GameObject forecastCards, attackerBar, defenderBar;
        public Image attackerPortrait, defenderPortrait, attackerFill, defenderCurrentFill, defenderRemainingFill;
        [Header("Main シーンの参照（設定ツールで自動入力）")]
        public TurnManager turn;
        public BattleStageLoader loader;
        public BattleGrid grid;
        public GridDebugView tiles;
        public GridClickInput input;
        public UnitSelectionController selection;
        public BattleMapViewCamera map;
        public CanvasGroup battleUI;
        public EnemyThreatRangeController threat;
        public Behaviour[] pauseDuringTraining;

        public static int ValidateTable(TextAsset text, TextAsset flow) => ST01Lesson.Load(text,flow).Count;

        public bool IsTraining { get; private set; }
        [NonSerialized] internal bool stage3IntroDone, stage3NightDone;
        internal readonly HashSet<string> completedStoryStages = new HashSet<string>();
        public static string Key(int slot) => "Twilight.Training.ST01.v1." + (slot == 0 ? "preview" : "data"+slot);

        internal Sprite Portrait(Cue line)
        {
            switch (line.design)
            {
                case "2D02": if (clanSmile) return clanSmile; break;
                case "2D05": if (millardSmile) return millardSmile; break;
                case "2D08": if (bitSmile) return bitSmile; break;
                case "2D09": if (bitTroubled) return bitTroubled; break;
                case "2D26": return null;
            }
            if (line.name == "ビット") return bitPortrait;
            if (line.name == "ミリアルド") return millardPortrait;
            return line.name == "クラン" ? clanPortrait : null;
        }

        bool armed, excluded, test, pending, navigation, raycasts, hadCursor, testOnce;
        string progressKey;
        GameObject selected;
        Vector2Int originalCursor;
        readonly List<Behaviour> paused = new List<Behaviour>();
        Camera lens;
        Vector3 home;
        Quaternion rotation;
        float orthographicSize;
        EventSystem events;
        RectTransform layer, worldLayer;
        PracticeMenus menus;
        PracticeForecast forecast;
        internal PracticePlayback Playback { get; private set; }
        TrainingVisibility visibility;
        bool threatWasVisible;
        PracticeBoard board;
        TutorialHud hud;
        LessonSession session;

        void Awake()
        {
            if (hudTemplate && hudTemplate.gameObject.scene.IsValid()) hudTemplate.gameObject.SetActive(false);
            // 復元完了後は HasContinuePending が false に戻るため、開始時点で確保。
            excluded = BattleLaunchSession.HasContinuePending || BattleChainSession.HasPending;
#if UNITY_EDITOR
            // テスト再生リクエストの消費はエディター内だけ。ディスク上のシーンには保存しない。
            const string request = "Twilight.Training.ST01.playOnce";
            testOnce = UnityEditor.SessionState.GetBool(request,false);
            UnityEditor.SessionState.EraseBool(request);
            if (testOnce && (excluded || !string.IsNullOrEmpty(BattleLaunchSession.StageId)))
            {
                Debug.LogWarning("ST01: 起動セッションが残っています。Reload Domain を有効にしてから再生してください。", this);
                return;
            }
            if (testOnce && loader)
            {
                var so = new UnityEditor.SerializedObject(loader);
                var id = so.FindProperty("stageId");
                if (id != null) { id.stringValue = "1"; so.ApplyModifiedPropertiesWithoutUndo(); }
            }
#endif
        }

        void Start()
        {
            if (excluded || !turn || !loader || loader.CurrentStage == null ||
                loader.CurrentStage.StageId != "1") return;
            test = Application.isEditor && (testOnce || replayInEditor);
            int keySlot = BattleLaunchSession.Mode == BattleLaunchMode.Direct &&
                          string.IsNullOrEmpty(BattleLaunchSession.StageId) ? 0 : BattleLaunchSession.CurrentSlot;
            progressKey = Key(keySlot);
            if (!test && PlayerPrefs.GetInt(progressKey,0) == 1) return;
            if (!input || !selection || !grid || !tiles || !map || !battleUI || !font ||
                !combatCamera || !effectPlayer || !hudTemplate || !commandRoot ||
                commandRows==null || commandRows.Length!=3 || !commandRows[0] || !commandRows[1] || !commandRows[2] ||
                !skillRoot || skillRows==null || skillRows.Length!=3 || !skillRows[0] || !skillRows[1] || !skillRows[2] || !dialogue || !guideCsv || !clanPortrait || !millardPortrait || !bitPortrait)
            {
                Debug.LogError("ST01 の参照不足。設定ツールで参照を確認してください。通常戦闘を続けます。", this);
                return;
            }
            // TurnManager.Start は 1 フレーム待ってから最初の PhaseChanged を発行する。
            pending = true;
            turn.PhaseChanged += Arm;
        }

        void Arm(BattlePhase phase, int number)
        {
            Unsubscribe();
            armed = phase == BattlePhase.Player && number == 1 && !BattleLaunchSession.HasContinuePending;
        }

        void Unsubscribe()
        {
            if (pending && turn) turn.PhaseChanged -= Arm;
            pending = false;
        }

        // StartCoroutine の完了が Update の直後でも、次フレームのグリッド受付より先に捕捉。
        void Update() { if (armed) CheckReady(); }

        void CheckReady()
        {
            if (!turn || turn.IsBattleFinished || turn.TurnNumber != 1 || turn.CurrentPhase != BattlePhase.Player)
            { armed = false; return; }
            if (!input || !selection || !input.InputEnabled || !selection.isActiveAndEnabled || !map ||
                !map.isActiveAndEnabled || !map.TargetCamera) return;
            armed = false;
            if (selection.SelectedUnit || selection.IsAttacking || selection.IsMoving ||
                selection.IsSkillSelectionActive) return;
            try
            {
                var flow = ST01Lesson.Load(dialogue,guideCsv);
                board = new PracticeBoard(this);
                lens = map.TargetCamera;
                home = lens.transform.position;
                rotation = lens.transform.rotation;
                orthographicSize = lens.orthographicSize;
                events = EventSystem.current;
                if (events)
                {
                    navigation = events.sendNavigationEvents;
                    selected = events.currentSelectedGameObject;
                }
                raycasts = battleUI.blocksRaycasts;
                hadCursor = input.HasCursor;
                originalCursor = input.CursorPosition;
                IsTraining = true;
                input.SetGridInputEnabled(false);
                Pause(selection);
                Pause(goldMenu);
                Pause(map);
                Pause(turn);
                if (pauseDuringTraining != null)
                    foreach (var script in pauseDuringTraining) Pause(script);
                if (events)
                {
                    events.sendNavigationEvents = false;
                    events.SetSelectedGameObject(null);
                }
                // 見た目は維持し、クリックと UI ナビゲーションだけを止める。
                battleUI.blocksRaycasts = false;
                menus = new PracticeMenus(this);
                forecast = new PracticeForecast(this);
                threatWasVisible=threat && threat.IsVisible;
                if (threat) threat.SetVisible(false);
                visibility=new TrainingVisibility(this);
                board.PlaceEnemy();
                Playback=new PracticePlayback(this,board);
                // ワールド演出を BattleCanvas より後ろに。通常 UI の色を変えない。
                worldLayer = CreateRoot("ST01 Spotlight");
                var wc = worldLayer.gameObject.AddComponent<Canvas>();
                wc.renderMode = RenderMode.ScreenSpaceOverlay;
                var bc = battleUI.GetComponent<Canvas>();
                wc.sortingLayerID = bc ? bc.sortingLayerID : 0;
                wc.sortingOrder = bc ? bc.sortingOrder - 1 : -1;

                if (hudTemplate)
                {
                    hud = Instantiate(hudTemplate);
                    layer = (RectTransform)hud.transform;
                    layer.name = "ST01 TutorialUI (Play)";
                    if (layer.gameObject.scene != gameObject.scene)
                        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(layer.gameObject,gameObject.scene);
                }
                else
                {
                    layer = CreateRoot("ST01 TutorialUI (Play)");
                    hud = layer.gameObject.AddComponent<TutorialHud>();
                    hud.Build(this);
                }
                hud.Bind(this,board,worldLayer,menus,forecast);
                layer.gameObject.SetActive(true);
                session = new LessonSession(this,board,hud,flow,lens,home,rotation,orthographicSize);
            }
            catch (Exception ex) { Fail(ex); }
        }

        RectTransform CreateRoot(string label)
        {
            var root = (RectTransform)new GameObject(label,typeof(RectTransform)).transform;
            root.gameObject.layer = battleUI.gameObject.layer;
            if (root.gameObject.scene != gameObject.scene)
                UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root.gameObject,gameObject.scene);
            return root;
        }

        void Pause(Behaviour script)
        {
            if (!script || script == this || !script.enabled) return;
            paused.Add(script);
            script.enabled = false;
        }

        void LateUpdate()
        {
            if (armed) CheckReady();
            if (!IsTraining) return;
            try
            {
                if (session.Tick(LessonInput.Read(), Mathf.Min(.08f,Time.unscaledDeltaTime)))
                {
                    bool skipped = session.Skipped;
                    Release();
                    if (!test)
                    {
                        PlayerPrefs.SetInt(progressKey,1);
                        PlayerPrefs.Save();
                    }
                    Debug.Log("[ST01] " + (skipped ? "練習スキップ" : "練習終了") + "。初期配置で本戦を開始します。",this);
                }
            }
            catch (Exception ex) { Fail(ex); }
        }

        void Fail(Exception ex)
        {
            armed = false;
            Release();
            Debug.LogError("ST01 の進行を中断しました。既読にせず通常戦闘に戻します。",this);
            Debug.LogException(ex,this);
        }

        internal void RestoreView()
        {
            Playback?.Cancel();
            visibility?.Restore();
            menus?.Restore();
            forecast?.Restore();
            board?.Reset();
            if (lens)
            {
                lens.transform.SetPositionAndRotation(home,rotation);
                lens.orthographicSize = orthographicSize;
            }
            if (tiles)
            {
                tiles.ClearMovementRange();
                tiles.SetSelectedCell(hadCursor ? originalCursor : new Vector2Int(-1,-1));
            }
        }

        void Release()
        {
            if (!IsTraining) return;
            IsTraining = false;
            if (layer)
            {
                layer.gameObject.SetActive(false);
                Destroy(layer.gameObject);
            }
            if (worldLayer)
            {
                worldLayer.gameObject.SetActive(false);
                Destroy(worldLayer.gameObject);
            }
            try { RestoreView(); }
            finally
            {
                if (battleUI)
                {
                    battleUI.blocksRaycasts = raycasts;
                }
                for (int i=paused.Count-1;i>=0;i--)
                    if (paused[i]) paused[i].enabled = true;
                paused.Clear();
                if (threat && threat.enabled) threat.SetVisible(threatWasVisible);
                if (input)
                {
                    input.SuppressMouseHoverUntilMoved(6);
                    input.SetGridInputEnabled(true);
                }
                if (events)
                {
                    events.sendNavigationEvents = navigation;
                    if (selected && selected.activeInHierarchy && !events.alreadySelecting)
                        events.SetSelectedGameObject(selected);
                }
                Playback=null;
                visibility=null;
                menus = null;
                forecast = null;
                board = null;
                session = null;
                hud = null;
            }
        }

        void OnDisable()
        {
            Unsubscribe();
            armed = false;
            Release();
        }
    }
}

