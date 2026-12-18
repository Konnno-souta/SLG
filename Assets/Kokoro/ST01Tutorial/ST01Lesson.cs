using System;
using System.Collections.Generic;
using UnityEngine;

namespace Twilight.Training
{
    internal enum Step
    {
        Talk, PickClan, MoveClan, WalkClan, Attack, Target, Exchange,
        PickBit, MoveBit, WalkBit, Skill, HealSkill, Preview, Heal, Restore, Finish
    }

    internal enum Focus { Clan, Bit, Millard, Enemy, ClanStop, BitStop, Duel, Pair, Team }

    internal sealed class Cue
    {
        public Step step;
        public Focus focus;
        public int id;
        public string prompt, detail, name, text, design, reaction;
        public bool Moving => step == Step.MoveClan || step == Step.MoveBit;
        public bool Menu => step == Step.Attack || step == Step.Skill || step == Step.HealSkill;
        public bool Automatic => step == Step.WalkClan || step == Step.WalkBit ||
                                 step == Step.Exchange || step == Step.Restore;
        public int GoalRow => step == Step.Skill ? 1 : 0;
    }

    internal static class ST01Lesson
    {
        // セリフは追加・削除可能。攻撃や移動を途中から呼ばないように手順を検査。
        static readonly Step[] order = {
            Step.PickClan, Step.MoveClan, Step.WalkClan, Step.Attack, Step.Target, Step.Exchange,
            Step.PickBit, Step.MoveBit, Step.WalkBit, Step.Skill, Step.HealSkill,
            Step.Preview, Step.Heal, Step.Restore, Step.Finish
        };

        public static List<Cue> Load(TextAsset dialogue, TextAsset flow)
        {
            var lines = new Dictionary<int, CsvRow>();
            foreach (var row in CsvReader.Read(dialogue, "Stage_ID"))
            {
                if (row.Get("Stage_ID") != "1") continue;
                int id;
                try { id = row.GetInt("TutoText＿ID"); } // 配布CSVは全角アンダーバー
                catch (FormatException) { id = row.GetInt("TutoText_ID"); }
                if (lines.ContainsKey(id)) throw new FormatException($"ST01 会話ID {id} が重複しています。");
                lines.Add(id, row);
            }

            int next = 0;
            var result = new List<Cue>();
            foreach (var row in CsvReader.Read(flow, "Step"))
            {
                string label = row.Get("Step");
                if (!Enum.TryParse(label, out Step step) || !Enum.TryParse(row.Get("Focus"), out Focus focus)
                    || !Enum.IsDefined(typeof(Focus), focus) || next >= order.Length)
                    throw new FormatException($"ST01Guide {row.LineNumber} 行目の Step / Focus が不正です。");
                var cue = new Cue { step = step, focus = focus, prompt = row.Get("Prompt"),
                                    detail = Breaks(row.Get("Detail")).Replace("A で","B で").Replace("A を","B を") };
                if (row.Get("Line") != "")
                {
                    cue.id = row.GetInt("Line");
                    if (!lines.TryGetValue(cue.id, out CsvRow line))
                        throw new FormatException($"ST01 会話ID {cue.id} がありません。");
                    cue.name = line.Get("Chara_ID");
                    cue.design = line.Get("2D_ilust_ID");
                    cue.reaction = line.Get("Reaction_ID");
                    cue.text = Breaks(line.Get("Text"));
                }

                if (step == Step.Talk)
                {
                    if (string.IsNullOrEmpty(cue.text) || cue.id == 15 || cue.id == 16)
                        throw new FormatException($"会話ID {cue.id} は空欄または演出指示です。");
                }
                else
                {
                    if (step != order[next])
                        throw new FormatException($"ST01Guide {row.LineNumber} 行目は {order[next]} が必要です。");
                    if (!cue.Automatic && string.IsNullOrEmpty(cue.prompt))
                        throw new FormatException($"{label} の案内文がありません。");
                    next++;
                }
                result.Add(cue);
            }
            if (next != order.Length) throw new FormatException("ST01 の操作手順が不足しています。");
            return result;
        }

        static string Breaks(string s) =>
            s.Replace("/n", "\n").Replace("n/", "\n").Replace("\\n", "\n");
    }
}
