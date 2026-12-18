using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

namespace Twilight.Training
{
    // 本物のユニット・射程・戦技・戦闘演出を短時間だけ借りる。
    // 本戦の撃破イベント、ターン消費、保存データには一切書き込まない。
    internal sealed class StagePractice : IDisposable
    {
        readonly ST01Tutorial o;
        readonly TurnManager turn;
        readonly TutorialHud hud;
        readonly List<Saved> saved=new List<Saved>();
        readonly Camera camera;
        readonly Vector3 cameraHome,focusHome;
        readonly Quaternion cameraRotation;
        readonly bool mapEnabled;
        UnitView carrier;
        Texture2D example;
        Vector2Int? marked;
        readonly bool hadCursor;
        readonly Vector2Int originalCursor;
        bool auto;
        bool disposed;
        sealed class Saved
        {
            public UnitView unit;
            public Vector2Int cell;
            public Vector3 position;
            public Quaternion rotation;
            public int hp;
            public bool active;
            public SkillRuntimeState.Snapshot skills;
        }
        public StagePractice(ST01Tutorial owner,TurnManager t,TutorialHud h)
        {
            o=owner;turn=t;hud=h;
            foreach(var u in t.BattleUnits)
                if(u && u.State?.CombatStats!=null)
                    saved.Add(new Saved {unit=u,cell=u.State.Position,position=u.transform.position,
                        rotation=u.transform.rotation,hp=u.State.CombatStats.CurrentHP,active=u.gameObject.activeSelf,
                        skills=u.State.CombatStats.Skills.CaptureSnapshot()});
            camera=o.map ? o.map.TargetCamera : null;
            mapEnabled=o.map && o.map.enabled;
            hadCursor=o.input && o.input.HasCursor;
            if(hadCursor) originalCursor=o.input.CursorPosition;
            if(camera)
            {
                cameraHome=camera.transform.position;
                cameraRotation=camera.transform.rotation;
                focusHome=o.map.FocusPosition;
            }
            if(o.map) o.map.enabled=false;
        }
        bool Alive(UnitView u)=>u && u.gameObject.activeInHierarchy && u.State?.CombatStats!=null && u.State.CombatStats.CurrentHP>0;
        UnitView Actor(string id)=>saved.Select(x=>x.unit).FirstOrDefault(u=>Alive(u) && u.State.CombatStats.CharacterId==id);
        IEnumerable<UnitView> Enemies()=>saved.Select(x=>x.unit).Where(u=>Alive(u) && u.State.Team==UnitTeam.Enemy);
        bool Free(Vector2Int c,UnitView ignore=null)=>o.grid && o.grid.IsWalkable(c) &&
            !saved.Any(s=>s.unit!=ignore && Alive(s.unit) && s.unit.State.Position==c);
        static int Dist(Vector2Int a,Vector2Int b)=>Mathf.Abs(a.x-b.x)+Mathf.Abs(a.y-b.y);
        IEnumerable<Vector2Int> Near(Vector2Int c,int radius)
        {
            for(int d=0;d<=radius;d++)
                for(int x=-d;x<=d;x++) for(int y=-d;y<=d;y++)
                    if(Mathf.Abs(x)+Mathf.Abs(y)==d) yield return c+new Vector2Int(x,y);
        }
        void Place(UnitView u,Vector2Int c) { u.State.SetForcedPosition(c);u.SyncPosition(o.grid); }
        IEnumerator Focus(Vector2Int c)
        {
            if(!camera || !o.grid) yield break;
            var start=camera.transform.position;
            var end=cameraHome+o.grid.CellToWorld(c)-focusHome;
            float duration=Mathf.Max(.1f,o.cameraSeconds);
            for(float t=0;t<duration;t+=Time.unscaledDeltaTime)
            {
                camera.transform.position=Vector3.Lerp(start,end,Mathf.SmoothStep(0,1,t/duration));
                yield return null;
            }
            camera.transform.position=end;
        }
        void Clear()
        {
            marked=null;hud.StoryTarget(camera,o.grid,null);hud.StoryMapCursor(camera,o.grid,null);
            if(o.tiles) { o.tiles.ClearMovementRange();o.tiles.SetSelectedCell(new Vector2Int(-1,-1)); }
            if(o.attackOverlay) o.attackOverlay.Clear();
        }
        void Mark(Vector2Int cell,IEnumerable<Vector2Int> range=null)
        {
            Clear();
            marked=cell;hud.StoryTarget(camera,o.grid,marked);
            if(o.tiles) { if(range!=null) o.tiles.ShowMovementRange(range);o.tiles.SetSelectedCell(cell); }
            if(o.attackOverlay) o.attackOverlay.ShowAttackTargets(new[]{cell});
        }
        IEnumerator Confirm(string title,string body)
        {
            hud.StoryGuide(title,body);
            bool ready=false;
            while(turn && !turn.IsBattleFinished)
            {
                yield return null;
                hud.StoryTarget(camera,o.grid,marked);
                var key=LessonInput.Read();
                if(!ready) { ready=key.neutral;continue; }
                if(key.ok) yield break;
            }
        }
        // 通常カーソルの座標と見た目を両方同期する。
        // 攻撃範囲や目的地の金色表示とは独立した青白い現在位置を表示。
        void SyncCursor(Vector2Int cursor)
        {
            if(o.input) o.input.TrySetCursorPosition(cursor);
            if(o.tiles) o.tiles.SetSelectedCell(cursor);
            hud.StoryMapCursor(camera,o.grid,cursor);
        }

        IEnumerator Pick(string title,string message,Vector2Int start,Vector2Int goal,HashSet<Vector2Int> range=null)
        {
            if(!o.grid || !o.grid.IsInside(goal)) yield break;
            // TurnManager が本戦の入力を停止している間、座標だけ更新する。
            // 古い攻撃対象限定モードに拘束されないようにする。
            if(o.input)
            {
                o.input.SetGridInputEnabled(false);
                o.input.ClearAttackTargetCells();
            }
            var cursor=o.grid.IsInside(start)?start:goal;
            yield return Focus(goal);
            Mark(goal,range);
            var repeat=new LessonInput.RepeatDirection();
            bool ready=false;
            SyncCursor(cursor);
            hud.StoryGuide(title,message+"\nスティック・十字キー：移動　B：決定");
            try
            {
                while(turn && !turn.IsBattleFinished)
                {
                    yield return null;
                    hud.StoryTarget(camera,o.grid,marked);
                    var key=LessonInput.Read();
                    // 決定の押しっぱなしは持ち越さない。方向入力は独立して処理。
                    if(!ready) ready=key.buttonsNeutral;
                    if(repeat.TryStep(key.direction))
                    {
                        var next=cursor+key.direction;
                        if(o.grid.IsInside(next))
                        {
                            cursor=next;
                            hud.Warn("");
                        }
                    }
                    SyncCursor(cursor);
                    if(ready && key.ok)
                    {
                        if(cursor==goal) yield break;
                        hud.Warn("金色のマスに合わせてください");
                    }
                }
            }
            finally { hud.StoryMapCursor(camera,o.grid,null); }
        }
        IEnumerator Talk(string stage,int first,int last)
        {
            hud.HideStoryGuide();Clear();
            foreach(var line in StageStoryTutorial.ReadLines(o.dialogue,first,last,stage))
            {
                var u=saved.Select(x=>x.unit).FirstOrDefault(x=>Alive(x) && x.State.CombatStats.CharacterName==line.name);
                if(u) yield return Focus(u.State.Position);
                hud.ShowStoryLine(line,StageStoryTutorial.Portrait(o,turn,line),auto);
                bool ready=false;float age=0,read=0;
                while(turn && !turn.IsBattleFinished)
                {
                    yield return null;
                    var key=LessonInput.Read();
                    if(!ready) {ready=key.neutral;continue;}
                    if(key.auto) { auto=!auto;hud.Auto(auto); }
                    float dt=Mathf.Min(.08f,Time.unscaledDeltaTime);
                    age+=dt;
                    if(!hud.IsRevealed) {hud.Reveal(key.ok ? hud.Length : Mathf.FloorToInt(age*o.charactersPerSecond));continue;}
                    read+=dt;
                    if(key.ok || auto && read>=Mathf.Clamp(hud.Length*.055f+.85f,1.45f,5.5f)) break;
                }
            }
            hud.HideStoryConversation();
        }
        IEnumerator Tips(params TutorialTipPanel.Page[] pages)
        {
            hud.HideStoryGuide();
            yield return new WaitForEndOfFrame();
            var shot=pages.Any(p=>!p.illustration) ? (example ? example : ScreenCapture.CaptureScreenshotAsTexture()) : null;
            if(example && example!=shot) UnityEngine.Object.Destroy(example);
            example=null;
            var tip=hud.Tips();
            tip.Open(pages,shot);
            bool ready=false,neutral=true;
            while(tip.IsOpen && turn && !turn.IsBattleFinished)
            {
                yield return null;
                hud.StoryTarget(camera,o.grid,marked);
                var key=LessonInput.Read();
                if(!ready) {ready=key.neutral;continue;}
                if(key.back || neutral && key.direction.x<0) tip.Previous();
                else if(key.ok) {if(tip.Advance()) break;}
                else if(neutral && key.direction.x>0 && tip.PageIndex<pages.Length-1) tip.Advance();
                neutral=key.direction.x==0;
            }
            Clear();
        }
        IEnumerator Capture()
        {
            yield return new WaitForEndOfFrame();
            if(example) UnityEngine.Object.Destroy(example);
            example=ScreenCapture.CaptureScreenshotAsTexture();
        }
        public IEnumerator Run(string stage)
        {
            switch(stage)
            {
                case "2":
                    yield return Talk("2",22,23);
                    yield return Matchup(Actor("2"),false);
                    yield return Talk("2",26,27);
                    yield return Matchup(Actor("1"),true);
                    yield return Talk("2",30,33);
                    yield return Tips(new TutorialTipPanel.Page("クラス相性","クラスによって有利・不利があります。敵の攻撃範囲と相性を確認しましょう。",hud.Tips().compatibilityImage));
                    break;
                case "4":
                    yield return Talk("4",52,55);
                    yield return Carry();
                    yield return Tips(new TutorialTipPanel.Page("固有戦技：運搬","エアは隣接する味方を運べます。",hud.Tips().carryImage),
                        new TutorialTipPanel.Page("移動と降ろす場所","運搬後は3マスまで移動し、前後左右の空いているマスに味方を降ろします。",hud.Tips().carryImage));
                    break;
                case "5":
                    ArrangeRay();
                    yield return Talk("5",59,61);
                    yield return Debuff();
                    yield return Talk("5",64,67);
                    yield return Tips(new TutorialTipPanel.Page("固有戦技：デバフ","3マス以内の中心を選び、その周囲3×3マスの敵の攻撃力を3下げます。",hud.Tips().debuffImage),
                        new TutorialTipPanel.Page("効果時間","効果は使用ターンから2ターン。弱体化している間に攻めましょう。",hud.Tips().debuffImage));
                    break;
                case "61":
                    ArrangeGrace();
                    yield return Talk("6",74,75);
                    var grace=Actor("112");var bit=Actor("3");
                    if(grace && bit && AttackRangeCalculator.Calculate(o.grid,grace.State.Position,grace.State.CombatStats).Contains(bit.State.Position))
                    {
                        yield return Focus(bit.State.Position);
                        Mark(bit.State.Position);
                        yield return Confirm("グレイスの攻撃","ビットが狙われています。");
                        yield return Strike(grace,bit,false);
                    }
                    yield return Talk("6",77,78);
                    yield return Talk("6",81,82);
                    yield return Block();
                    yield return ProtectBit();
                    yield return Talk("6",83,92);
                    yield return Tips(new TutorialTipPanel.Page("固有戦技：移動封じ","カルマは射程3以内の敵1体を選びます。",hud.Tips().blockImage),
                        new TutorialTipPanel.Page("移動不可","対象はそのターンの敵フェーズに移動できません。攻撃そのものを禁止する効果ではありません。",hud.Tips().blockImage));
                    break;
            }
        }
        IEnumerator Matchup(UnitView ally,bool advantage)
        {
            if(!ally || !o.grid) yield break;
            var range=GridRangeCalculator.Calculate(o.grid,ally.State.Position,ally.State.MoveRange,c=>!Free(c,ally));
            foreach(var enemy in Enemies().Where(u=>u.State.CombatStats.CharacterId!="104").ToArray())
            {
                var attacker=advantage?ally:enemy;
                var target=advantage?enemy:ally;
                if(!ClassCompatibility.TryGet(attacker.State.CombatStats,target.State.CombatStats,out var match) ||
                   match!=ClassCompatibilityType.Advantage) continue;
                foreach(var dest in range.OrderByDescending(c=>Dist(c,ally.State.Position)))
                {
                    var cells=Near(dest,Mathf.Max(1,attacker.State.CombatStats.MaxAttackRange));
                    foreach(var ecell in cells)
                    {
                        if(ecell==dest || !Free(ecell,enemy)) continue;
                        var origin=advantage?dest:ecell;
                        var end=advantage?ecell:dest;
                        if(!AttackRangeCalculator.Calculate(o.grid,origin,attacker.State.CombatStats).Contains(end)) continue;
                        if(!GridPathfinder.TryFindPath(o.grid,ally.State.Position,dest,ally.State.MoveRange,c=>!Free(c,ally)||c==ecell,out var path)) continue;
                        Place(enemy,ecell);
                        yield return Focus(ally.State.Position);
                        yield return Pick("移動",ally.State.CombatStats.CharacterName+"を光っているマスに前進させましょう。",ally.State.Position,dest,range);
                        hud.HideStoryGuide();Clear();
                        yield return ally.MoveAlongPath(o.grid,path);Place(ally,dest);
                        Mark(end,AttackRangeCalculator.Calculate(o.grid,origin,attacker.State.CombatStats));
                        yield return Focus(end);
                        if(advantage)
                        {
                            yield return AttackMenu();
                            yield return Pick("攻撃対象","有利な相性の敵を選択しましょう。",ally.State.Position,end,
                                AttackRangeCalculator.Calculate(o.grid,origin,attacker.State.CombatStats));
                        }
                        else yield return Confirm("不利な相性で被弾","攻撃側のクラス相性が有利です。");
                        yield return Capture();
                        yield return Strike(attacker,target,advantage);
                        yield break;
                    }
                }
            }
        }
        IEnumerator Strike(UnitView attacker,UnitView target,bool defeat)
        {
            hud.HideStoryGuide();Clear();
            if(!o.combatCamera || !o.effectPlayer || !Alive(attacker) || !Alive(target)) yield break;
            var a=attacker.State.CombatStats;var b=target.State.CombatStats;
            int amount=Mathf.Max(1,Mathf.RoundToInt(BattleDamageCalculator.CalculateDamage(a,b,
                string.Equals(a.RangeType,"light sorcerer",StringComparison.OrdinalIgnoreCase) || string.Equals(a.RangeType,"dark wizard",StringComparison.OrdinalIgnoreCase) ? BattleDamageType.Magic : BattleDamageType.Physical)));
            if(BattleAttackExecutor.TryPreview(attacker,target,out var prediction)) amount=Mathf.Max(1,Mathf.RoundToInt(prediction.CalculatedDamage));
            if(defeat) b.TryRestoreCurrentHP(Mathf.Min(b.CurrentHP,amount));
            yield return o.combatCamera.EnterCombat(attacker,target);
            if(!o.combatCamera.IsInCombat) yield break;
            yield return new WaitForSeconds(Mathf.Max(.12f,o.effectPlayer.PlayAttack(attacker,target)));
            b.TryRestoreCurrentHP(Mathf.Max(defeat?0:1,b.CurrentHP-amount));
            o.effectPlayer.PlayHit(attacker,target,false);
            yield return o.combatCamera.ExitCombat();
            // 練習中の撃破は本戦の撃破イベントを発生させない。
            if(defeat) { target.gameObject.SetActive(false); }
        }
        bool Rule(string id,out SkillManager m,out SkillTargetRule rule)
        {
            m=SkillManager.Instance;rule=null;
            return m && SkillTargetRules.TryGet(id,out rule);
        }
        IEnumerator Carry()
        {
            var air=Actor("7");var ally=Actor("1");
            if(!air || !ally || AirSkill.IsCarrying(air) || !Rule(AirSkill.Id,out var m,out var rule)) yield break;
            if(Dist(air.State.Position,ally.State.Position)!=1)
            {
                var cell=Near(air.State.Position,1).Where(c=>Dist(c,air.State.Position)==1 && Free(c,ally)).Select(c=>(Vector2Int?)c).FirstOrDefault();
                if(!cell.HasValue) yield break;
                Place(ally,cell.Value);
            }
            yield return Focus(air.State.Position);
            yield return SkillMenu("運搬");
            yield return Pick("運搬する味方","隣接する味方を選びましょう。",air.State.Position,ally.State.Position,rule.GetValidCells(air,m));
            if(!m.TryUse(AirSkill.Id,new SkillContext(m,air,rule.ResolveTargets(air,ally.State.Position,m),ally.State.Position))) yield break;
            carrier=air;
            try
            {
                var range=GridRangeCalculator.Calculate(o.grid,air.State.Position,rule.FollowUpMoveRange,c=>!Free(c,air));
                foreach(var dest in range.OrderByDescending(c=>Dist(c,air.State.Position)))
                {
                    var unload=AirSkill.GetUnloadCells(air,dest,m);
                    if(unload.Count==0 || !GridPathfinder.TryFindPath(o.grid,air.State.Position,dest,rule.FollowUpMoveRange,c=>!Free(c,air),out var path)) continue;
                    yield return Pick("運搬移動","エアを光っている移動先まで動かしましょう。",air.State.Position,dest,range);
                    yield return air.MoveAlongPath(o.grid,path);Place(air,dest);
                    var stop=unload.FirstOrDefault();
                    yield return Pick("味方を降ろす","光っている空きマスを選びましょう。",dest,stop,unload);
                    yield return Capture();
                    if(!AirSkill.TryUnload(air,o.grid,m.AllUnits,stop))
                        Debug.LogWarning("[ST04] 降ろす先が無効になったため、練習の運搬を取り消します。");
                    break;
                }
            }
            finally
            {
                // 経路無し・配置失敗・中断でも非表示を引きずらない。
                if(air && AirSkill.IsCarrying(air)) AirSkill.CancelPickup(air);
                carrier=null;
            }
        }
        void ArrangeRay()
        {
            var ray=Actor("9");var clan=Actor("1");
            if(!ray || !clan || !o.grid) return;
            var center=ray.State.Position;
            var close=Near(center,1).Where(c=>c!=center && Free(c,clan)).Select(c=>(Vector2Int?)c).FirstOrDefault();
            if(close.HasValue) Place(clan,close.Value);
            var cells=Near(center,2).Where(c=>Mathf.Abs(c.x-center.x)<=1 && Mathf.Abs(c.y-center.y)<=1 && Free(c)).ToList();
            int i=0;
            foreach(var e in Enemies().Where(e=>e.State.CombatStats.CharacterId!="110").ToArray())
            { if(i>=cells.Count || i>=3) break;Place(e,cells[i++]); }
        }
        IEnumerator Debuff()
        {
            var ray=Actor("9");
            if(!ray || !Rule(RaySkill.Id,out var m,out var rule)) yield break;
            var center=ray.State.Position;
            var targets=rule.ResolveTargets(ray,center,m);
            if(targets.Count==0) yield break;
            yield return Focus(center);
            yield return SkillMenu("デバフ");
            var affected=rule.GetAffectedCells(ray,center);
            yield return Pick("効果範囲","光っている中心マスを選んで、周囲の敵を弱体化させましょう。",center,center,affected);
            if(m.TryUse(RaySkill.Id,new SkillContext(m,ray,targets,center)))
            {
                Mark(center,affected);
                yield return Confirm("弱体化","敵 "+targets.Count+" 体の攻撃力が下がりました。");
                yield return Capture();
            }
        }
        void ArrangeGrace()
        {
            var grace=Actor("112");var bit=Actor("3");var karma=Actor("11");
            if(!grace || !o.grid) return;
            if(bit)
                foreach(var c in Near(bit.State.Position,grace.State.CombatStats.MaxAttackRange))
                    if(c!=bit.State.Position && Free(c,grace) && AttackRangeCalculator.Calculate(o.grid,c,grace.State.CombatStats).Contains(bit.State.Position))
                    {Place(grace,c);break;}
            if(karma && Dist(karma.State.Position,grace.State.Position)>3)
                foreach(var c in Near(grace.State.Position,3))
                    if(c!=grace.State.Position && Free(c,karma)) {Place(karma,c);break;}
        }
        IEnumerator Block()
        {
            var karma=Actor("11");var grace=Actor("112");
            if(!karma || !grace || !Rule(KarmaSkill.Id,out var m,out var rule)) yield break;
            if(!rule.GetValidCells(karma,m).Contains(grace.State.Position)) yield break;
            yield return Focus(karma.State.Position);
            yield return SkillMenu("移動封じ");
            var cell=grace.State.Position;
            yield return Pick("移動封じ","グレイスを選択して移動を封じましょう。",karma.State.Position,cell,rule.GetValidCells(karma,m));
            if(m.TryUse(KarmaSkill.Id,new SkillContext(m,karma,rule.ResolveTargets(karma,cell,m),cell)))
            {
                Mark(cell);
                yield return Confirm("移動不可","グレイスの移動力："+grace.State.MoveRange);
                yield return Capture();
            }
        }
        // 既習の運搬を使った救出。グレイスとの本戦は初期配置に戻して開始する。
        IEnumerator ProtectBit()
        {
            var air=Actor("7");var bit=Actor("3");var grace=Actor("112");
            if(!air || !bit || !grace || AirSkill.IsCarrying(air) || !Rule(AirSkill.Id,out var m,out var rule)) yield break;
            if(Dist(air.State.Position,bit.State.Position)!=1)
            {
                var start=Near(bit.State.Position,1).Where(c=>c!=bit.State.Position && Free(c,air)).Select(c=>(Vector2Int?)c).FirstOrDefault();
                if(!start.HasValue) yield break;
                Place(air,start.Value);
            }
            var range=GridRangeCalculator.Calculate(o.grid,air.State.Position,rule.FollowUpMoveRange,c=>!Free(c,air));
            foreach(var dest in range.OrderByDescending(c=>Dist(c,grace.State.Position)))
            {
                if(Dist(dest,grace.State.Position)<=Dist(bit.State.Position,grace.State.Position)) continue;
                if(!GridPathfinder.TryFindPath(o.grid,air.State.Position,dest,rule.FollowUpMoveRange,c=>!Free(c,air),out var path)) continue;
                var stop=Near(dest,1).Where(c=>c!=dest && Free(c,bit)).OrderByDescending(c=>Dist(c,grace.State.Position)).Select(c=>(Vector2Int?)c).FirstOrDefault();
                if(!stop.HasValue) continue;
                yield return Focus(air.State.Position);
                Mark(bit.State.Position);
                yield return Confirm("エアの援護","運搬を使ってビットを後方へ退避させます。");
                if(!m.TryUse(AirSkill.Id,new SkillContext(m,air,rule.ResolveTargets(air,bit.State.Position,m),bit.State.Position))) yield break;
                carrier=air;hud.HideStoryGuide();Clear();
                yield return air.MoveAlongPath(o.grid,path);Place(air,dest);
                AirSkill.TryUnload(air,o.grid,m.AllUnits,stop.Value);
                yield break;
            }
        }
        IEnumerator AttackMenu()
        {
            if(!o.commandRoot || o.commandRows==null || o.commandRows.Length==0 || !o.commandRows[0])
                yield break;
            bool active=o.commandRoot.activeSelf;
            var group=o.commandGroup;float alpha=group?group.alpha:1;
            try
            {
                o.commandRoot.SetActive(true);
                if(group) group.alpha=1;
                Canvas.ForceUpdateCanvases();
                yield return ChooseRow(o.commandRows,0,"攻撃を選択");
            }
            finally
            {
                hud.StoryRow(null);
                if(group) group.alpha=alpha;
                o.commandRoot.SetActive(active);
            }
        }
        // 既存のコマンドと戦技行を使い、押下イベントは発火しない。
        IEnumerator SkillMenu(string title)
        {
            if(!o.commandRoot || o.commandRows==null || o.commandRows.Length<2 || !o.commandRows[1] ||
               !o.skillRoot || o.skillRows==null || o.skillRows.Length==0 || !o.skillRows[0])
            { yield return Confirm("戦技："+title,"Bで戦技の対象選択へ進みます。");yield break; }
            bool command=o.commandRoot.activeSelf,skill=o.skillRoot.activeSelf;
            var group=o.commandGroup;float alpha=group?group.alpha:1;
            var texts=o.skillTitles;
            var oldLabels=new Dictionary<TMP_Text,string>();
            foreach(var label in (texts??Array.Empty<TMP_Text>()).Concat(new[]{o.skillHeading,o.skillAvailability,o.skillDescription}))
                if(label && !oldLabels.ContainsKey(label)) oldLabels.Add(label,label.text);
            var oldActive=new Dictionary<GameObject,bool>();
            foreach(var row in o.skillRows) if(row) oldActive[row.gameObject]=row.gameObject.activeSelf;
            try
            {
                o.commandRoot.SetActive(true);o.skillRoot.SetActive(false);
                if(group) group.alpha=1;
                yield return ChooseRow(o.commandRows,1,"戦技を選択");
                o.skillRoot.SetActive(true);
                o.skillRows[0].gameObject.SetActive(true);
                if(texts!=null && texts.Length>0 && texts[0]) texts[0].text=title;
                if(o.skillHeading) o.skillHeading.text="固有戦技";
                if(o.skillAvailability) o.skillAvailability.text="練習で使用可能";
                if(o.skillDescription) o.skillDescription.text=title=="運搬" ? "隣接する味方を運びます。" :
                    title=="デバフ" ? "範囲内の敵の攻撃力を下げます。" : "敵1体の移動を封じます。";
                for(int i=1;i<o.skillRows.Length;i++) if(o.skillRows[i]) o.skillRows[i].gameObject.SetActive(false);
                Canvas.ForceUpdateCanvases();
                yield return ChooseRow(new[]{o.skillRows[0]},0,title+"を選択");
            }
            finally
            {
                hud.StoryRow(null);
                foreach(var pair in oldLabels) if(pair.Key) pair.Key.text=pair.Value;
                foreach(var pair in oldActive) if(pair.Key) pair.Key.SetActive(pair.Value);
                if(group) group.alpha=alpha;
                o.skillRoot.SetActive(skill);o.commandRoot.SetActive(command);
            }
        }
        // チュートリアルの選択 index を実ボタンと表示の両方に反映。
        // TutorialHud はこの実ボタンに対して既存の Highlight を直接動かす。
        void FocusCommandRow(Button row)
        {
            if(!row || !row.gameObject.activeInHierarchy)
            {
                hud.StoryRow(null);
                return;
            }
            var es=EventSystem.current;
            if(es && !es.alreadySelecting && es.currentSelectedGameObject!=row.gameObject)
                es.SetSelectedGameObject(row.gameObject);
            hud.StoryRow(row.transform as RectTransform);
        }

        IEnumerator ChooseRow(Button[] rows,int correct,string heading)
        {
            int index=Array.FindIndex(rows,b=>b && b.gameObject.activeInHierarchy);
            if(index<0 || correct<0 || correct>=rows.Length || !rows[correct] || !rows[correct].gameObject.activeInHierarchy)
            {
                yield return Confirm(heading,"Bで対象選択へ進みます。");
                yield break;
            }

            // 選択光の IsInteractable 判定を通すために、練習中だけ
            // ボタンと親 CanvasGroup の選択を許可する。
            // クリック・Submit は引き続き無効。元の状態は必ず復元する。
            var buttonStates=new Dictionary<Button,bool>();
            var groupStates=new Dictionary<CanvasGroup,bool>();
            var raycastStates=new Dictionary<Graphic,bool>();
            var es=EventSystem.current;
            bool navigation=es && es.sendNavigationEvents;
            bool ready=false;
            var repeat=new LessonInput.RepeatDirection();
            try
            {
                if(es) es.sendNavigationEvents=false;
                foreach(var button in rows)
                {
                    if(!button || !button.gameObject.activeInHierarchy) continue;
                    if(!buttonStates.ContainsKey(button)) buttonStates.Add(button,button.interactable);
                    foreach(var group in button.GetComponentsInParent<CanvasGroup>(true))
                    {
                        if(!group || groupStates.ContainsKey(group)) continue;
                        groupStates.Add(group,group.interactable);
                        group.interactable=true;
                    }
                    button.interactable=true;
                    // クリックが入力シールドをすり抜けても本戦の onClick は呼ばない。
                    foreach(var graphic in button.GetComponentsInChildren<Graphic>(true))
                    {
                        if(!graphic || raycastStates.ContainsKey(graphic)) continue;
                        raycastStates.Add(graphic,graphic.raycastTarget);
                        graphic.raycastTarget=false;
                    }
                }

                hud.StoryGuide(heading,"スティック・十字キー：選択　B：決定");
                Canvas.ForceUpdateCanvases();
                FocusCommandRow(rows[index]); // 開いた最初のフレームから選択する。
                while(turn && !turn.IsBattleFinished)
                {
                    yield return null;
                    var key=LessonInput.Read();
                    if(!ready) ready=key.buttonsNeutral;
                    var vertical=new Vector2Int(0,key.direction.y);
                    if(repeat.TryStep(vertical))
                    {
                        int next=index-vertical.y;
                        while(next>=0 && next<rows.Length && (!rows[next] || !rows[next].gameObject.activeInHierarchy))
                            next-=vertical.y;
                        if(next>=0 && next<rows.Length) { index=next;hud.Warn(""); }
                    }
                    FocusCommandRow(rows[index]); // 移動したフレームの LateUpdate に間に合わせる。
                    if(ready && key.ok)
                    {
                        if(index==correct) yield break;
                        hud.Warn("指定されたコマンドを選択してください");
                    }
                }
            }
            finally
            {
                // マス選択や会話に移った後に金色の光を残さない。
                if(es && !es.alreadySelecting && es.currentSelectedGameObject &&
                   rows.Any(b=>b && es.currentSelectedGameObject==b.gameObject))
                    es.SetSelectedGameObject(null);
                hud.StoryRow(null);
                foreach(var pair in raycastStates) if(pair.Key) pair.Key.raycastTarget=pair.Value;
                foreach(var pair in buttonStates) if(pair.Key) pair.Key.interactable=pair.Value;
                foreach(var pair in groupStates) if(pair.Key) pair.Key.interactable=pair.Value;
                if(es) es.sendNavigationEvents=navigation;
            }
        }
        public void Dispose()
        {
            if(disposed) return;disposed=true;
            try
            {
                if(carrier && AirSkill.IsCarrying(carrier)) AirSkill.CancelPickup(carrier);
                if(o.combatCamera && o.combatCamera.IsInCombat && o.combatCamera.enabled)
                {o.combatCamera.enabled=false;o.combatCamera.enabled=true;}
                foreach(var s in saved)
                {
                    var u=s.unit;
                    if(!u || u.State?.CombatStats==null) continue;
                    u.State.SetForcedPosition(s.cell);
                    u.State.CombatStats.TryRestoreCurrentHP(s.hp);
                    u.State.CombatStats.Skills.TryRestoreSnapshot(s.skills);
                    u.transform.SetPositionAndRotation(s.position,s.rotation);
                    u.gameObject.SetActive(s.active);
                }
                Clear();
                if(o.input) {o.input.ClearAttackTargetCells();if(hadCursor) {o.input.TrySetCursorPosition(originalCursor);if(o.tiles) o.tiles.SetSelectedCell(originalCursor);}}
            }
            finally
            {
                if(example) UnityEngine.Object.Destroy(example);
                if(camera) camera.transform.SetPositionAndRotation(cameraHome,cameraRotation);
                if(o.map) o.map.enabled=mapEnabled;
            }
        }
    }
}
