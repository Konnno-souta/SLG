using UnityEngine;
using UnityEngine.InputSystem;

namespace Twilight.Training
{
    // 決定・戻るは通常戦闘と同じGameInputの設定を使う。デバッグキーで表示を切り替えない。
    internal struct LessonInput
    {
        public bool ok, back, heldOptions, log, auto, neutral, buttonsNeutral;
        public Vector2Int direction;

        internal sealed class RepeatDirection
        {
            Vector2Int last;
            float nextTime;
            public bool TryStep(Vector2Int dir)
            {
                if(dir==Vector2Int.zero) { last=Vector2Int.zero; return false; }
                float now=Time.unscaledTime;
                if(dir==last && now<nextTime) return false;
                nextTime=now+(dir == last ? .18f : .30f);
                last=dir;
                return true;
            }
        }

        public static LessonInput Read()
        {
            var p = Gamepad.current;
            var k = Keyboard.current;
            // 通常の GridClickInput と同様に十字キーを優先する。
            // UIのActionが無効になっても、練習中の方向入力は直接読める。
            Vector2 v=Vector2.zero;
            const float deadZone=.55f;
            if (p != null)
            {
                v=p.dpad.ReadValue();
                if(v.sqrMagnitude<.01f) v=p.leftStick.ReadValue();
            }
            if(v.sqrMagnitude<deadZone*deadZone) v=GameInput.MoveValue;
            if(v.sqrMagnitude<deadZone*deadZone && k!=null)
            {
                int x=(k.dKey.isPressed||k.rightArrowKey.isPressed?1:0)-(k.aKey.isPressed||k.leftArrowKey.isPressed?1:0);
                int y=(k.wKey.isPressed||k.upArrowKey.isPressed?1:0)-(k.sKey.isPressed||k.downArrowKey.isPressed?1:0);
                v=new Vector2(x,y);
            }
            if(v.sqrMagnitude<deadZone*deadZone) v=Vector2.zero;
            var result = new LessonInput
            {
                ok = GameInput.SubmitPressed || (k != null && k.numpadEnterKey.wasPressedThisFrame),
                back = GameInput.CancelPressed,
                heldOptions = (p != null && p.startButton.isPressed) || (k != null && k.tabKey.isPressed),
                log = (p != null && p.buttonNorth.wasPressedThisFrame) || (k != null && k.lKey.wasPressedThisFrame),
                auto = (p != null && p.buttonWest.wasPressedThisFrame) || (k != null && k.xKey.wasPressedThisFrame),
                buttonsNeutral = !GameInput.SubmitAction.IsPressed() &&
                    !GameInput.CancelAction.IsPressed() &&
                    (p == null || !p.startButton.isPressed) &&
                    (k == null || (!k.numpadEnterKey.isPressed && !k.tabKey.isPressed))
            };
            result.neutral=result.buttonsNeutral && v==Vector2.zero;
            if (v != Vector2.zero)
                result.direction = Mathf.Abs(v.x) >= Mathf.Abs(v.y) ?
                    new Vector2Int(v.x > 0 ? 1 : -1, 0) : new Vector2Int(0, v.y > 0 ? 1 : -1);
            return result;
        }
    }
}
