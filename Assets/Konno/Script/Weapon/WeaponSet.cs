using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// クラスの種類(Class.csv の RangeType: Braver / Trident など)ごとに、右手・左手に持たせる武器と持ち方を決める表。
/// ユニットの UnitWeaponHolder がこれを見て、今のクラスの武器を手に付ける(昼夜でクラスが変わると持ち替える)。
/// 作り方: Tools > SLG > ユニットに武器を持たせる設定をする(この表とユニットの設定をまとめて作る)
/// ※このファイルは Editor フォルダに入れないこと(ゲーム中に使うため)。
/// </summary>
[CreateAssetMenu(menuName = "SLG/武器セット", fileName = "WeaponSet")]
public sealed class WeaponSet : ScriptableObject
{
    /// <summary>攻撃したときの武器の動き。Auto は武器の名前から決める。</summary>
    public enum Motion
    {
        Auto,
        Slash,   // 振りかぶって斬る(剣・斧)
        Thrust,  // 引いて突く(槍)
        Bow,     // 放った反動(弓)
        Staff,   // 掲げて振る(杖)
        Book,    // 浮き上がって回る(魔導書)
        Shield,  // 前に押し出す(盾)
        None,
    }

    [Serializable]
    public sealed class Grip
    {
        [Tooltip("持たせる武器のプレハブ。空なら何も持たない")]
        public GameObject prefab;

        [Tooltip("手のボーンから見た位置(m)")]
        public Vector3 position;

        [Tooltip("手のボーンから見た向き(度)")]
        public Vector3 rotation;

        [Tooltip("大きさ(倍率)")]
        public float scale = 1f;

        [Tooltip("攻撃したときの動き。Auto なら武器の名前から決める")]
        public Motion motion = Motion.Auto;

        [Tooltip("攻撃の動きで回す中心(手の位置から見た位置。握っている所)")]
        public Vector3 pivot;
    }

    [Serializable]
    public sealed class Entry
    {
        [Tooltip("Class.csv の RangeType(攻撃範囲タイプ)。例: Braver")]
        public string rangeType;

        [Tooltip("メモ(どのクラスか)")]
        public string memo;

        public Grip rightHand = new Grip();
        public Grip leftHand = new Grip();
    }

    [SerializeField] private List<Entry> entries = new List<Entry>();

    public IReadOnlyList<Entry> Entries => entries;

    /// <summary>RangeType に合う行を探す(大文字小文字・前後の空白は無視)。無ければ null。</summary>
    public Entry Find(string rangeType)
    {
        if (string.IsNullOrWhiteSpace(rangeType)) return null;
        string key = rangeType.Trim();
        foreach (Entry e in entries)
            if (e != null && string.Equals(e.rangeType?.Trim(), key, StringComparison.OrdinalIgnoreCase))
                return e;
        return null;
    }

    // 新しく作ったときの初期の表(Class.csv の8種類)
    private void Reset()
    {
        entries = new List<Entry>
        {
            new Entry { rangeType = "Braver", memo = "ブレイバー・剣士: 剣" },
            new Entry { rangeType = "Trident", memo = "トライデント・槍兵: 槍" },
            new Entry { rangeType = "Spartan", memo = "スパルタン・拳闘士: 篭手(まだ無い)" },
            new Entry { rangeType = "Phalanx", memo = "ファランクス・重装兵: 槍+盾" },
            new Entry { rangeType = "Cavalier", memo = "パラディン・聖騎士兵: 剣+盾" },
            new Entry { rangeType = "Artemis", memo = "アルテミス・弓兵: 弓(左手)" },
            new Entry { rangeType = "Light Sorcerer", memo = "ライトソーサラー・白魔導士: 杖" },
            new Entry { rangeType = "Dark Wizard", memo = "ダークウィザード・黒魔導士: 魔導書(左手)" },
        };
    }

#if UNITY_EDITOR
    /// <summary>エディタ用: 持ち方(位置・向き・大きさ)を書き込む。</summary>
    public bool EditorSetGrip(string rangeType, bool right, Vector3 position, Vector3 rotation, float scale)
    {
        Entry e = Find(rangeType);
        if (e == null) return false;
        UnityEditor.Undo.RecordObject(this, "武器の持ち方を保存");
        Grip g = right ? e.rightHand : e.leftHand;
        g.position = position;
        g.rotation = rotation;
        g.scale = scale;
        UnityEditor.EditorUtility.SetDirty(this);
        return true;
    }

    /// <summary>エディタ用: 初期の表を作り直す(中身は消える)。</summary>
    public void EditorResetTable() => Reset();
#endif
}
