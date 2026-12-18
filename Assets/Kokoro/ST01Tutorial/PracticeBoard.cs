using System;
using System.Collections.Generic;
using System.Collections;
using UnityEngine;

namespace Twilight.Training
{
    // 戦闘演出と既存HUDを使うため、一時的なHPと座標を本物のユニットに適用し、終了時に元に戻す。
    internal sealed class PracticeBoard
    {
        public readonly BattleGrid grid;
        public readonly UnitView clan, bit, millard, enemy;
        public readonly Vector3 clanHome, bitHome, enemyHome;
        public readonly List<Vector2Int> clanPath, bitPath;
        public readonly HashSet<Vector2Int> clanRange, bitRange;
        public readonly Vector2Int enemyTile;
        public readonly int hit, counter;
        public int clanHP, enemyHP;
        public int ClanMax { get; }
        public int EnemyMax { get; }
        readonly Vector2Int clanStart, bitStart, enemyStart;
        readonly Quaternion clanRotation, bitRotation, enemyRotation;
        readonly Dictionary<UnitView,int> originalHP = new Dictionary<UnitView,int>();
        public Vector2Int ClanStop => clanPath[clanPath.Count - 1];
        public Vector2Int BitStop => bitPath[bitPath.Count - 1];

        static UnitView Require(IReadOnlyList<UnitView> units, string id, UnitTeam team)
        {
            foreach (var u in units)
                if (BattleUnitLife.IsAlive(u) && u.State.Team == team && u.State.CombatStats.CharacterId == id)
                    return u;
            throw new InvalidOperationException($"ST01 の Character_ID {id} が見つかりません。");
        }

        public PracticeBoard(ST01Tutorial cfg)
        {
            grid = cfg.grid;
            var units = cfg.turn.BattleUnits;
            clan = Require(units, "1", UnitTeam.Ally);
            bit = Require(units, "3", UnitTeam.Ally);
            millard = Require(units, "2", UnitTeam.Ally);
            enemy = Require(units, cfg.archerId, UnitTeam.Enemy);
            clanHome = clan.transform.position;
            bitHome = bit.transform.position;
            enemyHome = enemy.transform.position;
            clanStart=clan.State.Position; bitStart=bit.State.Position; enemyStart=enemy.State.Position;
            clanRotation=clan.transform.rotation; bitRotation=bit.transform.rotation; enemyRotation=enemy.transform.rotation;
            foreach (var u in units)
                if (u && u.State != null && u.State.CombatStats != null)
                    originalHP[u]=u.State.CombatStats.CurrentHP;
            ClanMax=originalHP[clan]; EnemyMax=originalHP[enemy];
            clanHP = ClanMax;
            enemyHP = EnemyMax;
            hit = cfg.shotDamage;
            counter = cfg.counterDamage;
            if (hit <= 0 || counter <= 0 || enemyHP <= hit || clanHP <= counter)
                throw new InvalidOperationException("練習のダメージは 1 以上、現在 HP 未満に設定してください。");

            Vector2Int a = clan.State.Position, b = bit.State.Position;
            var others = new HashSet<Vector2Int>();
            foreach (var u in units)
                if (u != clan && u != bit && u != enemy && BattleUnitLife.IsAlive(u))
                    others.Add(u.State.Position);

            // 1始まりの配置CSVから変換済みの現在地を使用。指定の相対位置が通れない時は近い合法手を探す。
            var occupied = new HashSet<Vector2Int>(others) { b };
            var clanCells = GridRangeCalculator.Calculate(grid, a, clan.State.MoveRange, occupied.Contains);
            foreach (Vector2Int end in Nearest(clanCells, a + cfg.clanOffset))
            {
                var targets = AttackRangeCalculator.Calculate(grid, end, clan.State.CombatStats);
                foreach (Vector2Int foe in Nearest(targets, end + cfg.enemyOffset))
                {
                    if (!grid.IsWalkable(foe) || occupied.Contains(foe) || foe == a || foe == end) continue;
                    if (!AttackRangeCalculator.Calculate(grid, foe, enemy.State.CombatStats).Contains(end)) continue;
                    var first = new HashSet<Vector2Int>(occupied) { foe };
                    if (!GridPathfinder.TryFindPath(grid, a, end, clan.State.MoveRange, first.Contains, out var pathA)) continue;
                    var second = new HashSet<Vector2Int>(others) { end, foe };
                    var healCells = GridRangeCalculator.Calculate(grid, b, bit.State.MoveRange, second.Contains);
                    foreach (Vector2Int near in Nearest(healCells, b + cfg.bitOffset))
                    {
                        Vector2Int d = near - end;
                        if (Mathf.Abs(d.x) > 1 || Mathf.Abs(d.y) > 1) continue;
                        if (!GridPathfinder.TryFindPath(grid, b, near, bit.State.MoveRange, second.Contains, out var pathB)) continue;
                        clanPath = pathA;
                        bitPath = pathB;
                        enemyTile = foe;
                        clanRange = GridRangeCalculator.Calculate(grid, a, clan.State.MoveRange, first.Contains);
                        bitRange = healCells;
                        return;
                    }
                }
            }
            throw new InvalidOperationException("移動・相互射程・3×3 回復をすべて満たす練習配置がありません。");
        }

        static List<Vector2Int> Nearest(HashSet<Vector2Int> cells, Vector2Int goal)
        {
            var list = new List<Vector2Int>(cells);
            list.Sort((a, b) => {
                int n = (a - goal).sqrMagnitude.CompareTo((b - goal).sqrMagnitude);
                if (n != 0) return n;
                return a.y == b.y ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y);
            });
            return list;
        }

        public Vector3 Point(Focus f)
        {
            switch (f)
            {
                case Focus.Clan: return clan.transform.position;
                case Focus.Bit: return bit.transform.position;
                case Focus.Millard: return millard.transform.position;
                case Focus.Enemy: return grid.CellToWorld(enemyTile);
                case Focus.ClanStop: return grid.CellToWorld(ClanStop);
                case Focus.BitStop: return grid.CellToWorld(BitStop);
                case Focus.Duel: return (Point(Focus.ClanStop) + Point(Focus.Enemy)) * 0.5f;
                case Focus.Pair: return (Point(Focus.ClanStop) + Point(Focus.BitStop)) * 0.5f;
                default: return (clanHome + bitHome + millard.transform.position) / 3f;
            }
        }

        public void PlaceEnemy()
        {
            enemy.State.SetForcedPosition(enemyTile);
            enemy.SyncPosition(grid);
        }

        public IEnumerator Walk(bool healer)
        {
            var actor = healer ? bit : clan;
            var path = healer ? bitPath : clanPath;
            yield return actor.MoveAlongPath(grid,path);
            actor.State.SetForcedPosition(path[path.Count-1]);
            actor.SyncPosition(grid);
        }

        public void Damage(bool counterAttack)
        {
            var target=counterAttack ? clan : enemy;
            int hp=counterAttack ? ClanMax-counter : EnemyMax-hit;
            if (!target.State.CombatStats.TryRestoreCurrentHP(hp))
                throw new InvalidOperationException("練習HPの適用に失敗しました。");
            clanHP=clan.State.CombatStats.CurrentHP;
            enemyHP=enemy.State.CombatStats.CurrentHP;
        }

        public void Heal()
        {
            // 登録済みのビット固有戦技を実行する（回復・演出の更新も本番と共有）。
            var manager=SkillManager.Instance;
            if (!manager || !manager.TryUse(BitSkill.Id,new SkillContext(manager,bit,new[]{clan},BitStop)))
                throw new InvalidOperationException("ビットの練習回復に失敗しました。");
            clanHP=clan.State.CombatStats.CurrentHP;
        }

        public void Reset()
        {
            foreach (var item in originalHP)
                if (item.Key) item.Key.State.CombatStats.TryRestoreCurrentHP(item.Value);
            if (clan) { clan.State.SetForcedPosition(clanStart); clan.transform.SetPositionAndRotation(clanHome,clanRotation); }
            if (bit) { bit.State.SetForcedPosition(bitStart); bit.transform.SetPositionAndRotation(bitHome,bitRotation); }
            if (enemy) { enemy.State.SetForcedPosition(enemyStart); enemy.transform.SetPositionAndRotation(enemyHome,enemyRotation); }
            clanHP=ClanMax; enemyHP=EnemyMax;
        }
    }
}
