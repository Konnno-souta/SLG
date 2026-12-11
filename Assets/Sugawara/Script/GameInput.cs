using UnityEngine;
using UnityEngine.InputSystem;

// ゲーム全体のキーコンフィグ（ボタンの割り当て）
//
// ・どのボタンで何をするかは、このファイルの Setup() の中だけで決めている
//   → 割り当てを変えたいときは、Setup() の AddBinding の行を書き換えるだけでよい
// ・ほかのスクリプトからは、ボタンの名前ではなく「何をしたいか」で調べる
//     例）if (GameInput.SubmitPressed) { ... }     // 決定が押された
//         if (GameInput.CancelPressed) { ... }     // キャンセルが押された
// ・どのシーンからでも使える（シーンに置く必要はない）
//
// ┌────────────┬──────────────────────┬─────────────────────┐
// │ 操作       │ コントローラー       │ キーボード          │
// ├────────────┼──────────────────────┼─────────────────────┤
// │ 移動・選択 │ 左スティック・十字キー│ WASD・矢印キー      │
// │ 決定       │ B                    │ Enter・Space        │
// │ キャンセル │ A                    │ Esc・Backspace      │
// │ 行動範囲   │ Y                    │ R                   │
// │ 設定・会話スキップ │ メニュー（≡）│ Tab                 │
// │ マップ左回転│ LB                  │ Q                   │
// │ マップ右回転│ RB                  │ E                   │
// └────────────┴──────────────────────┴─────────────────────┘
// ※ Unity の Gamepad では、Xbox の A = buttonSouth、B = buttonEast、Y = buttonNorth、X = buttonWest
public static class GameInput
{
    static InputActionAsset asset;
    static InputAction move, submit, cancel, menu, rotateLeft, rotateRight, showRange, togglePanel;

    // ---- キーコンフィグ（割り当てを変えるときはここ） ----
    static void Setup(InputActionMap map)
    {
        // 移動・マス選択（左スティック・十字キー / WASD・矢印キー）
        move = map.AddAction("Move", InputActionType.Value, expectedControlLayout: "Vector2");
        move.AddBinding("<Gamepad>/leftStick");
        move.AddBinding("<Gamepad>/dpad");
        move.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/w").With("Down", "<Keyboard>/s")
            .With("Left", "<Keyboard>/a").With("Right", "<Keyboard>/d");
        move.AddCompositeBinding("2DVector")
            .With("Up", "<Keyboard>/upArrow").With("Down", "<Keyboard>/downArrow")
            .With("Left", "<Keyboard>/leftArrow").With("Right", "<Keyboard>/rightArrow");

        // 決定（B）
        submit = map.AddAction("Submit", InputActionType.Button);
        submit.AddBinding("<Gamepad>/buttonEast");
        submit.AddBinding("<Keyboard>/enter");
        submit.AddBinding("<Keyboard>/space");

        // キャンセル（A）
        cancel = map.AddAction("Cancel", InputActionType.Button);
        cancel.AddBinding("<Gamepad>/buttonSouth");
        cancel.AddBinding("<Keyboard>/escape");
        cancel.AddBinding("<Keyboard>/backspace");

        // 設定・会話スキップ（メニューボタン）
        menu = map.AddAction("Menu", InputActionType.Button);
        menu.AddBinding("<Gamepad>/start");
        menu.AddBinding("<Keyboard>/tab");

        // マップ左回転（LB）・右回転（RB）
        rotateLeft = map.AddAction("RotateLeft", InputActionType.Button);
        rotateLeft.AddBinding("<Gamepad>/leftShoulder");
        rotateLeft.AddBinding("<Keyboard>/q");

        rotateRight = map.AddAction("RotateRight", InputActionType.Button);
        rotateRight.AddBinding("<Gamepad>/rightShoulder");
        rotateRight.AddBinding("<Keyboard>/e");

        // 行動範囲表示（Y）
        showRange = map.AddAction("ShowRange", InputActionType.Button);
        showRange.AddBinding("<Gamepad>/buttonNorth");
        showRange.AddBinding("<Keyboard>/r");

        // メニューパネルの開閉（キーボードの P。コントローラーは「決定」で開く）
        togglePanel = map.AddAction("TogglePanel", InputActionType.Button);
        togglePanel.AddBinding("<Keyboard>/p");
    }

    // ---- ほかのスクリプトから使う ----

    public static bool SubmitPressed      => Get(ref submit).WasPressedThisFrame();
    public static bool CancelPressed      => Get(ref cancel).WasPressedThisFrame();
    public static bool MenuPressed        => Get(ref menu).WasPressedThisFrame();
    public static bool RotateLeftPressed  => Get(ref rotateLeft).WasPressedThisFrame();
    public static bool RotateRightPressed => Get(ref rotateRight).WasPressedThisFrame();
    public static bool ShowRangePressed   => Get(ref showRange).WasPressedThisFrame();
    public static bool ShowRangeHeld      => Get(ref showRange).IsPressed();
    public static bool TogglePanelPressed => Get(ref togglePanel).WasPressedThisFrame();

    // 今の移動入力（スティックの傾き。-1〜1）
    public static Vector2 MoveValue => Get(ref move).ReadValue<Vector2>();

    // UI（ボタンのカーソル移動・決定・キャンセル）に渡すための Action
    public static InputAction MoveAction   => Get(ref move);
    public static InputAction SubmitAction => Get(ref submit);
    public static InputAction CancelAction => Get(ref cancel);
    public static InputActionAsset Asset { get { Init(); return asset; } }

    // 移動を「押した瞬間」だけ取る（スティックを倒しっぱなしでも1回だけ）
    // 倒す向きを変えたときは、もう一度反応する
    static int moveFrame = -1;
    static Vector2 movePressedThisFrame;
    static int lastSector = -1;
    const float MoveThreshold = 0.5f;

    public static bool MovePressed(out Vector2 dir)
    {
        if (Time.frameCount != moveFrame)
        {
            moveFrame = Time.frameCount;
            Vector2 v = MoveValue;

            int sector = -1;
            if (v.magnitude >= MoveThreshold)
            {
                // 8方向のどこに倒しているか
                float angle = Mathf.Atan2(v.y, v.x) * Mathf.Rad2Deg;
                sector = Mathf.RoundToInt(angle / 45f);
                if (sector < 0) sector += 8;
                sector %= 8;
            }

            movePressedThisFrame = (sector >= 0 && sector != lastSector) ? v.normalized : Vector2.zero;
            lastSector = sector;
        }

        dir = movePressedThisFrame;
        return dir != Vector2.zero;
    }

    // ---- 準備 ----

    static InputAction Get(ref InputAction action)
    {
        Init();
        return action;
    }

    static void Init()
    {
        if (asset != null) return;

        asset = ScriptableObject.CreateInstance<InputActionAsset>();
        asset.name = "GameControls";
        InputActionMap map = asset.AddActionMap("Game");
        Setup(map);
        asset.Enable();
    }

    // エディタで再生し直したときに作り直す（Domain Reload オフでも正しく動くように）
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetOnPlay()
    {
        if (asset != null) Object.Destroy(asset);
        asset = null;
        moveFrame = -1;
        lastSector = -1;
    }
}
