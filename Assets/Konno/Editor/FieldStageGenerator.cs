#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 市街地(3D11)・平原(3D12)・森(3D13)のステージを作るエディタ拡張。
/// メニュー: Tools > Field Stage Generator
/// ・地面: 市街地=石畳(石畳タイルを真上から撮った画像を敷く)/ 平原・森=Terrain
/// ・盤面の外側に飾り(家・柵・木箱・樽・樫の木・苔岩・下草)を置く。盤面の中には置かない
/// ・マップチップセット(CSVの 1=通行不可 2=障害物)を作り、シーンの StageTileMapApplier に登録
/// ・「プレハブとして保存」で Assets/Resources/Stages/{名前}.prefab
/// 先に Tools > SLG > Meshyモデルを一括でプレハブにする を実行しておくこと。
/// このファイルは「Editor」フォルダに置くこと。
/// </summary>
public sealed class FieldStageGenerator : EditorWindow
{
	private enum FieldType { Town, Plain, Forest }

	private static readonly string[] TypeLabels = { "市街地(3D11)", "平原(3D12)", "森(3D13)" };
	private static readonly string[] TypeRootNames = { "3D11", "3D12", "3D13" };

	[SerializeField] private FieldType type = FieldType.Town;
	[SerializeField] private string rootName = "3D11";
	private int saveTarget = 0;

	[SerializeField] private int gridWidth = 20;
	[SerializeField] private int gridHeight = 30;
	[SerializeField] private float cellSize = 1f;
	[SerializeField] private int marginCells = 12;
	[SerializeField] private float groundY = -0.03f;

	// モデル(「自動で探す」で入る)
	[SerializeField] private GameObject pathTile;
	[SerializeField] private GameObject boulder;
	[SerializeField] private GameObject cottage;
	[SerializeField] private GameObject fence;
	[SerializeField] private GameObject crate;
	[SerializeField] private GameObject barrel;
	[SerializeField] private GameObject oak;
	[SerializeField] private GameObject stoneWallChip;
	[SerializeField] private GameObject pillar;
	[SerializeField] private Material torchFlameMaterial;
	[SerializeField] private List<GameObject> houseModels = new List<GameObject>();
	[SerializeField] private GameObject lantern;
	[SerializeField] private float houseMaxHeightCells = 6.5f;
	[SerializeField] private float lanternYaw = 0f;
	[Tooltip("通り・路地・門の前の街灯の高さ(m)")]
	[SerializeField] private float lanternHeight = 2.6f;
	[Tooltip("盤面のふちに並べる街灯の高さ(m)")]
	[SerializeField] private float edgeLanternHeight = 2.3f;
	[Tooltip("街灯を地面から浮かせる・沈める量(m)。台座を埋めたいときはマイナス")]
	[SerializeField] private float lanternYOffset = 0f;
	[Tooltip("オン: 街灯を高くするとき、ランプの大きさはそのままで柱だけを伸ばす(家との大きさのつり合いが崩れない)。オフ: 街灯全体を拡大する")]
	[SerializeField] private bool lanternStretchPole = true;
	[Tooltip("ランプ部分の大きさの基準(この高さのときのモデルの大きさを保つ。m)")]
	[SerializeField] private float lanternBaseHeight = 2.6f;
	[Tooltip("街灯そのものの大きさ(倍率)。ランプも柱も同じ割合で大きくなる。家などの大きさには関係しない")]
	[SerializeField] private float lanternSize = 1f;

	// 小物の大きさ・細かい調整(種類ごと)
	[System.Serializable]
	public class PropTune
	{
		[Tooltip("大きさの倍率")] public float size = 1f;
		[Tooltip("高さ(m)。0 = 大きさの倍率のまま(縦横比を保つ)")] public float height = 0f;
		[Tooltip("上下の位置(m)。地面に埋めたいときはマイナス")] public float yOffset = 0f;
		[Tooltip("大きさのばらつき(0〜0.5)。0.2 なら ±20%")] [Range(0f, 0.5f)] public float sizeJitter = 0f;
		[Tooltip("量(0〜1)。0.5 なら約半分を隠す")] [Range(0f, 1f)] public float amount = 1f;
		[Tooltip("道に近づける(+)・離す(-)距離(m)。市街地だけ")] public float roadOffset = 0f;
		[Tooltip("向きを回す(度)")] public float yawOffset = 0f;
	}
	[SerializeField] private PropTune crateTune = new PropTune();
	[SerializeField] private PropTune barrelTune = new PropTune();
	[SerializeField] private PropTune fenceTune = new PropTune();
	[SerializeField] private PropTune rockTune = new PropTune();
	[SerializeField] private PropTune plantTune = new PropTune();
	[Tooltip("盤面の中の荷物の山(CSVの1)の大きさの倍率。「マップチップセットを作って…」で反映")]
	[SerializeField] private float cargoStackSize = 1f;
	[SerializeField] private PropTune treeTune = new PropTune();
	[SerializeField] private PropTune forestPropTune = new PropTune();
	private readonly bool[] tuneFold = new bool[7];

	// 街灯の数
	public enum LampSides { 両側, 左だけ, 右だけ, 左右交互 }
	[Tooltip("通りの街灯の間隔(マス)。大きいほど少ない")]
	[SerializeField] private float streetLampSpacing = 6f;
	[Tooltip("通りの街灯を置き始める位置(手前の端から何マス)")]
	[SerializeField] private float streetLampStart = 2f;
	[Tooltip("通りの街灯をどちら側に置くか")]
	[SerializeField] private LampSides streetLampSides = LampSides.両側;
	public enum LampAlign { 家と家の間, 等間隔 }
	[Tooltip("家と家の間=家の継ぎ目の前に立てる(戸口や窓の前に来ない)。等間隔=間隔どおりに並べる")]
	[SerializeField] private LampAlign streetLampAlign = LampAlign.家と家の間;
	[Tooltip("柵・木箱・樽と重なるときは少しずらす(ずらしても重なるなら置かない)")]
	[SerializeField] private bool lampAvoidProps = true;
	[Tooltip("路地裏の街灯の量(0=置かない 1=今まで通り)")]
	[SerializeField, Range(0f, 1f)] private float alleyLampAmount = 1f;
	[Tooltip("城門の前に街灯を2本置く")]
	[SerializeField] private bool gateLamps = true;
	[Tooltip("柱のどこで伸ばすか(下から何割の高さ)。ランプや腕木にかかるときは下げる")]
	[SerializeField, Range(0.1f, 0.9f)] private float lanternPoleCut = 0.4f;

	// 市街地の家並み
	[Tooltip("オン: 盤面=通り、左右に家と小物(奥・手前は道が続く) / オフ: 盤面の四方を家で囲む")]
	[SerializeField] private bool streetLayout = true;
	[SerializeField] private float houseMinCells = 5f;
	[SerializeField] private float houseMaxCells = 6.5f;
	[SerializeField] private int houseRowCount = 1;
	[SerializeField] private float sideZoneCells = 1.6f;
	[SerializeField] private float houseGapCells = 0.3f;
	[SerializeField, Range(0f, 0.6f)] private float alleyRate = 0.08f;
	[Tooltip("オン: 家の列を「盤面の外の広さ」の端まで何列も並べる(列の間は路地裏)")]
	[SerializeField] private bool fillToEdge = true;
	[SerializeField] private float backAlleyCells = 1.8f;
	[Tooltip("通りと家並みを、盤面の奥へ何マス伸ばすか(奥行き感)")]
	[SerializeField] private float streetNorthCells = 40f;
	[Tooltip("通りと家並みを、盤面の手前へ何マス伸ばすか")]
	[SerializeField] private float streetSouthCells = 12f;
	[Tooltip("通りの奥の突き当たりに、町の城壁と閉じた城門を立てる(奥が抜けて見えないように)")]
	[SerializeField] private bool streetEndWall = true;
	[Tooltip("通りの手前(カメラの後ろ側)の突き当たりにも立てる")]
	[SerializeField] private bool streetEndWallSouth = false;
	[SerializeField] private float endWallHeight = 9f;
	[SerializeField] private float endGateWidthCells = 4f;
	[Tooltip("城門に使うモデル。空なら Celestial_Gate → CastleDoubleDoor の順に探す")]
	[SerializeField] private GameObject endGatePrefab;
	[Tooltip("オン: 城門の高さを城壁の高さで決め、幅はモデルの縦横比から決める(飾りの多い門が歪まない)。オフ: 「城門の幅」に合わせる")]
	[SerializeField] private bool endGateKeepAspect = true;
	[Tooltip("城門の高さ(城壁の高さに対する割合)")]
	[SerializeField, Range(0.3f, 1f)] private float endGateHeightRatio = 0.8f;
	[Tooltip("城門の表裏を入れ替える(飾りの面が壁の外を向いてしまうとき)")]
	[SerializeField] private bool endGateFaceFlip = false;
	[Tooltip("城門を町側へ出す量(m)。マイナスで壁の奥へ")]
	[SerializeField] private float endGateForward = 0f;
	[Tooltip("いちばん外側に暗い地面を広く敷く(灰色の背景が見えないように)")]
	[SerializeField] private bool farGround = true;
	[SerializeField] private Color farGroundTint = new Color(0.74f, 0.7f, 0.64f);

	// 軽量化
	[Tooltip("画面上で小さく見える物(遠くの家や小物)を描かない(LOD Group)")]
	[SerializeField] private bool cullSmallObjects = true;
	[SerializeField, Range(0.002f, 0.1f)] private float cullScreenSize = 0.012f;
	[Tooltip("盤面からこのマス数より遠い物は影を落とさない")]
	[SerializeField] private float shadowRangeCells = 8f;
	[Tooltip("同じモデルをまとめて描く(GPU インスタンシング)")]
	[SerializeField] private bool gpuInstancing = true;
	[Tooltip("カメラの描画距離を、もやで完全に見えなくなる距離までにする")]
	[SerializeField] private bool limitCameraFar = true;

	// もや(StageAtmosphere)
	[SerializeField] private bool addAtmosphere = true;
	[SerializeField] private Color fogColor = new Color(0.74f, 0.7f, 0.64f);
	[SerializeField] private float fogStart = 30f;
	[SerializeField] private float fogEnd = 85f;
	[SerializeField] private float houseFrontYaw = 0f;
	[SerializeField] private bool streetLamps = true;

	// 市街地の外周(CSVの1のうち、盤面のいちばん外側のマス)
	[Tooltip("オン: 盤面のふち(CSVの外周の1)には何も置かない。オフ: 土台+柵と街灯を並べる")]
	[SerializeField] private bool hideTownEdge = true;
	[Tooltip("オン: 盤面の中のCSVの1を、木箱と樽を積んだ荷物の山にする(オフ: 石垣と2×2の家)")]
	[SerializeField] private bool townCargoStacks = true;
	[SerializeField] private float edgeCurbHeight = 0.45f;
	[SerializeField] private int edgePostEvery = 5;
	[SerializeField] private List<GameObject> undergrowth = new List<GameObject>();

	// 平原・森で使うモデルを、種類ごとに細かく決める(空なら上の「樫の木」「下草」を使う)
	[System.Serializable]
	public class NatureItem
	{
		public GameObject prefab;
		[Tooltip("出やすさ(ほかの物との割合)")] public float weight = 1f;
		[Tooltip("大きさの倍率(最小〜最大の間でばらつく)")] public float sizeMin = 1f;
		public float sizeMax = 1f;
		[Tooltip("高さの倍率(木のみ。1=モデルの縦横比のまま)")] public float heightMul = 1f;
		[Tooltip("森で使う")] public bool forest = true;
		[Tooltip("平原で使う")] public bool plain = true;
		public NatureItem() { }
		public NatureItem(GameObject p, float w, float mn, float mx, bool f = true, bool pl = true)
		{ prefab = p; weight = w; sizeMin = mn; sizeMax = mx; forest = f; plain = pl; }
	}
	[Tooltip("木の種類ごとの設定。空なら「樫の木」だけを使う")]
	[SerializeField] private List<NatureItem> treeItems = new List<NatureItem>();
	[Tooltip("下草(草・花・茂みなど)の種類ごとの設定。空なら「下草」の一覧を使う")]
	[SerializeField] private List<NatureItem> plantItems = new List<NatureItem>();
	[Tooltip("森の小物(切り株・丸太・枝・キノコなど)の種類ごとの設定")]
	[SerializeField] private List<NatureItem> forestPropItems = new List<NatureItem>();
	[Tooltip("下草の量(倍率)")]
	[SerializeField, Range(0f, 3f)] private float plantAmount = 1f;
	[Tooltip("森の小物の量(倍率)")]
	[SerializeField, Range(0f, 3f)] private float forestPropAmount = 1f;
	[Tooltip("木の大きさの倍率(下の「木の大きさ」全体にかかる)")]
	[SerializeField] private float treeSizeMul = 1f;
	[Tooltip("平原・森: カメラと盤面の間にある木を、ゲーム中に自動で半透明にする")]
	[SerializeField] private bool seeThroughTrees = true;
	[Tooltip("森: 盤面の左右に、木・岩・小物を置かない帯を広げる(マス)。下草は置く")]
	[SerializeField] private float forestSideClearCells = 1f;
	[Tooltip("平原: 盤面の左右に、木・岩・小物を置かない帯を広げる(マス)。下草は置く")]
	[SerializeField] private float plainSideClearCells = 0f;
	[Tooltip("市街地: カメラが盤面の外に出たら、カメラと盤面の間にある家・街灯を、ゲーム中に半透明にする")]
	[SerializeField] private bool seeThroughHouses = true;

	// Terrain(平原・森)
	[SerializeField] private TerrainLayer grassLayer;
	[SerializeField] private TerrainLayer grassLightLayer;
	[SerializeField] private TerrainLayer soilLayer;
	[SerializeField] private float hillHeight = 2.5f;
	[Tooltip("オン: 盤面のふち(CSVの外周の1)には木や岩を置かない(通れないのはCSVどおり)")]
	[SerializeField] private bool hideNatureEdge = true;

	// 下草の色(Terrain Sample の下草は専用シェーダーで色を付けるため、そのままだと白く見える)
	[Tooltip("下草のマテリアルを、緑色を掛けたURPのマテリアルに差し替える(パックのファイルは変更しない)")]
	[SerializeField] private bool fixPlantColor = true;
	[SerializeField] private Color plantColor = new Color(0.42f, 0.6f, 0.24f);
	[Tooltip("下草の色のばらつき(株ごとに少し明るさを変える)")]
	[SerializeField, Range(0f, 0.4f)] private float plantColorVariation = 0.15f;

	// 木の大きさ(平原・森)。「マス」は Cell Size 単位
	[Tooltip("盤面の外に置く木の横幅(マス)の範囲")]
	[SerializeField] private float treeSizeMin = 1.8f;
	[SerializeField] private float treeSizeMax = 3.2f;
	[Tooltip("盤面の外の木の高さ = 横幅 × この倍率(範囲)")]
	[SerializeField] private float treeHeightRatioMin = 1.15f;
	[SerializeField] private float treeHeightRatioMax = 1.45f;
	[Tooltip("盤面の外の木の本数(倍率)")]
	[SerializeField, Range(0f, 3f)] private float treeAmount = 1f;
	[Tooltip("盤面の手前(カメラ側)の木の大きさ(倍率)。盤面に近いほどこの大きさになる")]
	[SerializeField, Range(0.1f, 1f)] private float southTreeScale = 0.4f;
	[Tooltip("手前の木を小さくする範囲(盤面の手前から何マスまで)。これより遠いと元の大きさ")]
	[SerializeField] private float southTreeRangeCells = 10f;
	[Tooltip("マップチップの木(森=CSVの1 / 平原=CSVの2)の横幅と高さ(マス)")]
	[SerializeField] private float chipTreeSize = 1.6f;
	[SerializeField] private float chipTreeHeight = 2.4f;
	[Tooltip("マップチップの木の大きさのばらつき(0.15 なら ±15%)")]
	[SerializeField, Range(0f, 0.5f)] private float chipTreeJitter = 0.15f;
	[Tooltip("森: CSVの1が2×2で固まっている所の大木の横幅と高さ(マス)")]
	[SerializeField] private float bigTreeSize = 2.8f;
	[SerializeField] private float bigTreeHeight = 3.8f;

	// 市街地の地面
	[SerializeField] private bool bakePathTexture = true;
	[SerializeField] private Color outerGroundTint = new Color(0.78f, 0.76f, 0.73f);

	// 飾り
	[SerializeField, Range(0f, 3f)] private float decorDensity = 1f;
	[SerializeField] private bool keepSouthOpen = true;
	[SerializeField] private bool removeColliders = true;
	[SerializeField] private int seed = 1;

	[SerializeField] private string outputFolder = "Assets/Konno/FieldStages";
	[SerializeField] private string chipFolder = "Assets/Konno/MapChips";

	private Vector2 scroll;
	private System.Random rng;
	private readonly List<Vector3> placed = new List<Vector3>();

	[MenuItem("Tools/Field Stage Generator")]
	private static void Open() => GetWindow<FieldStageGenerator>("Field Stage Generator");

	// ================================================================ GUI

	private void OnGUI()
	{
		SerializedObject so = new SerializedObject(this);
		so.Update();
		// スクロールはスコープで囲む(途中でエラーが起きても枠が閉じ、EndLayoutGroup エラーにならない)
		using var scrollScope = new EditorGUILayout.ScrollViewScope(scroll);
		scroll = scrollScope.scrollPosition;

		EditorGUI.BeginChangeCheck();
		int t = GUILayout.Toolbar((int)type, TypeLabels);
		if (EditorGUI.EndChangeCheck())
		{
			type = (FieldType)t;
			rootName = TypeRootNames[t];
			AutoFind();
			ApplyTypeDefaults();
			so.Update();
		}

		Header("ステージ");
		Prop(so, "rootName", "プレハブ名(CSVの3D_Name)");
		saveTarget = EditorGUILayout.Popup(new GUIContent("保存先", "共通(ベース)=3D11.prefab など / 7など=3D12_Stage7.prefab(ステージ別)"), saveTarget, StageVariantSave.Targets);
		Prop(so, "gridWidth", "Width(マス)");
		Prop(so, "gridHeight", "Height(マス)");
		Prop(so, "cellSize", "Cell Size");
		Prop(so, "marginCells", "盤面の外の広さ(マス)");
		Prop(so, "groundY", "地面の高さ(m)");

		Header("モデル(Meshyの小物プレハブ)");
		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("Meshyモデルをプレハブにする(初回)"))
			{
				RunAndExit(() =>
				{
					MeshyPropSetup.BuildAllInPropsFolder();
					sizeCache.Clear();
					AutoFind();
				});
			}
			if (GUILayout.Button("モデル・地面の素材を自動で探す")) { AutoFind(); so.Update(); }
		}
		string missing = MissingModels();
		if (missing.Length > 0)
			EditorGUILayout.HelpBox(
				$"見つからないモデル: {missing}\n" +
				$"FBXを {MeshyPropSetup.PropsFolder} に入れて、左のボタンでプレハブにしてください。",
				MessageType.Warning);
		if (type == FieldType.Town)
		{
			Prop(so, "pathTile", "石畳タイル");
			Prop(so, "cottage", "家(CSVの2×2に置く家)");
			Prop(so, "houseModels", "家並みの家(ランダムに混ぜる)");
			Prop(so, "lantern", "街灯(Old_Town_Lantern)");
			Prop(so, "fence", "柵");
			Prop(so, "crate", "木箱");
			Prop(so, "barrel", "樽");
			Prop(so, "stoneWallChip", "石壁チップ(CSVの1。城のCastle_Wall)");
			Prop(so, "pillar", "柱(外周と街灯。Pillar_A)");
			Prop(so, "torchFlameMaterial", "松明の炎のマテリアル(任意)");

			Header("家並み(盤面の外)");
			Prop(so, "streetLayout", "盤面を通りにする(家は左右だけ)");
			Prop(so, "houseMinCells", "家の大きさ 最小(マス)");
			Prop(so, "houseMaxCells", "家の大きさ 最大(マス)");
			if (GUILayout.Button("今シーンにある家の大きさを読み込む"))
				RunAndExit(ReadHouseSizeFromScene);
			Prop(so, "fillToEdge", "家を外側の端まで何列も並べる(列の間は路地裏)");
			Prop(so, "houseRowCount", "家の列数(上がオフのとき)");
			Prop(so, "backAlleyCells", "路地裏の幅(マス)");
			Prop(so, "streetNorthCells", "通りを奥へ伸ばす長さ(マス)");
			Prop(so, "streetSouthCells", "通りを手前へ伸ばす長さ(マス)");
			Prop(so, "streetEndWall", "通りの奥に城壁と城門(突き当たり)");
			Prop(so, "streetEndWallSouth", "通りの手前にも城壁と城門");
			Prop(so, "endWallHeight", "城壁の高さ(m)");
			Prop(so, "endGatePrefab", "城門のモデル(空=Celestial_Gate)");
			Prop(so, "endGateKeepAspect", "城門の縦横比を保つ(高さで決める)");
			if (endGateKeepAspect) Prop(so, "endGateHeightRatio", "  城門の高さ(城壁に対する割合)");
			else Prop(so, "endGateWidthCells", "城門の幅(マス)");
			Prop(so, "endGateFaceFlip", "城門の表裏を入れ替える");
			Prop(so, "endGateForward", "城門を町側へ出す(m)");
			if (GUILayout.Button("城壁と城門だけ作り直す(家などはそのまま)"))
				RunAndExit(RebuildEndWallsOnly);
			Prop(so, "farGround", "いちばん外側に地面(もやの色)");
			Prop(so, "farGroundTint", "いちばん外側の地面の色");

			Header("もや(はりぼて感を減らす)");
			Prop(so, "addAtmosphere", "ステージにもやを付ける(StageAtmosphere)");
			Prop(so, "fogColor", "もやの色");
			Prop(so, "fogStart", "もやが始まる距離(m)");
			Prop(so, "fogEnd", "完全にもやになる距離(m)");
			Prop(so, "sideZoneCells", "盤面と家の間(小物を置く軒先)の幅(マス)");
			Prop(so, "houseGapCells", "家と家の間隔(マス)");
			Prop(so, "alleyRate", "路地(すき間)の出やすさ");
			Prop(so, "houseMaxHeightCells", "家の高さの上限(マス。細長い家が高くなりすぎないように)");
			Prop(so, "houseFrontYaw", "家の向きの補正(度。正面が通りを向かないとき 90/180/270)");
			Prop(so, "lanternYaw", "街灯の向きの補正(度)");
			Prop(so, "lanternSize", "街灯の大きさ(倍率)");
			Prop(so, "lanternHeight", "街灯の高さ(m)");
			Prop(so, "edgeLanternHeight", "盤面のふちの街灯の高さ(m)");
			Prop(so, "lanternYOffset", "街灯の上下の位置(m)");
			Prop(so, "lanternStretchPole", "高くするときは柱だけ伸ばす");
			if (lanternStretchPole)
			{
				Prop(so, "lanternBaseHeight", "  ランプの大きさの基準(m)");
				Prop(so, "lanternPoleCut", "  柱を伸ばす位置(下から何割)");
			}
			if (GUILayout.Button("街灯だけ作り直す(家・小物・地面はそのまま)"))
				RunAndExit(RebuildLampsOnly);
			EditorGUILayout.HelpBox("街灯の大きさ・高さを変えたら、このボタンで街灯だけを置き直せます。「生成」をやり直さないので、家などは一切変わりません。", MessageType.None);
			Prop(so, "streetLamps", "通りに街灯(松明の柱)");
			if (streetLamps)
			{
				Prop(so, "streetLampSpacing", "  通りの街灯の間隔(マス。大きいほど少ない)");
				Prop(so, "streetLampStart", "  置き始める位置(手前から何マス)");
				Prop(so, "streetLampSides", "  置く側");
				Prop(so, "streetLampAlign", "  並べ方");
				Prop(so, "lampAvoidProps", "  柵・木箱・樽と重ならないようにする");
				Prop(so, "alleyLampAmount", "  路地裏の街灯の量");
			}
			Prop(so, "gateLamps", "城門の前に街灯");
			if (streetLamps || gateLamps)
				EditorGUILayout.HelpBox("数を変えたら「街灯だけ作り直す」で反映できます(家などはそのまま)。路地裏の街灯は、減らすのはこのボタンで、増やすのは「生成」で反映されます。", MessageType.None);

			Header("外周(盤面のふちの壁)とCSVの1");
			Prop(so, "hideTownEdge", "盤面のふちには何も置かない");
			Prop(so, "townCargoStacks", "盤面の中の1は荷物の山にする(家にしない)");
			Prop(so, "edgeCurbHeight", "石の土台の高さ(m)");
			Prop(so, "edgePostEvery", "柱を置く間隔(マス)");
			Prop(so, "outerGroundTint", "盤面の外の地面の色");
			Prop(so, "bakePathTexture", "石畳は真上から撮った画像で敷く(軽い)");
			Prop(so, "seeThroughHouses", "カメラが外に出たら手前の家を半透明にする(ゲーム中)");
			if (GUILayout.Button("今シーンにあるステージに、家を半透明にする機能を付ける"))
				RunAndExit(AddSeeThroughToScene);
		}
		else
		{
			Prop(so, "oak", "樫の木");
			Prop(so, "boulder", "苔岩");
			Prop(so, "fence", "柵(平原のみ)");
			Prop(so, "undergrowth", "下草(TerrainSampleの茂み・シダなど)");
			if (GUILayout.Button("Ultimate Nature を使う(木・草・花・茂み・森の小物を自動で設定)"))
			{
				Undo.RecordObject(this, "Ultimate Nature を設定");
				SetupUltimateNature();
				so.Update();
			}
			EditorGUILayout.HelpBox("下の一覧で、種類ごとに 出やすさ・大きさ・森/平原のどちらで使うか を決められます。生成した後は「小物の大きさ・細かい調整」の 木・森の小物 でも調整できます。", MessageType.None);
			Prop(so, "treeItems", "木の種類ごとの設定");
			Prop(so, "plantItems", "下草の種類ごとの設定");
			Prop(so, "forestPropItems", "森の小物の種類ごとの設定");
			Prop(so, "treeSizeMul", "木の大きさの倍率(全体)");
			Prop(so, "plantAmount", "下草の量");
			Prop(so, "forestPropAmount", "森の小物の量");
			Prop(so, "seeThroughTrees", "カメラと盤面の間の木を半透明にする(ゲーム中)");
			if (type == FieldType.Forest) Prop(so, "forestSideClearCells", "盤面の左右の空き(マス。木を離す)");
			else Prop(so, "plainSideClearCells", "盤面の左右の空き(マス。木を離す)");
			if (GUILayout.Button("今シーンにあるステージに、木を半透明にする機能を付ける"))
				RunAndExit(AddSeeThroughToScene);
			Prop(so, "fixPlantColor", "下草を緑色にする(白く見えるとき)");
			Prop(so, "plantColor", "下草の色");
			Prop(so, "plantColorVariation", "下草の色のばらつき");
			Prop(so, "grassLayer", "草のレイヤー");
			Prop(so, "grassLightLayer", "明るい草のレイヤー");
			Prop(so, "soilLayer", "土のレイヤー");
			Prop(so, "hillHeight", "外側の丘の高さ(m)");
			Prop(so, "hideNatureEdge", "盤面のふち(CSVの外周)には木や岩を置かない");

			Header("木の大きさ");
			Prop(so, "treeSizeMin", "盤面の外の木 横幅 最小(マス)");
			Prop(so, "treeSizeMax", "盤面の外の木 横幅 最大(マス)");
			Prop(so, "treeHeightRatioMin", "盤面の外の木 高さ倍率 最小(横幅×)");
			Prop(so, "treeHeightRatioMax", "盤面の外の木 高さ倍率 最大(横幅×)");
			Prop(so, "treeAmount", "盤面の外の木の本数(倍率)");
			Prop(so, "southTreeScale", "手前(カメラ側)の木の大きさ(倍率)");
			Prop(so, "southTreeRangeCells", "手前の木を小さくする範囲(マス)");
			Prop(so, "chipTreeSize", type == FieldType.Forest ? "CSVの1の木 横幅(マス)" : "CSVの2の木 横幅(マス)");
			Prop(so, "chipTreeHeight", type == FieldType.Forest ? "CSVの1の木 高さ(マス)" : "CSVの2の木 高さ(マス)");
			Prop(so, "chipTreeJitter", "CSVの木の大きさのばらつき");
			if (type == FieldType.Forest)
			{
				Prop(so, "bigTreeSize", "2×2の大木 横幅(マス)");
				Prop(so, "bigTreeHeight", "2×2の大木 高さ(マス)");
			}
			if (GUILayout.Button("木の大きさを初期値に戻す")) { ApplyTreeDefaults(); so.Update(); }
		}

		Header("軽量化");
		Prop(so, "cullSmallObjects", "小さく見える物は描かない(LOD)");
		Prop(so, "cullScreenSize", "描かなくなる大きさ(画面の高さに対する割合)");
		Prop(so, "shadowRangeCells", "影を落とす範囲(盤面から何マスまで)");
		Prop(so, "gpuInstancing", "同じモデルをまとめて描く(GPUインスタンシング)");
		Prop(so, "limitCameraFar", "カメラの描画距離をもやに合わせる");

		Header("飾り(盤面の外だけ)");
		Prop(so, "decorDensity", "密度");
		Prop(so, "keepSouthOpen", "手前(カメラ側)は低い物だけにする");
		Prop(so, "removeColliders", "コライダーを外す");
		Prop(so, "seed", "シード(変えると配置が変わる)");

		Header("小物の大きさ・細かい調整");
		EditorGUILayout.HelpBox("変えたら「小物だけ更新」で反映できます(家・街灯・地面はそのまま。何度でもやり直せます)。", MessageType.None);
		TuneGUI(so, 0, "crateTune", "木箱");
		TuneGUI(so, 1, "barrelTune", "樽");
		TuneGUI(so, 2, "fenceTune", "柵");
		TuneGUI(so, 3, "rockTune", "岩(平原・森)");
		TuneGUI(so, 4, "plantTune", "下草(平原・森)");
		TuneGUI(so, 5, "treeTune", "木(平原・森)");
		TuneGUI(so, 6, "forestPropTune", "森の小物(切り株・丸太など)");
		Prop(so, "cargoStackSize", "盤面の中の荷物の山の大きさ(倍率)");
		using (new EditorGUILayout.HorizontalScope())
		{
			if (GUILayout.Button("小物だけ更新(家・街灯・地面はそのまま)", GUILayout.Height(24)))
			{
				so.ApplyModifiedProperties();
				RunAndExit(UpdatePropsOnly);
			}
			if (GUILayout.Button("調整を初期値に戻す", GUILayout.Width(130), GUILayout.Height(24)))
			{
				Undo.RecordObject(this, "小物の調整を初期値に戻す");
				crateTune = new PropTune(); barrelTune = new PropTune(); fenceTune = new PropTune();
				rockTune = new PropTune(); plantTune = new PropTune(); cargoStackSize = 1f;
				treeTune = new PropTune(); forestPropTune = new PropTune();
				so.Update();
			}
		}

		Header("保存先");
		Prop(so, "outputFolder", "地面の素材など");
		Prop(so, "chipFolder", "マップチップセット");

		so.ApplyModifiedProperties();

		EditorGUILayout.Space();
		EditorGUILayout.HelpBox(
			"同じ名前のオブジェクトがシーンにあれば作り直します(Ctrl+Zで戻せます)。ルートは(0,0,0)のまま動かさないでください。",
			MessageType.Info);
		// 重い処理やダイアログのあとは GUIUtility.ExitGUI() で描画を打ち切る(レイアウトのエラー防止)
		if (GUILayout.Button("生成", GUILayout.Height(32))) { SaveSettings(); RunAndExit(Generate); }
		if (GUILayout.Button("プレハブとして保存(Resources/Stages)", GUILayout.Height(26))) RunAndExit(SaveAsPrefab);
		if (GUILayout.Button("マップチップセットを作ってシーンに登録", GUILayout.Height(26))) RunAndExit(BuildChipSet);
	}

	// ボタンの処理を実行し、エラーは内容が分かる形で Console に出す。
	// そのあと画面の組み立てを打ち切る(重い処理のあとのレイアウト崩れを防ぐ)
	private static void RunAndExit(System.Action action)
	{
		try
		{
			action();
		}
		catch (ExitGUIException)
		{
			throw;
		}
		catch (System.Exception e)
		{
			Debug.LogError($"Field Stage Generator: 処理中にエラーが起きました: {e.Message}\n{e.StackTrace}");
		}
		GUIUtility.ExitGUI();
	}

	private static void Header(string label)
	{
		EditorGUILayout.Space();
		EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
	}

	private void TuneGUI(SerializedObject so, int index, string field, string label)
	{
		tuneFold[index] = EditorGUILayout.Foldout(tuneFold[index], label, true);
		if (!tuneFold[index]) return;
		SerializedProperty t = so.FindProperty(field);
		EditorGUI.indentLevel++;
		void P(string n, string l) => EditorGUILayout.PropertyField(t.FindPropertyRelative(n), new GUIContent(l));
		P("size", "大きさ(倍率)");
		P("height", "高さ(m。0=倍率のまま)");
		P("yOffset", "上下の位置(m)");
		P("sizeJitter", "大きさのばらつき");
		P("amount", "量(0〜1)");
		if (index <= 2) P("roadOffset", "道に近づける(m。市街地)");
		P("yawOffset", "向きを回す(度)");
		EditorGUI.indentLevel--;
	}

	private static void Prop(SerializedObject so, string name, string label) =>
		EditorGUILayout.PropertyField(so.FindProperty(name), new GUIContent(label), true);

	// 設定はウィンドウを閉じても・スクリプトを入れ替えても残るように、EditorPrefs に保存する
	private const string SettingsKey = "SLG_FieldStageGenerator_Settings";

	private void OnEnable()
	{
		string json = EditorPrefs.GetString(SettingsKey, "");
		if (!string.IsNullOrEmpty(json))
		{
			try { EditorJsonUtility.FromJsonOverwrite(json, this); }
			catch (System.Exception e) { Debug.LogWarning("Field Stage Generator: 保存していた設定を読めませんでした: " + e.Message); }
		}
		if (pathTile == null && oak == null && boulder == null) AutoFind();
	}

	private void OnDisable() => SaveSettings();

	private void SaveSettings() => EditorPrefs.SetString(SettingsKey, EditorJsonUtility.ToJson(this));

	// シーンにある生成済みステージの家を測って、「家の大きさ 最小/最大」「家の高さの上限」に入れる
	private void ReadHouseSizeFromScene()
	{
		GameObject root = GameObject.Find(rootName);
		Transform housesT = root != null ? FindDeepChild(root.transform, "Houses") : null;
		if (housesT == null || housesT.childCount == 0)
		{
			Debug.LogWarning($"Field Stage Generator: シーンの {rootName} に家(Houses)が見つかりません。");
			return;
		}
		float minF = float.MaxValue, maxF = 0f, maxH = 0f;
		int n = 0;
		foreach (Transform h in housesT)
		{
			Renderer[] rs = h.GetComponentsInChildren<Renderer>();
			if (rs.Length == 0) continue;
			Bounds b = RendererBounds(h.gameObject);
			// 少し回して置いているので、そのぶん外接の箱は大きい → 少しだけ割り引く
			float f = Mathf.Max(b.size.x, b.size.z) * 0.97f;
			minF = Mathf.Min(minF, f);
			maxF = Mathf.Max(maxF, f);
			maxH = Mathf.Max(maxH, b.size.y);
			n++;
		}
		if (n == 0) return;
		Undo.RecordObject(this, "家の大きさを読み込む");
		houseMinCells = Mathf.Round(minF / cellSize * 10f) / 10f;
		houseMaxCells = Mathf.Max(houseMinCells, Mathf.Round(maxF / cellSize * 10f) / 10f);
		houseMaxHeightCells = Mathf.Max(houseMaxHeightCells, Mathf.Ceil(maxH / cellSize * 10f) / 10f);
		SaveSettings();
		Debug.Log($"Field Stage Generator: 家 {n} 軒を測りました → 大きさ {houseMinCells}〜{houseMaxCells} マス、高さの上限 {houseMaxHeightCells} マス。これで「生成」すると、今と同じくらいの大きさの家になります。");
	}

	private static Transform FindDeepChild(Transform t, string name)
	{
		if (t.name == name) return t;
		foreach (Transform c in t)
		{
			Transform r = FindDeepChild(c, name);
			if (r != null) return r;
		}
		return null;
	}

	// ================================================================ 自動で探す

	private void AutoFind()
	{
		pathTile = FindPrefab("Stone_Path_Tile") ?? pathTile;
		boulder = FindPrefab("Mossy_Boulder") ?? boulder;
		cottage = FindPrefab("Stonehaven_Cottage") ?? cottage;
		fence = FindPrefab("Rustic_Wooden_Fence") ?? fence;
		crate = FindPrefab("Rustic_Wooden_Crate") ?? crate;
		barrel = FindPrefab("Rustic_Wooden_Barrel") ?? barrel;
		oak = FindPrefab("Ancient_Oak_Guardian") ?? oak;
		stoneWallChip = FindPrefab("Castle_Wall") ?? stoneWallChip;
		pillar = FindPrefab("Pillar_A") ?? pillar;
		lantern = FindPrefab("Old_Town_Lantern") ?? lantern;
		houseModels.RemoveAll(g => g == null);
		foreach (string n in new[] { "Stonehaven_Cottage", "Rustic_Stone_Cottage", "Timber_Hearth_Cottage" })
		{
			GameObject g = FindPrefab(n);
			if (g != null && !houseModels.Contains(g)) houseModels.Add(g);
		}
		if (torchFlameMaterial == null)
			torchFlameMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Konno/CastleMaterials/TorchFlame_CS.mat");

		undergrowth.RemoveAll(g => g == null);
		if (undergrowth.Count == 0)
		{
			string[] names = type == FieldType.Forest
				? new[] { "Bush_A", "Bush_B", "Fern_A", "Fern_B", "Fern_C", "Plant_A", "Plant_B" }
				: new[] { "Bush_A", "Heather_A", "Heather_B", "Grass_A", "Grass_C" };
			foreach (string n in names)
			{
				GameObject g = FindPrefab(n);
				if (g != null) undergrowth.Add(g);
			}
		}

		if (type == FieldType.Forest)
		{
			grassLayer = FindLayer("Grass_Moss_TerrainLayer") ?? FindLayer("Grass_A_TerrainLayer") ?? grassLayer;
			grassLightLayer = FindLayer("Grass_B_TerrainLayer_TFGrass") ?? FindLayer("Grass_B_TerrainLayer") ?? grassLightLayer;
			soilLayer = FindLayer("Muddy_TerrainLayer") ?? FindLayer("Soil_Rocks_TerrainLayer") ?? soilLayer;
		}
		else
		{
			grassLayer = FindLayer("Grass_B_TerrainLayer_TFGrass") ?? FindLayer("Grass_B_TerrainLayer") ?? grassLayer;
			grassLightLayer = FindLayer("Grass_B_TerrainLayer_TFGrassLight") ?? FindLayer("Grass_A_TerrainLayer") ?? grassLightLayer;
			soilLayer = FindLayer("Tidal_Pools_TerrainLayer_TFSoil") ?? FindLayer("Soil_Rocks_TerrainLayer") ?? soilLayer;
		}
	}

	// このタイプで使うのに見つかっていないモデル名の一覧
	private string MissingModels()
	{
		var names = new List<string>();
		if (type == FieldType.Town)
		{
			if (pathTile == null) names.Add("石畳タイル");
			if (cottage == null && houseModels.Count == 0) names.Add("家");
			if (fence == null) names.Add("柵");
			if (crate == null) names.Add("木箱");
			if (barrel == null) names.Add("樽");
		}
		else
		{
			if (oak == null) names.Add("樫の木");
			if (boulder == null) names.Add("苔岩");
			if (type == FieldType.Plain && fence == null) names.Add("柵");
		}
		return string.Join("、", names);
	}

	private void ApplyTypeDefaults()
	{
		undergrowth.Clear();
		AutoFind();
		hillHeight = type == FieldType.Forest ? 1.5f : 2.5f;
		plantColor = type == FieldType.Forest ? new Color(0.3f, 0.47f, 0.18f) : new Color(0.42f, 0.6f, 0.24f);
		decorDensity = 1f;
		ApplyTreeDefaults();
	}

	// 木の大きさの初期値(森と平原で違う)
	private void ApplyTreeDefaults()
	{
		bool forest = type == FieldType.Forest;
		treeSizeMin = forest ? 1.8f : 2f;
		treeSizeMax = forest ? 3.2f : 3f;
		treeHeightRatioMin = 1.15f;
		treeHeightRatioMax = 1.45f;
		treeAmount = 1f;
		southTreeScale = 0.4f;
		southTreeRangeCells = 10f;
		chipTreeSize = forest ? 1.6f : 1.4f;
		chipTreeHeight = forest ? 2.4f : 1.8f;
		chipTreeJitter = forest ? 0.15f : 0.12f;
		bigTreeSize = 2.8f;
		bigTreeHeight = 3.8f;
	}

	private static GameObject FindPrefab(string exactName)
	{
		foreach (string guid in AssetDatabase.FindAssets($"{exactName} t:Prefab"))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (Path.GetFileNameWithoutExtension(path) == exactName)
				return AssetDatabase.LoadAssetAtPath<GameObject>(path);
		}
		return null;
	}

	private static TerrainLayer FindLayer(string exactName)
	{
		foreach (string guid in AssetDatabase.FindAssets($"{exactName} t:TerrainLayer"))
		{
			string path = AssetDatabase.GUIDToAssetPath(guid);
			if (Path.GetFileNameWithoutExtension(path) == exactName)
				return AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);
		}
		return null;
	}

	// ================================================================ 生成

	private void Generate()
	{
		gridWidth = Mathf.Max(1, gridWidth);
		gridHeight = Mathf.Max(1, gridHeight);
		cellSize = Mathf.Max(0.1f, cellSize);
		marginCells = Mathf.Max(2, marginCells);
		EnsureFolder(outputFolder);

		// 市街地(通り型)は、家が2列入る広さを確保する
		if (type == FieldType.Town && streetLayout && fillToEdge)
		{
			float need = sideZoneCells + houseMaxCells * 2f + Mathf.Max(0.8f, backAlleyCells);
			int needCells = Mathf.CeilToInt(need);
			if (marginCells < needCells)
			{
				Debug.Log($"Field Stage Generator: 家を2列並べるため「盤面の外の広さ」を {marginCells} → {needCells} にしました。");
				marginCells = needCells;
			}
		}

		GameObject old = GameObject.Find(rootName);
		if (old != null) Undo.DestroyObjectImmediate(old);
		GameObject root = new GameObject(rootName);
		Undo.RegisterCreatedObjectUndo(root, "Field Stage Generator");
		if (addAtmosphere)
			root.AddComponent<StageAtmosphere>().Configure(fogColor, fogStart, fogEnd, limitCameraFar);
		if (type == FieldType.Town ? seeThroughHouses : seeThroughTrees)
		{
			// ゲーム中、カメラが盤面の外に出たら、カメラと盤面の間にある木・家を半透明にする
			ConfigureSeeThrough(root.AddComponent<StageOccluderFader>());
		}

		rng = new System.Random(seed);
		placed.Clear();
		sizeCache.Clear();
		plantMaterials.Clear();

		Terrain terrain = null;
		if (type == FieldType.Town) BuildPavedGround(root.transform);
		else terrain = BuildTerrain(root.transform);

		Transform decor = Child(root.transform, "Decor");
		switch (type)
		{
			case FieldType.Town: DecorateTown(decor); break;
			case FieldType.Plain: DecorateNature(decor, terrain, false); break;
			case FieldType.Forest: DecorateNature(decor, terrain, true); break;
		}

		AssetDatabase.SaveAssets();
		Selection.activeGameObject = root;
		Debug.Log($"Field Stage Generator: {TypeLabels[(int)type]} を生成しました({rootName} 盤面 {gridWidth}×{gridHeight})", root);
	}

	// ---------------------------------------------------------------- 市街地の地面

	private void BuildPavedGround(Transform root)
	{
		Texture2D top = null;
		if (pathTile != null && bakePathTexture)
			top = BakeTopView(pathTile, 512, $"{outputFolder}/{rootName}_PathTop.png");

		Material board = SaveLitMaterial($"{outputFolder}/{rootName}_Ground.mat", Color.white, top);
		Material outer = SaveLitMaterial($"{outputFolder}/{rootName}_GroundOuter.mat", outerGroundTint, top);
		if (top == null)
		{
			// 画像が無いときは石っぽい単色
			SetColor(board, new Color(0.62f, 0.58f, 0.52f));
			SetColor(outer, new Color(0.5f, 0.47f, 0.43f));
		}

		float m = marginCells * cellSize;
		float w = gridWidth * cellSize, h = gridHeight * cellSize;

		if (pathTile != null && !bakePathTexture)
		{
			// 石畳タイルのモデルを盤面に並べる(見た目は良いが重い)
			Transform tiles = Child(root, "PathTiles");
			Vector3 fit = FitScale(pathTile, cellSize, 0f);
			for (int x = 0; x < gridWidth; x++)
				for (int z = 0; z < gridHeight; z++)
				{
					Vector3 pos = new Vector3((x + 0.5f) * cellSize, groundY - 0.06f * fit.y, (z + 0.5f) * cellSize);
					Spawn(pathTile, tiles, pos, rng.Next(4) * 90f, fit);
				}
		}
		else
		{
			// 通り型は道を奥と手前の外まで延ばす
			if (streetLayout) Quad(root, "Ground", board, 0f, -StreetSouth(), w, h + StreetNorth(), groundY);
			else Quad(root, "Ground", board, 0f, 0f, w, h, groundY);
		}
		float zs = streetLayout ? Mathf.Max(m, StreetSouth()) : m;
		float zn = streetLayout ? Mathf.Max(m, StreetNorth()) : m;
		Quad(root, "GroundOuter", outer, -m, -zs, w + m, h + zn, groundY - 0.01f);
		if (farGround)
		{
			Material far = SaveLitMaterial($"{outputFolder}/{rootName}_GroundFar.mat", farGroundTint, null);
			float f = m * 3f;
			Quad(root, "GroundFar", far, -f, -zs - f, w + f, h + zn + f, groundY - 0.02f);
		}
	}

	// 平らな四角形(UVは1マス=1枚)
	private void Quad(Transform parent, string name, Material mat, float x0, float z0, float x1, float z1, float y)
	{
		Mesh mesh = new Mesh { name = $"{rootName}_{name}" };
		mesh.SetVertices(new List<Vector3>
		{
			new Vector3(x0, 0f, z0), new Vector3(x0, 0f, z1), new Vector3(x1, 0f, z1), new Vector3(x1, 0f, z0)
		});
		mesh.SetUVs(0, new List<Vector2>
		{
			new Vector2(x0, z0) / cellSize, new Vector2(x0, z1) / cellSize,
			new Vector2(x1, z1) / cellSize, new Vector2(x1, z0) / cellSize
		});
		mesh.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
		mesh.RecalculateNormals();
		mesh.RecalculateBounds();
		mesh.RecalculateTangents();
		mesh = SaveAsset(mesh, $"{outputFolder}/{rootName}_{name}.asset");

		GameObject go = new GameObject(name);
		go.transform.SetParent(parent, false);
		go.transform.localPosition = new Vector3(0f, y, 0f);
		go.AddComponent<MeshFilter>().sharedMesh = mesh;
		MeshRenderer r = go.AddComponent<MeshRenderer>();
		r.sharedMaterial = mat;
		r.shadowCastingMode = ShadowCastingMode.Off;
		GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
	}

	// モデルを真上から正射影で撮影して、1マス分の地面テクスチャにする
	private Texture2D BakeTopView(GameObject prefab, int res, string path)
	{
		GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
		temp.transform.position = new Vector3(0f, -5000f, 0f);
		Bounds b = RendererBounds(temp);

		GameObject camGo = new GameObject("BakeCamera");
		Camera cam = camGo.AddComponent<Camera>();
		cam.orthographic = true;
		cam.orthographicSize = Mathf.Max(b.size.x, b.size.z) * 0.5f;
		cam.aspect = 1f;
		cam.clearFlags = CameraClearFlags.SolidColor;
		cam.backgroundColor = new Color(0.4f, 0.38f, 0.35f);
		cam.nearClipPlane = 0.01f;
		cam.farClipPlane = b.size.y + 4f;
		camGo.transform.position = b.center + Vector3.up * (b.extents.y + 1f);
		camGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // 画像の上 = +Z

		GameObject lightGo = new GameObject("BakeLight");
		Light light = lightGo.AddComponent<Light>();
		light.type = LightType.Directional;
		light.intensity = 1.1f;
		lightGo.transform.rotation = Quaternion.Euler(65f, -30f, 0f);

		RenderTexture rt = RenderTexture.GetTemporary(res, res, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
		RenderTexture prev = RenderTexture.active;
		Texture2D tex = new Texture2D(res, res, TextureFormat.RGB24, false);
		try
		{
			cam.targetTexture = rt;
			cam.Render();
			RenderTexture.active = rt;
			tex.ReadPixels(new Rect(0, 0, res, res), 0, 0);
			tex.Apply();
			File.WriteAllBytes(path, tex.EncodeToPNG());
		}
		finally
		{
			RenderTexture.active = prev;
			cam.targetTexture = null;
			RenderTexture.ReleaseTemporary(rt);
			DestroyImmediate(tex);
			DestroyImmediate(camGo);
			DestroyImmediate(lightGo);
			DestroyImmediate(temp);
		}

		AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
		if (AssetImporter.GetAtPath(path) is TextureImporter ti)
		{
			ti.wrapMode = TextureWrapMode.Repeat;
			ti.maxTextureSize = res;
			ti.SaveAndReimport();
		}
		return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
	}

	// ---------------------------------------------------------------- 平原・森の地面

	private Terrain BuildTerrain(Transform root)
	{
		float m = marginCells * cellSize;
		Vector3 size = new Vector3(gridWidth * cellSize + m * 2f, Mathf.Max(4f, hillHeight * 3f), gridHeight * cellSize + m * 2f);

		string tdPath = $"{outputFolder}/{rootName}_TerrainData.asset";
		TerrainData td = AssetDatabase.LoadAssetAtPath<TerrainData>(tdPath);
		if (td == null)
		{
			td = new TerrainData();
			AssetDatabase.CreateAsset(td, tdPath);
		}
		td.heightmapResolution = 129;
		td.alphamapResolution = 256;
		td.size = size;

		float offset = seed * 11.3f;

		// 高さ: 盤面とその周囲2マスは平ら(高さ0)、外へ向かってなだらかな丘
		int hr = td.heightmapResolution;
		float[,] heights = new float[hr, hr];
		for (int iz = 0; iz < hr; iz++)
			for (int ix = 0; ix < hr; ix++)
			{
				float x = ix / (hr - 1f) * size.x - m;
				float z = iz / (hr - 1f) * size.z - m;
				float d = OutsideDistance(x, z);
				float ramp = Smooth(2f * cellSize, m * 0.8f, d);
				if (keepSouthOpen && z < 0f) ramp *= 0.35f; // 手前は低く
				float n = Mathf.PerlinNoise(x / 9f + offset, z / 9f - offset);
				heights[iz, ix] = Mathf.Clamp01(ramp * (0.4f + 0.6f * n) * hillHeight / size.y);
			}
		td.SetHeights(0, 0, heights);

		// 塗り: 草・明るい草・土
		var layers = new List<TerrainLayer>();
		if (grassLayer != null) layers.Add(grassLayer);
		if (grassLightLayer != null) layers.Add(grassLightLayer);
		if (soilLayer != null) layers.Add(soilLayer);
		td.terrainLayers = layers.ToArray();

		if (layers.Count > 0)
		{
			int ar = td.alphamapResolution;
			int lc = td.alphamapLayers;
			float[,,] map = new float[ar, ar, lc];
			bool forest = type == FieldType.Forest;
			for (int iz = 0; iz < ar; iz++)
				for (int ix = 0; ix < ar; ix++)
				{
					float x = (ix + 0.5f) / ar * size.x - m;
					float z = (iz + 0.5f) / ar * size.z - m;
					float n1 = Mathf.PerlinNoise(x / 6f + offset, z / 6f + offset);
					float n2 = Mathf.PerlinNoise(x / 11f - offset, z / 11f + offset * 0.5f);
					float soil = Smooth(forest ? 0.5f : 0.62f, forest ? 0.75f : 0.85f, n1) * (forest ? 0.6f : 0.25f);
					float light = Smooth(0.4f, 0.7f, n2) * (forest ? 0.35f : 0.6f) * (1f - soil);
					float grass = Mathf.Clamp01(1f - soil - light);

					float[] w = new float[lc];
					int li = 0;
					if (grassLayer != null) w[li++] = grass;
					if (grassLightLayer != null) w[li++] = light;
					if (soilLayer != null) w[li++] = soil;
					float sum = 0f;
					foreach (float v in w) sum += v;
					if (sum <= 0.0001f) { w[0] = 1f; sum = 1f; }
					for (int k = 0; k < lc; k++) map[iz, ix, k] = w[k] / sum;
				}
			td.SetAlphamaps(0, 0, map);
		}
		EditorUtility.SetDirty(td);

		GameObject tgo = Terrain.CreateTerrainGameObject(td);
		tgo.name = "Terrain";
		tgo.transform.SetParent(root, false);
		tgo.transform.localPosition = new Vector3(-m, groundY, -m);
		if (removeColliders)
		{
			TerrainCollider tc = tgo.GetComponent<TerrainCollider>();
			if (tc != null) DestroyImmediate(tc);
		}
		Terrain terrain = tgo.GetComponent<Terrain>();
		terrain.drawInstanced = true;
		return terrain;
	}

	// ---------------------------------------------------------------- 飾り(市街地)

	private void DecorateTown(Transform parent)
	{
		Transform houses = Child(parent, "Houses");
		Transform fences = Child(parent, "Fences");
		Transform props = Child(parent, "Props");
		Transform lamps = Child(parent, "Lamps");
		float w = gridWidth * cellSize, h = gridHeight * cellSize, m = marginCells * cellSize;

		// 家並み
		//  通り型: 盤面=通り。左右に家を1列(奥・手前は道が続くので家を置かない)
		//  囲み型: 盤面の四方を家で囲む
		if (HouseList().Count > 0)
		{
			float minS = Mathf.Max(1f, houseMinCells) * cellSize;
			float maxS = Mathf.Max(minS, houseMaxCells * cellSize);
			int rowsBuilt = 0;
			float alleyW = Mathf.Max(0.8f, backAlleyCells) * cellSize;
			int maxRows = streetLayout && fillToEdge ? 20 : Mathf.Max(1, houseRowCount);
			for (int r = 0; r < maxRows; r++)
			{
				float d = sideZoneCells * cellSize + r * (maxS + alleyW) + maxS * 0.5f;
				if (d + maxS * 0.5f > m + maxS * 0.25f) // 少しはみ出すのは許す(端の隙間を減らす)
				{
					if (r == 0) Debug.LogWarning("Field Stage Generator: 家が1列も入りません。「盤面の外の広さ」を増やすか、家を小さくしてください。");
					break;
				}
				if (streetLayout)
				{
					// 通りに沿って、手前(zStart)から奥(zEnd)まで
					float zStart = -StreetSouth() + (streetEndWallSouth ? 0.5f * cellSize : 0f);
					float zEnd = h + StreetNorth() - (streetEndWall ? 0.5f * cellSize : 0f);
					float len = zEnd - zStart;
					HouseRow(houses, props, new Vector3(-d, 0f, zStart), Vector3.forward, len, 90f, Vector3.left, minS, maxS);
					HouseRow(houses, props, new Vector3(w + d, 0f, zStart), Vector3.forward, len, -90f, Vector3.right, minS, maxS);

					// この列の裏の路地裏(次の列が入るときだけ)
					float alleyCenter = d + maxS * 0.5f + alleyW * 0.5f;
					if (alleyCenter + alleyW * 0.5f + maxS <= m + maxS * 0.25f)
					{
						AlleyProps(props, fences, lamps, -alleyCenter, zStart, zEnd, alleyW, 90f);
						AlleyProps(props, fences, lamps, w + alleyCenter, zStart, zEnd, alleyW, -90f);
					}
				}
				else
				{
					float ext = d + maxS * 0.5f;
					HouseRow(houses, props, new Vector3(-d, 0f, -ext), Vector3.forward, h + ext * 2f, 90f, Vector3.left, minS, maxS);
					HouseRow(houses, props, new Vector3(w + d, 0f, -ext), Vector3.forward, h + ext * 2f, -90f, Vector3.right, minS, maxS);
					HouseRow(houses, props, new Vector3(-ext, 0f, h + d), Vector3.right, w + ext * 2f, 180f, Vector3.forward, minS, maxS);
					if (!keepSouthOpen)
						HouseRow(houses, props, new Vector3(-ext, 0f, -d), Vector3.right, w + ext * 2f, 0f, Vector3.back, minS, maxS);
				}
				rowsBuilt++;
			}

		}

		// 通りの突き当たりの城壁と城門
		if (streetLayout && streetEndWall)
			BuildStreetEndWall(Child(parent, "EndWall_North"), h + StreetNorth(), true);
		if (streetLayout && streetEndWallSouth)
			BuildStreetEndWall(Child(parent, "EndWall_South"), -StreetSouth(), false);

		// 軒先(盤面と家の間)に木箱・樽・柵を並べる
		if (streetLayout)
		{
			float zone = sideZoneCells * cellSize;
			foreach (float sign in new[] { -1f, 1f })
			{
				float x = sign < 0f ? -zone * 0.5f : w + zone * 0.5f;
				for (float z = -StreetSouth() + Rand(0f, 2f) * cellSize; z < h + StreetNorth(); z += Rand(2.2f, 4f) * cellSize)
				{
					double r = rng.NextDouble();
					Vector3 p = new Vector3(x + Rand(-0.2f, 0.2f) * zone, groundY, z);
					if (r < 0.55 * Mathf.Max(0.2f, decorDensity))
						PropCluster(props, p, 1 + rng.Next(3), 0.25f);
					else if (r < 0.8 && fence != null)
					{
						// 道に沿った短い柵(1〜2枚)
						Vector3 fit = FitScale(fence, cellSize * 1.02f, 0f, true);
						int n = 1 + rng.Next(2);
						for (int k = 0; k < n; k++)
							Track(Spawn(fence, fences, new Vector3(x + sign * 0.15f * zone, groundY, z + k * cellSize), 90f, fit), GeneratedProp.Kind.柵, fence);
					}
				}
			}
		}

		// 通りの街灯(松明の柱)
		PlaceStreetLamps(lamps);

		if (streetLayout) return; // 通り型は奥・手前とも道が続くので、手前の柵や空き地の小物は置かない

		// 手前の柵(低いのでカメラの邪魔にならない)
		if (fence != null)
		{
			Vector3 fit = FitScale(fence, cellSize * 1.02f, 0f, true);
			for (float x = 0.5f * cellSize; x < w; x += cellSize)
			{
				if (rng.NextDouble() < 0.18) continue; // ところどころ切れ目
				Track(Spawn(fence, fences, new Vector3(x, groundY, -1.6f * cellSize), 0f, fit), GeneratedProp.Kind.柵, fence);
			}
		}

		// 手前の空き地にも木箱・樽を少し
		int extra = Mathf.RoundToInt(5 * decorDensity);
		for (int i = 0; i < extra; i++)
		{
			Vector3 p = new Vector3(Rand(-m * 0.6f, w + m * 0.6f), groundY, Rand(-m * 0.7f, -2.6f * cellSize));
			PropCluster(props, p, 1 + rng.Next(3));
		}
	}

	// start から dir 方向に、長さ length の線上へ家を並べる。outward = 盤面から離れる向き
	private void HouseRow(Transform houses, Transform props, Vector3 start, Vector3 dir, float length,
		float faceYaw, Vector3 outward, float minS, float maxS)
	{
		float s = Rand(0f, 0.5f) * cellSize;
		while (s < length)
		{
			float size = Rand(minS, maxS);
			if (s + size > length + size * 0.15f) break; // 列の終わり(城壁など)からはみ出す家は置かない
			if (rng.NextDouble() < alleyRate)
			{
				s += size * 0.5f + cellSize; // 路地
				continue;
			}
			// 列の線より外側へ少しずらす(大きさが違っても通り側の面がそろうように)
			Vector3 p = start + dir * (s + size * 0.5f) + outward * ((size - maxS) * 0.5f + Rand(0f, 0.3f) * cellSize);
			p.y = groundY;
			s += size + houseGapCells * cellSize * Rand(0.6f, 1.4f);

			if (OutsideDistance(p.x, p.z) < sideZoneCells * cellSize + size * 0.4f) continue;
			if (TooClose(p, size * 0.85f)) continue;

			float yaw = faceYaw + houseFrontYaw + Rand(-6f, 6f);
			List<GameObject> list = HouseList();
			GameObject model = list[rng.Next(list.Count)];
			Spawn(model, houses, p, yaw, FitHouse(model, size));
			placed.Add(p);

			// 通り側に木箱や樽(通り型は軒先にまとめて置くので不要)
			if (!streetLayout && rng.NextDouble() < 0.5 * Mathf.Max(0.2f, decorDensity))
			{
				Vector3 front = p - outward * (size * 0.5f + 0.5f * cellSize) + dir * Rand(-size * 0.3f, size * 0.3f);
				PropCluster(props, front, 1 + rng.Next(3));
			}
		}
	}

	// ================================================================ 通りの突き当たりの城壁

	// zLine = 城壁の町側の面のZ。north=true なら奥側(壁は +Z へ厚みを持つ)、false なら手前側
	private void BuildStreetEndWall(Transform parent, float zLine, bool north)
	{
		float w = gridWidth * cellSize, m = marginCells * cellSize;
		float cx = w * 0.5f;
		float wallH = Mathf.Max(3f, endWallHeight);
		float gateW = Mathf.Max(2f, endGateWidthCells) * cellSize;
		GameObject gatePrefab = endGatePrefab != null ? endGatePrefab : FindPrefab("Celestial_Gate");
		if (gatePrefab == null) gatePrefab = FindPrefab("CastleDoubleDoor");
		Vector3 gateSize = gatePrefab != null ? PrefabSize(gatePrefab) : Vector3.one;
		float gateU = 1f; // 縦横比を保つときの倍率(プレハブ本来の大きさに対して)
		if (gatePrefab != null && endGateKeepAspect)
		{
			gateU = wallH * endGateHeightRatio / Mathf.Max(0.001f, gateSize.y);
			gateW = gateSize.x * gateU;
		}
		float thick = 1.6f * cellSize;
		float dir = north ? 1f : -1f;            // 町から離れる向き
		float zc = zLine + dir * thick * 0.5f;   // 壁の厚みの中心
		float x0 = -m - 2f * cellSize, x1 = w + m + 2f * cellSize;
		float gl = cx - gateW * 0.5f, gr = cx + gateW * 0.5f;
		Material stone = StoneMaterial();

		// 城壁(門の左右)。テクスチャが伸びないよう4mごとの箱に分ける
		WallRun(parent, x0, gl, zc, wallH, thick, stone);
		WallRun(parent, gr, x1, zc, wallH, thick, stone);

		// 胸壁(壁の上の凹凸)
		float step = 1.4f * cellSize;
		for (float x = x0 + step * 0.5f; x < x1; x += step)
		{
			if (x > gl - 1.6f * cellSize && x < gr + 1.6f * cellSize) continue; // 門の上の塔の所は空ける
			Block(parent, "Merlon", new Vector3(x, groundY + wallH + 0.4f * cellSize, zc - dir * thick * 0.25f),
				new Vector3(0.7f * cellSize, 0.8f * cellSize, thick * 0.5f), stone);
		}

		// 城門。開閉できる扉のことがあるので Static にはしない
		float gateH = wallH * 0.6f;
		if (gatePrefab != null)
		{
			Vector3 fit = endGateKeepAspect ? Vector3.one * gateU : FitScale(gatePrefab, gateW, 0f, true);
			gateH = gateSize.y * fit.y;
			float gateD = gateSize.z * fit.z;
			GameObject gate = (GameObject)PrefabUtility.InstantiatePrefab(gatePrefab, parent);
			gate.name = "TownGate";
			gate.transform.localRotation = Quaternion.Euler(0f, (north ? 180f : 0f) + (endGateFaceFlip ? 180f : 0f), 0f); // 扉の正面(+Z)を町側へ
			gate.transform.localScale = Vector3.Scale(gatePrefab.transform.localScale, fit);
			// モデルの中心が原点にないことがあるので、見た目の箱で位置を合わせる(下端=地面、町側の面=城壁の町側の面)
			gate.transform.localPosition = Vector3.zero;
			Bounds gb = RendererBounds(gate);
			Vector3 want = new Vector3(cx, groundY + gb.size.y * 0.5f, zLine + dir * (gateD * 0.5f - endGateForward));
			gate.transform.localPosition = want - parent.InverseTransformPoint(gb.center);
			// 門の後ろをふさぐ石の板(アーチの角や扉のすき間から向こうが見えないように)
			Block(parent, "GateBack", new Vector3(cx, groundY + wallH * 0.5f, zLine + dir * Mathf.Max(gateD + 0.05f, thick * 0.75f)),
				new Vector3(gateW + 0.4f * cellSize, wallH, 0.2f * cellSize), stone);
		}
		else
		{
			Block(parent, "GateDoor", new Vector3(cx, groundY + gateH * 0.5f, zc), new Vector3(gateW, gateH, thick * 0.6f),
				SaveLitMaterial($"{outputFolder}/{rootName}_GateWood.mat", new Color(0.35f, 0.22f, 0.12f), null));
		}
		if (gateH < wallH)
			Block(parent, "GateTop", new Vector3(cx, groundY + (gateH + wallH) * 0.5f, zc), new Vector3(gateW + 0.1f, wallH - gateH, thick), stone);

		// 見張り塔(四角): 門の両脇は大きく、壁の途中は小さく
		float tw = 2.6f * cellSize;
		SquareTower(parent, new Vector3(gl - tw * 0.5f, 0f, zc - dir * 0.3f * cellSize), tw, wallH * 1.4f, stone);
		SquareTower(parent, new Vector3(gr + tw * 0.5f, 0f, zc - dir * 0.3f * cellSize), tw, wallH * 1.4f, stone);
		for (float x = gl - 12f * cellSize; x > x0 + tw; x -= 12f * cellSize)
			SquareTower(parent, new Vector3(x, 0f, zc - dir * 0.2f * cellSize), tw * 0.8f, wallH * 1.2f, stone);
		for (float x = gr + 12f * cellSize; x < x1 - tw; x += 12f * cellSize)
			SquareTower(parent, new Vector3(x, 0f, zc - dir * 0.2f * cellSize), tw * 0.8f, wallH * 1.2f, stone);

		// 門の前の街灯
		if (gateLamps && (lantern != null || pillar != null))
		{
			Name(Lamp(parent, new Vector3(gl - 0.9f * cellSize, groundY, zLine - dir * 1.2f * cellSize), north ? 180f : 0f), "Lamp_Gate");
			Name(Lamp(parent, new Vector3(gr + 0.9f * cellSize, groundY, zLine - dir * 1.2f * cellSize), north ? 180f : 0f), "Lamp_Gate");
		}
	}

	// シーンにある生成済みステージの城壁と城門だけを作り直す(家・小物・通りの街灯はそのまま)
	private void RebuildEndWallsOnly()
	{
		GameObject root = GameObject.Find(rootName);
		if (root == null)
		{
			Debug.LogWarning($"Field Stage Generator: シーンに {rootName} がありません。");
			return;
		}
		Transform decor = FindDeepChild(root.transform, "Decor");
		if (decor == null) decor = root.transform;
		float h = gridHeight * cellSize;
		int n = 0;
		foreach (string nm in new[] { "EndWall_North", "EndWall_South" })
		{
			Transform old = FindDeepChild(root.transform, nm);
			if (old != null) { decor = old.parent; Undo.DestroyObjectImmediate(old.gameObject); }
		}
		sizeCache.Clear();
		if (streetLayout && streetEndWall)
		{
			Transform t = Child(decor, "EndWall_North");
			BuildStreetEndWall(t, h + StreetNorth(), true);
			Undo.RegisterCreatedObjectUndo(t.gameObject, "城壁と城門だけ作り直す");
			n++;
		}
		if (streetLayout && streetEndWallSouth)
		{
			Transform t = Child(decor, "EndWall_South");
			BuildStreetEndWall(t, -StreetSouth(), false);
			Undo.RegisterCreatedObjectUndo(t.gameObject, "城壁と城門だけ作り直す");
			n++;
		}
		AssetDatabase.SaveAssets();
		Debug.Log($"Field Stage Generator: 城壁と城門を {n} か所作り直しました(家などはそのまま)。保存するときは「プレハブとして保存」。", root);
	}

	// 城壁の石: ダンジョンの壁(Wall_A)のマテリアルを複製し、繰り返し回数だけ変える
	private Material StoneMaterial()
	{
		string path = $"{outputFolder}/{rootName}_EndWallStone.mat";
		Material src = null;
		GameObject wallA = FindPrefab("Wall_A");
		if (wallA != null)
		{
			Renderer r = wallA.GetComponentInChildren<Renderer>();
			if (r != null) src = r.sharedMaterial;
		}
		Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (mat == null)
		{
			mat = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
			AssetDatabase.CreateAsset(mat, path);
		}
		else if (src != null)
		{
			mat.shader = src.shader;
			mat.CopyPropertiesFromMaterial(src);
		}
		if (src == null) SetColor(mat, new Color(0.6f, 0.58f, 0.55f));
		Vector2 tiling = new Vector2(2f, 2f);
		if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling);
		if (mat.HasProperty("_MainTex")) mat.SetTextureScale("_MainTex", tiling);
		if (mat.HasProperty("_BumpMap")) mat.SetTextureScale("_BumpMap", tiling);
		if (gpuInstancing) mat.enableInstancing = true;
		EditorUtility.SetDirty(mat);
		return mat;
	}

	private void WallRun(Transform parent, float x0, float x1, float zCenter, float height, float thick, Material mat)
	{
		float len = x1 - x0;
		if (len <= 0.05f) return;
		int n = Mathf.Max(1, Mathf.RoundToInt(len / (4f * cellSize)));
		float seg = len / n;
		for (int i = 0; i < n; i++)
			Block(parent, "Wall", new Vector3(x0 + (i + 0.5f) * seg, groundY + height * 0.5f, zCenter),
				new Vector3(seg + 0.02f, height, thick), mat);
	}

	// 四角い見張り塔(上に張り出しと胸壁)
	private void SquareTower(Transform parent, Vector3 basePos, float width, float height, Material mat)
	{
		Transform t = Child(parent, "Tower");
		t.localPosition = new Vector3(basePos.x, groundY, basePos.z);
		Block(t, "Body", new Vector3(0f, height * 0.5f, 0f), new Vector3(width, height, width), mat);
		Block(t, "Top", new Vector3(0f, height + 0.2f * cellSize, 0f), new Vector3(width * 1.15f, 0.4f * cellSize, width * 1.15f), mat);
		float e = width * 1.15f * 0.5f - 0.25f * cellSize;
		int n = Mathf.Max(2, Mathf.RoundToInt(width * 1.15f / (1.1f * cellSize)));
		for (int i = 0; i < n; i++)
		{
			float u = -e + 2f * e * i / (n - 1);
			foreach (Vector3 p in new[] { new Vector3(u, 0f, e), new Vector3(u, 0f, -e), new Vector3(e, 0f, u), new Vector3(-e, 0f, u) })
				Block(t, "Merlon", p + Vector3.up * (height + 0.8f * cellSize), new Vector3(0.5f, 0.8f, 0.5f) * cellSize, mat);
		}
	}

	private void Block(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
	{
		GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
		go.name = name;
		if (removeColliders) DestroyImmediate(go.GetComponent<Collider>());
		go.transform.SetParent(parent, false);
		go.transform.localPosition = center;
		go.transform.localScale = size;
		go.GetComponent<MeshRenderer>().sharedMaterial = mat;
		GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
	}

	// ================================================================ 下草の色

	private readonly Dictionary<string, Material> plantMaterials = new Dictionary<string, Material>();

	// 元のマテリアルのテクスチャを使い、緑色を掛けたURP Litのマテリアルを作る(切り抜き・両面表示)
	// shade: 0=普通 1=少し暗い 2=少し明るい
	private Material PlantMaterial(Material src, int shade)
	{
		string key = src.GetInstanceID() + "_" + shade;
		if (plantMaterials.TryGetValue(key, out Material cached)) return cached;

		string folder = $"{outputFolder}/Plants";
		EnsureFolder(folder);
		string path = $"{folder}/{rootName}_{Sanitize(src.name)}_Green{shade}.mat";

		Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (mat == null)
		{
			Shader lit = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
			mat = new Material(lit);
			AssetDatabase.CreateAsset(mat, path);
		}

		float k = shade == 1 ? 1f - plantColorVariation : shade == 2 ? 1f + plantColorVariation : 1f;
		Color c = plantColor * k;
		c.a = 1f;
		Texture tex = FindAlbedoTexture(src);
		if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
		if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
		SetColor(mat, c);
		if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.05f);
		if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0f);

		// 葉の形に切り抜く(テクスチャのアルファ)
		if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
		if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", 0.4f);
		mat.EnableKeyword("_ALPHATEST_ON");
		// 葉の裏も見えるように両面表示
		if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", 0f);
		mat.doubleSidedGI = true;
		mat.renderQueue = (int)RenderQueue.AlphaTest;
		if (gpuInstancing) mat.enableInstancing = true;
		EditorUtility.SetDirty(mat);

		plantMaterials[key] = mat;
		return mat;
	}

	// マテリアルから色のテクスチャを探す(名前に Base / Main / Albedo / Diffuse / Color を含むものを優先)
	private static Texture FindAlbedoTexture(Material src)
	{
		Shader sh = src.shader;
		Texture best = null;
		int bestScore = -1;
		for (int i = 0; i < sh.GetPropertyCount(); i++)
		{
			if (sh.GetPropertyType(i) != ShaderPropertyType.Texture) continue;
			string n = sh.GetPropertyName(i);
			Texture t = src.GetTexture(n);
			if (t == null) continue;
			string lower = n.ToLowerInvariant();
			if (lower.Contains("normal") || lower.Contains("bump") || lower.Contains("mask") || lower.Contains("noise")) continue;
			int score = lower.Contains("base") || lower.Contains("main") || lower.Contains("albedo") ||
						lower.Contains("diffuse") || lower.Contains("color") ? 2 : 1;
			if (score > bestScore) { best = t; bestScore = score; }
		}
		return best;
	}

	private static string Sanitize(string name)
	{
		foreach (char ch in Path.GetInvalidFileNameChars()) name = name.Replace(ch, '_');
		return name;
	}

	private float StreetNorth() => (type == FieldType.Town && streetLayout ? Mathf.Max(0f, streetNorthCells) : marginCells) * cellSize;
	private float StreetSouth() => (type == FieldType.Town && streetLayout ? Mathf.Max(0f, streetSouthCells) : marginCells) * cellSize;

	// 路地裏(x の線上、z0〜z1)に木箱・樽・柵・ときどき街灯を置く
	private void AlleyProps(Transform props, Transform fences, Transform lamps, float x, float z0, float z1, float width, float lampYaw)
	{
		for (float z = z0 + Rand(0f, 2f) * cellSize; z < z1; z += Rand(1.8f, 3.5f) * cellSize)
		{
			double r = rng.NextDouble();
			Vector3 p = new Vector3(x + Rand(-0.3f, 0.3f) * width, groundY, z);
			if (r < 0.5 * Mathf.Max(0.2f, decorDensity))
				PropCluster(props, p, 1 + rng.Next(4), 0.25f);
			else if (r < 0.72 && fence != null)
			{
				Vector3 fit = FitScale(fence, cellSize * 1.02f, 0f, true);
				Track(Spawn(fence, fences, new Vector3(x - width * 0.35f, groundY, z), 90f, fit), GeneratedProp.Kind.柵, fence);
			}
			else if (r < 0.8 && streetLamps)
			{
				Vector3 lp = new Vector3(x + width * 0.35f, groundY, z);
				if (KeepAlleyLamp(lp)) Name(Lamp(lamps, lp, lampYaw), "Lamp_Alley");
			}
		}
	}

	// 街灯。Old_Town_Lantern があればそれを、無ければ松明の柱を立てる(点光源は重いので付けない)
	// faceYaw = 盤面(道)のほうを向く角度
	private GameObject Lamp(Transform parent, Vector3 pos, float faceYaw)
	{
		if (OutsideDistance(pos.x, pos.z) < 0.6f * cellSize) return null;
		if (lantern != null)
			return MakeLantern(parent, pos, Quaternion.Euler(0f, faceYaw + lanternYaw, 0f), lanternHeight);
		GameObject post = BuildTorchPost("Lamp", Mathf.Max(0.3f, lanternHeight * 0.85f));
		post.transform.SetParent(parent, false);
		post.transform.localPosition = pos + Vector3.up * lanternYOffset;
		return post;
	}

	private static void Name(GameObject go, string name)
	{
		if (go != null) go.name = name;
	}

	// 通りの街灯の、道からの距離
	private float StreetLampOffset()
	{
		float d = (streetLayout ? sideZoneCells * 0.2f : Mathf.Max(0.8f, sideZoneCells * 0.55f)) * cellSize;
		return Mathf.Max(0.6f * cellSize, d);
	}

	// 通りの街灯: 間隔・置き始め・置く側の設定どおりに並べる
	private int PlaceStreetLamps(Transform lamps)
	{
		if (!streetLamps || (lantern == null && pillar == null)) return 0;
		float w = gridWidth * cellSize, h = gridHeight * cellSize;
		float d = StreetLampOffset();
		float every = Mathf.Max(1f, streetLampSpacing) * cellSize;
		float start = Mathf.Max(0f, streetLampStart) * cellSize;
		float zStart = streetLayout ? -StreetSouth() + start : start;
		float zEnd = streetLayout ? h + StreetNorth() : h;
		Transform decorT = lamps.parent;

		// 重なりを調べる相手: 柵・小物(木箱・樽)と、もう立てた街灯
		var blockers = new List<Bounds>();
		if (lampAvoidProps && decorT != null)
			foreach (string g in new[] { "Fences", "Props" })
			{
				Transform t = decorT.Find(g);
				if (t == null) continue;
				foreach (Transform c in t)
				{
					if (c.GetComponentInChildren<Renderer>() == null) continue;
					Bounds b = RendererBounds(c.gameObject);
					b.center = lamps.InverseTransformPoint(b.center);
					blockers.Add(b);
				}
			}
		float r = 0.35f * cellSize; // 街灯の台座の半径くらい
		bool Free(float x, float z)
		{
			foreach (Bounds b in blockers)
				if (x > b.min.x - r && x < b.max.x + r && z > b.min.z - r && z < b.max.z + r) return false;
			return true;
		}
		int n = 0;
		bool Put(float x, float z, float yaw)
		{
			foreach (float dz in new[] { 0f, 0.4f, -0.4f, 0.8f, -0.8f, 1.2f, -1.2f })
			{
				float zz = z + dz * cellSize;
				if (zz < zStart - 0.5f * cellSize || zz > zEnd) continue;
				if (!Free(x, zz)) continue;
				GameObject go = Lamp(lamps, new Vector3(x, groundY, zz), yaw);
				if (go == null) return false;
				go.name = "Lamp_Street";
				blockers.Add(new Bounds(new Vector3(x, groundY, zz), new Vector3(0.5f, 3f, 0.5f) * cellSize));
				n++;
				return true;
			}
			return false;
		}
		bool UseLeft(int i) => streetLampSides == LampSides.両側 || streetLampSides == LampSides.左だけ
			|| (streetLampSides == LampSides.左右交互 && i % 2 == 0);
		bool UseRight(int i) => streetLampSides == LampSides.両側 || streetLampSides == LampSides.右だけ
			|| (streetLampSides == LampSides.左右交互 && i % 2 == 1);

		if (streetLayout && streetLampAlign == LampAlign.家と家の間 && decorT != null && decorT.Find("Houses") is Transform housesT && housesT.childCount > 1)
		{
			// 通りに面した列の家の継ぎ目(家と家の間)に立てる。間隔より近い継ぎ目は飛ばす
			for (int side = 0; side < 2; side++)
			{
				bool leftSide = side == 0;
				var fronts = new List<Bounds>();
				foreach (Transform hT in housesT)
				{
					if (hT.GetComponentInChildren<Renderer>() == null) continue;
					Bounds b = RendererBounds(hT.gameObject);
					b.center = lamps.InverseTransformPoint(b.center);
					if ((b.center.x < w * 0.5f) == leftSide) fronts.Add(b);
				}
				if (fronts.Count < 2) continue;
				// いちばん通り寄りの列だけ
				float edge = leftSide ? float.MinValue : float.MaxValue;
				foreach (Bounds b in fronts) edge = leftSide ? Mathf.Max(edge, b.max.x) : Mathf.Min(edge, b.min.x);
				fronts.RemoveAll(b => leftSide ? b.max.x < edge - 1.5f * cellSize : b.min.x > edge + 1.5f * cellSize);
				fronts.Sort((a, b) => a.center.z.CompareTo(b.center.z));
				float last = float.MinValue;
				int i = 0;
				for (int k = 0; k + 1 < fronts.Count; k++)
				{
					float z = (fronts[k].max.z + fronts[k + 1].min.z) * 0.5f;
					if (z < zStart || z > zEnd) continue;
					if (z - last < every * 0.75f) continue;
					bool use = leftSide ? UseLeft(i) : UseRight(i);
					i++;
					if (!use) continue;
					if (Put(leftSide ? -d : w + d, z, leftSide ? 90f : -90f)) last = z;
				}
			}
			return n;
		}

		int idx = 0;
		for (float z = zStart; z < zEnd; z += every, idx++)
		{
			if (UseLeft(idx)) Put(-d, z, 90f);
			if (UseRight(idx)) Put(w + d, z, -90f);
		}
		if (!streetLayout)
			for (float x = Mathf.Max(start, 1f * cellSize); x < w; x += every)
				if (Free(x, h + d) && Lamp(lamps, new Vector3(x, groundY, h + d), 180f) is GameObject c) { c.name = "Lamp_Street"; n++; }
		return n;
	}

	// 路地裏の街灯を残すか(位置から決まるので、何度やっても同じ街灯が残る。乱数は使わない)
	private bool KeepAlleyLamp(Vector3 p)
	{
		if (alleyLampAmount >= 0.999f) return true;
		if (alleyLampAmount <= 0.001f) return false;
		unchecked
		{
			int hsh = Mathf.RoundToInt(p.x * 10f) * 73856093 ^ Mathf.RoundToInt(p.z * 10f) * 19349663;
			float t = ((hsh & 0x7fffffff) % 1000) / 1000f;
			return t < alleyLampAmount;
		}
	}

	// 街灯を1本作る。大きさ・高さは街灯の設定だけで決まり、ほかの物には一切影響しない。
	// pos.y は地面の高さ(上下の位置の補正はここで足す)
	private GameObject MakeLantern(Transform parent, Vector3 pos, Quaternion rot, float height)
	{
		float size = Mathf.Max(0.05f, lanternSize);
		float h = Mathf.Max(0.3f, height) * size;
		float baseH = lanternStretchPole ? Mathf.Min(h, Mathf.Max(0.3f, lanternBaseHeight) * size) : h;
		GameObject g = Spawn(lantern, parent, pos + Vector3.up * lanternYOffset, 0f, FitHeight(lantern, baseH));
		g.transform.localRotation = rot;
		if (lanternStretchPole) StretchPole(g, h - baseH);
		return g;
	}

	// 今シーンにある生成済みステージの街灯だけを、今の設定で置き直す(家・小物・地面には触らない)
	private void RebuildLampsOnly()
	{
		GameObject root = GameObject.Find(rootName);
		if (root == null)
		{
			Debug.LogWarning($"Field Stage Generator: シーンに {rootName} がありません。先に「生成」するか、プレハブをシーンに置いてください。");
			return;
		}
		if (lantern == null)
		{
			Debug.LogWarning("Field Stage Generator: 街灯(Old_Town_Lantern)が設定されていません。");
			return;
		}
		// 置き直す街灯を探す(街灯のプレハブから作られた物だけ)
		var targets = new List<GameObject>();
		foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
		{
			GameObject go = t.gameObject;
			if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
			if (PrefabUtility.GetCorrespondingObjectFromSource(go) != lantern) continue;
			targets.Add(go);
		}
		if (targets.Count == 0)
		{
			Debug.LogWarning($"Field Stage Generator: {rootName} の中に街灯が見つかりません。");
			return;
		}
		sizeCache.Remove(lantern);
		int n = 0;
		Transform lampsT = FindDeepChild(root.transform, "Lamps");
		float w = gridWidth * cellSize, hh = gridHeight * cellSize;
		float sd = StreetLampOffset();
		foreach (GameObject old in targets)
		{
			Transform parent = old.transform.parent;
			Vector3 olp = old.transform.localPosition;
			// 通りの街灯は消して、あとで設定どおりに並べ直す
			bool street = old.name == "Lamp_Street" || (parent == lampsT && old.name != "Lamp_Alley" &&
				(Mathf.Abs(olp.x + sd) < 0.3f * cellSize || Mathf.Abs(olp.x - (w + sd)) < 0.3f * cellSize ||
				 (!streetLayout && Mathf.Abs(olp.z - (hh + sd)) < 0.3f * cellSize)));
			bool alley = !street && parent == lampsT;
			bool gate = !street && !alley;
			if (street || (alley && (!streetLamps || !KeepAlleyLamp(new Vector3(olp.x, groundY, olp.z)))) || (gate && !gateLamps))
			{
				Undo.DestroyObjectImmediate(old);
				continue;
			}
			Vector3 lp = old.transform.localPosition;
			Quaternion rot = old.transform.localRotation;
			int index = old.transform.GetSiblingIndex();
			// 盤面のふちの街灯(マップチップ)は別の高さを使う
			bool edge = parent != null && parent.name.StartsWith("Town_Edge");
			Undo.DestroyObjectImmediate(old);
			GameObject g = MakeLantern(parent, new Vector3(lp.x, groundY, lp.z), rot, edge ? edgeLanternHeight : lanternHeight);
			g.transform.SetSiblingIndex(index);
			g.name = alley ? "Lamp_Alley" : gate ? "Lamp_Gate" : g.name;
			Undo.RegisterCreatedObjectUndo(g, "街灯だけ作り直す");
			n++;
		}
		// 通りの街灯を設定どおりに並べ直す
		if (lampsT != null)
		{
			int before = lampsT.childCount;
			n += PlaceStreetLamps(lampsT);
			for (int i = before; i < lampsT.childCount; i++)
				Undo.RegisterCreatedObjectUndo(lampsT.GetChild(i).gameObject, "街灯だけ作り直す");
		}
		AssetDatabase.SaveAssets();
		Debug.Log($"Field Stage Generator: 街灯を {n} 本置き直しました(家などはそのまま)。保存するときは「プレハブとして保存」。", root);
	}

	// ---------------------------------------------------------------- 小物の調整

	private PropTune TuneOf(GeneratedProp.Kind k)
	{
		switch (k)
		{
			case GeneratedProp.Kind.木箱: return crateTune ?? (crateTune = new PropTune());
			case GeneratedProp.Kind.樽: return barrelTune ?? (barrelTune = new PropTune());
			case GeneratedProp.Kind.柵: return fenceTune ?? (fenceTune = new PropTune());
			case GeneratedProp.Kind.岩: return rockTune ?? (rockTune = new PropTune());
			case GeneratedProp.Kind.木: return treeTune ?? (treeTune = new PropTune());
			case GeneratedProp.Kind.森の小物: return forestPropTune ?? (forestPropTune = new PropTune());
			default: return plantTune ?? (plantTune = new PropTune());
		}
	}

	// 置いた小物に「調整前の状態」を覚えさせて、今の調整を当てる(乱数は使わないので、家などの配置は変わらない)
	private void Track(GameObject go, GeneratedProp.Kind kind, GameObject prefab)
	{
		if (go == null) return;
		GeneratedProp gp = go.GetComponent<GeneratedProp>();
		if (gp == null) gp = go.AddComponent<GeneratedProp>();
		Remember(gp, kind, prefab);
		ApplyTune(gp);
	}

	private void Remember(GeneratedProp gp, GeneratedProp.Kind kind, GameObject prefab)
	{
		Transform t = gp.transform;
		gp.kind = kind;
		gp.baseScale = t.localScale;
		gp.basePosition = t.localPosition;
		gp.baseRotation = t.localRotation;
		float py = prefab != null ? Mathf.Max(0.0001f, Mathf.Abs(prefab.transform.localScale.y)) : 1f;
		gp.unitHeight = prefab != null ? PrefabSize(prefab).y / py : 1f;
		gp.roadSign = type == FieldType.Town ? (t.localPosition.x < gridWidth * cellSize * 0.5f ? 1f : -1f) : 0f;
	}

	private void ApplyTune(GeneratedProp gp)
	{
		PropTune tu = TuneOf(gp.kind);
		float jitter = 1f + (Hash01(gp.basePosition, (int)gp.kind * 7 + 1) * 2f - 1f) * Mathf.Clamp(tu.sizeJitter, 0f, 0.5f);
		Vector3 sc = gp.baseScale * Mathf.Max(0.05f, tu.size) * jitter;
		if (tu.height > 0f) sc.y = Mathf.Sign(gp.baseScale.y) * tu.height * jitter / Mathf.Max(0.0001f, gp.unitHeight);
		Transform t = gp.transform;
		t.localScale = sc;
		t.localPosition = gp.basePosition + Vector3.up * tu.yOffset + Vector3.right * (gp.roadSign * tu.roadOffset);
		t.localRotation = gp.baseRotation * Quaternion.Euler(0f, tu.yawOffset, 0f);
		bool show = tu.amount >= 0.999f || Hash01(gp.basePosition, (int)gp.kind * 13 + 5) < tu.amount;
		if (gp.gameObject.activeSelf != show) gp.gameObject.SetActive(show);
		LODGroup lod = gp.GetComponent<LODGroup>();
		if (lod != null) lod.RecalculateBounds();
	}

	private static float Hash01(Vector3 p, int salt)
	{
		unchecked
		{
			int h = Mathf.RoundToInt(p.x * 100f) * 73856093 ^ Mathf.RoundToInt(p.z * 100f) * 19349663 ^ salt * 83492791;
			h ^= h >> 13; h *= 1274126177; h ^= h >> 16;
			return ((h & 0x7fffffff) % 10007) / 10007f;
		}
	}

	// シーンにある生成済みステージの小物だけを、今の調整で更新する(家・街灯・地面には触らない)
	private void UpdatePropsOnly()
	{
		GameObject root = GameObject.Find(rootName);
		if (root == null)
		{
			Debug.LogWarning($"Field Stage Generator: シーンに {rootName} がありません。先に「生成」するか、プレハブをシーンに置いてください。");
			return;
		}
		int n = 0, added = 0;
		foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
		{
			GameObject go = t.gameObject;
			GeneratedProp gp = go.GetComponent<GeneratedProp>();
			if (gp == null)
			{
				// 前に作ったステージの小物: 今の状態を「調整前」として覚える
				if (!PrefabUtility.IsOutermostPrefabInstanceRoot(go)) continue;
				GameObject src = PrefabUtility.GetCorrespondingObjectFromSource(go);
				if (src == null) continue;
				GeneratedProp.Kind kind;
				if (src == crate) kind = GeneratedProp.Kind.木箱;
				else if (src == barrel) kind = GeneratedProp.Kind.樽;
				else if (src == fence) kind = GeneratedProp.Kind.柵;
				else if (src == boulder) kind = GeneratedProp.Kind.岩;
				else if (t.parent != null && t.parent.name == "Plants") kind = GeneratedProp.Kind.下草;
				else if (t.parent != null && t.parent.name == "Trees") kind = GeneratedProp.Kind.木;
				else if (t.parent != null && t.parent.name == "ForestProps") kind = GeneratedProp.Kind.森の小物;
				else continue;
				gp = Undo.AddComponent<GeneratedProp>(go);
				Remember(gp, kind, src);
				added++;
			}
			Undo.RecordObject(t, "小物だけ更新");
			Undo.RecordObject(go, "小物だけ更新");
			ApplyTune(gp);
			n++;
		}
		Debug.Log($"Field Stage Generator: 小物を {n} 個更新しました(家・街灯・地面はそのまま)。" +
			(added > 0 ? $" うち {added} 個は今回はじめて調整前の状態を記録しました。" : "") +
			" 保存するときは「プレハブとして保存」。", root);
	}

	// 家並みに使う家の一覧(houseModels。空なら cottage だけ)
	private List<GameObject> HouseList()
	{
		var list = houseModels.FindAll(g => g != null);
		if (list.Count == 0 && cottage != null) list.Add(cottage);
		return list;
	}

	// 家の大きさ: 横幅 footprint に合わせるが、高さが上限を超えるなら全体を小さくする(縦横比は保つ)
	private Vector3 FitHouse(GameObject model, float footprint)
	{
		Vector3 size = PrefabSize(model);
		float s = footprint / Mathf.Max(0.001f, Mathf.Max(size.x, size.z));
		float maxH = Mathf.Max(1f, houseMaxHeightCells) * cellSize;
		s = Mathf.Min(s, maxH / Mathf.Max(0.001f, size.y));
		return new Vector3(s, s, s);
	}

	// 高さ height(m)になる、縦横同じ倍率
	private static Vector3 FitHeight(GameObject prefab, float height)
	{
		float s = height / Mathf.Max(0.001f, PrefabSize(prefab).y);
		return new Vector3(s, s, s);
	}

	// 柱+てっぺんの炎(プレハブ化前の一時オブジェクト)
	private GameObject BuildTorchPost(string name, float height)
	{
		GameObject root = new GameObject(name);
		if (pillar != null)
		{
			Vector3 fit = FitScale(pillar, 0.55f * cellSize, height);
			GameObject p = (GameObject)PrefabUtility.InstantiatePrefab(pillar, root.transform);
			p.transform.localScale = Vector3.Scale(pillar.transform.localScale, fit);
			Bounds b = RendererBounds(p);
			p.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
			if (removeColliders) foreach (Collider c in p.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
			height = RendererBounds(p).size.y;
		}
		GameObject flameGo = new GameObject("TorchFlame");
		flameGo.transform.SetParent(root.transform, false);
		flameGo.transform.localPosition = new Vector3(0f, height, 0f);
		flameGo.AddComponent<TorchFlame>().Configure(torchFlameMaterial, 1.1f, false);
		return root;
	}

	// minOutside: 盤面からこれ(マス)より近い所には置かない
	private void PropCluster(Transform parent, Vector3 center, int count, float minOutside = 1.2f)
	{
		for (int i = 0; i < count; i++)
		{
			GameObject g = rng.NextDouble() < 0.5 ? crate : barrel;
			if (g == null) g = crate ?? barrel;
			if (g == null) return;
			Vector3 p = center + new Vector3(Rand(-0.6f, 0.6f), 0f, Rand(-0.6f, 0.6f)) * cellSize;
			p.y = groundY;
			if (OutsideDistance(p.x, p.z) < minOutside * cellSize) continue;
			Track(Spawn(g, parent, p, Rand(0f, 360f), FitScale(g, Rand(0.65f, 0.8f) * cellSize, 0f)), g == crate ? GeneratedProp.Kind.木箱 : GeneratedProp.Kind.樽, g);
		}
	}

	// ---------------------------------------------------------------- 飾り(平原・森)

	private void DecorateNature(Transform parent, Terrain terrain, bool forest)
	{
		Transform trees = Child(parent, "Trees");
		Transform rocks = Child(parent, "Rocks");
		Transform plants = Child(parent, "Plants");
		float w = gridWidth * cellSize, h = gridHeight * cellSize, m = marginCells * cellSize;
		float area = (w + 2f * m) * (h + 2f * m) - w * h;

		// 木(種類ごとの設定があればそれを使う)
		List<NatureItem> treeList = Usable(treeItems, forest);
		if (oak != null || treeList.Count > 0)
		{
			float minS = Mathf.Max(0.2f, Mathf.Min(treeSizeMin, treeSizeMax));
			float maxS = Mathf.Max(minS, treeSizeMax);
			float avg = (minS + maxS) * 0.5f;
			// 木が大きいほど間隔を広げ、本数を減らす(重なりすぎないように)
			float sizeFactor = avg / (forest ? 2.5f : 2.5f);
			int count = Mathf.RoundToInt(area * (forest ? 0.11f : 0.018f) * decorDensity * Mathf.Max(0f, treeAmount)
										 / Mathf.Max(0.3f, sizeFactor * sizeFactor));
			float minDist = (forest ? 1.7f : 3.2f) * cellSize * Mathf.Max(0.3f, sizeFactor);
			Scatter(count, minDist, forest ? 1.4f : 2.5f, p =>
			{
				float fp = Rand(minS, maxS) * cellSize;

				// 手前(カメラ側)の木は、盤面に近いほど小さくする(盤面を隠さないように)
				float shrink = 1f;
				if (keepSouthOpen && p.z < 0f)
				{
					float range = Mathf.Max(0.5f, southTreeRangeCells) * cellSize;
					float t = Mathf.Clamp01(-p.z / range);           // 盤面の手前の線=0 → range 以上離れる=1
					shrink = Mathf.Lerp(southTreeScale, 1f, t * t);
				}
				fp *= shrink;
				float rMin = Mathf.Max(0.2f, Mathf.Min(treeHeightRatioMin, treeHeightRatioMax));
				float ht = fp * Rand(rMin, Mathf.Max(rMin, treeHeightRatioMax));
				fp *= Mathf.Max(0.05f, treeSizeMul);
				ht *= Mathf.Max(0.05f, treeSizeMul);
				if (treeList.Count == 0)
				{
					Track(Spawn(oak, trees, OnGround(p, terrain), Rand(0f, 360f), FitScale(oak, fp, ht)), GeneratedProp.Kind.木, oak);
					return true;
				}
				// 種類ごとの設定: 幅を決め、高さはモデルの縦横比 × 高さの倍率(針葉樹がつぶれない)
				NatureItem it = Pick(treeList);
				float k = ItemSize(it);
				Vector3 sc = FitScale(it.prefab, fp * k, 0f);
				sc.y *= Mathf.Max(0.1f, it.heightMul);
				Track(Spawn(it.prefab, trees, OnGround(p, terrain), Rand(0f, 360f), sc), GeneratedProp.Kind.木, it.prefab);
				return true;
			});
		}

		// 岩
		if (boulder != null)
		{
			int count = Mathf.RoundToInt(area * (forest ? 0.02f : 0.012f) * decorDensity);
			Scatter(count, 1.3f * cellSize, 0.8f, p =>
			{
				float fp = Rand(0.9f, 2.2f) * cellSize;
				Track(Spawn(boulder, rocks, OnGround(p, terrain) - Vector3.up * 0.05f, Rand(0f, 360f), FitScale(boulder, fp, fp * Rand(0.45f, 0.8f))), GeneratedProp.Kind.岩, boulder);
				return true;
			});
		}

		// 下草(盤面のすぐ外から)。種類ごとの設定があればそれを使う
		List<NatureItem> plantList = Usable(plantItems, forest);
		if (undergrowth.Count > 0 || plantList.Count > 0)
		{
			var list = undergrowth.FindAll(g => g != null);
			int count = Mathf.RoundToInt(area * (forest ? 0.16f : 0.07f) * decorDensity * (plantList.Count > 0 ? Mathf.Max(0f, plantAmount) : 1f));
			Scatter(count, 0.45f * cellSize, 0.5f, p =>
			{
				GameObject g;
				Vector3 scl;
				if (plantList.Count > 0)
				{
					NatureItem it = Pick(plantList);
					g = it.prefab;
					scl = Vector3.one * ItemSize(it);
				}
				else
				{
					g = list[rng.Next(list.Count)];
					scl = Vector3.one * Rand(0.8f, 1.3f);
				}
				Vector3 pos = OnGround(p, terrain);
				Track(Spawn(g, plants, pos, Rand(0f, 360f), scl), GeneratedProp.Kind.下草, g);
				if (fixPlantColor && plantList.Count == 0)
				{
					// 直前に置いた下草のマテリアルを、緑色の物に差し替える(3段階の明るさから選ぶ)
					Transform last = plants.GetChild(plants.childCount - 1);
					int shade = rng.Next(3);
					foreach (Renderer r in last.GetComponentsInChildren<Renderer>(true))
					{
						Material[] mats = r.sharedMaterials;
						for (int k = 0; k < mats.Length; k++)
							if (mats[k] != null) mats[k] = PlantMaterial(mats[k], shade);
						r.sharedMaterials = mats;
					}
				}
				return true;
			}, false, false); // 下草は左右の空きにも置く
		}

		// 森の小物(切り株・丸太・枝・キノコ)
		List<NatureItem> propList = Usable(forestPropItems, forest);
		if (propList.Count > 0 && forestPropAmount > 0f)
		{
			Transform fprops = Child(parent, "ForestProps");
			int count = Mathf.RoundToInt(area * (forest ? 0.025f : 0.008f) * decorDensity * forestPropAmount);
			Scatter(count, 0.9f * cellSize, 0.6f, p =>
			{
				NatureItem it = Pick(propList);
				Vector3 scl = Vector3.one * ItemSize(it);
				Track(Spawn(it.prefab, fprops, OnGround(p, terrain), Rand(0f, 360f), scl), GeneratedProp.Kind.森の小物, it.prefab);
				return true;
			});
		}

		// 平原: 左右の外側に柵の列
		if (!forest && fence != null)
		{
			Transform fences = Child(parent, "Fences");
			Vector3 fit = FitScale(fence, cellSize * 1.02f, 0f, true);
			foreach (float x in new[] { -2.5f * cellSize, w + 2.5f * cellSize })
			{
				float z0 = Rand(2f, 6f) * cellSize, z1 = h - Rand(2f, 6f) * cellSize;
				for (float z = z0; z < z1; z += cellSize)
				{
					if (rng.NextDouble() < 0.12) continue;
					Track(Spawn(fence, fences, OnGround(new Vector3(x, 0f, z), terrain), 90f, fit), GeneratedProp.Kind.柵, fence);
				}
			}
		}
	}

	// 森・平原のどちらで使うか・モデルが入っているかで絞る
	private static List<NatureItem> Usable(List<NatureItem> items, bool forest) =>
		items == null ? new List<NatureItem>()
			: items.FindAll(i => i != null && i.prefab != null && i.weight > 0f && (forest ? i.forest : i.plain));

	// 出やすさの割合で1つ選ぶ
	private NatureItem Pick(List<NatureItem> list)
	{
		float total = 0f;
		foreach (NatureItem i in list) total += i.weight;
		float r = (float)rng.NextDouble() * total;
		foreach (NatureItem i in list)
		{
			r -= i.weight;
			if (r <= 0f) return i;
		}
		return list[list.Count - 1];
	}

	private float ItemSize(NatureItem it)
	{
		float a = Mathf.Max(0.05f, Mathf.Min(it.sizeMin, it.sizeMax)), b = Mathf.Max(a, it.sizeMax);
		return Rand(a, b);
	}

	// 透かす物: 平原・森=木、市街地=家・街灯・城壁(門)
	private void ConfigureSeeThrough(StageOccluderFader f)
	{
		Vector2 max = new Vector2(gridWidth * cellSize, gridHeight * cellSize);
		if (type == FieldType.Town)
		{
			f.Configure(Vector2.zero, max, "Houses", "Lamps", "EndWall_North", "EndWall_South");
			f.SetMode(StageOccluderFader.Mode.さえぎる物とカメラの近くの物); // 屋根がカメラの前に来ても透かす
			f.SetUnitOnlyGroups("Lamps"); // 街灯はユニットを隠すときだけ透かす
		}
		else f.Configure(Vector2.zero, max, "Trees");
	}

	// 作り直さずに、今シーンにあるステージへ StageOccluderFader を付ける
	private void AddSeeThroughToScene()
	{
		GameObject root = GameObject.Find(rootName);
		if (root == null)
		{
			Debug.LogWarning($"Field Stage Generator: シーンに {rootName} がありません。");
			return;
		}
		StageOccluderFader f = root.GetComponent<StageOccluderFader>();
		if (f == null) f = Undo.AddComponent<StageOccluderFader>(root);
		Undo.RecordObject(f, "半透明にする機能");
		ConfigureSeeThrough(f);
		EditorUtility.SetDirty(f);
		Debug.Log($"Field Stage Generator: {rootName} に、{(type == FieldType.Town ? "家" : "木")}を半透明にする機能を付けました。保存するときは「プレハブとして保存」。", root);
	}

	// Ultimate Nature – Starter のプレハブを探して、木・下草・森の小物に入れる
	private void SetupUltimateNature()
	{
		GameObject F(string n) => FindPrefab(n);
		var found = new List<string>();
		void Add(List<NatureItem> list, string name, float w, float mn, float mx, bool f = true, bool pl = true)
		{
			GameObject g = F(name);
			if (g == null) return;
			list.RemoveAll(i => i == null || i.prefab == null || i.prefab == g);
			list.Add(new NatureItem(g, w, mn, mx, f, pl));
			found.Add(name);
		}
		// 木: 針葉樹2種類(森は多め、平原は少なめ)。今の樫の木も残す
		if (oak != null && !treeItems.Exists(i => i != null && i.prefab == oak))
			treeItems.Add(new NatureItem(oak, 1f, 1f, 1f, true, true));
		Add(treeItems, "UNS_Spruce_01", 1.5f, 0.9f, 1.15f);
		Add(treeItems, "UNS_Spruce_02", 1.5f, 0.8f, 1.1f);
		// 下草: 草を多めに、花は平原多め、茂み、キノコは森だけ
		Add(plantItems, "UNS_Grass", 4f, 0.8f, 1.3f);
		Add(plantItems, "UNS_Flower", 1.5f, 0.8f, 1.1f);
		Add(plantItems, "UNS_Bush", 1f, 0.8f, 1.3f);
		Add(plantItems, "UNS_Mushroom_Patch", 0.6f, 0.8f, 1.2f, true, false);
		// 森の小物: 切り株・丸太・枝(平原でも少し)
		Add(forestPropItems, "UNS_Stump", 1f, 0.9f, 1.2f);
		Add(forestPropItems, "UNS_Log", 0.8f, 0.8f, 1.1f);
		Add(forestPropItems, "UNS_Branch", 1.2f, 0.8f, 1.2f);
		// Ultimate Nature は自前の色・揺れのシェーダーなので、下草の色の差し替えはしない
		fixPlantColor = false;
		SaveSettings();
		if (found.Count == 0)
			Debug.LogWarning("Field Stage Generator: Ultimate Nature のプレハブ(UNS_～)が見つかりませんでした。");
		else
			Debug.Log("Field Stage Generator: Ultimate Nature を設定しました: " + string.Join(", ", found) + "。「下草を緑色にする」はオフにしました。");
	}

	// 盤面の外にランダムに置く。place が false を返したらその場所は使わない
	private void Scatter(int count, float minDist, float minOutside, System.Func<Vector3, bool> place, bool remember = true, bool keepSideClear = true)
	{
		float m = marginCells * cellSize;
		float w = gridWidth * cellSize, h = gridHeight * cellSize;
		// 盤面の左右に木などを置かない帯(下草は keepSideClear=false で置ける)
		float clear = keepSideClear ? Mathf.Max(0f, type == FieldType.Forest ? forestSideClearCells : plainSideClearCells) * cellSize : 0f;
		int done = 0;
		for (int attempt = 0; attempt < count * 25 && done < count; attempt++)
		{
			Vector3 p = new Vector3(Rand(-m, w + m), groundY, Rand(-m, h + m));
			if (OutsideDistance(p.x, p.z) < minOutside * cellSize) continue;
			if (clear > 0f && p.z > -clear && p.z < h + clear && (p.x > -clear - minOutside * cellSize && p.x < 0f || p.x > w && p.x < w + clear + minOutside * cellSize)) continue;
			if (remember && TooClose(p, minDist)) continue;
			if (!place(p)) continue;
			if (remember) placed.Add(p);
			done++;
		}
	}

	// ================================================================ マップチップセット

	private void BuildChipSet()
	{
		EnsureFolder(chipFolder);
		sizeCache.Clear();
		var chips = new List<TileChipSet.Chip>();

		switch (type)
		{
			case FieldType.Town:
				{
					var wall = new TileChipSet.Chip { value = 1, note = "通行不可" };
					if (townCargoStacks && (crate != null || barrel != null))
					{
						// 盤面の中: 木箱と樽を積んだ荷物の山(3種類をランダムに)
						string folder = $"{chipFolder}/Town";
						EnsureFolder(folder);
						wall.note = "通行不可(荷物の山)";
						wall.prefab = SaveChipPrefab(CargoStack("Town_Cargo_Crates", 0), folder);
						wall.variants.Add(SaveChipPrefab(CargoStack("Town_Cargo_CrateBarrel", 1), folder));
						wall.variants.Add(SaveChipPrefab(CargoStack("Town_Cargo_Barrels", 2), folder));
						wall.randomRotate = true;
						wall.scaleJitter = 0.06f;
					}
					else
					{
						wall.note = "通行不可(石垣・家)";
						if (stoneWallChip != null)
						{
							// 市街地の壁は低い石垣にする(城の壁のままだと高すぎて盤面を隠す)
							wall.prefab = stoneWallChip;
							wall.scale = FitScale(stoneWallChip, cellSize, 1.3f * cellSize);
							wall.scale.x = wall.scale.z = 1f; // 横は1マスぴったりのまま
						}
						else if (crate != null) { wall.prefab = crate; wall.randomRotate = true; wall.scale = FitScale(crate, 0.95f * cellSize, 1.5f * cellSize); }
						if (cottage != null)
						{
							wall.bigPrefab = cottage;
							wall.bigSize = 2;
							wall.bigScale = FitScale(cottage, 1.9f * cellSize, 0f);
							wall.bigRandomRotate = true;
						}
					}
					chips.Add(wall);

					// 盤面のふち: 何も置かない / 土台+柵と街灯
					if (hideTownEdge) wall.hideOnBoardEdge = true;
					else BuildTownEdgeChips(wall);

					var obstacle = new TileChipSet.Chip { value = 2, note = "障害物(木箱・樽)", randomRotate = true, scaleJitter = 0.08f };
					obstacle.prefab = crate != null ? crate : barrel;
					if (crate != null && barrel != null) obstacle.variants.Add(barrel);
					if (obstacle.prefab != null) obstacle.scale = FitScale(obstacle.prefab, 0.82f * cellSize, 0f);
					chips.Add(obstacle);
					break;
				}
			case FieldType.Plain:
				{
					var rock = new TileChipSet.Chip { value = 1, note = "通行不可(大岩)", prefab = boulder, randomRotate = true, scaleJitter = 0.1f, hideOnBoardEdge = hideNatureEdge };
					if (boulder != null)
					{
						rock.scale = FitScale(boulder, 1.2f * cellSize, 0.95f * cellSize);
						rock.bigPrefab = boulder;
						rock.bigScale = FitScale(boulder, 2.3f * cellSize, 1.5f * cellSize);
						rock.bigRandomRotate = true;
					}
					chips.Add(rock);

					var tree = new TileChipSet.Chip { value = 2, note = "障害物(木)", prefab = oak, randomRotate = true, scaleJitter = chipTreeJitter, hideOnBoardEdge = hideNatureEdge };
					if (oak != null) tree.scale = FitScale(oak, Mathf.Max(0.2f, chipTreeSize) * cellSize, Mathf.Max(0.2f, chipTreeHeight) * cellSize);
					chips.Add(tree);
					break;
				}
			case FieldType.Forest:
				{
					var tree = new TileChipSet.Chip { value = 1, note = "通行不可(木の密集)", prefab = oak, randomRotate = true, scaleJitter = chipTreeJitter, hideOnBoardEdge = hideNatureEdge };
					if (oak != null)
					{
						tree.scale = FitScale(oak, Mathf.Max(0.2f, chipTreeSize) * cellSize, Mathf.Max(0.2f, chipTreeHeight) * cellSize);
						tree.bigPrefab = oak;
						tree.bigScale = FitScale(oak, Mathf.Max(0.2f, bigTreeSize) * cellSize, Mathf.Max(0.2f, bigTreeHeight) * cellSize);
						tree.bigRandomRotate = true;
					}
					chips.Add(tree);

					var rock = new TileChipSet.Chip { value = 2, note = "障害物(岩)", prefab = boulder, randomRotate = true, scaleJitter = 0.1f, hideOnBoardEdge = hideNatureEdge };
					if (boulder != null) rock.scale = FitScale(boulder, 1.0f * cellSize, 0.7f * cellSize);
					chips.Add(rock);
					break;
				}
		}

		string path = $"{chipFolder}/{rootName}_FieldChips.asset";
		TileChipSet set = AssetDatabase.LoadAssetAtPath<TileChipSet>(path);
		if (set == null)
		{
			set = CreateInstance<TileChipSet>();
			AssetDatabase.CreateAsset(set, path);
		}
		set.EditorSet(rootName, cellSize, chips);
		EditorUtility.SetDirty(set);
		AssetDatabase.SaveAssets();

		int registered = RegisterToScene(set);
		EditorGUIUtility.PingObject(set);
		Debug.Log($"Field Stage Generator: マップチップセット {path} を作りました" +
				  (registered > 0 ? $"(シーンの StageTileMapApplier {registered}個に登録)" : "(シーンに StageTileMapApplier がないので登録はしていません)"), set);
	}

	// 荷物の山(1マス分・原点=マスの中心の地面)。kind 0=木箱2段 1=木箱+樽 2=樽3つ+上に1つ
	private GameObject CargoStack(string name, int kind)
	{
		GameObject root = new GameObject(name);
		GameObject big = crate != null ? crate : barrel;
		GameObject small = barrel != null ? barrel : crate;

		GameObject Put(GameObject prefab, float footprint, Vector3 pos, float yaw)
		{
			GameObject g = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root.transform);
			Vector3 fit = FitScale(prefab, footprint * cellSize, 0f);
			g.transform.localScale = Vector3.Scale(prefab.transform.localScale, fit);
			g.transform.localPosition = pos;
			g.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
			return g;
		}
		float H(GameObject prefab, float footprint) => PrefabSize(prefab).y * FitScale(prefab, footprint * cellSize, 0f).y;

		float y = groundY;
		switch (kind)
		{
			case 0: // 木箱2段(上は少し小さく、ずらして回す)
				Put(big, 0.85f, new Vector3(0f, y, 0f), 0f);
				Put(big, 0.65f, new Vector3(0.05f * cellSize, y + H(big, 0.85f), -0.04f * cellSize), 18f);
				break;
			case 1: // 木箱の上に樽、脇に樽
				Put(big, 0.75f, new Vector3(-0.08f * cellSize, y, -0.06f * cellSize), 0f);
				Put(small, 0.42f, new Vector3(-0.08f * cellSize, y + H(big, 0.75f), -0.06f * cellSize), 30f);
				Put(small, 0.4f, new Vector3(0.3f * cellSize, y, 0.28f * cellSize), 75f);
				break;
			default: // 樽3つの上に1つ
				Put(small, 0.42f, new Vector3(-0.2f * cellSize, y, -0.15f * cellSize), 10f);
				Put(small, 0.42f, new Vector3(0.22f * cellSize, y, -0.12f * cellSize), 50f);
				Put(small, 0.42f, new Vector3(0f, y, 0.24f * cellSize), 95f);
				Put(small, 0.4f, new Vector3(0f, y + H(small, 0.42f), 0f), 140f);
				break;
		}
		root.transform.localScale = Vector3.one * Mathf.Max(0.1f, cargoStackSize);
		return root;
	}

	// 市街地の外周用プレハブを作って chip に登録する。
	// どれも「X方向に1マス・+Zが盤面の内側」の向きで作る(StageTileMapApplier がふちに沿って回す)
	private void BuildTownEdgeChips(TileChipSet.Chip chip)
	{
		string folder = $"{chipFolder}/Town";
		EnsureFolder(folder);
		chip.edgePrefabs = new List<GameObject>();
		float y0 = groundY;

		// 石の土台(城の壁チップを低くしたもの)
		GameObject Curb(Transform parent, float height)
		{
			if (stoneWallChip == null) return null;
			Vector3 fit = FitScale(stoneWallChip, cellSize, height);
			fit.x = fit.z = 1f;
			GameObject c = (GameObject)PrefabUtility.InstantiatePrefab(stoneWallChip, parent);
			c.transform.localScale = Vector3.Scale(stoneWallChip.transform.localScale, fit);
			return c;
		}
		float curbTop = y0 + edgeCurbHeight * cellSize;

		// A: 土台+柵(いちばん多く出るよう2つ登録)
		{
			GameObject root = new GameObject("Town_Edge_CurbFence");
			Curb(root.transform, edgeCurbHeight * cellSize);
			if (fence != null)
			{
				GameObject f = (GameObject)PrefabUtility.InstantiatePrefab(fence, root.transform);
				f.transform.localScale = Vector3.Scale(fence.transform.localScale, FitScale(fence, cellSize * 1.02f, 0f, true));
				f.transform.localPosition = new Vector3(0f, curbTop, 0f);
			}
			GameObject saved = SaveChipPrefab(root, folder);
			chip.edgePrefabs.Add(saved);
			chip.edgePrefabs.Add(saved);
		}
		// B: 少し高い石垣
		{
			GameObject root = new GameObject("Town_Edge_StoneWall");
			Curb(root.transform, 1.1f * cellSize);
			chip.edgePrefabs.Add(SaveChipPrefab(root, folder));
		}
		// C: 土台+柵+内側に樽か木箱
		{
			GameObject root = new GameObject("Town_Edge_CurbFenceBarrel");
			Curb(root.transform, edgeCurbHeight * cellSize);
			if (fence != null)
			{
				GameObject f = (GameObject)PrefabUtility.InstantiatePrefab(fence, root.transform);
				f.transform.localScale = Vector3.Scale(fence.transform.localScale, FitScale(fence, cellSize * 1.02f, 0f, true));
				f.transform.localPosition = new Vector3(0f, curbTop, -0.12f * cellSize);
			}
			GameObject small = barrel != null ? barrel : crate;
			if (small != null)
			{
				GameObject b = (GameObject)PrefabUtility.InstantiatePrefab(small, root.transform);
				b.transform.localScale = Vector3.Scale(small.transform.localScale, FitScale(small, 0.45f * cellSize, 0f));
				b.transform.localPosition = new Vector3(0.18f * cellSize, curbTop, 0.2f * cellSize);
			}
			chip.edgePrefabs.Add(SaveChipPrefab(root, folder));
		}
		// 四隅と一定間隔の柱: 街灯(Old_Town_Lantern)があればそれ、無ければ松明の柱
		if (lantern != null)
		{
			GameObject root = new GameObject("Town_Edge_Lantern");
			GameObject l = (GameObject)PrefabUtility.InstantiatePrefab(lantern, root.transform);
			float eh = Mathf.Max(0.3f, edgeLanternHeight) * Mathf.Max(0.05f, lanternSize);
			float eBase = lanternStretchPole ? Mathf.Min(eh, Mathf.Max(0.3f, lanternBaseHeight) * Mathf.Max(0.05f, lanternSize)) : eh;
			l.transform.localScale = Vector3.Scale(lantern.transform.localScale, FitHeight(lantern, eBase));
			l.transform.localRotation = Quaternion.Euler(0f, lanternYaw, 0f);
			l.transform.localPosition = new Vector3(0f, y0, 0f);
			if (lanternStretchPole) StretchPole(l, eh - eBase);
			chip.edgePostPrefab = SaveChipPrefab(root, folder);
		}
		else
		{
			GameObject post = BuildTorchPost("Town_Edge_TorchPost", Mathf.Max(0.3f, edgeLanternHeight * 0.83f));
			post.transform.position = new Vector3(0f, y0, 0f);
			chip.edgePostPrefab = SaveChipPrefab(post, folder);
		}
		chip.edgePostEvery = Mathf.Max(0, edgePostEvery);
	}

	private GameObject SaveChipPrefab(GameObject temp, string folder)
	{
		if (removeColliders)
			foreach (Collider c in temp.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
		string path = $"{folder}/{temp.name}.prefab";
		GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, path);
		DestroyImmediate(temp);
		return saved;
	}

	// 開いているシーンの StageTileMapApplier に登録する(同じフィールド名の古いセットは外す)
	private static int RegisterToScene(TileChipSet set)
	{
		int count = 0;
		foreach (StageTileMapApplier applier in Object.FindObjectsByType<StageTileMapApplier>(FindObjectsInactive.Include, FindObjectsSortMode.None))
		{
			SerializedObject so = new SerializedObject(applier);
			SerializedProperty list = so.FindProperty("chipSets");
			for (int i = list.arraySize - 1; i >= 0; i--)
			{
				var existing = list.GetArrayElementAtIndex(i).objectReferenceValue as TileChipSet;
				if (existing == null || existing == set || existing.FieldName == set.FieldName)
					list.DeleteArrayElementAtIndex(i);
			}
			list.arraySize++;
			list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = set;
			so.ApplyModifiedProperties();
			count++;
		}
		return count;
	}

	// ================================================================ 保存

	private void SaveAsPrefab()
	{
		GameObject root = GameObject.Find(rootName);
		if (root == null)
		{
			EditorUtility.DisplayDialog("Field Stage Generator", $"シーンに「{rootName}」がありません。先に生成してください。", "OK");
			return;
		}
		if (root.transform.position != Vector3.zero &&
			!EditorUtility.DisplayDialog("Field Stage Generator", "ルートの位置が(0,0,0)ではありません。グリッドとずれますが保存しますか?", "保存", "やめる"))
			return;

		EnsureFolder("Assets/Resources/Stages");
		if (saveTarget > 0)
		{
			StageVariantSave.Save(root, rootName, StageVariantSave.Targets[saveTarget], "Field Stage Generator");
			return;
		}
		string path = $"Assets/Resources/Stages/{rootName}.prefab";
		if (File.Exists(path) &&
			!EditorUtility.DisplayDialog("Field Stage Generator", $"{path} を上書きしますか?", "上書き", "やめる"))
			return;

		PrefabUtility.SaveAsPrefabAssetAndConnect(root, path, InteractionMode.UserAction);
		Debug.Log($"Field Stage Generator: 保存しました {path}", root);
	}

	// ================================================================ 補助

	// プレハブの見た目の大きさ(プレハブ本来の倍率込み)を測り、
	// 横幅 footprint(m)・高さ height(m)になる「プレハブに対する倍率」を返す。
	// height=0 なら縦横同じ倍率。alongX=true なら横幅をX方向の長さで測る(柵など)
	private static Vector3 FitScale(GameObject prefab, float footprint, float height, bool alongX = false)
	{
		Vector3 size = PrefabSize(prefab);
		float baseSize = alongX ? size.x : Mathf.Max(size.x, size.z);
		float s = footprint / Mathf.Max(0.001f, baseSize);
		float sy = height > 0f ? height / Mathf.Max(0.001f, size.y) : s;
		return new Vector3(s, sy, s);
	}

	private static readonly Dictionary<GameObject, Vector3> sizeCache = new Dictionary<GameObject, Vector3>();

	private static Vector3 PrefabSize(GameObject prefab)
	{
		if (sizeCache.TryGetValue(prefab, out Vector3 cached)) return cached;
		GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
		temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
		Vector3 size = RendererBounds(temp).size;
		DestroyImmediate(temp);
		sizeCache[prefab] = size;
		return size;
	}

	private static Bounds RendererBounds(GameObject go)
	{
		Renderer[] rs = go.GetComponentsInChildren<Renderer>();
		if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.one);
		Bounds b = rs[0].bounds;
		foreach (Renderer r in rs) b.Encapsulate(r.bounds);
		return b;
	}

	// scale はプレハブ本来の大きさに対する倍率(FitScale の結果など)
	private GameObject Spawn(GameObject prefab, Transform parent, Vector3 localPos, float yaw, Vector3 scale)
	{
		GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
		go.transform.localPosition = localPos;
		go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
		go.transform.localScale = Vector3.Scale(prefab.transform.localScale, scale);
		if (removeColliders)
			foreach (Collider c in go.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
		foreach (Transform t in go.GetComponentsInChildren<Transform>(true))
			GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
		Optimize(go, localPos);
		return go;
	}

	// 街灯の柱だけを伸ばす: モデルを「柱を伸ばす位置」で上下に分け、上の部分(ランプ・腕木)を extra だけ持ち上げる。
	// 切れ目をまたぐ面(柱の途中)だけが縦に伸びるので、ランプの形と大きさは変わらない。
	// 伸ばしたメッシュは Generated/LanternPole に保存し、同じ高さの街灯どうしで使い回す。
	private const string PoleMeshFolder = "Assets/Konno/Model/Generated/LanternPole";
	private static readonly Dictionary<string, Mesh> poleMeshCache = new Dictionary<string, Mesh>();

	private void StretchPole(GameObject root, float extraWorld)
	{
		if (root == null || Mathf.Abs(extraWorld) < 0.01f) return;
		MeshFilter[] filters = root.GetComponentsInChildren<MeshFilter>(true);
		if (filters.Length == 0) return;
		Transform rt = root.transform;
		float sy = Mathf.Max(0.0001f, Mathf.Abs(rt.lossyScale.y));
		float extra = extraWorld / sy; // root の中での長さ

		// root の中での高さの範囲 → 切る高さ
		float minY = float.MaxValue, maxY = float.MinValue;
		foreach (MeshFilter mf in filters)
		{
			if (mf.sharedMesh == null) continue;
			Matrix4x4 m = rt.worldToLocalMatrix * mf.transform.localToWorldMatrix;
			foreach (Vector3 v in mf.sharedMesh.vertices)
			{
				float y = m.MultiplyPoint3x4(v).y;
				if (y < minY) minY = y;
				if (y > maxY) maxY = y;
			}
		}
		if (maxY <= minY) return;
		float cut = minY + (maxY - minY) * lanternPoleCut;

		EnsureFolder(PoleMeshFolder);
		foreach (MeshFilter mf in filters)
		{
			Mesh src = mf.sharedMesh;
			if (src == null) continue;
			Matrix4x4 m = rt.worldToLocalMatrix * mf.transform.localToWorldMatrix;
			string key = $"{src.name}_{Mathf.RoundToInt(extra * 1000f)}_{Mathf.RoundToInt(lanternPoleCut * 100f)}";
			if (!poleMeshCache.TryGetValue(key, out Mesh mesh) || mesh == null)
			{
				Matrix4x4 inv = m.inverse;
				Vector3[] verts = src.vertices;
				for (int i = 0; i < verts.Length; i++)
				{
					Vector3 p = m.MultiplyPoint3x4(verts[i]);
					if (p.y > cut) { p.y += extra; verts[i] = inv.MultiplyPoint3x4(p); }
				}
				Mesh copy = Instantiate(src);
				copy.name = key;
				copy.vertices = verts;
				copy.RecalculateBounds();
				string safe = string.Join("_", key.Split(Path.GetInvalidFileNameChars()));
				mesh = SaveAsset(copy, $"{PoleMeshFolder}/{safe}.asset");
				poleMeshCache[key] = mesh;
			}
			mf.sharedMesh = mesh;
			MeshCollider mc = mf.GetComponent<MeshCollider>();
			if (mc != null && mc.sharedMesh == src) mc.sharedMesh = mesh;
		}
		LODGroup lod = root.GetComponent<LODGroup>();
		if (lod != null) lod.RecalculateBounds();
	}

	// 軽量化: 遠くの影を消す / 小さく見えたら描かない / 同じマテリアルをまとめて描く
	private void Optimize(GameObject go, Vector3 localPos)
	{
		Renderer[] renderers = go.GetComponentsInChildren<Renderer>(true);
		if (renderers.Length == 0) return;

		bool far = OutsideDistance(localPos.x, localPos.z) > Mathf.Max(0f, shadowRangeCells) * cellSize;
		foreach (Renderer r in renderers)
		{
			if (far) r.shadowCastingMode = ShadowCastingMode.Off;
			if (!gpuInstancing) continue;
			foreach (Material mat in r.sharedMaterials)
			{
				if (mat == null || mat.enableInstancing || !AssetDatabase.Contains(mat)) continue;
				mat.enableInstancing = true;
				EditorUtility.SetDirty(mat);
			}
		}

		if (cullSmallObjects)
		{
			// GetComponent の「見つからない」は ?? では判定できないことがあるので明示的に調べる
			LODGroup lod = go.GetComponent<LODGroup>();
			if (lod == null) lod = go.AddComponent<LODGroup>();
			lod.SetLODs(new[] { new LOD(cullScreenSize, renderers) });
			lod.RecalculateBounds();
		}
	}

	private Vector3 OnGround(Vector3 p, Terrain terrain)
	{
		if (terrain == null) return new Vector3(p.x, groundY, p.z);
		Vector3 world = terrain.transform.parent.TransformPoint(new Vector3(p.x, 0f, p.z));
		float y = terrain.SampleHeight(world) + terrain.transform.localPosition.y;
		return new Vector3(p.x, y, p.z);
	}

	// 盤面の矩形から外側へ何m離れているか(盤面内は0)
	private float OutsideDistance(float x, float z)
	{
		float w = gridWidth * cellSize, h = gridHeight * cellSize;
		float dx = Mathf.Max(-x, x - w, 0f);
		float dz = Mathf.Max(-z, z - h, 0f);
		return Mathf.Sqrt(dx * dx + dz * dz);
	}

	private bool TooClose(Vector3 p, float minDist)
	{
		float sq = minDist * minDist;
		foreach (Vector3 q in placed)
		{
			float dx = p.x - q.x, dz = p.z - q.z;
			if (dx * dx + dz * dz < sq) return true;
		}
		return false;
	}

	private float Rand(float a, float b) => a + (float)rng.NextDouble() * (b - a);

	private static float Smooth(float a, float b, float v)
	{
		float t = Mathf.Clamp01((v - a) / (b - a));
		return t * t * (3f - 2f * t);
	}

	private static Transform Child(Transform parent, string name)
	{
		GameObject go = new GameObject(name);
		go.transform.SetParent(parent, false);
		return go.transform;
	}

	private static Material SaveLitMaterial(string path, Color color, Texture tex)
	{
		Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
		if (mat == null)
		{
			Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
			mat = new Material(shader);
			AssetDatabase.CreateAsset(mat, path);
		}
		SetColor(mat, color);
		if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
		if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
		if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.15f);
		EditorUtility.SetDirty(mat);
		return mat;
	}

	private static void SetColor(Material mat, Color c)
	{
		if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
		if (mat.HasProperty("_Color")) mat.SetColor("_Color", c);
	}

	private static Mesh SaveAsset(Mesh mesh, string path)
	{
		Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
		if (existing != null)
		{
			existing.Clear();
			EditorUtility.CopySerialized(mesh, existing);
			DestroyImmediate(mesh);
			EditorUtility.SetDirty(existing);
			return existing;
		}
		AssetDatabase.CreateAsset(mesh, path);
		return mesh;
	}

	private static void EnsureFolder(string folder)
	{
		if (AssetDatabase.IsValidFolder(folder)) return;
		Directory.CreateDirectory(folder);
		AssetDatabase.Refresh();
	}
}
#endif