using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Twilight.Training
{
    // 既存の攻撃予測 UI・射程レンダラーを利用する。練習の固定 HP を見せるため、
    // ShowCandidate / ダメージ適用 / 戦闘開始は呼ばない。
    internal sealed class PracticeForecast
    {
        readonly ST01Tutorial cfg;
        readonly bool available;
        readonly List<Action> restore = new List<Action>();
        readonly HashSet<GameObject> tracked = new HashSet<GameObject>();
        bool opened, ownRange, finished, used;
        int clan=-1, enemy=-1;
        bool wasPrediction;

        public PracticeForecast(ST01Tutorial owner)
        {
            cfg=owner;
            available=cfg.attackPreview && cfg.attackPreview.isActiveAndEnabled &&
                      !cfg.attackPreview.IsOpen && cfg.attackInfo;
            if (!available) return;
            Remember(cfg.attackInfo); Remember(cfg.attackerInfo); Remember(cfg.defenderInfo);
            Remember(cfg.attackerPortrait); Remember(cfg.defenderPortrait);
            Remember(cfg.attackerFill); Remember(cfg.defenderCurrentFill); Remember(cfg.defenderRemainingFill);
            Remember(cfg.forecastCards); Remember(cfg.attackerBar); Remember(cfg.defenderBar);
        }

        void Remember(GameObject go)
        {
            if (!go || !tracked.Add(go)) return;
            bool active=go.activeSelf;
            int index=go.transform.GetSiblingIndex();
            restore.Add(()=> {
                if (!go) return;
                if (go.transform.parent) go.transform.SetSiblingIndex(index);
                go.SetActive(active);
            });
        }

        void Remember(TMP_Text t)
        {
            if (!t) return;
            Remember(t.gameObject);
            string text=t.text;
            bool enabled=t.enabled;
            restore.Add(()=> { if (t) { t.text=text; t.enabled=enabled; } });
        }

        void Remember(Image img)
        {
            if (!img) return;
            Remember(img.gameObject);
            var sprite=img.sprite;
            var color=img.color;
            bool enabled=img.enabled, aspect=img.preserveAspect, ray=img.raycastTarget;
            var type=img.type;
            var r=img.rectTransform;
            Vector2 min=r.anchorMin,max=r.anchorMax,lo=r.offsetMin,hi=r.offsetMax;
            restore.Add(()=> {
                if (!img) return;
                img.sprite=sprite; img.color=color; img.enabled=enabled;
                img.preserveAspect=aspect; img.raycastTarget=ray; img.type=type;
                r.anchorMin=min; r.anchorMax=max; r.offsetMin=lo; r.offsetMax=hi;
            });
        }

        public bool Show(Cue cue,PracticeBoard board)
        {
            if (finished) return false;
            if (ownRange && cfg.attackOverlay)
            {
                cfg.attackOverlay.Clear();
                ownRange=false;
            }
            if (cfg.attackOverlay)
            {
                if (cue.step==Step.Target || cue.step==Step.Preview || cue.step==Step.PickClan || cue.step==Step.PickBit || cue.Moving)
                {
                    var cell=cue.step==Step.Target ? board.enemyTile :
                        cue.step==Step.PickClan ? board.clan.State.Position :
                        cue.step==Step.PickBit ? board.bit.State.Position :
                        cue.step==Step.MoveClan ? board.ClanStop : board.BitStop;
                    cfg.attackOverlay.ShowAttackTargets(new[]{cell});
                    ownRange=true;
                }
                else if (cue.step==Step.Heal)
                {
                    var cells=new List<Vector2Int>();
                    for (int x=-1;x<=1;x++)
                    for (int y=-1;y<=1;y++)
                    {
                        var cell=board.BitStop+new Vector2Int(x,y);
                        if (board.grid.IsInside(cell)) cells.Add(cell);
                    }
                    cfg.attackOverlay.ShowRange(cells);
                    ownRange=true;
                }
            }
            bool show=available && cue.step==Step.Target;
            if (!show)
            {
                if (opened && cfg.attackPreview) cfg.attackPreview.Hide();
                opened=false;
                return false;
            }
            if (!opened)
            {
                cfg.attackPreview.Show();
                opened=cfg.attackPreview.IsOpen;
                if (!opened) return false;
                used=true;
            }
            if (cfg.forecastCards) cfg.forecastCards.SetActive(true);
            if (cfg.attackerBar) cfg.attackerBar.SetActive(true);
            if (cfg.defenderBar) cfg.defenderBar.SetActive(true);
            Portrait(cfg.attackerPortrait,board.clan);
            Portrait(cfg.defenderPortrait,board.enemy);
            clan=enemy=-1;
            Refresh(board,cue.step==Step.Target);
            return true;
        }

        void Portrait(Image img,UnitView actor)
        {
            if (!img) return;
            var sprite=cfg.statusSource ? cfg.statusSource.GetPortrait(actor) : null;
            if (!sprite && actor.State.Team==UnitTeam.Ally) sprite=cfg.clanPortrait;
            img.sprite=sprite;
            img.enabled=sprite!=null;
        }

        public void Refresh(PracticeBoard board,bool prediction)
        {
            if (!opened || (board.clanHP==clan && board.enemyHP==enemy && wasPrediction==prediction)) return;
            clan=board.clanHP; enemy=board.enemyHP; wasPrediction=prediction;
            int a=prediction ? board.ClanMax-board.counter : clan;
            int e=prediction ? board.EnemyMax-board.hit : enemy;
            cfg.attackInfo.enabled=true;
            cfg.attackInfo.text=prediction ?
                $"練習用の攻撃予測\n先攻 {board.hit}　　反撃 {board.counter}\n命中 100%　　B で決定" :
                $"練習用の戦闘\nクラン -{board.ClanMax-clan}　　弓兵 -{board.EnemyMax-enemy}";
            Card(cfg.attackerInfo,board.clan,clan,a,prediction,"先攻");
            Card(cfg.defenderInfo,board.enemy,enemy,e,prediction,"後攻");
            Fill(cfg.attackerFill,(float)clan/board.ClanMax);
            Fill(cfg.defenderCurrentFill,(float)enemy/board.EnemyMax);
            Fill(cfg.defenderRemainingFill,(float)e/board.EnemyMax);
        }

        static void Card(TMP_Text t,UnitView actor,int hp,int after,bool predicting,string role)
        {
            if (!t) return;
            var stats=actor.State.CombatStats;
            string health=predicting ? $"{hp} → {after}" : hp.ToString();
            t.text=$"{role}\n<b>{stats.CharacterName}</b>\n{stats.CurrentClassName}\n<b>HP {health} / {stats.MaxHP}</b>";
        }

        static void Fill(Image img,float ratio)
        {
            if (!img) return;
            img.gameObject.SetActive(true); img.enabled=true;
            img.type=Image.Type.Simple;
            var r=img.rectTransform;
            r.anchorMin=Vector2.zero;
            r.anchorMax=new Vector2(Mathf.Clamp01(ratio),1);
            r.offsetMin=r.offsetMax=Vector2.zero;
        }

        public void Restore()
        {
            if (finished) return;
            finished=true;
            if (ownRange && cfg.attackOverlay) cfg.attackOverlay.Clear();
            if (opened && cfg.attackPreview) cfg.attackPreview.Hide();
            if (used)
                for (int i=restore.Count-1;i>=0;i--) restore[i]();
            opened=ownRange=false;
        }
    }
}
