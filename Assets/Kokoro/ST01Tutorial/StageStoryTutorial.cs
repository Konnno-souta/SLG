using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Twilight.Training
{
    // TurnManagerの入力解禁前に呼ぶ。既存のターン、ユニット、戦闘結果は変更しない。
    internal static class StageStoryTutorial
    {
        public static bool IsPresenting { get; private set; }
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset() => IsPresenting=false;

        // エラー時にもTurnManagerを停止させない。メイン戦闘の入力解禁に戻る。
        public static IEnumerator SafePlay(TurnManager turn,bool firstPhase,bool isContinue)
        {
            var stack=new Stack<IEnumerator>();
            stack.Push(PlayAtPlayerPhase(turn,firstPhase,isContinue));
            try
            {
                while(stack.Count>0)
                {
                    var item=stack.Peek();
                    bool more=false; object value=null; bool failed=false;
                    try { more=item.MoveNext(); if(more) value=item.Current; }
                    catch(Exception ex) { Debug.LogException(ex,turn); failed=true; }
                    if(failed) break;
                    if(!more) { stack.Pop(); (item as IDisposable)?.Dispose(); continue; }
                    if(value is IEnumerator nested) stack.Push(nested);
                    else yield return value;
                }
            }
            finally { while(stack.Count>0) (stack.Pop() as IDisposable)?.Dispose(); }
        }

        public static IEnumerator PlayAtPlayerPhase(TurnManager turn,bool firstPhase,bool isContinue)
        {
            var owner=UnityEngine.Object.FindFirstObjectByType<ST01Tutorial>();
            if (!owner || !owner.loader || owner.loader.CurrentStage==null ||
                !owner.hudTemplate || !owner.dialogue) yield break;
            string stage=owner.loader.CurrentStage.StageId;
            if(stage!="3")
            {
                if(firstPhase && !isContinue && (stage=="2" || stage=="4" || stage=="5" || stage=="61")
                    && owner.completedStoryStages.Add(stage))
                    yield return PlayExtra(owner,turn,stage);
                yield break;
            }
            var clock=UnityEngine.Object.FindFirstObjectByType<BattleTimeOfDayController>();
            if (!clock) yield break;

            // 続きからは導入を再演しない。最初の反転済みターンのロードも繰り返さない。
            if (firstPhase && isContinue)
            {
                owner.stage3IntroDone=true;
                if (turn.TurnNumber>clock.TurnsPerPeriod)
                    owner.stage3NightDone=true;
                yield break;
            }

            bool opening=firstPhase && !owner.stage3IntroDone;
            bool reversed=!owner.stage3NightDone && turn.TurnNumber>clock.TurnsPerPeriod &&
                          clock.CurrentMode==BattleClassMode.Dark;
            if (!opening && !reversed) yield break;

            List<Cue> lines=null;
            try { lines=ReadLines(owner.dialogue,opening ? 37 : 44,opening ? 41 : 50); }
            catch (Exception ex) { Debug.LogException(ex,owner); }
            if (lines==null || lines.Count==0) yield break;
            if (opening) owner.stage3IntroDone=true;
            else owner.stage3NightDone=true;
            var es=EventSystem.current;
            bool navigation=es && es.sendNavigationEvents;
            GameObject prior=es ? es.currentSelectedGameObject : null;
            bool ray=owner.battleUI && owner.battleUI.blocksRaycasts;
            var paused=new List<Behaviour>();
            TutorialHud hud=null;
            Texture2D snapshot=null;
            IsPresenting=true;

            try
            {
                if (es) { es.sendNavigationEvents=false; es.SetSelectedGameObject(null); }
                if (owner.battleUI) owner.battleUI.blocksRaycasts=false;
                if (owner.pauseDuringTraining!=null)
                    foreach (var b in owner.pauseDuringTraining)
                        if (b && b.enabled && !(b is BattleTimeOfDayController))
                        { b.enabled=false; paused.Add(b); }
                // 本物のマップと昼夜演出後の状態を説明画像に使えるよう保存。
                if (!opening)
                {
                    yield return new WaitForEndOfFrame();
                    if (!turn.IsBattleFinished) snapshot=ScreenCapture.CaptureScreenshotAsTexture();
                }
                hud=UnityEngine.Object.Instantiate(owner.hudTemplate);
                hud.name="ST03 TutorialUI (Play)";
                hud.BeginStory(owner);
                hud.gameObject.SetActive(true);
                bool auto=false;
                foreach(var line in lines)
                {
                    if (turn.IsBattleFinished) yield break;
                    hud.ShowStoryLine(line,Portrait(owner,turn,line),auto);
                    float age=0,read=0;
                    bool ready=false;
                    while (true)
                    {
                        yield return null;
                        if (!turn || turn.IsBattleFinished) yield break;
                        var key=LessonInput.Read();
                        float dt=Mathf.Min(.08f,Time.unscaledDeltaTime);
                        if (!ready)
                        {
                            ready=key.neutral;
                            continue;
                        }
                        if (key.auto) { auto=!auto; hud.Auto(auto); }
                        age+=dt;
                        if (!hud.IsRevealed)
                        {
                            hud.Reveal(key.ok ? hud.Length : Mathf.FloorToInt(age*owner.charactersPerSecond));
                            continue;
                        }
                        read+=dt;
                        if (key.ok || auto && read>=Mathf.Clamp(hud.Length*.055f+.85f,1.45f,5.5f)) break;
                    }
                }
                if (!opening)
                {
                    hud.HideStoryConversation();
                    var tip=hud.Tips();
                    tip.Open(new[]{
                        new TutorialTipPanel.Page("昼夜の反転",
                            $"このステージから、{clock.TurnsPerPeriod}ターンごとに朝と夜が反転します。",tip.dayNightImage),
                        new TutorialTipPanel.Page("クラスの変化",
                            ReadExplanation(owner.dialogue)+"\n攻撃範囲や移動力を確認して戦いましょう。",tip.classChangeImage)
                    },snapshot);
                    snapshot=null; // 説明カードが所有
                    bool ready=false, directionNeutral=true;
                    while (tip.IsOpen)
                    {
                        yield return null;
                        if (!turn || turn.IsBattleFinished) yield break;
                        var key=LessonInput.Read();
                        if (!ready) { ready=key.neutral; continue; }
                        if (key.back || directionNeutral && key.direction.x<0) tip.Previous();
                        else if (key.ok) { if(tip.Advance()) break; }
                        else if (directionNeutral && key.direction.x>0 && tip.PageIndex==0) tip.Advance();
                        directionNeutral=key.direction.x==0;
                    }
                }
            }
            finally
            {
                if (hud) { hud.gameObject.SetActive(false); UnityEngine.Object.Destroy(hud.gameObject); }
                if (snapshot) UnityEngine.Object.Destroy(snapshot);
                if (owner && owner.battleUI) owner.battleUI.blocksRaycasts=ray;
                foreach(var b in paused) if(b) b.enabled=true;
                if (es)
                {
                    es.sendNavigationEvents=navigation;
                    if(prior && prior.activeInHierarchy && !es.alreadySelecting) es.SetSelectedGameObject(prior);
                }
                IsPresenting=false;
            }

            // 決定入力が通常操作へ持ち越されないようにする。
            while (turn && !turn.IsBattleFinished && !LessonInput.Read().neutral)
                yield return null;
        }

        static IEnumerator PlayExtra(ST01Tutorial owner,TurnManager turn,string stage)
        {
            var es=EventSystem.current;
            bool navigation=es && es.sendNavigationEvents;
            var prior=es ? es.currentSelectedGameObject : null;
            bool ray=owner.battleUI && owner.battleUI.blocksRaycasts;
            var paused=new List<Behaviour>();
            TutorialHud hud=null;
            StagePractice demo=null;
            IsPresenting=true;
            try
            {
                if(es) { es.sendNavigationEvents=false; es.SetSelectedGameObject(null); }
                if(owner.battleUI) owner.battleUI.blocksRaycasts=false;
                if(owner.goldMenu && owner.goldMenu.enabled)
                { owner.goldMenu.enabled=false; paused.Add(owner.goldMenu); }
                if(owner.pauseDuringTraining!=null)
                    foreach(var b in owner.pauseDuringTraining)
                        if(b && b.enabled && !(b is BattleTimeOfDayController))
                        { b.enabled=false; paused.Add(b); }
                hud=UnityEngine.Object.Instantiate(owner.hudTemplate);
                hud.name="ST"+stage+" TutorialUI (Play)";
                hud.BeginStory(owner);
                hud.gameObject.SetActive(true);
                demo=new StagePractice(owner,turn,hud);
                yield return demo.Run(stage);
            }
            finally
            {
                try { demo?.Dispose(); }
                finally
                {
                    if(hud) { hud.gameObject.SetActive(false); UnityEngine.Object.Destroy(hud.gameObject); }
                    if(owner && owner.battleUI) owner.battleUI.blocksRaycasts=ray;
                    foreach(var b in paused) if(b) b.enabled=true;
                    if(es)
                    {
                        es.sendNavigationEvents=navigation;
                        if(prior && prior.activeInHierarchy && !es.alreadySelecting) es.SetSelectedGameObject(prior);
                    }
                    IsPresenting=false;
                }
            }
            while(turn && !turn.IsBattleFinished && !LessonInput.Read().neutral) yield return null;
        }

        internal static List<Cue> ReadLines(TextAsset csv,int first,int last,string stage="3")
        {
            var lines=new List<Cue>();
            foreach(var row in CsvReader.Read(csv,"Stage_ID"))
            {
                if(row.Get("Stage_ID")!=stage) continue;
                int id=LineId(row);
                if(id<first || id>last) continue;
                lines.Add(new Cue {step=Step.Talk,id=id,name=row.Get("Chara_ID"),
                    text=Breaks(row.Get("Text")),design=row.Get("2D_ilust_ID"),reaction=row.Get("Reaction_ID")});
            }
            lines.Sort((a,b)=>a.id.CompareTo(b.id));
            if (lines.Count!=last-first+1) throw new FormatException("ST03 会話IDが不足しています。");
            return lines;
        }
        static int LineId(CsvRow r)
        {
            try { return r.GetInt("TutoText＿ID"); }
            catch (FormatException) { return r.GetInt("TutoText_ID"); }
        }
        static string Breaks(string s) => s.Replace("/n","\n").Replace("n/","\n").Replace("\\n","\n");
        static string ReadExplanation(TextAsset csv)
        {
            foreach(var row in CsvReader.Read(csv,"Stage_ID"))
                if(row.Get("Stage_ID")=="3" && LineId(row)==51)
                    return Breaks(row.Get("Text")).Replace("ウィンドウ表示　","");
            return "一定ターンごとに昼夜が反転し、クラスが変化します。";
        }
        internal static Sprite Portrait(ST01Tutorial o,TurnManager turn,Cue line)
        {
            var face=o.Portrait(line);
            if (face || line.design=="2D26") return face;
            if(o.statusSource)
                foreach(var u in turn.BattleUnits)
                    if(u && u.State!=null && u.State.CombatStats!=null &&
                       u.State.CombatStats.CharacterName==line.name)
                        return o.statusSource.GetPortrait(u);
            return null;
        }
    }
}
