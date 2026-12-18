using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;

[RequireComponent(typeof(InputSystemUIInputModule))]
public class GameInputUISetup : MonoBehaviour
{
    private void OnEnable()
    {
        var module =
            GetComponent<InputSystemUIInputModule>();

        module.move =
            InputActionReference.Create(GameInput.MoveAction);

        module.submit =
            InputActionReference.Create(GameInput.SubmitAction);

        module.cancel =
            InputActionReference.Create(GameInput.CancelAction);

        GameInput.MoveAction.Enable();
        GameInput.SubmitAction.Enable();
        GameInput.CancelAction.Enable();
    }
}