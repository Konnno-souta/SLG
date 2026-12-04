using System;
using UnityEngine;

/// <summary>
/// ステージIDから地形・グリッドサイズ・
/// ユニット配置を読み込む。
///
/// マップ選択からIDが渡された場合は
/// そのIDを優先する。
///
/// 戦闘Sceneを直接Playした場合は
/// InspectorのStage IDを使用する。
/// </summary>
public sealed class BattleStageLoader
    : MonoBehaviour
{
    [Header("プランナーの正式CSV")]

    [SerializeField]
    private TextAsset stageConfigCsv;

    [SerializeField]
    private TextAsset stageCharaLayoutCsv;

    [Header("ステージ指定")]

    [Tooltip("直接Play時のステージID")]
    [SerializeField]
    private string stageId = "1";

    [Header("参照")]

    [SerializeField]
    private BattleGrid grid;

    [SerializeField]
    private BattleUnitSpawner spawner;

    private bool initialized;

    private GameObject fieldInstance;

    public StageConfigData CurrentStage
    {
        get;
        private set;
    }

    // =====================================
    // ステージ初期化
    // =====================================

    private void Awake()
    {
        if (grid == null ||
            stageConfigCsv == null)
        {
            Debug.LogError(
                "BattleStageLoader: " +
                "GridまたはStageConfig.csvが" +
                "未設定です。",
                this
            );

            return;
        }

        try
        {
            // マップ選択・コンテニューから
            // 渡されたステージIDを優先する。
            string requestedStageId =
                BattleLaunchSession.StageId;

            // 戦闘Sceneの単体テスト用。
            if (string.IsNullOrWhiteSpace(
                requestedStageId))
            {
                requestedStageId = stageId;
            }

            requestedStageId =
                (requestedStageId ?? "").Trim();

            int matches = 0;

            foreach (CsvRow row in CsvReader.Read(
                stageConfigCsv,
                "StageID"))
            {
                if (row.Get("StageID") !=
                    requestedStageId)
                {
                    continue;
                }

                matches++;

                CurrentStage =
                    StageConfigData.FromCsv(row);
            }

            if (matches != 1)
            {
                throw new FormatException(
                    $"StageID={requestedStageId} " +
                    $"の行数が{matches}件です。" +
                    "1件だけ必要です。"
                );
            }

            // 既存のグリッド初期化。
            grid.Initialize(
                CurrentStage.Width,
                CurrentStage.Height
            );

            // 既存の地形読み込み。
            LoadField();

            initialized = true;

            Debug.Log(
                $"ステージ初期化: " +
                $"{CurrentStage.StageId}, " +
                $"{CurrentStage.Width}×" +
                $"{CurrentStage.Height}, " +
                $"ストーリーID=" +
                $"{CurrentStage.StoryId}, " +
                $"地形Prefab名=" +
                $"{CurrentStage.FieldName}",
                this
            );
        }
        catch (Exception ex)
        {
            Debug.LogError(
                $"StageConfig読込エラー: " +
                ex.Message,
                this
            );
        }
    }

    // =====================================
    // ユニット配置
    // =====================================

    private void Start()
    {
        if (!initialized)
            return;

        if (stageCharaLayoutCsv == null ||
            spawner == null)
        {
            Debug.LogError(
                "BattleStageLoader: " +
                "Stage_CharaLayout.csvか" +
                "Spawnerが未設定です。",
                this
            );

            return;
        }

        spawner.SpawnStage(
            CurrentStage.StageId,
            stageCharaLayoutCsv
        );
    }

    // =====================================
    // 地形Prefab読み込み
    // =====================================

    private void LoadField()
    {
        string fieldName =
            CurrentStage.FieldName;

        if (string.IsNullOrEmpty(fieldName))
            return;

        GameObject prefab =
            Resources.Load<GameObject>(
                $"Stages/{fieldName}"
            );

        if (prefab == null)
        {
            Debug.LogWarning(
                $"地形Prefabが見つかりません: " +
                $"Resources/Stages/{fieldName}",
                this
            );

            return;
        }

        fieldInstance = Instantiate(
            prefab,
            grid.transform.position,
            Quaternion.identity
        );

        fieldInstance.name = fieldName;
    }
}