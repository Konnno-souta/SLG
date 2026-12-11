using UnityEngine;

/// <summary>
/// Inspector に日本語の名前・説明・スライダーを出すための印。
/// [StatLabel("縞の数", 0.5f, 12f, "説明")] のように付ける。描画は Editor/StatLabelDrawer.cs。
/// </summary>
public class StatLabelAttribute : PropertyAttribute
{
    public readonly string label;
    public readonly string tip;
    public readonly bool hasRange;
    public readonly float min, max;

    public StatLabelAttribute(string label, string tip = null)
    {
        this.label = label; this.tip = tip;
    }

    public StatLabelAttribute(string label, float min, float max, string tip = null)
    {
        this.label = label; this.tip = tip;
        hasRange = true; this.min = min; this.max = max;
    }
}
