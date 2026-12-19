using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

[DefaultExecutionOrder(-100)]
public class PadMenuManager : MonoBehaviour
{
    public static PadMenuManager Instance { get; private set; }

    [SerializeField] MenuPanel root;

    [Header("コントローラー割り当て")]
    [SerializeField]
    InputAction submitAction =
        new InputAction("Submit", InputActionType.Button, "<Gamepad>/buttonEast");   // B
    [SerializeField]
    InputAction cancelAction =
        new InputAction("Cancel", InputActionType.Button, "<Gamepad>/buttonSouth");  // A

    readonly Stack<MenuPanel> stack = new();
    GameObject last;
    InputActionAsset runtimeAsset;   // UI差し替え用の実行時アセット

    void Awake() => Instance = this;

    void OnEnable()
    {
        submitAction.Enable();
        cancelAction.Enable();
    }

    void OnDisable()
    {
        submitAction.Disable();
        cancelAction.Disable();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        if (runtimeAsset != null) Destroy(runtimeAsset);
    }

    void Start()
    {
        // UIの決定/キャンセルを、このInspectorの設定に差し替える
        var module = EventSystem.current != null
            ? EventSystem.current.GetComponent<InputSystemUIInputModule>()
            : null;

        if (module != null)
        {
            // InputActionReferenceはアセット内のアクションにしか作れないため、
            // 実行時アセットを作ってバインディングをコピーする
            runtimeAsset = ScriptableObject.CreateInstance<InputActionAsset>();

            var map = runtimeAsset.AddActionMap("PadMenu");

            // moduleに渡すと有効化されて編集できなくなるため、先に全部作ってから渡す
            var submitAsset = CopyToMap(submitAction, map);
            var cancelAsset = CopyToMap(cancelAction, map);

            module.move = InputActionReference.Create(GameInput.MoveAction);
            module.submit = InputActionReference.Create(submitAsset);
            module.cancel = InputActionReference.Create(cancelAsset);

            // 背景クリックで選択を解除しない
            module.deselectOnBackgroundClick = false;
            EventSystem.current.sendNavigationEvents = true;
        }

        // Root が未設定でもタイトルの Buttons を取得する
        if (root == null)
        {
            foreach (var p in FindObjectsByType<MenuPanel>(
                FindObjectsInactive.Exclude,
                FindObjectsSortMode.None))
            {
                if (p.gameObject.scene == gameObject.scene &&
                    p.GetComponent<MenuDeploy>() != null)
                {
                    root = p;
                    break;
                }
            }
        }

        if (root != null && root.isActiveAndEnabled)
            Register(root);
    }


    static InputAction CopyToMap(InputAction src, InputActionMap map)
    {
        var action = map.AddAction(src.name, InputActionType.Button);
        foreach (var b in src.bindings) action.AddBinding(b);
        return action;
    }

    // MenuPanelのOnEnableから自動で呼ばれる
    public void Register(MenuPanel p)
    {
        if (p == null || stack.Contains(p)) return;

        if (root == null && p.GetComponent<MenuDeploy>() != null)
            root = p;


        if (stack.Count > 0)
        {
            var cur = stack.Peek();
            var es = EventSystem.current;
            cur.returnTarget = es != null ? es.currentSelectedGameObject : null;
            cur.Group.interactable = false;      // 親のボタンに移動しないようにする

            // 親の階層内にある子パネルは、親のGroupを無視させる
            if (p.transform.IsChildOf(cur.transform)) p.Group.ignoreParentGroups = true;
        }

        Push(p);
    }


    // MenuPanelのOnDisableから自動で呼ばれる
    public void Unregister(MenuPanel p)
    {
        if (!stack.Contains(p)) return;

        // pより上のパネルも含めて外す
        while (stack.Count > 0 && stack.Pop() != p) { }
        while (stack.Count > 0 && stack.Peek() == null) stack.Pop();

        if (stack.Count == 0)
        {
            Select(null);
            return;
        }

        var parent = stack.Peek();

        parent.Group.interactable = true;

        var target = parent.returnTarget;

        Select(IsUsable(target)
            ? target
            : FirstUsable(parent));
    }

    // 生成・初期化が完了した子画面の初期選択
    public void FocusPanel(MenuPanel panel)
    {
        Register(panel);

        if (panel != null &&
            stack.Count > 0 &&
            stack.Peek() == panel)
        {
            Select(FirstUsable(panel));
        }
    }


    // ボタンのOnClickから呼ぶ: 子パネルを開く(登録はOnEnableで自動)
    public void Open(MenuPanel child) => child.gameObject.SetActive(true);

    // 「戻る」ボタンのOnClickや、キャンセルボタンから呼ぶ
    public void Back()
    {
        if (stack.Count == 0) return;
        if (stack.Count == 1) { stack.Peek().onCancel?.Invoke(); return; }


        var top = stack.Peek();
        if (top.cancelButton != null) top.cancelButton.onClick.Invoke(); // 既存の閉じる処理に任せる
        else top.gameObject.SetActive(false);                            // OnDisableでスタックから外れる
    }

    void Push(MenuPanel p)
    {
        p.Group.interactable = true;
        stack.Push(p);
        Select(FirstUsable(p));
    }

    void Select(GameObject go)
    {
        last = go;

        var es = EventSystem.current;

        if (es != null &&
            !es.alreadySelecting &&
            es.currentSelectedGameObject != go)
        {
            es.SetSelectedGameObject(go);
        }
    }

    static bool IsUsable(GameObject go)
    {
        if (go == null) return false;

        var s = go.GetComponent<Selectable>();

        return s != null &&
               s.isActiveAndEnabled &&
               s.IsInteractable();
    }

    // セーブ画面では MenuPanel とボタンが別階層にある
    static GameObject FirstUsable(MenuPanel panel)
    {
        if (panel == null) return null;

        if (IsUsable(panel.firstSelected))
            return panel.firstSelected;

        Transform scope = panel.transform;

        if (panel.firstSelected != null)
        {
            while (scope.parent != null &&
                   !panel.firstSelected.transform.IsChildOf(scope))
            {
                scope = scope.parent;
            }
        }

        foreach (var s in scope.GetComponentsInChildren<Selectable>())
        {
            if (s != panel.cancelButton &&
                IsUsable(s.gameObject))
            {
                return s.gameObject;
            }
        }

        return panel.cancelButton != null &&
               IsUsable(panel.cancelButton.gameObject)
            ? panel.cancelButton.gameObject
            : null;
    }

    void Update()
    {
        if (cancelAction.WasPressedThisFrame())
            Back();
    }

    void LateUpdate()
    {
        // メニュー展開後に有効になるボタンを毎フレーム確認する
        if (stack.Count == 0 &&
            root != null &&
            root.isActiveAndEnabled)
        {
            Register(root);
        }

        var es = EventSystem.current;

        if (es == null || stack.Count == 0) return;

        if (Time.frameCount % 60 == 0)
            Debug.Log($"top={stack.Peek().name} stack={stack.Count} " +
            $"selected={(es.currentSelectedGameObject ? es.currentSelectedGameObject.name : "null")} " +
            $"usable={IsUsable(es.currentSelectedGameObject)} " +
            $"first={(FirstUsable(stack.Peek()) ? FirstUsable(stack.Peek()).name : "null")}");

        // 選択が外れた/操作不能になったら、直前のボタン→最初の有効ボタンの順で戻す
        var cur = es.currentSelectedGameObject;

        if (IsUsable(cur)) last = cur;
        else if (IsUsable(last)) Select(last);
        else Select(FirstUsable(stack.Peek()));
    }
}

