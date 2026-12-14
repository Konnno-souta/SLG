using UnityEngine;

/// <summary>
/// 生成ツール(Castle Stage Generator など)で作ったステージに、そのとき使った設定(JSON)を残しておく目印。
/// 生成ツールの「ステージから読み込む」にこのステージを入れると、同じ設定に戻せる。
/// ゲーム中は何もしない。
/// ※このファイルは Editor フォルダに入れないこと(ステージのプレハブに付けるため)。
/// </summary>
[DisallowMultipleComponent]
public sealed class StageGeneratorSettings : MonoBehaviour
{
    [Tooltip("どの生成ツールで作ったか")]
    [SerializeField] private string generator;

    [Tooltip("生成した日時")]
    [SerializeField] private string generatedAt;

    [Tooltip("生成ツールの設定(JSON)。手で書き換えないこと")]
    [SerializeField, TextArea(2, 6)] private string json;

    public string Generator => generator;
    public string GeneratedAt => generatedAt;
    public string Json => json;

    /// <summary>生成ツールから設定する。</summary>
    public void Set(string generatorName, string settingsJson)
    {
        generator = generatorName;
        generatedAt = System.DateTime.Now.ToString("yyyy/MM/dd HH:mm");
        json = settingsJson;
    }
}
