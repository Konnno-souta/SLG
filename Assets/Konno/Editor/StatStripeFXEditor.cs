using UnityEditor;
using UnityEngine;

/// <summary>
/// StatStripeFX の Inspector。
/// ・再生しなくても「▶ プレビュー」でシーンビューにエフェクトを出せる
/// ・「確認する瞬間」スライダーで好きな瞬間に止めて見られる
/// ・上昇 / 低下の初期値ボタン
/// </summary>
[CustomEditor(typeof(StatStripeFX))]
public class StatStripeFXEditor : Editor
{
    static bool previewLoop = true;
    bool previewing;
    bool shown;
    float previewTime;
    double lastTime;

    StatStripeFX Fx { get { return (StatStripeFX)target; } }

    void OnEnable()
    {
        EditorApplication.update += Tick;
    }

    void OnDisable()
    {
        EditorApplication.update -= Tick;
        StopPreview();
    }

    void StopPreview()
    {
        previewing = false;
        if (shown && target != null && !Application.isPlaying) Fx.EditorStopPreview();
        shown = false;
        SceneView.RepaintAll();
    }

    void ShowAt(float t)
    {
        previewTime = t;
        Fx.EditorShowAt(t);
        shown = true;
        SceneView.RepaintAll();
    }

    void Tick()
    {
        if (!previewing || target == null || Application.isPlaying) return;
        double now = EditorApplication.timeSinceStartup;
        float dt = Mathf.Min((float)(now - lastTime), 0.1f);
        lastTime = now;
        float t = previewTime + dt * Fx.playbackSpeed;
        float end = Fx.duration + (previewLoop ? Fx.loopInterval : 0f);
        if (t > end)
        {
            if (previewLoop) t = 0f;
            else { previewing = false; t = Fx.duration; }
        }
        ShowAt(t);
        Repaint();
    }

    public override void OnInspectorGUI()
    {
        var fx = Fx;
        bool inScene = fx.gameObject.scene.IsValid();

        // ---------------------------------------------------------------- プレビュー
        EditorGUILayout.Space(2);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("プレビュー", EditorStyles.boldLabel);
            if (Application.isPlaying)
            {
                if (inScene && GUILayout.Button("▶ 再生", GUILayout.Height(26))) fx.Play();
                EditorGUILayout.LabelField("再生中に数値を変えると、すぐ最初から再生し直します。", EditorStyles.miniLabel);
            }
            else if (!inScene)
            {
                EditorGUILayout.HelpBox("シーンに置く (またはプレハブをダブルクリックで開く) と、ここでプレビューできます。", MessageType.Info);
            }
            else
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(previewing ? "■ 止める" : "▶ プレビュー", GUILayout.Height(26)))
                    {
                        if (previewing) previewing = false;
                        else
                        {
                            previewing = true;
                            lastTime = EditorApplication.timeSinceStartup;
                            if (previewTime >= fx.duration) previewTime = 0f;
                        }
                    }
                    if (GUILayout.Button("消す", GUILayout.Width(60), GUILayout.Height(26))) StopPreview();
                }
                previewLoop = EditorGUILayout.Toggle(new GUIContent("くり返す"), previewLoop);
                EditorGUI.BeginChangeCheck();
                float t = EditorGUILayout.Slider(new GUIContent("確認する瞬間 (秒)", "動かすとその瞬間で止めて表示する"), previewTime, 0f, fx.duration);
                if (EditorGUI.EndChangeCheck()) { previewing = false; ShowAt(t); }
                EditorGUILayout.LabelField("シーンビューに表示されます。数値を変えるとすぐ反映されます。", EditorStyles.miniLabel);
            }
        }

        // ---------------------------------------------------------------- 初期値
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("上昇の初期値にする")) SetPreset(true);
            if (GUILayout.Button("低下の初期値にする")) SetPreset(false);
        }
        EditorGUILayout.Space(4);

        // ---------------------------------------------------------------- 数値
        serializedObject.Update();
        EditorGUI.BeginChangeCheck();
        DrawPropertiesExcluding(serializedObject, "m_Script");
        bool changed = EditorGUI.EndChangeCheck();
        serializedObject.ApplyModifiedProperties();

        if (changed && shown && !previewing && !Application.isPlaying) ShowAt(Mathf.Min(previewTime, fx.duration));
    }

    void SetPreset(bool up)
    {
        if (!EditorUtility.DisplayDialog("初期値にする",
                (up ? "上昇" : "低下") + " の初期値に戻します。今の数値は消えます (Ctrl+Z で戻せます)。", "OK", "やめる"))
            return;
        foreach (var t in targets)
        {
            var fx = (StatStripeFX)t;
            Undo.RecordObject(fx, "StatStripeFX Preset");
            fx.ApplyPreset(up);
            EditorUtility.SetDirty(fx);
        }
        if (shown && !Application.isPlaying) ShowAt(Mathf.Min(previewTime, Fx.duration));
    }
}
