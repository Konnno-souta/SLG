using System.Collections;
using Conversation;
using UnityEngine;

/// <summary>
/// 戦闘ステージのBGMを流す。シーンにもステージのプレハブにも置く必要はない(自動で用意される)。
///
/// ・バトルのシーン(BattleStageLoader があるシーン)を開くと、読み込まれたステージの
///   ステージID・フィールド名を見て、StageBgmSettings の曲を流す。
///   (BattleStageLoader などほかの人のスクリプトは変更していない。読むだけ)
/// ・シーンに ConversationAudio(会話のBGM・SE)があれば、それを通して流す
///   → 会話のBGMとステージのBGMが重ならず、切り替わるときはクロスフェードになる。
///   会話がBGMを止めて終わったら、ステージの曲に戻す(設定でオフにできる)。
/// ・ConversationAudio が無いシーンでは、自分の AudioSource で流す。
/// ・Konno のデバッグシーン(StageTileDebugLoader)でも、ステージを切り替えると曲が変わる。
/// </summary>
public sealed class StageBgmPlayer : MonoBehaviour
{
    public static StageBgmPlayer Instance { get; private set; }

    private StageBgmSettings settings;
    private ConversationAudio convAudio;
    private ConversationPlayer convPlayer;
    private AudioSource ownSource;
    private AudioClip currentClip;
    private float currentVolume = 1f;
    private float silentSince = -1f;
    private Coroutine fadeRoutine;

    // ------------------------------------------------------------ 自動で用意する

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        UnityEngine.SceneManagement.SceneManager.sceneLoaded -= OnSceneLoaded;
        UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
        TryStartForScene();
    }

    private static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m) =>
        TryStartForScene();

    private static void TryStartForScene()
    {
        if (StageBgmSettings.Load() == null) return;                     // 設定が無ければ何もしない
        BattleStageLoader loader = FindAnyObjectByType<BattleStageLoader>();
        if (loader == null) return;                                       // 戦闘のシーンではない
        Ensure().StartCoroutine(Instance.WaitForStage(loader));
    }

    private static StageBgmPlayer Ensure()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("[StageBgmPlayer]");
        Instance = go.AddComponent<StageBgmPlayer>();
        return Instance;
    }

    /// <summary>ステージを指定して曲を流す(デバッグ用のステージ切り替えなどから呼ぶ)。</summary>
    public static void Request(string stageId, string fieldName)
    {
        if (StageBgmSettings.Load() == null) return;
        Ensure().Play(stageId, fieldName);
    }

    private IEnumerator WaitForStage(BattleStageLoader loader)
    {
        // ステージが読み込まれるまで待つ(最大5秒)
        float limit = Time.unscaledTime + 5f;
        while (loader != null && loader.CurrentStage == null && Time.unscaledTime < limit) yield return null;
        if (loader == null || loader.CurrentStage == null) yield break;
        Play(loader.CurrentStage.StageId, loader.CurrentStage.FieldName);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ------------------------------------------------------------ 再生

    private void Play(string stageId, string fieldName)
    {
        settings = StageBgmSettings.Load();
        if (settings == null) return;
        if (!settings.TryGet(stageId, fieldName, out AudioClip clip, out float vol))
        {
            Debug.Log($"[StageBgm] StageID={stageId} / {fieldName} の曲が設定されていません(Tools > SLG > ステージBGMの設定)。");
            return;
        }
        currentClip = clip;
        currentVolume = vol;
        StopAllCoroutines();
        StartCoroutine(PlayAfterDelay());
    }

    private IEnumerator PlayAfterDelay()
    {
        if (settings.startDelay > 0f) yield return new WaitForSecondsRealtime(settings.startDelay);
        PlayNow();
    }

    private float OptionVolume()
    {
        if (!settings.useOptionVolume) return 1f;
        float bgm = Volume.VolumeData.Get(Volume.Rule.BGM) / (float)Volume.Rule.MAX_VOLUME;
        float master = Volume.VolumeData.Get(Volume.Rule.MASTER) / (float)Volume.Rule.MAX_VOLUME;
        return Mathf.Clamp01(bgm * master);
    }

    private void PlayNow()
    {
        if (currentClip == null) return;
        float vol = currentVolume * OptionVolume();
        if (convAudio == null) convAudio = FindAnyObjectByType<ConversationAudio>();
        if (convPlayer == null) convPlayer = FindAnyObjectByType<ConversationPlayer>();
        if (convAudio != null)
        {
            // 会話の BGM と同じ流し口を使う(重ならない)
            if (ownSource != null) ownSource.Stop();
            convAudio.PlayBgm(currentClip, settings.fadeIn, vol, true);
            return;
        }
        if (ownSource == null)
        {
            ownSource = gameObject.AddComponent<AudioSource>();
            ownSource.playOnAwake = false;
            ownSource.loop = true;
            ownSource.spatialBlend = 0f;   // 2D(カメラの位置に関係なく同じ大きさ)
        }
        if (ownSource.clip == currentClip && ownSource.isPlaying) { ownSource.volume = vol; return; }
        ownSource.clip = currentClip;
        ownSource.volume = 0f;
        ownSource.Play();
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        fadeRoutine = StartCoroutine(FadeTo(vol, settings.fadeIn));
    }

    private IEnumerator FadeTo(float target, float time)
    {
        float start = ownSource.volume;
        for (float t = 0f; t < time; t += Time.unscaledDeltaTime)
        {
            ownSource.volume = Mathf.Lerp(start, target, t / time);
            yield return null;
        }
        ownSource.volume = target;
    }

    // 会話が BGM を止めて終わったら、ステージの曲に戻す
    private void Update()
    {
        if (settings == null || currentClip == null || !settings.resumeAfterConversation || convAudio == null) return;
        bool talking = convPlayer != null && convPlayer.IsPlaying;
        bool silent = string.IsNullOrEmpty(convAudio.CurrentBgmName);
        if (talking || !silent) { silentSince = -1f; return; }
        if (silentSince < 0f) silentSince = Time.unscaledTime;
        if (Time.unscaledTime - silentSince >= settings.resumeDelay)
        {
            silentSince = -1f;
            PlayNow();
        }
    }
}
