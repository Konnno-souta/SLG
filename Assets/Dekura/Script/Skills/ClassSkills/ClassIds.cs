// クラス識別。クラススキルの所有判定を1か所にまとめる。
// UnitBattleStats.CurrentClass(朝夜で切り替わる)を見るので、
// クラスが変わればスキルも自動で切り替わる。
public static class ClassIds
{
    // TODO: Class.csv の Id または Name に合わせる(仮の値。CSVの表記)
    public const string Braver = "ブレイバー";
    public const string Trident = "トライデント";
    public const string Artemis = "ルテミス";          // 表は「ルテミス」。アルテミスの誤記なら要確認
    public const string Spartan = "スパルタン";
    public const string Paladin = "パラディン";
    public const string Phalanx = "ファランクス";
    public const string LightSorcerer = "ライトソーサラー";
    public const string DarkWizard = "ダークウィザード";

    // Class の Id か Name(前後の全角・半角空白は無視)が一致すれば所有
    public static bool IsClass(UnitView u, string id)
    {
        if (u == null || u.State == null || u.State.CombatStats == null)
        {
            return false;
        }

        UnitBattleStats s = u.State.CombatStats;

        return Same(s.CurrentClassId, id) || Same(s.CurrentClassName, id);
    }

    private static bool Same(string a, string b) =>
        a != null && b != null && a.Trim() == b.Trim();
}
