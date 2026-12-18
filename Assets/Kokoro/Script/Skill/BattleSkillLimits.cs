using System;
using System.Collections.Generic;
using UnityEngine;

// UnitState は戦闘ごとに生成される。昼夜切替では同じ残数を維持する。
public static class BattleSkillLimits
{
    static readonly Dictionary<string,int> caps = new();
    static readonly Dictionary<string,string> keys = new();
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<UnitState,Dictionary<string,int>> used = new();

    static BattleSkillLimits()
    {
        Read("CharaSkill", "C");
        Read("ClassSkill", "L");
        Bind("C1","clan.saihai");
        Bind("C2","millard.charge");
        Bind("C3","bit.heal");
        Bind("C4","rion.rengeki");
        Bind("C5","air.carry");
        Bind("C6","ray.debuff");
        Bind("C7","karma.block");
    }

    static void Read(string stem, string prefix)
    {
        try
        {
            var asset = Resources.Load<TextAsset>(stem + "_Limit");
            if (!asset) throw new InvalidOperationException(stem + "_Limit.csv がありません");
            string column = stem + "_ID";
            foreach (var row in CsvReader.Read(asset, column))
            {
                if (string.IsNullOrWhiteSpace(row.Get(column))) continue;
                int id = row.GetInt(column);
                int cap = row.GetInt("Limit");
                if (id < 1 || cap < 0) throw new FormatException(asset.name + " 行 " + row.LineNumber);
                caps.Add(prefix + id, cap);
            }
        }
        catch (Exception e) { Debug.LogException(e); }
    }

    public static void Bind(string key, string id)
    {
        if (!string.IsNullOrEmpty(id)) keys[id] = key;
    }

    static int Count(UnitState state, string key)
    {
        return state != null && used.TryGetValue(state, out var counts)
            && counts.TryGetValue(key, out int n) ? n : 0;
    }

    public static bool Empty(UnitState state, string id)
    {
        return id != null && keys.TryGetValue(id, out var key)
            && caps.TryGetValue(key, out int cap) && Count(state,key) >= cap;
    }

    public static void Spend(UnitState state, string id)
    {
        if (state == null || id == null || !keys.TryGetValue(id, out var key)
            || !caps.ContainsKey(key)) return;
        var counts = used.GetOrCreateValue(state);
        counts[key] = Count(state,key) + 1;
    }

    public static string Label(UnitState state, string key)
    {
        if (key == null || !caps.TryGetValue(key, out int cap)) return "";
        return $"残り {Mathf.Max(0,cap - Count(state,key))}/{cap} 回";
    }
}
