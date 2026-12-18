using System.Collections.Generic;
using UnityEngine;

namespace Twilight.Training
{
    // 1 回の Tick で進める手順は 1 つ。スキップ確認とログ中はカメラ・移動・ダメージ時計を止める。
    internal sealed class LessonSession
    {
        readonly ST01Tutorial cfg;
        readonly PracticeBoard board;
        readonly TutorialHud ui;
        readonly List<Cue> sequence;
        readonly List<Cue> log = new List<Cue>();
        readonly Camera cam;
        readonly Vector3 home;
        readonly Quaternion rotation;
        readonly float initialSize, initialDistance;
        Cue cue;
        int index = -1, section = 1, logEnd, selected, route;
        float time, age, hold, warning, repeat, readSince, exitAge, zoom;
        Vector2Int cursor, lastDirection;
        bool modal, auto, heldLock, exiting, restored, waitNeutral, playbackStarted, deferredSkip;
        Vector3 focus;
        TutorialTipPanel skillTip;
        bool skillTipWaiting, tipDirectionNeutral=true;
        public bool Skipped { get; private set; }

        public LessonSession(ST01Tutorial cfg, PracticeBoard board, TutorialHud ui, List<Cue> sequence,
            Camera cam, Vector3 home, Quaternion rotation, float initialSize)
        {
            this.cfg = cfg;
            this.board = board;
            this.ui = ui;
            this.sequence = sequence;
            this.cam = cam;
            this.home = home;
            this.rotation = rotation;
            this.initialSize = initialSize;
            focus = cfg.map.FocusPosition;
            initialDistance = Mathf.Max(1f, Vector3.Dot(focus - home, rotation * Vector3.forward));
            zoom = 1;
            Next();
        }

        void Next()
        {
            cue = sequence[++index];
            age = warning = repeat = readSince = 0;
            route = 0;
            playbackStarted=false;
            lastDirection = Vector2Int.zero;
            waitNeutral = true;
            if (cue.step == Step.Attack) section = 2;
            if (cue.step == Step.PickBit || cue.id == 12) section = 3;
            if (cue.step == Step.Talk) log.Add(cue);
            selected = 0;
            cfg.tiles.ClearMovementRange();
            if (cue.Moving)
            {
                cursor = Path[0];
                cfg.tiles.ShowMovementRange(cue.step == Step.MoveClan ? board.clanRange : board.bitRange);
            }
            ui.Show(cue,section,auto);
            ui.Tick(time,age,cursor,selected);
        }

        List<Vector2Int> Path => cue.step == Step.MoveClan ? board.clanPath : board.bitPath;

        public bool Tick(LessonInput keys,float dt)
        {
            if (exiting) return ReturnToBattle(keys,dt);
            if (!keys.heldOptions) heldLock = false;
            // 戦闘中はカメラに一切書き込まない。スキップ要求は演出の完了後に表示。
            if (cue.step==Step.Exchange && playbackStarted)
            {
                if (keys.heldOptions && !heldLock)
                {
                    hold+=dt;
                    if (hold>=cfg.holdSeconds) { deferredSkip=true; heldLock=true; hold=0; }
                }
                else if (!keys.heldOptions) hold=0;
                if (cfg.Playback.Finished())
                {
                    Next();
                    if (deferredSkip) { deferredSkip=false; modal=true; ui.ConfirmSkip(true); }
                }
                return false;
            }
            if (modal)
            {
                if (keys.back) { modal = false; ui.ConfirmSkip(false); waitNeutral = true; }
                else if (keys.ok) Exit(true);
                return false;
            }

            // 長押し中はゲームの進行を保留する。ボタンを離せばその時点から再開。
            if (keys.heldOptions && !heldLock)
            {
                hold += dt;
                ui.Hold(hold/Mathf.Max(.4f,cfg.holdSeconds));
                if (hold >= Mathf.Max(.4f,cfg.holdSeconds))
                {
                    heldLock = modal = true;
                    hold = 0;
                    ui.Hold(0);
                    ui.ConfirmSkip(true);
                }
                return false;
            }
            if (hold > 0) { hold = 0; ui.Hold(0); }
            if (waitNeutral)
            {
                if (keys.neutral) waitNeutral = false;
                keys = default;
            }
            if (skillTip)
            {
                if (skillTipWaiting)
                {
                    if (skillTip.IsOpen) { skillTipWaiting=false; waitNeutral=true; }
                    return false;
                }
                if (keys.back || tipDirectionNeutral && keys.direction.x<0) skillTip.Previous();
                else if (keys.ok && skillTip.Advance())
                {
                    skillTip=null;
                    Next();
                }
                else if (tipDirectionNeutral && keys.direction.x>0 && skillTip.PageIndex==0) skillTip.Advance();
                tipDirectionNeutral=keys.direction.x==0;
                return false;
            }
            Vector2Int direction = Repeat(keys.direction,dt);
            if (logEnd > 0)
            {
                if (keys.back || keys.log)
                {
                    logEnd = 0;
                    ui.History(log,0);
                    waitNeutral = true;
                }
                else if (direction.y != 0)
                {
                    logEnd = Mathf.Clamp(logEnd - direction.y,Mathf.Min(5,log.Count),log.Count);
                    ui.History(log,logEnd);
                }
                return false;
            }
            if (cue.step == Step.Talk && keys.log)
            {
                logEnd = log.Count;
                ui.History(log,logEnd);
                return false;
            }

            age += dt;
            time += dt;
            if (warning > 0 && (warning -= dt) <= 0) ui.Warn("");
            if (cue.Automatic)
            {
                if (Animate()) Next();
            }
            else if (cue.step == Step.Talk)
            {
                if (keys.auto) { auto = !auto; ui.Auto(auto); readSince = 0; }
                if (!ui.IsRevealed)
                {
                    ui.Reveal(keys.ok ? ui.Length : Mathf.FloorToInt(age*cfg.charactersPerSecond));
                }
                else
                {
                    readSince += dt;
                    float pause = Mathf.Clamp(ui.Length*.055f + .85f, 1.45f, 5.5f);
                    if (keys.ok || (auto && readSince >= pause))
                    {
                        if (cue.id==14)
                        {
                            skillTip=ui.Tips();
                            skillTipWaiting=true;
                            tipDirectionNeutral=true;
                            waitNeutral=true;
                            ui.StartHealTip(skillTip,board.counter);
                            return false;
                        }
                        Next();
                    }
                }
            }
            else
            {
                if (cue.Moving && direction != Vector2Int.zero)
                {
                    Vector2Int dest = cursor + direction;
                    if (route+1 < Path.Count && Path[route+1] == dest) route++;
                    else if (route > 0 && Path[route-1] == dest) route--;
                    else WarnDirection();
                    cursor = Path[route];
                    if (route == Path.Count-1) ui.Warn("");
                }
                else if (cue.Menu && direction.y != 0)
                {
                    selected = (selected + 3 - direction.y) % 3;
                    ui.Warn("");
                }
                if (keys.ok)
                {
                    if (cue.Moving && route != Path.Count-1) WarnDirection();
                    else if (cue.Menu && selected != cue.GoalRow)
                        Warn("上下で金色の枠の項目を選択し、B で決定してください。");
                    else if (cue.step == Step.Finish) Exit(false);
                    else Next();
                }
                else if (keys.back && cue.step != Step.Finish)
                    Warn("練習を終了するには OPTIONS を長押ししてください。");
            }

            if (!exiting && cue.step != Step.Exchange)
            {
                AdjustCamera(dt);
                ui.Tick(time,age,cursor,selected);
            }
            return false;
        }

        void Warn(string text)
        {
            warning = 1.5f;
            ui.Warn(text);
        }

        void WarnDirection()
        {
            if (route >= Path.Count-1) return;
            var d = Path[route+1]-cursor;
            string label = d.x > 0 ? "右" : d.x < 0 ? "左" : d.y > 0 ? "上" : "下";
            Warn("十字キーの「"+label+"」で、光の道に沿って進みましょう。");
        }

        Vector2Int Repeat(Vector2Int d,float dt)
        {
            repeat -= dt;
            if (d == Vector2Int.zero) { lastDirection = d; return d; }
            if (lastDirection == d && repeat > 0) return Vector2Int.zero;
            repeat = lastDirection == d ? .18f : .32f;
            lastDirection = d;
            return d;
        }

        bool Animate()
        {
            if (!playbackStarted)
            {
                playbackStarted=true;
                cfg.Playback.Start(cue.step);
            }
            return cfg.Playback.Finished();
        }

        void AdjustCamera(float dt)
        {
            Vector3 dest = board.Point(cue.focus);
            float target = cfg.zoomRatio;
            if (cue.Moving) dest = Vector3.Lerp(dest,board.grid.CellToWorld(cursor),.42f);
            if (cue.step == Step.Talk) target *= .9f;
            if (cue.step == Step.Finish) { dest = cfg.map.FocusPosition; target=1; }
            // 上の予測パネルと下の会話欄を避ける。
            float slide = cue.step == Step.Talk ? -.65f : cue.step == Step.Target || cue.step == Step.Exchange ? .22f : -.18f;
            if (cue.step == Step.Finish) slide=0;
            dest += Vector3.ProjectOnPlane(rotation * Vector3.forward,board.grid.transform.up).normalized *
                    (slide * board.grid.CellSize);
            float k = 1f - Mathf.Exp(-4.6f*dt/Mathf.Max(.1f,cfg.cameraSeconds));
            focus = Vector3.Lerp(focus,dest,k);
            zoom = Mathf.Lerp(zoom,target,k);
            float distance = cam.orthographic ? initialDistance : initialDistance*zoom;
            if (cam.orthographic) cam.orthographicSize=initialSize*zoom;
            cam.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*distance,rotation);
        }

        void Exit(bool skip)
        {
            Skipped = skip;
            exiting = true;
            ui.ConfirmSkip(false);
            ui.History(log,0);
            ui.Hold(0);
        }

        bool ReturnToBattle(LessonInput input,float dt)
        {
            exitAge += dt;
            if (!restored)
            {
                ui.Fade(exitAge/.24f);
                if (exitAge >= .24f)
                {
                    restored = true;
                    cfg.RestoreView();
                    ui.HidePanels();
                    cam.transform.SetPositionAndRotation(home,rotation);
                }
                return false;
            }
            float progress = Mathf.Clamp01((exitAge-.3f)/.36f);
            ui.Fade(1-progress);
            if (progress < 1) return false;
            // 決定ボタンが押しっぱなしでも本戦の最初の行動として使わない。
            return input.neutral || exitAge > 1.6f;
        }
    }
}

