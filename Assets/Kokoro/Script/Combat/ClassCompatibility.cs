
using System;
using System.Collections.Generic;
using UnityEngine;

// クラス相性の種類
public enum ClassCompatibilityType
{
    Advantage,
    Neutral,
    Disadvantage
}

/// <summary>
/// クラス相性CSVの読み込みと相性判定を担当。
/// </summary>
public static class ClassCompatibility
{
    private const string ResourcePath =
        "Class_Compatibility";

    private static bool loadAttempted;
    private static bool isLoaded;

    // 攻撃側と防御側の組み合わせを保存
    private static readonly Dictionary<
        (string Attack, string Defense),
        ClassCompatibilityType> table = new();

    // RangeTypeから正式なクラス名へ変換
    private static readonly Dictionary<string, string>
        classNames = new(StringComparer.OrdinalIgnoreCase)
    {
        { "Braver", "ブレイバー" },
        { "Trident", "トライデント" },
        { "Artemis", "アルテミス" },
        { "Spartan", "スパルタン" },
        { "Cavalier", "パラディン" },
        { "Phalanx", "ファランクス" },
        { "Light Sorcerer", "ライトソーサラー" },
        { "Dark Wizard", "ダークウィザード" }
    };

    // Play開始時にデータを初期化
    [RuntimeInitializeOnLoadMethod(
        RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetData()
    {
        table.Clear();

        loadAttempted = false;
        isLoaded = false;
    }

    // ========================================
    // CSV読み込み
    // ========================================

    private static bool EnsureLoaded()
    {
        if (loadAttempted)
        {
            return isLoaded;
        }

        loadAttempted = true;

        TextAsset csv =
            Resources.Load<TextAsset>(ResourcePath);

        if (csv == null)
        {
            Debug.LogError(
                "Class_Compatibility.csvが" +
                "Resources内に見つかりません。"
            );

            return false;
        }

        try
        {
            HashSet<string> validNames =
                new HashSet<string>(classNames.Values);

            foreach (CsvRow row in CsvReader.Read(
                csv, "AttackClass"))
            {
                string attackClass =
                    row.Get("AttackClass");

                string defenseClass =
                    row.Get("DefenseClass");

                string compatibility =
                    row.Get("Compatibility")
                    .ToUpperInvariant();

                // クラス名の確認
                if (!validNames.Contains(attackClass) ||
                    !validNames.Contains(defenseClass))
                {
                    throw new FormatException(
                        $"未対応のクラス名：{attackClass}" +
                        $" → {defenseClass}"
                    );
                }

                ClassCompatibilityType type;

                switch (compatibility)
                {
                    case "ADVANTAGE":

                        type =
                            ClassCompatibilityType.Advantage;
                        break;

                    case "DISADVANTAGE":

                        type =
                            ClassCompatibilityType.Disadvantage;
                        break;

                    case "NEUTRAL":

                        type =
                            ClassCompatibilityType.Neutral;
                        break;

                    default:

                        throw new FormatException(
                            $"不正な相性：{compatibility}"
                        );
                }

                // 相性を登録
                var key = (attackClass, defenseClass);

                if (table.ContainsKey(key))
                {
                    throw new FormatException(
                        $"相性の重複：{attackClass}" +
                        $" → {defenseClass}"
                    );
                }

                table.Add(key, type);
            }

            // 8クラス×8クラスの確認
            int expectedCount =
                classNames.Count * classNames.Count;

            if (table.Count != expectedCount)
            {
                throw new FormatException(
                    $"相性データ数が不正です。" +
                    $"{table.Count}/{expectedCount}"
                );
            }

            isLoaded = true;

            Debug.Log(
                $"【クラス相性】" +
                $"{table.Count}件の読み込みに成功しました。"
            );
        }
        catch (Exception ex)
        {
            table.Clear();

            isLoaded = false;

            Debug.LogError(
                $"【クラス相性】読み込み失敗\n" +
                ex.Message
            );
        }

        return isLoaded;
    }

    // ========================================
    // クラス名を取得
    // ========================================

    public static bool TryGetClassName(
        UnitBattleStats stats,
        out string className)
    {
        className = null;

        if (stats == null ||
            string.IsNullOrWhiteSpace(stats.RangeType))
        {
            return false;
        }

        return classNames.TryGetValue(
            stats.RangeType.Trim(),
            out className
        );
    }

    // ========================================
    // 攻撃側と防御側の相性判定
    // ========================================

    public static bool TryGet(
        UnitBattleStats attacker,
        UnitBattleStats defender,
        out ClassCompatibilityType result)
    {
        result = ClassCompatibilityType.Neutral;

        if (!EnsureLoaded())
        {
            return false;
        }

        if (!TryGetClassName(
                attacker, out string attackClass) ||
            !TryGetClassName(
                defender, out string defenseClass))
        {
            return false;
        }

        return table.TryGetValue(
            (attackClass, defenseClass),
            out result
        );
    }
}
