using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ステージごとのBGMの設定(Resources/StageBgmSettings に1つだけ置く)。
/// ・フィールド(3D10 城 / 3D11 市街地 / 3D12 平原 / 3D13 森)ごとの曲
/// ・ステージID(StageConfig.csv の StageID)ごとの曲(フィールドの曲より優先。ボス戦だけ曲を変える、など)
/// メニュー Tools > SLG > ステージBGMの設定 で開ける。
/// </summary>
[CreateAssetMenu(menuName = "SLG/ステージBGMの設定", fileName = "StageBgmSettings")]
public sealed class StageBgmSettings : ScriptableObject
{
    [System.Serializable]
    public class FieldEntry
    {
        [Tooltip("StageConfig.csv の 3D_Name(例: 3D10)")]
        public string fieldName;
        public string memo;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 0.8f;
    }

    [System.Serializable]
    public class StageEntry
    {
        [Tooltip("StageConfig.csv の StageID(例: 61)")]
        public string stageId;
        public string memo;
        public AudioClip clip;
        [Range(0f, 1f)] public float volume = 0.8f;
    }

    [Header("フィールドごとの曲")]
    public List<FieldEntry> fields = new List<FieldEntry>();

    [Header("ステージIDごとの曲(フィールドの曲より優先)")]
    public List<StageEntry> stages = new List<StageEntry>();

    [Header("流し方")]
    [Tooltip("曲が始まるまでの待ち時間(秒)")]
    [Min(0f)] public float startDelay = 0.3f;
    [Tooltip("フェードインの秒数")]
    [Min(0f)] public float fadeIn = 1.5f;
    [Tooltip("会話がBGMを止めたら、会話が終わったあとにステージの曲へ戻す")]
    public bool resumeAfterConversation = true;
    [Tooltip("戻すまでの待ち時間(秒)")]
    [Min(0f)] public float resumeDelay = 1f;
    [Tooltip("オプション画面のBGM・マスターの音量(0〜10)を掛ける")]
    public bool useOptionVolume = true;

    /// <summary>ステージID → フィールド名 の順に探す。見つからなければ null。</summary>
    public bool TryGet(string stageId, string fieldName, out AudioClip clip, out float volume)
    {
        clip = null;
        volume = 1f;
        string id = (stageId ?? "").Trim();
        string field = (fieldName ?? "").Trim();
        int cut = field.IndexOf("_Stage", System.StringComparison.Ordinal);   // 3D10_Stage6 → 3D10
        if (cut > 0) field = field.Substring(0, cut);
        foreach (StageEntry s in stages)
            if (s != null && s.clip != null && (s.stageId ?? "").Trim() == id && id.Length > 0)
            {
                clip = s.clip; volume = s.volume;
                return true;
            }
        foreach (FieldEntry f in fields)
            if (f != null && f.clip != null && string.Equals((f.fieldName ?? "").Trim(), field, System.StringComparison.OrdinalIgnoreCase) && field.Length > 0)
            {
                clip = f.clip; volume = f.volume;
                return true;
            }
        return false;
    }

    private static StageBgmSettings cached;

    public static StageBgmSettings Load()
    {
        if (cached == null) cached = Resources.Load<StageBgmSettings>("StageBgmSettings");
        return cached;
    }
}
