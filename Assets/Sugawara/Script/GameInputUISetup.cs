using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

// UI（ボタンのカーソル移動・決定・キャンセル）を、GameInput のキーコンフィグに合わせる
// 各シーンの EventSystem に付ける（InputSystemUIInputModule と同じオブジェクト）
//
// これを付けないと、UI は Unity 標準の割り当て（A = 決定、B = キャンセル）のままになる
[RequireComponent(typeof(InputSystemUIInputModule))]
public class GameInputUISetup : MonoBehaviour
{
    void Awake()
    {
        var module = GetComponent<InputSystemUIInputModule>();
        module.move   = InputActionReference.Create(GameInput.MoveAction);
        module.submit = InputActionReference.Create(GameInput.SubmitAction);
        module.cancel = InputActionReference.Create(GameInput.CancelAction);
    }
}
