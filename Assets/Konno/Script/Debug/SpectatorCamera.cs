using System.Text;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// デバッグ用スペクターモード(マイクラのスペクターのように、壁も床もすり抜けて自由に飛べるカメラ)。
///
/// ・F5 で ON/OFF(ゲームパッドは View/Select ボタン)。
/// ・エディタで再生すると自動で使えるようになる(どのシーンでも。シーンやほかの人のスクリプトは変更しない)。
///   使わないときは メニュー Tools > SLG > スペクターモード(F5)を自動で使う のチェックを外す。
///   開発ビルド(Development Build)でも自動で使える。通常のビルドでは出てこない。
/// ・シーンに手で置いてもよい(そのときは自動のものは作られない)。
///
/// 操作
///   移動      : WASD / 左スティック
///   上昇・下降: Space・Shift / RT・LT(ゲームパッド)
///   視点      : 右クリックしながらマウス / 右スティック
///   速さ      : マウスホイール(Ctrl を押している間は速く)
///   T         : 時間を止める・動かす(Time.timeScale)
///   R         : ゲームのカメラの位置に戻る
///   H         : 画面の説明の表示・非表示
///   画面中央の物の名前とマスの座標を表示する(何がどこにあるか調べる用)
///
/// ゲームのカメラはそのまま動き続け、その上にスペクター用のカメラを重ねて表示する。
/// OFF にするとスペクター用のカメラは消え、元の画面に戻る(時間を止めていたら元に戻す)。
/// ゲーム側のキー入力(WASD など)は止めないので、気になるときは T で時間を止めて使う。
/// </summary>
[DefaultExecutionOrder(10000)]
public sealed class SpectatorCamera : MonoBehaviour
{
    /// <summary>スペクターモード中のカメラ(OFF のときは null)。壁の透過などが参照する。</summary>
    public static Camera ActiveCamera { get; private set; }

    [Header("操作")]
#if ENABLE_INPUT_SYSTEM
    [SerializeField] private Key toggleKey = Key.F5;
#else
    [SerializeField] private KeyCode toggleKey = KeyCode.F5;
#endif
    [Tooltip("移動の速さ(m/秒)。ホイールで変えられる")]
    [SerializeField] private float moveSpeed = 8f;
    [Tooltip("Ctrl を押している間の速さの倍率")]
    [SerializeField] private float fastMultiplier = 3f;
    [Tooltip("マウスの感度(度/ピクセル)")]
    [SerializeField] private float mouseSensitivity = 0.15f;
    [Tooltip("右スティックの感度(度/秒)")]
    [SerializeField] private float stickLookSpeed = 140f;
    [Tooltip("動き出し・止まるときのなめらかさ(大きいほどキビキビ)")]
    [SerializeField] private float smoothing = 12f;

    [Header("表示")]
    [Tooltip("視野角。0 ならゲームのカメラと同じ")]
    [SerializeField] private float fieldOfView = 0f;
    [Tooltip("画面中央の物とマス座標を表示する")]
    [SerializeField] private bool showProbe = true;
    [Tooltip("マス座標の計算に使う1マスの大きさ")]
    [SerializeField] private float cellSize = 1f;
    [Tooltip("マス座標の原点(盤面の左手前の角のワールド座標)")]
    [SerializeField] private Vector3 gridOrigin = Vector3.zero;
    [Tooltip("スペクター中はゲームのカメラの描画を止める(軽くなるが、Camera.main を使う処理が動かなくなることがある)")]
    [SerializeField] private bool disableGameCamera = false;

    private Camera specCam;
    private Camera gameCam;
    private bool gameCamWasEnabled;
    private float yaw, pitch;
    private Vector3 velocity;
    private bool timeStopped;
    private float savedTimeScale = 1f;
    private bool showHelp = true;
    private string probeText = "";
    private GUIStyle style;

    // ------------------------------------------------------------ 自動で用意する

#if UNITY_EDITOR
    private const string PrefKey = "SLG_SpectatorAuto";
    [UnityEditor.MenuItem("Tools/SLG/スペクターモード(F5)を自動で使う")]
    private static void ToggleAuto()
    {
        bool on = !UnityEditor.EditorPrefs.GetBool(PrefKey, true);
        UnityEditor.EditorPrefs.SetBool(PrefKey, on);
        Debug.Log(on ? "スペクターモード: 再生中に F5 で使えます。" : "スペクターモード: 自動では用意しません。");
    }
    [UnityEditor.MenuItem("Tools/SLG/スペクターモード(F5)を自動で使う", true)]
    private static bool ToggleAutoValidate()
    {
        UnityEditor.Menu.SetChecked("Tools/SLG/スペクターモード(F5)を自動で使う", UnityEditor.EditorPrefs.GetBool(PrefKey, true));
        return true;
    }
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
#if UNITY_EDITOR
        if (!UnityEditor.EditorPrefs.GetBool(PrefKey, true)) return;
#else
        if (!Debug.isDebugBuild) return;
#endif
        if (FindAnyObjectByType<SpectatorCamera>() != null) return;
        GameObject go = new GameObject("[SpectatorCamera]");
        DontDestroyOnLoad(go);
        go.AddComponent<SpectatorCamera>();
    }

    // ------------------------------------------------------------ ON / OFF

    public bool IsActive => specCam != null;

    public void SetActive(bool on)
    {
        if (on == IsActive) return;
        if (on) Begin(); else End();
    }

    private void Begin()
    {
        gameCam = Camera.main;
        if (gameCam == null) gameCam = FindAnyObjectByType<Camera>();

        GameObject go = new GameObject("SpectatorView");
        go.transform.SetParent(transform, false);
        specCam = go.AddComponent<Camera>();
        if (gameCam != null)
        {
            specCam.CopyFrom(gameCam);
            go.transform.SetPositionAndRotation(gameCam.transform.position, gameCam.transform.rotation);
            specCam.depth = gameCam.depth + 50f;
            specCam.targetTexture = null;
        }
        else
        {
            go.transform.SetPositionAndRotation(new Vector3(0f, 10f, -10f), Quaternion.Euler(45f, 0f, 0f));
            specCam.depth = 100f;
        }
        specCam.rect = new Rect(0f, 0f, 1f, 1f);
        if (fieldOfView > 0f) specCam.fieldOfView = fieldOfView;
        specCam.nearClipPlane = 0.05f;
        specCam.farClipPlane = Mathf.Max(specCam.farClipPlane, 500f);
        CopyUrpSettings(gameCam, specCam);

        Vector3 e = go.transform.rotation.eulerAngles;
        yaw = e.y;
        pitch = e.x > 180f ? e.x - 360f : e.x;
        velocity = Vector3.zero;

        if (disableGameCamera && gameCam != null)
        {
            gameCamWasEnabled = gameCam.enabled;
            gameCam.enabled = false;
        }
        ActiveCamera = specCam;
    }

    private void End()
    {
        if (timeStopped) ToggleTime();
        if (disableGameCamera && gameCam != null) gameCam.enabled = gameCamWasEnabled;
        if (specCam != null) Destroy(specCam.gameObject);
        specCam = null;
        ActiveCamera = null;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void OnDisable()
    {
        if (IsActive) End();
    }

    // URP のカメラ設定(ポストプロセスなど)もそろえる。URP が無いときは何もしない
    private static void CopyUrpSettings(Camera from, Camera to)
    {
        if (from == null) return;
        System.Type t = System.Type.GetType(
            "UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
        if (t == null) return;
        Component src = from.GetComponent(t);
        if (src == null) return;
        Component dst = to.GetComponent(t);
        if (dst == null) dst = to.gameObject.AddComponent(t);
        foreach (string name in new[] { "renderPostProcessing", "antialiasing", "renderShadows" })
        {
            var prop = t.GetProperty(name);
            if (prop != null && prop.CanRead && prop.CanWrite) prop.SetValue(dst, prop.GetValue(src));
        }
        // スペクター用はいつも Base カメラにする(ゲームのカメラがオーバーレイでも単独で映るように)
        var typeProp = t.GetProperty("renderType");
        if (typeProp != null && typeProp.CanWrite)
            typeProp.SetValue(dst, System.Enum.ToObject(typeProp.PropertyType, 0));
    }

    // ------------------------------------------------------------ 入力

    private struct Frame
    {
        public bool toggle, resetPos, timeToggle, helpToggle, look, fast;
        public Vector2 move, lookDelta;
        public float upDown, scroll;
    }

    private Frame ReadInput()
    {
        Frame f = new Frame();
#if ENABLE_INPUT_SYSTEM
        Keyboard kb = Keyboard.current;
        Mouse ms = Mouse.current;
        Gamepad gp = Gamepad.current;
        if (kb != null)
        {
            f.toggle = kb[toggleKey].wasPressedThisFrame;
            f.resetPos = kb[Key.R].wasPressedThisFrame;
            f.timeToggle = kb[Key.T].wasPressedThisFrame;
            f.helpToggle = kb[Key.H].wasPressedThisFrame;
            f.fast = kb[Key.LeftCtrl].isPressed || kb[Key.RightCtrl].isPressed;
            float x = (kb[Key.D].isPressed ? 1f : 0f) - (kb[Key.A].isPressed ? 1f : 0f);
            float y = (kb[Key.W].isPressed ? 1f : 0f) - (kb[Key.S].isPressed ? 1f : 0f);
            f.move = new Vector2(x, y);
            f.upDown = (kb[Key.Space].isPressed ? 1f : 0f) - (kb[Key.LeftShift].isPressed ? 1f : 0f);
        }
        if (ms != null)
        {
            f.look = ms.rightButton.isPressed;
            if (f.look) f.lookDelta = ms.delta.ReadValue() * mouseSensitivity;
            f.scroll = ms.scroll.ReadValue().y / 120f;
        }
        if (gp != null)
        {
            f.toggle |= gp.selectButton.wasPressedThisFrame;
            if (IsActive)
            {
                Vector2 ls = gp.leftStick.ReadValue();
                if (ls.sqrMagnitude > f.move.sqrMagnitude) f.move = ls;
                Vector2 rs = gp.rightStick.ReadValue();
                if (rs.sqrMagnitude > 0.01f) f.lookDelta += rs * stickLookSpeed * Time.unscaledDeltaTime;
                float ud = gp.rightTrigger.ReadValue() - gp.leftTrigger.ReadValue();
                if (Mathf.Abs(ud) > Mathf.Abs(f.upDown)) f.upDown = ud;
                f.fast |= gp.leftStickButton.isPressed;
            }
        }
#else
        f.toggle = Input.GetKeyDown(toggleKey);
        f.resetPos = Input.GetKeyDown(KeyCode.R);
        f.timeToggle = Input.GetKeyDown(KeyCode.T);
        f.helpToggle = Input.GetKeyDown(KeyCode.H);
        f.fast = Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
        f.move = new Vector2(
            (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f),
            (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f));
        f.upDown = (Input.GetKey(KeyCode.Space) ? 1f : 0f) - (Input.GetKey(KeyCode.LeftShift) ? 1f : 0f);
        f.look = Input.GetMouseButton(1);
        if (f.look) f.lookDelta = new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f * mouseSensitivity;
        f.scroll = Input.mouseScrollDelta.y;
#endif
        return f;
    }

    // ------------------------------------------------------------ 更新

    private void Update()
    {
        Frame f = ReadInput();
        if (f.toggle) SetActive(!IsActive);
        if (!IsActive) return;

        if (f.helpToggle) showHelp = !showHelp;
        if (f.timeToggle) ToggleTime();
        if (f.resetPos && gameCam != null)
        {
            specCam.transform.SetPositionAndRotation(gameCam.transform.position, gameCam.transform.rotation);
            Vector3 e = gameCam.transform.rotation.eulerAngles;
            yaw = e.y;
            pitch = e.x > 180f ? e.x - 360f : e.x;
            velocity = Vector3.zero;
        }

        // 視点(右クリック中はカーソルを隠して固定)
        Cursor.lockState = f.look ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !f.look;
        yaw += f.lookDelta.x;
        pitch = Mathf.Clamp(pitch - f.lookDelta.y, -89f, 89f);
        Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);

        // 速さ(ホイール)
        if (Mathf.Abs(f.scroll) > 0.01f)
            moveSpeed = Mathf.Clamp(moveSpeed * Mathf.Pow(1.15f, f.scroll), 0.5f, 200f);

        // 移動: 前後左右は見ている向き(上下を向いていてもその方向へ)、上下はワールドの上下
        Vector3 wish = rot * new Vector3(f.move.x, 0f, f.move.y) + Vector3.up * f.upDown;
        if (wish.sqrMagnitude > 1f) wish.Normalize();
        float speed = moveSpeed * (f.fast ? fastMultiplier : 1f);
        float dt = Time.unscaledDeltaTime;
        velocity = Vector3.Lerp(velocity, wish * speed, 1f - Mathf.Exp(-smoothing * dt));

        Transform t = specCam.transform;
        t.SetPositionAndRotation(t.position + velocity * dt, rot);

        if (showProbe) UpdateProbe();
    }

    private void ToggleTime()
    {
        if (!timeStopped)
        {
            savedTimeScale = Time.timeScale;
            Time.timeScale = 0f;
            timeStopped = true;
        }
        else
        {
            Time.timeScale = savedTimeScale <= 0f ? 1f : savedTimeScale;
            timeStopped = false;
        }
    }

    // 画面中央にある物の名前・親・マス座標
    private void UpdateProbe()
    {
        Ray ray = specCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        Vector3 point;
        string hitName;
        if (Physics.Raycast(ray, out RaycastHit hit, 500f, ~0, QueryTriggerInteraction.Collide))
        {
            point = hit.point;
            Transform h = hit.collider.transform;
            hitName = h.parent != null ? $"{h.name}  (親: {h.parent.name})" : h.name;
        }
        else
        {
            // 当たり判定が無い物は、床の高さ(y=0)の平面で位置だけ出す
            Plane ground = new Plane(Vector3.up, new Vector3(0f, gridOrigin.y, 0f));
            if (!ground.Raycast(ray, out float d)) { probeText = "(何もない)"; return; }
            point = ray.GetPoint(d);
            hitName = "(当たり判定なし・床の高さ)";
        }
        Vector3 local = point - gridOrigin;
        float cs = Mathf.Max(0.01f, cellSize);
        int cx = Mathf.FloorToInt(local.x / cs), cz = Mathf.FloorToInt(local.z / cs);
        probeText = $"{hitName}\n位置 ({point.x:0.00}, {point.y:0.00}, {point.z:0.00})  マス ({cx}, {cz})  距離 {Vector3.Distance(ray.origin, point):0.0}m";
    }

    // ------------------------------------------------------------ 画面表示

    private void OnGUI()
    {
        if (!IsActive) return;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = 14, richText = true };
            style.normal.textColor = Color.white;
        }

        // 画面中央の目印
        float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;
        GUI.color = new Color(1f, 1f, 1f, 0.8f);
        GUI.DrawTexture(new Rect(cx - 8f, cy - 1f, 16f, 2f), Texture2D.whiteTexture);
        GUI.DrawTexture(new Rect(cx - 1f, cy - 8f, 2f, 16f), Texture2D.whiteTexture);
        GUI.color = Color.white;

        var sb = new StringBuilder();
        sb.Append($"<b>スペクターモード</b>  ({toggleKey} で終了)");
        if (timeStopped) sb.Append("   <color=#ffcc44><b>時間停止中</b></color>");
        sb.Append($"\n速さ {moveSpeed:0.0} m/秒   位置 {specCam.transform.position:F1}");
        if (showHelp)
        {
            sb.Append("\nWASD 移動 / Space 上昇 / Shift 下降 / 右クリック+マウス 視点");
            sb.Append("\nホイール 速さ / Ctrl 速く / T 時間停止 / R ゲームのカメラへ戻る / H 説明を隠す");
            sb.Append("\nパッド: 左スティック 移動 / 右スティック 視点 / RT・LT 上下 / View で終了");
        }
        if (showProbe && probeText.Length > 0) sb.Append("\n<color=#9fe0ff>中央: ").Append(probeText).Append("</color>");

        string text = sb.ToString();
        Vector2 size = style.CalcSize(new GUIContent(text));
        Rect r = new Rect(Screen.width - size.x - 24f, 12f, size.x + 12f, size.y + 8f);
        GUI.color = new Color(0f, 0f, 0f, 0.55f);
        GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(r.x + 6f, r.y + 4f, r.width, r.height), text, style);
    }
}
