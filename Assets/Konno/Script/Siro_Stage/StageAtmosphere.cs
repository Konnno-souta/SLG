using UnityEngine;

/// <summary>
/// ステージの「もや(フォグ)」と環境光を設定する。
/// ステージのプレハブに付けておくと、そのステージが出ている間だけ有効になり、
/// 消えたら元の設定に戻す(ほかのステージやシーンに影響しない)。
/// 遠くの家並みや地面の端をもやに溶かして、外側が空っぽに見える「はりぼて感」を減らす。
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
[DisallowMultipleComponent]
public sealed class StageAtmosphere : MonoBehaviour
{
    [Header("もや(フォグ)")]
    [SerializeField] private bool fog = true;
    [SerializeField] private Color fogColor = new Color(0.74f, 0.7f, 0.64f);
    [Tooltip("カメラからこの距離(m)まではもやがかからない")]
    [SerializeField, Min(0f)] private float fogStart = 30f;
    [Tooltip("この距離(m)で完全にもやの色になる")]
    [SerializeField, Min(0.1f)] private float fogEnd = 85f;

    [Header("カメラ")]
    [Tooltip("メインカメラの背景をもやの色にする(空の境目が目立たなくなる)")]
    [SerializeField] private bool tintCameraBackground = true;
    [Tooltip("軽量化: カメラの描画距離を、もやで完全に見えなくなる距離までにする")]
    [SerializeField] private bool limitCameraFar = true;

    // 元の設定(戻す用)
    private bool savedFog;
    private Color savedColor;
    private FogMode savedMode;
    private float savedStart, savedEnd;
    private Camera savedCamera;
    private CameraClearFlags savedClear;
    private Color savedBackground;
    private float savedFar;
    private bool applied;

    private void OnEnable()
    {
        savedFog = RenderSettings.fog;
        savedColor = RenderSettings.fogColor;
        savedMode = RenderSettings.fogMode;
        savedStart = RenderSettings.fogStartDistance;
        savedEnd = RenderSettings.fogEndDistance;

        RenderSettings.fog = fog;
        RenderSettings.fogColor = fogColor;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogStartDistance = fogStart;
        RenderSettings.fogEndDistance = Mathf.Max(fogStart + 0.1f, fogEnd);

        savedCamera = Camera.main;
        if (savedCamera != null)
        {
            savedFar = savedCamera.farClipPlane;
            // もやで見えない所は描かない(少し余裕を持たせる)
            if (fog && limitCameraFar)
                savedCamera.farClipPlane = Mathf.Max(savedCamera.nearClipPlane + 1f, fogEnd + 5f);
        }
        if (tintCameraBackground && savedCamera != null)
        {
            savedClear = savedCamera.clearFlags;
            savedBackground = savedCamera.backgroundColor;
            savedCamera.clearFlags = CameraClearFlags.SolidColor;
            savedCamera.backgroundColor = fogColor;
        }
        applied = true;
    }

    private void OnDisable()
    {
        if (!applied) return;
        RenderSettings.fog = savedFog;
        RenderSettings.fogColor = savedColor;
        RenderSettings.fogMode = savedMode;
        RenderSettings.fogStartDistance = savedStart;
        RenderSettings.fogEndDistance = savedEnd;
        if (savedCamera != null) savedCamera.farClipPlane = savedFar;
        if (tintCameraBackground && savedCamera != null)
        {
            savedCamera.clearFlags = savedClear;
            savedCamera.backgroundColor = savedBackground;
        }
        applied = false;
    }

    /// <summary>生成ツールから設定する。</summary>
    public void Configure(Color color, float start, float end, bool limitFar = true)
    {
        fogColor = color;
        fogStart = start;
        fogEnd = end;
        limitCameraFar = limitFar;
    }
}
