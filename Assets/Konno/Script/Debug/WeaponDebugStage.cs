using System.Collections.Generic;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// <summary>
/// デバッグ用: Konno のステージ(Resources/Stages)を読み込み、武器セットの全クラス分の「武器を持った仮のキャラ」を並べて、
/// 持ち方(位置・向き・大きさ)を画面のスライダーで調整する。
/// シーンの作り方: Tools > SLG > 武器のデバッグシーンを作る(Assets/Konno/Scene/WeaponDebug.unity ができる)
///
/// 操作
///   画面左の「武器のデバッグ」ウィンドウ: ステージの切り替え、クラス・手の選択、位置・向き・大きさのスライダー
///   「武器セットに保存」: エディタで再生中のみ。WeaponSet に書き込む(再生を止めても残る)
///   F1: ウィンドウの表示・非表示 / F5: スペクターモード(自由カメラ)
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
public sealed class WeaponDebugStage : MonoBehaviour
{
    [Tooltip("武器の表")]
    [SerializeField] private WeaponSet weaponSet;

    [Tooltip("最初に読み込むステージ(Resources/Stages のプレハブ名。空なら読み込まない)")]
    [SerializeField] private string stageName = "3D10";

    [Tooltip("仮のキャラのモデル。空ならカプセル。Haons SD などを入れると手のボーンに持たせて確認できる")]
    [SerializeField] private GameObject modelPrefab;

    [Tooltip("仮のキャラの大きさ(倍率)")]
    [SerializeField] private float modelScale = 1f;

    [Tooltip("1人目を置くマス")]
    [SerializeField] private Vector2Int startCell = new Vector2Int(4, 4);

    [Tooltip("キャラどうしの間隔(マス)")]
    [SerializeField] private int spacing = 2;

    [Tooltip("1マスの大きさ(m)")]
    [SerializeField] private float cellSize = 1f;

    [Tooltip("床の高さ(m)")]
    [SerializeField] private float floorY = 0f;

    // ---------------------------------------------------------------- 状態
    private GameObject stage;
    private readonly List<UnitWeaponHolder> dummies = new List<UnitWeaponHolder>();
    private string[] stageNames = new string[0];
    private int stageIndex;
    private int entryIndex;
    private bool rightHand = true;
    private bool spin;
    private bool showUi = true;
    private Vector3 pos, rot;
    private float scale = 1f;
    private Rect window = new Rect(10, 10, 360, 560);
    private Vector2 scroll;
    private string message = "";

    private void Start()
    {
        var list = new List<string>();
        foreach (GameObject g in Resources.LoadAll<GameObject>("Stages")) list.Add(g.name);
        list.Sort();
        stageNames = list.ToArray();
        stageIndex = Mathf.Max(0, list.IndexOf(stageName));
        if (!string.IsNullOrEmpty(stageName)) LoadStage(stageName);
        SpawnDummies();
        LoadGrip();
        AimCamera();
    }

    private void Update()
    {
#if ENABLE_INPUT_SYSTEM
        if (Keyboard.current != null && Keyboard.current.f1Key.wasPressedThisFrame) showUi = !showUi;
#else
        if (Input.GetKeyDown(KeyCode.F1)) showUi = !showUi;
#endif
        if (spin)
            foreach (UnitWeaponHolder d in dummies)
                if (d != null) d.transform.Rotate(0f, 45f * Time.deltaTime, 0f, Space.World);
    }

    // ---------------------------------------------------------------- ステージ・キャラ

    private void LoadStage(string name)
    {
        if (stage != null) Destroy(stage);
        GameObject prefab = Resources.Load<GameObject>("Stages/" + name);
        if (prefab == null)
        {
            message = $"ステージ {name} が Resources/Stages にありません";
            return;
        }
        stage = Instantiate(prefab, Vector3.zero, Quaternion.identity);
        stage.name = name;
        stageName = name;
    }

    private void SpawnDummies()
    {
        foreach (UnitWeaponHolder d in dummies)
            if (d != null) Destroy(d.gameObject);
        dummies.Clear();
        if (weaponSet == null)
        {
            message = "WeaponSet が入っていません";
            return;
        }
        int i = 0;
        foreach (WeaponSet.Entry e in weaponSet.Entries)
        {
            if (e == null) continue;
            Vector3 p = new Vector3((startCell.x + i * spacing + 0.5f) * cellSize, floorY, (startCell.y + 0.5f) * cellSize);
            GameObject root = new GameObject("Dummy_" + e.rangeType);
            root.transform.SetPositionAndRotation(p, Quaternion.Euler(0f, 180f, 0f));   // 手前(カメラ側)を向く
            if (modelPrefab != null)
            {
                GameObject m = Instantiate(modelPrefab, root.transform);
                m.transform.localPosition = Vector3.zero;
                m.transform.localRotation = Quaternion.identity;
                m.transform.localScale = Vector3.one * modelScale;
            }
            else
            {
                GameObject cap = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Destroy(cap.GetComponent<Collider>());
                cap.transform.SetParent(root.transform, false);
                cap.transform.localPosition = new Vector3(0f, 0.85f * modelScale, 0f);
                cap.transform.localScale = Vector3.one * 0.85f * modelScale;
            }
            UnitWeaponHolder h = root.AddComponent<UnitWeaponHolder>();
            h.DebugSetup(weaponSet, e.rangeType);
            dummies.Add(h);
            i++;
        }
    }

    private void AimCamera()
    {
        Camera cam = Camera.main;
        if (cam == null || dummies.Count == 0) return;
        Vector3 a = dummies[0].transform.position, b = dummies[dummies.Count - 1].transform.position;
        Vector3 c = (a + b) * 0.5f + Vector3.up * 1f;
        float w = Vector3.Distance(a, b) + 3f;
        cam.transform.position = c + new Vector3(0f, w * 0.35f, -w * 0.75f);
        cam.transform.LookAt(c);
    }

    // ---------------------------------------------------------------- 持ち方

    private WeaponSet.Entry Current =>
        weaponSet != null && entryIndex >= 0 && entryIndex < weaponSet.Entries.Count ? weaponSet.Entries[entryIndex] : null;

    private WeaponSet.Grip CurrentGrip => Current == null ? null : (rightHand ? Current.rightHand : Current.leftHand);

    // 武器セットの値をスライダーに読み込む
    private void LoadGrip()
    {
        WeaponSet.Grip g = CurrentGrip;
        if (g == null) return;
        pos = g.position;
        rot = g.rotation;
        scale = g.scale <= 0f ? 1f : g.scale;
    }

    // スライダーの値を、同じクラスの仮のキャラ全員の武器にすぐ反映する(保存はしない)
    private void ApplyLive()
    {
        WeaponSet.Entry e = Current;
        if (e == null) return;
        foreach (UnitWeaponHolder d in dummies)
        {
            if (d == null || d.CurrentRangeType != e.rangeType) continue;
            GameObject w = rightHand ? d.RightWeapon : d.LeftWeapon;
            if (w == null) continue;
            w.transform.localPosition = pos;
            w.transform.localRotation = Quaternion.Euler(rot);
            w.transform.localScale = Vector3.one * scale;
        }
    }

    // ---------------------------------------------------------------- 画面

    private void OnGUI()
    {
        DrawLabels();
        if (!showUi) return;
        window = GUILayout.Window(73021, window, DrawWindow, "武器のデバッグ (F1で隠す)");
    }

    private void DrawLabels()
    {
        Camera cam = Camera.main;
        if (cam == null || weaponSet == null) return;
        foreach (UnitWeaponHolder d in dummies)
        {
            if (d == null) continue;
            Vector3 sp = cam.WorldToScreenPoint(d.transform.position + Vector3.up * 2.1f * modelScale);
            if (sp.z <= 0f) continue;
            WeaponSet.Entry e = weaponSet.Find(d.CurrentRangeType);
            string label = e != null && !string.IsNullOrEmpty(e.memo) ? e.memo : d.CurrentRangeType;
            Vector2 size = GUI.skin.box.CalcSize(new GUIContent(label));
            GUI.Box(new Rect(sp.x - size.x * 0.5f, Screen.height - sp.y - size.y, size.x, size.y), label);
        }
    }

    private void DrawWindow(int id)
    {
        scroll = GUILayout.BeginScrollView(scroll);

        // ステージ
        GUILayout.Label("ステージ");
        if (stageNames.Length > 0)
        {
            int ni = GUILayout.SelectionGrid(stageIndex, stageNames, 4);
            if (ni != stageIndex)
            {
                stageIndex = ni;
                LoadStage(stageNames[ni]);
            }
        }
        else GUILayout.Label("(Resources/Stages にステージがありません)");

        GUILayout.Space(6);
        if (weaponSet == null)
        {
            GUILayout.Label("WeaponSet が入っていません");
            GUILayout.EndScrollView();
            GUI.DragWindow();
            return;
        }

        // クラス・手
        GUILayout.Label("クラスの種類");
        var names = new List<string>();
        foreach (WeaponSet.Entry e in weaponSet.Entries) names.Add(e?.rangeType ?? "");
        int ei = GUILayout.SelectionGrid(entryIndex, names.ToArray(), 2);
        bool rh = GUILayout.Toolbar(rightHand ? 0 : 1, new[] { "右手", "左手" }) == 0;
        if (ei != entryIndex || rh != rightHand)
        {
            entryIndex = ei;
            rightHand = rh;
            LoadGrip();
        }
        WeaponSet.Entry cur = Current;
        WeaponSet.Grip grip = CurrentGrip;
        if (cur != null && !string.IsNullOrEmpty(cur.memo)) GUILayout.Label(cur.memo);

        if (grip == null || grip.prefab == null)
        {
            GUILayout.Label("この手には武器がありません(WeaponSet で武器を入れてください)");
        }
        else
        {
            GUILayout.Label($"武器: {grip.prefab.name}");
            Vector3 p0 = pos, r0 = rot;
            float s0 = scale;
            GUILayout.Label("位置(m)");
            pos.x = Slider("X", pos.x, -0.6f, 0.6f);
            pos.y = Slider("Y", pos.y, -0.6f, 0.6f);
            pos.z = Slider("Z", pos.z, -0.6f, 0.6f);
            GUILayout.Label("向き(度)");
            rot.x = Slider("X", Wrap(rot.x), -180f, 180f);
            rot.y = Slider("Y", Wrap(rot.y), -180f, 180f);
            rot.z = Slider("Z", Wrap(rot.z), -180f, 180f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("X+90")) rot.x = Wrap(rot.x + 90f);
            if (GUILayout.Button("Y+90")) rot.y = Wrap(rot.y + 90f);
            if (GUILayout.Button("Z+90")) rot.z = Wrap(rot.z + 90f);
            GUILayout.EndHorizontal();
            GUILayout.Label("大きさ(倍率)");
            scale = Slider("", scale, 0.01f, Mathf.Max(3f, scale * 2f));
            if (pos != p0 || rot != r0 || !Mathf.Approximately(scale, s0)) ApplyLive();

            GUILayout.Space(6);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("元に戻す"))
            {
                LoadGrip();
                ApplyLive();
                message = "武器セットの値に戻しました";
            }
#if UNITY_EDITOR
            if (GUILayout.Button("武器セットに保存"))
            {
                weaponSet.EditorSetGrip(cur.rangeType, rightHand, pos, rot, scale);
                UnityEditor.AssetDatabase.SaveAssets();
                message = $"保存しました: {cur.rangeType} {(rightHand ? "右手" : "左手")}";
            }
#else
            GUILayout.Label("(保存はエディタでのみ)");
#endif
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(6);
        GUILayout.Label("攻撃の動き(戦闘で攻撃したときの武器の動き)");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("このクラスで攻撃")) TestAttack(cur != null ? cur.rangeType : null);
        if (GUILayout.Button("全員で攻撃")) TestAttack(null);
        GUILayout.EndHorizontal();
        if (grip != null && grip.prefab != null)
            GUILayout.Label($"動き: {WeaponAttackMotion.Resolve(grip, grip.prefab.name)}(WeaponSet の motion で変更)");

        GUILayout.Space(6);
        spin = GUILayout.Toggle(spin, "キャラを回して全方向から見る");
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("向きを正面に戻す"))
            foreach (UnitWeaponHolder d in dummies)
                if (d != null) d.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
        if (GUILayout.Button("カメラを戻す")) AimCamera();
        GUILayout.EndHorizontal();
        if (GUILayout.Button("キャラを置き直す(武器セットを読み直す)"))
        {
            SpawnDummies();
            LoadGrip();
        }

        if (!string.IsNullOrEmpty(message)) GUILayout.Label(message);
        GUILayout.Label("F5: 自由カメラ(スペクターモード)");
        GUILayout.EndScrollView();
        GUI.DragWindow();
    }

    // 仮のキャラの前(2m先)に相手がいるつもりで、攻撃の動きを出す
    private void TestAttack(string rangeType)
    {
        foreach (UnitWeaponHolder d in dummies)
        {
            if (d == null) continue;
            if (rangeType != null && d.CurrentRangeType != rangeType) continue;
            WeaponSet.Entry e = weaponSet != null ? weaponSet.Find(d.CurrentRangeType) : null;
            bool ranged = e != null && (WeaponAttackMotion.Resolve(e.leftHand, "") == WeaponSet.Motion.Bow && e.leftHand.prefab != null ||
                                        WeaponAttackMotion.Resolve(e.rightHand, "") == WeaponSet.Motion.Bow && e.rightHand.prefab != null);
            WeaponAttackMotion.Play(d, d.transform, d.transform.position + d.transform.forward * 2f, 0.25f, ranged);
        }
    }

    private static float Slider(string label, float v, float min, float max)
    {
        GUILayout.BeginHorizontal();
        if (!string.IsNullOrEmpty(label)) GUILayout.Label(label, GUILayout.Width(16));
        v = GUILayout.HorizontalSlider(v, min, max, GUILayout.Width(220));
        string t = GUILayout.TextField(v.ToString("0.###"), GUILayout.Width(60));
        if (float.TryParse(t, out float parsed)) v = parsed;
        GUILayout.EndHorizontal();
        return v;
    }

    private static float Wrap(float a)
    {
        a %= 360f;
        if (a > 180f) a -= 360f;
        if (a < -180f) a += 360f;
        return a;
    }

#if UNITY_EDITOR
    /// <summary>エディタ用: シーンを作るときに設定する。</summary>
    public void EditorSetup(WeaponSet set, string stage)
    {
        weaponSet = set;
        stageName = stage;
    }
#endif
}
