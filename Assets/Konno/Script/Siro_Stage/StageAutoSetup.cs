using UnityEngine;

/// <summary>
/// ステージ別のプレハブ(Resources/Stages/3D10_Stage6 など)に付ける。
/// メインの戦闘シーンで BattleStageLoader がこのプレハブを読み込むと、
/// 読み込まれた瞬間(Awake)に、同じプレハブに付いている StageTileMapApplier で
///   ・タイル配置CSVどおりに通行可否を設定し、壁・障害物の見た目(マップチップ)を並べる
///   ・ユニット配置CSVの座標が通行不可マスと重なっていないか調べる
/// を行う。ユニットの配置(BattleStageLoader.Start)より前に終わるので、ユニットは正しく置かれる。
/// BattleStageLoader など、ほかの人のスクリプトは変更しない。
/// Konno のデバッグシーン(StageTileDebugLoader がある)では、デバッグ側が同じことをするので何もしない。
/// 作り方: メニュー Tools > SLG > ステージ別のプレハブを作る
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class StageAutoSetup : MonoBehaviour
{
    [Tooltip("このプレハブのステージID(StageConfig.csv の StageID)")]
    [SerializeField] private string stageId = "6";
    [Tooltip("元のフィールド名(マップチップセットを選ぶのに使う。例: 3D10)")]
    [SerializeField] private string fieldName = "3D10";
    [Tooltip("ユニット配置CSV(Stage_CharaLayout.csv)")]
    [SerializeField] private TextAsset charaLayoutCsv;

    public string StageId => stageId;

    public void Configure(string id, string field, TextAsset chara)
    {
        stageId = id;
        fieldName = field;
        charaLayoutCsv = chara;
    }

    private void Awake()
    {
        if (FindAnyObjectByType<StageTileDebugLoader>() != null) return; // デバッグシーンではデバッグ側が行う
        BattleGrid grid = FindAnyObjectByType<BattleGrid>();
        StageTileMapApplier applier = GetComponent<StageTileMapApplier>();
        if (grid == null || applier == null)
        {
            Debug.LogWarning($"StageAutoSetup: {(grid == null ? "BattleGrid" : "StageTileMapApplier")} が見つからないので、タイル配置を適用できません。", this);
            return;
        }
        if (applier.Apply(stageId, fieldName, grid, transform) && charaLayoutCsv != null)
            applier.ResolveUnitConflicts(stageId, charaLayoutCsv);
    }
}
