using UnityEngine;

/// <summary>
/// ステージのプレハブに置いた飾り(柱など)が、どのマスにあるかを覚えておく目印。
/// StageTileMapApplier が、タイル配置CSVで通行不可(壁・障害物のマップチップ)になったマスの飾りを自動で隠す。
/// (同じ地形プレハブを、配置の違う複数のステージで使っても、障害物と飾りが重ならない)
/// Castle Stage Generator が盤面の中の柱に自動で付ける。
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
[DisallowMultipleComponent]
public sealed class GridDecor : MonoBehaviour
{
    [Tooltip("飾りが立っているマス(グリッド座標・0始まり)")]
    [SerializeField] private Vector2Int cell;

    [Tooltip("覆っているマス数(横×縦)")]
    [SerializeField] private Vector2Int size = Vector2Int.one;

    public Vector2Int Cell => cell;
    public Vector2Int Size => size;

    /// <summary>覆っているマスのどれかが条件に当てはまるか。</summary>
    public bool AnyCell(System.Func<Vector2Int, bool> predicate)
    {
        for (int x = 0; x < Mathf.Max(1, size.x); x++)
        for (int y = 0; y < Mathf.Max(1, size.y); y++)
            if (predicate(new Vector2Int(cell.x + x, cell.y + y))) return true;
        return false;
    }

    /// <summary>生成ツールから設定する。</summary>
    public void Configure(Vector2Int decorCell, Vector2Int decorSize)
    {
        cell = decorCell;
        size = decorSize;
    }
}
