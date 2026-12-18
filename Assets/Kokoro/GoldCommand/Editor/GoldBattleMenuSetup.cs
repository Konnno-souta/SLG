using System;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Twilight.BattleUI.EditorTools
{
    public static class GoldBattleMenuSetup
    {
        const string Menu = "Tools/Twilight Chronicle/金色の戦闘コマンドを設定";
        const string Operation = "金色の戦闘コマンドを設定";
        const string Data = "Assets/Kokoro/GoldCommand/Data/";
        const string LightGuid = "4c1a5041d9280b24d87408f43b1b2434";
        static readonly Color Ivory = new Color32(255, 247, 222, 255);
        static readonly Color Gold = new Color32(255, 222, 139, 255);

        [MenuItem(Menu, true)]
        static bool CanInstall() => !EditorApplication.isPlayingOrWillChangePlaymode;

        [MenuItem(Menu)]
        static void Install()
        {
            var scene = SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded || PrefabStageUtility.GetCurrentPrefabStage() != null)
            {
                EditorUtility.DisplayDialog(Operation, "Main シーンを開いてください。", "OK");
                return;
            }

            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName(Operation);
            try
            {
                var commands = One<BattleCommandPanel>(scene);
                var installed = commands.GetComponent<GoldBattleMenu>();
                if (installed != null)
                {
                    Selection.activeGameObject = installed.gameObject;
                    Debug.Log("金色の戦闘コマンドは設定済みです。", installed);
                    return;
                }

                var selection = One<UnitSelectionController>(scene);
                var targeting = One<SkillSelectionController>(scene);
                var events = One<EventSystem>(scene);
                var panel = Get<GameObject>(commands, "panelRoot");
                var root = panel.transform as RectTransform;
                var host = commands.transform as RectTransform;
                var attack = Get<Button>(commands, "attackButton");
                var skill = Get<Button>(commands, "skillButton");
                var wait = Get<Button>(commands, "waitButton");
                var back = Get<Button>(commands, "cancelButton");
                if (!root || !host || host.parent != root || !root.parent ||
                    !root.parent.GetComponent<Canvas>() || !events.isActiveAndEnabled ||
                    !events.sendNavigationEvents || !panel.activeInHierarchy ||
                    !commands.isActiveAndEnabled || !selection.isActiveAndEnabled ||
                    !targeting.isActiveAndEnabled ||
                    Get<BattleCommandPanel>(selection, "commandPanel") != commands ||
                    Get<BattleCommandPanel>(targeting, "commandPanel") != commands ||
                    Get<UnitSelectionController>(targeting, "selection") != selection ||
                    Get<GridClickInput>(commands, "gridInput") != Get<GridClickInput>(targeting, "gridInput"))
                    throw new InvalidOperationException("Main の CommandPanel と入力の参照を確認してください。");

                var buttons = new[] { attack, skill, wait, back };
                if (buttons.Distinct().Count() != 4 ||
                    buttons.Any(b => b.transform.parent != host || !b.GetComponent<Image>() ||
                                     !b.GetComponentInChildren<TextMeshProUGUI>(true)))
                    throw new InvalidOperationException("BattleCommandUI のボタン構成が異なります。");

                var font = attack.GetComponentInChildren<TextMeshProUGUI>(true).font;
                var original = panel.GetComponent<Image>();
                var light = AssetDatabase.LoadAssetAtPath<Sprite>(AssetDatabase.GUIDToAssetPath(LightGuid));
                if (!light) light = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sugawara/Image/テキスト下線.png");
                if (!original || !original.sprite || !font || !light)
                    throw new InvalidOperationException("背景画像、日本語TMPフォント、テキスト下線.png が必要です。");

                var chars = Load("CharaSkill");
                var classes = Load("ClassSkill");
                var bindings = Load("SkillBindings");
                var catalog = new BattleSkillCatalog(chars, classes, bindings);
                var example = catalog.Get("1", "11");
                if (example.Any(x => string.IsNullOrWhiteSpace(x.Name)))
                    throw new InvalidOperationException("クランとアルテミスの戦技データを確認してください。");

                // ここまでは読み取りだけ。実行後のシーン保存はユーザーに任せる。
                Undo.RegisterFullObjectHierarchyUndo(panel, Operation);
                var layout = root.GetComponent<VerticalLayoutGroup>();
                if (layout) layout.enabled = false;
                original.enabled = false;
                Stretch(root);
                Stretch(host);

                // 旧「戦技」はイベントの送信先として参照を保持する。
                // 一覧から実行できる固有技を確定したときだけ onClick を呼ぶ。
                skill.gameObject.SetActive(false);

                var left = Window(host, "CommandWindow", 36, 122, 252, 280, original.sprite);
                var groupRect = Child(left, "Commands");
                Stretch(groupRect);
                var commandGroup = Undo.AddComponent<CanvasGroup>(groupRect.gameObject);
                Highlight(groupRect, light);
                var open = NewButton(groupRect, "OpenSkills");
                Button[] main = { attack, open, wait };
                string[] names = { "攻撃", "戦技", "待機" };
                for (int i = 0; i < 3; i++)
                {
                    var label = StyleButton(main[i], groupRect, font, names[i], 33);
                    Place((RectTransform)main[i].transform, 27, 41 + 68 * i, 198, 60);
                    label.characterSpacing = 9;
                    if (i < 2) Rule(groupRect, 36, 105 + i * 68, 180, 0.32f);
                }
                Cycle(main);

                var right = Window(host, "SkillPanel", 302, 196, 424, 512, original.sprite);
                var heading = Label(right, "Owner", font, "クラン　/　アルテミス", 23, Gold);
                Place(heading.rectTransform, 24, 55, 376, 36);
                var rows = Child(right, "Skills");
                Place(rows, 0, 96, 424, 174);
                Highlight(rows, light);

                var choices = new Button[3];
                var titles = new TMP_Text[3];
                for (int i = 0; i < choices.Length; i++)
                {
                    var button = NewButton(rows, "Skill" + (i + 1));
                    choices[i] = button;
                    var title = StyleButton(button, rows, font, example[i].Name, 29);
                    Place((RectTransform)button.transform, 28, i * 58, 368, 54);
                    Place(title.rectTransform, 99, 0, 261, 54);
                    title.alignment = TextAlignmentOptions.Left;
                    var tag = Label(button.transform, "Kind", font, i == 0 ? "固有" : "クラス", 20, Gold);
                    Place(tag.rectTransform, 6, 0, 82, 54);
                    titles[i] = title;
                }
                Cycle(choices);
                Rule(right, 34, 279, 356, 0.76f);
                var status = Label(right, "Availability", font, "使用可能", 21, Gold);
                status.alignment = TextAlignmentOptions.Left;
                Place(status.rectTransform, 36, 289, 352, 32);
                var description = Label(right, "Description", font, example[0].Explanation, 24, Ivory);
                description.alignment = TextAlignmentOptions.TopLeft;
                description.fontSizeMin = 18;
                description.textWrappingMode = TextWrappingModes.Normal;
                description.overflowMode = TextOverflowModes.Ellipsis;
                description.lineSpacing = 5;
                Place(description.rectTransform, 36, 327, 352, 128);
                right.gameObject.SetActive(false);

                var footer = Child(host, "CommandGuide");
                Place(footer, 0, 0, 328, 56);
                footer.anchorMin = footer.anchorMax = new Vector2(1, 0);
                footer.anchoredPosition = new Vector2(-360, 88);
                var background = Undo.AddComponent<Image>(footer.gameObject);
                background.color = new Color32(11, 24, 69, 232);
                background.raycastTarget = false;
                Rule(footer, 0, 0, 328, 0.85f);
                var confirmHint = Label(footer, "Confirm", font, "<color=#FFE18F>Enter</color>  決定", 22, Ivory);
                Place(confirmHint.rectTransform, 4, 2, 164, 52);
                var backHint = StyleButton(back, footer, font, "<color=#FFE18F>Esc</color>  戻る", 22, Ivory);
                Place((RectTransform)back.transform, 168, 2, 156, 52);
                back.navigation = new Navigation { mode = Navigation.Mode.None };

                var menu = Undo.AddComponent<GoldBattleMenu>(commands.gameObject);
                var so = new SerializedObject(menu);
                void Ref(string key, Object value) => so.FindProperty(key).objectReferenceValue = value;
                void Refs(string key, Object[] values)
                {
                    var p = so.FindProperty(key);
                    p.arraySize = values.Length;
                    for (int i = 0; i < values.Length; i++)
                        p.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
                }
                Ref("selection", selection);
                Ref("commands", commands);
                Ref("skillRequest", skill);
                Ref("back", back);
                Ref("wait", wait);
                Ref("commandGroup", commandGroup);
                Ref("open", open);
                Ref("skillPanel", right.gameObject);
                Refs("choices", choices);
                Refs("titles", titles);
                Ref("heading", heading);
                Ref("status", status);
                Ref("description", description);
                Ref("confirmHint", confirmHint);
                Ref("backHint", backHint);
                Ref("characterSkills", chars);
                Ref("classSkills", classes);
                Ref("bindings", bindings);
                so.ApplyModifiedProperties();
                Selection.activeGameObject = commands.gameObject;
                EditorSceneManager.MarkSceneDirty(scene);
                Undo.CollapseUndoOperations(group);
                Debug.Log("金色の戦闘コマンドを設定しました。シーンを保存してください。", menu);
            }
            catch (Exception e)
            {
                Undo.RevertAllDownToGroup(group);
                Debug.LogException(e);
                EditorUtility.DisplayDialog(Operation, "設定を中止しました。\n" + e.Message, "OK");
            }
        }

        static T One<T>(Scene scene) where T : Component
        {
            var found = scene.GetRootGameObjects()
                .SelectMany(go => go.GetComponentsInChildren<T>(true)).ToArray();
            if (found.Length != 1)
                throw new InvalidOperationException($"Main の {typeof(T).Name} が {found.Length} 件です。");
            return found[0];
        }

        static T Get<T>(Object owner, string property) where T : Object
        {
            var source = new SerializedObject(owner);
            var value = source.FindProperty(property)?.objectReferenceValue as T;
            return value ? value : throw new InvalidOperationException($"{owner.name} の {property} が未設定です。");
        }

        static TextAsset Load(string name)
        {
            var file = AssetDatabase.LoadAssetAtPath<TextAsset>(Data + name + ".csv");
            return file ? file : throw new InvalidOperationException(name + ".csv がありません。");
        }

        static RectTransform Child(Transform parent, string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.layer = parent.gameObject.layer;
            Undo.RegisterCreatedObjectUndo(go, Operation);
            Undo.SetTransformParent(go.transform, parent, Operation);
            var rect = (RectTransform)go.transform;
            rect.localRotation = Quaternion.identity;
            rect.localScale = Vector3.one;
            rect.anchoredPosition3D = Vector3.zero;
            return rect;
        }

        static void Stretch(RectTransform rect)
        {
            rect.localScale = Vector3.one;
            rect.localRotation = Quaternion.identity;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.zero;
            rect.anchoredPosition3D = Vector3.zero;
        }

        static void Place(RectTransform r, float x, float y, float w, float h)
        {
            r.localScale = Vector3.one;
            r.localRotation = Quaternion.identity;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0, 1);
            r.sizeDelta = new Vector2(w, h);
            r.anchoredPosition3D = new Vector3(x, -y, 0);
        }

        static RectTransform Window(Transform parent, string name, int x, int y, int w, int h, Sprite sprite)
        {
            var rect = Child(parent, name);
            Place(rect, x, y, w, h);
            var image = Undo.AddComponent<Image>(rect.gameObject);
            image.sprite = sprite;
            image.raycastTarget = true;
            var shadow = Undo.AddComponent<Shadow>(rect.gameObject);
            shadow.effectColor = new Color(0, 0, 0, 0.4f);
            shadow.effectDistance = new Vector2(2, -3);
            return rect;
        }

        static void Highlight(RectTransform parent, Sprite sprite)
        {
            // 透明なボタンと文字の後ろに光を置く。メニューごとに追従範囲を分ける。
            var rect = Child(parent, "Highlight");
            var image = Undo.AddComponent<Image>(rect.gameObject);
            image.sprite = sprite;
            image.raycastTarget = false;
            image.enabled = false;
            var effect = Undo.AddComponent<UISelectHighlight>(rect.gameObject);
            var so = new SerializedObject(effect);
            so.FindProperty("scope").objectReferenceValue = parent;
            so.FindProperty("padding").vector2Value = new Vector2(20, 20);
            so.FindProperty("matchButtonShape").boolValue = false;
            so.FindProperty("blinkSpeed").floatValue = 0.55f;
            so.FindProperty("minAlpha").floatValue = 0.1f;
            so.FindProperty("maxAlpha").floatValue = 0.3f;
            so.FindProperty("flashOnChange").boolValue = true;
            so.ApplyModifiedProperties();
        }

        static void Rule(Transform parent, float x, float y, float width, float alpha)
        {
            var rect = Child(parent, "Divider");
            Place(rect, x, y, width, 1.5f);
            var image = Undo.AddComponent<Image>(rect.gameObject);
            image.color = new Color(Gold.r, Gold.g, Gold.b, alpha);
            image.raycastTarget = false;
        }

        static Button NewButton(Transform parent, string name)
        {
            var go = Child(parent, name).gameObject;
            Undo.AddComponent<Image>(go);
            return Undo.AddComponent<Button>(go);
        }

        static TMP_Text StyleButton(Button b, RectTransform parent, TMP_FontAsset font,
            string caption, int size, Color? tint = null)
        {
            if (b.transform.parent != parent) Undo.SetTransformParent(b.transform, parent, Operation);
            Image image = b.GetComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = true;
            foreach (var effect in b.GetComponents<Shadow>()) effect.enabled = false;
            b.transition = Selectable.Transition.None;
            b.targetGraphic = image;
            b.interactable = true;
            if (!b.GetComponent<UISelectOnHover>()) Undo.AddComponent<UISelectOnHover>(b.gameObject);
            var text = b.GetComponentInChildren<TextMeshProUGUI>(true);
            if (!text) text = Undo.AddComponent<TextMeshProUGUI>(Child(b.transform, "Label").gameObject);
            Stretch(text.rectTransform);
            ConfigureText(text, font, caption, size, tint ?? Ivory);
            return text;
        }

        static TMP_Text Label(Transform parent, string name, TMP_FontAsset font,
            string text, int size, Color color)
        {
            var label = Undo.AddComponent<TextMeshProUGUI>(Child(parent, name).gameObject);
            ConfigureText(label, font, text, size, color);
            return label;
        }

        static void ConfigureText(TMP_Text text, TMP_FontAsset font, string value, int size, Color color)
        {
            text.font = font;
            text.color = color;
            text.fontStyle = FontStyles.Normal;
            text.alignment = TextAlignmentOptions.Center;
            text.richText = true;
            text.raycastTarget = false;
            text.enableAutoSizing = true;
            text.fontSizeMax = text.fontSize = size;
            text.fontSizeMin = size * 0.75f;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.margin = Vector4.zero;
            text.text = value;
        }

        static void Cycle(Button[] buttons)
        {
            int n = buttons.Length;
            for (int i = 0; i < n; i++)
                buttons[i].navigation = new Navigation
                {
                    mode = Navigation.Mode.Explicit,
                    selectOnUp = buttons[(i + n - 1) % n],
                    selectOnDown = buttons[(i + 1) % n]
                };
        }
    }
}
