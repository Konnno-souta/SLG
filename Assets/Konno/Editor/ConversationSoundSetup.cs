#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Conversation
{
    /// <summary>
    /// 会話用に選んだ BGM・SE を ConversationDB に登録するメニュー。
    /// メニュー「Tools ＞ 会話 ＞ 会話サウンドを登録」
    ///   1. ConversationDB の Bgms / Ses に、名前・曲・音量・ループ位置を入れる（同じ名前があれば上書き）
    ///   2. 名前も曲も空の行（間違えて足した行）を消す
    ///   3. 今開いているシーンの ConversationPlayer に、テキスト送りなどの UI 効果音を入れる（空の欄だけ）
    ///   4. BGM は Streaming、SE は Decompress On Load で読み込むように設定する
    /// 音のファイルはファイル名（bgm_castle など）で探すので、Assets の中ならどこに置いてもいい。
    /// </summary>
    public static class ConversationSoundSetup
    {
        class Bgm
        {
            public string name, file; public float volume, loopStart, loopEnd;
            public Bgm(string name, string file, float volume, float loopEnd = 0f, float loopStart = 0f)
            { this.name = name; this.file = file; this.volume = volume; this.loopStart = loopStart; this.loopEnd = loopEnd; }
        }

        class Se
        {
            public string name, file; public float volume;
            public Se(string name, string file, float volume) { this.name = name; this.file = file; this.volume = volume; }
        }

        // 名前（会話で使う名前）, ファイル名, 音量, ループの終わり（秒。0 なら曲の最後まで）
        // 音量は、曲ごとの大きさの違いをそろえた値
        static readonly Bgm[] Bgms =
        {
            new Bgm("castle",  "bgm_castle",  1.00f, 128.7f),  // 勇ましいオーケストラ
            new Bgm("town",    "bgm_town",    0.50f, 134.6f),  // ファンタジーなシンセ・打楽器などの曲
            new Bgm("forest",  "bgm_forest",  0.65f),          // ループ 幻想的なストリングスダブステップ
            new Bgm("arena",   "bgm_arena",   0.80f),          // 戦闘・オーケストラ・ファンタジー・ループ
            new Bgm("ballad",  "bgm_ballad",  1.00f, 167.1f),  // ピアノとバイオリンが喰い合うバラード
            new Bgm("serious", "bgm_serious", 0.70f, 138.8f),  // シリアス系
            new Bgm("dark",    "bgm_dark",    0.70f, 123.8f),  // ダークファンタジー
        };

        static readonly Se[] Ses =
        {
            new Se("exclaim",      "se_exclaim",      1.00f),  // Rea1 ！  … 能力のパワーアップ・上昇
            new Se("question",     "se_question",     1.00f),  // Rea2 ？  … ポワフワン（ボタン音）
            new Se("cheer",        "se_cheer",        0.80f),  // Rea3 快活 … シンプルなシンセジングル_No696
            new Se("sparkle",      "se_sparkle",      1.00f),  // Rea4 キラキラ … 回復魔法癒しキラキラヒーリング
            new Se("rumble",       "se_rumble",       0.80f),  // ドーン。地鳴り … バーン（打撃・衝撃）
            new Se("slash",        "se_slash",        0.60f),  // 斬撃エフェクト … 横薙ぎ_大剣を力強く振り下ろす斬撃音2
            new Se("bow",          "se_bow",          1.00f),  // 弓エフェクト … 弓_「ヒュッ・シュッ・ヒュンッ」
            new Se("bell",         "se_bell",         0.80f),  // ~翌日~ … ゴーン(振り子時計の鐘、古い)
            new Se("battle_start", "se_battle_start", 0.80f),  // 戦闘前の会話の最後 … 戦闘開始音_ジャキーン
        };

        // ConversationPlayer の UI 効果音（ファイル名）
        const string AdvanceSe = "se_ui_advance";   // テキスト送り … ボタン・カーソル・操作音「ピッ」
        const string SelectSe  = "se_ui_select";    // 選択肢の決定・ログを開く … 決定クリック選択音（ピッ）
        const string CancelSe  = "se_ui_cancel";    // ログを閉じる … キャンセル音_2
        const string SkipSe    = "se_ui_skip";      // ストーリースキップ … ギューン_ストーリースキップ音

        [MenuItem("Tools/会話/会話サウンドを登録")]
        public static void Run()
        {
            var report = new StringBuilder();
            var missing = new List<string>();

            // ---- ConversationDB を探す ----
            var db = Selection.activeObject as ConversationDatabase;
            if (!db)
            {
                ConversationDatabase first = null;
                foreach (var guid in AssetDatabase.FindAssets("t:ConversationDatabase"))
                {
                    var d = AssetDatabase.LoadAssetAtPath<ConversationDatabase>(AssetDatabase.GUIDToAssetPath(guid));
                    if (!d) continue;
                    if (!first) first = d;
                    if (d.name == "ConversationDB") { db = d; break; }
                }
                if (!db) db = first;
            }
            if (!db)
            {
                EditorUtility.DisplayDialog("会話サウンドを登録", "ConversationDatabase が見つかりません。", "OK");
                return;
            }

            // ---- 音のファイルを名前で探す ----
            var clips = new Dictionary<string, AudioClip>(StringComparer.OrdinalIgnoreCase);
            var paths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string file = System.IO.Path.GetFileNameWithoutExtension(path);
                if (!file.StartsWith("bgm_", StringComparison.OrdinalIgnoreCase) &&
                    !file.StartsWith("se_", StringComparison.OrdinalIgnoreCase)) continue;
                if (clips.ContainsKey(file)) continue;
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (clip) { clips[file] = clip; paths[file] = path; }
            }

            Undo.RecordObject(db, "会話サウンドを登録");

            // ---- 空の行を消す ----
            int removed = db.bgms.RemoveAll(b => b == null || (string.IsNullOrWhiteSpace(b.name) && !b.clip));
            removed += db.ses.RemoveAll(e => e == null || (string.IsNullOrWhiteSpace(e.name) && !e.clip));

            // ---- BGM ----
            int bgmCount = 0;
            foreach (var b in Bgms)
            {
                if (!clips.TryGetValue(b.file, out var clip)) { missing.Add(b.file); continue; }
                var entry = db.bgms.Find(x => string.Equals(x.name?.Trim(), b.name, StringComparison.OrdinalIgnoreCase));
                if (entry == null) { entry = new BgmEntry(); db.bgms.Add(entry); }
                entry.name = b.name;
                entry.clip = clip;
                entry.volume = b.volume;
                entry.pitch = 1f;
                entry.loop = true;
                entry.startTime = 0f;
                entry.loopStart = b.loopEnd > 0f ? b.loopStart : 0f;
                entry.loopEnd = b.loopEnd > 0f && b.loopEnd < clip.length ? b.loopEnd : 0f;
                SetImport(paths[b.file], true);
                bgmCount++;
            }

            // ---- SE ----
            int seCount = 0;
            foreach (var s in Ses)
            {
                if (!clips.TryGetValue(s.file, out var clip)) { missing.Add(s.file); continue; }
                var entry = db.ses.Find(x => string.Equals(x.name?.Trim(), s.name, StringComparison.OrdinalIgnoreCase));
                if (entry == null) { entry = new SeEntry(); db.ses.Add(entry); }
                entry.name = s.name;
                entry.clip = clip;
                entry.volume = s.volume;
                entry.pitch = 1f;
                entry.pitchRandom = 0f;
                entry.loop = false;
                SetImport(paths[s.file], false);
                seCount++;
            }

            EditorUtility.SetDirty(db);
            AssetDatabase.SaveAssets();
            report.AppendLine($"{db.name} に BGM {bgmCount}曲・SE {seCount}個を登録しました。");
            if (removed > 0) report.AppendLine($"空の行を {removed} 行消しました。");

            // ---- 開いているシーンの ConversationPlayer に UI 効果音 ----
            foreach (var f in new[] { AdvanceSe, SelectSe, CancelSe, SkipSe })
            {
                if (!clips.ContainsKey(f)) missing.Add(f);
                else SetImport(paths[f], false);
            }
            clips.TryGetValue(AdvanceSe, out var advance);
            clips.TryGetValue(SelectSe, out var select);
            clips.TryGetValue(CancelSe, out var cancel);
            clips.TryGetValue(SkipSe, out var skip);

            int players = 0;
            foreach (var p in UnityEngine.Object.FindObjectsByType<ConversationPlayer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (EditorUtility.IsPersistent(p)) continue;   // プレハブの元データは触らない
                Undo.RecordObject(p, "会話サウンドを登録");
                if (!p.advanceSe) p.advanceSe = advance;
                if (!p.choiceSelectSe) p.choiceSelectSe = select;
                if (!p.logOpenSe) p.logOpenSe = select;
                if (!p.logCloseSe) p.logCloseSe = cancel;
                if (!p.skipSe) p.skipSe = skip;
                if (!p.database) p.database = db;
                EditorUtility.SetDirty(p);
                EditorSceneManager.MarkSceneDirty(p.gameObject.scene);
                players++;
            }
            if (players > 0)
                report.AppendLine($"開いているシーンの ConversationPlayer {players}個に UI 効果音を入れました（空の欄だけ）。シーンを保存してください。");
            else
                report.AppendLine("開いているシーンに ConversationPlayer がありません（UI 効果音は入れていません）。");

            if (missing.Count > 0)
                report.AppendLine("\n見つからなかったファイル：\n  " + string.Join("\n  ", missing));

            Debug.Log("[会話サウンド] " + report, db);
            EditorUtility.DisplayDialog("会話サウンドを登録", report.ToString(), "OK");
        }

        /// <summary>BGM は Streaming（メモリを使わない）、SE は Decompress On Load（すぐ鳴る）にする</summary>
        static void SetImport(string path, bool bgm)
        {
            var imp = AssetImporter.GetAtPath(path) as AudioImporter;
            if (!imp) return;
            var st = imp.defaultSampleSettings;
            var load = bgm ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            if (st.loadType == load) return;
            st.loadType = load;
            imp.defaultSampleSettings = st;
            imp.SaveAndReimport();
        }
    }
}
#endif
