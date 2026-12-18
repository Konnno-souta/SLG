using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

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
            ? EventSystem.current.GetComponent<InputSystemUIInputModule>() : null;
        if (module != null)
        {
            // InputActionReferenceはアセット内のアクションにしか作れないため、
            // 実行時アセットを作ってバインディングをコピーする
            runtimeAsset = ScriptableObject.CreateInstance<InputActionAsset>();
            var map = runtimeAsset.AddActionMap("PadMenu");

            // moduleに渡すと有効化されて編集できなくなるため、先に全部作ってから渡す
            var submitAsset = CopyToMap(submitAction, map);
            var cancelAsset = CopyToMap(cancelAction, map);
            module.submit = InputActionReference.Create(submitAsset);
            module.cancel = InputActionReference.Create(cancelAsset);
        }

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
        if (stack.Count == 0) return;

        var parent = stack.Peek();
        parent.Group.interactable = true;
        var target = parent.returnTarget;
        Select(MenuPanel.IsUsable(target) ? target : parent.FirstInteractable());
    }

    // ボタンのOnClickから呼ぶ: 子パネルを開く(登録はOnEnableで自動)
    public void Open(MenuPanel child) => child.gameObject.SetActive(true);

    // 「戻る」ボタンのOnClickや、キャンセルボタンから呼ぶ
    public void Back()
    {
        if (stack.Count == 0) return;
        if (stack.Count == 1) { stack.Peek().onCancel.Invoke(); return; }

        var top = stack.Peek();
        if (top.cancelButton != null) top.cancelButton.onClick.Invoke(); // 既存の閉じる処理に任せる
        else top.gameObject.SetActive(false);                            // OnDisableでスタックから外れる
    }

    void Push(MenuPanel p)
    {
        p.Group.interactable = true;
        stack.Push(p);
        Select(p.FirstInteractable());
    }

    void Select(GameObject go)
    {
        last = go;
        if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(go);
    }

    static bool IsUsable(GameObject go) => MenuPanel.IsUsable(go);

    void Update()
    {
        var es = EventSystem.current;
        if (es == null || stack.Count == 0) return;

        if (Time.frameCount % 60 == 0)
            Debug.Log($"top={stack.Peek().name} stack={stack.Count} " +
            $"selected={(es.currentSelectedGameObject ? es.currentSelectedGameObject.name : "null")} " +
            $"usable={IsUsable(es.currentSelectedGameObject)} " +
            $"first={(stack.Peek().FirstInteractable() ? stack.Peek().FirstInteractable().name : "null")}");

        // 選択が外れた/操作不能になったら、直前のボタン→最初の有効ボタンの順で戻す
        var cur = es.currentSelectedGameObject;
        if (IsUsable(cur)) last = cur;
        else if (IsUsable(last)) es.SetSelectedGameObject(last);
        else es.SetSelectedGameObject(stack.Peek().FirstInteractable());

        if (cancelAction.WasPressedThisFrame())
            Back();
    }
}
