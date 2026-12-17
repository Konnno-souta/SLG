using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// フィールド(StageConfig の 3D_Name)ごとの「マップチップ」の見た目の定義。
/// タイル配置CSVの値(1=通行不可、2=障害物 など)ごとに、置くプレハブを決める。
/// ・1マスに置くプレハブ(複数ならランダム)と、大きさ・ばらつき
/// ・同じ値が N×N で固まっている所に置く大きなプレハブ(家・大木など。任意)
/// 作り方: Project で右クリック > Create > SLG > マップチップセット
/// (Castle Stage Generator / Field Stage Generator で自動作成もできる)
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
[CreateAssetMenu(fileName = "TileChipSet", menuName = "SLG/マップチップセット")]
public sealed class TileChipSet : ScriptableObject
{
    [Serializable]
    public sealed class Chip
    {
        [Tooltip("タイル配置CSVの値")]
        public int value = 1;

        [Tooltip("メモ(壁、障害物など)")]
        public string note = "";

        [Tooltip("置くプレハブ。原点=マスの中心・地面の高さ。空なら仮の箱を置く")]
        public GameObject prefab;

        [Tooltip("ほかの候補。prefab と合わせた中からランダムに選ぶ")]
        public List<GameObject> variants = new List<GameObject>();

        [Tooltip("90度単位でランダムに回す(岩や木など向きのないもの向け)")]
        public bool randomRotate;

        [Tooltip("大きさ(倍率)。Yだけ大きくすると背が高くなる")]
        public Vector3 scale = Vector3.one;

        [Tooltip("大きさのばらつき(0.15 なら ±15%)")]
        [Range(0f, 0.5f)] public float scaleJitter;

        [Header("マスに合わせる(柱・宝箱など大きさの分からないモデル向け)")]
        [Tooltip("オン: 見た目の幅が「マス × fitFootprint」になるように大きさを自動で合わせ、底を地面に、中心をマスの中心にそろえる")]
        public bool fitToCell;

        [Tooltip("幅(マスに対する割合)")]
        [Range(0.1f, 4f)] public float fitFootprint = 0.8f;

        [Tooltip("高さ(m)。0なら幅に合わせた比率のまま")]
        [Min(0f)] public float fitHeight;

        [Tooltip("置くときの向き(Y回転・度)。randomRotate がオフのとき")]
        public float rotationY;

        [Header("壁の奥(床に面していないマス)")]
        [Tooltip("オン: 床(通れるマス)のとなりにあるマスだけにこのチップを置く。奥のマスは下の「奥のマス用」を置く(壁が平らな台のように見えるのを防ぐ)")]
        public bool onlyNextToFloor;

        [Tooltip("奥のマスに置く物(暗い板など)。空なら何も置かない")]
        public GameObject innerPrefab;

        [Tooltip("奥のマスに置く物の高さ(m)")]
        [Min(0.001f)] public float innerHeight = 0.06f;

        [Header("固まりに置く大きなプレハブ(任意)")]
        [Tooltip("同じ値が bigSize×bigSize で固まっている所に、1つだけ置く(家・大木など)")]
        public GameObject bigPrefab;

        [Min(2)] public int bigSize = 2;

        [Tooltip("大きなプレハブの大きさ(倍率)")]
        public Vector3 bigScale = Vector3.one;

        [Tooltip("大きなプレハブを90度単位でランダムに回す")]
        public bool bigRandomRotate;

        [Header("盤面のふち(いちばん外側のマス)用(任意)")]
        [Tooltip("オン: 盤面のふちのマスには何も置かない(通れないのはCSVどおり)")]
        public bool hideOnBoardEdge;

        [Tooltip("ふちのマスに置くプレハブ(ランダム)。X方向に伸び、+Z が盤面の内側を向く形で作る。ふちに沿って自動で回る")]
        public List<GameObject> edgePrefabs = new List<GameObject>();

        [Tooltip("四隅と、ふちの一定間隔に置く柱など")]
        public GameObject edgePostPrefab;

        [Tooltip("ふちに沿って何マスごとに柱を置くか(0なら四隅だけ)")]
        [Min(0)] public int edgePostEvery = 5;

        public bool HasEdge =>
            edgePostPrefab != null || (edgePrefabs != null && edgePrefabs.Exists(g => g != null));

        /// <summary>prefab と variants を合わせた候補(null は除く)。</summary>
        public List<GameObject> Candidates()
        {
            var list = new List<GameObject>();
            if (prefab != null) list.Add(prefab);
            if (variants != null)
                foreach (GameObject g in variants)
                    if (g != null) list.Add(g);
            return list;
        }
    }

    [Tooltip("使うフィールド名(StageConfig.csv の 3D_Name。例: 3D10)")]
    [SerializeField] private string fieldName = "3D10";

    [Tooltip("チップを作ったときの1マスの大きさ(m)。BattleGridのCell Sizeと違えば自動で拡大縮小")]
    [SerializeField, Min(0.01f)] private float chipCellSize = 1f;

    [SerializeField] private List<Chip> chips = new List<Chip>();

    public string FieldName => fieldName;
    public float ChipCellSize => chipCellSize;
    public IReadOnlyList<Chip> Chips => chips;

    public Chip Find(int value) => chips.Find(c => c != null && c.value == value);

#if UNITY_EDITOR
    /// <summary>エディタ拡張から中身を設定する。</summary>
    public void EditorSet(string field, float cellSize, List<Chip> list)
    {
        fieldName = field;
        chipCellSize = cellSize;
        chips = list;
    }
#endif
}
