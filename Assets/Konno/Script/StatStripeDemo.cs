using UnityEngine;

/// <summary>
/// 確認用デモ。画面左上のボタン、または U キー (上昇) / D キー (低下) で再生。
/// </summary>
public class StatStripeDemo : MonoBehaviour
{
    public StatStripeFX prefabUp;
    public StatStripeFX prefabDown;
    [Tooltip("エフェクトを出す位置 (キャラの足元)。空ならこのオブジェクトの位置")]
    public Transform target;
    [Tooltip("任意: キャラの Renderer (一瞬色付きで光らせる)")]
    public Renderer[] tintTargets;
    public bool slowMotion;

    bool lastSlow;

    void Update()
    {
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.U)) Play(true);
        if (Input.GetKeyDown(KeyCode.D)) Play(false);
#endif
        if (slowMotion != lastSlow) { lastSlow = slowMotion; Time.timeScale = slowMotion ? 0.25f : 1f; }
    }

    public void Play(bool up)
    {
        var prefab = up ? prefabUp : prefabDown;
        if (prefab == null) { Debug.LogWarning("[StatStripeFX] Demo のプレハブが空です"); return; }
        var pos = target != null ? target.position : transform.position;
        StatStripeFX.Spawn(prefab, pos, tintTargets);
    }

    void OnGUI()
    {
        GUILayout.BeginArea(new Rect(10, 10, 200, 110), GUI.skin.box);
        GUILayout.Label("Stat Stripe FX Demo");
        if (GUILayout.Button("ステータス上昇 (U)")) Play(true);
        if (GUILayout.Button("ステータス低下 (D)")) Play(false);
        slowMotion = GUILayout.Toggle(slowMotion, " スロー x0.25");
        GUILayout.EndArea();
    }

    void OnDisable() { Time.timeScale = 1f; }
}
