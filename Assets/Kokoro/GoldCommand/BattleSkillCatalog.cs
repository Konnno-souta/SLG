using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEngine;

namespace Twilight.BattleUI
{
    // 説明データと発動処理は別管理。名前や登録順で技を推測しない。
    public sealed class BattleSkillCatalog
    {
        public readonly struct Entry
        {
            public readonly string Name;
            public readonly string Explanation;
            public readonly string RuntimeId;
            public readonly string LimitKey;

            public Entry(string name, string explanation, string runtimeId, string limitKey = null)
            {
                Name = name;
                Explanation = explanation;
                RuntimeId = runtimeId;
                LimitKey = limitKey;
            }
        }

        readonly Dictionary<string, Entry> unique = new();
        readonly Dictionary<string, SortedDictionary<int, Entry>> byClass = new();

        // C = CharaSkill_ID、L = ClassSkill_ID。同じ番号でも区別する。
        public BattleSkillCatalog(TextAsset characters, TextAsset classes, TextAsset bindings)
        {
            var links = new Dictionary<string, CsvRow>();
            foreach (var row in CsvReader.Read(bindings, "Key"))
            {
                string key = row.Get("Key");
                if (key.Length == 0 || links.ContainsKey(key))
                    throw new FormatException($"SkillBindings のキーを確認してください。{key}");
                links.Add(key, row);
            }

            ReadTable(characters, false, links);
            ReadTable(classes, true, links);
        }

        void ReadTable(TextAsset file, bool isClass, Dictionary<string, CsvRow> links)
        {
            string stem = isClass ? "ClassSkill" : "CharaSkill";
            string keyColumn = stem + "_ID";
            string ownerColumn = isClass ? "CL_ID" : "Character_ID";
            var usedIds = new HashSet<int>();

            foreach (var row in CsvReader.Read(file, keyColumn))
            {
                string raw = row.Get(keyColumn);
                // ClassSkill の末尾には別の表がある。技能の行として取り込まない。
                if (raw == "補足" || raw == "CL_ID") break;
                if (raw.Length == 0) continue;

                int id = row.GetInt(keyColumn);
                string owner = row.Get(ownerColumn);
                string title = row.Get(stem + "_Name");
                if (id < 1 || !usedIds.Add(id) || string.IsNullOrEmpty(title) ||
                    !int.TryParse(owner, out int ownerId) || ownerId < 1)
                    throw new FormatException($"{file.name} の {row.LineNumber} 行目に不正な戦技があります。");

                string key = (isClass ? "L" : "C") + id;
                links.TryGetValue(key, out var link);
                string description = link?.Get("CurrentExplanation");
                if (string.IsNullOrEmpty(description)) description = row.Get("Explanation");

                var entry = new Entry(title, Format(description), link?.Get("RuntimeId") ?? "", key);
                BattleSkillLimits.Bind(key, entry.RuntimeId);
                if (isClass)
                {
                    if (!byClass.TryGetValue(owner, out var list))
                        byClass.Add(owner, list = new SortedDictionary<int, Entry>());
                    list.Add(id, entry);
                    if (list.Count > 2)
                        throw new FormatException($"クラス {owner} の戦技が2件を超えています。");
                }
                else
                {
                    if (unique.ContainsKey(owner))
                        throw new FormatException($"キャラ {owner} の固有戦技が重複しています。");
                    unique.Add(owner, entry);
                }
            }
        }

        public Entry[] Get(string characterId, string currentClassId)
        {
            var rows = new Entry[3];
            if (characterId != null) unique.TryGetValue(characterId, out rows[0]);
            if (currentClassId != null && byClass.TryGetValue(currentClassId, out var list))
            {
                int index = 1;
                foreach (Entry item in list.Values) rows[index++] = item;
            }
            return rows;
        }

        static string Format(string text)
        {
            text = text.Replace("n/", "\n").Replace("/n", "\n").Replace("\\n", "\n");
            return Regex.Replace(text, @"\[([^\[\]\r\n]+)\]", "<color=#FFE18F>$1</color>");
        }
    }
}

