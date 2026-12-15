using UnityEngine;

/// <summary>
/// Field Stage Generator が置いた小物(木箱・樽・柵・岩・下草)の「調整前の状態」を覚えておく印。
/// 「小物だけ更新」で、家などを作り直さずに小物の大きさ・高さ・位置を何度でも変えられるようにするためのもの。
/// ゲーム中は何もしない。
/// </summary>
[AddComponentMenu("")]
[DisallowMultipleComponent]
public sealed class GeneratedProp : MonoBehaviour
{
    public enum Kind { 木箱, 樽, 柵, 岩, 下草, 木, 森の小物 } // 後ろに足す(保存済みの番号を変えない)

    public Kind kind;
    public Vector3 baseScale = Vector3.one;
    public Vector3 basePosition;
    public Quaternion baseRotation = Quaternion.identity;
    [Tooltip("localScale.y = 1 のときのモデルの高さ(m)")]
    public float unitHeight = 1f;
    [Tooltip("盤面の中央から見て、道(盤面)のある向き(X)。+1 / -1 / 0=なし")]
    public float roadSign;
}
