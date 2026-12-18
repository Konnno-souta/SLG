using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Twilight.Training.EditorTools
{
    public static class ST01Setup
    {
        const string Root = "Tools/Twilight Chronicle/戦闘チュートリアル/";
        const string Install = Root + "1　ST01を設定";
        const string Play = Root + "2　ST01をテスト再生";
        const string EditUI = Root + "3　会話UIを編集";
        const string CloseUI = Root + "4　UIプレビューを閉じる";
        const string Data = "Assets/Kokoro/ST01Tutorial/Data/";
        const string Once = "Twilight.Training.ST01.playOnce";
        const string Prior = Once + ".startScene";
        const string Operation = "ST01 戦闘チュートリアル";

        [MenuItem(Install,true)]
        static bool Available() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(Play,true)]
        static bool CanTest() => Available();

        static T[] All<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();

        static T One<T>(Scene scene) where T : Component
        {
            var values = All<T>(scene);
            if (values.Length != 1)
                throw new InvalidOperationException($"{typeof(T).Name} が {values.Length} 件あります。Main の構成を確認してください。");
            return values[0];
        }

        static T Require<T>(string path) where T : Object
        {
            T v = AssetDatabase.LoadAssetAtPath<T>(path);
            if (!v) throw new InvalidOperationException($"{typeof(T).Name} がありません。\n{path}");
            return v;
        }

        static T Ref<T>(Component component,string key) where T : Object
        {
            if (!component) return null;
            return new SerializedObject(component).FindProperty(key)?.objectReferenceValue as T;
        }

        static T[] Refs<T>(Component component,string key) where T : Object
        {
            if (!component) return Array.Empty<T>();
            var property=new SerializedObject(component).FindProperty(key);
            if (property == null || !property.isArray) return Array.Empty<T>();
            var array=new T[property.arraySize];
            for (int i=0;i<array.Length;i++) array[i]=property.GetArrayElementAtIndex(i).objectReferenceValue as T;
            return array;
        }

        static void ConnectExistingUI(ST01Tutorial lesson,Scene scene)
        {
            var commands=One<BattleCommandPanel>(scene);
            var status=One<UnitCursorStatusPanel>(scene);
            var statusRoot=Ref<GameObject>(status,"panelRoot");
            var background=statusRoot ? statusRoot.GetComponent<Image>() : null;
            if (!lesson.hudTemplate && (!lesson.dialogueBackground || lesson.uiRevision < 3))
            {
                lesson.dialogueBackground=background && background.sprite ? background.sprite :
                    AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath("d0af87ea594366849a15326e13a1db1d"));
            }
            var header=statusRoot ? statusRoot.transform.Find("StatusHeaderBackground") : null;
            var headerImage=header ? header.GetComponent<Image>() : null;
            if (!lesson.hudTemplate && lesson.uiRevision < 3 && headerImage && headerImage.sprite) lesson.dialogueNameBackground=headerImage.sprite;
            var originalText=Ref<TMP_Text>(status,"statusText");
            if (!lesson.hudTemplate && lesson.uiRevision < 3 && originalText) lesson.dialogueTextColor=originalText.color;
            lesson.combatCamera=One<BattleCombatCameraController>(scene);
            lesson.effectPlayer=One<BattleCombatEffectPlayer>(scene);
            var gold=All<MonoBehaviour>(scene).FirstOrDefault(x=>x && x.GetType().Name=="GoldBattleMenu");
            lesson.goldMenu=gold;
            lesson.commandRoot=Ref<GameObject>(commands,"panelRoot");
            lesson.commandRows=new[] {
                Ref<Button>(commands,"attackButton"),
                Ref<Button>(gold,"open") ?? Ref<Button>(commands,"skillButton"),
                Ref<Button>(commands,"waitButton")
            };
            lesson.commandGroup=Ref<CanvasGroup>(gold,"commandGroup");
            lesson.skillRoot=Ref<GameObject>(gold,"skillPanel");
            lesson.skillRows=Refs<Button>(gold,"choices");
            lesson.skillTitles=Refs<TMP_Text>(gold,"titles");
            lesson.skillHeading=Ref<TMP_Text>(gold,"heading");
            lesson.skillAvailability=Ref<TMP_Text>(gold,"status");
            lesson.skillDescription=Ref<TMP_Text>(gold,"description");
            if (!lesson.commandRoot || lesson.commandRows.Any(x=>!x))
                throw new InvalidOperationException("BattleCommandPanel の Panel Root / Attack / Skill / Wait を設定してください。");
            if (!gold || !lesson.skillRoot || lesson.skillRows.Length!=3 || lesson.skillRows.Any(x=>!x))
                throw new InvalidOperationException("先に「金色の戦闘コマンドを設定」を実行し、GoldBattleMenu の戦技一覧を接続してください。");
            lesson.attackOverlay=Ref<AttackRangeOverlay>(lesson.selection,"attackRangeOverlay");
            if (lesson.attackOverlay==Ref<AttackRangeOverlay>(lesson.threat,"threatOverlay"))
                lesson.attackOverlay=null;
            var forecast=One<AttackTargetPreviewPanel>(scene);
            lesson.attackPreview=forecast;
            lesson.statusSource=status;
            lesson.attackInfo=Ref<TMP_Text>(forecast,"informationText");
            lesson.attackerInfo=Ref<TMP_Text>(forecast,"attackerInfo");
            lesson.defenderInfo=Ref<TMP_Text>(forecast,"defenderInfo");
            lesson.forecastCards=Ref<GameObject>(forecast,"characterCards");
            lesson.attackerBar=Ref<GameObject>(forecast,"attackerBarRoot");
            lesson.defenderBar=Ref<GameObject>(forecast,"forecastBarRoot");
            lesson.attackerPortrait=Ref<Image>(forecast,"attackerPortrait");
            lesson.defenderPortrait=Ref<Image>(forecast,"defenderPortrait");
            lesson.attackerFill=Ref<Image>(forecast,"attackerHpFill");
            lesson.defenderCurrentFill=Ref<Image>(forecast,"currentHpFill");
            lesson.defenderRemainingFill=Ref<Image>(forecast,"remainingHpFill");
        }

        static void EnsureEditableUI(ST01Tutorial lesson)
        {
            // 保存済みの会話UIは一切再生成・再配置・再着色しない。
            if (lesson.hudTemplate) return;
            lesson.uiRevision=4;
            lesson.dimOpacity=.72f;
            lesson.dialogueBackgroundOpacity=.94f;
            var root=new GameObject("TutorialUI",typeof(RectTransform));
            root.layer=lesson.battleUI.gameObject.layer;
            root.transform.SetParent(lesson.transform,false);
            Undo.RegisterCreatedObjectUndo(root,Operation);
            var layout=Undo.AddComponent<TutorialHud>(root);
            layout.Build(lesson);
            layout.ApplyConversationSkin(lesson);
            layout.PreviewDesign(lesson);
            lesson.hudTemplate=layout;
            root.SetActive(false);
            if (!lesson.dialogueBackground)
                Debug.LogWarning("ST01: StatusPanel の背景画像が未設定です。TutorialUI の Image を差し替えられます。",lesson);
        }

        static Sprite Face(string key, string file)
        {
            string p = AssetDatabase.GUIDToAssetPath(key);
            if (string.IsNullOrEmpty(p)) p = "Assets/Kokoro/Image/キャラデザ_バストアップ/"+file+".png";
            return Require<Sprite>(p);
        }

        static Scene Main()
        {
            Scene scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || scene.name != "Main" ||
                PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Assets/Kokoro/Scene/Main.unity を開いてください。");
            return scene;
        }

        [MenuItem(Install,false,301)]
        static void Setup()
        {
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(Operation);
            try
            {
                Scene scene = Main();
                var found = All<ST01Tutorial>(scene);
                if (found.Length>1) throw new InvalidOperationException("ST01Tutorial が複数あります。");
                var lesson = found.FirstOrDefault();
                var loader = One<BattleStageLoader>(scene);
                var turn = One<TurnManager>(scene);
                var grid = One<BattleGrid>(scene);
                var view = One<GridDebugView>(scene);
                var selection = One<UnitSelectionController>(scene);
                var input = One<GridClickInput>(scene);
                var map = One<BattleMapViewCamera>(scene);
                var battle = All<CanvasGroup>(scene).SingleOrDefault(g=>g.name=="BattleCanvas");
                if (!battle || view.gameObject != grid.gameObject)
                    throw new InvalidOperationException("BattleCanvas の CanvasGroup または BattleGrid の GridDebugView を確認してください。");
                var csv = lesson && lesson.dialogue ? lesson.dialogue : Require<TextAsset>(Data+"戦闘チュートリアルテキスト.csv");
                var guide = lesson && lesson.guideCsv ? lesson.guideCsv : Require<TextAsset>(Data+"ST01Guide.csv");
                int count = ST01Tutorial.ValidateTable(csv,guide);
                if (!lesson)
                {
                    var go = new GameObject("ST01Tutorial");
                    Undo.RegisterCreatedObjectUndo(go, Operation);
                    lesson = Undo.AddComponent<ST01Tutorial>(go);
                }
                Undo.RecordObject(lesson,Operation);
                lesson.loader = loader;
                lesson.turn = turn;
                lesson.grid = grid;
                lesson.tiles = view;
                lesson.selection = selection;
                lesson.input = input;
                lesson.map = map;
                lesson.battleUI = battle;
                lesson.threat = All<EnemyThreatRangeController>(scene).FirstOrDefault();
                lesson.dialogue = csv;
                lesson.guideCsv = guide;
                if (!lesson.font) lesson.font = Require<TMP_FontAsset>(
                    "Assets/Dekura/Material/Fonts/WDXLLubrifontJPN-Regular SDF.asset");
                if (!lesson.clanPortrait) lesson.clanPortrait = Face("cea48a7a8d476254ab7739a81495e104","01_クラン");
                if (!lesson.millardPortrait) lesson.millardPortrait = Face("0625518bece6dcb43a4ba826dd2d421b","02_ミリアルド");
                if (!lesson.bitPortrait) lesson.bitPortrait = Face("b2d452c6f23f07e478f5a29aaa847d8c","03_ビット");
                if (!lesson.frame) lesson.frame = AssetDatabase.LoadAssetAtPath<Sprite>(
                    AssetDatabase.GUIDToAssetPath("a6d4b9ccbc80e894b8bcb3be587f141c"));
                if (!lesson.lightBand) lesson.lightBand = AssetDatabase.LoadAssetAtPath<Sprite>(
                    AssetDatabase.GUIDToAssetPath("4c1a5041d9280b24d87408f43b1b2434"));
                string[] scripts = { "BattleSaveManager", "BattleLoadRestorer", "BattleHPDebugTester",
                    "BattleVictoryDebugTester", "BattleEffectDebugTester", "BattleTimeOfDayController" };
                lesson.pauseDuringTraining = All<MonoBehaviour>(scene)
                    .Where(v => v && scripts.Contains(v.GetType().Name)).Cast<Behaviour>().ToArray();
                ConnectExistingUI(lesson,scene);
                EnsureEditableUI(lesson);
                EditorUtility.SetDirty(lesson);
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject = lesson.gameObject;
                Undo.CollapseUndoOperations(group);
                Debug.Log($"[ST01] {count} 手順を確認。Main を保存して「2　ST01をテスト再生」を実行できます。",lesson);
            }
            catch (Exception e)
            {
                Undo.RevertAllDownToGroup(group);
                Debug.LogException(e);
                EditorUtility.DisplayDialog(Operation,e.Message,"OK");
            }
        }

        [MenuItem(Root+"5　説明UIだけ追加・編集",false,305)]
        static void CreateTips()
        {
            try
            {
                var scene=Main();
                var lesson=One<ST01Tutorial>(scene);
                if (!lesson.hudTemplate) throw new InvalidOperationException("保存済みTutorialUIがありません。");
                var hud=lesson.hudTemplate;
                var tip=hud.GetComponentInChildren<TutorialTipPanel>(true);
                if (!tip)
                {
                    tip=TutorialTipPanel.Create((RectTransform)hud.transform,lesson.font,lesson.frame);
                    Undo.RegisterCreatedObjectUndo(tip.gameObject,"説明UIを追加");
                }
                Undo.RecordObject(hud.gameObject,"説明UI編集表示");
                Undo.RecordObject(tip.gameObject,"説明UI編集表示");
                hud.gameObject.SetActive(true);
                tip.gameObject.SetActive(true);
                tip.transform.SetAsLastSibling();
                EditorSceneManager.MarkSceneDirty(scene);
                Selection.activeGameObject=tip.gameObject;
            }
            catch(Exception ex) { EditorUtility.DisplayDialog(Operation,ex.Message,"OK"); }
        }

        [MenuItem(EditUI,true)]
        [MenuItem(CloseUI,true)]
        static bool CanEditUI() => Available();

        [MenuItem(EditUI,false,303)]
        static void OpenDesign() => ToggleDesign(true);
        [MenuItem(CloseUI,false,304)]
        static void CloseDesign() => ToggleDesign(false);

        static void ToggleDesign(bool visible)
        {
            try
            {
                var scene=Main();
                var lesson=One<ST01Tutorial>(scene);
                if (!lesson.hudTemplate) throw new InvalidOperationException("先に「1　ST01を設定」を実行してください。");
                var root=lesson.hudTemplate.gameObject;
                if (root.activeSelf != visible)
                {
                    Undo.RecordObject(root,"チュートリアルUIの編集表示");
                    root.SetActive(visible);
                    EditorSceneManager.MarkSceneDirty(scene);
                }
                var tips=lesson.hudTemplate.GetComponentInChildren<TutorialTipPanel>(true);
                if (tips && tips.gameObject.activeSelf)
                {
                    Undo.RecordObject(tips.gameObject,"説明UIを非表示");
                    tips.gameObject.SetActive(false);
                }
                if (visible)
                    lesson.hudTemplate.PreviewDesign(lesson);
                Selection.activeGameObject=visible && lesson.hudTemplate.ConversationBackground ?
                    lesson.hudTemplate.ConversationBackground.gameObject : visible ? root : lesson.gameObject;
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog(Operation,e.Message,"OK");
            }
        }

        [MenuItem(Play,false,302)]
        static void Preview()
        {
            try
            {
                Scene scene = Main();
                var lesson = One<ST01Tutorial>(scene);
                if (!lesson.isActiveAndEnabled)
                    throw new InvalidOperationException("ST01Tutorial を有効にしてください。");
                if (scene.isDirty)
                    throw new InvalidOperationException("先に Main を Ctrl+S で保存してください。");
                if (EditorSettings.enterPlayModeOptionsEnabled &&
                    (EditorSettings.enterPlayModeOptions & EnterPlayModeOptions.DisableSceneReload) != 0)
                    throw new InvalidOperationException("テスト再生時は Reload Scene を有効にしてください。");
                ST01Tutorial.ValidateTable(lesson.dialogue,lesson.guideCsv);
                // タイトル起動設定をテスト中だけ差し替える。ビルド設定は変更しない。
                var start = EditorSceneManager.playModeStartScene;
                var main = Require<SceneAsset>(scene.path);
                SessionState.SetString(Prior,start ? AssetDatabase.GetAssetPath(start) : "");
                SessionState.SetBool(Once,true);
                EditorSceneManager.playModeStartScene = main;
                EditorApplication.isPlaying = true;
            }
            catch (Exception e)
            {
                RestoreStart();
                SessionState.EraseBool(Once);
                EditorUtility.DisplayDialog(Operation,e.Message,"OK");
            }
        }

        [InitializeOnLoadMethod]
        static void ResetTest()
        {
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
        }
        static void RestoreStart()
        {
            string path = SessionState.GetString(Prior,"#");
            if (path == "#") return;
            EditorSceneManager.playModeStartScene = string.IsNullOrEmpty(path)
                ? null : AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            SessionState.EraseString(Prior);
        }

        static void Changed(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode || state == PlayModeStateChange.EnteredEditMode)
                RestoreStart();
            if (state == PlayModeStateChange.EnteredEditMode) SessionState.EraseBool(Once);
        }
    }
    [CustomEditor(typeof(ST01Tutorial))]
    public sealed class ST01TutorialInspector : UnityEditor.Editor
    {
        bool showDesign=true;
        const string EditMenu="Tools/Twilight Chronicle/戦闘チュートリアル/3　会話UIを編集";
        public override void OnInspectorGUI()
        {
            var lesson=(ST01Tutorial)target;
            EditorGUILayout.HelpBox("B：決定 / A：戻る。会話UIの変更は停止中に行い、Mainを保存します。",MessageType.Info);
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                if (!lesson.hudTemplate)
                {
                    EditorGUILayout.HelpBox("HUDが未設定です。先に ST01を設定 を実行してください。",MessageType.Warning);
                    if (GUILayout.Button("ST01を自動設定"))
                        EditorApplication.ExecuteMenuItem("Tools/Twilight Chronicle/戦闘チュートリアル/1　ST01を設定");
                }
                else
                {
                    var hud=lesson.hudTemplate;
                    if (GUILayout.Button("会話UIを表示して編集")) EditorApplication.ExecuteMenuItem(EditMenu);
                    showDesign=EditorGUILayout.Foldout(showDesign,"会話UI デザイン",true);
                    if (showDesign)
                    {
                        DrawImage(hud.ConversationBackground);
                        DrawText(hud.ConversationText,"会話本文");
                        DrawText(hud.ConversationName,"話者名");
                        DrawRect(hud.ConversationPortrait,"立ち絵");
                        DrawRect(hud.ConversationPanel,"会話全体");
                    }
                }
            }
            EditorGUILayout.Space();
            DrawDefaultInspector();
        }
        static void Changed(Object obj)
        {
            EditorUtility.SetDirty(obj);
            if (obj is Component c && c.gameObject.scene.IsValid())
                EditorSceneManager.MarkSceneDirty(c.gameObject.scene);
        }
        static void DrawImage(Image image)
        {
            if (!image) return;
            EditorGUILayout.LabelField("背景",EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var sprite=(Sprite)EditorGUILayout.ObjectField("背景画像",image.sprite,typeof(Sprite),false);
            var color=EditorGUILayout.ColorField("背景色・透明度",image.color);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(image,"会話背景");
                image.sprite=sprite; image.color=color; image.enabled=sprite!=null;
                Changed(image);
            }
            DrawRect(image.rectTransform,"背景の位置・サイズ");
        }
        static void DrawText(TMP_Text t,string title)
        {
            if (!t) return;
            EditorGUILayout.LabelField(title,EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();
            var color=EditorGUILayout.ColorField("文字色",t.color);
            var auto=EditorGUILayout.Toggle("自動サイズ",t.enableAutoSizing);
            float size=EditorGUILayout.FloatField(auto ? "最大フォントサイズ" : "フォントサイズ",auto ? t.fontSizeMax : t.fontSize);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(t,title);
                t.color=color; t.enableAutoSizing=auto;
                if (auto) { t.fontSizeMax=Mathf.Max(1,size); t.fontSizeMin=Mathf.Min(t.fontSizeMin,t.fontSizeMax); }
                else t.fontSize=Mathf.Max(1,size);
                Changed(t);
            }
            DrawRect(t.rectTransform,title+"の位置・サイズ");
        }
        static void DrawRect(RectTransform r,string title)
        {
            if (!r) return;
            EditorGUILayout.LabelField(title,EditorStyles.miniBoldLabel);
            EditorGUI.BeginChangeCheck();
            Vector2 pos=EditorGUILayout.Vector2Field("位置 (X / Y)",r.anchoredPosition);
            Vector2 oldSize=r.rect.size;
            Vector2 size=EditorGUILayout.Vector2Field("幅・高さ",oldSize);
            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(r,title);
                r.anchoredPosition=pos;
                if (!Mathf.Approximately(size.x,oldSize.x)) r.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,Mathf.Max(1,size.x));
                if (!Mathf.Approximately(size.y,oldSize.y)) r.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical,Mathf.Max(1,size.y));
                Changed(r);
            }
            if (GUILayout.Button("Hierarchyで選択："+r.name)) Selection.activeGameObject=r.gameObject;
        }
    }

}

