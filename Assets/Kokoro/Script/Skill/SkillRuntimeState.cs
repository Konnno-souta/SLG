using System;
using System.Collections.Generic;

public enum SkillStat
{
    Attack,
    Magic,
    AttackDefense,
    MagicDefense,
    Speed,
    Hit,
    Evasion,
    Critical,
    MoveRange,
    MoveBlocked
}

public sealed class SkillRuntimeState
{
    private sealed class Modifier
    {
        public SkillStat Stat;
        public float Amount;
        public int ExpiresAtTurn;
    }

    [Serializable]
    public sealed class SavedModifier
    {
        public string key;
        public SkillStat stat;
        public float amount;
        public int expiresAtTurn;
    }

    [Serializable]
    public sealed class SavedValue
    {
        public string key;
        public int value;
    }

    [Serializable]
    public sealed class Snapshot
    {
        public List<SavedModifier> modifiers = new();
        public List<SavedValue> values = new();
    }

    private readonly Dictionary<string, Modifier>
        modifiers = new();

    private readonly Dictionary<string, int>
        values = new();

    public void SetModifier(
        string key,
        SkillStat stat,
        float amount,
        int expiresAtTurn = int.MaxValue)
    {
        if (string.IsNullOrWhiteSpace(key))
            throw new ArgumentException(nameof(key));

        if (float.IsNaN(amount) ||
            float.IsInfinity(amount))
        {
            throw new ArgumentOutOfRangeException(
                nameof(amount));
        }

        if (expiresAtTurn < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(expiresAtTurn));
        }

        modifiers[key] = new Modifier
        {
            Stat = stat,
            Amount = amount,
            ExpiresAtTurn = expiresAtTurn
        };
    }

    public float GetModifier(SkillStat stat)
    {
        float result = 0f;

        foreach (Modifier modifier in modifiers.Values)
        {
            if (modifier.Stat == stat)
                result += modifier.Amount;
        }

        return result;
    }

    public bool RemoveModifier(string key)
    {
        return modifiers.Remove(key);
    }

    public void ExpireAtTurn(int turn)
    {
        List<string> keys = new();

        foreach (var pair in modifiers)
        {
            if (pair.Value.ExpiresAtTurn != int.MaxValue &&
                pair.Value.ExpiresAtTurn <= turn)
            {
                keys.Add(pair.Key);
            }
        }

        foreach (string key in keys)
        {
            modifiers.Remove(key);
        }
    }

    public int GetValue(
        string key,
        int defaultValue = 0)
    {
        return values.TryGetValue(key, out int value)
            ? value
            : defaultValue;
    }

    public void SetValue(string key, int value)
    {
        values[key] = value;
    }

    public bool RemoveValue(string key)
    {
        return values.Remove(key);
    }

    public bool HasState =>
        modifiers.Count != 0 ||
        values.Count != 0;

    public void Clear()
    {
        modifiers.Clear();
        values.Clear();
    }

    // スキル状態の保存
    public Snapshot CaptureSnapshot()
    {
        Snapshot snapshot = new Snapshot();

        foreach (var pair in modifiers)
        {
            snapshot.modifiers.Add(new SavedModifier
            {
                key = pair.Key,
                stat = pair.Value.Stat,
                amount = pair.Value.Amount,
                expiresAtTurn = pair.Value.ExpiresAtTurn
            });
        }

        foreach (var pair in values)
        {
            snapshot.values.Add(new SavedValue
            {
                key = pair.Key,
                value = pair.Value
            });
        }

        return snapshot;
    }

    // 保存データの検証
    public static bool ValidateSnapshot(Snapshot snapshot)
    {
        // 旧セーブデータとの互換性
        if (snapshot == null)
            return true;

        if (snapshot.modifiers == null ||
            snapshot.values == null)
        {
            return false;
        }

        HashSet<string> modifierKeys = new();
        HashSet<string> valueKeys = new();

        foreach (SavedModifier item in snapshot.modifiers)
        {
            if (item == null ||
                string.IsNullOrWhiteSpace(item.key) ||
                !modifierKeys.Add(item.key) ||
                !Enum.IsDefined(typeof(SkillStat), item.stat) ||
                float.IsNaN(item.amount) ||
                float.IsInfinity(item.amount) ||
                item.expiresAtTurn < 1)
            {
                return false;
            }
        }

        foreach (SavedValue item in snapshot.values)
        {
            if (item == null ||
                string.IsNullOrWhiteSpace(item.key) ||
                !valueKeys.Add(item.key))
            {
                return false;
            }
        }

        return true;
    }

    // スキル状態の復元
    public bool TryRestoreSnapshot(Snapshot snapshot)
    {
        if (!ValidateSnapshot(snapshot))
            return false;

        Clear();

        if (snapshot == null)
            return true;

        foreach (SavedModifier item in snapshot.modifiers)
        {
            SetModifier(
                item.key,
                item.stat,
                item.amount,
                item.expiresAtTurn);
        }

        foreach (SavedValue item in snapshot.values)
        {
            SetValue(item.key, item.value);
        }

        return true;
    }
}