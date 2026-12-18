using System;
using System.Collections.Generic;
using System.Collections;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Shape = Twilight.Training.TutorialInk.Shape;

namespace Twilight.Training
{
    // 再生中だけ独立した Canvas を生成する。BattleCanvas の名前や子構造は変えない。
    [DisallowMultipleComponent]
    public sealed class TutorialHud : MonoBehaviour
    {
        static readonly Color Gold = new Color32(255,223,148,255);
        static readonly Color Pale = new Color32(247,249,255,255);
        static readonly Color Blue = new Color32(149,213,255,255);
        static readonly Color Soft = new Color32(190,203,220,255);
        static readonly Color Mint = new Color32(142,255,195,255);
        static readonly Color Red = new Color32(255,159,150,255);
        static readonly Color Deep = new Color32(5,14,34,239);
        static readonly Color Dim = new Color32(1,6,20,190);
        static readonly Vector2 Mid = new Vector2(.5f,.5f);
        static readonly Vector2 Bottom = new Vector2(.5f,0);
        static readonly Vector2 Top = new Vector2(.5f,1);

        ST01Tutorial cfg;
        PracticeBoard board;
        Camera cam;
        PracticeMenus menus;
        PracticeForecast battleForecast;
        [SerializeField] RectTransform canvas;
        TutorialInk world;
        [SerializeField] RectTransform talk, guide, box, skip, history, meter, portrait, arrow, hp, curtain;
        [SerializeField] RectTransform panelGlow, rowMark, hpLeft, hpRight;
        [SerializeField] RectTransform existingFrame, existingCursor, targetGuide;
        [SerializeField] TextMeshProUGUI chapter, speaker, body, autoLabel, prompt, detail, warn, enemyHP, clanHP;
        [SerializeField] TextMeshProUGUI forecast, log, page, confirmation, reaction, damage, skipLabel;
        [SerializeField] TextMeshProUGUI[] commands = new TextMeshProUGUI[3];
        [SerializeField] Image face, fade;
        Vector2 portraitHome, reactionHome, guideMin, guideMax, guideHome;
        Color portraitTint;
        bool existingMenu, existingForecast;
        Vector2Int? lastMarked;
        int lastClan=-1, lastEnemy=-1;
        bool lastHealing;
        Cue cue;
        public int Length { get; private set; }
        public bool IsRevealed => body.maxVisibleCharacters >= Length;

        // Editor の設定ツールから一度だけ構築し、生成した子 UI をシーンに保存できる。
        // 実行時には保存済みのレイアウトを複製する。シーンの編集内容を上書きしない。
        public void Build(ST01Tutorial owner)
        {
            cfg = owner;
            canvas = (RectTransform)transform;
            Canvas c = gameObject.AddComponent<Canvas>();
            c.renderMode = RenderMode.ScreenSpaceOverlay;
            c.sortingOrder = 31000;
            var scale = gameObject.AddComponent<CanvasScaler>();
            scale.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution = new Vector2(1920,1080);
            scale.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            gameObject.AddComponent<GraphicRaycaster>();
            Fill(canvas, "Input shield", Color.clear).raycastTarget = true;
            BuildHeader();
            BuildConversation();
            BuildGuide();
            BuildCommands();
            existingFrame = R(canvas,"Existing command highlight",0,0,0,0);
            Art(existingFrame,Shape.RowFrame,Gold);
            existingFrame.gameObject.SetActive(false);
            existingCursor = R(canvas,"Existing command cursor",0,0,0,4);
            Art(existingCursor,Shape.Line,Blue);
            existingCursor.gameObject.SetActive(false);
            BuildModals();
        }

        public void PreviewDesign(ST01Tutorial owner)
        {
            face.sprite=owner.bitPortrait;
            face.enabled=face.sprite != null;
            speaker.text="ビット";
            body.text="クランさん、お兄様。戦いの作法は覚えていらっしゃいますか？";
            body.maxVisibleCharacters=int.MaxValue;
            chapter.text="戦闘訓練　01 / 03　移動";
            talk.gameObject.SetActive(true);
        }

        internal void Bind(ST01Tutorial owner, PracticeBoard data, RectTransform worldRoot, PracticeMenus existing, PracticeForecast preview)
        {
            cfg=owner;
            board=data;
            menus=existing;
            battleForecast=preview;
            cam=cfg.map.TargetCamera;
            var mainCanvas=cfg.battleUI.GetComponent<Canvas>();
            if (mainCanvas) GetComponent<Canvas>().sortingLayerID=mainCanvas.sortingLayerID;
            var scale=worldRoot.gameObject.AddComponent<CanvasScaler>();
            scale.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scale.referenceResolution=new Vector2(1920,1080);
            scale.screenMatchMode=CanvasScaler.ScreenMatchMode.Expand;
            world=Art(Full(worldRoot,"Spotlight"),Shape.Board,Gold);
            world.lens=cam;
            world.board=board;
            world.shade=cfg.dimOpacity;
            portraitHome=portrait.anchoredPosition;
            portraitTint=face.color;
            reactionHome=reaction.rectTransform.anchoredPosition;
            guideMin=guide.anchorMin; guideMax=guide.anchorMax; guideHome=guide.anchoredPosition;
            talk.gameObject.SetActive(false);
            var tip=GetComponentInChildren<TutorialTipPanel>(true);
            if (tip) tip.Close();
        }

        RectTransform Rect(Transform parent, string title, float x, float y, float w, float h, Vector2 anchor)
        {
            var node = new GameObject(title, typeof(RectTransform));
            node.layer = canvas.gameObject.layer;
            var rect = (RectTransform)node.transform;
            rect.SetParent(parent,false);
            rect.anchorMin = rect.anchorMax = anchor;
            rect.pivot = Mid;
            rect.sizeDelta = new Vector2(w,h);
            rect.anchoredPosition = new Vector2(x,y);
            return rect;
        }

        RectTransform R(Transform parent, string name, float x, float y, float w, float h) =>
            Rect(parent,name,x,y,w,h,Mid);

        RectTransform Full(Transform parent, string name)
        {
            var r = R(parent,name,0,0,0,0);
            r.anchorMin = Vector2.zero;
            r.anchorMax = Vector2.one;
            r.offsetMin = r.offsetMax = Vector2.zero;
            return r;
        }

        static Image Pic(RectTransform r, Color color, Sprite sprite = null)
        {
            var im = r.gameObject.AddComponent<Image>();
            im.raycastTarget = false;
            im.sprite = sprite;
            im.color = color;
            return im;
        }

        Image Fill(Transform parent, string name, Color color) => Pic(Full(parent,name),color);

        static TutorialInk Art(RectTransform r, Shape shape, Color color)
        {
            var art = r.gameObject.AddComponent<TutorialInk>();
            art.raycastTarget = false;
            art.shape = shape;
            art.ink = color;
            return art;
        }

        void Rule(Transform root, float x, float y, float w, Color tint, float h=2) =>
            Art(R(root,"Filigree",x,y,w,h), Shape.Line, tint);

        TextMeshProUGUI Text(Transform parent, string value, float x, float y, float w, float h,
                             float size, Color tint, TextAlignmentOptions align=TextAlignmentOptions.Center)
        {
            var t = R(parent, "Label", x,y,w,h).gameObject.AddComponent<TextMeshProUGUI>();
            t.raycastTarget = false;
            t.font = cfg.font;
            t.fontSizeMax = t.fontSize = size;
            t.fontSizeMin = size*.72f;
            t.enableAutoSizing = true;
            t.color = tint;
            t.richText = false;
            t.alignment = align;
            t.textWrappingMode = TextWrappingModes.Normal;
            t.overflowMode = TextOverflowModes.Ellipsis;
            t.text = value;
            return t;
        }

        void Key(Transform parent,string key,Color color,float x,float y)
        {
            Art(R(parent,key,x,y,37,37),Shape.Key,color);
            var label = Text(parent,key,x,y,32,36,22,color);
            label.fontStyle = FontStyles.Bold;
        }

        void Plate(RectTransform r)
        {
            Art(Full(r,"Lacquer"),Shape.Pane,Gold);
            float h = r.sizeDelta.y;
            float w = r.sizeDelta.x;
            Rule(r,0,h*.5f-1,w,Gold,3);
            Rule(r,0,-h*.5f+1,w,Gold);
        }

        void BuildHeader()
        {
            var corner = Rect(canvas,"Lesson",-171,-49,406,74,Top);
            Plate(corner);
            Art(R(corner,"Crest",-151,0,88,34),Shape.Crest,Gold);
            chapter = Text(corner,"",42,0,307,48,26,Gold);
            var hold = Rect(canvas,"Hold",217,-49,324,68,Top);
            Plate(hold);
            skipLabel = Text(hold,"OPTIONS  長押しでスキップ",0,2,296,46,22,Pale);
            meter = R(hold,"Hold fill",-143,-25,286,4);
            meter.pivot = new Vector2(0,.5f);
            Pic(meter, Gold);
            meter.localScale = new Vector3(0,1,1);
        }

        void BuildConversation()
        {
            talk = Rect(canvas,"Conversation",0,118,0,236,Bottom);
            talk.anchorMin = Vector2.zero;
            talk.anchorMax = new Vector2(1,0);
            Art(Full(talk,"Base shade"),Shape.Pane,Gold);
            var bg = Pic(Full(talk,"StatusPanel background"),new Color(1,1,1,cfg.dialogueBackgroundOpacity),
                         cfg.dialogueBackground);
            bg.enabled = cfg.dialogueBackground != null;
            bg.preserveAspect = false;
            if (cfg.dialogueBackground && cfg.dialogueBackground.border.sqrMagnitude > 0)
                bg.type = Image.Type.Sliced;
            var shade=Fill(talk,"Text readability",new Color(.035f,.060f,.105f,.48f));
            shade.enabled = cfg.dialogueBackground != null;
            Rule(talk,0,117,2400,Gold,4);
            Rule(talk,0,111,1880,new Color32(194,225,255,122));
            Art(R(talk,"Dawn",0,118,155,53),Shape.Crest,Gold);

            portrait = R(talk,"Portrait",-720,34,402,532);
            face = Pic(portrait, Color.white);
            face.preserveAspect = true;
            reaction = Text(talk,"",-538,240,62,76,54,Gold);
            reaction.name="Reaction";
            reaction.fontStyle = FontStyles.Bold;
            var sombra = reaction.gameObject.AddComponent<Shadow>();
            sombra.effectColor = Color.black;
            sombra.effectDistance = new Vector2(2,-2);

            Pic(R(talk,"Name band",-278,74,478,49),new Color32(16,45,88,150));
            Rule(talk,-278,51,488,Blue,5);
            Rule(talk,-278,51,378,Pale,1.5f);
            speaker = Text(talk,"",-278,77,420,45,32,Pale);
            speaker.name="SpeakerName";
            body = Text(talk,"",132,-27,1284,137,37,Pale,TextAlignmentOptions.Left);
            body.name="DialogueText";
            body.lineSpacing = 5;
            var bodyShadow = body.gameObject.AddComponent<Shadow>();
            bodyShadow.effectColor = new Color(0,0,0,.8f);
            bodyShadow.effectDistance = new Vector2(1,-2);
            body.overflowMode = TextOverflowModes.Ellipsis;
            Key(talk,"Y",Gold,293,78);
            Text(talk,"ログ",354,78,71,44,24,Pale);
            Key(talk,"X",Blue,458,78);
            autoLabel = Text(talk,"自動再生",565,78,156,45,24,Pale);
            autoLabel.name="Auto playback label";
            Key(talk,"B",Mint,786,-67);
            Text(talk,"次へ",850,-67,76,48,25,Pale);
            Art(R(talk,"Next",907,-67,32,24),Shape.Arrow,Gold);
            ApplyConversationSkin(cfg);
            FixConversationLayout();
            talk.gameObject.SetActive(false);
        }

        // 前回のレイアウトを残して会話テキストの背景だけ差し替える。
        public void ApplyConversationSkin(ST01Tutorial owner)
        {
            if (!talk || !body || !speaker) return;
            Transform bgNode=talk.Find("StatusPanel background");
            if (!bgNode) return;
            Image bg=bgNode.GetComponent<Image>();
            if (!bg) return;
            bg.sprite=owner.dialogueBackground;
            bg.enabled=bg.sprite!=null;
            bg.color=new Color(1,1,1,owner.dialogueBackgroundOpacity);
            bg.preserveAspect=false;
            bg.type=bg.sprite && bg.sprite.border.sqrMagnitude>0 ? Image.Type.Sliced : Image.Type.Simple;
            // 横長のテキスト欄として独立させ、立ち絵の後ろに別の黒い帯を敷かない。
            var rect=bg.rectTransform;
            rect.anchorMin=new Vector2(.22f,0);
            rect.anchorMax=new Vector2(.99f,1);
            rect.offsetMin=new Vector2(0,6);
            rect.offsetMax=new Vector2(0,-6);
            foreach (string name in new[]{"Base shade","Text readability","Dawn"})
            {
                var node=talk.Find(name);
                if (node) node.gameObject.SetActive(!bg.sprite && name=="Base shade");
            }
            foreach (Transform child in talk)
                if (child.name=="Filigree" && child is RectTransform rt && rt.anchoredPosition.y>100)
                    child.gameObject.SetActive(false);
            body.color=bg.sprite ? owner.dialogueTextColor : Pale;
            var shadow=body.GetComponent<Shadow>();
            if (shadow) shadow.enabled=false;
            Transform nameBand=talk.Find("Name band");
            if (nameBand && nameBand.GetComponent<Image>())
            {
                Image nameImage=nameBand.GetComponent<Image>();
                nameImage.sprite=owner.dialogueNameBackground;
                nameImage.enabled=owner.dialogueNameBackground!=null;
                nameImage.color=Color.white;
                nameImage.type=nameImage.sprite && nameImage.sprite.border.sqrMagnitude>0 ?
                    Image.Type.Sliced : Image.Type.Simple;
                speaker.color=nameImage.enabled ? Pale : body.color;
            }
            // Controller guide の文字も同じコントラストへ。
            foreach (Transform child in talk)
                if (child.GetComponent<TextMeshProUGUI>() is TextMeshProUGUI t &&
                    (t.text=="ログ" || t.text=="自動再生" || t.text=="次へ"))
                    t.color=body.color;
        }

        // One-time migration only: the saved hierarchy owns these RectTransforms afterwards.
        public void FixConversationLayout()
        {
            if (!talk || !body || !speaker) return;
            talk.anchorMin=new Vector2(0,0);
            talk.anchorMax=new Vector2(1,0);
            talk.sizeDelta=new Vector2(0,252);
            talk.anchoredPosition=new Vector2(0,126);
            PlaceDialogue(talk.Find("StatusPanel background") as RectTransform,.22f,.99f,6,6);
            // Text stretches with the actual window; reserve a separate bottom strip for next.
            PlaceDialogue(body.rectTransform,.245f,.965f,58,69);
            body.alignment=TextAlignmentOptions.TopLeft;
            body.margin=new Vector4(8,4,8,4);
            body.fontSize=36; body.fontSizeMax=36; body.fontSizeMin=26;
            body.enableAutoSizing=true;
            body.overflowMode=TextOverflowModes.Overflow;
            AnchorAt(speaker.rectTransform,.245f,235,93);
            AnchorAt(portrait,.11f,0,35);
            AnchorAt(reaction.rectTransform,.11f,165,245);
            foreach (Transform child in talk)
            {
                if (!(child is RectTransform r)) continue;
                float x=r.anchoredPosition.x;
                if (child.name=="Name band" || (child.name=="Filigree" && r.anchoredPosition.y<100))
                    AnchorAt(r,.245f,235,child.name=="Name band" ? 93 : 70);
                // Controller labels follow the right edge, not a fixed 1920-position.
                else if (x>=270 && child!=body.transform && child!=speaker.transform)
                    AnchorAt(r,1,x-960,r.anchoredPosition.y>0 ? 93 : -91);
            }
        }

        static void AnchorAt(RectTransform r,float x,float dx,float y)
        {
            if (!r) return;
            r.anchorMin=r.anchorMax=new Vector2(x,.5f);
            r.anchoredPosition=new Vector2(dx,y);
        }

        static void PlaceDialogue(RectTransform r,float left,float right,float bottom,float top)
        {
            if (!r) return;
            r.anchorMin=new Vector2(left,0);
            r.anchorMax=new Vector2(right,1);
            r.offsetMin=new Vector2(0,bottom);
            r.offsetMax=new Vector2(0,-top);
        }

        public Image ConversationBackground => talk ? talk.Find("StatusPanel background")?.GetComponent<Image>() : null;
        public TextMeshProUGUI ConversationText => body;
        public TextMeshProUGUI ConversationName => speaker;
        public RectTransform ConversationPortrait => portrait;
        public RectTransform ConversationPanel => talk;

        public void UpgradeControls()
        {
            foreach (var label in GetComponentsInChildren<TextMeshProUGUI>(true))
                if (label.text=="A" || label.text=="B") label.text=label.text=="A" ? "B" : "A";
        }

        void BuildGuide()
        {
            guide = Rect(canvas,"Instruction",0,240,1240,165,Bottom);
            Plate(guide);
            Art(R(guide,"Dawn",0,82,144,37),Shape.Crest,Gold);
            prompt = Text(guide,"",-61,25,1040,54,35,Gold,TextAlignmentOptions.Left);
            detail = Text(guide,"",-61,-31,1040,65,27,Pale,TextAlignmentOptions.Left);
            prompt.name="InstructionTitle";
            detail.name="InstructionDetail";
            Pic(R(guide,"Divider",470,0,1,91),new Color32(214,192,130,144));
            confirmation = Text(guide,"決定",570,0,73,44,25,Pale);
            Key(guide,"B",Mint,507,0);
            warn = Text(guide,"",0,122,1030,54,29,Gold);
            var shadow = warn.gameObject.AddComponent<Shadow>();
            shadow.effectDistance = new Vector2(2,-2);
            shadow.effectColor = Color.black;
            guide.gameObject.SetActive(false);
            targetGuide = Rect(canvas,"Attack guide position",0,-181,0,0,Top);
        }

        void BuildCommands()
        {
            box = Rect(canvas,"Guided command",560,-368,328,362,new Vector2(0,1));
            if (cfg.frame) Pic(Full(box,"Window"),Color.white,cfg.frame);
            else Plate(box);
            panelGlow = R(box,"Required row",0,0,283,94);
            if (cfg.lightBand) Pic(panelGlow,new Color(1,1,1,.66f),cfg.lightBand);
            else Art(panelGlow,Shape.Line,new Color32(250,198,78,90));
            for (int i=0;i<3;i++)
            {
                commands[i]=Text(box,"",0,82-i*82,249,63,36,Pale);
                if (i<2) Rule(box,0,41-i*82,238,new Color32(255,212,138,150));
            }
            arrow = R(box,"Target",-173,0,42,41);
            Art(arrow,Shape.Arrow,Gold);
            rowMark = R(box,"Cursor",0,0,252,5);
            Art(rowMark,Shape.Line,Blue);
            box.gameObject.SetActive(false);
        }

        void BuildModals()
        {
            history = Full(canvas,"Log");
            Pic(history,Dim);
            var card = R(history,"Pages",0,0,1416,760);
            Plate(card);
            Text(card,"会話ログ",0,306,800,70,38,Gold);
            Rule(card,0,257,1230,Gold);
            log = Text(card,"",0,0,1272,490,28,Pale,TextAlignmentOptions.TopLeft);
            log.lineSpacing=5;
            page = Text(card,"",0,-312,900,48,25,Blue);
            history.gameObject.SetActive(false);

            skip = Full(canvas,"Skip");
            Pic(skip, Dim);
            var ask = R(skip,"Prompt",0,0,902,337);
            Plate(ask);
            Art(R(ask,"Crest",0,164,176,58),Shape.Crest,Gold);
            Text(ask,"練習を終了しますか？",0,80,828,70,39,Gold);
            Text(ask,"初期配置に戻り、最初のターンから本戦が始まります。",0,10,826,64,27,Pale);
            Rule(ask,0,-36,810,Blue);
            Key(ask,"A",Red,-265,-97);
            Text(ask,"練習を続ける",-149,-97,184,54,26,Pale);
            Key(ask,"B",Mint,55,-97);
            Text(ask,"本戦へ進む",160,-97,180,54,26,Pale);
            skip.gameObject.SetActive(false);

            curtain = Full(canvas,"Reset");
            fade = Pic(curtain, Color.clear);
            curtain.gameObject.SetActive(false);
        }

        internal void Show(Cue next, int section, bool auto)
        {
            StoryRow(null);
            cue = next;
            bool cinematic=cue.step==Step.Exchange;
            world.enabled=!cinematic && cue.step!=Step.Restore;
            chapter.transform.parent.gameObject.SetActive(!cinematic);
            skipLabel.transform.parent.gameObject.SetActive(!cinematic);
            world.cue = cue;
            world.SetVerticesDirty();
            chapter.text = section == 1 ? "戦闘訓練　01 / 03　移動" :
                           section == 2 ? "戦闘訓練　02 / 03　攻撃" : "戦闘訓練　03 / 03　戦技";
            bool line = cue.step == Step.Talk;
            talk.gameObject.SetActive(line);
            guide.gameObject.SetActive(!line && !cue.Automatic);
            existingMenu = menus.Show(cue,board);
            if (cue.Menu && !existingMenu)
                throw new InvalidOperationException("既存コマンド UI を接続してください。");
            box.gameObject.SetActive(cue.Menu && !existingMenu);
            // 選択枠は StoryRow で実コマンド行に直接表示する。
            if(existingFrame) existingFrame.gameObject.SetActive(false);
            if(existingCursor) existingCursor.gameObject.SetActive(false);
            existingForecast=battleForecast.Show(cue,board);
            if (cue.step==Step.Target && !existingForecast)
                throw new InvalidOperationException("既存の攻撃予測 UI を接続してください。");
            if (hp) hp.gameObject.SetActive(false);
            bool targetPosition=cue.step==Step.Target && existingForecast && targetGuide;
            guide.anchorMin=targetPosition ? targetGuide.anchorMin : guideMin;
            guide.anchorMax=targetPosition ? targetGuide.anchorMax : guideMax;
            guide.anchoredPosition=targetPosition ? targetGuide.anchoredPosition : guideHome;
            if (damage) damage.gameObject.SetActive(false);
            warn.text = "";
            if (line)
            {
                face.sprite = cfg.Portrait(cue);
                face.enabled = face.sprite != null;
                speaker.text = cue.name;
                body.maxVisibleCharacters = int.MaxValue;
                body.text = cue.text;
                body.ForceMeshUpdate();
                Length = Mathf.Max(body.textInfo.characterCount,body.text.Length);
                body.maxVisibleCharacters = 0;
                reaction.text = cue.reaction == "Rea2" ? "？" : cue.reaction == "Rea1" ? "！" : "";
                Auto(auto);
            }
            else
            {
                prompt.text = cue.prompt;
                detail.text = cue.detail;
                confirmation.text = cue.step == Step.Finish ? "本戦" : "決定";
            }
            if (cue.Menu && !existingMenu)
            {
                bool arts = cue.step == Step.HealSkill;
                commands[0].text = arts ? "癒しの祈り" : "攻撃";
                commands[1].text = arts ? "導き" : "戦技";
                commands[2].text = arts ? "ナイチンゲール" : "待機";
                panelGlow.anchoredPosition = new Vector2(0,82 - cue.GoalRow * 82);
            }
        }

        public void Tick(float time, float elapsed, Vector2Int cursor, int selected)
        {
            world.elapsed = elapsed;
            world.clock = time;
            world.cursor = cursor;
            world.SetVerticesDirty();
            if (cue.step == Step.Talk)
            {
                float intro = 1 - Mathf.SmoothStep(0,1,elapsed/.22f);
                float lift = cue.reaction == "Rea3" && elapsed < .45f ?
                    10 * Mathf.Sin(elapsed/.45f*Mathf.PI) : 0;
                portrait.anchoredPosition = portraitHome + new Vector2(-20*intro,lift);
                face.color = new Color(portraitTint.r,portraitTint.g,portraitTint.b,portraitTint.a*(1-intro));
                reaction.rectTransform.anchoredPosition = reactionHome + Vector2.up*(4*Mathf.Sin(time*4));
            }
            // 本来の GridDebugView のマスを使い、既存の色と選択枠を保持する。
            Vector2Int? mark = cue.Moving ? cursor :
                cue.step == Step.PickClan ? board.clan.State.Position :
                cue.step == Step.PickBit ? board.bit.State.Position :
                cue.step == Step.Target ? board.enemyTile :
                cue.step == Step.Preview || cue.step == Step.Heal ? board.BitStop :
                cue.step == Step.Attack ? board.ClanStop :
                cue.step == Step.Skill || cue.step == Step.HealSkill ? board.BitStop : (Vector2Int?)null;
            if (mark.HasValue && lastMarked != mark)
            {
                cfg.tiles.SetSelectedCell(mark.Value);
                lastMarked = mark;
            }
            if (cue.Menu && existingMenu)
            {
                menus.Focus(cue,selected);
                StoryRow(menus.Row(cue, selected));
                if (cue.step == Step.HealSkill) menus.UpdateSkill(selected,board.counter);
            }
            else if (cue.Menu)
            {
                float pulse = Mathf.Sin(time*5);
                arrow.anchoredPosition = new Vector2(-165+7*pulse,82-cue.GoalRow*82);
                panelGlow.localScale = new Vector3(1+.03f*pulse,1,1);
                rowMark.anchoredPosition = new Vector2(0,52-selected*82);
                for (int i=0;i<commands.Length;i++)
                    commands[i].color = i == selected ? Pale : i == cue.GoalRow ? Gold : Soft;
            }
        }

        public void Reveal(int count) => body.maxVisibleCharacters = Mathf.Min(Length,count);
        public void Auto(bool on)
        {
            autoLabel.text = on ? "自動再生中" : "自動再生";

        }
        public void Warn(string value) => warn.text = value;
        public void Hold(float value) => meter.localScale = new Vector3(Mathf.Clamp01(value),1,1);
        public void ConfirmSkip(bool open) => skip.gameObject.SetActive(open);

        internal void History(List<Cue> lines, int end)
        {
            history.gameObject.SetActive(end>0);
            if (end<=0) return;
            var result = new StringBuilder();
            int start = Mathf.Max(0,end-5);
            for (int i=start; i<end; i++)
            {
                if (i>start) result.Append("\n\n");
                result.Append(lines[i].name).Append("　　").Append(lines[i].text);
            }
            log.text = result.ToString();
            page.text = $"{start+1} - {end} / {lines.Count}　　上下で移動　　 A で閉じる";
        }

        public void Fade(float amount)
        {
            curtain.gameObject.SetActive(amount>0);
            fade.color = new Color(.016f,.034f,.085f,Mathf.Clamp01(amount));
        }

        // 他ステージの会話は保存済みのUIを複製し、練習用ボードには依存しない。
        internal void BeginStory(ST01Tutorial owner)
        {
            cfg=owner;
            var mainCanvas=owner.battleUI ? owner.battleUI.GetComponent<Canvas>() : null;
            if (mainCanvas) GetComponent<Canvas>().sortingLayerID=mainCanvas.sortingLayerID;
            HidePanels();
            if(chapter) chapter.transform.parent.gameObject.SetActive(false);
            if(skipLabel) skipLabel.transform.parent.gameObject.SetActive(false);
            if (curtain) curtain.gameObject.SetActive(false);
        }

        internal void ShowStoryLine(Cue line,Sprite image,bool auto)
        {
            StoryRow(null);
            guide.gameObject.SetActive(false);
            talk.gameObject.SetActive(true);
            face.sprite=image;
            face.enabled=image!=null;
            speaker.text=line.name;
            body.text=line.text;
            body.maxVisibleCharacters=int.MaxValue;
            body.ForceMeshUpdate();
            Length=Mathf.Max(body.textInfo.characterCount,body.text.Length);
            body.maxVisibleCharacters=0;
            reaction.text=line.reaction=="Rea1" ? "！" : line.reaction=="Rea2" ? "？" : "";
            Auto(auto);
        }

        internal TutorialTipPanel Tips()
        {
            var panel=GetComponentInChildren<TutorialTipPanel>(true);
            if (!panel) panel=TutorialTipPanel.Create((RectTransform)transform,cfg.font,cfg.frame);
            return panel;
        }

        internal void HideStoryConversation() => talk.gameObject.SetActive(false);
        internal void StoryGuide(string heading,string message)
        {
            talk.gameObject.SetActive(false);
            guide.gameObject.SetActive(true);
            prompt.text=heading;
            detail.text=message;
            warn.text="";
            confirmation.text="決定";
        }

        RectTransform storyTarget, storyMapCursor;
        internal void StoryTarget(Camera lens,BattleGrid grid,Vector2Int? cell)
            => DrawStoryMarker(ref storyTarget,"Practice destination glow",Gold,lens,grid,cell,1f);

        internal void StoryMapCursor(Camera lens,BattleGrid grid,Vector2Int? cell)
            => DrawStoryMarker(ref storyMapCursor,"Practice current cursor",Blue,lens,grid,cell,.78f);

        void DrawStoryMarker(ref RectTransform marker,string label,Color color,Camera lens,BattleGrid grid,Vector2Int? cell,float scale)
        {
            if(!cell.HasValue || !lens || !grid)
            {
                if(marker) marker.gameObject.SetActive(false);
                return;
            }
            if(!marker)
            {
                marker=R(canvas,label,0,0,40,40);
                Art(marker,Shape.RowFrame,color);
                // コマンドや会話のレイアウトは変えない。再生中だけ表示する。
                marker.SetSiblingIndex(Mathf.Min(1,canvas.childCount-1));
            }
            var center=grid.CellToWorld(cell.Value)+grid.transform.up*.1f;
            var screen=lens.WorldToScreenPoint(center);
            if(screen.z<=0) { marker.gameObject.SetActive(false);return; }
            marker.gameObject.SetActive(true);
            if(RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas,screen,null,out var local))
                marker.anchoredPosition=local;
            var right=lens.WorldToScreenPoint(center+grid.transform.right*grid.CellSize*.45f);
            float size=Mathf.Clamp(Vector2.Distance(screen,right)*2/Mathf.Max(.01f,GetComponent<Canvas>().scaleFactor),34,132)*scale;
            marker.sizeDelta=new Vector2(size,size*.6f);
            var ink=marker.GetComponent<TutorialInk>();
            ink.clock=Time.unscaledTime;ink.SetVerticesDirty();
        }

        internal void HideStoryGuide()
        {
            guide.gameObject.SetActive(false);
            talk.gameObject.SetActive(false);
            if(storyTarget) storyTarget.gameObject.SetActive(false);
            if(storyMapCursor) storyMapCursor.gameObject.SetActive(false);
            StoryRow(null);
        }

        // チュートリアルの選択 index で既存の Highlight を直接駆動する。
        // EventSystem や UISelectHighlight の IsInteractable 判定に依存しない。
        // 新しい Canvas・枠・Image は作らない。
        RectTransform commandRow;
        NativeCommandLight commandLight;
        RectTransform missingLightParent;

        internal void StoryRow(RectTransform row)
        {
            if(existingFrame) existingFrame.gameObject.SetActive(false);
            if(existingCursor) existingCursor.gameObject.SetActive(false);

            if(!row || !row.gameObject.activeInHierarchy)
            {
                ReleaseCommandGlow();
                return;
            }

            if(commandRow!=row || commandLight==null || !commandLight.Valid)
            {
                // GoldBattleMenu の Commands / Skills 階層にある共通 Highlight。
                // 同じメニュー内で行が変わるだけなら所有権を維持する。
                var effect=FindCommandHighlight(row);
                if(commandLight!=null && (!commandLight.Valid || commandLight.Effect!=effect))
                {
                    commandLight.Restore();
                    commandLight=null;
                }
                if(commandLight==null && effect)
                    commandLight=new NativeCommandLight(effect, cfg ? cfg.lightBand : null);
                if(commandLight==null && missingLightParent!=row.parent)
                {
                    missingLightParent=row.parent as RectTransform;
                    Debug.LogWarning("[Tutorial] 選択行の親に既存の Highlight (UISelectHighlight) がありません: "+row.name,row);
                }
            }
            commandRow=row;
            if(commandLight!=null) commandLight.Draw(row);
        }

        static UISelectHighlight FindCommandHighlight(RectTransform row)
        {
            // 実際に選択中の行と同じ親を優先する。
            // 別のメニュー（通常コマンドと戦技一覧）の Highlight を混同しない。
            var parent=row.parent;
            if(!parent) return null;
            var named=parent.Find("Highlight");
            if(named && named.TryGetComponent<UISelectHighlight>(out var preferred)) return preferred;
            foreach(Transform child in parent)
                if(child.TryGetComponent<UISelectHighlight>(out var effect)) return effect;

            // 行がコンテナで包まれている場合も、その直上の既存 Highlight だけ探す。
            parent=parent.parent;
            if(!parent) return null;
            named=parent.Find("Highlight");
            if(named && named.TryGetComponent<UISelectHighlight>(out preferred)) return preferred;
            return null;
        }

        void LateUpdate()
        {
            if(!commandRow || !commandRow.gameObject.activeInHierarchy)
            {
                if(commandLight!=null) ReleaseCommandGlow();
                return;
            }
            if(commandLight!=null && commandLight.Valid)
                commandLight.Draw(commandRow);
        }

        void ReleaseCommandGlow()
        {
            commandRow=null;
            if(commandLight!=null) commandLight.Restore();
            commandLight=null;
            missingLightParent=null;
        }

        void OnDisable() => ReleaseCommandGlow();
        void OnDestroy() => ReleaseCommandGlow();

        // 既存 Image を一時的に借りる。通常戦闘に戻る際は元の設定をすべて復元。
        sealed class NativeCommandLight
        {
            public UISelectHighlight Effect { get; }
            readonly RectTransform rect;
            readonly Image image;
            readonly bool wasActive, wasEnabled, imageEnabled, raycast, maskable, preserveAspect;
            readonly Color oldColor;
            readonly Sprite oldSprite, goldSprite;
            readonly Image.Type oldType;
            readonly Vector2 anchorMin,anchorMax,pivot,size;
            readonly Vector3 position,scale;
            readonly Quaternion rotation;
            readonly int sibling;
            readonly Vector3[] corners=new Vector3[4];
            RectTransform lastRow;
            float changedAt;

            public bool Valid => Effect && rect && image;

            public NativeCommandLight(UISelectHighlight effect,Sprite fallback)
            {
                Effect=effect;
                rect=effect.GetComponent<RectTransform>();
                image=effect.GetComponent<Image>();
                wasActive=effect.gameObject.activeSelf;
                wasEnabled=effect.enabled;
                imageEnabled=image.enabled;
                raycast=image.raycastTarget;
                maskable=image.maskable;
                preserveAspect=image.preserveAspect;
                oldColor=image.color;
                oldSprite=image.sprite;
                goldSprite=oldSprite ? oldSprite : fallback;
                oldType=image.type;
                anchorMin=rect.anchorMin;anchorMax=rect.anchorMax;pivot=rect.pivot;
                size=rect.sizeDelta;position=rect.anchoredPosition3D;scale=rect.localScale;
                rotation=rect.localRotation;sibling=rect.GetSiblingIndex();

                // 通常版 LateUpdate が Image.enabled=false に戻すのを防ぐ。
                Effect.enabled=false;
                if(!wasActive) effect.gameObject.SetActive(true);
            }

            public void Draw(RectTransform row)
            {
                if(!Valid || !row || !row.gameObject.activeInHierarchy) return;
                if(!(rect.parent is RectTransform parent)) return;
                // レイアウトを再生成せず、実ボタンの座標・大きさから既存光を追従させる。
                row.GetWorldCorners(corners);
                Vector2 min=parent.InverseTransformPoint(corners[0]);
                Vector2 max=min;
                for(int i=1;i<corners.Length;i++)
                {
                    Vector2 point=parent.InverseTransformPoint(corners[i]);
                    min=Vector2.Min(min,point);
                    max=Vector2.Max(max,point);
                }
                if(row!=lastRow){lastRow=row;changedAt=Time.unscaledTime;}
                Effect.enabled=false;
                if(!rect.gameObject.activeSelf) rect.gameObject.SetActive(true);
                rect.anchorMin=rect.anchorMax=parent.pivot;
                rect.pivot=Mid;
                rect.localRotation=Quaternion.identity;
                rect.localScale=Vector3.one;
                rect.sizeDelta=max-min+new Vector2(20,20);
                Vector2 center=(min+max)*.5f;
                rect.anchoredPosition3D=new Vector3(center.x,center.y,0);
                // 元の描画順を維持し、透明なコマンドの文字の後ろで光る。
                image.sprite=goldSprite;
                image.type=Image.Type.Simple;
                image.preserveAspect=false;
                image.raycastTarget=false;
                image.maskable=false;
                float pulse=.5f+.5f*Mathf.Cos((Time.unscaledTime-changedAt)*4f);
                image.color=new Color(1,1,1,.72f+.28f*pulse);
                image.enabled=true;
            }

            public void Restore()
            {
                if(!Valid) return;
                rect.anchorMin=anchorMin;rect.anchorMax=anchorMax;rect.pivot=pivot;
                rect.sizeDelta=size;rect.anchoredPosition3D=position;
                rect.localRotation=rotation;rect.localScale=scale;
                rect.SetSiblingIndex(sibling);
                image.sprite=oldSprite;image.type=oldType;image.color=oldColor;
                image.preserveAspect=preserveAspect;image.raycastTarget=raycast;image.maskable=maskable;
                image.enabled=imageEnabled;
                Effect.enabled=wasEnabled;
                rect.gameObject.SetActive(wasActive);
            }
        }

        internal void StartHealTip(TutorialTipPanel panel,int amount)
        {
            HideStoryConversation();
            StartCoroutine(ShowHealTip(panel,amount));
        }

        IEnumerator ShowHealTip(TutorialTipPanel panel,int amount)
        {
            yield return new WaitForEndOfFrame();
            if (!panel || !isActiveAndEnabled) yield break;
            var capture=panel.healImage ? null : ScreenCapture.CaptureScreenshotAsTexture();
            panel.Open(new[]{
                new TutorialTipPanel.Page("戦技：癒しの祈り",
                    "ビットを中心とした3×3マスの味方を回復します。",panel.healImage),
                new TutorialTipPanel.Page("使い方",
                    $"戦技から癒しの祈りを選択し、範囲を確認して発動します。HPが{amount}回復します。",panel.healImage)
            },capture);
        }

        public void HidePanels()
        {
            StoryRow(null);
            var tip=GetComponentInChildren<TutorialTipPanel>(true);
            if (tip) tip.Close();
            talk.gameObject.SetActive(false);
            guide.gameObject.SetActive(false);
            box.gameObject.SetActive(false);
            if (hp) hp.gameObject.SetActive(false);
            if(existingFrame) existingFrame.gameObject.SetActive(false);
            if(existingCursor) existingCursor.gameObject.SetActive(false);
            if (world) world.enabled = false;
            if (damage) damage.gameObject.SetActive(false);
            history.gameObject.SetActive(false);
            skip.gameObject.SetActive(false);
            chapter.transform.parent.gameObject.SetActive(false);
            skipLabel.transform.parent.gameObject.SetActive(false);
        }
    }
}

