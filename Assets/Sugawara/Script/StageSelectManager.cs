using System.Collections;
using System.Collections.Generic;
using Conversation;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// ステージ選択シーンの進行役
// ・最初は Start Stage（Stage1）に立った状態から始まる（ステージから戻ったときはそのステージ）
// ・Stageをクリック / WASD → Playerが移動（パネルは隠れる）。まだ開放されていないステージには行けない
// ・P キー → MenuPanel と StageInfo を出す／しまう
// ・Start → DiaLogPanel を表示
// ・はい → 会話パート（設定があれば）→ 会話が終わったらそのステージのシーンへ / いいえ → ダイアログを閉じる
[DefaultExecutionOrder(-100)] // カメラより先にプレイヤーを初期位置へ置くため
public class StageSelectManager : MonoBehaviour
{
    [SerializeField] MapCharacter player;
    [SerializeField] StagePoint startStage;     // 最初に立っているステージ（Stage1）
    [SerializeField] MenuSlider menuPanel;
    [SerializeField] StageInfoWindow stageInfo;
    [SerializeField] GameObject dialogPanel;
    [SerializeField] CameraIntro cameraIntro;

    // ---- シーンに移る前の会話 ----
    [System.Serializable]
    public class StageStory
    {
        [Tooltip("このステージを選んだ時に")]
        public StagePoint stage;
        [Tooltip("流す会話のストーリーID（CSV の story_id）。空なら会話なし")]
        public string storyId;
        [Tooltip("このステージだけ別の CSV を使う時に入れる（空なら Conversation Player の Csv Asset）")]
        public TextAsset csv;
        [Tooltip("SLG_ストーリー会話テキスト（IntroText）の Stage_ID。1 以上を入れると、Story Id の代わりにこちらを流す（0 で使わない）")]
        public int slgStageId;
    }

    [Header("シーンに移る前の会話")]
    [Tooltip("会話を流す ConversationPlayer（空なら会話なしで、すぐシーンへ）")]
    [SerializeField] ConversationPlayer conversationPlayer;
    [Tooltip("ステージごとの会話。ここに無いステージは Default Story Id を使う")]
    [SerializeField] List<StageStory> stageStories = new List<StageStory>();
    [Tooltip("ステージごとの設定が無い時に流す会話（空なら会話なしで、すぐシーンへ）")]
    [SerializeField] string defaultStoryId = "";
    [Tooltip("会話が終わってからシーンに移るまでの間（秒）")]
    [SerializeField] float delayAfterConversation = 0.2f;
    [Tooltip("SLG_ストーリー会話テキストの CSV を流す SlgStoryPlayer（Stage Stories の Slg Stage Id を使う時に入れる）")]
    [SerializeField] SlgStoryPlayer slgStory;

    [Header("会話に入る前の演出（演出の追加）")]
    [Tooltip("画面を暗くする MapScreenFader（空なら暗くしない）")]
    [SerializeField] MapScreenFader screenFader;
    [Tooltip("カメラをどこまで寄せるか（1 = 今の距離、0.4 = 4割の距離まで寄る）")]
    [SerializeField, Range(0.1f, 1f)] float zoomRatio = 0.4f;
    [Tooltip("寄りながら暗くなるまでの秒数")]
    [SerializeField] float transitionDuration = 1.2f;

    [Header("ダイアログのカーソル（カーソルの追加）")]
    [Tooltip("DiaLogPanel を開いたときに最初に選ぶボタン（「いいえ」がおすすめ）")]
    [SerializeField] UnityEngine.UI.Selectable dialogFirstSelected;

    [Header("WASD の方向判定（道の向きで選ぶ追加）")]
    [Tooltip("道がどちらへ伸びているかを調べるときに、道に沿って何マス分先を見るか（ワールドの距離）。曲がり角がステージのすぐ近くにあるときは小さくする")]
    [SerializeField] float roadDirectionSample = 1f;

    [Header("確認ダイアログ（ダイアログ共通化の追加）")]
    [Tooltip("DiaLogPanel に付けた UIConfirmDialog。入れると、ステージ開始の確認にもこれを使う")]
    [SerializeField] UIConfirmDialog confirmDialog;
    [Tooltip("ステージ開始の確認メッセージ（{0} にステージ名が入る）")]
    [SerializeField] string startMessage = "{0} を開始しますか？";

    StagePoint selectedStage;
    bool panelsShown;
    bool loading;   // 会話中〜シーンに移るまで（操作を受け付けない）
    GameObject selectedBeforeDialog;   // ダイアログを開く前に選んでいたボタン（カーソルの追加）


    void Awake()
    {
        // ====================================
        // マップ進行データをロード
        // ====================================

        // タイトルから選択されたスロット
        int slot = BattleLaunchSession.CurrentSlot;

        // UnityでマップSceneを直接再生した場合、
        // DATA1の保存データを勝手に使用しない。
        if (BattleLaunchSession.Mode.ToString() == "Direct")
        {
            // 戦闘クリア後の帰還時は進行情報を維持する。
            if (BattleStageClearProgress.ConsumeDirectClearReturn())
            {
                Debug.Log(
                    "[StageSelectManager] デバッグクリア後の帰還：" +
                    "マップ進行情報を引き継ぎます。",
                    this
                );
            }
            else
            {
                StageProgress.ResetAll();

                Debug.Log(
                    "[StageSelectManager] デバッグ起動：" +
                    "マップ進行情報は初期状態です。",
                    this
                );
            }
        }
        else
        {
            if (!StageProgressSaveSystem.LoadSlot(slot))
            {
                Debug.LogError(
                    $"DATA{slot}のマップロードに失敗しました。",
                    this
                );

                // 他のスロットの情報が
                // メモリに残ることを防ぐ
                StageProgress.ResetAll();

                enabled = false;
                return;
            }
        }

        // ====================================
        // 既存処理：プレイヤーの初期位置
        // ====================================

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
    }


    void Start()
    {
        stageInfo.Hide();
        dialogPanel.SetActive(false);
    }

    void Update()
    {
        // カメラ演出中は操作を受け付けない
        if (cameraIntro != null && cameraIntro.IsPlaying) return;

        // 道の開放演出中は操作を受け付けない（道の追加）
        if (StageRoad.AnyOpening) return;

        // 設定などのウィンドウが開いている間は操作を受け付けない（ウィンドウの追加）
        if (UIPopupWindow.AnyOpen) return;

        // 会話中・シーンに移る途中は操作を受け付けない
        if (loading) return;

        // ダイアログ表示中・移動中は操作を受け付けない
        if (dialogPanel.activeSelf || player.IsMoving) return;

        if (PressedTogglePanels())
        {
            SetPanels(!panelsShown);
            return;
        }

        if (PressedSelect(out StagePoint stage)) SelectStage(stage);

        // WASD（方向入力）で、その方向にあるステージへ移動する（WASDの追加）
        // メニューが開いている間は、WASD はメニューのカーソル操作に使うので移動しない（カーソルの追加）
        if (!panelsShown && PressedMove(out Vector2 dir))
        {
            StagePoint next = FindStageInDirection(dir);
            if (next != null) SelectStage(next);
        }
    }

    // 今いるステージから見て、画面上で dir の方向にある一番近いステージを探す（WASDの追加）
    // 開いている道でつながっているステージだけを候補にする（道のつながりの追加）
    StagePoint FindStageInDirection(Vector2 dir)
    {
        if (selectedStage == null || Camera.main == null) return null;

        Camera cam = Camera.main;
        Vector2 from = cam.WorldToScreenPoint(selectedStage.StandPosition);

        // 道がある場合：今いるステージから「道が伸びていく方向」で選ぶ（道の向きで選ぶ追加）
        // 曲がった道でも、出発する向きで判定するので、見た目どおりの方向に進める
        var roads = FindObjectsByType<StageRoad>(FindObjectsSortMode.None);
        if (roads.Length > 0)
        {
            StagePoint bestByRoad = null;
            float bestDot = 0.3f; // 押した方向から70度以上ずれている道は選ばない

            foreach (var road in roads)
            {
                StagePoint other = road.GetOtherSide(selectedStage);
                if (other == null) continue;

                // 道に沿って少し進んだ位置への向き
                Vector2 leave = cam.WorldToScreenPoint(road.GetLeavePoint(selectedStage, roadDirectionSample));
                Vector2 diff = leave - from;
                if (diff.sqrMagnitude < 1f) continue;

                float dot = Vector2.Dot(diff.normalized, dir);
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
            if (s == null || s == selectedStage || !s.IsUnlocked) continue;

            Vector2 to = cam.WorldToScreenPoint(s.StandPosition);
            Vector2 diff = to - from;
            float dist = diff.magnitude;
            if (dist < 1f) continue;

            float dot = Vector2.Dot(diff / dist, dir);
            if (dot < 0.3f) continue; // 押した方向から70度以上ずれていたら対象外（斜めの道も選べるように少し広め）

            // 近くて、押した方向にまっすぐなほど優先
            float score = dist * (2f - dot);
            if (score < bestScore)
            {
                bestScore = score;
                best = s;
            }
        }
        return best;
    }

    // WASD で移動できる候補（道のつながりの追加）
    // 今いるステージから、開いている道でつながっているステージ
    // シーンに道（StageRoad）が1本も無いときは、今まで通り全ステージを候補にする
    List<StagePoint> GetMoveCandidates()
    {
        var result = new List<StagePoint>();
        var roads = FindObjectsByType<StageRoad>(FindObjectsSortMode.None);

        if (roads.Length == 0)
        {
            result.AddRange(FindObjectsByType<StagePoint>(FindObjectsSortMode.None));
            return result;
        }

        foreach (var road in roads)
        {
            StagePoint other = road.GetOtherSide(selectedStage);
            if (other != null && !result.Contains(other)) result.Add(other);
        }
        return result;
    }

    void SelectStage(StagePoint stage)
    {
        if (stage == selectedStage) return; // 今いるステージなら何もしない

        // まだ開放されていないステージには行けない（道の追加）
        if (!stage.IsUnlocked)
        {
            Debug.Log($"{stage.name} はまだ開放されていません");
            return;
        }

        StagePoint previous = selectedStage;
        selectedStage = stage;
        SetPanels(false);
        MovePlayer(previous, stage);   // 道に沿って歩く（道に沿って歩くの追加）
    }

    // Player を道に沿って移動させる（道に沿って歩くの追加）
    // 開いている道をたどって行けるなら、その道の形（曲がり角）に沿って歩く。
    // 道でつながっていないときは、今まで通りまっすぐ移動する
    void MovePlayer(StagePoint fromStage, StagePoint toStage)
    {
        List<StageRoad> roads;
        List<StagePoint> starts;
        if (fromStage != null && FindRoute(fromStage, toStage, out roads, out starts))
        {
            var points = new List<Vector3>();
            for (int i = 0; i < roads.Count; i++) points.AddRange(roads[i].GetWalkPath(starts[i]));
            player.MoveAlong(points);
        }
        else
        {
            player.MoveTo(toStage.StandPosition);
        }
    }

    // 開いている道だけを通って、start から goal までの道順を探す（道に沿って歩くの追加）
    // roads[i] を starts[i] 側から通る、という順番で返す
    bool FindRoute(StagePoint start, StagePoint goal, out List<StageRoad> roads, out List<StagePoint> starts)
    {
        roads = new List<StageRoad>();
        starts = new List<StagePoint>();
        if (start == goal) return false;

        var allRoads = FindObjectsByType<StageRoad>(FindObjectsSortMode.None);
        var cameFrom = new Dictionary<StagePoint, (StageRoad road, StagePoint prev)>();
        var queue = new Queue<StagePoint>();
        queue.Enqueue(start);
        cameFrom[start] = (null, null);

        // 近い順に広げていく（幅優先探索）
        while (queue.Count > 0)
        {
            StagePoint current = queue.Dequeue();
            if (current == goal) break;

            foreach (var road in allRoads)
            {
                StagePoint next = road.GetOtherSide(current);
                if (next == null || cameFrom.ContainsKey(next)) continue;
                cameFrom[next] = (road, current);
                queue.Enqueue(next);
            }
        }

        if (!cameFrom.ContainsKey(goal)) return false;

        // ゴールから逆にたどって、道順を作る
        for (StagePoint s = goal; s != start; s = cameFrom[s].prev)
        {
            roads.Insert(0, cameFrom[s].road);
            starts.Insert(0, cameFrom[s].prev);
        }
        return true;
    }

    void SetPanels(bool show)
    {
        if (selectedStage == null) return;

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
        }
    }

    // ステージ番号から StagePoint を探す（道の追加）
    StagePoint FindStage(int stageId)
    {
        if (stageId < 0) return null;
        foreach (var s in FindObjectsByType<StagePoint>(FindObjectsSortMode.None))
            if (s.stageId == stageId) return s;
        return null;
    }

    // ---- ボタンの OnClick に登録する ----
    public void OnClickStart()
    {
        // 共通の確認ダイアログを使う場合（はい → OnClickYes）（ダイアログ共通化の追加）
        if (confirmDialog != null)
        {
            string stageName = selectedStage != null && selectedStage.data != null ? selectedStage.data.stageTitle : "";
            confirmDialog.Open(string.Format(startMessage, stageName), OnClickYes);
            return;
        }

        // 開く前に選んでいたボタンを覚えておく（閉じたときにカーソルを戻すため）（カーソルの追加）
        selectedBeforeDialog = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;

        dialogPanel.SetActive(true);

        // ダイアログのボタンを選択する（カーソルの追加）
        if (EventSystem.current != null && dialogFirstSelected != null)
            EventSystem.current.SetSelectedGameObject(dialogFirstSelected.gameObject);
    }


    /// <summary>
    /// 追加：マップのセーブボタン用OnClick
    /// DATA1～DATA3の選択スロットへ保存する。
    /// </summary>
    public void OnClickSave()
    {
        if (loading || StageRoad.AnyOpening)
        {
            Debug.LogWarning(
                "演出中はマップを保存できません。",
                this
            );
            return;
        }

        // 直接Play時のDATA1誤上書きを防止
        if (BattleLaunchSession.Mode.ToString() == "Direct")
        {
            Debug.LogWarning(
                "デバッグ起動中のため保存しません。",
                this
            );
            return;
        }

        int slot = BattleLaunchSession.CurrentSlot;

        bool success =
            StageProgressSaveSystem.SaveSlot(slot);

        if (success)
        {
            Debug.Log(
                $"【マップ保存完了】DATA{slot}",
                this
            );
        }
    }


    public void OnClickYes()
    {
        if (loading)
            return;

        if (selectedStage == null ||
            !selectedStage.IsUnlocked)
        {
            return;
        }

        if (string.IsNullOrEmpty(
            selectedStage.SceneName))
        {
            Debug.LogWarning(
                $"{selectedStage.name} の Scene が" +
                "設定されていません",
                selectedStage
            );

            dialogPanel.SetActive(false);
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(
            selectedStage.SceneName))
        {
            Debug.LogError(
                "戦闘SceneがBuild Profilesに" +
                "登録されていません。",
                this
            );

            return;
        }

        // 追加：選択した戦闘ステージIDを渡す。
        if (!BattleLaunchSession.SelectBattleStage(
            selectedStage.stageId.ToString()))
        {
            return;
        }

        // 既存のマップ進行処理。
        StageProgress.CurrentStageId =
            selectedStage.stageId;

        // 既存の演出・会話・シーン遷移。
        StartCoroutine(
            TransitionThenConversation(selectedStage)
        );
    }

    public void OnClickCharacter()
    {
        string sceneName = "CharacterBook";

        SceneManager.LoadScene(sceneName);
    }

    // カメラを Player へ寄せながら画面を暗くして、そのあと会話へ（演出の追加）
    IEnumerator TransitionThenConversation(StagePoint stage)
    {
        loading = true;

        // ダイアログとパネルを閉じる
        dialogPanel.SetActive(false);
        SetPanels(false);
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

        // 寄るのと暗くなるのを同時に行う
        Coroutine zoom = null;
        if (cameraIntro != null) zoom = StartCoroutine(cameraIntro.ZoomTo(zoomRatio, transitionDuration));

        if (screenFader != null) yield return StartCoroutine(screenFader.FadeOut(transitionDuration));
        else yield return new WaitForSeconds(transitionDuration);

        if (zoom != null) yield return zoom;

        // ここから先は今までの会話の処理
        yield return StartCoroutine(ConversationThenLoad(stage));
    }

    // 会話を流して、終わったらシーンへ（会話の設定が無ければすぐシーンへ）
    IEnumerator ConversationThenLoad(StagePoint stage)
    {
        loading = true;
        string sceneName = stage.SceneName;

        string storyId;
        TextAsset csv;
        int slgStageId;
        GetStory(stage, out storyId, out csv, out slgStageId);
        bool useSlg = slgStory != null && slgStageId > 0;
        if (useSlg || (conversationPlayer != null && !string.IsNullOrEmpty(storyId)))
        {
            // ダイアログとパネルを閉じてから会話
            dialogPanel.SetActive(false);
            SetPanels(false);
            if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);

            ConversationPlayer cp = conversationPlayer;
            if (useSlg)
            {
                // SLG_ストーリー会話テキスト（IntroText）の、この Stage_ID の会話
                slgStory.PlayIntro(slgStageId);
                cp = slgStory.Player;
            }
            else if (csv != null) conversationPlayer.PlayStory(csv, storyId);
            else conversationPlayer.PlayStory(storyId);

            if (cp != null)
            {
                // 会話が始まるのを少し待つ（ストーリーIDが見つからない時は始まらない）
                float wait = 0f;
                while (!cp.IsPlaying && wait < 0.5f)
                {
                    wait += Time.unscaledDeltaTime;
                    yield return null;
                }
                if (!cp.IsPlaying)
                    Debug.LogWarning($"会話「{(useSlg ? "Stage_ID " + slgStageId : storyId)}」が始まらなかったので、そのまま {sceneName} に移ります", this);

                // 会話が終わるまで待つ（ストーリースキップでも終わる）
                while (cp.IsPlaying) yield return null;
            }

            if (delayAfterConversation > 0f) yield return new WaitForSecondsRealtime(delayAfterConversation);
        }

        SceneManager.LoadScene(sceneName);
    }

    // このステージで流す会話を探す
    void GetStory(StagePoint stage,out string storyId,out TextAsset csv,out int slgStageId)
    {
        // SLG会話CSVを利用する場合は
        // マップ選択のステージ番号を使う。
        if (slgStory != null && stage != null)
        {
            storyId = "";
            csv = null;
            slgStageId = stage.stageId;

            Debug.Log(
                $"【戦闘前会話】Stage_ID={slgStageId}"
            );

            return;
        }

        // 従来の個別会話設定も維持する。
        foreach (var s in stageStories)
        {
            if (s != null && s.stage == stage)
            {
                storyId = s.storyId;
                csv = s.csv;
                slgStageId = s.slgStageId;
                return;
            }
        }

        storyId = defaultStoryId;
        csv = null;
        slgStageId = 0;
    }

    public void OnClickNo()
    {
        dialogPanel.SetActive(false);

        // 開く前に選んでいたボタンに選択を戻す（カーソルが戻る）（カーソルの追加）
        if (EventSystem.current != null && selectedBeforeDialog != null && selectedBeforeDialog.activeInHierarchy)
            EventSystem.current.SetSelectedGameObject(selectedBeforeDialog);
    }

    // ---- デバッグ（再生中に Inspector の「︙」から実行）（道の追加） ----
    [ContextMenu("デバッグ：今いるステージをクリアにする")]
    void DebugClearCurrent()
    {
        if (selectedStage != null) StageProgress.SetCleared(selectedStage.stageId);
    }

    [ContextMenu("デバッグ：進行状況をリセット")]
    void DebugReset()
    {
        StageProgress.ResetAll();
    }

    // ---- 入力（操作を増やすときはここだけ変える） ----

    // パネルを出す／しまう
    bool PressedTogglePanels()
    {
        var k = Keyboard.current;
        if (k != null && k.pKey.wasPressedThisFrame) return true;

        // コントローラー対応時はここに追加する（例：Yボタン）
        // var g = Gamepad.current;
        // if (g != null && g.buttonNorth.wasPressedThisFrame) return true;

        return false;
    }

    // 移動する方向（WASD・矢印キー）（WASDの追加）
    bool PressedMove(out Vector2 dir)
    {
        dir = Vector2.zero;

        var k = Keyboard.current;
        if (k != null)
        {
            if (k.wKey.wasPressedThisFrame || k.upArrowKey.wasPressedThisFrame) dir = Vector2.up;
            else if (k.sKey.wasPressedThisFrame || k.downArrowKey.wasPressedThisFrame) dir = Vector2.down;
            else if (k.aKey.wasPressedThisFrame || k.leftArrowKey.wasPressedThisFrame) dir = Vector2.left;
            else if (k.dKey.wasPressedThisFrame || k.rightArrowKey.wasPressedThisFrame) dir = Vector2.right;
        }

        // コントローラー対応時はここに追加する（例：十字キー）
        // var g = Gamepad.current;
        // if (g != null)
        // {
        //     if (g.dpad.up.wasPressedThisFrame) dir = Vector2.up;
        //     else if (g.dpad.down.wasPressedThisFrame) dir = Vector2.down;
        //     else if (g.dpad.left.wasPressedThisFrame) dir = Vector2.left;
        //     else if (g.dpad.right.wasPressedThisFrame) dir = Vector2.right;
        // }

        return dir != Vector2.zero;
    }

    // ステージを選ぶ（今はマウスクリック）
    bool PressedSelect(out StagePoint stage)
    {
        stage = null;

        var m = Mouse.current;
        if (m == null || !m.leftButton.wasPressedThisFrame) return false;

        // UIの上をクリックしたときは無視
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return false;

        Ray ray = Camera.main.ScreenPointToRay(m.position.ReadValue());
        if (Physics.Raycast(ray, out RaycastHit hit))
            stage = hit.collider.GetComponentInParent<StagePoint>();

        return stage != null;
    }
}