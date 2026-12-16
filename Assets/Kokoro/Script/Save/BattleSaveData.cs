using System;
using System.Collections.Generic;

[Serializable]
public sealed class BattleSaveData
{
    public int version = 1;

    public string savedAtUtc;

    // ステージ情報
    public string stageId;

    public int gridWidth;
    public int gridHeight;

    // ターン情報
    public int turnNumber;

    public string battlePhase;

    public string classMode;

    // 全ユニットの保存情報
    public List<BattleSavedUnit> units =
        new List<BattleSavedUnit>();
}

[Serializable]
public sealed class BattleSavedUnit
{
    // ユニット識別
    public string spawnId;

    public string characterId;

    public string team;

    // 座標・移動力
    public int x;

    public int y;

    public int moveRange;

    // HP
    public int currentHP;

    public int maxHP;

    // 行動状態
    public bool hasMoved;

    public bool hasActed;

    // 現在のクラス
    public string currentClassId;

    // スキル状態
    public SkillRuntimeState.Snapshot skillState;
}