#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public sealed class BattleUISetupTool : EditorWindow
{
    private const string UndoName = "戦闘UIのセットアップ";

    private UnitCursorStatusPanel status;
    private AttackTargetPreviewPanel forecast;

    private Sprite statusWindow;
    private Sprite characterWindow;
    private Sprite confirmWindow;
    private Image existingStatusHeader;
    private GameObject duelHudPrefab;
    private Sprite fallbackPortrait;
    private TMP_FontAsset font;

    private bool arrangeExisting = true;
    private Vector2 scroll;
    private int createdCount, reusedCount;
    private readonly List<string> warnings = new();

    private static readonly string[] DesignIds =
    {
        "2D01", "2D04", "2D07", "2D10",
        "2D13", "2D16", "2D19", "2D22"
    };

    private static readonly string[] PortraitNames =
    {
        "01_クラン", "02_ミリアルド", "03_ビット", "04_リオン",
        "05_エア", "06_レイ", "07_カルマ", "08_グレイス"
    };

    private readonly Sprite[] portraits = new Sprite[8];

    // Class.csvのCL_IC（1～16）。敵クラスは対応する偶数IDを共用する。
    private static readonly string[] ClassIconNames =
    {
        "ブレイバー 朝", "ブレイバー 夜",
        "トライデント 朝", "トライデント 夜",
        "スパルタン 朝", "スパルタン 夜",
        "ファランクス 朝", "ファランクス 夜",
        "パラディン 朝", "パラディン 夜",
        "アルテミス 朝", "アルテミス 夜",
        "ライトソーサラー 朝", "ライトソーサラー 夜",
        "ダークウィザード 朝", "ダークウィザード 夜"
    };
    private readonly Sprite[] classIconSprites = new Sprite[16];
    private DefaultAsset classIconFolder;
    private bool showClassIcons = true;

    [MenuItem("Tools/Twilight Chronicle/戦闘UIセットアップ")]
    private static void Open()
    {
        GetWindow<BattleUISetupTool>("戦闘UIセットアップ");
    }

    private void OnEnable() => AutoFind();

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.HelpBox(
            "既存のUIを再利用し、不足分だけ作成・参照接続します。\n" +
            "既存の配置を維持したい場合は推奨配置をOFFにしてください。",
            MessageType.Info);

        if (GUILayout.Button("参照・画像を自動検索")) AutoFind();

        EditorGUILayout.Space();
        status = (UnitCursorStatusPanel)EditorGUILayout.ObjectField(
            "通常ステータス", status, typeof(UnitCursorStatusPanel), true);
        forecast = (AttackTargetPreviewPanel)EditorGUILayout.ObjectField(
            "攻撃予測", forecast, typeof(AttackTargetPreviewPanel), true);

        statusWindow = SpriteField("ステータス背景", statusWindow);
        characterWindow = SpriteField("キャラクター背景", characterWindow);
        existingStatusHeader = (Image)EditorGUILayout.ObjectField(
            "既存のステータス上部背景（任意）", existingStatusHeader, typeof(Image), true);
        confirmWindow = SpriteField("戦闘確認背景", confirmWindow);
        duelHudPrefab = (GameObject)EditorGUILayout.ObjectField(
            "以前の戦闘HPバーPrefab", duelHudPrefab, typeof(GameObject), false);
        fallbackPortrait = SpriteField("代替立ち絵（任意）", fallbackPortrait);
        font = (TMP_FontAsset)EditorGUILayout.ObjectField(
            "日本語TMPフォント", font, typeof(TMP_FontAsset), false);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("バストアップ", EditorStyles.boldLabel);
        for (int i = 0; i < portraits.Length; i++)
            portraits[i] = SpriteField(DesignIds[i] + " " + PortraitNames[i], portraits[i]);

        EditorGUILayout.Space();
        showClassIcons = EditorGUILayout.Foldout(showClassIcons, "クラスアイコン（CL_IC）", true);
        if (showClassIcons)
        {
            classIconFolder = (DefaultAsset)EditorGUILayout.ObjectField(
                "アイコン画像フォルダ", classIconFolder, typeof(DefaultAsset), false);
            using (new EditorGUI.DisabledScope(!classIconFolder))
            {
                if (GUILayout.Button("フォルダからクラスアイコンを自動設定"))
                    FindClassIconsInFolder();
            }
            EditorGUILayout.HelpBox(
                "CSVのアイコンID 1～16に対応するSpriteを登録します。\n" +
                "アイコンがない項目は空欄のままでもクラス名は表示されます。",
                MessageType.Info);
            for (int i = 0; i < classIconSprites.Length; i++)
                classIconSprites[i] = SpriteField(
                    $"{i + 1:00} {ClassIconNames[i]}", classIconSprites[i]);
        }

        EditorGUILayout.Space();
        arrangeExisting = EditorGUILayout.ToggleLeft(
            "既存のUIも推奨配置・表示設定に揃える", arrangeExisting);

        using (new EditorGUI.DisabledScope(
            EditorApplication.isPlayingOrWillChangePlaymode || !status))
        {
            if (GUILayout.Button("通常ステータスだけ更新", GUILayout.Height(34)))
                BuildStatusOnly();
        }
        EditorGUILayout.HelpBox(
            "通常ステータスだけ更新：名前・クラスの配置を変更。攻撃予測UIは変更しません。",
            MessageType.Info);

        using (new EditorGUI.DisabledScope(
            EditorApplication.isPlayingOrWillChangePlaymode || !status || !forecast))
        {
            if (GUILayout.Button("戦闘UIを作成・接続", GUILayout.Height(36)))
                Build();
        }

        EditorGUILayout.EndScrollView();
    }

    private static Sprite SpriteField(string label, Sprite sprite) =>
        (Sprite)EditorGUILayout.ObjectField(label, sprite, typeof(Sprite), false);

    private static T FindInScene<T>() where T : Component
    {
        Scene scene = SceneManager.GetActiveScene();
        T[] matches = Object.FindObjectsByType<T>(
            FindObjectsInactive.Include, FindObjectsSortMode.None)
            .Where(x => x.gameObject.scene == scene).ToArray();

        return matches.Length == 1 ? matches[0] : null;
    }

    private void AutoFind()
    {
        if (!status) status = FindInScene<UnitCursorStatusPanel>();
        if (!forecast) forecast = FindInScene<AttackTargetPreviewPanel>();
        ReadExistingClassIcons();

        if (!statusWindow) statusWindow = FindSprite("StatusWindow", "ステータスウィンドウ");
        if (!characterWindow) characterWindow = FindSprite("CharacterWindow", "キャラウィンドウ");
        if (!confirmWindow) confirmWindow = FindSprite(
            "BattleConfirmWindow", "戦闘確認ウィンドウ", "戦闘確認ウィンドウpng");

        for (int i = 0; i < portraits.Length; i++)
            if (!portraits[i]) portraits[i] = FindSprite(PortraitNames[i]);

        if (!duelHudPrefab)
        {
            duelHudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Kokoro/Script/Prehab/BattleDuelHUDCanvas.prefab");

            // フォルダ構成が変わっている場合は名前で検索する。
            if (!duelHudPrefab)
            {
                string[] matches = AssetDatabase.FindAssets("BattleDuelHUDCanvas t:Prefab")
                    .Select(AssetDatabase.GUIDToAssetPath)
                    .Where(p => Path.GetFileNameWithoutExtension(p) == "BattleDuelHUDCanvas")
                    .ToArray();
                if (matches.Length == 1)
                    duelHudPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(matches[0]);
            }
        }

        if (!font)
        {
            TMP_Text oldText = Ref<TMP_Text>(status, "statusText");
            if (!oldText) oldText = Ref<TMP_Text>(forecast, "informationText");
            if (oldText) font = oldText.font;
        }
    }

    private void ReadExistingClassIcons()
    {
        if (!status) return;
        SerializedProperty list = new SerializedObject(status).FindProperty("classIcons");
        if (list == null || !list.isArray) return;

        for (int i = 0; i < list.arraySize; i++)
        {
            SerializedProperty entry = list.GetArrayElementAtIndex(i);
            SerializedProperty id = entry.FindPropertyRelative("iconId");
            SerializedProperty sprite = entry.FindPropertyRelative("sprite");
            if (id == null || sprite == null ||
                !int.TryParse(id.stringValue, out int number) ||
                number < 1 || number > classIconSprites.Length)
                continue;

            if (!classIconSprites[number - 1])
                classIconSprites[number - 1] = sprite.objectReferenceValue as Sprite;
        }
    }

    private void FindClassIconsInFolder()
    {
        string folder = AssetDatabase.GetAssetPath(classIconFolder);
        if (!AssetDatabase.IsValidFolder(folder))
        {
            EditorUtility.DisplayDialog("クラスアイコン", "Project内のフォルダを指定してください。", "OK");
            return;
        }

        // 指定されたフォルダ内だけ検索。番号の一致が一意の場合のみ登録する。
        // すでに手動登録されているアイコンは変更しない。
        string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { folder })
            .Concat(AssetDatabase.FindAssets("t:Sprite", new[] { folder }))
            .Distinct().ToArray();

        var sprites = guids.Select(AssetDatabase.GUIDToAssetPath)
            .SelectMany(path => AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>())
            .Distinct().ToArray();

        int found = 0;
        for (int i = 0; i < classIconSprites.Length; i++)
        {
            if (classIconSprites[i]) continue;
            string id = (i + 1).ToString();
            string id2 = (i + 1).ToString("00");

            string[] names = { id, id2,
                "clic" + id, "clic" + id2,
                "cl" + id, "cl" + id2,
                "clicon" + id, "clicon" + id2,
                "classicon" + id, "classicon" + id2,
                "icon" + id, "icon" + id2 };

            Sprite[] matches = sprites.Where(sprite =>
                names.Contains(NormalizeIconFileName(sprite.name))).ToArray();

            if (matches.Length == 1)
            {
                classIconSprites[i] = matches[0];
                found++;
            }
        }
        int remaining = classIconSprites.Count(sprite => !sprite);
        EditorUtility.DisplayDialog("クラスアイコン",
            $"自動設定: {found}件\n未設定: {remaining}件\n未設定のものは個別にSpriteを登録してください。", "OK");
    }

    private static string NormalizeIconFileName(string name)
    {
        return name.Replace("_", "").Replace("-", "").Replace(" ", "").ToLowerInvariant();
    }

    private void MapClassIcons(SerializedObject so)
    {
        SerializedProperty list = so.FindProperty("classIcons");
        if (list == null || !list.isArray)
        {
            warnings.Add("UnitCursorStatusPanel.classIcons が未実装です。");
            return;
        }

        for (int i = 0; i < classIconSprites.Length; i++)
        {
            if (!classIconSprites[i]) continue;

            int index = -1;
            for (int j = 0; j < list.arraySize; j++)
            {
                SerializedProperty id = list.GetArrayElementAtIndex(j).FindPropertyRelative("iconId");
                if (id != null && int.TryParse(id.stringValue, out int selected) &&
                    selected == i + 1)
                {
                    index = j;
                    break;
                }
            }

            if (index < 0)
            {
                index = list.arraySize;
                list.arraySize++;
            }

            SerializedProperty entry = list.GetArrayElementAtIndex(index);
            SerializedProperty iconId = entry.FindPropertyRelative("iconId");
            SerializedProperty sprite = entry.FindPropertyRelative("sprite");
            if (iconId == null || sprite == null)
            {
                warnings.Add("ClassIconEntryの構造が一致しません。");
                return;
            }

            iconId.stringValue = (i + 1).ToString();
            sprite.objectReferenceValue = classIconSprites[i];
        }
    }

    // 既存の青いヘッダーを優先して利用する。異なるオブジェクトの誤移動を防止。
    private Image FindExistingStatusHeader(RectTransform root, Image portrait)
    {
        if (existingStatusHeader)
        {
            if (existingStatusHeader.transform == root ||
                existingStatusHeader == portrait ||
                root.IsChildOf(existingStatusHeader.transform))
                throw new InvalidOperationException("既存のステータス上部背景には、青い横長の背景Imageを指定してください。");

            if (existingStatusHeader.GetComponentInParent<Canvas>(true) != root.GetComponentInParent<Canvas>(true) ||
                existingStatusHeader.gameObject.scene != root.gameObject.scene)
                throw new InvalidOperationException("上部背景とステータスは同じCanvas・Sceneに置いてください。");

            if (!existingStatusHeader.transform.IsChildOf(root) &&
                !existingStatusHeader.transform.IsChildOf(status.transform))
                throw new InvalidOperationException("通常ステータス内にある上部背景を指定してください。");

            return existingStatusHeader;
        }

        // 前回生成したものは名前で再利用。
        Transform direct = root.Find("StatusHeaderBackground");
        if (direct && direct.GetComponent<Image>())
            return direct.GetComponent<Image>();

        if (!characterWindow) return null;

        // 手作業で置いた上部背景はSpriteの一致で再利用。
        // statusの管理範囲だけ検索し、攻撃予測側には触れない。
        Image[] matches = root.GetComponentsInChildren<Image>(true)
            .Concat(status.GetComponentsInChildren<Image>(true))
            .Distinct()
            .Where(i => i && i.transform != root && i != portrait &&
                !root.IsChildOf(i.transform) && i.sprite == characterWindow)
            .ToArray();

        if (matches.Length > 1)
            throw new InvalidOperationException("青い上部背景の候補が複数あります。ツールの「既存のステータス上部背景」に使用するImageを指定してください。");

        return matches.Length == 1 ? matches[0] : null;
    }

    private static Sprite FindSprite(params string[] names)
    {
        foreach (string name in names)
        {
            string[] paths = AssetDatabase.FindAssets(name)
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => string.Equals(Path.GetFileNameWithoutExtension(p),
                    name, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(p => p.Contains("/BattleUI/"))
                .ThenBy(p => p, StringComparer.Ordinal)
                .ToArray();

            foreach (string path in paths)
            {
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (!sprite)
                    sprite = AssetDatabase.LoadAllAssetsAtPath(path)
                        .OfType<Sprite>().FirstOrDefault();
                if (sprite) return sprite;
            }
        }
        return null;
    }

    private static T Ref<T>(Component owner, string name) where T : Object
    {
        if (!owner) return null;
        SerializedProperty p = new SerializedObject(owner).FindProperty(name);
        return p != null && p.propertyType == SerializedPropertyType.ObjectReference
            ? p.objectReferenceValue as T : null;
    }

    private void Bind(SerializedObject so, string field, Object value)
    {
        SerializedProperty p = so.FindProperty(field);
        if (p == null || p.propertyType != SerializedPropertyType.ObjectReference)
        {
            warnings.Add(so.targetObject.GetType().Name + "." + field + " がありません。");
            return;
        }
        p.objectReferenceValue = value;
    }

    // 既存参照または同名オブジェクトを優先する。
    private sealed class Node
    {
        public RectTransform rect;
        public bool layout;
        public bool created;
        public GameObject Go => rect.gameObject;
    }

    private Node Child(RectTransform parent, string name, GameObject preferred = null,
        RectTransform scope = null)
    {
        GameObject go = preferred;
        if (go && (go.scene != parent.gameObject.scene ||
            go.GetComponentInParent<Canvas>(true) != parent.GetComponentInParent<Canvas>(true)))
            throw new InvalidOperationException("参照UIが別Canvas/Sceneにあります: " + name);

        if (!go)
        {
            Transform[] direct = Enumerable.Range(0, parent.childCount)
                .Select(i => parent.GetChild(i)).Where(t => t.name == name).ToArray();
            if (direct.Length > 1)
                throw new InvalidOperationException("同名UIが複数あります: " + name +
                    "（" + parent.name + " 内）");
            if (direct.Length == 1) go = direct[0].gameObject;
        }

        if (!go)
        {
            RectTransform searchRoot = scope ? scope : parent;
            RectTransform[] matches = searchRoot.GetComponentsInChildren<RectTransform>(true)
                .Where(r => r != searchRoot && r.name == name).ToArray();
            if (matches.Length > 1)
                throw new InvalidOperationException("同名UIが複数あります: " + name +
                    "（" + searchRoot.name + " 内）");
            if (matches.Length == 1) go = matches[0].gameObject;
        }

        bool created = !go;
        bool moved = false;
        if (created)
        {
            go = new GameObject(name, typeof(RectTransform));
            Undo.RegisterCreatedObjectUndo(go, UndoName);
            Undo.SetTransformParent(go.transform, parent, UndoName);
            createdCount++;
        }
        else
        {
            if (go.transform == parent || parent.IsChildOf(go.transform))
                throw new InvalidOperationException("親子関係が不正です: " + name);

            reusedCount++;
            if (go.transform.parent != parent)
            {
                Undo.SetTransformParent(go.transform, parent, UndoName);
                moved = true;
            }
        }

        RectTransform rect = go.GetComponent<RectTransform>();
        if (!rect)
            throw new InvalidOperationException(go.name + " にRectTransformがありません。");

        return new Node { rect = rect, created = created,
            layout = arrangeExisting || created || moved };
    }

    private Node Root(Component owner, string field, string name)
    {
        GameObject go = Ref<GameObject>(owner, field);
        if (go && (go.scene != owner.gameObject.scene ||
                   go.GetComponentInParent<Canvas>(true) != owner.GetComponentInParent<Canvas>(true)))
            throw new InvalidOperationException(name + " が別のCanvas/Sceneを参照しています。");

        if (go)
        {
            RectTransform r = go.GetComponent<RectTransform>();
            if (!r) throw new InvalidOperationException(name + " にRectTransformがありません。");
            reusedCount++;
            return new Node { rect = r, layout = arrangeExisting };
        }

        RectTransform parent = owner.transform as RectTransform;
        if (!parent) throw new InvalidOperationException(owner.name + " はUIではありません。");
        return Child(parent, name);
    }

    private static void Place(Node n, Vector2 min, Vector2 max,
        Vector2 pivot, Vector2 pos, Vector2 size)
    {
        if (!n.layout) return;
        Undo.RecordObject(n.rect, UndoName);
        n.rect.anchorMin = min;
        n.rect.anchorMax = max;
        n.rect.pivot = pivot;
        n.rect.localRotation = Quaternion.identity;
        n.rect.localScale = Vector3.one;
        n.rect.sizeDelta = size;
        n.rect.anchoredPosition3D = new Vector3(pos.x, pos.y, 0f);
    }

    private static void Stretch(Node n, float left = 0, float right = 0,
        float top = 0, float bottom = 0)
    {
        if (!n.layout) return;
        Place(n, Vector2.zero, Vector2.one, new Vector2(.5f, .5f),
            Vector2.zero, Vector2.zero);
        n.rect.offsetMin = new Vector2(left, bottom);
        n.rect.offsetMax = new Vector2(-right, -top);
    }

    private static void FitHost(Component owner, Node root)
    {
        if (!root.layout || owner.gameObject == root.Go) return;
        RectTransform host = owner.transform as RectTransform;
        if (host && root.rect.IsChildOf(host) && !host.GetComponent<Canvas>())
            Stretch(new Node { rect = host, layout = true });
    }

    private static void Group(Node n)
    {
        Image old = n.Go.GetComponent<Image>();
        if (old)
        {
            Undo.RecordObject(old, UndoName);
            old.raycastTarget = false;
            if (n.layout) old.enabled = false;
        }
    }

    private static Image Graphic(Node n, Sprite sprite, Color color,
        bool preserve, bool filled = false)
    {
        Image img = n.Go.GetComponent<Image>();
        bool added = !img;
        if (added) img = Undo.AddComponent<Image>(n.Go);
        Undo.RecordObject(img, UndoName);
        img.raycastTarget = false;

        if (n.layout || added)
        {
            img.enabled = true;
            img.color = color;
            img.preserveAspect = preserve;
            img.type = filled ? Image.Type.Filled : Image.Type.Simple;
        }
        if (sprite && (n.layout || !img.sprite)) img.sprite = sprite;

        // HPバーはレイアウト保持時もFilledを保証する。
        if (filled)
        {
            if (!img.sprite && sprite) img.sprite = sprite;
            img.type = Image.Type.Filled;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)Image.OriginHorizontal.Left;
            img.fillAmount = 1f;
            img.preserveAspect = false;
        }
        return img;
    }

    private TMP_Text Label(Node n, float size, TextAlignmentOptions alignment,
        Color color, string sample, bool autoSize = false,
        TMP_FontAsset preferredFont = null)
    {
        TMP_Text txt = n.Go.GetComponent<TMP_Text>();
        bool added = !txt;
        if (added) txt = Undo.AddComponent<TextMeshProUGUI>(n.Go);
        Undo.RecordObject(txt, UndoName);
        txt.raycastTarget = false;
        txt.richText = true;

        TMP_FontAsset selectedFont = preferredFont ? preferredFont : font;
        if (selectedFont && (added || n.layout || !txt.font))
            txt.font = selectedFont;

        if (n.layout || added)
        {
            txt.color = color;
            txt.fontSize = size;
            txt.alignment = alignment;
            txt.enableAutoSizing = autoSize;
            txt.fontSizeMin = 16;
            txt.fontSizeMax = size;
        }
        if (added) txt.text = sample;
        return txt;
    }

    private static void Order(params Node[] nodes)
    {
        foreach (Node n in nodes)
        {
            Undo.RecordObject(n.rect, UndoName);
            n.rect.SetAsLastSibling();
        }
    }

    private void MapPortraits(SerializedObject so)
    {
        SerializedProperty list = so.FindProperty("portraits");
        if (list == null || !list.isArray)
        {
            warnings.Add("UnitCursorStatusPanel.portraits が未実装です。");
            return;
        }

        for (int i = 0; i < portraits.Length; i++)
        {
            if (!portraits[i]) continue;
            int found = -1;
            for (int j = 0; j < list.arraySize; j++)
            {
                SerializedProperty id = list.GetArrayElementAtIndex(j)
                    .FindPropertyRelative("designId");
                if (id != null && id.stringValue == DesignIds[i])
                { found = j; break; }
            }
            bool newEntry = found < 0;
            if (newEntry)
            {
                found = list.arraySize;
                list.arraySize++;
            }
            SerializedProperty entry = list.GetArrayElementAtIndex(found);
            SerializedProperty design = entry.FindPropertyRelative("designId");
            SerializedProperty sprite = entry.FindPropertyRelative("sprite");
            if (design == null || sprite == null)
            {
                warnings.Add("PortraitEntryの構造が一致しません。");
                return;
            }
            design.stringValue = DesignIds[i];
            if (newEntry || arrangeExisting || !sprite.objectReferenceValue)
                sprite.objectReferenceValue = portraits[i];
        }
    }

    // 通常ステータスだけ作り直す。攻撃予測や以前のHPバーは変更しない。
    private void BuildStatusOnly()
    {
        if (!status) return;

        Canvas canvas = status.GetComponentInParent<Canvas>(true);
        if (!canvas || status.gameObject.scene != SceneManager.GetActiveScene())
        {
            EditorUtility.DisplayDialog("通常ステータス",
                "現在のScene内の通常ステータスを指定してください。", "OK");
            return;
        }

        warnings.Clear();
        createdCount = reusedCount = 0;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("通常ステータスの配置更新");

        try
        {
            Undo.RegisterFullObjectHierarchyUndo(canvas.gameObject, UndoName);
            BuildStatusSection(new Color32(36, 59, 83, 255));
            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            Undo.CollapseUndoOperations(group);

            string result = $"新規作成: {createdCount} / 既存再利用: {reusedCount}";
            if (warnings.Count > 0)
            {
                Debug.LogWarning("[戦闘UI]\n" + string.Join("\n", warnings), status);
                result += "\n未設定項目はConsoleを確認してください。";
            }

            EditorUtility.DisplayDialog("通常ステータス更新完了",
                result + "\n攻撃予測UIは変更していません。", "OK");
            GameObject root = Ref<GameObject>(status, "panelRoot");
            if (root) Selection.activeGameObject = root;
        }
        catch (Exception ex)
        {
            Undo.RevertAllDownToGroup(group);
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("更新中断",
                ex.Message + "\nSceneの変更は元に戻しました。", "OK");
        }
    }

    private TMP_Text BuildStatusSection(Color navy)
    {
        Node statusRoot = Root(status, "panelRoot", "StatusPanel");
        FitHost(status, statusRoot);

        // 推奨配置OFFなら、現在のパネル全体の位置・大きさを変えない。
        Place(statusRoot, Vector2.one, Vector2.one, Vector2.one,
            new Vector2(-20, -100), new Vector2(400, 580));

        Image originalBackground = statusRoot.Go.GetComponent<Image>();
        Sprite bodySprite = statusWindow;
        if (!statusRoot.layout && originalBackground && originalBackground.sprite)
            bodySprite = originalBackground.sprite;
        Graphic(statusRoot, bodySprite, Color.white, true);

        Image oldPortrait = Ref<Image>(status, "portraitImage");
        Image oldHeader = FindExistingStatusHeader(statusRoot.rect, oldPortrait);

        Sprite headerSprite = oldHeader && oldHeader.sprite
            ? oldHeader.sprite : characterWindow;
        if (!headerSprite)
            throw new InvalidOperationException("青いヘッダー背景を指定してください。");

        Node header = Child(statusRoot.rect, "StatusHeaderBackground",
            oldHeader ? oldHeader.gameObject : null, statusRoot.rect);

        // ヘッダー内部は今回の新レイアウトに必ず更新する。
        header.layout = true;
        float rootWidth = statusRoot.rect.rect.width;
        float headerWidth = Mathf.Max(400f, rootWidth + 20f);
        const float headerHeight = 240f;

        // 右端基準なので幅の広いヘッダーが画面外へ出にくい。
        Place(header, Vector2.one, Vector2.one, Vector2.one,
            Vector2.zero, new Vector2(headerWidth, headerHeight));
        Graphic(header, headerSprite, Color.white, true);

        // 右：既存のバストアップを再利用。
        Node portrait = Child(header.rect, "CharacterPortrait",
            oldPortrait ? oldPortrait.gameObject : null, statusRoot.rect);
        portrait.layout = true;
        Place(portrait, new Vector2(1, .5f), new Vector2(1, .5f),
            new Vector2(1, .5f), new Vector2(-20, -2), new Vector2(190, 220));
        Sprite portraitSprite = oldPortrait && oldPortrait.sprite
            ? oldPortrait.sprite : portraits[0];
        Image statusPortrait = Graphic(portrait, portraitSprite, Color.white, true);

        // 左上：名前。左下：クラスアイコン＋クラス名。
        TMP_Text oldStatusText = Ref<TMP_Text>(status, "statusText");
        TMP_Text oldName = Ref<TMP_Text>(status, "nameClassText");
        TMP_FontAsset textFont = font ? font : oldStatusText ? oldStatusText.font : null;

        float nameWidth = Mathf.Max(120f, headerWidth - 245f);
        Color ivory = new Color32(255, 248, 229, 255);

        Node nameNode = Child(header.rect, "NameClassText",
            oldName ? oldName.gameObject : null, statusRoot.rect);
        nameNode.layout = true;
        Place(nameNode, new Vector2(0, .5f), new Vector2(0, .5f),
            new Vector2(0, .5f), new Vector2(30, 33), new Vector2(nameWidth, 75));
        TMP_Text name = Label(nameNode, 30, TextAlignmentOptions.Left,
            ivory, "<b>クラン</b>", true, textFont);

        Image oldIcon = Ref<Image>(status, "classIconImage");
        Node classIcon = Child(header.rect, "ClassIcon",
            oldIcon ? oldIcon.gameObject : null, statusRoot.rect);
        classIcon.layout = true;
        Place(classIcon, new Vector2(0, .5f), new Vector2(0, .5f),
            new Vector2(0, .5f), new Vector2(30, -30), new Vector2(36, 36));
        Image classIconImage = Graphic(classIcon, classIconSprites[0], Color.white, true);
        Undo.RecordObject(classIcon.Go, UndoName);
        classIcon.Go.SetActive(true);
        Undo.RecordObject(classIconImage, UndoName);
        classIconImage.sprite = classIconSprites[0];
        classIconImage.enabled = classIconImage.sprite != null;

        TMP_Text oldClass = Ref<TMP_Text>(status, "classNameText");
        Node classLabel = Child(header.rect, "ClassNameText",
            oldClass ? oldClass.gameObject : null, statusRoot.rect);
        classLabel.layout = true;
        Place(classLabel, new Vector2(0, .5f), new Vector2(0, .5f),
            new Vector2(0, .5f), new Vector2(74, -30),
            new Vector2(Mathf.Max(76f, nameWidth - 44f), 70));
        TMP_Text classNameText = Label(classLabel, 22, TextAlignmentOptions.Left,
            ivory, "ブレイバー", true, textFont);

        // 下：既存のStatusTextを使う。名前やクラスはここには書かない。
        Node body = Child(statusRoot.rect, "StatusText",
            oldStatusText ? oldStatusText.gameObject : null, statusRoot.rect);
        body.layout = true;
        Stretch(body, 38, 33, headerHeight + 20, 32);
        TMP_Text statusText = Label(body, 22, TextAlignmentOptions.TopLeft, navy,
            "味方 / 朝\n\nHP 190 / 190\n物攻 35　魔攻 20", true, textFont);

        // ラベルのサンプルをEditorでも確認できるようにする。
        Undo.RecordObject(name, UndoName);
        name.text = "<b>クラン</b>";
        Undo.RecordObject(classNameText, UndoName);
        classNameText.text = "ブレイバー";
        Undo.RecordObject(statusText, UndoName);
        statusText.text = "味方 / 朝\n\nHP 190 / 190\n物攻 35　魔攻 20\n物防 18　魔防 15\n素早さ 24　命中 85\n回避 12\n射程 1～2";

        Order(portrait, nameNode, classIcon, classLabel);
        Order(body, header);

        // 既存のPortrait一覧、ステータス参照は維持しつつ新しいTextだけ追加。
        SerializedObject statusSO = new SerializedObject(status);
        Bind(statusSO, "panelRoot", statusRoot.Go);
        Bind(statusSO, "statusText", statusText);
        Bind(statusSO, "nameClassText", name);
        Bind(statusSO, "classNameText", classNameText);
        Bind(statusSO, "classIconImage", classIconImage);
        Bind(statusSO, "portraitImage", statusPortrait);
        if (forecast && forecast.gameObject.scene == status.gameObject.scene &&
            forecast.GetComponentInParent<Canvas>(true) == status.GetComponentInParent<Canvas>(true))
            Bind(statusSO, "attackPreviewPanel", forecast);
        if (fallbackPortrait) Bind(statusSO, "fallbackPortrait", fallbackPortrait);
        MapPortraits(statusSO);
        MapClassIcons(statusSO);
        statusSO.ApplyModifiedProperties();

        return statusText;
    }

    private void Build()
    {
        if (!status || !forecast) return;

        Canvas canvas = status.GetComponentInParent<Canvas>(true);
        if (!canvas || forecast.GetComponentInParent<Canvas>(true) != canvas ||
            status.gameObject.scene != SceneManager.GetActiveScene() ||
            forecast.gameObject.scene != SceneManager.GetActiveScene())
        {
            EditorUtility.DisplayDialog("戦闘UI",
                "同じCanvas・現在のSceneにある2つのUIスクリプトを設定してください。", "OK");
            return;
        }

        if ((!statusWindow || !characterWindow || !confirmWindow) &&
            !EditorUtility.DisplayDialog("画像の確認",
                "未指定の背景Spriteがあります。仮表示で作成しますか？",
                "作成する", "戻る"))
            return;

        // 元のHPバーだけを複製する。戦闘演出のPrefab自体は編集しない。
        if (!duelHudPrefab || !EditorUtility.IsPersistent(duelHudPrefab))
        {
            EditorUtility.DisplayDialog("HPバーPrefab",
                "以前作成した BattleDuelHUDCanvas.prefab を指定してください。", "OK");
            return;
        }

        RectTransform sourceAlly = duelHudPrefab.transform.Find("AllyPanel/HPFrame") as RectTransform;
        RectTransform sourceEnemy = duelHudPrefab.transform.Find("EnemyPanel/HPFrame") as RectTransform;
        if (!ValidHpSource(sourceAlly) || !ValidHpSource(sourceEnemy))
        {
            EditorUtility.DisplayDialog("HPバーPrefab",
                "AllyPanel/HPFrame または EnemyPanel/HPFrame の構造が一致しません。元のPrefabを確認してください。", "OK");
            return;
        }

        warnings.Clear();
        createdCount = reusedCount = 0;

        CanvasScaler scaler = canvas.GetComponent<CanvasScaler>();
        if (scaler && scaler.uiScaleMode == CanvasScaler.ScaleMode.ScaleWithScreenSize &&
            scaler.referenceResolution != new Vector2(1920, 1080))
            warnings.Add("配置は1920×1080基準です。現在のCanvas Scalerに合わせて調整してください。");

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName(UndoName);

        try
        {
            Undo.RegisterFullObjectHierarchyUndo(canvas.gameObject, UndoName);

            Color navy = new Color32(36, 59, 83, 255);

            // ===== 通常ステータス（名前・クラスを立ち絵の横へ） =====
            TMP_Text statusText = BuildStatusSection(navy);

            // ===== 攻撃予測 =====
            Node preview = Root(forecast, "panelRoot", "AttackPreviewPanel");
            FitHost(forecast, preview);
            Place(preview, Vector2.zero, new Vector2(1, 0),
                new Vector2(.5f, 0), Vector2.zero, new Vector2(0, 340));
            Group(preview);

            Node cards = Child(preview.rect, "CharacterCards",
                Ref<GameObject>(forecast, "characterCards"), preview.rect);
            Group(cards);
            Stretch(cards);

            Node left = Child(cards.rect, "AttackerCard", scope: preview.rect);
            Node right = Child(cards.rect, "DefenderCard", scope: preview.rect);

            CreateCard(left, false, navy, out Image attackerPortrait,
                out TMP_Text attackerInfo);
            CreateCard(right, true, navy, out Image defenderPortrait,
                out TMP_Text defenderInfo);

            Node center = Child(preview.rect, "ForecastCenter");
            Group(center);
            Place(center, new Vector2(.5f, 0), new Vector2(.5f, 0),
                new Vector2(.5f, 0), new Vector2(0, 10), new Vector2(730, 250));

            Node bg = Child(center.rect, "Background");
            float h = confirmWindow ? 730f * confirmWindow.rect.height / confirmWindow.rect.width : 250f;
            Place(bg, new Vector2(.5f, 0), new Vector2(.5f, 0),
                new Vector2(.5f, 0), Vector2.zero, new Vector2(730, h));
            Graphic(bg, confirmWindow, Color.white, true);

            TMP_Text oldInfo = Ref<TMP_Text>(forecast, "informationText");
            Node infoNode = Child(center.rect, "InformationText",
                oldInfo ? oldInfo.gameObject : null, preview.rect);
            Stretch(infoNode, 40, 40, 24, 24);
            TMP_Text info = Label(infoNode, 32, TextAlignmentOptions.Center, navy,
                "<size=60>→</size>\n<size=36>65</size>\nダメージ", true, statusText.font);

            // ===== 前回作った戦闘演出HPバーを再利用 =====
            Node attackerBar = Child(left.rect, "AttackerHPBar",
                Ref<GameObject>(forecast, "attackerBarRoot"), left.rect);
            Group(attackerBar);
            Place(attackerBar, Vector2.zero, Vector2.zero,
                new Vector2(0, .5f), new Vector2(245, 37), new Vector2(280, 20));

            Image allyFill = CopyHpFrame(attackerBar, sourceAlly);
            Order(attackerBar);

            // 中央にある旧バーも、すでに右側へ移したバーも再利用する。
            Node bar = Child(right.rect, "ForecastBar",
                Ref<GameObject>(forecast, "forecastBarRoot"), preview.rect);
            Group(bar);
            Place(bar, Vector2.zero, Vector2.zero,
                new Vector2(0, .5f), new Vector2(25, 37), new Vector2(280, 20));

            Image remainingFill = CopyHpFrame(bar, sourceEnemy);
            Image currentFill = GetDamageLayer(remainingFill);
            Order(bar);

            // 中央は背景と矢印・ダメージ文字のみ。
            Order(bg, infoNode);
            Order(cards, center);

            // ===== SerializedFieldを自動接続 =====
            SerializedObject forecastSO = new SerializedObject(forecast);
            Bind(forecastSO, "panelRoot", preview.Go);
            Bind(forecastSO, "informationText", info);
            Bind(forecastSO, "portraitSource", status);
            Bind(forecastSO, "characterCards", cards.Go);
            Bind(forecastSO, "attackerPortrait", attackerPortrait);
            Bind(forecastSO, "defenderPortrait", defenderPortrait);
            Bind(forecastSO, "attackerInfo", attackerInfo);
            Bind(forecastSO, "defenderInfo", defenderInfo);
            Bind(forecastSO, "attackerBarRoot", attackerBar.Go);
            Bind(forecastSO, "attackerHpFill", allyFill);
            Bind(forecastSO, "forecastBarRoot", bar.Go);
            Bind(forecastSO, "currentHpFill", currentFill);
            Bind(forecastSO, "remainingHpFill", remainingFill);
            forecastSO.ApplyModifiedProperties();

            if (!statusWindow) warnings.Add("ステータス背景が未指定。");
            if (!characterWindow) warnings.Add("キャラ背景が未指定。");
            if (!confirmWindow) warnings.Add("戦闘確認背景が未指定。");
            for (int i = 0; i < portraits.Length; i++)
                if (!portraits[i]) warnings.Add("バストアップ未指定: " + PortraitNames[i]);

            EditorSceneManager.MarkSceneDirty(canvas.gameObject.scene);
            Undo.CollapseUndoOperations(group);

            string result = $"新規作成: {createdCount} / 既存再利用: {reusedCount}";
            if (warnings.Count > 0)
            {
                result += "\n未設定・未実装の項目があります。Consoleを確認してください。";
                Debug.LogWarning("[戦闘UI]\n" + string.Join("\n", warnings), canvas);
            }
            Debug.Log("[戦闘UI] " + result, canvas);
            EditorUtility.DisplayDialog("セットアップ完了", result + "\nSceneを保存する前に確認してください。", "OK");
            Selection.activeGameObject = preview.Go;
        }
        catch (Exception ex)
        {
            Undo.RevertAllDownToGroup(group);
            Debug.LogException(ex);
            EditorUtility.DisplayDialog("セットアップ中断",
                ex.Message + "\nSceneの変更は元に戻しました。", "OK");
        }
    }

    private static bool ValidHpSource(RectTransform source)
    {
        return source && source.Find("HPBackground/HPFill") &&
               source.Find("HPBackground/HPFill").GetComponent<Image>() &&
               source.rect.width > 0f && source.rect.height > 0f;
    }

    // 既存の簡易バーがあれば非表示にするだけ。削除はしない。
    private static void HideLegacyBarImages(RectTransform holder)
    {
        foreach (string name in new[] {
            "Background", "HPFill", "CurrentHPFill", "RemainingHPFill" })
        {
            Transform old = holder.Find(name);
            if (!old) continue;
            Undo.RecordObject(old.gameObject, UndoName);
            old.gameObject.SetActive(false);
        }
    }

    private Image CopyHpFrame(Node holder, RectTransform source)
    {
        HideLegacyBarImages(holder.rect);

        Transform found = holder.rect.Find("HPFrame");
        bool created = !found;
        GameObject instance;
        if (created)
        {
            instance = Object.Instantiate(source.gameObject, holder.rect, false);
            instance.name = "HPFrame";
            Undo.RegisterCreatedObjectUndo(instance, UndoName);
            createdCount++;
        }
        else
        {
            instance = found.gameObject;
            reusedCount++;
        }

        RectTransform frame = instance.GetComponent<RectTransform>();
        Transform fillTransform = frame ? frame.Find("HPBackground/HPFill") : null;
        Image fill = fillTransform ? fillTransform.GetComponent<Image>() : null;
        if (!frame || !fill)
            throw new InvalidOperationException("HPFrame/HPBackground/HPFill が見つかりません: " + holder.Go.name);

        Undo.RecordObject(holder.Go, UndoName);
        holder.Go.SetActive(true);
        Undo.RecordObject(instance, UndoName);
        instance.SetActive(true);

        // 元の枠・区切り線・光沢の比率を保って、カード内の専用領域に収める。
        if (created || holder.layout)
        {
            Undo.RecordObject(frame, UndoName);
            frame.anchorMin = frame.anchorMax = new Vector2(.5f, .5f);
            frame.pivot = new Vector2(.5f, .5f);
            frame.sizeDelta = source.rect.size;
            frame.anchoredPosition3D = Vector3.zero;
            frame.localRotation = Quaternion.identity;

            float width = holder.rect.rect.width > 0f ? holder.rect.rect.width : 280f;
            float height = holder.rect.rect.height > 0f ? holder.rect.rect.height : 20f;
            frame.localScale = new Vector3(
                width / source.rect.width, height / source.rect.height, 1f);
        }

        Undo.RecordObject(frame, UndoName);
        frame.SetAsLastSibling();

        // 複製した元のHPバーの見た目は維持し、入力だけ透過させる。
        foreach (Image image in instance.GetComponentsInChildren<Image>(true))
        {
            Undo.RecordObject(image, UndoName);
            image.raycastTarget = false;
        }

        // 元のビジュアルの塗り方（矩形の幅）に戻す。
        Undo.RecordObject(fill, UndoName);
        Undo.RecordObject(fill.rectTransform, UndoName);
        Undo.RecordObject(fill.gameObject, UndoName);
        fill.gameObject.SetActive(true);
        fill.enabled = true;
        fill.type = Image.Type.Simple;
        SetFullWidth(fill.rectTransform);
        return fill;
    }

    private static void SetFullWidth(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;
    }

    private Image GetDamageLayer(Image remaining)
    {
        Transform parent = remaining.transform.parent;
        Transform existing = parent.Find("PredictedDamageFill");
        GameObject go;
        if (!existing)
        {
            // 元の赤HPFillを複製する。光沢も同じ。下層のみ金色にする。
            go = Object.Instantiate(remaining.gameObject, parent, false);
            go.name = "PredictedDamageFill";
            Undo.RegisterCreatedObjectUndo(go, UndoName);
            createdCount++;
        }
        else
        {
            go = existing.gameObject;
            reusedCount++;
        }
        Image damage = go.GetComponent<Image>();
        if (!damage)
            throw new InvalidOperationException("PredictedDamageFill にImageがありません");

        Undo.RecordObject(go, UndoName);
        go.SetActive(true);
        Undo.RecordObject(damage, UndoName);
        Undo.RecordObject(damage.rectTransform, UndoName);
        damage.enabled = true;
        damage.type = Image.Type.Simple;
        damage.color = new Color32(231, 194, 122, 255);
        damage.raycastTarget = false;
        SetFullWidth(damage.rectTransform);

        // 元の分割線は上に残す。金色→赤色→区切り線の描画順。
        Undo.RecordObject(damage.transform, UndoName);
        Undo.RecordObject(remaining.transform, UndoName);
        damage.transform.SetSiblingIndex(0);
        remaining.transform.SetSiblingIndex(1);

        return damage;
    }

    private void CreateCard(Node card, bool enemy, Color navy,
        out Image portrait, out TMP_Text info)
    {
        Group(card);

        Vector2 corner = enemy ? Vector2.right : Vector2.zero;
        Place(card, corner, corner, corner,
            new Vector2(enemy ? -20 : 20, 10), new Vector2(550, 320));

        Node bg = Child(card.rect, "Background");
        Stretch(bg);
        Graphic(bg, characterWindow, Color.white, true);
        if (enemy && bg.layout)
        {
            Undo.RecordObject(bg.rect, UndoName);
            bg.rect.localScale = new Vector3(-1, 1, 1);
        }

        Image rememberedPortrait = Ref<Image>(forecast,
            enemy ? "defenderPortrait" : "attackerPortrait");
        Node portraitNode = Child(card.rect, "Portrait",
            rememberedPortrait ? rememberedPortrait.gameObject : null, card.rect);
        Place(portraitNode, corner, corner, corner,
            new Vector2(enemy ? -20 : 20, 30), new Vector2(210, 280));
        portrait = Graphic(portraitNode, enemy ? portraits[3] : portraits[0], Color.white, true);

        TMP_Text rememberedInfo = Ref<TMP_Text>(forecast,
            enemy ? "defenderInfo" : "attackerInfo");
        Node infoNode = Child(card.rect, "CharacterInfo",
            rememberedInfo ? rememberedInfo.gameObject : null, card.rect);
        Place(infoNode, Vector2.zero, Vector2.zero, Vector2.zero,
            new Vector2(enemy ? 25 : 245, 70), new Vector2(280, 170));
        info = Label(infoNode, 26, enemy ? TextAlignmentOptions.Right : TextAlignmentOptions.Left,
            navy, enemy ? "敵兵\nHP 150 / 150" : "クラン\nHP 190 / 190");

        Order(bg, portraitNode, infoNode);
    }
}
#endif
