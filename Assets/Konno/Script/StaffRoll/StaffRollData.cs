using System;
using System.Collections.Generic;
using UnityEngine;

namespace StaffRoll
{
    public enum EntryType
    {
        RoleAndNames, // 役職 + 名前
        Text,         // 1行テキスト
        Image,        // ロゴなどの画像
        Space         // 空白
    }

    /// <summary>画像を置く位置</summary>
    public enum ImageAlign
    {
        Center, // 真ん中
        Left,   // 左側
        Right   // 右側
    }

    /// <summary>文字のまとまりの横に置く画像の、上下の位置</summary>
    public enum SideImageVertical
    {
        Center, // まとまりの上下の真ん中
        Top,    // まとまりの上の端にそろえる
        Bottom  // まとまりの下の端にそろえる
    }

    /// <summary>文字の横（左か右）に置く画像1枚分の設定</summary>
    [Serializable]
    public class SideImage
    {
        [Tooltip("画像（空なら無し）")]
        public Sprite image;
        [Tooltip("画像の大きさ (px)")]
        public Vector2 size = new Vector2(320, 320);
        [Tooltip("画面の中心から画像の中心までの距離 (px)。大きいほど文字から離れる")]
        public float distance = 450f;
        [Tooltip("位置のずれ (px)。X プラスで外側、Y プラスで上（上下は文字のまとまりの真ん中が基準）")]
        public Vector2 offset = Vector2.zero;
        [Tooltip("画像を左右反転する")]
        public bool flipX = false;
        [Tooltip("オン: 画像の高さぶん場所を取る（前後の項目と重ならない） / オフ: 場所を取らず、画像は前後の項目の横まではみ出す（名前の間隔はそのまま）")]
        public bool reserveHeight = true;
        [Tooltip("上下の位置。左を Bottom・右を Top のようにすると、左右で斜めにずれて交互に出る")]
        public SideImageVertical vertical = SideImageVertical.Center;

        public bool Has => image != null;
    }

    [Serializable]
    public class StaffRollEntry
    {
        public EntryType type = EntryType.RoleAndNames;

        [Tooltip("役職名（RoleAndNames用）")]
        public string role;

        [Tooltip("名前やテキスト。複数名は改行で区切る")]
        [TextArea(1, 8)] public string names;

        [Tooltip("Image用")]
        public Sprite image;
        public Vector2 imageSize = new Vector2(400, 200);
        [Tooltip("Image用：置く位置（真ん中・左側・右側）")]
        public ImageAlign imageAlign = ImageAlign.Center;
        [Tooltip("Image用：位置のずれ (px)。X プラスで右、Y プラスで上")]
        public Vector2 imageOffset = Vector2.zero;
        [Tooltip("Image用：オンなら場所を取らずに、この後の文字の横に並べて流す（左側・右側の時に使う）")]
        public bool imageBesideText = false;

        [Tooltip("Space用の高さ(px)")]
        public float spaceHeight = 60f;

        [Tooltip("0以下ならプレイヤー側のデフォルトサイズ")]
        public float fontSizeOverride = 0f;

        [Header("この項目の両サイドに出す画像（空の側は無し）")]
        [Tooltip("この項目の文字の左側に置く画像")]
        public SideImage leftImage = new SideImage();
        [Tooltip("この項目の文字の右側に置く画像")]
        public SideImage rightImage = new SideImage();

        public bool HasSideImage => (leftImage != null && leftImage.Has) || (rightImage != null && rightImage.Has);
    }

    [Serializable]
    public class StaffRollSection
    {
        [Tooltip("セクション見出し（空なら非表示）")]
        public string title;

        public List<StaffRollEntry> entries = new List<StaffRollEntry>();

        [Tooltip("このセクション後の余白。負の値ならプレイヤー側のデフォルト")]
        public float spacingAfter = -1f;

        [Header("セクション全体（見出し〜最後の名前）の両サイドに出す画像（空の側は無し）")]
        [Tooltip("セクションの文字の左側に置く画像")]
        public SideImage leftImage = new SideImage();
        [Tooltip("セクションの文字の右側に置く画像")]
        public SideImage rightImage = new SideImage();
        [Tooltip("この画像を、このセクションから何セクション分の横に並べるか（1 でこのセクションだけ、3 なら次の2つのセクションまでまとめて、その真ん中に置く）")]
        [Min(1)] public int sideImageSpan = 1;

        public bool HasSideImage => (leftImage != null && leftImage.Has) || (rightImage != null && rightImage.Has);
    }

    [CreateAssetMenu(menuName = "StaffRoll/Staff Roll Data", fileName = "StaffRollData")]
    public class StaffRollData : ScriptableObject
    {
        public List<StaffRollSection> sections = new List<StaffRollSection>();

        [Header("最後に表示するもの（空なら無し）")]
        public Sprite finalImage;
        public Vector2 finalImageSize = new Vector2(600, 300);
        public string finalText = "Thank you for playing!";

        /// <summary>
        /// テキスト形式からデータを生成する。
        ///   # 見出し          … セクション開始
        ///   役職: 名前A, 名前B … 役職と名前（, や 、 で複数名）
        ///   役職:             … 名前を次行以降にインデントして列挙
        ///     名前A
        ///   ただの行          … テキスト
        ///   ---  / --- 120    … 空白（数値で高さ指定）
        ///   ! 最後のテキスト  … ラストに中央表示する文字
        ///   // コメント
        /// </summary>
        public static StaffRollData FromText(string source)
        {
            var data = CreateInstance<StaffRollData>();
            data.finalText = "";
            StaffRollSection current = null;
            StaffRollEntry lastRoleEntry = null;

            var lines = source.Replace("\r", "").Split('\n');
            foreach (var raw in lines)
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("//")) continue;

                bool indented = raw.Length > 0 && (raw[0] == ' ' || raw[0] == '\t' || raw[0] == '　');

                // インデント行 → 直前の役職に名前を追加
                if (indented && lastRoleEntry != null)
                {
                    lastRoleEntry.names = string.IsNullOrEmpty(lastRoleEntry.names)
                        ? line
                        : lastRoleEntry.names + "\n" + line;
                    continue;
                }
                lastRoleEntry = null;

                if (line.StartsWith("#"))
                {
                    current = new StaffRollSection { title = line.Substring(1).Trim() };
                    data.sections.Add(current);
                    continue;
                }

                if (line.StartsWith("!"))
                {
                    data.finalText = line.Substring(1).Trim();
                    continue;
                }

                if (current == null)
                {
                    current = new StaffRollSection { title = "" };
                    data.sections.Add(current);
                }

                if (line.StartsWith("---"))
                {
                    var entry = new StaffRollEntry { type = EntryType.Space };
                    if (float.TryParse(line.Substring(3).Trim(), out var h)) entry.spaceHeight = h;
                    current.entries.Add(entry);
                    continue;
                }

                int idx = line.IndexOf(':');
                if (idx < 0) idx = line.IndexOf('：');

                if (idx > 0)
                {
                    var role = line.Substring(0, idx).Trim();
                    var rest = line.Substring(idx + 1);
                    var names = rest.Split(new[] { ',', '、' }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < names.Length; i++) names[i] = names[i].Trim();

                    var entry = new StaffRollEntry
                    {
                        type = EntryType.RoleAndNames,
                        role = role,
                        names = string.Join("\n", names)
                    };
                    current.entries.Add(entry);
                    lastRoleEntry = entry;
                }
                else
                {
                    current.entries.Add(new StaffRollEntry { type = EntryType.Text, names = line });
                }
            }
            return data;
        }
    }
}