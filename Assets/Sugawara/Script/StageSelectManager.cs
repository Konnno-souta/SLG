using System.Collections;
using System.Collections.Generic;
using Conversation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[DefaultExecutionOrder(-100)]
public class StageSelectManager : MonoBehaviour
{
    [SerializeField] MapCharacter player;
    [SerializeField] StagePoint startStage;
    [SerializeField] MenuSlider menuPanel;
    [SerializeField] StageInfoWindow stageInfo;
    [SerializeField] GameObject dialogPanel;
    [SerializeField] CameraIntro cameraIntro;

    [System.Serializable]
    public class StageStory
    {
        public StagePoint stage;
        public string storyId;
        public TextAsset csv;
        public int slgStageId;
    }

    [Header("シーンに移る前の会話")]
    [SerializeField]
    ConversationPlayer conversationPlayer;

    [SerializeField]
    List<StageStory> stageStories = new List<StageStory>();

    [SerializeField] string defaultStoryId = "";
    [SerializeField] float delayAfterConversation = 0.2f;
    [SerializeField] SlgStoryPlayer slgStory;

    [Tooltip("会話のステージ番号を、選んだステージから自動で決める（StageConfig.csv のストーリーID）。" +
             "オフにすると、上の Stage Stories の Slg Stage Id を使う")]
    [SerializeField] bool autoSlgStageId = true;

    [Header("会話に入る前の演出")]
    [SerializeField] MapScreenFader screenFader;

    [SerializeField, Range(0.1f, 1f)]
    float zoomRatio = 0.4f;

    [SerializeField] float transitionDuration = 1.2f;

    [Header("ダイアログのカーソル")]
    [SerializeField]
    UnityEngine.UI.Selectable dialogFirstSelected;

    [Header("WASDの方向判定")]
    [SerializeField] float roadDirectionSample = 1f;

    [Header("コントローラー操作")]
    [SerializeField] UIPopupWindow settingsWindow;

    [Header("確認ダイアログ")]
    [SerializeField] UIConfirmDialog confirmDialog;

    [SerializeField]
    string startMessage = "{0} を開始しますか？";

    StagePoint selectedStage;

    bool panelsShown;
    bool loading;

    GameObject selectedBeforeDialog;

    int panelsClosedFrame = -1;

    // ========================================
    // マップ初期化
    // ========================================

    void Awake()
    {
        int slot = BattleLaunchSession.CurrentSlot;

        // Unityから直接起動した場合
        if (BattleLaunchSession.Mode ==
            BattleLaunchMode.Direct)
        {
            // 戦闘から戻った場合は進行情報を維持する
            bool returnedFromBattle =
                BattleStageClearProgress
                    .ConsumeDirectClearReturn();

            if (!returnedFromBattle)
            {
                StageProgress.ResetAll();

                Debug.Log(
                    "【マップ】デバッグ新規起動。",
                    this);
            }
            else
            {
                Debug.Log(
                    "【マップ】戦闘から帰還。" +
                    "クリア情報を引き継ぎます。",
                    this);
            }
        }
        else
        {
            // タイトルから開始した場合
            if (!StageProgressSaveSystem.LoadSlot(slot))
            {
                Debug.LogError(
                    $"DATA{slot}のマップロードに失敗しました。",
                    this);

                StageProgress.ResetAll();

                enabled = false;

                return;
            }
        }

        // 連戦の古い一時情報を残さない
        BattleChainSession.Clear();

        // 最後に遊んだステージへ戻す
        selectedStage =
            FindStage(StageProgress.CurrentStageId);

        if (selectedStage == null ||
            !selectedStage.IsUnlocked)
        {
            selectedStage = startStage;
        }

        if (selectedStage != null)
        {
            player.Warp(selectedStage.StandPosition);
        }

        Debug.Log(
            "【マップ進行情報】" +
            $"\nDATA：{slot}" +
            $"\nクリア済み：" +
            string.Join(
                ", ",
                StageProgress.Data.clearedStages) +
            $"\n現在Stage：{StageProgress.CurrentStageId}",
            this);
    }

    void Start()
    {
        stageInfo.Hide();

        dialogPanel.SetActive(false);
    }

    // ========================================
    // 毎フレーム処理
    // ========================================

    void Update()
    {
        if (cameraIntro != null &&
            cameraIntro.IsPlaying)
        {
            return;
        }

        if (StageRoad.AnyOpening)
            return;

        if (UIPopupWindow.AnyOpen)
            return;

        if (loading)
            return;

        // マップ回転
        if (cameraIntro != null &&
            !dialogPanel.activeSelf)
        {
            if (GameInput.RotateLeftPressed)
            {
                cameraIntro.RotateStepBy(1);
            }

            if (GameInput.RotateRightPressed)
            {
                cameraIntro.RotateStepBy(-1);
            }
        }

        if (dialogPanel.activeSelf ||
            player.IsMoving)
        {
            return;
        }

        if (settingsWindow != null &&
            GameInput.MenuPressed)
        {
            settingsWindow.Open();

            return;
        }

        if (PressedTogglePanels())
        {
            SetPanels(!panelsShown);

            return;
        }

        if (panelsShown && PressedBack())
        {
            OnClickBack();

            return;
        }

        if (PressedSelect(out StagePoint stage))
        {
            SelectStage(stage);
        }

        bool rotating =
            cameraIntro != null &&
            cameraIntro.IsRotating;

        if (!panelsShown &&
            !rotating &&
            PressedMove(out Vector2 dir))
        {
            StagePoint next =
                FindStageInDirection(dir);

            if (next != null)
            {
                SelectStage(next);
            }
        }
    }

    // ========================================
    // ステージ方向判定
    // ========================================

    StagePoint FindStageInDirection(Vector2 dir)
    {
        if (selectedStage == null ||
            Camera.main == null)
        {
            return null;
        }

        Camera cam = Camera.main;

        Vector2 from =
            cam.WorldToScreenPoint(
                selectedStage.StandPosition);

        var roads =
            FindObjectsByType<StageRoad>(
                FindObjectsSortMode.None);

        if (roads.Length > 0)
        {
            StagePoint bestByRoad = null;

            float bestDot = 0.3f;

            foreach (var road in roads)
            {
                StagePoint other =
                    road.GetOtherSide(selectedStage);

                if (other == null)
                    continue;

                Vector2 leave =
                    cam.WorldToScreenPoint(
                        road.GetLeavePoint(
                            selectedStage,
                            roadDirectionSample));

                Vector2 diff = leave - from;

                if (diff.sqrMagnitude < 1f)
                    continue;

                float dot =
                    Vector2.Dot(diff.normalized, dir);

                if (dot > bestDot)
                {
                    bestDot = dot;

                    bestByRoad = other;
                }
            }

            return bestByRoad;
        }

        StagePoint best = null;

        float bestScore = float.MaxValue;

        foreach (var s in GetMoveCandidates())
        {
            if (s == null ||
                s == selectedStage ||
                !s.IsUnlocked)
            {
                continue;
            }

            Vector2 to =
                cam.WorldToScreenPoint(
                    s.StandPosition);

            Vector2 diff = to - from;

            float dist = diff.magnitude;

            if (dist < 1f)
                continue;

            float dot =
                Vector2.Dot(diff / dist, dir);

            if (dot < 0.3f)
                continue;

            float score =
                dist * (2f - dot);

            if (score < bestScore)
            {
                bestScore = score;

                best = s;
            }
        }

        return best;
    }

    List<StagePoint> GetMoveCandidates()
    {
        var result = new List<StagePoint>();

        var roads =
            FindObjectsByType<StageRoad>(
                FindObjectsSortMode.None);

        if (roads.Length == 0)
        {
            result.AddRange(
                FindObjectsByType<StagePoint>(
                    FindObjectsSortMode.None));

            return result;
        }

        foreach (var road in roads)
        {
            StagePoint other =
                road.GetOtherSide(selectedStage);

            if (other != null &&
                !result.Contains(other))
            {
                result.Add(other);
            }
        }

        return result;
    }

    // ========================================
    // ステージ選択
    // ========================================

    void SelectStage(StagePoint stage)
    {
        if (stage == null ||
            stage == selectedStage)
        {
            return;
        }

        if (!stage.IsUnlocked)
        {
            Debug.Log(
                $"{stage.name} はまだ開放されていません。");

            return;
        }

        StagePoint previous = selectedStage;

        selectedStage = stage;

        SetPanels(false);

        MovePlayer(previous, stage);
    }

    // ========================================
    // プレイヤー移動
    // ========================================

    void MovePlayer(
        StagePoint fromStage,
        StagePoint toStage)
    {
        List<StageRoad> roads;
        List<StagePoint> starts;

        if (fromStage != null &&
            FindRoute(
                fromStage,
                toStage,
                out roads,
                out starts))
        {
            var points = new List<Vector3>();

            for (int i = 0; i < roads.Count; i++)
            {
                points.AddRange(
                    roads[i].GetWalkPath(starts[i]));
            }

            player.MoveAlong(points);
        }
        else
        {
            player.MoveTo(toStage.StandPosition);
        }
    }

    // ========================================
    // 道の経路探索
    // ========================================

    bool FindRoute(
        StagePoint start,
        StagePoint goal,
        out List<StageRoad> roads,
        out List<StagePoint> starts)
    {
        roads = new List<StageRoad>();

        starts = new List<StagePoint>();

        if (start == goal)
            return false;

        var allRoads =
            FindObjectsByType<StageRoad>(
                FindObjectsSortMode.None);

        var cameFrom =
            new Dictionary<
                StagePoint,
                (StageRoad road, StagePoint prev)>();

        var queue = new Queue<StagePoint>();

        queue.Enqueue(start);

        cameFrom[start] = (null, null);

        while (queue.Count > 0)
        {
            StagePoint current = queue.Dequeue();

            if (current == goal)
                break;

            foreach (var road in allRoads)
            {
                StagePoint next =
                    road.GetOtherSide(current);

                if (next == null ||
                    cameFrom.ContainsKey(next))
                {
                    continue;
                }

                cameFrom[next] = (road, current);

                queue.Enqueue(next);
            }
        }

        if (!cameFrom.ContainsKey(goal))
            return false;

        for (
            StagePoint s = goal;
            s != start;
            s = cameFrom[s].prev)
        {
            roads.Insert(0, cameFrom[s].road);

            starts.Insert(0, cameFrom[s].prev);
        }

        return true;
    }

    // ========================================
    // パネル表示
    // ========================================

    void SetPanels(bool show)
    {
        if (selectedStage == null)
            return;

        panelsShown = show;

        if (show)
        {
            menuPanel.Show();

            stageInfo.Show(selectedStage.data);
        }
        else
        {
            menuPanel.Hide();

            stageInfo.Hide();

            panelsClosedFrame = Time.frameCount;
        }
    }

    StagePoint FindStage(int stageId)
    {
        if (stageId < 0)
            return null;

        foreach (var s in
            FindObjectsByType<StagePoint>(
                FindObjectsSortMode.None))
        {
            if (s.stageId == stageId)
            {
                return s;
            }
        }

        return null;
    }

    // ========================================
    // ボタン処理
    // ========================================

    public void OnClickBack()
    {
        if (loading)
            return;

        SetPanels(false);
    }

    public void OnClickStart()
    {
        if (selectedStage == null ||
            loading ||
            !selectedStage.IsUnlocked)
        {
            return;
        }

        if (confirmDialog != null)
        {
            string stageName =
                selectedStage.data != null
                    ? selectedStage.data.stageTitle
                    : "";

            confirmDialog.Open(
                string.Format(
                    startMessage,
                    stageName),
                OnClickYes);

            return;
        }

        selectedBeforeDialog =
            EventSystem.current != null
                ? EventSystem.current.currentSelectedGameObject
                : null;

        dialogPanel.SetActive(true);

        if (EventSystem.current != null &&
            dialogFirstSelected != null)
        {
            EventSystem.current.SetSelectedGameObject(
                dialogFirstSelected.gameObject);
        }
    }

    // ========================================
    // マップ保存
    // ========================================

    public void OnClickSave()
    {
        if (loading || StageRoad.AnyOpening)
        {
            Debug.LogWarning(
                "演出中はマップを保存できません。",
                this);

            return;
        }

        if (BattleLaunchSession.Mode ==
            BattleLaunchMode.Direct)
        {
            Debug.LogWarning(
                "デバッグ起動中のため保存しません。",
                this);

            return;
        }

        int slot = BattleLaunchSession.CurrentSlot;

        bool success =
            StageProgressSaveSystem.SaveSlot(slot);

        if (success)
        {
            Debug.Log(
                $"【マップ保存完了】DATA{slot}",
                this);
        }
    }

    // ========================================
    // 戦闘開始
    // ========================================

    public void OnClickYes()
    {
        if (loading ||
            selectedStage == null ||
            !selectedStage.IsUnlocked)
        {
            return;
        }

        if (string.IsNullOrEmpty(
            selectedStage.SceneName))
        {
            Debug.LogWarning(
                $"{selectedStage.name} のSceneが未設定です。",
                selectedStage);

            dialogPanel.SetActive(false);

            return;
        }

        // ====================================
        // 重要：選択したステージIDを渡す
        // ====================================

        string stageId =
            selectedStage.stageId.ToString();

        // 新しい戦闘なので古い連戦情報を消す
        BattleChainSession.Clear();

        if (!BattleLaunchSession.SelectBattleStage(
            stageId))
        {
            Debug.LogError(
                $"StageID {stageId} の設定に失敗しました。",
                this);

            return;
        }

        StageProgress.CurrentStageId =
            selectedStage.stageId;

        Debug.Log(
            $"【戦闘開始】StageID={stageId}" +
            $" / Scene={selectedStage.SceneName}",
            this);

        StartCoroutine(
            TransitionThenConversation(
                selectedStage));
    }

    // ========================================
    // 戦闘前演出
    // ========================================

    IEnumerator TransitionThenConversation(
        StagePoint stage)
    {
        loading = true;

        dialogPanel.SetActive(false);

        SetPanels(false);

        if (EventSystem.current != null)
        {
            EventSystem.current.SetSelectedGameObject(null);
        }

        Coroutine zoom = null;

        if (cameraIntro != null)
        {
            zoom = StartCoroutine(
                cameraIntro.ZoomTo(
                    zoomRatio,
                    transitionDuration));
        }

        if (screenFader != null)
        {
            yield return StartCoroutine(
                screenFader.FadeOut(
                    transitionDuration));
        }
        else
        {
            yield return new WaitForSeconds(
                transitionDuration);
        }

        if (zoom != null)
            yield return zoom;

        yield return StartCoroutine(
            ConversationThenLoad(stage));
    }

    // ========================================
    // 会話から戦闘へ
    // ========================================

    IEnumerator ConversationThenLoad(
        StagePoint stage)
    {
        loading = true;

        string sceneName = stage.SceneName;

        string storyId;
        TextAsset csv;
        int slgStageId;

        GetStory(
            stage,
            out storyId,
            out csv,
            out slgStageId);

        bool useSlg =
            slgStory != null &&
            slgStageId > 0;

        if (useSlg ||
            (conversationPlayer != null &&
             !string.IsNullOrEmpty(storyId)))
        {
            dialogPanel.SetActive(false);

            SetPanels(false);

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(
                    null);
            }

            ConversationPlayer cp =
                conversationPlayer;

            if (useSlg)
            {
                slgStory.PlayIntro(slgStageId);

                cp = slgStory.Player;
            }
            else if (csv != null)
            {
                conversationPlayer.PlayStory(
                    csv,
                    storyId);
            }
            else
            {
                conversationPlayer.PlayStory(
                    storyId);
            }

            if (cp != null)
            {
                float wait = 0f;

                while (!cp.IsPlaying &&
                       wait < 0.5f)
                {
                    wait += Time.unscaledDeltaTime;

                    yield return null;
                }

                if (!cp.IsPlaying)
                {
                    Debug.LogWarning(
                        "会話が始まらなかったため、" +
                        $"そのまま {sceneName} に移ります。",
                        this);
                }

                while (cp.IsPlaying)
                {
                    yield return null;
                }
            }

            if (delayAfterConversation > 0f)
            {
                yield return new WaitForSecondsRealtime(
                    delayAfterConversation);
            }
        }

        Time.timeScale = 1f;

        SceneManager.LoadScene(sceneName);
    }

    /// <summary>
    /// 戦闘マップの StageID → 会話のストーリーID（StageConfig.csv の STORYory_ID）。
    /// 例：StageID 61 → 6。見つからなければ StageID をそのまま使う。
    /// </summary>
    int StoryIdOf(int stageId)
    {
        var csv = Resources.Load<TextAsset>("StageConfig");
        if (csv != null)
        {
            try
            {
                foreach (CsvRow row in CsvReader.Read(csv, "StageID"))
                {
                    if (row.Get("StageID") != stageId.ToString()) continue;
                    int story = row.GetInt("STORYory_ID");
                    if (story > 0) return story;
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"StageConfig.csv を読めませんでした: {e.Message}", this);
            }
        }
        return stageId;
    }

    void GetStory(
        StagePoint stage,
        out string storyId,
        out TextAsset csv,
        out int slgStageId)
    {
        foreach (var s in stageStories)
        {
            if (s != null &&
                s.stage == stage)
            {
                storyId = s.storyId;

                csv = s.csv;

                slgStageId = s.slgStageId;

                // 全部のステージが同じ会話（Slg Stage Id = 1）にならないよう、
                // 選んだステージの番号から決める
                if (autoSlgStageId && slgStory != null && stage != null)
                    slgStageId = StoryIdOf(stage.stageId);

                return;
            }
        }

        storyId = defaultStoryId;

        csv = null;

        slgStageId = autoSlgStageId && slgStory != null && stage != null
            ? StoryIdOf(stage.stageId)
            : 0;
    }

    public void OnClickNo()
    {
        dialogPanel.SetActive(false);

        if (EventSystem.current != null &&
            selectedBeforeDialog != null &&
            selectedBeforeDialog.activeInHierarchy)
        {
            EventSystem.current.SetSelectedGameObject(
                selectedBeforeDialog);
        }
    }

    // ========================================
    // デバッグ
    // ========================================

    [ContextMenu("デバッグ：今いるステージをクリアにする")]
    void DebugClearCurrent()
    {
        if (selectedStage != null)
        {
            StageProgress.SetCleared(
                selectedStage.stageId);
        }
    }

    [ContextMenu("デバッグ：進行状況をリセット")]
    void DebugReset()
    {
        StageProgress.ResetAll();
    }

    // ========================================
    // 入力
    // ========================================

    bool PressedTogglePanels()
    {
        if (GameInput.TogglePanelPressed)
            return true;

        if (!panelsShown &&
            Time.frameCount != panelsClosedFrame &&
            GameInput.SubmitPressed)
        {
            return true;
        }

        return false;
    }

    bool PressedBack()
    {
        return GameInput.CancelPressed;
    }

    bool PressedMove(out Vector2 dir)
    {
        return GameInput.MovePressed(out dir);
    }

    bool PressedSelect(out StagePoint stage)
    {
        stage = null;

        var m = Mouse.current;

        if (m == null ||
            !m.leftButton.wasPressedThisFrame)
        {
            return false;
        }

        if (EventSystem.current != null &&
            EventSystem.current.IsPointerOverGameObject())
        {
            return false;
        }

        if (Camera.main == null)
            return false;

        Ray ray =
            Camera.main.ScreenPointToRay(
                m.position.ReadValue());

        if (Physics.Raycast(
            ray,
            out RaycastHit hit))
        {
            stage =
                hit.collider.GetComponentInParent<StagePoint>();
        }

        return stage != null;
    }
}