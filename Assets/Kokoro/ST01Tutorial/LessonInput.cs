using UnityEngine;
using UnityEngine.InputSystem;

namespace Twilight.Training
{
    // 通常戦闘と同じ南ボタンが決定。デバッグキーで表示を切り替えない。
    internal struct LessonInput
    {
        public bool ok, back, heldOptions, log, auto, neutral;
        public Vector2Int direction;

        public static LessonInput Read()
        {
            var p = Gamepad.current;
            var k = Keyboard.current;
            var v = GameInput.MoveValue;
            if (v.sqrMagnitude < .25f) v = Vector2.zero;
            var result = new LessonInput
            {
                ok = GameInput.SubmitPressed || (k != null && k.numpadEnterKey.wasPressedThisFrame),
                back = GameInput.CancelPressed,
                heldOptions = (p != null && p.startButton.isPressed) || (k != null && k.tabKey.isPressed),
                log = (p != null && p.buttonNorth.wasPressedThisFrame) || (k != null && k.lKey.wasPressedThisFrame),
                auto = (p != null && p.buttonWest.wasPressedThisFrame) || (k != null && k.xKey.wasPressedThisFrame),
                neutral = v == Vector2.zero && !GameInput.SubmitAction.IsPressed() &&
                    !GameInput.CancelAction.IsPressed() &&
                    (p == null || !p.startButton.isPressed) &&
                    (k == null || (!k.numpadEnterKey.isPressed && !k.tabKey.isPressed))
            };
            if (v != Vector2.zero)
                result.direction = Mathf.Abs(v.x) >= Mathf.Abs(v.y) ?
                    new Vector2Int(v.x > 0 ? 1 : -1, 0) : new Vector2Int(0, v.y > 0 ? 1 : -1);
            return result;
        }
    }
}
