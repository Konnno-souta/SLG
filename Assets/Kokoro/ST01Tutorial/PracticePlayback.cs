using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Twilight.Training
{
    // 既存の戦闘カメラ、専用ステージ、HPバー、ダメージ表示、攻撃/被弾FX、
    // UnitView 移動コルーチンをそのまま利用する。
    internal sealed class PracticePlayback
    {
        readonly ST01Tutorial owner;
        readonly PracticeBoard board;
        Coroutine routine;
        Exception failure;
        public bool Busy { get; private set; }

        public PracticePlayback(ST01Tutorial cfg,PracticeBoard practice)
        { owner=cfg; board=practice; }

        public void Start(Step step)
        {
            if (Busy) throw new InvalidOperationException("演出の二重起動");
            Busy=true;
            failure=null;
            routine=owner.StartCoroutine(Run(step));
        }

        public bool Finished()
        {
            if (failure != null) throw new InvalidOperationException("既存の戦闘演出中にエラー",failure);
            return !Busy;
        }

        IEnumerator Run(Step step)
        {
            var stack=new Stack<IEnumerator>();
            stack.Push(Sequence(step));
            while (stack.Count>0)
            {
                var top=stack.Peek();
                bool more=false;
                object value=null;
                try { more=top.MoveNext(); if (more) value=top.Current; }
                catch (Exception ex) { failure=ex; break; }
                if (!more) { stack.Pop(); continue; }
                if (value is IEnumerator sub) stack.Push(sub);
                else yield return value;
            }
            Busy=false;
        }

        IEnumerator Sequence(Step step)
        {
            if (step==Step.WalkClan || step==Step.WalkBit)
            {
                yield return board.Walk(step==Step.WalkBit);
                yield break;
            }
            if (step==Step.Restore)
            {
                board.Heal();
                yield return new WaitForSecondsRealtime(.65f);
                yield break;
            }
            var camera=owner.combatCamera;
            var fx=owner.effectPlayer;
            yield return camera.EnterCombat(board.clan,board.enemy);
            if (!camera.IsInCombat) throw new InvalidOperationException("戦闘カメラを開始できません。");
            yield return new WaitForSeconds(Mathf.Max(.12f,fx.PlayAttack(board.clan,board.enemy)));
            board.Damage(false);
            fx.PlayHit(board.clan,board.enemy,false);
            yield return camera.PrepareCounterAttack(board.enemy,board.clan);
            yield return new WaitForSeconds(Mathf.Max(.12f,fx.PlayAttack(board.enemy,board.clan)));
            board.Damage(true);
            fx.PlayHit(board.enemy,board.clan,false);
            yield return camera.ExitCombat();
        }

        public void Cancel()
        {
            if (routine != null && owner) owner.StopCoroutine(routine);
            routine=null;
            Busy=false;
            // 本来の OnDisable が戦闘カメラ・複製モデル・BattleDuelHUD を復帰する。
            if (owner.combatCamera && owner.combatCamera.IsInCombat)
            {
                var camera=owner.combatCamera;
                if (camera.enabled) { camera.enabled=false; camera.enabled=true; }
            }
        }
    }
}
