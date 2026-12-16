
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 現在のクラスの攻撃範囲を計算する。
/// 縦横の移動距離を基準とする。
/// </summary>
public static class AttackRangeCalculator
{
    public static HashSet<Vector2Int> Calculate(
        BattleGrid grid,
        Vector2Int origin,
        UnitBattleStats stats)
    {
        HashSet<Vector2Int> result =
            new HashSet<Vector2Int>();

        if (grid == null || stats == null)
        {
            return result;
        }

        if (!grid.IsInside(origin))
        {
            return result;
        }

        string rangeType =
            (stats.RangeType ?? "")
            .Trim()
            .ToLowerInvariant();

        // 対応するクラスの確認
        switch (rangeType)
        {
            case "braver":
            case "trident":
            case "spartan":
            case "phalanx":
            case "cavalier":
            case "artemis":
            case "light sorcerer":
            case "dark wizard":
                break;

            default:
                Debug.LogWarning(
                    $"未対応のRangeType: {rangeType}"
                );

                return result;
        }

        // 現在のクラスの射程を取得
        int minRange =
            Mathf.Max(1, stats.MinAttackRange);

        int maxRange =
            stats.MaxAttackRange;

        if (maxRange < minRange)
        {
            return result;
        }

        // 射程内の全マスを確認
        for (int x = -maxRange; x <= maxRange; x++)
        {
            for (int y = -maxRange; y <= maxRange; y++)
            {
                // マンハッタン距離
                int distance =
                    Mathf.Abs(x) + Mathf.Abs(y);

                // 最低射程・最大射程の判定
                if (distance < minRange ||
                    distance > maxRange)
                {
                    continue;
                }

                Vector2Int target =
                    origin + new Vector2Int(x, y);

                // マップ外の座標を除外
                if (!grid.IsInside(target))
                {
                    continue;
                }

                result.Add(target);
            }
        }

        return result;
    }

    /// <summary>
    /// 指定座標が攻撃範囲内か確認する。
    /// </summary>
    public static bool Contains(
        HashSet<Vector2Int> range,
        Vector2Int position)
    {
        return range != null &&
               range.Contains(position);
    }
}
