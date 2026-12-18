using UnityEngine;

/// <summary>
/// ユニットの手に、今のクラスの武器を持たせる。UnitBase のプレハブ(UnitView と同じオブジェクト)に付ける。
/// ・どの武器を持つかは WeaponSet(クラスの RangeType → 右手・左手の武器)で決まる
/// ・昼夜でクラスが変わったら自動で持ち替える。HP が 0 になったら武器も隠す
/// ・手のボーンは自動で探す(Humanoid / Haons SD の Prop_R・Prop_L / Mixamo など)。
///   見つからないモデル(今のカプセルなど)は、体の横の決まった位置に持たせる
/// ・持ち方の調整: プレイ中にヒエラルキーで武器を動かし、インスペクターの「今の持ち方を武器セットに保存」
/// ※このファイルは Editor フォルダに入れないこと。
/// </summary>
[DisallowMultipleComponent]
public sealed class UnitWeaponHolder : MonoBehaviour
{
    [Tooltip("クラスごとの武器の表")]
    [SerializeField] private WeaponSet weaponSet;

    [Header("手のボーン(空なら自動で探す)")]
    [SerializeField] private Transform rightHand;
    [SerializeField] private Transform leftHand;

    [Header("手のボーンが無いモデル(カプセルなど)で武器を置く位置")]
    [SerializeField] private Vector3 fallbackRight = new Vector3(0.6f, 0.9f, 0.15f);
    [SerializeField] private Vector3 fallbackLeft = new Vector3(-0.6f, 0.9f, 0.15f);

    [Tooltip("武器のコライダーを外す(マスのクリックを邪魔しないように)")]
    [SerializeField] private bool removeWeaponColliders = true;

    [Header("向き")]
    [Tooltip("マップ上で、いちばん近い相手のユニットの方を向く(武器もその向きになる)。\n" +
             "ユニットは向きを持たないので、これが無いと敵も味方も同じ向き(北)で武器を構えてしまう")]
    [SerializeField] private bool faceNearestOpponent = true;
    [Tooltip("振り向く速さ(度/秒)")]
    [SerializeField, Min(0f)] private float turnSpeed = 540f;

    [Tooltip("確認用: クラスが決まる前・エディタでのプレビューで持たせる種類(例: Braver)")]
    [SerializeField] private string previewRangeType = "Braver";

    private UnitView unit;
    private Transform rightSocket;   // 見つけた手のボーン(覚えておくだけ。保存はしない)
    private Transform leftSocket;
    private string currentKey;
    private bool hidden;
    private GameObject rightObj;
    private GameObject leftObj;
    private Vector3 faceDir;
    private float nextFaceCheck;

    // 戦場のユニット一覧(全員で共有。ときどき集め直す)
    private static UnitView[] allUnits = new UnitView[0];
    private static float allUnitsTime = -999f;

    public WeaponSet WeaponSet => weaponSet;
    public string CurrentRangeType => currentKey;
    public GameObject RightWeapon => rightObj;
    public GameObject LeftWeapon => leftObj;

    private void Awake()
    {
        unit = GetComponent<UnitView>();
    }

    private void Start()
    {
        Refresh(true);
    }

    private void LateUpdate()
    {
        if (faceNearestOpponent && Application.isPlaying) UpdateFacing();

        // クラス(昼夜)が変わったら持ち替える。文字列の比較だけなので軽い
        string key = ResolveKey();
        if (key != currentKey) Refresh(true);

        // 倒されたら隠す(BattleUnitDefeatVisual は後から付いた武器を知らないため)
        bool dead = unit != null && unit.State != null && unit.State.CombatStats != null &&
                    unit.State.CombatStats.CurrentHP <= 0;
        if (dead != hidden)
        {
            hidden = dead;
            SetVisible(rightObj, !dead);
            SetVisible(leftObj, !dead);
        }
    }

    // いちばん近い相手(別のチームで生きているユニット)の方へ、なめらかに振り向く
    private void UpdateFacing()
    {
        if (unit == null || unit.State == null) return;
        if (Time.time >= nextFaceCheck)
        {
            nextFaceCheck = Time.time + 0.25f;
            if (Time.time - allUnitsTime > 1f)
            {
                allUnits = FindObjectsByType<UnitView>(FindObjectsSortMode.None);
                allUnitsTime = Time.time;
            }
            UnitView best = null;
            float bestD = float.MaxValue;
            foreach (UnitView u in allUnits)
            {
                if (u == null || u == unit || u.State == null || !u.isActiveAndEnabled) continue;
                if (u.State.Team == unit.State.Team) continue;
                if (u.State.CombatStats != null && u.State.CombatStats.CurrentHP <= 0) continue;
                float d = (u.transform.position - transform.position).sqrMagnitude;
                if (d < bestD) { bestD = d; best = u; }
            }
            if (best != null)
            {
                Vector3 d = best.transform.position - transform.position;
                d.y = 0f;
                if (d.sqrMagnitude > 1e-4f) faceDir = d.normalized;
            }
            else if (faceDir == Vector3.zero)
            {
                faceDir = unit.State.Team == UnitTeam.Enemy ? Vector3.back : Vector3.forward;
            }
        }
        if (faceDir != Vector3.zero)
            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(faceDir, Vector3.up), turnSpeed * Time.deltaTime);
    }

    /// <summary>デバッグ用: 武器セットとプレビューの種類を変えて持ち直す(UnitView の無い仮のキャラで使う)。</summary>
    public void DebugSetup(WeaponSet set, string rangeType)
    {
        weaponSet = set;
        previewRangeType = rangeType;
        Refresh(true);
    }

    /// <summary>今のクラスの種類。戦闘の能力値がまだ無いときはプレビュー用の種類。</summary>
    private string ResolveKey()
    {
        UnitBattleStats stats = unit != null && unit.State != null ? unit.State.CombatStats : null;
        if (stats != null && stats.CurrentClass != null) return stats.RangeType ?? "";
        // ゲーム中のユニットは、クラスが決まるまで何も持たない。
        // エディタのプレビューと、UnitView の無いテスト用のモデルだけプレビューの種類を使う
        if (Application.isPlaying && unit != null) return "";
        return previewRangeType ?? "";
    }

    /// <summary>武器を付け直す。force=false なら種類が同じときは何もしない。</summary>
    public void Refresh(bool force)
    {
        string key = ResolveKey();
        if (!force && key == currentKey) return;
        currentKey = key;
        Clear();
        if (weaponSet == null) return;
        WeaponSet.Entry e = weaponSet.Find(key);
        if (e == null) return;
        rightObj = Attach(e.rightHand, true, false);
        leftObj = Attach(e.leftHand, false, false);
        if (hidden)
        {
            SetVisible(rightObj, false);
            SetVisible(leftObj, false);
        }
    }

    private void Clear()
    {
        Kill(rightObj, false);
        Kill(leftObj, false);
        rightObj = null;
        leftObj = null;
    }

    private static void Kill(GameObject go, bool immediate)
    {
        if (go == null) return;
        if (immediate || !Application.isPlaying) DestroyImmediate(go);
        else Object.Destroy(go);
    }

    private GameObject Attach(WeaponSet.Grip grip, bool right, bool preview)
    {
        if (grip == null || grip.prefab == null) return null;
        Transform socket = Socket(right);
        GameObject go = Instantiate(grip.prefab, socket);
        go.name = (right ? "Weapon_R_" : "Weapon_L_") + grip.prefab.name;
        go.transform.localPosition = grip.position;
        go.transform.localRotation = Quaternion.Euler(grip.rotation);
        go.transform.localScale = Vector3.one * (grip.scale <= 0f ? 1f : grip.scale);
        if (removeWeaponColliders)
            foreach (Collider c in go.GetComponentsInChildren<Collider>(true))
            {
                if (Application.isPlaying) Object.Destroy(c);
                else DestroyImmediate(c);
            }
        foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = gameObject.layer;
        if (preview)
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
                t.gameObject.hideFlags = HideFlags.DontSave;
        return go;
    }

    private static void SetVisible(GameObject go, bool visible)
    {
        if (go == null) return;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true)) r.enabled = visible;
    }

    // ---------------------------------------------------------------- 手のボーンを探す

    private static readonly string[] RightNames =
        { "Prop_R", "Hand_R", "mixamorig:RightHand", "RightHand", "Hand.R", "R_Hand", "hand_r", "Bip001 R Hand", "Right Hand" };
    private static readonly string[] LeftNames =
        { "Prop_L", "Hand_L", "mixamorig:LeftHand", "LeftHand", "Hand.L", "L_Hand", "hand_l", "Bip001 L Hand", "Left Hand" };

    /// <summary>武器を付ける場所(手のボーン。無ければ体の横に作る)。</summary>
    public Transform Socket(bool right)
    {
        Transform t = right ? rightHand : leftHand;      // 手で指定されていればそれ
        if (t != null) return t;
        t = right ? rightSocket : leftSocket;
        if (t != null) return t;

        // 1) Humanoid の手(Haons SD は手の下に Prop_R / Prop_L という武器用の骨がある)
        Animator anim = GetComponentInChildren<Animator>(true);
        if (anim != null && anim.isHuman)
        {
            Transform hand = anim.GetBoneTransform(right ? HumanBodyBones.RightHand : HumanBodyBones.LeftHand);
            if (hand != null)
            {
                Transform prop = FindByName(hand, right ? "Prop_R" : "Prop_L");
                t = prop != null ? prop : hand;
            }
        }
        // 2) よくある骨の名前
        if (t == null)
            foreach (string n in right ? RightNames : LeftNames)
            {
                t = FindByName(transform, n);
                if (t != null) break;
            }
        // 3) 見つからない: 体の横に置き場所を作る
        if (t == null)
        {
            string sn = right ? "WeaponSocket_R" : "WeaponSocket_L";
            t = transform.Find(sn);
            if (t == null)
            {
                t = new GameObject(sn).transform;
                t.SetParent(transform, false);
                t.localPosition = right ? fallbackRight : fallbackLeft;
                if (!Application.isPlaying) t.gameObject.hideFlags = HideFlags.DontSave;
            }
        }
        if (right) rightSocket = t; else leftSocket = t;
        return t;
    }

    private static Transform FindByName(Transform root, string name)
    {
        foreach (Transform c in root.GetComponentsInChildren<Transform>(true))
            if (string.Equals(c.name, name, System.StringComparison.OrdinalIgnoreCase)) return c;
        return null;
    }

#if UNITY_EDITOR
    // ---------------------------------------------------------------- エディタ用

    /// <summary>エディタ用: 今の武器の持ち方(位置・向き・大きさ)を WeaponSet に書き込む。</summary>
    public int EditorSaveGrips()
    {
        if (weaponSet == null) return 0;
        string key = string.IsNullOrEmpty(currentKey) ? ResolveKey() : currentKey;
        int saved = 0;
        for (int i = 0; i < 2; i++)
        {
            bool right = i == 0;
            GameObject obj = right ? rightObj : leftObj;
            if (obj == null) continue;
            Transform t = obj.transform;
            if (weaponSet.EditorSetGrip(key, right, t.localPosition, t.localEulerAngles, t.localScale.x)) saved++;
        }
        return saved;
    }

    /// <summary>エディタ用: 再生していなくても、プレビューの種類の武器を持たせて見る(シーンには保存されない)。</summary>
    public void EditorPreview(bool show)
    {
        if (unit == null) unit = GetComponent<UnitView>();
        EditorClearPreview();
        if (!show || weaponSet == null) return;
        currentKey = ResolveKey();
        WeaponSet.Entry e = weaponSet.Find(currentKey);
        if (e == null) return;
        rightObj = Attach(e.rightHand, true, true);
        leftObj = Attach(e.leftHand, false, true);
    }

    public void EditorClearPreview()
    {
        Kill(rightObj, true);
        Kill(leftObj, true);
        rightObj = null;
        leftObj = null;
        foreach (string sn in new[] { "WeaponSocket_R", "WeaponSocket_L" })
        {
            Transform s = transform.Find(sn);
            if (s != null && (s.gameObject.hideFlags & HideFlags.DontSave) != 0) DestroyImmediate(s.gameObject);
        }
        // ドメインの再読み込みなどで参照が切れたプレビューの武器も片付ける
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == null || t == transform) continue;
            if ((t.gameObject.hideFlags & HideFlags.DontSave) == 0) continue;
            if (t.name.StartsWith("Weapon_R_") || t.name.StartsWith("Weapon_L_")) DestroyImmediate(t.gameObject);
        }
        rightSocket = null;
        leftSocket = null;
    }

    public void EditorSetup(WeaponSet set)
    {
        weaponSet = set;
    }
#endif
}
