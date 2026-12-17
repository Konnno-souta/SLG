#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// SRPG風の城(屋内)ステージを、床・壁・絨毯・柱のプレハブから自動で組み立てるエディタ拡張。
/// メニュー: Tools > Castle Stage Generator
/// ・プレハブの大きさを自動で測って1マスに合わせる(パックの寸法が分からなくても使える)
/// ・床の明るさムラ(3段階)、中央の赤い絨毯、壁、四隅の柱、扉、壁際の小物
/// ・「プレハブとして保存」で Assets/Resources/Stages/{名前}.prefab を作る(BattleStageLoaderが読む)
/// このファイルは「Editor」という名前のフォルダの中に置くこと。
/// 生成の基準点(ルートの位置)= マス(0,0)の角。ルートは(0,0,0)に置いたまま使う。
/// </summary>
public sealed class CastleStageGenerator : EditorWindow
{
    private const string MatSuffix = "_CS";

    // ------------------------------------------------------------ 設定
    [SerializeField] private string rootName = "3D10";
    private int saveTarget = 0;

    [SerializeField] private int gridWidth = 20;
    [SerializeField] private int gridHeight = 30;
    [SerializeField] private float cellSize = 1f;
    [SerializeField] private int outerFloorCells = 2;
    [Tooltip("盤面の左右の外の床(マス)。大きくすると左右の壁が外へ離れる")]
    [SerializeField] private int floorSideCells = 5;
    [Tooltip("盤面の奥(扉側)の外の床(マス)")]
    [SerializeField] private int floorNorthCells = 4;
    [Tooltip("盤面の手前(カメラ側)の外の床(マス)")]
    [SerializeField] private int floorSouthCells = 2;
    [Tooltip("オフ: 左右・奥・手前を別々に決める。オン: 全部「盤面の外の床」と同じ")]
    [SerializeField] private bool floorSameAllSides = false;
    private int SideCells => Mathf.Max(0, floorSameAllSides ? outerFloorCells : floorSideCells);
    private int NorthCells => Mathf.Max(0, floorSameAllSides ? outerFloorCells : floorNorthCells);
    private int SouthCells => Mathf.Max(0, floorSameAllSides ? outerFloorCells : floorSouthCells);
    [SerializeField] private float floorTop = -0.03f;

    [SerializeField] private List<GameObject> floorPrefabs = new List<GameObject>();
    [SerializeField] private bool autoFitFloor = true;
    [SerializeField] private bool randomRotateFloor = true;

    [SerializeField] private GameObject wallPrefab;
    [SerializeField] private int wallSegmentCells = 2;
    [SerializeField] private float wallHeightMul = 1f;
    [SerializeField] private bool flipWall = false;
    [Tooltip("壁のモデルどうしを少し重ねて、継ぎ目のすき間(縦の黒い線)をなくす(1枚の幅に対する割合)")]
    [SerializeField, Range(0f, 0.15f)] private float wallSeamOverlap = 0.01f;
    [Tooltip("壁のモデルの左右の端(面取り・縁の黒い線)を切りそろえて、隣の壁と平らにつながるようにする(1枚の長さに対する片側の割合)")]
    [SerializeField, Range(0f, 0.12f)] private float wallTrimEnds = 0.04f;
    [Tooltip("縦に積んだ段どうしも少し重ねる(1段の高さに対する割合)")]
    [SerializeField, Range(0f, 0.1f)] private float wallRowOverlap = 0.02f;
    [Tooltip("壁の高さをメートルで決める(0 = 倍率で決める)。屋内の倍率より優先")]
    [SerializeField] private float wallHeightMeters = 0f;
    [Tooltip("高い壁は、壁のモデルを縦に積んで作る(石積みが縦に伸びない。段の境目に笠石の帯が入る)")]
    [SerializeField] private bool wallStackRows = false;
    [SerializeField] private bool wallNorth = true;
    [SerializeField] private bool wallSouth = false;
    [SerializeField] private bool wallEast = true;
    [SerializeField] private bool wallWest = true;
    [SerializeField] private GameObject doorPrefab;
    [SerializeField] private float doorOpeningCells = 2f;
    [SerializeField] private float doorSideGap = 0f;
    [SerializeField] private bool doorFitWallHeight = true;
    [SerializeField] private float doorHeightMul = 1f;
    [SerializeField] private bool doorFitWallThickness = true;
    [SerializeField] private float doorThicknessMul = 1f;
    [SerializeField, Range(-1f, 1f)] private float doorDepthAlign = 0f;
    [SerializeField] private float doorOffset = 0f;
    [Tooltip("オン: 扉の縦横比を保ったまま拡大する(装飾の多い門向け)。幅は高さから自動で決まり、左右の壁はその幅だけ空く")]
    [SerializeField] private bool doorKeepAspect = true;
    [Tooltip("縦横比を保つとき、扉の高さ = 壁の高さ × この割合")]
    [SerializeField, Range(0.3f, 1f)] private float doorHeightRatio = 0.85f;
    [Tooltip("扉の上の空いた所を、壁と同じ石でふさぐ")]
    [SerializeField] private bool doorLintel = true;
    [Tooltip("オン: 壁を扉の後ろ・上までそのまま続け、扉は壁の手前に取り付ける(扉の上も普通の壁に見える)。オフ: 壁に穴を開けて扉をはめ、上を石の板でふさぐ(以前の方式)")]
    [SerializeField] private bool doorInFrontOfWall = true;
    [Tooltip("扉の表と裏を入れ替える(飾りの付いた面が部屋側を向いていないとき)")]
    [SerializeField] private bool doorFaceFlip = false;
    [Tooltip("扉の後ろに壁と同じ石の板を置き、扉のまわり(アーチの角・左右)のすき間をふさぐ")]
    [SerializeField] private bool doorBackPanel = true;
    [Tooltip("扉の左右に柱を立て、扉と壁のつなぎ目を隠す")]
    [SerializeField] private bool doorFlankPillars = true;
    [Tooltip("扉の左右の柱の太さ(マス)")]
    [SerializeField] private float doorFlankWidthCells = 0.9f;
    [Tooltip("扉の左右の柱を扉の端からどれだけ外側に寄せるか(マス。0=柱の中心が扉の端)")]
    [SerializeField] private float doorFlankOutCells = 0.2f;


    [Tooltip("オフにすると柱(四隅・絨毯の両側)を1本も置かない")]
    [SerializeField] private bool placePillars = true;
    [SerializeField] private GameObject pillarPrefab;
    [SerializeField] private float pillarSizeCells = 0.8f;
    [SerializeField] private bool cornerPillars = true;
    [SerializeField] private bool interiorPillars = false;
    [Tooltip("絨毯の両側の柱のマスを通行不可にする(GridObstacle を付ける)")]
    [SerializeField] private bool pillarBlocksMovement = true;
    [Tooltip("絨毯の両側の柱に、物理の当たり判定(BoxCollider)も付ける。マスのクリックを邪魔するときはオフ")]
    [SerializeField] private bool pillarCollider = false;
    [SerializeField] private int pillarSpacing = 4;
    [SerializeField] private int pillarDistanceFromCarpet = 2;
    [Tooltip("四隅の柱を壁と同じ高さにする(壁の角のすき間・壁の切れ端をふさぐ)")]
    [SerializeField] private bool cornerPillarFullHeight = true;
    [Tooltip("四隅の柱の太さ(壁の厚みに対する倍率)。角のすき間が見えるときは大きく")]
    [SerializeField] private float cornerPillarThickMul = 1.4f;
    [Tooltip("絨毯の両側の柱の高さ(m)。0 = モデルのまま")]
    [SerializeField] private float interiorPillarHeight = 0f;
    [Tooltip("手前(カメラ側)の柱の高さ(m)。0 = 上と同じ。ユニットが隠れるときに低くする")]
    [SerializeField] private float frontPillarHeight = 0f;
    [Tooltip("手前の柱とみなす範囲(盤面の手前から何マスまで)")]
    [SerializeField] private int frontPillarRangeCells = 10;
    [Tooltip("柱ごとの高さ(X,Y=柱のマス座標、Z=高さm)。生成ログに柱のマス座標が出ます")]
    [SerializeField] private List<Vector3> pillarHeightOverrides = new List<Vector3>();

    [SerializeField] private bool carpet = true;
    [SerializeField] private int carpetWidthCells = 2;
    [SerializeField] private Color carpetColor = new Color(0.55f, 0.07f, 0.08f);
    [SerializeField] private Color carpetBorderColor = new Color(0.85f, 0.65f, 0.2f);

    [SerializeField] private List<GameObject> wallProps = new List<GameObject>();
    [SerializeField] private int propEverySegments = 2;
    [SerializeField] private float propHeight = 0f;
    [SerializeField] private float propScale = 1f;
    [SerializeField] private bool torchFire = true;
    [SerializeField] private Vector3 flameOffset = Vector3.zero;
    [SerializeField] private float flameSize = 1f;
    [SerializeField] private bool torchLights = true;
    [SerializeField] private int lightEveryTorches = 1;

    // 屋内の壁飾りの並べ方(松明・垂れ幕・付け柱を、壁ごとに左右対称・等間隔にそろえる)
    public enum TorchPlacement { 付け柱に付ける, 垂れ幕の両側, 壁に等間隔 }
    [Tooltip("屋内の松明の付け方。付け柱に付ける=柱ごとに1本。垂れ幕の両側=垂れ幕を2本で挟む。壁に等間隔=以前の方式")]
    [SerializeField] private TorchPlacement torchPlacement = TorchPlacement.付け柱に付ける;
    [Tooltip("扉の左右の柱にも松明を付ける")]
    [SerializeField] private bool torchesOnDoorFlank = true;
    [Tooltip("垂れ幕の両側に付けるとき、垂れ幕の端から松明までの距離(マス)")]
    [SerializeField] private float torchBannerGap = 0.5f;
    [Tooltip("扉のある壁にも垂れ幕を掛ける(扉の真上には掛けない)")]
    [SerializeField] private bool bannersOnDoorWall = true;
    [Tooltip("垂れ幕の中心の高さ(壁の高さに対する割合)")]
    [SerializeField, Range(0.3f, 0.9f)] private float bannerCenterRatio = 0.66f;
    [Tooltip("垂れ幕の幅(マス)")]
    [SerializeField] private float bannerWidthCells = 1.1f;

    [SerializeField] private bool tint = true;
    [SerializeField] private Color floorTint = new Color(1.2f, 1.15f, 1.05f);
    [SerializeField] private Color wallTint = new Color(1.1f, 1.05f, 1f);
    [SerializeField] private float floorVariation = 0.12f;
    [SerializeField] private float variationScale = 5f;
    [SerializeField] private string outputFolder = "Assets/Konno/CastleMaterials";

    // 障害物の壁(盤面内。通行不可になる)
    [System.Serializable]
    private sealed class ObstacleSpec
    {
        [Tooltip("左下(手前・左)のマス")] public Vector2Int cell = new Vector2Int(2, 10);
        [Tooltip("横(X)×縦(Z)のマス数")] public Vector2Int size = new Vector2Int(3, 2);
        [Tooltip("壁の高さ(部屋の壁に対する倍率)")] public float heightMul = 1f;
    }
    [SerializeField] private List<ObstacleSpec> obstacles = new List<ObstacleSpec> { new ObstacleSpec() };
    [SerializeField] private bool obstacleCollider = true;

    // マップチップ(タイル配置CSV用)
    [SerializeField] private string chipFolder = "Assets/Konno/MapChips";
    [SerializeField] private float chipWallHeightMul = 1f;
    [SerializeField] private float chipObstacleHeightMul = 0.45f;
    [Tooltip("オン: 盤面のふち(CSVの外周の1・2)にはチップを置かない(通れないのはCSVどおり)")]
    [SerializeField] private bool hideChipsOnBoardEdge = true;

    // 外周(カメラに映る部屋の外側)
    [SerializeField] private bool buildOuter = true;
    [SerializeField] private int outerMarginCells = 12;
    [SerializeField] private int outerTileCells = 2;
    [SerializeField] private Color outerTint = new Color(0.78f, 0.75f, 0.72f);
    [SerializeField] private bool outerFloorWhereNoWall = true;
    [SerializeField] private bool voidGround = true;

    // 屋内の増築(壁の外が暗闇だけにならないように)
    [Tooltip("左右の壁の外に、簡単な小部屋(倉庫・書庫・武器庫・宝物庫)を並べる")]
    [SerializeField] private bool annexRooms = true;
    [Tooltip("小部屋の奥行き(マス)")]
    [SerializeField] private float annexDepthCells = 12f;
    [Tooltip("小部屋の外壁を立てる(オフ=床が暗闇に溶けて、奥行きが出る)")]
    [SerializeField] private bool annexOuterWall = false;
    [Tooltip("小部屋どうしの仕切り壁を立てる")]
    [SerializeField] private bool annexPartitions = false;
    [Tooltip("小部屋の奥(扉側)の端の壁を立てる")]
    [SerializeField] private bool annexEndWall = true;
    [Tooltip("増築部分に柱の列を並べる(奥行きが分かりやすくなる)")]
    [SerializeField] private bool annexColumns = true;
    [Tooltip("柱の列の間隔(マス)")]
    [SerializeField] private float annexColumnSpacing = 4f;
    [Tooltip("床を奥ほど暗くする(暗闇に溶ける)")]
    [SerializeField] private bool annexFadeFloor = true;
    [Tooltip("小部屋1つの長さの目安(マス)。大広間の付け柱の位置で区切る")]
    [SerializeField] private float annexRoomCells = 8f;
    [Tooltip("小部屋の仕切り壁の出入口の幅(マス)")]
    [SerializeField] private float annexDoorCells = 2f;
    [Tooltip("小部屋に家具を置く")]
    [SerializeField] private bool annexFurniture = true;
    [Tooltip("手前(カメラ側)に前室を増築し、絨毯をその先の下り階段まで続ける")]
    [SerializeField] private bool southHall = true;
    [Tooltip("前室の奥行き(マス)")]
    [SerializeField] private float southHallCells = 6f;
    [Tooltip("前室の先に下り階段を付ける")]
    [SerializeField] private bool southHallStairs = true;
    [SerializeField] private Color voidColor = new Color(0.06f, 0.055f, 0.05f);

    // 屋内(城の中の広間)
    [Tooltip("オン: 城の中の広間として作る(壁の外は暗闇、壁を高く、付け柱と垂れ幕、手前に列柱、黒いもや)\nオフ: 屋外(壁の向こうに城の棟・塔、手前にテラスと大階段)")]
    [SerializeField] private bool interiorMode = true;
    [Tooltip("屋内のとき、壁の高さに掛ける倍率")]
    [SerializeField] private float interiorWallBoost = 1.8f;
    [SerializeField] private Color interiorDarkColor = new Color(0.015f, 0.015f, 0.02f);
    [Tooltip("壁沿いに付け柱と垂れ幕を交互に並べる")]
    [SerializeField] private bool wallPilasters = true;
    [SerializeField] private bool wallBanners = true;
    [SerializeField] private Color bannerColor = new Color(0.5f, 0.06f, 0.08f);
    [Tooltip("垂れ幕に使うモデル(空なら、色の板で作る)")]
    [SerializeField] private GameObject bannerPrefab;
    [Tooltip("垂れ幕のモデルの表裏を入れ替える(紋章が壁を向いてしまうとき)")]
    [SerializeField] private bool bannerFaceFlip = false;
    [Tooltip("垂れ幕のモデルの大きさの倍率(高さは「垂れ幕の長さ」×この倍率。縦横比はモデルのまま)")]
    [SerializeField] private float bannerModelScale = 1f;
    [SerializeField] private int pilasterSpacingCells = 8;
    [SerializeField] private int bannerSpacingCells = 8;
    [Tooltip("垂れ幕の長さ(壁の高さに対する割合)")]
    [SerializeField, Range(0.15f, 0.6f)] private float bannerHeightRatio = 0.32f;
    [Tooltip("壁のない手前に、柱の列(列柱)を立てる。カメラ側の盤面を隠しやすいので初期値はオフ")]
    [SerializeField] private bool frontColonnade = false;
    [SerializeField] private Color interiorFogColor = new Color(0.02f, 0.02f, 0.025f);
    [SerializeField] private float interiorFogStart = 22f;
    [SerializeField] private float interiorFogEnd = 60f;
    [Tooltip("カメラが壁より外に出たら、その辺の壁と壁際の飾りを半透明にする(StageWallFader)")]
    [SerializeField] private bool fadeWallsFromOutside = true;

    // 城の家具(屋内のとき。盤面の外の床=壁際に置くので、ユニットの移動には関係しない)
    [Tooltip("盤面の外の床(壁際)に、本棚・武器立て・宝箱・燭台・木箱・樽・飾り甲冑を置く")]
    [SerializeField] private bool furniture = true;
    [SerializeField] private GameObject bookshelfPrefab;
    [SerializeField] private GameObject weaponRackPrefab;
    [SerializeField] private GameObject chestPrefab;
    [SerializeField] private GameObject candelabraPrefab;
    [SerializeField] private GameObject cratePrefab;
    [SerializeField] private GameObject barrelPrefab;
    [Tooltip("家具の高さ(m)")]
    [SerializeField] private float bookshelfHeight = 2.4f;
    [SerializeField] private float weaponRackHeight = 1.9f;
    [SerializeField] private float chestHeight = 0.7f;
    [SerializeField] private float candelabraHeight = 1.9f;
    [SerializeField] private float crateHeight = 0.85f;
    [SerializeField] private float barrelHeight = 1.0f;
    [Tooltip("奥の壁(扉側)の何割までを書庫(本棚)、残りを武器庫(武器立て)にするか")]
    [SerializeField, Range(0f, 1f)] private float libraryRatio = 0.5f;
    [Tooltip("付け柱の間1区画に置く本棚の数")]
    [SerializeField, Range(0, 4)] private int shelvesPerBay = 2;
    [Tooltip("付け柱の間1区画に置く武器立ての数")]
    [SerializeField, Range(0, 3)] private int racksPerBay = 2;
    [Tooltip("扉の両側に燭台を立てる")]
    [SerializeField] private bool doorCandelabra = true;
    [Tooltip("絨毯の入口(手前)の両側に燭台を立てる")]
    [SerializeField] private bool entranceCandelabra = true;
    [Tooltip("扉の両側の燭台に小さな灯り(Point Light)を付ける")]
    [SerializeField] private bool candelabraLight = true;
    [Tooltip("奥の隅に宝箱を置く")]
    [SerializeField] private bool cornerChests = true;
    [Tooltip("手前の隅に木箱と樽を積む")]
    [SerializeField] private bool cornerStorage = true;
    public enum BarrelLayout { 手前の隅, 武器立ての横, 隅と武器立ての横, 置かない }
    [Tooltip("樽をどこに置くか")]
    [SerializeField] private BarrelLayout barrelLayout = BarrelLayout.手前の隅;
    [Tooltip("手前の隅1か所あたりの樽の数")]
    [SerializeField, Range(0, 6)] private int barrelsPerCorner = 2;
    [Tooltip("隅の樽の並べ方: オン=壁沿いに1列、オフ=木箱の横に寄せて固める")]
    [SerializeField] private bool barrelRow = false;
    [Tooltip("隅の樽の位置をずらす(マス。X=壁から内側へ、Y=奥へ)")]
    [SerializeField] private Vector2 barrelCornerOffset = Vector2.zero;
    [Tooltip("樽どうしのすき間(m)")]
    [SerializeField] private float barrelGap = 0.05f;
    [Tooltip("武器立ての横に置く樽の数(武器立ての列の両端に置く)")]
    [SerializeField, Range(0, 2)] private int barrelsBesideRacks = 1;
    [Tooltip("自由に置く樽(マス座標・小数可。(0,0)=盤面の左手前のマス。盤面の外はマイナスや幅以上の値)")]
    [SerializeField] private List<Vector2> extraBarrels = new List<Vector2>();

    [Tooltip("扉の燭台: 扉の端からの距離(マス)")]
    [SerializeField] private float doorCandleFromDoor = 0.75f;
    [Tooltip("扉の燭台: 奥の壁からの距離(マス)")]
    [SerializeField] private float doorCandleFromWall = 0.6f;
    [Tooltip("入口の燭台: 絨毯の端からの距離(マス)")]
    [SerializeField] private float entranceCandleFromCarpet = 0.5f;
    [Tooltip("入口の燭台: 奥行きの位置(マス座標。-0.5=盤面のすぐ手前、マイナスほど手前)")]
    [SerializeField] private float entranceCandleZ = -0.5f;
    [Tooltip("付け柱・松明などと重なるとき、燭台の位置を自動で少しずらす(オフ=指定の位置にそのまま置く)")]
    [SerializeField] private bool candleAutoShift = true;
    [Tooltip("入口の燭台にも灯りを付ける")]
    [SerializeField] private bool entranceCandleLight = false;
    [SerializeField] private float candleLightRange = 5f;
    [SerializeField] private float candleLightIntensity = 1.6f;
    [SerializeField] private Color candleLightColor = new Color(1f, 0.72f, 0.4f);
    [Tooltip("自由に置く燭台(マス座標・小数可。向きは部屋の中央を向く)")]
    [SerializeField] private List<Vector2> extraCandelabras = new List<Vector2>();

    // 飾り甲冑(Tripo の Castle_Armor)
    [SerializeField] private GameObject armorPrefab;
    [Tooltip("甲冑の高さ(m)。台座も含む")]
    [SerializeField] private float armorHeight = 2.2f;
    [Tooltip("扉の両側に甲冑を立てる(扉の燭台より外側)")]
    [SerializeField] private bool doorArmor = true;
    [Tooltip("扉の甲冑: 扉の端からの距離(マス)")]
    [SerializeField] private float doorArmorFromDoor = 1.8f;
    [Tooltip("扉の甲冑: 奥の壁からの距離(マス)")]
    [SerializeField] private float doorArmorFromWall = 0.55f;
    [Tooltip("武器庫(左右の壁の手前側の区画)で、武器立ての列の真ん中に甲冑を立てる")]
    [SerializeField] private bool armoryArmor = false;
    public enum ArmorBays { 武器庫だけ, 書庫だけ, 全部の区画 }
    [Tooltip("左右の壁の、どの区画の真ん中に甲冑を立てるか")]
    [SerializeField] private ArmorBays armorBays = ArmorBays.武器庫だけ;
    [Tooltip("扉の片側に並べる甲冑の数(0=置かない)")]
    [SerializeField, Range(0, 4)] private int doorArmorCount = 1;
    [Tooltip("扉の甲冑を2体以上並べるときの間隔(マス)")]
    [SerializeField] private float doorArmorSpacing = 0.6f;
    [Tooltip("左右の壁の区画に立てる甲冑の数(区画ごと)")]
    [SerializeField, Range(1, 4)] private int armorPerBay = 1;
    [Tooltip("区画の甲冑を2体以上並べるときの間隔(マス)")]
    [SerializeField] private float armorSpacing = 0.6f;
    [Tooltip("何区画ごとに甲冑を立てるか(1=全部、2=1つおき)。左右の壁は同じ区画にそろう")]
    [SerializeField, Range(1, 4)] private int armorEveryBays = 1;
    [Tooltip("区画の甲冑を壁から離す(マス)")]
    [SerializeField] private float armorFromWall = 0f;
    [Tooltip("区画の甲冑を壁沿いにずらす(マス。+で奥へ)。ずらすと武器立て・本棚も一緒に動く")]
    [SerializeField] private float armorAlongOffset = 0f;
    [Tooltip("壁の外の小部屋(武器庫)に立てる甲冑の数")]
    [SerializeField, Range(0, 3)] private int annexArmorCount = 1;
    [Tooltip("いちばん手前の区画(隅の木箱・樽がある区画)にも甲冑を立てる")]
    [SerializeField] private bool armorInStorageBay = true;
    [Tooltip("武器庫に武器立てを置く(オフにしても甲冑は立つ)")]
    [SerializeField] private bool weaponRacks = true;
    [Tooltip("武器庫の甲冑と武器立ての間のすき間(マス)")]
    [SerializeField] private float armorRackGap = 0.35f;
    [Tooltip("自由に置く甲冑(X,Y=マス座標・小数可、Z=向き(度)。0=手前を向く)")]
    [SerializeField] private List<Vector3> extraArmors = new List<Vector3>();
    [Tooltip("甲冑だけ向きを回す(度)。モデルの正面が壁を向いてしまうときは 180")]
    [SerializeField] private float armorYawOffset = 0f;

    [Tooltip("手前の隅: 床に並べる木箱の数(壁沿いに奥へ)")]
    [SerializeField, Range(0, 6)] private int crateFloorCount = 2;
    [Tooltip("手前の隅: 上に積む木箱の数")]
    [SerializeField, Range(0, 5)] private int crateTopCount = 1;
    [Tooltip("手前の隅の木箱の位置をずらす(マス。X=壁から内側へ、Y=奥へ)")]
    [SerializeField] private Vector2 crateCornerOffset = Vector2.zero;
    [Tooltip("木箱の向きのばらつき(度)")]
    [SerializeField] private float crateTwist = 5f;
    [Tooltip("自由に置く木箱(X,Y=マス座標・小数可、Z=積む段数 1〜4)")]
    [SerializeField] private List<Vector3> extraCrates = new List<Vector3>();
    [Tooltip("奥の隅の宝箱の位置をずらす(マス。X=隅から扉の方へ、Y=手前へ)")]
    [SerializeField] private Vector2 chestCornerOffset = Vector2.zero;
    [Tooltip("自由に置く宝箱(X,Y=マス座標・小数可、Z=向き(度)。0=手前を向く)")]
    [SerializeField] private List<Vector3> extraChests = new List<Vector3>();

    [Tooltip("家具の表と裏を入れ替える(正面が壁を向いてしまうとき)")]
    [SerializeField] private bool furnitureFaceFlip = false;

    // 外周の建築(屋外のとき。壁の向こうが平らな面に見えないように)
    [Tooltip("壁の上に胸壁、壁の向こうに城の棟(屋根付き)と塔を建てる")]
    [SerializeField] private bool castleSkyline = true;
    [SerializeField] private float hallHeightMin = 2.5f;
    [SerializeField] private float hallHeightMax = 6f;
    [SerializeField] private Color castleRoofColor = new Color(0.22f, 0.27f, 0.38f);
    [Tooltip("壁のない手前に、手すりのテラスと下りの大階段を作る")]
    [SerializeField] private bool southTerrace = true;
    [SerializeField] private int terraceCells = 3;
    [SerializeField] private int stairSteps = 10;
    [Tooltip("ステージにもやを付ける(StageAtmosphere)。遠くの外周をかすませる")]
    [SerializeField] private bool castleFog = true;
    [SerializeField] private Color castleFogColor = new Color(0.6f, 0.62f, 0.66f);
    [SerializeField] private float castleFogStart = 30f;
    [SerializeField] private float castleFogEnd = 80f;

    [SerializeField] private bool removeColliders = true;
    [SerializeField] private int seed = 1;

    private Vector2 scroll;

    // 設定の保存・読み込み(この欄の値自体は設定に含めない)
    private const string PresetFolder = "Assets/Konno/StagePresets";
    private const string LastSettingsPath = "UserSettings/CastleStageGenerator_Last.json";
    private const string GeneratorId = "CastleStageGenerator";
    [System.NonSerialized] private GameObject loadFromStage;
    [System.NonSerialized] private int presetIndex;
    [System.NonSerialized] private string pendingSettingsJson;
    private readonly Dictionary<string, Material> materialCache = new Dictionary<string, Material>();

    /// <summary>Castle Door Builder が、作った城門を「扉」欄に入れるために呼ぶ。</summary>
    public void SetDoorPrefab(GameObject prefab)
    {
        doorPrefab = prefab;
        Repaint();
    }

    [MenuItem("Tools/Castle Stage Generator")]
    private static void Open() => GetWindow<CastleStageGenerator>("Castle Stage Generator");

    // ------------------------------------------------------------ 設定の保存・読み込み

    // ウィンドウを開いたら、前回の設定を自動で戻す / 閉じるときに自動で覚える
    // 開いた直後(OnEnable の中)はウィンドウの土台ができていないので、読み込みは少し後にずらす
    private static bool creatingTemp;      // 読み込み用の一時インスタンスを作っている最中
    [System.NonSerialized] private bool isTemp;

    private void OnEnable()
    {
        if (creatingTemp) return;
        EditorApplication.delayCall += LoadLastSettingsDeferred;
    }

    private void LoadLastSettingsDeferred()
    {
        if (this == null || isTemp || !File.Exists(LastSettingsPath)) return;
        try
        {
            LoadSettingsJson(File.ReadAllText(LastSettingsPath), false);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"Castle Stage Generator: 前回の設定を読み込めませんでした({LastSettingsPath} を消すと直ります): {e.Message}");
        }
    }

    private void OnDisable()
    {
        if (isTemp) return;
        EditorApplication.delayCall -= LoadLastSettingsDeferred;
        SaveLastSettings(SettingsJson());
    }

    private string SettingsJson() => StripWindowKeys(EditorJsonUtility.ToJson(this, true));

    // EditorWindow 自体の内部の値(m_ で始まる: 位置・大きさ・親ウィンドウなど)を JSON から取り除く。
    // これを読み込むとウィンドウが壊れることがあるので、ツールの設定だけを残す。
    private static string StripWindowKeys(string json)
    {
        int i = json.IndexOf('{');
        if (i < 0) return json;
        return FilterObject(json, i, out _);
    }

    private static string FilterObject(string s, int start, out int end)
    {
        StringBuilder sb = new StringBuilder("{");
        int i = start + 1;
        bool first = true;
        end = s.Length;
        while (i < s.Length)
        {
            i = SkipWs(s, i);
            if (i >= s.Length) break;
            char ch = s[i];
            if (ch == '}') { end = i + 1; break; }
            if (ch == ',') { i++; continue; }
            if (ch != '"') { i++; continue; }
            int ke = SkipString(s, i);
            string key = s.Substring(i + 1, ke - i - 2);
            i = SkipWs(s, ke);
            if (i < s.Length && s[i] == ':') i++;
            i = SkipWs(s, i);
            int vs = i;
            string value;
            if (key == "MonoBehaviour" && i < s.Length && s[i] == '{') value = FilterObject(s, i, out i);
            else { i = SkipValue(s, i); value = s.Substring(vs, i - vs); }
            if (key.StartsWith("m_")) continue;
            sb.Append(first ? "\n    \"" : ",\n    \"").Append(key).Append("\": ").Append(value);
            first = false;
        }
        sb.Append("\n}");
        return sb.ToString();
    }

    private static int SkipWs(string s, int i)
    {
        while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
        return i;
    }

    // s[i] は '"'。閉じ '"' の次の位置を返す
    private static int SkipString(string s, int i)
    {
        i++;
        while (i < s.Length && s[i] != '"') { if (s[i] == '\\') i++; i++; }
        return i + 1;
    }

    private static int SkipValue(string s, int i)
    {
        if (i >= s.Length) return i;
        if (s[i] == '"') return SkipString(s, i);
        if (s[i] == '{' || s[i] == '[')
        {
            int depth = 0;
            while (i < s.Length)
            {
                char c = s[i];
                if (c == '"') { i = SkipString(s, i); continue; }
                if (c == '{' || c == '[') depth++;
                else if (c == '}' || c == ']') { depth--; if (depth == 0) return i + 1; }
                i++;
            }
            return i;
        }
        while (i < s.Length && s[i] != ',' && s[i] != '}' && s[i] != ']') i++;
        return i;
    }

    private static void SaveLastSettings(string json)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LastSettingsPath));
            File.WriteAllText(LastSettingsPath, json);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning($"Castle Stage Generator: 前回の設定を保存できませんでした: {e.Message}");
        }
    }

    // JSON の設定を読み込む。JSON に無い項目(古い設定にない新しい項目)は今の値のまま。
    // ウィンドウ自体には JSON を直接流し込まない(ウィンドウ内部の値が壊れてタブの描画でエラーになるため)。
    // 表に出さない一時インスタンスに読み込んでから、設定の項目だけを SerializedObject でコピーする。
    private void LoadSettingsJson(string json, bool undo)
    {
        if (string.IsNullOrEmpty(json)) return;
        CastleStageGenerator temp;
        creatingTemp = true;
        try { temp = CreateInstance<CastleStageGenerator>(); }
        finally { creatingTemp = false; }
        temp.isTemp = true;
        temp.hideFlags = HideFlags.HideAndDontSave;
        try
        {
            EditorJsonUtility.FromJsonOverwrite(SettingsJson(), temp);          // まず今の値
            EditorJsonUtility.FromJsonOverwrite(StripWindowKeys(json), temp);   // その上に読み込む値

            SerializedObject src = new SerializedObject(temp);
            SerializedObject dst = new SerializedObject(this);
            dst.Update();
            SerializedProperty it = src.GetIterator();
            bool enter = true;
            while (it.Next(enter))
            {
                enter = false;
                if (it.name.StartsWith("m_")) continue;       // ウィンドウ自体の値は触らない
                if (dst.FindProperty(it.name) == null) continue;
                dst.CopyFromSerializedProperty(it);
            }
            if (undo) dst.ApplyModifiedProperties();
            else dst.ApplyModifiedPropertiesWithoutUndo();
        }
        finally
        {
            DestroyImmediate(temp);
        }
        materialCache.Clear();
        Repaint();
    }

    private static string[] PresetFiles()
    {
        if (!Directory.Exists(PresetFolder)) return new string[0];
        string[] files = Directory.GetFiles(PresetFolder, "*.json");
        System.Array.Sort(files);
        return files;
    }

    private void SettingsGUI(SerializedObject so)
    {
        Header("設定の保存・読み込み");
        EditorGUILayout.HelpBox(
            "前回の設定はウィンドウを閉じても自動で残ります。\n" +
            "生成したステージにも設定が記録されるので、ステージを入れて読み込めば同じ設定に戻せます。",
            MessageType.None);

        // 生成済みのステージから
        using (new EditorGUILayout.HorizontalScope())
        {
            loadFromStage = (GameObject)EditorGUILayout.ObjectField("ステージから読み込む", loadFromStage, typeof(GameObject), true);
            using (new EditorGUI.DisabledScope(loadFromStage == null))
            {
                if (GUILayout.Button("読み込む", GUILayout.Width(70)))
                {
                    StageGeneratorSettings st = loadFromStage.GetComponentInChildren<StageGeneratorSettings>(true);
                    if (st == null || string.IsNullOrEmpty(st.Json))
                        EditorUtility.DisplayDialog("Castle Stage Generator",
                            "このステージには設定が記録されていません(この機能を入れる前に生成したステージです)。\n一度「生成」し直すと記録されます。", "OK");
                    else
                    {
                        if (st.Generator != GeneratorId)
                            Debug.LogWarning($"Castle Stage Generator: このステージは {st.Generator} で作られたものです。読み込める項目だけ読み込みます。");
                        LoadSettingsJson(st.Json, true);
                        so.Update();
                        Debug.Log($"Castle Stage Generator: {loadFromStage.name} の設定を読み込みました({st.GeneratedAt} に生成)。");
                    }
                }
            }
        }

        // 名前を付けたプリセット(Assets/Konno/StagePresets/*.json。git で共有できる)
        string[] files = PresetFiles();
        using (new EditorGUILayout.HorizontalScope())
        {
            if (files.Length == 0)
                EditorGUILayout.LabelField("プリセット", "(まだありません)");
            else
            {
                string[] names = System.Array.ConvertAll(files, f => Path.GetFileNameWithoutExtension(f));
                presetIndex = Mathf.Clamp(presetIndex, 0, files.Length - 1);
                presetIndex = EditorGUILayout.Popup("プリセット", presetIndex, names);
                if (GUILayout.Button("読み込む", GUILayout.Width(70)))
                {
                    LoadSettingsJson(File.ReadAllText(files[presetIndex]), true);
                    so.Update();
                    Debug.Log($"Castle Stage Generator: プリセット「{names[presetIndex]}」を読み込みました。");
                }
            }
            if (GUILayout.Button("名前を付けて保存", GUILayout.Width(120)))
            {
                EnsureFolder(PresetFolder);
                string path = EditorUtility.SaveFilePanelInProject("設定をプリセットとして保存", rootName, "json",
                    "保存する名前を入れてください", PresetFolder);
                if (!string.IsNullOrEmpty(path))
                {
                    File.WriteAllText(path, SettingsJson());
                    AssetDatabase.ImportAsset(path);
                    files = PresetFiles();
                    presetIndex = System.Math.Max(0, System.Array.IndexOf(files, path));
                    Debug.Log($"Castle Stage Generator: 設定を保存しました {path}");
                }
            }
        }
    }

    // ------------------------------------------------------------ GUI

    private void OnGUI()
    {
        SerializedObject so = new SerializedObject(this);
        so.Update();
        scroll = EditorGUILayout.BeginScrollView(scroll);

        SettingsGUI(so);

        Header("ステージ");
        Prop(so, "rootName", "プレハブ名(CSVの3D_Name)");
        saveTarget = EditorGUILayout.Popup(new GUIContent("保存先", "共通(ベース)=3D10.prefab / 6など=3D10_Stage6.prefab(ステージ別)"), saveTarget, StageVariantSave.Targets);
        Prop(so, "gridWidth", "Width(マス)");
        Prop(so, "gridHeight", "Height(マス)");
        Prop(so, "cellSize", "Cell Size");
        Prop(so, "floorSameAllSides", "盤面の外の床を全部同じ幅にする");
        if (floorSameAllSides) Prop(so, "outerFloorCells", "盤面の外の床(マス)");
        else
        {
            Prop(so, "floorSideCells", "  左右の外の床(マス。壁までの距離)");
            Prop(so, "floorNorthCells", "  奥の外の床(マス)");
            Prop(so, "floorSouthCells", "  手前の外の床(マス)");
        }
        Prop(so, "floorTop", "床の上面の高さ(m)");

        Header("床");
        Prop(so, "floorPrefabs", "床タイルのプレハブ(複数可)");
        Prop(so, "autoFitFloor", "1マスの大きさに自動で合わせる");
        Prop(so, "randomRotateFloor", "90度単位でランダムに回す");

        Header("壁(南=カメラ側は初期値オフ)");
        Prop(so, "wallPrefab", "壁のプレハブ");
        Prop(so, "wallSegmentCells", "壁1枚の長さ(マス)");
        Prop(so, "wallHeightMul", "壁の高さ(倍率)");
        Prop(so, "flipWall", "壁の表裏を反転");
        Prop(so, "wallTrimEnds", "壁の端を切りそろえる量(継ぎ目の線・欠けが見えるとき)");
        Prop(so, "wallSeamOverlap", "壁の継ぎ目を重ねる量(すき間が見えるとき)");
        Prop(so, "wallRowOverlap", "積んだ段の継ぎ目を重ねる量");
        Prop(so, "wallHeightMeters", "壁の高さ(m。0=倍率で決める)");
        Prop(so, "wallStackRows", "高い壁はモデルを縦に積む");
        if (GUILayout.Button("Siro_Kabe を壁にする"))
        {
            GameObject kabe = FindPrefabByName("Siro_Kabe");
            if (kabe == null)
                Debug.LogWarning("Castle Stage Generator: Siro_Kabe のプレハブが見つかりません。先に Tools > SLG > Meshyモデルを一括でプレハブにする を実行してください。");
            else
            {
                Undo.RecordObject(this, "Siro_Kabe を壁にする");
                wallPrefab = kabe;
                wallSegmentCells = 2;
                wallStackRows = true;
                if (wallHeightMeters <= 0f) wallHeightMeters = 6f;
                so.Update();
                Debug.Log("Castle Stage Generator: 壁を Siro_Kabe にしました(壁1枚=2マス、高さ6m、縦に積む)。「生成」で反映されます。マップチップも作り直すと、盤面内の壁も同じ石になります。");
            }
        }
        Prop(so, "wallNorth", "北(奥)");
        Prop(so, "wallEast", "東(右)");
        Prop(so, "wallWest", "西(左)");
        Prop(so, "wallSouth", "南(手前)");
        Prop(so, "doorPrefab", "扉(北の壁の中央。任意)");
        if (GUILayout.Button("Celestial Gate を扉にする"))
        {
            GameObject gate = FindPrefabByName("Celestial_Gate");
            if (gate == null)
                Debug.LogWarning("Castle Stage Generator: Celestial_Gate のプレハブが見つかりません。先に FBX を Props に入れて「Meshyモデルを一括でプレハブにする」を実行してください。");
            else
            {
                Undo.RecordObject(this, "Celestial Gate を扉にする");
                doorPrefab = gate;
                doorKeepAspect = true;
                so.Update();
            }
        }
        Prop(so, "doorKeepAspect", "扉の縦横比を保つ(装飾の多い門向け)");
        if (doorKeepAspect)
        {
            Prop(so, "doorHeightRatio", "扉の高さ(壁の高さに対する割合)");
            Prop(so, "doorInFrontOfWall", "壁を扉の後ろまで続け、扉は手前に付ける");
            if (!doorInFrontOfWall) Prop(so, "doorLintel", "扉の上を石でふさぐ");
            Prop(so, "doorFaceFlip", "扉の表裏を入れ替える");
            Prop(so, "doorBackPanel", "扉のまわりのすき間を石の板でふさぐ");
            Prop(so, "doorFlankPillars", "扉の左右に柱を立てる");
            if (doorFlankPillars)
            {
                Prop(so, "doorFlankWidthCells", "  柱の太さ(マス)");
                Prop(so, "doorFlankOutCells", "  柱を外側に寄せる量(マス)");
            }
        }
        if (GUILayout.Button("城門を作る(Castle Door Builder を開く)")) CastleDoorBuilder.OpenWindow();
        Prop(so, "doorOpeningCells", "扉の横幅(マス)。左右の壁はこの幅だけ空ける");
        Prop(so, "doorSideGap", "扉と左右の壁のすき間(m)");
        Prop(so, "doorFitWallHeight", "扉の高さを壁に合わせる");
        Prop(so, "doorHeightMul", "扉の高さ(倍率)");
        Prop(so, "doorFitWallThickness", "扉の厚みを壁に合わせる");
        Prop(so, "doorThicknessMul", "扉の厚み(倍率)");
        Prop(so, "doorDepthAlign", "扉の前後(-1=内側の面に揃える 1=外側の面に揃える)");
        Prop(so, "doorOffset", "扉の前後の微調整(m。+で奥へ)");

        Header("柱");
        Prop(so, "placePillars", "柱を置く");
        if (placePillars)
        {
        Prop(so, "pillarPrefab", "柱のプレハブ");
        Prop(so, "pillarSizeCells", "柱の太さ(マス)");
        Prop(so, "cornerPillars", "四隅に置く");
        Prop(so, "interiorPillars", "絨毯の両側に並べる(盤面内)");
        if (interiorPillars)
        {
            Prop(so, "pillarBlocksMovement", "  柱のマスを通行不可にする");
            Prop(so, "pillarCollider", "  物理の当たり判定(コライダー)も付ける");
        }
        Prop(so, "pillarSpacing", "柱の間隔(マス)");
        Prop(so, "pillarDistanceFromCarpet", "絨毯からの距離(マス)");
        if (interiorPillars)
        {
            Prop(so, "interiorPillarHeight", "  絨毯の両側の柱の高さ(m。0=そのまま)");
            Prop(so, "frontPillarHeight", "  手前の柱の高さ(m。0=上と同じ)");
            if (frontPillarHeight > 0f) Prop(so, "frontPillarRangeCells", "    手前とみなす範囲(手前から何マス)");
            Prop(so, "pillarHeightOverrides", "  柱ごとの高さ(X,Y=マス Z=m)");
        }
        if (cornerPillars)
        {
            Prop(so, "cornerPillarFullHeight", "  四隅の柱を壁と同じ高さに");
            Prop(so, "cornerPillarThickMul", "  四隅の柱の太さ(壁の厚みの倍率)");
        }
        }

        Header("絨毯");
        Prop(so, "carpet", "中央に絨毯を敷く");
        Prop(so, "carpetWidthCells", "絨毯の幅(マス)");
        Prop(so, "carpetColor", "絨毯の色");
        Prop(so, "carpetBorderColor", "縁取りの色");

        Header("壁際の小物(たいまつ等。任意)");
        Prop(so, "wallProps", "小物のプレハブ");
        Prop(so, "propEverySegments", "何枚の壁ごとに置くか");
        Prop(so, "propHeight", "置く高さ(m)");
        Prop(so, "propScale", "大きさ(倍率)");
        Prop(so, "torchFire", "松明に火を付ける(TorchFlame)");
        Prop(so, "flameOffset", "火の位置の調整(m。X=右 Y=上 Z=部屋側)");
        Prop(so, "flameSize", "火の大きさ(倍率)");
        Prop(so, "torchLights", "灯り(点光源)も付ける");
        Prop(so, "lightEveryTorches", "灯りは何本に1つ(重いときは2〜3)");
        if (interiorMode)
        {
            Prop(so, "torchPlacement", "屋内の松明の付け方");
            if (torchPlacement != TorchPlacement.壁に等間隔)
            {
                Prop(so, "torchesOnDoorFlank", "  扉の左右の柱にも付ける");
                if (torchPlacement == TorchPlacement.垂れ幕の両側)
                    Prop(so, "torchBannerGap", "  垂れ幕の端からの距離(マス)");
                EditorGUILayout.HelpBox("屋内では「何枚の壁ごとに置くか」は使いません。松明は付け柱・垂れ幕の位置に合わせて、壁ごとに左右対称に付きます。", MessageType.None);
            }
        }

        Header("色(明るいマテリアルを別ファイルで作成)");
        Prop(so, "tint", "色を調整する");
        Prop(so, "floorTint", "床の色(乗算)");
        Prop(so, "wallTint", "壁・柱の色(乗算)");
        Prop(so, "floorVariation", "床の明るさムラ");
        Prop(so, "variationScale", "ムラの大きさ(マス)");
        Prop(so, "outputFolder", "保存先フォルダ");

        Header("障害物の壁(盤面内・通行不可)");
        Prop(so, "obstacles", "障害物(マス・大きさ・高さ)");
        Prop(so, "obstacleCollider", "コライダー(物理の当たり判定)も付ける");

        Header("マップチップ(タイル配置CSV: 1=壁 2=障害物)");
        Prop(so, "chipFolder", "保存先フォルダ");
        Prop(so, "chipWallHeightMul", "壁チップの高さ(倍率)");
        Prop(so, "chipObstacleHeightMul", "障害物チップの高さ(倍率)");
        Prop(so, "hideChipsOnBoardEdge", "盤面のふち(CSVの外周)には置かない");

        Header("外周(上からのカメラに映る部屋の外側)");
        Prop(so, "buildOuter", "外周を作る");
        Prop(so, "outerMarginCells", "外周の広さ(マス)");
        Prop(so, "outerTileCells", "外周のタイル1枚の大きさ(マス。大きいほど軽い)");
        Prop(so, "outerTint", "外周の色(乗算。暗めにすると部屋が目立つ)");
        Prop(so, "outerFloorWhereNoWall", "壁のない側は床の高さで延ばす(カメラ側を塞がない)");
        Prop(so, "voidGround", "さらに外側を暗い地面で覆う");
        Prop(so, "voidColor", "暗い地面の色");

        Header("屋内/屋外");
        Prop(so, "interiorMode", "城の中の広間として作る(屋内)");
        Prop(so, "castleFog", "もやを付ける");
        if (interiorMode)
        {
            Prop(so, "interiorWallBoost", "壁の高さの倍率(屋内)");
            Prop(so, "interiorDarkColor", "壁の外の暗闇の色");
            Prop(so, "wallPilasters", "壁沿いに付け柱");
            Prop(so, "wallBanners", "壁沿いに垂れ幕");
            Prop(so, "bannerColor", "垂れ幕の色(モデルを使わないとき)");
            Prop(so, "bannerPrefab", "垂れ幕のモデル");
            if (GUILayout.Button("自国旗(Celestial Blue Banner)を垂れ幕にする"))
            {
                GameObject flagPf = FindPrefabByName("Celestial_Blue_Banner");
                if (flagPf == null) flagPf = FindPrefabByName("Celestial_Blue_Banner_LowPoly_20261210");
                if (flagPf == null)
                    Debug.LogWarning("Castle Stage Generator: 旗のプレハブが見つかりません。先に Tools > SLG > Meshyモデルを一括でプレハブにする を実行してください。");
                else
                {
                    Undo.RecordObject(this, "旗を垂れ幕にする");
                    bannerPrefab = flagPf;
                    wallBanners = true;
                    so.Update();
                }
            }
            if (bannerPrefab != null)
            {
                Prop(so, "bannerModelScale", "  旗の大きさ(倍率)");
                Prop(so, "bannerFaceFlip", "  旗の表裏を入れ替える");
            }
            Prop(so, "pilasterSpacingCells", "付け柱の間隔(マス)");
            Prop(so, "bannerSpacingCells", "垂れ幕の間隔(マス)");
            Prop(so, "bannerHeightRatio", "垂れ幕の長さ(壁の高さに対する割合)");
            Prop(so, "bannerCenterRatio", "垂れ幕の高さ(中心。壁の高さに対する割合)");
            Prop(so, "bannerWidthCells", "垂れ幕の幅(マス)");
            Prop(so, "bannersOnDoorWall", "扉のある壁にも垂れ幕");
            if (torchPlacement != TorchPlacement.壁に等間隔)
                EditorGUILayout.HelpBox("付け柱は壁の両端の柱の間を等分して立て、垂れ幕は柱と柱の間の真ん中に掛けます(「垂れ幕の間隔」は使いません)。", MessageType.None);
            Prop(so, "frontColonnade", "手前に柱の列(盤面を隠しやすい)");
            if (GUILayout.Button("装飾を控えめにする(松明・柱・垂れ幕を減らす)"))
            {
                Undo.RecordObject(this, "装飾を控えめにする");
                propEverySegments = Mathf.Max(propEverySegments, 4);
                lightEveryTorches = Mathf.Max(lightEveryTorches, 2);
                pillarSpacing = Mathf.Max(pillarSpacing, 6);
                pilasterSpacingCells = 8;
                bannerSpacingCells = 8;
                bannerHeightRatio = 0.32f;
                frontColonnade = false;
                so.Update();
                Debug.Log("Castle Stage Generator: 装飾を控えめにしました(松明=壁4枚ごと・灯りは2本に1つ、盤面の中の柱=6マス以上の間隔、付け柱・垂れ幕=8マスおき、手前の列柱なし)。「生成」で反映されます。");
            }
            Prop(so, "interiorFogColor", "もやの色(屋内)");
            Prop(so, "interiorFogStart", "もやが始まる距離(m)");
            Prop(so, "interiorFogEnd", "完全にもやになる距離(m)");
            Prop(so, "fadeWallsFromOutside", "カメラが壁の外に出たら壁を透かす");

            Header("増築(壁の外・手前)");
            Prop(so, "annexRooms", "左右の壁の外に小部屋を並べる");
            if (annexRooms)
            {
                Prop(so, "annexDepthCells", "  小部屋の奥行き(マス)");
                Prop(so, "annexOuterWall", "  外壁を立てる(オフ=暗闇に溶ける)");
                Prop(so, "annexPartitions", "  仕切り壁を立てる");
                if (annexPartitions)
                {
                    Prop(so, "annexRoomCells", "    小部屋1つの長さの目安(マス)");
                    Prop(so, "annexDoorCells", "    仕切りの出入口の幅(マス)");
                }
                Prop(so, "annexEndWall", "  奥の端の壁を立てる");
                Prop(so, "annexColumns", "  柱の列を並べる");
                if (annexColumns) Prop(so, "annexColumnSpacing", "    柱の列の間隔(マス)");
                Prop(so, "annexFadeFloor", "  床を奥ほど暗くする");
                Prop(so, "annexFurniture", "  小部屋に家具を置く");
                if (annexFurniture) Prop(so, "annexArmorCount", "  小部屋の武器庫の甲冑の数");
            }
            Prop(so, "southHall", "手前に前室を増築(絨毯を続ける)");
            if (southHall)
            {
                Prop(so, "southHallCells", "  前室の奥行き(マス)");
                Prop(so, "southHallStairs", "  前室の先に下り階段");
            }

            Header("城の家具(盤面の外の床=壁際に置く)");
            Prop(so, "furniture", "家具を置く");
            if (furniture)
            {
                if (GUILayout.Button("城の家具(Tripo)を自動で設定"))
                {
                    Undo.RecordObject(this, "城の家具を設定");
                    bookshelfPrefab = FindPrefabByName("Castle_Bookshelf") ?? bookshelfPrefab;
                    weaponRackPrefab = FindPrefabByName("Castle_WeaponRack") ?? weaponRackPrefab;
                    chestPrefab = FindPrefabByName("Castle_TreasureChest") ?? chestPrefab;
                    candelabraPrefab = FindPrefabByName("Castle_Candelabra") ?? candelabraPrefab;
                    cratePrefab = FindPrefabByName("Castle_Crate") ?? cratePrefab;
                    barrelPrefab = FindPrefabByName("Castle_Barrel") ?? barrelPrefab;
                    armorPrefab = FindPrefabByName("Castle_Armor") ?? armorPrefab;
                    so.Update();
                    if (armorPrefab == null)
                        Debug.LogWarning("Castle Stage Generator: 甲冑(Castle_Armor)のプレハブが見つかりません。Tools > SLG > Meshyモデルを一括でプレハブにする を実行してください。");
                    if (bookshelfPrefab == null || weaponRackPrefab == null || chestPrefab == null ||
                        candelabraPrefab == null || cratePrefab == null || barrelPrefab == null)
                        Debug.LogWarning("Castle Stage Generator: 見つからない家具があります。先に Tools > SLG > Meshyモデルを一括でプレハブにする を実行してください。");
                }
                Prop(so, "bookshelfPrefab", "本棚");
                Prop(so, "weaponRackPrefab", "武器立て");
                Prop(so, "chestPrefab", "宝箱");
                Prop(so, "candelabraPrefab", "燭台");
                Prop(so, "cratePrefab", "木箱");
                Prop(so, "barrelPrefab", "樽");
                Prop(so, "libraryRatio", "奥側を書庫にする割合(残りは武器庫)");
                Prop(so, "shelvesPerBay", "本棚の数(付け柱の間ごと)");
                Prop(so, "racksPerBay", "武器立ての数(付け柱の間ごと)");
                Prop(so, "cornerChests", "奥の隅に宝箱");
                if (cornerChests) Prop(so, "chestCornerOffset", "  宝箱の位置をずらす(マス X=扉の方 Y=手前)");
                Prop(so, "extraChests", "自由に置く宝箱(X,Y=マス Z=向き度)");
                Prop(so, "cornerStorage", "手前の隅に木箱(と樽)");

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("木箱", EditorStyles.boldLabel);
                if (cornerStorage)
                {
                    Prop(so, "crateFloorCount", "  隅の床に並べる数");
                    Prop(so, "crateTopCount", "  上に積む数");
                    Prop(so, "crateCornerOffset", "  位置をずらす(マス X=内側 Y=奥)");
                }
                Prop(so, "crateTwist", "  向きのばらつき(度)");
                Prop(so, "extraCrates", "自由に置く木箱(X,Y=マス Z=段数)");

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("樽", EditorStyles.boldLabel);
                Prop(so, "barrelLayout", "樽の置き場所");
                if (barrelLayout == BarrelLayout.手前の隅 || barrelLayout == BarrelLayout.隅と武器立ての横)
                {
                    Prop(so, "barrelsPerCorner", "  隅1か所の樽の数");
                    Prop(so, "barrelRow", "  壁沿いに1列に並べる");
                    Prop(so, "barrelCornerOffset", "  位置をずらす(マス X=内側 Y=奥)");
                }
                if (barrelLayout == BarrelLayout.武器立ての横 || barrelLayout == BarrelLayout.隅と武器立ての横)
                    Prop(so, "barrelsBesideRacks", "  武器立ての横の樽の数");
                Prop(so, "barrelGap", "  樽どうしのすき間(m)");
                Prop(so, "extraBarrels", "自由に置く樽(マス座標)");

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("燭台", EditorStyles.boldLabel);
                Prop(so, "doorCandelabra", "扉の両側に燭台");
                if (doorCandelabra)
                {
                    Prop(so, "doorCandleFromDoor", "  扉の端からの距離(マス)");
                    Prop(so, "doorCandleFromWall", "  奥の壁からの距離(マス)");
                }
                Prop(so, "entranceCandelabra", "絨毯の入口に燭台");
                if (entranceCandelabra)
                {
                    Prop(so, "entranceCandleFromCarpet", "  絨毯の端からの距離(マス)");
                    Prop(so, "entranceCandleZ", "  奥行きの位置(マス座標)");
                }
                Prop(so, "candleAutoShift", "重なるときは自動でずらす");
                Prop(so, "extraCandelabras", "自由に置く燭台(マス座標)");
                Prop(so, "candelabraLight", "扉の燭台に灯り");
                Prop(so, "entranceCandleLight", "入口・自由に置いた燭台にも灯り");
                if (candelabraLight || entranceCandleLight)
                {
                    Prop(so, "candleLightRange", "  灯りの届く距離(m)");
                    Prop(so, "candleLightIntensity", "  灯りの強さ");
                    Prop(so, "candleLightColor", "  灯りの色");
                }
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("飾り甲冑", EditorStyles.boldLabel);
                Prop(so, "armorPrefab", "甲冑");
                Prop(so, "armorHeight", "  高さ(m)");
                Prop(so, "doorArmor", "扉の両側に甲冑");
                if (doorArmor)
                {
                    Prop(so, "doorArmorCount", "  片側の数");
                    if (doorArmorCount > 1) Prop(so, "doorArmorSpacing", "  並べる間隔(マス)");
                    Prop(so, "doorArmorFromDoor", "  扉の端からの距離(マス)");
                    Prop(so, "doorArmorFromWall", "  奥の壁からの距離(マス)");
                }
                Prop(so, "armoryArmor", "左右の壁の区画の真ん中に甲冑");
                if (armoryArmor)
                {
                    Prop(so, "armorBays", "  甲冑を立てる区画");
                    Prop(so, "armorEveryBays", "  何区画ごとに立てるか(1=全部)");
                    Prop(so, "armorPerBay", "  1区画の数");
                    if (armorPerBay > 1) Prop(so, "armorSpacing", "  並べる間隔(マス)");
                    Prop(so, "armorFromWall", "  壁から離す(マス)");
                    Prop(so, "armorAlongOffset", "  壁沿いにずらす(マス。+で奥)");
                    Prop(so, "armorInStorageBay", "  いちばん手前の区画にも立てる");
                    Prop(so, "armorRackGap", "  甲冑と武器立て・本棚のすき間(マス)");
                }
                Prop(so, "weaponRacks", "武器庫に武器立てを置く");
                Prop(so, "extraArmors", "自由に置く甲冑(X,Y=マス Z=向き度)");
                Prop(so, "armorYawOffset", "  甲冑の向きを回す(度)");

                EditorGUILayout.Space(4);
                Prop(so, "bookshelfHeight", "本棚の高さ(m)");
                Prop(so, "weaponRackHeight", "武器立ての高さ(m)");
                Prop(so, "chestHeight", "宝箱の高さ(m)");
                Prop(so, "candelabraHeight", "燭台の高さ(m)");
                Prop(so, "crateHeight", "木箱の高さ(m)");
                Prop(so, "barrelHeight", "樽の高さ(m)");
                Prop(so, "furnitureFaceFlip", "家具の表裏を入れ替える");
            }
        }
        else
        {
            Header("外周の建築(屋外: 壁の向こうを城の建物でふさぐ)");
            Prop(so, "castleSkyline", "胸壁・城の棟・塔を建てる");
            Prop(so, "hallHeightMin", "棟の高さ 最小(壁の上から・m)");
            Prop(so, "hallHeightMax", "棟の高さ 最大(壁の上から・m)");
            Prop(so, "castleRoofColor", "屋根の色");
            Prop(so, "southTerrace", "手前に手すりのテラスと大階段");
            Prop(so, "terraceCells", "テラスの奥行き(マス)");
            Prop(so, "stairSteps", "階段の段数");
            Prop(so, "castleFogColor", "もやの色");
            Prop(so, "castleFogStart", "もやが始まる距離(m)");
            Prop(so, "castleFogEnd", "完全にもやになる距離(m)");
        }

        Header("その他");
        Prop(so, "removeColliders", "コライダーを外す(マスのクリック判定を邪魔しない)");
        Prop(so, "seed", "シード(変えると模様が変わる)");

        so.ApplyModifiedProperties();

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "同じ名前のオブジェクトがシーンにあれば、作り直します(Ctrl+Zで戻せます)。\n" +
            "グリッドと位置を合わせるため、生成されたルートは(0,0,0)のまま動かさないでください。",
            MessageType.Info);

        using (new EditorGUI.DisabledScope(floorPrefabs.TrueForAll(p => p == null)))
        {
            if (GUILayout.Button("生成", GUILayout.Height(32))) Generate();
        }
        if (GUILayout.Button("プレハブとして保存(Resources/Stages)", GUILayout.Height(26))) SaveAsPrefab();
        using (new EditorGUI.DisabledScope(wallPrefab == null))
        {
            if (GUILayout.Button("城のマップチップを作る(壁・障害物)", GUILayout.Height(26))) BuildMapChips();
        }

        EditorGUILayout.EndScrollView();
    }

    private static void Header(string label)
    {
        EditorGUILayout.Space();
        EditorGUILayout.LabelField(label, EditorStyles.boldLabel);
    }

    private static void Prop(SerializedObject so, string name, string label) =>
        EditorGUILayout.PropertyField(so.FindProperty(name), new GUIContent(label), true);

    // ------------------------------------------------------------ 生成

    private void Generate()
    {
        // 生成中に一時的に変える値(壁の高さの倍率など)が混ざらないよう、最初に設定を控える
        string settingsJson = SettingsJson();
        SaveLastSettings(settingsJson);
        pendingSettingsJson = settingsJson;
        // 屋内のときは壁を高くする(生成中だけ倍率を掛け、終わったら戻す)
        float savedMul = wallHeightMul;
        if (interiorMode) wallHeightMul *= Mathf.Max(1f, interiorWallBoost);
        if (wallHeightMeters > 0f && wallPrefab != null)
        {
            // 高さをメートルで指定: 壁1枚の長さから決まる基準の倍率で割って、倍率に直す
            Piece wm = Measure(wallPrefab, true);
            float baseS = Mathf.Max(1, wallSegmentCells) * Mathf.Max(0.1f, cellSize) / Mathf.Max(0.001f, wm.bounds.size.x);
            wallHeightMul = wallHeightMeters / Mathf.Max(0.001f, wm.bounds.size.y * baseS);
        }
        try
        {
            GenerateInner();
        }
        finally
        {
            wallHeightMul = savedMul;
        }
    }

    private void GenerateInner()
    {
        gridWidth = Mathf.Max(1, gridWidth);
        gridHeight = Mathf.Max(1, gridHeight);
        cellSize = Mathf.Max(0.1f, cellSize);
        outerFloorCells = Mathf.Max(0, outerFloorCells);
        wallSegmentCells = Mathf.Max(1, wallSegmentCells);
        pillarSpacing = Mathf.Max(1, pillarSpacing);
        propEverySegments = Mathf.Max(1, propEverySegments);
        carpetWidthCells = Mathf.Clamp(carpetWidthCells, 1, gridWidth);
        materialCache.Clear();
        torchIndex = 0;
        torchSpots.Clear();
        doorHalfSpan = 0f;
        doorFlankAlong.Clear();
        doorFlankFront = 0f;
        planPilasters.Clear();
        planBanners.Clear();
        lightEveryTorches = Mathf.Max(1, lightEveryTorches);

        GameObject old = GameObject.Find(rootName);
        if (old != null) Undo.DestroyObjectImmediate(old);

        GameObject root = new GameObject(rootName);
        Undo.RegisterCreatedObjectUndo(root, "Castle Stage Generator");
        // 使った設定をステージに残す(プレハブに保存され、あとで「ステージから読み込む」で戻せる)
        root.AddComponent<StageGeneratorSettings>().Set(GeneratorId, pendingSettingsJson ?? SettingsJson());
        if (castleFog)
        {
            if (interiorMode)
                root.AddComponent<StageAtmosphere>().Configure(interiorFogColor, interiorFogStart, interiorFogEnd, true);
            else
                root.AddComponent<StageAtmosphere>().Configure(castleFogColor, castleFogStart, castleFogEnd, true);
        }
        Transform floorParent = Child(root, "Floor");
        Transform carpetParent = Child(root, "Carpet");
        Transform wallParent = Child(root, "Walls");
        Transform pillarParent = Child(root, "Pillars");
        Transform propParent = Child(root, "Props");

        if (tint) EnsureFolder(outputFolder);

        System.Random rng = new System.Random(seed);
        StringBuilder log = new StringBuilder();

        BuildFloor(floorParent, rng);
        if (carpet) BuildCarpet(carpetParent);
        float wallThickness = BuildWalls(wallParent, propParent, rng);
        BuildPillars(pillarParent, wallThickness, log);
        if (interiorMode) BuildInteriorDecor(Child(root, "InteriorDecor"), propParent, rng);
        if (interiorMode && furniture) BuildFurniture(Child(root, "Furniture"), rng);
        if (fadeWallsFromOutside && wallPrefab != null)
        {
            // 部屋の範囲 = 部屋の床の端(盤面+盤面の外の床)
            Vector2 rmin = new Vector2(-SideCells * cellSize, -SouthCells * cellSize);
            Vector2 rmax = new Vector2((gridWidth + SideCells) * cellSize, (gridHeight + NorthCells) * cellSize);
            root.AddComponent<StageWallFader>().Configure(rmin, rmax, 1.2f * cellSize, wallWest, wallEast, wallNorth, wallSouth);
        }
        BuildObstacles(Child(root, "Obstacles"), log);
        if (buildOuter) BuildOuter(Child(root, "Outer"), wallThickness, rng);

        AssetDatabase.SaveAssets();
        Selection.activeGameObject = root;
        Debug.Log($"Castle Stage Generator: 生成完了 {rootName} 盤面={gridWidth}x{gridHeight} cell={cellSize}{log}", root);
    }

    private void BuildFloor(Transform parent, System.Random rng)
    {
        List<Piece> tiles = new List<Piece>();
        foreach (GameObject p in floorPrefabs)
            if (p != null) tiles.Add(Measure(p, false));
        if (tiles.Count == 0) return;

        float offset = seed * 7.31f;
        for (int x = -SideCells; x < gridWidth + SideCells; x++)
        {
            for (int z = -SouthCells; z < gridHeight + NorthCells; z++)
            {
                Piece piece = tiles[rng.Next(tiles.Count)];
                Vector3 scale = Vector3.one;
                if (autoFitFloor)
                {
                    float sx = cellSize / Mathf.Max(0.001f, piece.bounds.size.x);
                    float sz = cellSize / Mathf.Max(0.001f, piece.bounds.size.z);
                    scale = new Vector3(sx, Mathf.Min(sx, sz), sz);
                }
                float yaw = randomRotateFloor ? rng.Next(4) * 90f : 0f;
                Vector3 pos = new Vector3((x + 0.5f) * cellSize, floorTop, (z + 0.5f) * cellSize);

                // 3段階の明るさムラ(0=普通 1=暗い 2=明るい)
                int variant = 0;
                if (tint && floorVariation > 0f)
                {
                    float n = Mathf.PerlinNoise(x / variationScale + offset, z / variationScale - offset);
                    variant = n < 0.38f ? 1 : n > 0.66f ? 2 : 0;
                }
                Color c = floorTint * (variant == 1 ? 1f - floorVariation : variant == 2 ? 1f + floorVariation * 0.6f : 1f);
                c.a = 1f;

                Place(piece, parent, pos, yaw, scale, true, tint ? $"Floor{variant}" : null, c);
            }
        }
    }

    private void BuildCarpet(Transform parent)
    {
        Material red = GetFlatMaterial("Carpet", carpetColor);
        Material gold = GetFlatMaterial("CarpetBorder", carpetBorderColor);

        float centerX = gridWidth * 0.5f * cellSize;
        float width = carpetWidthCells * cellSize;
        float z0 = -SouthCells * cellSize - SouthHallLength();
        float z1 = (gridHeight + NorthCells) * cellSize;
        float length = z1 - z0;
        float centerZ = (z0 + z1) * 0.5f;
        const float thick = 0.01f;
        float y = floorTop + thick * 0.5f + 0.002f; // 床のすぐ上。グリッド(高さ0)よりは下
        float border = 0.08f * cellSize;

        Strip(parent, "Carpet", red, new Vector3(centerX, y, centerZ), new Vector3(width - border * 2f, thick, length));
        Strip(parent, "Border_L", gold, new Vector3(centerX - width * 0.5f + border * 0.5f, y, centerZ), new Vector3(border, thick, length));
        Strip(parent, "Border_R", gold, new Vector3(centerX + width * 0.5f - border * 0.5f, y, centerZ), new Vector3(border, thick, length));
    }

    private void Strip(Transform parent, string name, Material mat, Vector3 pos, Vector3 size)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    // 壁を建て、壁の厚み(m)を返す(柱の配置に使う)。
    private float wallTopY;
    // 家具を置くときに避ける場所(松明・扉)
    private readonly List<Vector3> torchSpots = new List<Vector3>();
    private float doorHalfSpan;
    // 扉の左右の柱(壁沿いの位置と、部屋側の面までの距離)
    private readonly List<float> doorFlankAlong = new List<float>();
    private float doorFlankFront;
    // 壁飾りの配置(BuildInteriorDecor で決め、家具の配置でも使う)
    private struct WallSpot { public Vector3 pos; public Vector3 inward; public float along; public int side; }
    private readonly List<WallSpot> planPilasters = new List<WallSpot>();
    private readonly List<WallSpot> planBanners = new List<WallSpot>();

    private float BuildWalls(Transform wallParent, Transform propParent, System.Random rng)
    {
        wallTopY = floorTop;
        if (wallPrefab == null) return 0.3f * cellSize;

        Piece wall = Measure(WallSource(), true);
        Piece door = doorPrefab != null ? Measure(doorPrefab, true) : null;
        List<GameObject> props = wallProps.FindAll(p => p != null);

        float x0 = -SideCells * cellSize;
        float x1 = (gridWidth + SideCells) * cellSize;
        float z0 = -SouthCells * cellSize;
        float z1 = (gridHeight + NorthCells) * cellSize;
        float flip = flipWall ? 180f : 0f;

        float length = Mathf.Max(0.001f, wall.bounds.size.x);
        float thickRaw = Mathf.Max(0.001f, wall.bounds.size.z);
        float wantSeg = wallSegmentCells * cellSize;
        float s = wantSeg / length;
        float thick = thickRaw * s;
        wallTopY = floorTop + wall.bounds.size.y * s * wallHeightMul;

        // 辺ごと: 始点, 方向, 長さ, 壁の向き(内側を向く回転), 外側へのずらし
        // from〜to(辺の始点からの距離m)の区間に壁を並べる。propCounterは小物の間隔用
        int propCounter = 0;
        // 継ぎ目のすき間をなくす: 1枚ずつ少し大きくして隣と重ねる。
        // 重なった所で面がちらつかないよう、1枚おきにほんの少し(1mm)前後にずらす。
        Vector3 SeamScale(Vector3 sc, int rows)
        {
            sc.x *= 1f + Mathf.Max(0f, wallSeamOverlap);
            if (rows > 1) sc.y *= 1f + Mathf.Max(0f, wallRowOverlap);
            return sc;
        }
        float SeamDepth(int i) => wallSeamOverlap > 0f && (i & 1) == 1 ? 0.001f * cellSize : 0f;

        // 扉の上(まぐさ): 左右の壁と同じ石積みの段を、同じ高さ・同じ大きさで扉の幅だけ並べる。
        // 扉より下にしかない段は置かない。扉の上端にかかる段は、扉の面とちらつかないよう少しだけ奥へ下げる
        // (アーチの角のすき間からは、奥の壁が見えるだけになる)。
        void LintelRun(Vector3 start, Vector3 dir, float from, float to, float yaw, Vector3 outward, float gateTopY)
        {
            float len = to - from;
            if (len <= 0.01f) return;
            int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
            float seg = len / count;
            int rows = wallStackRows ? Mathf.Max(1, Mathf.RoundToInt(wallHeightMul)) : 1;
            Vector3 scale = new Vector3(seg / length, s * wallHeightMul / rows, s);
            float rowH = wall.bounds.size.y * scale.y;
            Vector3 pieceScale = SeamScale(scale, rows);
            for (int i = 0; i < count; i++)
            {
                for (int r = 0; r < rows; r++)
                {
                    float y0 = floorTop + r * rowH;
                    if (y0 + rowH <= gateTopY + 0.02f) continue;            // 扉に隠れる段
                    bool straddle = y0 < gateTopY - 0.02f;                   // 扉の上端にかかる段
                    Vector3 pos = start + dir * (from + (i + 0.5f) * seg)
                        + outward * (thick * 0.5f + SeamDepth(i + r) + (straddle ? 0.04f * cellSize : 0f));
                    pos.y = y0;
                    Place(wall, wallParent, pos, yaw + flip, pieceScale, false, tint ? "Wall" : null, wallTint);
                }
            }
        }

        void WallRun(Vector3 start, Vector3 dir, float from, float to, float yaw, Vector3 outward)
        {
            float len = to - from;
            if (len <= 0.01f) return;
            int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
            float seg = len / count;
            float segScale = seg / length;
            // 高さは辺ごとに変わらないよう、基準の長さ(wantSeg)の倍率で決める
            // 縦に積むとき: 段数 = 高さ ÷ (等倍のときの1枚の高さ) を四捨五入
            int rows = wallStackRows ? Mathf.Max(1, Mathf.RoundToInt(wallHeightMul)) : 1;
            Vector3 scale = new Vector3(segScale, s * wallHeightMul / rows, s);
            float rowH = wall.bounds.size.y * scale.y;
            Vector3 pieceScale = SeamScale(scale, rows);

            for (int i = 0; i < count; i++)
            {
                Vector3 basePos = start + dir * (from + (i + 0.5f) * seg) + outward * (thick * 0.5f);
                for (int r = 0; r < rows; r++)
                {
                    Vector3 pos = basePos + outward * SeamDepth(i + r);
                    pos.y = floorTop + r * rowH;
                    Place(wall, wallParent, pos, yaw + flip, pieceScale, false, tint ? "Wall" : null, wallTint);
                }

                if (props.Count > 0 && !(interiorMode && torchPlacement != TorchPlacement.壁に等間隔) &&
                    propCounter++ % propEverySegments == propEverySegments / 2)
                {
                    GameObject prop = props[rng.Next(props.Count)];
                    Piece pp = Measure(prop, false);
                    Vector3 pPos = start + dir * (from + (i + 0.5f) * seg) - outward * 0.15f * cellSize;
                    pPos.y = floorTop + propHeight;
                    GameObject torch = Place(pp, propParent, pPos, yaw, Vector3.one * propScale, false, null, Color.white);
                    torchSpots.Add(pPos);
                    if (torchFire) AddFlame(torch, pp);
                }
            }
        }

        void Side(bool on, Vector3 start, Vector3 dir, float len, float yaw, Vector3 outward, bool hasDoor)
        {
            if (!on) return;
            propCounter = 0;

            if (!hasDoor || door == null)
            {
                WallRun(start, dir, 0f, len, yaw, outward);
                return;
            }

            bool keepAspect = doorKeepAspect && door.prefab.GetComponentInChildren<CastleDoubleDoor>(true) == null;
            if (keepAspect)
            {
                // ---- 縦横比を保つ: 高さ=壁の高さ×割合、幅は縦横比から。左右の壁はその幅だけ空ける
                float wallH = wall.bounds.size.y * s * wallHeightMul;
                float u = wallH * doorHeightRatio / Mathf.Max(0.001f, door.bounds.size.y);
                float w = door.bounds.size.x * u;
                float maxW = len * 0.6f;
                if (w > maxW) { u *= maxW / w; w = maxW; }
                float gapA = Mathf.Max(0f, doorSideGap);
                float from = (len - w) * 0.5f, to = from + w;
                doorHalfSpan = w * 0.5f + gapA + (doorFlankPillars && pillarPrefab != null
                    ? (doorFlankOutCells + doorFlankWidthCells * 0.5f) * cellSize : 0f);
                float gateThick = door.bounds.size.z * u;
                bool front = doorInFrontOfWall;
                if (front)
                {
                    // 壁は切らずに端から端まで。扉の上も普通の壁(同じ石積み・笠石)になる
                    WallRun(start, dir, 0f, len, yaw, outward);
                }
                else
                {
                    WallRun(start, dir, 0f, from - gapA, yaw, outward);
                    WallRun(start, dir, to + gapA, len, yaw, outward);
                }

                // 以前の方式: 部屋側の面を壁の内側の面にそろえる(厚い分は壁の外側へ)
                // 手前に付ける方式: 扉の背中を壁の内側の面にぴったり付ける
                Vector3 gPos = front
                    ? start + dir * (len * 0.5f) - outward * (gateThick * 0.5f + 0.02f * cellSize) + outward * doorOffset
                    : start + dir * (len * 0.5f) + outward * (gateThick * 0.5f + doorOffset);
                gPos.y = floorTop;
                Place(door, wallParent, gPos, yaw + (doorFaceFlip ? 180f : 0f), Vector3.one * u, false,
                    tint ? "Wall" : null, wallTint);

                // 扉の上の空いた所をふさぐ(まぐさ)
                float gateH = door.bounds.size.y * u;
                Material wm = null;
                Renderer wr = wallPrefab.GetComponentInChildren<Renderer>();
                if (wr != null && wr.sharedMaterial != null)
                    wm = tint ? GetTinted(wr.sharedMaterial, "Wall", wallTint) : wr.sharedMaterial;
                if (wm == null) wm = SkylineStone();
                Vector3 mid = start + dir * (len * 0.5f);

                // 扉の後ろの石の板: アーチの角や扉の左右から外が見えないようにする(奥まった壁に見える)
                if (doorBackPanel && !front)
                {
                    float panelT = 0.15f * cellSize;
                    float backDepth = Mathf.Max(thick, gateThick + doorOffset);
                    Vector3 bc = mid + outward * (backDepth + panelT * 0.5f + 0.01f);
                    bc.y = floorTop + wallH * 0.5f;
                    float span = w + gapA * 2f + 0.4f * cellSize;
                    Block(wallParent, "DoorBackPanel", bc, Orient(dir, new Vector3(span, wallH, panelT)), wm);
                    // 扉の左右の壁の切り口(壁の厚み分)もふさぐ
                    float sideDepth = backDepth + 0.01f;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float edge = k < 0 ? from - gapA : to + gapA;
                        Vector3 sc = start + dir * edge + outward * (sideDepth * 0.5f);
                        sc.y = floorTop + wallH * 0.5f;
                        Block(wallParent, "DoorJamb", sc, Orient(dir, new Vector3(0.12f * cellSize, wallH, sideDepth)), wm);
                    }
                }

                // 扉の左右の柱: 扉と壁のつなぎ目を隠し、門構えにする
                if (doorFlankPillars && pillarPrefab != null)
                {
                    Piece fp = Measure(pillarPrefab, false);
                    float foot = Mathf.Max(0.001f, Mathf.Max(fp.bounds.size.x, fp.bounds.size.z));
                    float fw = Mathf.Max(0.1f, doorFlankWidthCells) * cellSize;
                    float fsx = fw / foot;
                    float fsy = wallH / Mathf.Max(0.001f, fp.bounds.size.y);
                    float outCells = doorFlankOutCells * cellSize;
                    for (int k = -1; k <= 1; k += 2)
                    {
                        float a = k < 0 ? from - gapA - outCells : to + gapA + outCells;
                        // 扉を手前に付けたときは、柱も扉の奥行きの真ん中にそろえて門構えにする
                        float inset = front ? Mathf.Max(fw * 0.35f, gateThick * 0.5f) : fw * 0.35f;
                        Vector3 fpPos = start + dir * a - outward * inset;
                        fpPos.y = floorTop;
                        doorFlankAlong.Add(a);
                        doorFlankFront = inset + fw * 0.5f;
                        Place(fp, wallParent, fpPos, yaw, new Vector3(fsx, fsy, fsx), false, tint ? "Wall" : null, wallTint);
                    }
                }

                if (doorLintel && !front && gateH < wallH - 0.05f)
                {
                    // 箱に壁の模様を貼ると模様がくずれるので、壁のモデルそのものを並べる
                    LintelRun(start, dir, from - gapA, to + gapA, yaw, outward, floorTop + gateH);
                }
                return;
            }

            // 扉を辺の中央(=絨毯の正面)に置き、残りを左右の壁で埋める
            // 扉の外枠の幅 = 扉の横幅。左右の壁は「扉の端+すき間」で止めるので、扉にかぶらない
            float opening = Mathf.Clamp(doorOpeningCells * cellSize, 0.1f, len);
            float gap = Mathf.Max(0f, doorSideGap);
            float doorFrom = (len - opening) * 0.5f;
            float doorTo = doorFrom + opening;
            doorHalfSpan = opening * 0.5f + gap;
            WallRun(start, dir, 0f, doorFrom - gap, yaw, outward);
            WallRun(start, dir, doorTo + gap, len, yaw, outward);

            // 扉の大きさ: 横=扉の横幅ちょうど、縦=(壁の高さに合わせる or 横と同じ比率)×倍率
            float sx = opening / Mathf.Max(0.001f, door.bounds.size.x);
            float sy = doorFitWallHeight
                ? wall.bounds.size.y * s * wallHeightMul / Mathf.Max(0.001f, door.bounds.size.y)
                : sx;
            bool movableDoor = door.prefab.GetComponentInChildren<CastleDoubleDoor>(true) != null;
            float sz = doorFitWallThickness && !movableDoor
                ? thick / Mathf.Max(0.001f, door.bounds.size.z)
                : sx;
            Vector3 dScale = new Vector3(sx, sy * doorHeightMul, sz * doorThicknessMul);
            // 開閉する扉(CastleDoubleDoor)は、縦横を別々に伸ばすと開くときに形が歪むので等倍で拡大する。
            // 向きも壁の表裏反転とは関係なく、正面(+Z)を部屋の内側に向ける。
            if (movableDoor) dScale = Vector3.one * sx;
            float doorYaw = movableDoor ? yaw : yaw + flip;

            float doorThick = door.bounds.size.z * dScale.z;
            Vector3 dPos = start + dir * (len * 0.5f)
                + outward * (thick * 0.5f)
                + outward * ((doorThick - thick) * 0.5f) * doorDepthAlign
                + outward * doorOffset;
            dPos.y = floorTop;
            Place(door, wallParent, dPos, doorYaw, dScale, false, tint ? "Wall" : null, wallTint);
        }

        // 西(左): Z方向に伸び、+X(内側)を向く
        Side(wallWest, new Vector3(x0, 0f, z0), Vector3.forward, z1 - z0, 90f, Vector3.left, false);
        // 東(右)
        Side(wallEast, new Vector3(x1, 0f, z0), Vector3.forward, z1 - z0, -90f, Vector3.right, false);
        // 北(奥): X方向に伸び、-Z(内側)を向く。扉はここ
        Side(wallNorth, new Vector3(x0, 0f, z1), Vector3.right, x1 - x0, 180f, Vector3.forward, true);
        // 南(手前)
        Side(wallSouth, new Vector3(x0, 0f, z0), Vector3.right, x1 - x0, 0f, Vector3.back, false);

        return thick;
    }

    // 部屋の外側を埋める。壁のある側は壁の上端の高さに石の面を敷き詰め(城の上面)、
    // 壁のない側は床の高さで床を延ばす。さらに外側は暗い地面で覆う。
    private void BuildOuter(Transform parent, float wallThickness, System.Random rng)
    {
        List<Piece> tiles = new List<Piece>();
        foreach (GameObject p in floorPrefabs)
            if (p != null) tiles.Add(Measure(p, false));
        if (tiles.Count == 0) return;

        bool hasWalls = wallPrefab != null;
        float margin = Mathf.Max(1, outerMarginCells) * cellSize;
        float tileSize = Mathf.Max(1, outerTileCells) * cellSize;
        float t = hasWalls ? wallThickness : 0f;

        // 部屋の床の端
        float rx0 = -SideCells * cellSize, rx1 = (gridWidth + SideCells) * cellSize;
        float rz0 = -SouthCells * cellSize, rz1 = (gridHeight + NorthCells) * cellSize;
        // 内側の矩形(部屋+壁の外面)。壁のない辺は床の端そのまま
        float ix0 = rx0 - (hasWalls && wallWest ? t : 0f);
        float ix1 = rx1 + (hasWalls && wallEast ? t : 0f);
        float iz0 = rz0 - (hasWalls && wallSouth ? t : 0f);
        float iz1 = rz1 + (hasWalls && wallNorth ? t : 0f);
        // 外側の矩形
        float ox0 = ix0 - margin, ox1 = ix1 + margin, oz0 = iz0 - margin, oz1 = iz1 + margin;

        // その辺を「城の上面(壁の高さ)」にするか「床の高さ」にするか
        bool High(bool sideHasWall) => hasWalls && (sideHasWall || !outerFloorWhereNoWall);
        bool westHigh = High(wallWest), eastHigh = High(wallEast);
        bool northHigh = High(wallNorth), southHigh = High(wallSouth);
        float TopOf(bool high) => high ? wallTopY : floorTop;

        // 屋内: 壁の外は暗闇。壁のない辺だけ床を延ばし(暗いもやに溶ける)、手前に列柱
        if (interiorMode)
        {
            Material darkTop = GetFlatMaterial("InteriorDark", interiorDarkColor);
            void DarkSlab(float x0, float x1, float z0, float z1)
            {
                if (x1 - x0 <= 0.01f || z1 - z0 <= 0.01f) return;
                GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Darkness";
                DestroyImmediate(go.GetComponent<Collider>());
                go.transform.SetParent(parent, false);
                go.transform.localPosition = new Vector3((x0 + x1) * 0.5f, wallTopY + 0.02f, (z0 + z1) * 0.5f);
                go.transform.localScale = new Vector3(x1 - x0, 0.04f, z1 - z0);
                MeshRenderer mr = go.GetComponent<MeshRenderer>();
                mr.sharedMaterial = darkTop;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
            }
            // ---- 増築: 手前の前室と、左右の小部屋
            float hallL = SouthHallLength();
            float zS = rz0 - hallL;                         // 前室の手前の端
            float annexD = annexRooms && hasWalls ? Mathf.Max(2f, annexDepthCells) * cellSize : 0f;
            float aT = hasWalls ? t : 0f;                   // 小部屋の外壁の厚み
            float zA = hallL > 0f ? zS : rz0;               // 小部屋の手前の端
            float zB = hasWalls && wallNorth ? iz1 : rz1;   // 小部屋の奥の端
            if (hallL > 0f)
            {
                OuterStrip(rx0, rx1, zS, rz0, floorTop, "SouthHall");
                Transform hall = Child(parent, "SouthHallWalls");
                if (wallWest) WallLine(hall, new Vector3(rx0, 0f, zS), Vector3.forward, hallL, Vector3.right);
                if (wallEast) WallLine(hall, new Vector3(rx1, 0f, zS), Vector3.forward, hallL, Vector3.left);
                if (southHallStairs) BuildTerraceAndStairs(parent, rx0, rx1, zS, zS - Mathf.Max(3, stairSteps + 2) * 0.6f * cellSize - 2f * cellSize, rng);
            }
            if (annexD > 0f)
            {
                if (wallWest) BuildAnnex(parent, true, ix0, ix0 - annexD, zA, zB, aT, rng);
                if (wallEast) BuildAnnex(parent, false, ix1, ix1 + annexD, zA, zB, aT, rng);
            }
            if (hasWalls)
            {
                // 壁の天端の外側を黒い面でふさぐ(角は東西が受け持つ)。小部屋がある所は空ける
                float dz0 = wallSouth ? oz0 : (hallL > 0f ? zS : iz0), dz1 = wallNorth ? oz1 : iz1;
                float wx = annexD > 0f && wallWest ? ix0 - annexD - aT : ix0;
                float ex = annexD > 0f && wallEast ? ix1 + annexD + aT : ix1;
                bool openAnnex = annexD > 0f && !annexOuterWall; // 外壁がない小部屋の先は、床の下の暗闇だけにする
                if (wallWest && !openAnnex) DarkSlab(ox0, wx, dz0, dz1);
                if (wallEast && !openAnnex) DarkSlab(ex, ox1, dz0, dz1);
                if (wallNorth) DarkSlab(wx, ex, iz1, oz1);
                if (wallSouth) DarkSlab(ix0, ix1, oz0, iz0);
            }
            // 壁のない辺は床を少しだけ延ばす(部屋の幅のまま。先は暗いもやに溶ける)
            float ext = Mathf.Min(margin, 6f * cellSize);
            if (!(hasWalls && wallSouth) && hallL <= 0f) OuterStrip(ix0, ix1, iz0 - ext, iz0, floorTop, "South");
            if (!(hasWalls && wallNorth)) OuterStrip(ix0, ix1, iz1, iz1 + ext, floorTop, "North");
            if (!(hasWalls && wallWest)) OuterStrip(ix0 - ext, ix0, iz0, iz1, floorTop, "West");
            if (!(hasWalls && wallEast)) OuterStrip(ix1, ix1 + ext, iz0, iz1, floorTop, "East");
            if (frontColonnade && !(hasWalls && wallSouth)) Colonnade(parent, ix0, ix1, iz0 - 1.5f * cellSize);
            if (voidGround)
            {
                Material dark = GetFlatMaterial("InteriorVoid", interiorDarkColor);
                GameObject vg = GameObject.CreatePrimitive(PrimitiveType.Cube);
                vg.name = "VoidGround";
                DestroyImmediate(vg.GetComponent<Collider>());
                vg.transform.SetParent(parent, false);
                float big = margin * 4f;
                vg.transform.localPosition = new Vector3((ox0 + ox1) * 0.5f, floorTop - 0.3f, (oz0 + oz1) * 0.5f);
                vg.transform.localScale = new Vector3(ox1 - ox0 + big * 2f, 0.1f, oz1 - oz0 + big * 2f);
                vg.GetComponent<MeshRenderer>().sharedMaterial = dark;
                vg.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                GameObjectUtility.SetStaticEditorFlags(vg, StaticEditorFlags.BatchingStatic);
            }
            return;
        }

        // 4つの帯に分けて敷く。高い帯どうしは角を東西が受け持ち、
        // 床の高さの南北の帯は横幅いっぱいに広げる(手前が開けて見える)
        float wz0 = southHigh ? oz0 : iz0;
        float wz1 = northHigh ? oz1 : iz1;
        OuterStrip(ox0, ix0, wz0, wz1, TopOf(westHigh), "West");
        OuterStrip(ix1, ox1, wz0, wz1, TopOf(eastHigh), "East");
        OuterStrip(northHigh ? ix0 : ox0, northHigh ? ix1 : ox1, iz1, oz1, TopOf(northHigh), "North");
        float stairDrop = 0f;
        if (!southHigh && southTerrace)
        {
            // 手前: 床の高さのテラス → 手すり → 下りの大階段(その先はもや)
            float zBal = iz0 - Mathf.Max(1, terraceCells) * cellSize;
            OuterStrip(ox0, ox1, zBal, iz0, floorTop, "South");
            stairDrop = BuildTerraceAndStairs(parent, ox0, ox1, zBal, oz0, rng);
        }
        else
        {
            OuterStrip(southHigh ? ix0 : ox0, southHigh ? ix1 : ox1, oz0, iz0, TopOf(southHigh), "South");
        }

        // 床の高さの辺では、左右の「城の上面」の端が宙に浮くので、そこに壁を立てて塞ぐ
        if (hasWalls)
        {
            Piece wall = Measure(WallSource(), true);
            float flip = flipWall ? 180f : 0f;
            if (!southHigh)
            {
                if (westHigh) CapWall(wall, ox0, ix0, iz0, -1f, 180f + flip);
                if (eastHigh) CapWall(wall, ix1, ox1, iz0, -1f, 180f + flip);
            }
            if (!northHigh)
            {
                if (westHigh) CapWall(wall, ox0, ix0, iz1, 1f, flip);
                if (eastHigh) CapWall(wall, ix1, ox1, iz1, 1f, flip);
            }
        }

        // 壁の上の胸壁と、壁の向こうの城の棟・塔
        if (castleSkyline && hasWalls)
        {
            Transform sky = new GameObject("Skyline").transform;
            sky.SetParent(parent, false);
            // 左右の列は、城の上面がある向き(奥・手前が高い場合)にだけ角まで延ばす
            float extS = southHigh ? 2f * cellSize : 0f, extN = northHigh ? 2f * cellSize : 0f;
            if (westHigh) SideSkyline(sky, new Vector3(ix0, 0f, iz0), Vector3.forward, iz1 - iz0, Vector3.left, ix0 - ox0, extS, extN, rng);
            if (eastHigh) SideSkyline(sky, new Vector3(ix1, 0f, iz0), Vector3.forward, iz1 - iz0, Vector3.right, ox1 - ix1, extS, extN, rng);
            if (northHigh) SideSkyline(sky, new Vector3(ix0, 0f, iz1), Vector3.right, ix1 - ix0, Vector3.forward, oz1 - iz1, 0f, 0f, rng);
            if (southHigh) SideSkyline(sky, new Vector3(ix0, 0f, iz0), Vector3.right, ix1 - ix0, Vector3.back, iz0 - oz0, 0f, 0f, rng);
            // 部屋の四隅の外側に大きな塔
            Material stone = SkylineStone();
            Material roof = GetFlatMaterial("CastleRoof", castleRoofColor);
            Mesh cone = SaveMeshAsset(ConeMesh(16), "CastleCone");
            float cr = 2.2f * cellSize;
            if (westHigh && northHigh) Tower(sky, new Vector3(ix0 - cr, 0f, iz1 + cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
            if (eastHigh && northHigh) Tower(sky, new Vector3(ix1 + cr, 0f, iz1 + cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
            if (westHigh && southHigh) Tower(sky, new Vector3(ix0 - cr, 0f, iz0 - cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
            if (eastHigh && southHigh) Tower(sky, new Vector3(ix1 + cr, 0f, iz0 - cr), cr, wallTopY - floorTop + 8f, stone, roof, cone);
        }

        if (voidGround)
        {
            Material dark = GetFlatMaterial("OuterVoid", voidColor);
            float big = margin * 4f;
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "VoidGround";
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3((ox0 + ox1) * 0.5f, floorTop - 0.3f - stairDrop, (oz0 + oz1) * 0.5f);
            go.transform.localScale = new Vector3(ox1 - ox0 + big * 2f, 0.1f, oz1 - oz0 + big * 2f);
            go.GetComponent<MeshRenderer>().sharedMaterial = dark;
            go.GetComponent<MeshRenderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        // X方向 x0〜x1 に、z の線上へ壁を並べる。outward=-1 なら南向き(手前)に外へずらす
        void CapWall(Piece wall, float x0, float x1, float z, float outward, float yaw)
        {
            float len = x1 - x0;
            if (len <= 0.01f) return;
            float length = Mathf.Max(0.001f, wall.bounds.size.x);
            float wantSeg = wallSegmentCells * cellSize;
            int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
            float seg = len / count;
            float sc = seg / length;
            float th = wall.bounds.size.z * sc;
            Transform group = new GameObject("CapWall").transform;
            group.SetParent(parent, false);
            for (int i = 0; i < count; i++)
            {
                Vector3 pos = new Vector3(x0 + (i + 0.5f) * seg, floorTop, z + outward * th * 0.5f);
                Place(wall, group, pos, yaw, new Vector3(sc, sc * wallHeightMul, sc), false,
                    tint ? "Wall" : null, wallTint);
            }
        }

        void OuterStrip(float x0, float x1, float z0, float z1, float top, string name)
        {
            float w = x1 - x0, d = z1 - z0;
            if (w <= 0.01f || d <= 0.01f) return;
            Transform group = new GameObject(name).transform;
            group.SetParent(parent, false);

            int nx = Mathf.Max(1, Mathf.RoundToInt(w / tileSize));
            int nz = Mathf.Max(1, Mathf.RoundToInt(d / tileSize));
            float tx = w / nx, tz = d / nz;
            float offset = seed * 3.17f;

            for (int ix = 0; ix < nx; ix++)
            {
                for (int iz = 0; iz < nz; iz++)
                {
                    Piece piece = tiles[rng.Next(tiles.Count)];
                    float sx = tx / Mathf.Max(0.001f, piece.bounds.size.x);
                    float sz = tz / Mathf.Max(0.001f, piece.bounds.size.z);
                    Vector3 pos = new Vector3(x0 + (ix + 0.5f) * tx, top, z0 + (iz + 0.5f) * tz);
                    // 回転は180度単位だけ(縦横の長さが違うタイルでも隙間が出ないように)
                    float yaw = randomRotateFloor ? rng.Next(2) * 180f : 0f;

                    int variant = 0;
                    if (tint && floorVariation > 0f)
                    {
                        float n = Mathf.PerlinNoise(pos.x / (variationScale * cellSize) + offset,
                                                    pos.z / (variationScale * cellSize) - offset);
                        variant = n < 0.45f ? 1 : 0;
                    }
                    Color c = outerTint * (variant == 1 ? 1f - floorVariation : 1f);
                    c.a = 1f;
                    Place(piece, group, pos, yaw, new Vector3(sx, Mathf.Min(sx, sz), sz), true,
                        tint ? $"Outer{variant}" : null, c);
                }
            }
        }
    }

    // 盤面内に壁のかたまりを作る。四方を壁で囲み、上面をタイルでふさぎ、
    // GridObstacle(覆うマスを通行不可にする)とコライダーを付ける。
    private void BuildObstacles(Transform parent, StringBuilder log)
    {
        if (obstacles == null || obstacles.Count == 0) return;

        Piece wall = wallPrefab != null ? Measure(wallPrefab, true) : null;
        List<Piece> tops = new List<Piece>();
        foreach (GameObject p in floorPrefabs)
            if (p != null) tops.Add(Measure(p, false));
        System.Random rng = new System.Random(seed + 101);
        float flip = flipWall ? 180f : 0f;
        int carpetLeft = (gridWidth - carpetWidthCells) / 2;

        foreach (ObstacleSpec o in obstacles)
        {
            if (o == null) continue;
            Vector2Int c = o.cell;
            Vector2Int size = new Vector2Int(Mathf.Max(1, o.size.x), Mathf.Max(1, o.size.y));
            if (c.x < 0 || c.y < 0 || c.x + size.x > gridWidth || c.y + size.y > gridHeight)
            {
                Debug.LogWarning($"Castle Stage Generator: 障害物 ({c.x},{c.y}) {size.x}x{size.y} が盤面からはみ出すので作りません。");
                continue;
            }
            if (carpet && c.x < carpetLeft + carpetWidthCells && c.x + size.x > carpetLeft)
                Debug.LogWarning($"Castle Stage Generator: 障害物 ({c.x},{c.y}) が絨毯の上に重なっています。");

            GameObject block = new GameObject($"Obstacle_{c.x}_{c.y}_{size.x}x{size.y}");
            block.transform.SetParent(parent, false);

            float x0 = c.x * cellSize, x1 = (c.x + size.x) * cellSize;
            float z0 = c.y * cellSize, z1 = (c.y + size.y) * cellSize;
            float heightMul = Mathf.Max(0.05f, o.heightMul);
            float height;

            if (wall != null)
            {
                float baseScale = wallSegmentCells * cellSize / Mathf.Max(0.001f, wall.bounds.size.x);
                height = wall.bounds.size.y * baseScale * wallHeightMul * heightMul;
                // 4面。壁の正面(+Z)を外側へ向ける: 北=0 南=180 東=90 西=-90
                Face(new Vector3(x0, 0f, z1), Vector3.right, x1 - x0, 0f, Vector3.back);
                Face(new Vector3(x0, 0f, z0), Vector3.right, x1 - x0, 180f, Vector3.forward);
                Face(new Vector3(x1, 0f, z0), Vector3.forward, z1 - z0, 90f, Vector3.left);
                Face(new Vector3(x0, 0f, z0), Vector3.forward, z1 - z0, -90f, Vector3.right);
            }
            else
            {
                // 壁のプレハブが無いときは石の箱
                height = 2f * cellSize * heightMul;
                GameObject box = GameObject.CreatePrimitive(PrimitiveType.Cube);
                box.name = "Block";
                DestroyImmediate(box.GetComponent<Collider>());
                box.transform.SetParent(block.transform, false);
                box.transform.localPosition = new Vector3((x0 + x1) * 0.5f, floorTop + height * 0.5f, (z0 + z1) * 0.5f);
                box.transform.localScale = new Vector3(x1 - x0, height, z1 - z0);
                box.GetComponent<MeshRenderer>().sharedMaterial = GetFlatMaterial("ObstacleStone", outerTint * 0.7f);
            }

            // 上面をタイルでふさぐ(上からのカメラで中が空洞に見えないように)
            if (tops.Count > 0)
            {
                Transform capGroup = new GameObject("Top").transform;
                capGroup.SetParent(block.transform, false);
                for (int x = 0; x < size.x; x++)
                    for (int z = 0; z < size.y; z++)
                    {
                        Piece piece = tops[rng.Next(tops.Count)];
                        float sx = cellSize / Mathf.Max(0.001f, piece.bounds.size.x);
                        float sz = cellSize / Mathf.Max(0.001f, piece.bounds.size.z);
                        Vector3 pos = new Vector3(x0 + (x + 0.5f) * cellSize, floorTop + height, z0 + (z + 0.5f) * cellSize);
                        Color col = outerTint; col.a = 1f;
                        Place(piece, capGroup, pos, rng.Next(4) * 90f, new Vector3(sx, Mathf.Min(sx, sz), sz), true,
                            tint ? "Outer0" : null, col);
                    }
            }

            if (obstacleCollider)
            {
                BoxCollider bc = block.AddComponent<BoxCollider>();
                bc.center = new Vector3((x0 + x1) * 0.5f, floorTop + height * 0.5f, (z0 + z1) * 0.5f);
                bc.size = new Vector3(x1 - x0, height, z1 - z0);
            }
            block.AddComponent<GridObstacle>().Configure(c, size);
            log.Append($" 障害物=({c.x},{c.y})から{size.x}x{size.y}");

            // edgeStart から dir 方向に len の長さの面を、壁を並べて作る。inward は内側(箱の中心側)
            void Face(Vector3 edgeStart, Vector3 dir, float len, float yaw, Vector3 inward)
            {
                float wantSeg = wallSegmentCells * cellSize;
                int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
                float seg = len / count;
                float sc = seg / Mathf.Max(0.001f, wall.bounds.size.x);
                float sy = height / Mathf.Max(0.001f, wall.bounds.size.y);
                float th = wall.bounds.size.z * sc;
                for (int i = 0; i < count; i++)
                {
                    // 壁の外側の面がマスの境目にそろうよう、厚みの半分だけ内側へ
                    Vector3 pos = edgeStart + dir * ((i + 0.5f) * seg) + inward * (th * 0.5f);
                    pos.y = floorTop;
                    Place(wall, block.transform, pos, yaw + flip, new Vector3(sc, sy, sc), false,
                        tint ? "Wall" : null, wallTint);
                }
            }
        }
    }

    // ------------------------------------------------------------ マップチップ

    // 1マス分の壁ブロック(1)と低い石垣(2)をプレハブにし、マップチップセットに登録する。
    // 原点 = マスの中心・グリッドの高さ。四面は Face_N/S/E/W(隣が同じチップなら実行時に消える)。
    private void BuildMapChips()
    {
        materialCache.Clear();
        EnsureFolder(chipFolder);
        if (tint) EnsureFolder(outputFolder);

        GameObject wallChip = SaveChip(BuildChip("Castle_Wall", chipWallHeightMul));
        GameObject obstacleChip = SaveChip(BuildChip("Castle_Obstacle", chipObstacleHeightMul));

        string setPath = $"{chipFolder}/{rootName}_TileChips.asset";
        TileChipSet set = AssetDatabase.LoadAssetAtPath<TileChipSet>(setPath);
        if (set == null)
        {
            set = CreateInstance<TileChipSet>();
            AssetDatabase.CreateAsset(set, setPath);
        }
        set.EditorSet(rootName, cellSize, new List<TileChipSet.Chip>
        {
            new TileChipSet.Chip { value = 1, note = "通行不可(壁)", prefab = wallChip, hideOnBoardEdge = hideChipsOnBoardEdge },
            new TileChipSet.Chip { value = 2, note = "障害物(低い石垣)", prefab = obstacleChip, hideOnBoardEdge = hideChipsOnBoardEdge },
        });
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
        EditorGUIUtility.PingObject(set);
        Debug.Log($"Castle Stage Generator: マップチップを作りました {setPath}", set);
    }

    private GameObject BuildChip(string name, float heightMul)
    {
        Piece wall = Measure(WallSource(), true);
        float flip = flipWall ? 180f : 0f;
        float h = cellSize * 0.5f;
        float baseScale = wallSegmentCells * cellSize / Mathf.Max(0.001f, wall.bounds.size.x);
        float height = wall.bounds.size.y * baseScale * wallHeightMul * Mathf.Max(0.05f, heightMul);
        float sc = cellSize / Mathf.Max(0.001f, wall.bounds.size.x); // 壁1枚 = 1マス
        float sy = height / Mathf.Max(0.001f, wall.bounds.size.y);
        float th = wall.bounds.size.z * sc;

        GameObject root = new GameObject(name);
        Face("Face_N", new Vector3(0f, 0f, h), 0f, Vector3.back);
        Face("Face_S", new Vector3(0f, 0f, -h), 180f, Vector3.forward);
        Face("Face_E", new Vector3(h, 0f, 0f), 90f, Vector3.left);
        Face("Face_W", new Vector3(-h, 0f, 0f), -90f, Vector3.right);

        // 上面(上からのカメラで中が空洞に見えないように)
        GameObject top = floorPrefabs.Find(p => p != null);
        if (top != null)
        {
            Piece piece = Measure(top, false);
            float sx = cellSize / Mathf.Max(0.001f, piece.bounds.size.x);
            float sz = cellSize / Mathf.Max(0.001f, piece.bounds.size.z);
            Transform g = new GameObject("Top").transform;
            g.SetParent(root.transform, false);
            Color col = outerTint; col.a = 1f;
            Place(piece, g, new Vector3(0f, floorTop + height, 0f), 0f, new Vector3(sx, Mathf.Min(sx, sz), sz), true,
                tint ? "Outer0" : null, col);
        }
        return root;

        void Face(string faceName, Vector3 edgeCenter, float yaw, Vector3 inward)
        {
            Transform g = new GameObject(faceName).transform;
            g.SetParent(root.transform, false);
            Vector3 pos = edgeCenter + inward * (th * 0.5f);
            pos.y = floorTop;
            Place(wall, g, pos, yaw + flip, new Vector3(sc, sy, sc), false, tint ? "Wall" : null, wallTint);
        }
    }

    private GameObject SaveChip(GameObject temp)
    {
        string path = $"{chipFolder}/{temp.name}.prefab";
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(temp, path);
        DestroyImmediate(temp);
        return saved;
    }

    // ------------------------------------------------------------ 屋内の装飾

    // 壁沿いに、天井まで届く付け柱と垂れ幕を交互に並べる(壁のある辺だけ)
    // ------------------------------------------------------------ 城の家具

    // 盤面の外の床(壁際)だけに置く。盤面のマスには置かないので、移動・配置CSVとは関係しない。
    //   奥の壁(扉側)  : 扉の両側に燭台、奥の隅に宝箱
    //   左右の壁 奥側 : 書庫(本棚を付け柱の間に並べる)
    //   左右の壁 手前 : 武器庫(武器立て)
    //   手前の隅      : 木箱を積み、樽を添える(物資置き場)
    //   絨毯の入口    : 燭台
    // 松明・付け柱・扉・隅の柱とは重ならないようにずらす。置けない所は飛ばす。
    private void BuildFurniture(Transform parent, System.Random rng)
    {
        if (Mathf.Min(SideCells, NorthCells) < 1)
        {
            Debug.LogWarning("Castle Stage Generator: 盤面の外の床が 0 マスなので、家具は置きません(「盤面の外の床」を 1 以上に)。");
            return;
        }
        float x0 = -SideCells * cellSize, x1 = (gridWidth + SideCells) * cellSize;
        float z0 = -SouthCells * cellSize, z1 = (gridHeight + NorthCells) * cellSize;
        float cx = gridWidth * 0.5f * cellSize;
        float band = Mathf.Min(SideCells, NorthCells) * cellSize;       // 盤面の外の床の幅
        float flipYaw = furnitureFaceFlip ? 180f : 0f;
        Piece shelf = bookshelfPrefab != null ? Measure(bookshelfPrefab, false) : null;
        Piece rack = weaponRackPrefab != null ? Measure(weaponRackPrefab, false) : null;
        Piece chest = chestPrefab != null ? Measure(chestPrefab, false) : null;
        Piece candle = candelabraPrefab != null ? Measure(candelabraPrefab, false) : null;
        Piece crate = cratePrefab != null ? Measure(cratePrefab, false) : null;
        Piece barrel = barrelPrefab != null ? Measure(barrelPrefab, false) : null;
        Piece armor = armorPrefab != null ? Measure(armorPrefab, false) : null;

        // ---- 避ける場所(XZ の円)
        var blockers = new List<Vector4>(); // x, z, 半径
        void Block2(float x, float z, float r) => blockers.Add(new Vector4(x, z, r, 0f));
        foreach (Vector3 t in torchSpots) Block2(t.x, t.z, 0.45f * cellSize);
        float cornerR = Mathf.Max(0.9f, pillarSizeCells * 0.8f) * cellSize;
        Block2(x0, z0, cornerR); Block2(x1, z0, cornerR); Block2(x0, z1, cornerR); Block2(x1, z1, cornerR);
        foreach (WallSpot w in planPilasters) Block2(w.pos.x, w.pos.z, 0.45f * cellSize);
        if (wallNorth && doorHalfSpan > 0f) Block2(cx, z1, doorHalfSpan + 0.2f * cellSize);

        bool Free(float x, float z, float r)
        {
            foreach (Vector4 b in blockers)
            {
                float dx = x - b.x, dz = z - b.y;
                if (dx * dx + dz * dz < (r + b.z) * (r + b.z)) return false;
            }
            // 盤面のマスにはみ出さない(少しだけ許す)
            bool onBoard = x > 0.05f && x < gridWidth * cellSize - 0.05f && z > 0.05f && z < gridHeight * cellSize - 0.05f;
            return !onBoard;
        }

        // 置く。高さ h(m) に合わせて等倍で拡大。yaw は「正面(+Z)を向けたい向き」
        GameObject Put(Piece p, float x, float z, float yaw, float h, float yOffset = 0f)
        {
            float u = h / Mathf.Max(0.001f, p.bounds.size.y);
            GameObject go = Place(p, parent, new Vector3(x, floorTop + yOffset, z), yaw + flipYaw, Vector3.one * u, false, null, Color.white);
            float r = Mathf.Max(p.bounds.size.x, p.bounds.size.z) * u * 0.5f;
            Block2(x, z, r * 0.9f);
            return go;
        }
        float Scale(Piece p, float h) => h / Mathf.Max(0.001f, p.bounds.size.y);
        float Twist() => ((float)rng.NextDouble() * 2f - 1f) * Mathf.Max(0f, crateTwist);
        float HalfW(Piece p, float h) => p.bounds.size.x * Scale(p, h) * 0.5f;
        float HalfD(Piece p, float h) => p.bounds.size.z * Scale(p, h) * 0.5f;

        // 壁に背を向けて並べる。a = 壁沿いの位置(希望)。置けなければ前後に少しずつずらす
        int placed = 0;
        bool AlongWall(Piece p, float h, bool west, float a, float aMin, float aMax, float yawExtra = 0f)
        {
            if (p == null) return false;
            float hw = HalfW(p, h), hd = HalfD(p, h);
            if (hd * 2f > band - 0.1f) hd = Mathf.Max(0.05f, band * 0.5f - 0.05f);
            float inset = hd + 0.08f * cellSize;
            float x = west ? x0 + inset : x1 - inset;
            float yaw = west ? 90f : -90f;
            float r = Mathf.Max(hw, hd);
            for (int k = 0; k < 9; k++)
            {
                float off = (k % 2 == 1 ? 1 : -1) * ((k + 1) / 2) * 0.35f * cellSize;
                float z = a + off;
                if (z - hw < aMin || z + hw > aMax) continue;
                if (!Free(x, z, r * 0.95f)) continue;
                Put(p, x, z, yaw + yawExtra, h);
                placed++;
                return true;
            }
            return false;
        }

        // 決めた位置にそのまま置く(左右対称にしたい物用。ずらさない)。置けなければ置かない
        bool WallSpotFree(Piece p, float h, bool west, float a)
        {
            if (p == null) return false;
            float hw = HalfW(p, h), hd = HalfD(p, h);
            if (hd * 2f > band - 0.1f) hd = Mathf.Max(0.05f, band * 0.5f - 0.05f);
            float x = west ? x0 + hd + 0.08f * cellSize : x1 - hd - 0.08f * cellSize;
            return Free(x, a, Mathf.Max(hw, hd) * 0.9f);
        }

        bool AlongWallExact(Piece p, float h, bool west, float a, float yawExtra, float inset = 0f)
        {
            if (p == null) return false;
            float hw = HalfW(p, h), hd = HalfD(p, h);
            if (hd * 2f > band - 0.1f) hd = Mathf.Max(0.05f, band * 0.5f - 0.05f);
            float x = west ? x0 + hd + 0.08f * cellSize + inset : x1 - hd - 0.08f * cellSize - inset;
            if (!Free(x, a, Mathf.Max(hw, hd) * 0.9f)) return false;
            Put(p, x, a, (west ? 90f : -90f) + yawExtra, h);
            placed++;
            return true;
        }

        // ---- 左右の壁: 付け柱で区切った区画ごとに、奥=本棚 手前=武器立て
        float sideLen = z1 - z0;
        int pe2 = Mathf.Max(2, pilasterSpacingCells);
        // 区画の境目 = 壁飾りで立てた付け柱(西の壁。東も同じ位置)
        // 両端は壁飾りと同じ「隅の柱の分」にそろえる(本棚が垂れ幕の真下に来るように)
        float padF = Mathf.Max(0.6f, pillarSizeCells * 0.6f) * cellSize;
        var marks = new List<float> { z0 + padF };
        var pilZ = new List<float>();
        foreach (WallSpot w in planPilasters) if (w.side == 0 || w.side == 1) pilZ.Add(w.pos.z);
        pilZ.Sort();
        for (int i = 0; i < pilZ.Count; i++)
            if (i == 0 || Mathf.Abs(pilZ[i] - pilZ[i - 1]) > 0.01f) marks.Add(pilZ[i]);
        if (pilZ.Count == 0)
            for (float a = pe2 * cellSize; a < sideLen - 0.5f * cellSize; a += pe2 * cellSize) marks.Add(z0 + a);
        marks.Add(z1 - padF);
        float libraryFrom = z1 - sideLen * libraryRatio; // これより奥が書庫
        for (int side = 0; side < 2; side++)
        {
            bool west = side == 0;
            if (west ? !wallWest : !wallEast) continue;
            int armorBayCounter = 0;
            for (int i = 0; i + 1 < marks.Count; i++)
            {
                float a0 = marks[i] + 0.3f * cellSize, a1 = marks[i + 1] - 0.3f * cellSize;
                if (a1 - a0 < 1f * cellSize) continue;
                float mid = (a0 + a1) * 0.5f;
                bool library = mid >= libraryFrom;
                // 最も手前(カメラ側)の区画は物資置き場(隅の木箱・樽)。武器立ては置かないが、甲冑は立てられる
                bool storageBay = cornerStorage && i == 0 && !library;
                if (storageBay && !armorInStorageBay) continue;
                Piece p = library ? shelf : rack;
                float h = library ? bookshelfHeight : weaponRackHeight;
                int n = library ? shelvesPerBay : (weaponRacks ? racksPerBay : 0);
                bool usePieces = p != null && n > 0 && !storageBay;
                // 甲冑は武器立て・本棚とは別に決める(武器立てを置かなくても甲冑は立つ)
                bool bayMatches = armorBays == ArmorBays.全部の区画 || (library ? armorBays == ArmorBays.書庫だけ : armorBays == ArmorBays.武器庫だけ);
                bool wantArmor = armoryArmor && armor != null && bayMatches;
                if (bayMatches && armoryArmor)
                {
                    // 何区画ごと: 条件に合う区画を数えて、その番号で決める(左右の壁は同じ区画になる)
                    wantArmor &= armorBayCounter % Mathf.Max(1, armorEveryBays) == 0;
                    armorBayCounter++;
                }
                if (wantArmor) mid += armorAlongOffset * cellSize;
                if (!usePieces && !wantArmor) continue;
                float w = usePieces ? HalfW(p, h) * 2f + 0.06f * cellSize : 0f;
                // 区画の中央に n 個ならべる(本棚は隙間なく、武器立ては少し空ける)
                float step = library ? w : w + 0.8f * cellSize;
                float rowHalf = usePieces ? step * (n - 1) * 0.5f + HalfW(p, h) : 0f;
                // 甲冑を区画の真ん中にまとめて立てる(数が多いときは間隔を空けて並べる)
                float aw = armor != null ? HalfW(armor, armorHeight) * 2f : 0f;
                int am = Mathf.Max(1, armorPerBay);
                float aStep = aw + Mathf.Max(0f, armorSpacing) * cellSize;
                float groupHalf = aw * 0.5f + aStep * (am - 1) * 0.5f;
                bool armorOk = false;
                if (wantArmor && mid - groupHalf >= a0 && mid + groupHalf <= a1)
                {
                    for (int q = 0; q < am; q++)
                    {
                        float az = mid + (q - (am - 1) * 0.5f) * aStep;
                        if (AlongWallExact(armor, armorHeight, west, az, armorYawOffset, armorFromWall * cellSize)) armorOk = true;
                    }
                }
                if (armorOk)
                {
                    // 甲冑は区画の真ん中(垂れ幕の真下)。本棚・武器立ては左右に同じ数ずつ、
                    // 両側とも置けるときだけ置く(片側だけになって甲冑が寄って見えないように)
                    float gap = Mathf.Max(0f, armorRackGap) * cellSize;
                    float edge = groupHalf + gap;
                    int pairs = 0;
                    if (usePieces)
                    {
                        int perSide = Mathf.Max(1, (n + 1) / 2);
                        for (int k = 0; k < perSide; k++)
                        {
                            float off = edge + w * 0.5f + k * (w + gap);
                            if (mid - off - w * 0.5f < a0 || mid + off + w * 0.5f > a1) break; // 区画に入りきらない
                            if (!WallSpotFree(p, h, west, mid - off) || !WallSpotFree(p, h, west, mid + off)) break;
                            AlongWallExact(p, h, west, mid - off, 0f);
                            AlongWallExact(p, h, west, mid + off, 0f);
                            pairs++;
                        }
                    }
                    rowHalf = edge + pairs * (w + gap);
                }
                else if (usePieces)
                {
                    if (wantArmor)
                        Debug.LogWarning($"Castle Stage Generator: 区画の真ん中(z={mid:0.0})に甲冑を置けませんでした(松明・柱などと重なります)。甲冑の高さを下げるか「奥の壁からの距離」を見直してください。");
                    float first = mid - step * (n - 1) * 0.5f;
                    for (int k = 0; k < n; k++)
                        AlongWall(p, h, west, first + step * k, a0, a1);
                }
                // 武器立ての列の両端に樽
                if (!library && !storageBay && barrel != null && barrelsBesideRacks > 0 &&
                    (barrelLayout == BarrelLayout.武器立ての横 || barrelLayout == BarrelLayout.隅と武器立ての横))
                {
                    float bw = HalfW(barrel, barrelHeight) * 2f;
                    for (int e = 0; e < barrelsBesideRacks; e++)
                    {
                        float sign = e == 0 ? 1f : -1f; // 1個目は奥側、2個目は手前側
                        float a = mid + sign * (rowHalf + Mathf.Max(0f, barrelGap) + bw * 0.5f + 0.1f * cellSize);
                        AlongWall(barrel, barrelHeight, west, a, a0, a1);
                    }
                }
            }
        }

        // 燭台の灯り
        void CandleLight(GameObject c)
        {
            if (c == null || candle == null) return;
            GameObject lg = new GameObject("CandleLight");
            lg.transform.SetParent(c.transform, false);
            lg.transform.localPosition = new Vector3(0f, candle.bounds.size.y * 0.95f, 0f);
            Light l = lg.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = candleLightColor;
            l.range = Mathf.Max(0.5f, candleLightRange) * cellSize;
            l.intensity = Mathf.Max(0f, candleLightIntensity);
            l.shadows = LightShadows.None;
        }
        // 燭台を置く。重なるときは(自動でずらす設定なら)近くの空いた所を探す
        GameObject PutCandle(float x, float z, float yaw, float dxSign, float dzSign)
        {
            float r = 0.3f * cellSize;
            if (candleAutoShift && !Free(x, z, r))
            {
                bool ok = false;
                foreach (float dz in new[] { 0f, 0.3f, 0.6f })
                {
                    foreach (float dx in new[] { -0.25f, 0.35f, 0.75f, -0.5f })
                    {
                        float tx = x + dxSign * dx * cellSize, tz = z + dzSign * dz * cellSize;
                        if (Free(tx, tz, r)) { x = tx; z = tz; ok = true; break; }
                    }
                    if (ok) break;
                }
                if (!ok) return null;
            }
            placed++;
            return Put(candle, x, z, yaw, candelabraHeight);
        }

        // ---- 奥の壁: 扉の両側に燭台、隅に宝箱
        if (doorCandelabra && candle != null && wallNorth && doorHalfSpan > 0f)
        {
            for (int k = -1; k <= 1; k += 2)
            {
                float x = cx + k * (doorHalfSpan + doorCandleFromDoor * cellSize);
                float z = z1 - Mathf.Clamp(doorCandleFromWall * cellSize, 0.2f * cellSize, band - 0.2f * cellSize);
                // ずらすときは 扉から離れる向き・部屋の内側へ
                GameObject c = PutCandle(x, z, 180f, k, -1f);
                if (candelabraLight) CandleLight(c);
            }
        }
        // ---- 奥の壁: 扉の両側(燭台より外側)に飾り甲冑
        if (doorArmor && armor != null && wallNorth && doorHalfSpan > 0f)
        {
            float hw = HalfW(armor, armorHeight), hd = HalfD(armor, armorHeight);
            float r = Mathf.Max(hw, hd) * 0.9f;
            for (int k = -1; k <= 1; k += 2)
            {
                float z = z1 - Mathf.Clamp(doorArmorFromWall * cellSize, hd + 0.05f, Mathf.Max(hd + 0.05f, band - hd - 0.05f));
                float extra = 0f; // 重なってずらした分(後ろの甲冑も同じだけずらす)
                for (int c = 0; c < doorArmorCount; c++)
                {
                    bool ok = false;
                    float baseOff = doorHalfSpan + doorArmorFromDoor * cellSize + hw + c * (hw * 2f + Mathf.Max(0f, doorArmorSpacing) * cellSize);
                    // 重なるときは扉から離れる向きに少しずつずらす
                    for (int t = 0; t < 6 && !ok; t++)
                    {
                        float x = cx + k * (baseOff + extra + t * 0.3f * cellSize);
                        if (!Free(x, z, r)) continue;
                        Put(armor, x, z, 180f + armorYawOffset, armorHeight);
                        placed++;
                        extra += t * 0.3f * cellSize;
                        ok = true;
                    }
                    if (!ok) Debug.LogWarning("Castle Stage Generator: 扉の横に甲冑を置く場所が見つかりませんでした(「扉の端からの距離」を変えてみてください)。");
                }
            }
        }

        if (cornerChests && chest != null)
        {
            float hw = HalfW(chest, chestHeight), hd = HalfD(chest, chestHeight);
            for (int k = -1; k <= 1; k += 2)
            {
                // 隅の柱の少し内側、奥の壁に背を向ける
                float z = z1 - Mathf.Min(band * 0.5f, hd + 0.15f * cellSize) - 0.05f - chestCornerOffset.y * cellSize;
                for (int t = 0; t < 6; t++)
                {
                    float ox = chestCornerOffset.x * cellSize + t * 0.4f * cellSize;
                    float x = k < 0 ? x0 + cornerR + hw + 0.1f + ox
                                    : x1 - cornerR - hw - 0.1f - ox;
                    if (!Free(x, z, Mathf.Max(hw, hd) * 0.9f)) continue;
                    Put(chest, x, z, 180f, chestHeight);
                    placed++;
                    break;
                }
            }
        }

        // ---- 手前の隅: 木箱を積み、樽を添える
        if (cornerStorage && (crate != null || barrel != null))
        {
            for (int k = -1; k <= 1; k += 2)
            {
                bool west = k < 0;
                float sx = west ? 1f : -1f;          // 壁から内側へ
                float baseX = west ? x0 : x1;
                float baseZ = z0 + cornerR + 0.2f * cellSize;
                if (crate != null && crateFloorCount > 0)
                {
                    float cw = HalfW(crate, crateHeight) * 2f;
                    float x = baseX + sx * (cw * 0.5f + 0.1f * cellSize + crateCornerOffset.x * cellSize);
                    var floorZ = new List<float>();
                    for (int t = 0; t < crateFloorCount; t++)
                    {
                        float z = baseZ + cw * 0.5f + t * (cw + 0.04f) + crateCornerOffset.y * cellSize;
                        if (!Free(x, z, cw * 0.45f)) continue;
                        Put(crate, x, z, Twist(), crateHeight);
                        floorZ.Add(z);
                        placed++;
                    }
                    // 上の段: 床の木箱と木箱の間(1個しかなければその上)に少し小さく、回して積む
                    float u = Scale(crate, crateHeight * 0.85f);
                    for (int t = 0; t < crateTopCount && floorZ.Count > 0; t++)
                    {
                        if (floorZ.Count == 1 ? t >= 1 : t >= floorZ.Count - 1) break; // 支えの木箱が足りない
                        float z = floorZ.Count == 1 ? floorZ[0] : (floorZ[t] + floorZ[t + 1]) * 0.5f;
                        Place(crate, parent, new Vector3(x, floorTop + crateHeight, z),
                            15f + Twist() * 3f + flipYaw, Vector3.one * u, false, null, Color.white);
                        placed++;
                    }
                }
                if (barrel != null && barrelsPerCorner > 0 &&
                    (barrelLayout == BarrelLayout.手前の隅 || barrelLayout == BarrelLayout.隅と武器立ての横))
                {
                    float bw = HalfW(barrel, barrelHeight) * 2f;
                    float g = Mathf.Max(0f, barrelGap);
                    float cwid = crate != null ? HalfW(crate, crateHeight) * 2f : 0f;
                    float ox = barrelCornerOffset.x * cellSize, oz = barrelCornerOffset.y * cellSize;
                    for (int t = 0; t < barrelsPerCorner; t++)
                    {
                        float x, z;
                        if (barrelRow)
                        {
                            // 横の壁沿いに1列(木箱の奥から続ける)
                            x = baseX + sx * (bw * 0.5f + 0.1f * cellSize + ox);
                            float startZ = baseZ + (crate != null ? cwid * 2f + 0.1f : 0f);
                            z = startZ + bw * 0.5f + t * (bw + g) + oz;
                        }
                        else
                        {
                            // 木箱の横に2列で固める
                            int col = t / 2, row = t % 2;
                            x = baseX + sx * (cwid + 0.15f * cellSize + bw * (0.5f + col) + g * col + ox);
                            z = baseZ + bw * 0.5f + row * (bw + g) + col * 0.15f * cellSize + oz;
                        }
                        if (!Free(x, z, bw * 0.45f)) continue;
                        Put(barrel, x, z, (float)rng.NextDouble() * 360f, barrelHeight);
                        placed++;
                    }
                }
            }
        }

        // ---- 絨毯の入口(手前)の両側に燭台
        if (entranceCandelabra && candle != null)
        {
            float half = carpetWidthCells * cellSize * 0.5f;
            for (int k = -1; k <= 1; k += 2)
            {
                float x = cx + k * (half + entranceCandleFromCarpet * cellSize);
                float z = entranceCandleZ * cellSize;
                GameObject c = PutCandle(x, z, 0f, k, -1f);
                if (entranceCandleLight) CandleLight(c);
            }
        }

        // ---- 自由に置く燭台・樽(マス座標。(0,0)=盤面の左手前のマスの中心)
        Vector3 CellPos(Vector2 v) => new Vector3((v.x + 0.5f) * cellSize, 0f, (v.y + 0.5f) * cellSize);
        float FaceCenter(Vector3 pos)
        {
            Vector3 d = new Vector3(cx - pos.x, 0f, (z0 + z1) * 0.5f - pos.z);
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }
        if (candle != null)
            foreach (Vector2 v in extraCandelabras)
            {
                Vector3 pos = CellPos(v);
                GameObject c = Put(candle, pos.x, pos.z, FaceCenter(pos), candelabraHeight);
                placed++;
                if (entranceCandleLight) CandleLight(c);
            }
        if (barrel != null)
            foreach (Vector2 v in extraBarrels)
            {
                Vector3 pos = CellPos(v);
                Put(barrel, pos.x, pos.z, (float)rng.NextDouble() * 360f, barrelHeight);
                placed++;
            }
        if (crate != null)
            foreach (Vector3 v in extraCrates)
            {
                Vector3 pos = CellPos(new Vector2(v.x, v.y));
                int levels = Mathf.Clamp(Mathf.RoundToInt(v.z), 1, 4);
                for (int lv = 0; lv < levels; lv++)
                {
                    float hgt = crateHeight * Mathf.Pow(0.9f, lv);
                    float yOff = 0f;
                    for (int q = 0; q < lv; q++) yOff += crateHeight * Mathf.Pow(0.9f, q);
                    Place(crate, parent, new Vector3(pos.x, floorTop + yOff, pos.z),
                        Twist() + lv * 12f + flipYaw, Vector3.one * Scale(crate, hgt), false, null, Color.white);
                    placed++;
                }
                Block2(pos.x, pos.z, HalfW(crate, crateHeight));
            }
        if (chest != null)
            foreach (Vector3 v in extraChests)
            {
                Vector3 pos = CellPos(new Vector2(v.x, v.y));
                Put(chest, pos.x, pos.z, 180f + v.z, chestHeight);
                placed++;
            }
        if (armor != null)
            foreach (Vector3 v in extraArmors)
            {
                Vector3 pos = CellPos(new Vector2(v.x, v.y));
                Put(armor, pos.x, pos.z, 180f + v.z + armorYawOffset, armorHeight);
                placed++;
            }
        Debug.Log($"Castle Stage Generator: 家具を {placed} 個置きました。");
    }

    // 屋内の壁飾り: 壁ごとに「隅の柱〜隅の柱」(扉のある壁は「隅の柱〜扉の柱」)を等分して付け柱を立て、
    // 柱と柱の間(区画)の真ん中に垂れ幕、柱(または垂れ幕の両側)に松明。どの壁も左右対称になる。
    private void BuildInteriorDecor(Transform parent, Transform propParent, System.Random rng)
    {
        float x0 = -SideCells * cellSize, x1 = (gridWidth + SideCells) * cellSize;
        float z0 = -SouthCells * cellSize, z1 = (gridHeight + NorthCells) * cellSize;
        float wallH = Mathf.Max(1f, wallTopY - floorTop);
        Material cloth = GetFlatMaterial("Banner", bannerColor);
        Material gold = GetFlatMaterial("CarpetBorder", carpetBorderColor);
        Piece pp = pillarPrefab != null ? Measure(pillarPrefab, false) : null;
        bool legacy = torchPlacement == TorchPlacement.壁に等間隔;
        GameObject torchPrefab = wallProps.Find(g => g != null);
        Piece tp = torchPrefab != null ? Measure(torchPrefab, false) : null;

        int pilEvery = Mathf.Max(2, pilasterSpacingCells);
        float pad = Mathf.Max(0.6f, pillarSizeCells * 0.6f) * cellSize; // 隅の柱の分
        float pilW = 0.7f * cellSize;
        float pilFront = 0.3f * cellSize + pilW * 0.5f;               // 付け柱の部屋側の面
        float bw = Mathf.Max(0.3f, bannerWidthCells) * cellSize;
        float bh = wallH * bannerHeightRatio;
        float cy = floorTop + wallH * bannerCenterRatio;
        // 旗のモデル: 高さ=垂れ幕の長さ×倍率、幅は縦横比から(松明の間隔などもこの幅で決める)
        Piece bp = bannerPrefab != null ? Measure(bannerPrefab, false) : null;
        float bu = 1f;
        if (bp != null)
        {
            bh *= Mathf.Max(0.05f, bannerModelScale);
            bu = bh / Mathf.Max(0.001f, bp.bounds.size.y);
            bw = bp.bounds.size.x * bu;
        }

        // 区間 [a,b] を等分した付け柱の位置と、区画の真ん中
        void Split(float a, float b, List<float> pil, List<float> bays)
        {
            float L = b - a;
            if (L < 1f * cellSize) return;
            int n = Mathf.Max(1, Mathf.RoundToInt(L / (pilEvery * cellSize)));
            for (int i = 1; i < n; i++) pil.Add(a + L * i / n);
            for (int i = 0; i < n; i++) bays.Add(a + L * (i + 0.5f) / n);
        }

        void Side(int side, bool on, Vector3 start, Vector3 dir, float len, Vector3 inward, bool hasDoor)
        {
            if (!on) return;
            var pil = new List<float>();
            var bays = new List<float>();
            bool door = hasDoor && doorHalfSpan > 0f;
            if (legacy)
            {
                // 以前の方式: 端から一定間隔
                for (float a = pilEvery * cellSize; a < len - 0.5f * cellSize; a += pilEvery * cellSize) pil.Add(a);
                int banEvery = Mathf.Max(2, bannerSpacingCells);
                for (float a = banEvery * cellSize * 0.5f; a < len - 0.5f * cellSize; a += banEvery * cellSize) bays.Add(a);
            }
            else if (door)
            {
                // 扉の左側を決めて、右側は鏡写しにする(左右対称)
                var lp = new List<float>(); var lb = new List<float>();
                Split(pad, len * 0.5f - doorHalfSpan, lp, lb);
                foreach (float a in lp) { pil.Add(a); pil.Add(len - a); }
                if (bannersOnDoorWall) foreach (float a in lb) { bays.Add(a); bays.Add(len - a); }
            }
            else Split(pad, len - pad, pil, bays);

            // 扉の上や扉の柱にかかる垂れ幕・付け柱は除く(以前の方式のとき)
            if (door)
            {
                float lim = doorHalfSpan + 0.3f * cellSize;
                pil.RemoveAll(a => Mathf.Abs(a - len * 0.5f) < lim + pilW * 0.5f);
                bays.RemoveAll(a => Mathf.Abs(a - len * 0.5f) < lim + bw * 0.5f);
            }

            Quaternion faceIn = Quaternion.LookRotation(inward);
            float yaw = faceIn.eulerAngles.y;

            // 付け柱
            if (wallPilasters && pp != null)
            {
                float foot = Mathf.Max(0.001f, Mathf.Max(pp.bounds.size.x, pp.bounds.size.z));
                float sx = pilW / foot;
                float sy = wallH / Mathf.Max(0.001f, pp.bounds.size.y);
                foreach (float a in pil)
                {
                    Vector3 pos = start + dir * a + inward * (0.3f * cellSize);
                    pos.y = floorTop;
                    Place(pp, parent, pos, 0f, new Vector3(sx, sy, sx), false, tint ? "Wall" : null, wallTint);
                    planPilasters.Add(new WallSpot { pos = start + dir * a, inward = inward, along = a, side = side });
                }
            }

            // 垂れ幕
            if (wallBanners)
            {
                bool alongX = Mathf.Abs(dir.x) > 0.5f;
                foreach (float a in bays)
                {
                    if (bp != null)
                    {
                        // モデルの旗: 上端を棒の位置にそろえ、壁にぴったり付ける
                        float bDepth = bp.bounds.size.z * bu;
                        Vector3 bpos = start + dir * a + inward * (bDepth * 0.5f + 0.03f * cellSize);
                        bpos.y = cy + bh * 0.5f;
                        Place(bp, parent, bpos, yaw + (bannerFaceFlip ? 180f : 0f), Vector3.one * bu, true, null, Color.white);
                        planBanners.Add(new WallSpot { pos = start + dir * a, inward = inward, along = a, side = side });
                        continue;
                    }
                    Vector3 b = start + dir * a + inward * 0.06f * cellSize;
                    Vector3 size = alongX ? new Vector3(bw, bh, 0.05f) : new Vector3(0.05f, bh, bw);
                    Vector3 bar = alongX ? new Vector3(bw * 1.15f, 0.08f, 0.08f) : new Vector3(0.08f, 0.08f, bw * 1.15f);
                    Vector3 trim = alongX ? new Vector3(bw, 0.12f, 0.06f) : new Vector3(0.06f, 0.12f, bw);
                    Block(parent, "Banner", new Vector3(b.x, cy, b.z), size, cloth);
                    Block(parent, "BannerBar", new Vector3(b.x, cy + bh * 0.5f + 0.04f, b.z) + inward * 0.03f, bar, gold);
                    Block(parent, "BannerTrim", new Vector3(b.x, cy - bh * 0.5f + 0.06f, b.z) + inward * 0.01f, trim, gold);
                    planBanners.Add(new WallSpot { pos = start + dir * a, inward = inward, along = a, side = side });
                }
            }

            // 松明
            if (legacy || tp == null) return;
            var spots = new List<Vector2>(); // x=壁沿いの位置, y=壁からの距離(部屋側)
            if (torchPlacement == TorchPlacement.付け柱に付ける)
            {
                if (wallPilasters && pp != null) foreach (float a in pil) spots.Add(new Vector2(a, pilFront));
                else foreach (float a in pil) spots.Add(new Vector2(a, 0f)); // 付け柱なし: 柱の位置の壁に
            }
            else
            {
                float off = bw * 0.5f + Mathf.Max(0f, torchBannerGap) * cellSize;
                foreach (float a in bays)
                {
                    spots.Add(new Vector2(a - off, 0f));
                    spots.Add(new Vector2(a + off, 0f));
                }
            }
            if (door && torchesOnDoorFlank && doorFlankAlong.Count > 0)
                foreach (float a in doorFlankAlong) spots.Add(new Vector2(a, doorFlankFront));
            else if (door && torchesOnDoorFlank)
            {
                // 扉の柱がないとき: 扉の両脇の壁に
                spots.Add(new Vector2(len * 0.5f - doorHalfSpan - 0.4f * cellSize, 0f));
                spots.Add(new Vector2(len * 0.5f + doorHalfSpan + 0.4f * cellSize, 0f));
            }
            spots.Sort((p, q) => p.x.CompareTo(q.x));

            float depth = tp.bounds.size.z * propScale;
            foreach (Vector2 sp in spots)
            {
                if (sp.x < pad * 0.5f || sp.x > len - pad * 0.5f) continue;
                Vector3 pos = start + dir * sp.x + inward * (sp.y + Mathf.Max(0.15f * cellSize, depth * 0.4f));
                pos.y = floorTop + propHeight;
                GameObject torch = Place(tp, propParent, pos, yaw, Vector3.one * propScale, false, null, Color.white);
                if (propHeight < 2.6f) torchSpots.Add(pos); // 低い松明だけ家具の邪魔になる
                if (torchFire) AddFlame(torch, tp);
            }
        }

        if (wallPrefab == null) return;
        Side(0, wallWest, new Vector3(x0, 0f, z0), Vector3.forward, z1 - z0, Vector3.right, false);
        Side(1, wallEast, new Vector3(x1, 0f, z0), Vector3.forward, z1 - z0, Vector3.left, false);
        Side(2, wallNorth, new Vector3(x0, 0f, z1), Vector3.right, x1 - x0, Vector3.back, true);
        Side(3, wallSouth, new Vector3(x0, 0f, z0), Vector3.right, x1 - x0, Vector3.forward, false);
    }

    // 手前の列柱(壁と同じ高さの柱を等間隔に)
    private void Colonnade(Transform parent, float x0, float x1, float z)
    {
        GameObject post = pillarPrefab;
        if (post == null) return;
        Piece pp = Measure(post, false);
        float wallH = Mathf.Max(1f, wallTopY - floorTop);
        float foot = Mathf.Max(0.001f, Mathf.Max(pp.bounds.size.x, pp.bounds.size.z));
        float sx = 0.9f * cellSize / foot;
        float sy = wallH / Mathf.Max(0.001f, pp.bounds.size.y);
        Transform g = new GameObject("Colonnade").transform;
        g.SetParent(parent, false);
        int n = Mathf.Max(2, Mathf.RoundToInt((x1 - x0) / (4f * cellSize)) + 1);
        for (int i = 0; i < n; i++)
        {
            float x = Mathf.Lerp(x0 + 0.5f * cellSize, x1 - 0.5f * cellSize, i / (n - 1f));
            Place(pp, g, new Vector3(x, floorTop, z), 0f, new Vector3(sx, sy, sx), false, tint ? "Wall" : null, wallTint);
        }
    }

    // ------------------------------------------------------------ 外周の建築

    // 1辺ぶんの建築。origin から along 方向に length、outward は部屋から離れる向き、depth は使える奥行き
    // extStart / extEnd: 列の始まり・終わりを角の方へ延ばす長さ(そこにも城の上面があるときだけ)
    private void SideSkyline(Transform parent, Vector3 origin, Vector3 along, float length, Vector3 outward, float depth,
        float extStart, float extEnd, System.Random rng)
    {
        Material stone = SkylineStone();
        Material roof = GetFlatMaterial("CastleRoof", castleRoofColor);
        Mesh pyramid = SaveMeshAsset(PyramidMesh(), "CastlePyramid");
        Mesh cone = SaveMeshAsset(ConeMesh(16), "CastleCone");
        float top = wallTopY;
        float R(float lo, float hi) => lo + (float)rng.NextDouble() * (hi - lo);
        Vector3 P(float u, float o, float y) => origin + along * u + outward * o + Vector3.up * y;

        // 胸壁: 壁の外面のすぐ外側、壁の天端の上に並ぶ凹凸
        float step = 1.3f * cellSize;
        for (float a = step * 0.5f; a < length; a += step)
            Block(parent, "Merlon", P(a, 0.3f * cellSize, top + 0.35f * cellSize),
                Orient(along, new Vector3(0.65f * cellSize, 0.7f * cellSize, 0.5f * cellSize)), stone);
        // 胸壁の下の細い歩廊の縁
        Block(parent, "Parapet", P(length * 0.5f, 0.3f * cellSize, top + 0.05f * cellSize),
            Orient(along, new Vector3(length, 0.1f * cellSize, 0.6f * cellSize)), stone);

        // 城の棟(箱+四角錐の屋根)を2列。列の間と棟の間に少し隙間
        float rowStart = 2f * cellSize;
        for (int row = 0; row < 2; row++)
        {
            float d = R(4f, 6f) * cellSize;
            if (rowStart + d > depth) break;
            float a = -extStart + R(0f, 1f) * cellSize;
            float end = length + extEnd;
            while (a < end)
            {
                float l = R(5f, 8f) * cellSize;
                if (a + l > end)
                {
                    l = end - a;                       // 列の終わりに合わせて短くする
                    if (l < 2.5f * cellSize) break;    // 短すぎる棟は置かない
                }
                float h = R(hallHeightMin, hallHeightMax) * (row == 0 ? 1f : 1.35f);
                float center = rowStart + d * 0.5f;
                Vector3 c = P(a + l * 0.5f, center, top + h * 0.5f);
                Vector3 size = Orient(along, new Vector3(l, h, d));
                Block(parent, "Hall", c, size, stone);
                Roof(parent, "HallRoof", pyramid, roof, P(a + l * 0.5f, center, top + h),
                    new Vector3(size.x * 1.08f, Mathf.Min(l, d) * 0.45f, size.z * 1.08f));
                a += l + R(0.6f, 1.4f) * cellSize;

                // ときどき棟の間に塔
                if (rng.NextDouble() < 0.35)
                {
                    float r = R(1.1f, 1.6f) * cellSize;
                    Vector3 tp = P(a - 0.3f * cellSize, rowStart + r, 0f);
                    Tower(parent, tp, r, (top - floorTop) + h + R(2f, 4f), stone, roof, cone);
                }
            }
            rowStart += d + 1.5f * cellSize;
        }
    }

    // 手前のテラスの手すり・柱と、下りの大階段。階段で下がった高さを返す
    // 前室の奥行き(m)。屋内で、手前に壁が無いときだけ
    private float SouthHallLength() =>
        interiorMode && southHall && !(wallPrefab != null && wallSouth) ? Mathf.Max(1f, southHallCells) * cellSize : 0f;

    // 壁のモデルを1列に並べる(大広間の壁と同じ大きさ・同じ高さ)。inward = 壁の表(部屋側)の向き。
    // start〜start+dir*len の線が壁の表の面で、厚みは inward の反対側へ出る。
    private void WallLine(Transform parent, Vector3 start, Vector3 dir, float len, Vector3 inward)
    {
        if (wallPrefab == null || len < 0.05f) return;
        Piece wall = Measure(WallSource(), true);
        float length = Mathf.Max(0.001f, wall.bounds.size.x);
        float wantSeg = Mathf.Max(1, wallSegmentCells) * cellSize;
        float s = wantSeg / length;
        float thick = wall.bounds.size.z * s;
        float height = Mathf.Max(0.5f, wallTopY - floorTop);
        float unitH = wall.bounds.size.y * s;
        int rows = wallStackRows ? Mathf.Max(1, Mathf.RoundToInt(height / Mathf.Max(0.01f, unitH))) : 1;
        int count = Mathf.Max(1, Mathf.RoundToInt(len / wantSeg));
        float seg = len / count;
        float rowH = height / rows;
        Vector3 scale = new Vector3(seg / length * (1f + Mathf.Max(0f, wallSeamOverlap)),
            rowH / Mathf.Max(0.001f, wall.bounds.size.y) * (rows > 1 ? 1f + Mathf.Max(0f, wallRowOverlap) : 1f), s);
        float yaw = Quaternion.LookRotation(inward).eulerAngles.y + (flipWall ? 180f : 0f);
        for (int i = 0; i < count; i++)
            for (int r = 0; r < rows; r++)
            {
                float dz = ((i + r) & 1) == 1 ? 0.001f * cellSize : 0f;
                Vector3 pos = start + dir * ((i + 0.5f) * seg) - inward * (thick * 0.5f + dz);
                pos.y = floorTop + r * rowH;
                Place(wall, parent, pos, yaw, scale, false, tint ? "Wall" : null, wallTint);
            }
    }

    // 左右の壁の外の小部屋。xIn = 大広間の壁の外面、xOut = 小部屋の外壁の内面
    private void BuildAnnex(Transform parent, bool west, float xIn, float xOut, float zA, float zB, float wallT, System.Random rng)
    {
        Transform g = Child(parent, west ? "AnnexWest" : "AnnexEast");
        float x0 = Mathf.Min(xIn, xOut), x1 = Mathf.Max(xIn, xOut);
        Vector3 inward = west ? Vector3.right : Vector3.left;   // 外壁の表 = 大広間の方
        float depth = x1 - x0;

        // 床(大広間と同じタイル。奥ほど暗く)
        BuildAnnexFloor(g, x0, x1, zA, zB, xIn, rng);

        // 外壁・端の壁(設定でなくせる。なくすと床が暗闇に溶けて奥行きが出る)
        if (annexOuterWall) WallLine(g, new Vector3(xOut, 0f, zA), Vector3.forward, zB - zA, inward);
        float ex0 = west ? xOut - wallT : xOut, ex1 = west ? xOut : xOut + wallT;
        if (annexEndWall) WallLine(g, new Vector3(x0, 0f, zB), Vector3.right, depth, Vector3.back);
        if (annexOuterWall) WallLine(g, new Vector3(x0, 0f, zA), Vector3.right, depth, Vector3.forward);

        // 柱の列: 大広間の付け柱と同じ位置(奥行き方向)に、壁から一定の間隔で
        if (annexColumns && pillarPrefab != null)
        {
            Piece cp = Measure(pillarPrefab, false);
            float foot = Mathf.Max(0.001f, Mathf.Max(cp.bounds.size.x, cp.bounds.size.z));
            float size = Mathf.Max(0.7f, pillarSizeCells * 0.9f) * cellSize;
            float ch = wallTopY - floorTop;
            Vector3 csc = new Vector3(size / foot, ch / Mathf.Max(0.001f, cp.bounds.size.y), size / foot);
            var colZ = new List<float>();
            foreach (WallSpot w in planPilasters) if (w.side == (west ? 0 : 1)) colZ.Add(w.pos.z);
            if (colZ.Count == 0) for (float z = zA + 4f * cellSize; z < zB - 2f * cellSize; z += 8f * cellSize) colZ.Add(z);
            float step = Mathf.Max(2f, annexColumnSpacing) * cellSize;
            for (float dx = step; dx < depth - 1f * cellSize; dx += step)
            {
                float x = west ? xIn - dx : xIn + dx;
                foreach (float z in colZ)
                    Place(cp, g, new Vector3(x, floorTop, z), 0f, csc, false, tint ? "Wall" : null, wallTint);
            }
        }

        // 外の角は柱でふさぐ
        if (pillarPrefab != null && annexOuterWall)
        {
            Piece pp = Measure(pillarPrefab, false);
            float foot = Mathf.Max(0.001f, Mathf.Max(pp.bounds.size.x, pp.bounds.size.z));
            float size = Mathf.Max(pillarSizeCells * cellSize, wallT * 1.4f);
            float h = wallTopY - floorTop + 0.15f * cellSize;
            Vector3 sc = new Vector3(size / foot, h / Mathf.Max(0.001f, pp.bounds.size.y), size / foot);
            float cxCorner = (ex0 + ex1) * 0.5f;
            Place(pp, g, new Vector3(cxCorner, floorTop, zB + wallT * 0.5f), 0f, sc, false, tint ? "Wall" : null, wallTint);
            Place(pp, g, new Vector3(cxCorner, floorTop, zA - wallT * 0.5f), 0f, sc, false, tint ? "Wall" : null, wallTint);
        }

        // 仕切り: 大広間の付け柱の位置(なければ等間隔)。真ん中に出入口
        var cuts = new List<float>();
        foreach (WallSpot w in planPilasters)
            if (w.side == (west ? 0 : 1) && w.pos.z > zA + 2f * cellSize && w.pos.z < zB - 2f * cellSize) cuts.Add(w.pos.z);
        cuts.Sort();
        // 付け柱が細かすぎるときは間引く(小部屋の長さの目安に近づける)
        float want = Mathf.Max(3f, annexRoomCells) * cellSize;
        var kept = new List<float>();
        float last = zA;
        foreach (float z in cuts) if (z - last >= want * 0.75f && zB - z >= want * 0.5f) { kept.Add(z); last = z; }
        if (kept.Count == 0)
        {
            int n = Mathf.Max(1, Mathf.RoundToInt((zB - zA) / want));
            for (int i = 1; i < n; i++) kept.Add(zA + (zB - zA) * i / n);
        }
        float door = Mathf.Clamp(annexDoorCells * cellSize, 0f, depth - 1f * cellSize);
        float halfWallT = Mathf.Max(0.05f, wallT * 0.5f);
        if (annexPartitions)
        foreach (float z in kept)
        {
            float a = (depth - door) * 0.5f;
            // 仕切りの厚みの真ん中が z に来るよう、表の面を厚みの半分だけずらす
            WallLine(g, new Vector3(x0, 0f, z - halfWallT), Vector3.right, a, Vector3.back);
            WallLine(g, new Vector3(x0 + a + door, 0f, z - halfWallT), Vector3.right, a, Vector3.back);
        }

        if (!annexFurniture) return;
        // 部屋ごとに用途を変える: 倉庫 → 書庫 → 武器庫 → 宝物庫 → …
        var bounds = new List<float> { zA };
        bounds.AddRange(kept);
        bounds.Add(zB);
        Transform fur = Child(g, "AnnexFurniture");
        for (int i = 0; i + 1 < bounds.Count; i++)
        {
            float r0 = bounds[i] + 0.6f * cellSize, r1 = bounds[i + 1] - 0.6f * cellSize;
            if (r1 - r0 < 1.5f * cellSize) continue;
            // 外壁がないときは、家具を手前寄りの列に並べる(暗闇の手前で見える所)
            float line = annexOuterWall ? xOut : (west ? xIn - Mathf.Min(depth * 0.5f, 5f * cellSize) : xIn + Mathf.Min(depth * 0.5f, 5f * cellSize));
            AnnexRoomFurniture(fur, west, line, x0, x1, r0, r1, i % 4, rng);
        }
    }

    private void BuildAnnexFloor(Transform parent, float x0, float x1, float z0, float z1, float xIn, System.Random rng)
    {
        List<GameObject> list = floorPrefabs.FindAll(p => p != null);
        if (list.Count == 0) return;
        Piece tile = Measure(list[0], false);
        float ts = Mathf.Max(1, outerTileCells) * cellSize;
        int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / ts)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / ts));
        float tx = (x1 - x0) / nx, tz = (z1 - z0) / nz;
        float sxT = tx / Mathf.Max(0.001f, tile.bounds.size.x), szT = tz / Mathf.Max(0.001f, tile.bounds.size.z);
        Vector3 sc = new Vector3(sxT, Mathf.Min(sxT, szT), szT);
        Transform g = Child(parent, "Floor");
        for (int ix = 0; ix < nx; ix++)
            for (int iz = 0; iz < nz; iz++)
            {
                float x = x0 + (ix + 0.5f) * tx;
                // 奥ほど暗く(4段階)。大広間の壁のそばは明るいまま
                int lv = annexFadeFloor ? Mathf.Clamp(Mathf.FloorToInt(Mathf.Abs(x - xIn) / Mathf.Max(0.01f, x1 - x0) * 4f), 0, 3) : 0;
                float f = 1f - lv * 0.22f;
                Color c = new Color(outerTint.r * f, outerTint.g * f, outerTint.b * f, 1f);
                Place(tile, g, new Vector3(x, floorTop, z0 + (iz + 0.5f) * tz), 0f, sc, true,
                    tint ? (lv == 0 ? "Outer0" : $"AnnexFade{lv}") : null, c);
            }
    }

    // 小部屋の家具。家具は外壁に背を向けて並べる
    private void AnnexRoomFurniture(Transform parent, bool west, float xOut, float x0, float x1, float r0, float r1, int theme, System.Random rng)
    {
        float yawIn = west ? 90f : -90f;
        float mid = (r0 + r1) * 0.5f;
        float span = r1 - r0;
        void PutWall(GameObject prefab, float height, float z, float yawExtra = 0f)
        {
            if (prefab == null) return;
            Piece p = Measure(prefab, false);
            float u = height / Mathf.Max(0.001f, p.bounds.size.y);
            float d = p.bounds.size.z * u;
            float x = west ? xOut + d * 0.5f + 0.08f * cellSize : xOut - d * 0.5f - 0.08f * cellSize;
            Place(p, parent, new Vector3(x, floorTop, z), yawIn + yawExtra + (furnitureFaceFlip ? 180f : 0f), Vector3.one * u, false, null, Color.white);
        }
        void PutFree(GameObject prefab, float height, float x, float z, float yaw)
        {
            if (prefab == null) return;
            Piece p = Measure(prefab, false);
            float u = height / Mathf.Max(0.001f, p.bounds.size.y);
            Place(p, parent, new Vector3(x, floorTop, z), yaw, Vector3.one * u, false, null, Color.white);
        }
        float Wd(GameObject prefab, float height)
        {
            if (prefab == null) return 0f;
            Piece p = Measure(prefab, false);
            return p.bounds.size.x * height / Mathf.Max(0.001f, p.bounds.size.y);
        }
        float xMid = (x0 + x1) * 0.5f;
        switch (theme)
        {
            case 0: // 倉庫: 木箱を積み、樽を寄せる
                for (int k = 0; k < 3; k++)
                    PutWall(cratePrefab, crateHeight, mid + (k - 1) * (Wd(cratePrefab, crateHeight) + 0.05f), (float)rng.NextDouble() * 8f - 4f);
                PutFree(cratePrefab, crateHeight * 0.85f, west ? x0 + 0.5f * cellSize : x1 - 0.5f * cellSize, mid, 20f);
                PutFree(barrelPrefab, barrelHeight, xMid, r0 + 0.5f * cellSize, (float)rng.NextDouble() * 360f);
                PutFree(barrelPrefab, barrelHeight, xMid + 0.8f * cellSize, r0 + 0.6f * cellSize, (float)rng.NextDouble() * 360f);
                break;
            case 1: // 書庫: 本棚を外壁いっぱいに並べる
            {
                float w = Wd(bookshelfPrefab, bookshelfHeight) + 0.04f;
                int n = w > 0f ? Mathf.Clamp(Mathf.FloorToInt(span / w), 1, 6) : 0;
                for (int k = 0; k < n; k++) PutWall(bookshelfPrefab, bookshelfHeight, mid + (k - (n - 1) * 0.5f) * w);
                break;
            }
            case 2: // 武器庫: 武器立てを並べ、真ん中に甲冑
            {
                float w = Wd(weaponRackPrefab, weaponRackHeight) + 0.5f * cellSize;
                float ah = Mathf.Min(armorHeight, wallTopY - floorTop - 0.5f);
                float one = Wd(armorPrefab, ah);
                float aStep = one + Mathf.Max(0f, armorSpacing) * cellSize;
                int am = armorPrefab != null ? annexArmorCount : 0;
                for (int q = 0; q < am; q++) PutWall(armorPrefab, ah, mid + (q - (am - 1) * 0.5f) * aStep, armorYawOffset);
                float aw = am > 0 ? one * 0.5f + aStep * (am - 1) * 0.5f + 0.4f * cellSize : 0.2f * cellSize;
                for (int k = 0; k < 2; k++)
                {
                    float off = aw + w * (k + 0.5f);
                    if (off + w * 0.5f > span * 0.5f) break;
                    PutWall(weaponRackPrefab, weaponRackHeight, mid - off);
                    PutWall(weaponRackPrefab, weaponRackHeight, mid + off);
                }
                break;
            }
            default: // 宝物庫: 宝箱を並べ、燭台で挟む
                PutWall(chestPrefab, chestHeight, mid - 0.7f * cellSize);
                PutWall(chestPrefab, chestHeight, mid + 0.7f * cellSize);
                PutWall(candelabraPrefab, candelabraHeight, mid - 1.8f * cellSize);
                PutWall(candelabraPrefab, candelabraHeight, mid + 1.8f * cellSize);
                break;
        }
    }

    private float BuildTerraceAndStairs(Transform parent, float x0, float x1, float zBal, float zEnd, System.Random rng)
    {
        Transform g = new GameObject("TerraceStairs").transform;
        g.SetParent(parent, false);
        Material stone = SkylineStone();

        // 下りの大階段(横幅いっぱい)
        int n = Mathf.Max(1, stairSteps);
        float rise = 0.22f * cellSize, tread = 0.6f * cellSize;
        float drop = n * rise;
        float bottom = floorTop - drop - 0.3f;
        for (int i = 0; i < n; i++)
        {
            float zFront = zBal - (i + 1) * tread, zBack = zBal - i * tread;
            float y = floorTop - (i + 1) * rise;
            Block(g, "Step", new Vector3((x0 + x1) * 0.5f, (y + bottom) * 0.5f, (zFront + zBack) * 0.5f),
                new Vector3(x1 - x0, y - bottom, tread + 0.01f), stone);
        }
        // 階段の下の踊り場(その先はもや)
        float zLanding = zBal - n * tread;
        if (zLanding > zEnd)
            Block(g, "Landing", new Vector3((x0 + x1) * 0.5f, (floorTop - drop + bottom) * 0.5f, (zLanding + zEnd) * 0.5f),
                new Vector3(x1 - x0, floorTop - drop - bottom, zLanding - zEnd), stone);

        // 手すり(中央は階段の降り口として空ける)と柱
        GameObject rail = FindPrefabByName("Handrail_A");
        GameObject post = pillarPrefab != null ? pillarPrefab : FindPrefabByName("Pillar_A");
        float cx = gridWidth * cellSize * 0.5f;
        float gap = Mathf.Max(4f, gridWidth * 0.4f) * cellSize;
        if (rail != null)
        {
            Piece rp = Measure(rail, true);
            float len = Mathf.Max(0.001f, rp.bounds.size.x);
            void RailRun(float a, float b)
            {
                float span = b - a;
                if (span < 0.5f * cellSize) return;
                int cnt = Mathf.Max(1, Mathf.RoundToInt(span / (2f * cellSize)));
                float seg = span / cnt, sc = seg / len;
                for (int i = 0; i < cnt; i++)
                    Place(rp, g, new Vector3(a + (i + 0.5f) * seg, floorTop, zBal + 0.15f * cellSize), 0f,
                        new Vector3(sc, sc, sc), false, tint ? "Wall" : null, wallTint);
            }
            RailRun(x0, cx - gap * 0.5f);
            RailRun(cx + gap * 0.5f, x1);
        }
        if (post != null)
        {
            Piece pp = Measure(post, false);
            float s = 1.6f * cellSize / Mathf.Max(0.001f, pp.bounds.size.y);
            foreach (float x in new[] { cx - gap * 0.5f, cx + gap * 0.5f })
                Place(pp, g, new Vector3(x, floorTop, zBal + 0.15f * cellSize), 0f, Vector3.one * s, false, tint ? "Wall" : null, wallTint);
            for (float x = x0 + 3f * cellSize; x < cx - gap * 0.5f - cellSize; x += 6f * cellSize)
                Place(pp, g, new Vector3(x, floorTop, zBal + 0.15f * cellSize), 0f, Vector3.one * s * 0.85f, false, tint ? "Wall" : null, wallTint);
            for (float x = x1 - 3f * cellSize; x > cx + gap * 0.5f + cellSize; x -= 6f * cellSize)
                Place(pp, g, new Vector3(x, floorTop, zBal + 0.15f * cellSize), 0f, Vector3.one * s * 0.85f, false, tint ? "Wall" : null, wallTint);
        }
        return drop;
    }

    // along が X 方向なら size そのまま、Z 方向なら X と Z を入れ替える
    private static Vector3 Orient(Vector3 along, Vector3 sizeAlongX) =>
        Mathf.Abs(along.x) > 0.5f ? sizeAlongX : new Vector3(sizeAlongX.z, sizeAlongX.y, sizeAlongX.x);

    // 外周の建築用の石: 壁のプレハブのマテリアルを複製して繰り返しを細かくしたもの
    private Material SkylineStone()
    {
        string path = $"{outputFolder}/CastleSkylineStone{MatSuffix}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat != null) return mat;
        Material src = null;
        if (wallPrefab != null)
        {
            Renderer r = wallPrefab.GetComponentInChildren<Renderer>();
            if (r != null) src = r.sharedMaterial;
        }
        EnsureFolder(outputFolder);
        mat = src != null ? new Material(src) : new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        Color c = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white;
        c = new Color(c.r * outerTint.r, c.g * outerTint.g, c.b * outerTint.b, 1f);
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
        Vector2 tiling = new Vector2(2f, 2f);
        if (mat.HasProperty("_BaseMap")) mat.SetTextureScale("_BaseMap", tiling);
        if (mat.HasProperty("_BumpMap")) mat.SetTextureScale("_BumpMap", tiling);
        AssetDatabase.CreateAsset(mat, path);
        return mat;
    }

    private void Block(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        DestroyImmediate(go.GetComponent<Collider>());
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = size;
        go.GetComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    // 円柱の塔+張り出し+円錐の屋根。basePos の y は無視して床の高さから建てる
    private void Tower(Transform parent, Vector3 basePos, float radius, float height, Material stone, Material roof, Mesh cone)
    {
        Transform t = new GameObject("Tower").transform;
        t.SetParent(parent, false);
        t.localPosition = new Vector3(basePos.x, floorTop, basePos.z);

        GameObject body = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        body.name = "Body";
        DestroyImmediate(body.GetComponent<Collider>());
        body.transform.SetParent(t, false);
        body.transform.localPosition = new Vector3(0f, height * 0.5f, 0f);
        body.transform.localScale = new Vector3(radius * 2f, height * 0.5f, radius * 2f);
        body.GetComponent<MeshRenderer>().sharedMaterial = stone;
        GameObjectUtility.SetStaticEditorFlags(body, StaticEditorFlags.BatchingStatic);

        GameObject ring = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        ring.name = "Ring";
        DestroyImmediate(ring.GetComponent<Collider>());
        ring.transform.SetParent(t, false);
        ring.transform.localPosition = new Vector3(0f, height + 0.15f * cellSize, 0f);
        ring.transform.localScale = new Vector3(radius * 2.3f, 0.15f * cellSize, radius * 2.3f);
        ring.GetComponent<MeshRenderer>().sharedMaterial = stone;
        GameObjectUtility.SetStaticEditorFlags(ring, StaticEditorFlags.BatchingStatic);

        Roof(t, "Roof", cone, roof, new Vector3(0f, height + 0.3f * cellSize, 0f),
            new Vector3(radius * 2.5f, radius * 2.4f, radius * 2.5f));
    }

    private void Roof(Transform parent, string name, Mesh mesh, Material mat, Vector3 localPos, Vector3 size)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
    }

    private Mesh SaveMeshAsset(Mesh mesh, string name)
    {
        EnsureFolder(outputFolder);
        string path = $"{outputFolder}/{name}{MatSuffix}.asset";
        Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null)
        {
            DestroyImmediate(mesh);
            return existing;
        }
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    // 底面の半径0.5・高さ1・底が原点の円錐
    private static Mesh ConeMesh(int segments)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
            int b = verts.Count;
            verts.Add(new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)) * 0.5f);
            verts.Add(Vector3.up);
            verts.Add(new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)) * 0.5f);
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
        }
        return FinishOutward(verts, tris, "Cone");
    }

    // 底面が1×1・高さ1・底が原点の四角錐
    private static Mesh PyramidMesh()
    {
        Vector3[] c = { new Vector3(-0.5f, 0, -0.5f), new Vector3(0.5f, 0, -0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(-0.5f, 0, 0.5f) };
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i < 4; i++)
        {
            int b = verts.Count;
            verts.Add(c[i]); verts.Add(Vector3.up); verts.Add(c[(i + 1) % 4]);
            tris.Add(b); tris.Add(b + 1); tris.Add(b + 2);
        }
        return FinishOutward(verts, tris, "Pyramid");
    }

    // 面が外(中心軸から離れる向き)を向くように三角形の並びをそろえてメッシュにする
    private static Mesh FinishOutward(List<Vector3> v, List<int> t, string name)
    {
        for (int i = 0; i < t.Count; i += 3)
        {
            Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            Vector3 center = (a + b + c) / 3f;
            if (Vector3.Dot(n, new Vector3(center.x, 0f, center.z)) < 0f)
            {
                int tmp = t[i + 1];
                t[i + 1] = t[i + 2];
                t[i + 2] = tmp;
            }
        }
        Mesh m = new Mesh { name = name };
        m.SetVertices(v);
        m.SetTriangles(t, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    private static GameObject FindPrefabByName(string exactName)
    {
        foreach (string guid in AssetDatabase.FindAssets($"{exactName} t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (Path.GetFileNameWithoutExtension(path) == exactName)
                return AssetDatabase.LoadAssetAtPath<GameObject>(path);
        }
        return null;
    }

    private void BuildPillars(Transform parent, float wallThickness, StringBuilder log)
    {
        if (!placePillars || pillarPrefab == null) return;
        Piece pillar = Measure(pillarPrefab, false);
        float foot = Mathf.Max(0.001f, Mathf.Max(pillar.bounds.size.x, pillar.bounds.size.z));

        if (cornerPillars)
        {
            float size = Mathf.Max(pillarSizeCells * cellSize, wallThickness * Mathf.Max(1f, cornerPillarThickMul));
            float s = size / foot;
            float wallH = wallTopY - floorTop;
            // 壁と同じ高さ(+笠石の分だけ少し高く)にして、角のすき間と壁の切れ端を隠す
            Vector3 cs3 = cornerPillarFullHeight && wallPrefab != null && wallH > 0.1f
                ? new Vector3(s, (wallH + 0.15f * cellSize) / Mathf.Max(0.001f, pillar.bounds.size.y), s)
                : Vector3.one * s;
            float x0 = -SideCells * cellSize - wallThickness * 0.5f;
            float x1 = (gridWidth + SideCells) * cellSize + wallThickness * 0.5f;
            float z0 = -SouthCells * cellSize - wallThickness * 0.5f;
            float z1 = (gridHeight + NorthCells) * cellSize + wallThickness * 0.5f;

            if (wallNorth || wallWest) Place(pillar, parent, new Vector3(x0, floorTop, z1), 0f, cs3, false, tint ? "Wall" : null, wallTint);
            if (wallNorth || wallEast) Place(pillar, parent, new Vector3(x1, floorTop, z1), 0f, cs3, false, tint ? "Wall" : null, wallTint);
            if (wallSouth || wallWest) Place(pillar, parent, new Vector3(x0, floorTop, z0), 0f, cs3, false, tint ? "Wall" : null, wallTint);
            if (wallSouth || wallEast) Place(pillar, parent, new Vector3(x1, floorTop, z0), 0f, cs3, false, tint ? "Wall" : null, wallTint);
        }

        if (interiorPillars)
        {
            float s = pillarSizeCells * cellSize / foot;
            int carpetLeft = (gridWidth - carpetWidthCells) / 2;
            int leftX = carpetLeft - 1 - pillarDistanceFromCarpet;
            int rightX = carpetLeft + carpetWidthCells + pillarDistanceFromCarpet;
            List<Vector2Int> cells = new List<Vector2Int>();

            for (int z = pillarSpacing / 2; z < gridHeight; z += pillarSpacing)
            {
                if (leftX >= 0) cells.Add(new Vector2Int(leftX, z));
                if (rightX < gridWidth) cells.Add(new Vector2Int(rightX, z));
            }
            foreach (Vector2Int c in cells)
            {
                Vector3 pos = new Vector3((c.x + 0.5f) * cellSize, floorTop, (c.y + 0.5f) * cellSize);
                // 高さ: 柱ごとの指定 > 手前の柱 > 全体
                float h = interiorPillarHeight;
                if (frontPillarHeight > 0f && c.y < frontPillarRangeCells) h = frontPillarHeight;
                foreach (Vector3 o in pillarHeightOverrides)
                    if (Mathf.RoundToInt(o.x) == c.x && Mathf.RoundToInt(o.y) == c.y && o.z > 0f) h = o.z;
                Vector3 ps = h > 0f
                    ? new Vector3(s, h / Mathf.Max(0.001f, pillar.bounds.size.y), s)
                    : Vector3.one * s;
                GameObject holder = Place(pillar, parent, pos, 0f, ps, false, tint ? "Wall" : null, wallTint);
                // どのマスの柱かを覚えておく(CSVで障害物が置かれたマスの柱は再生時に自動で隠れる)
                if (holder != null) holder.AddComponent<GridDecor>().Configure(c, Vector2Int.one);
                // 当たり判定: マスを通行不可に(ゲーム開始時に GridObstacle が BattleGrid に設定する)
                if (holder != null && pillarBlocksMovement) holder.AddComponent<GridObstacle>().Configure(c, Vector2Int.one);
                if (holder != null && pillarCollider)
                {
                    BoxCollider bc = holder.AddComponent<BoxCollider>();
                    bc.center = new Vector3(0f, pillar.bounds.size.y * 0.5f, 0f);
                    bc.size = pillar.bounds.size;
                }
            }
            if (cells.Count > 0)
            {
                log.Append(pillarBlocksMovement ? " 柱のマス(通行不可)=" : " 柱のマス(通行可。通行不可にする場合は「柱のマスを通行不可にする」かCSV側で)=");
                foreach (Vector2Int c in cells) log.Append($"({c.x},{c.y}) ");
            }
        }
    }

    // ------------------------------------------------------------ 配置の共通処理

    private sealed class Piece
    {
        public GameObject prefab;
        public float alignYaw;   // 長い辺をX方向に揃えるための回転
        public Bounds bounds;    // alignYaw適用後、原点に置いたときの見た目の範囲
    }

    // プレハブを一時的に原点へ置き、見た目の大きさを測る。
    private static Piece Measure(GameObject prefab, bool alignLongSideToX)
    {
        float yaw = 0f;
        Bounds b = MeasureAt(prefab, 0f);
        if (alignLongSideToX && b.size.z > b.size.x)
        {
            yaw = 90f;
            b = MeasureAt(prefab, 90f);
        }
        return new Piece { prefab = prefab, alignYaw = yaw, bounds = b };
    }

    private static Bounds MeasureAt(GameObject prefab, float yaw)
    {
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        go.transform.SetPositionAndRotation(
            Vector3.zero, Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation);

        Renderer[] renderers = go.GetComponentsInChildren<Renderer>();
        Bounds b = new Bounds(Vector3.zero, Vector3.one);
        bool first = true;
        foreach (Renderer r in renderers)
        {
            if (r is ParticleSystemRenderer) continue;
            if (first) { b = r.bounds; first = false; }
            else b.Encapsulate(r.bounds);
        }
        DestroyImmediate(go);
        return b;
    }

    /// <summary>
    /// 空の親(holder)を作って位置・向き・大きさを持たせ、その子にプレハブを置く。
    /// topAnchor=true なら上面の中心、false なら底面の中心が pos に来る。
    /// </summary>
    private GameObject Place(Piece piece, Transform parent, Vector3 pos, float yaw, Vector3 scale,
        bool topAnchor, string tintKind, Color tintColor)
    {
        GameObject holder = new GameObject(piece.prefab.name);
        holder.transform.SetParent(parent, false);
        holder.transform.localPosition = pos;
        holder.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
        holder.transform.localScale = scale;

        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(piece.prefab, holder.transform);
        Vector3 anchor = new Vector3(
            piece.bounds.center.x,
            topAnchor ? piece.bounds.max.y : piece.bounds.min.y,
            piece.bounds.center.z);
        inst.transform.localRotation = Quaternion.Euler(0f, piece.alignYaw, 0f) * piece.prefab.transform.rotation;
        inst.transform.localPosition = -anchor;
        inst.transform.localScale = piece.prefab.transform.localScale;

        if (removeColliders)
            foreach (Collider c in inst.GetComponentsInChildren<Collider>(true))
                DestroyImmediate(c);

        if (tintKind != null)
        {
            foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null) mats[i] = GetTinted(mats[i], tintKind, tintColor);
                r.sharedMaterials = mats;
            }
        }

        // 開け閉めする扉はStaticにすると動かなくなるので外す
        if (inst.GetComponentInChildren<CastleDoubleDoor>(true) != null) return holder;
        GameObjectUtility.SetStaticEditorFlags(holder, StaticEditorFlags.BatchingStatic);
        foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);
        return holder;
    }

    // ------------------------------------------------------------ 松明の火

    private int torchIndex;

    // 小物(松明)のてっぺんに TorchFlame を付ける。holderの+Zは部屋側を向いている
    private void AddFlame(GameObject holder, Piece piece)
    {
        GameObject go = new GameObject("TorchFlame");
        go.transform.SetParent(holder.transform, false);
        float sc = Mathf.Max(0.001f, propScale);
        go.transform.localPosition = new Vector3(0f, piece.bounds.size.y, 0f) + flameOffset / sc;

        bool withLight = torchLights && torchIndex % lightEveryTorches == 0;
        torchIndex++;
        TorchFlame flame = go.AddComponent<TorchFlame>();
        flame.Configure(GetTorchFlameMaterial(), flameSize, withLight);
    }

    // 炎用の加算合成マテリアルとテクスチャをアセットとして保存する(ビルドでも確実に表示されるように)
    private Material GetTorchFlameMaterial()
    {
        EnsureFolder(outputFolder);
        string matPath = $"{outputFolder}/TorchFlame{MatSuffix}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat != null) return mat;

        string texPath = $"{outputFolder}/TorchGlow{MatSuffix}.png";
        Texture2D tmp = TorchFlame.CreateGlowTexture(128);
        File.WriteAllBytes(texPath, tmp.EncodeToPNG());
        DestroyImmediate(tmp);
        AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
        if (AssetImporter.GetAtPath(texPath) is TextureImporter ti)
        {
            ti.alphaIsTransparency = true;
            ti.wrapMode = TextureWrapMode.Clamp;
            ti.SaveAndReimport();
        }
        Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);

        mat = TorchFlame.CreateFlameMaterial(tex);
        if (mat == null) return null;
        AssetDatabase.CreateAsset(mat, matPath);
        return mat;
    }

    private static Transform Child(Transform parent, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static Transform Child(GameObject root, string name)
    {
        GameObject go = new GameObject(name);
        go.transform.SetParent(root.transform, false);
        return go.transform;
    }

    // ------------------------------------------------------------ マテリアル

    // 元のマテリアルをコピーして色を掛けた別ファイルを作る(元は書き換えない)。
    private Material GetTinted(Material src, string kind, Color mul)
    {
        if (src.name.Contains(MatSuffix)) return src;
        string key = src.GetInstanceID() + kind;
        if (materialCache.TryGetValue(key, out Material cached)) return cached;

        string path = $"{outputFolder}/{Sanitize(src.name)}{MatSuffix}_{kind}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            mat = new Material(src);
            AssetDatabase.CreateAsset(mat, path);
        }
        else
        {
            mat.shader = src.shader;
            mat.CopyPropertiesFromMaterial(src);
        }

        string prop = mat.HasProperty("_BaseColor") ? "_BaseColor" : mat.HasProperty("_Color") ? "_Color" : null;
        if (prop != null)
        {
            Color c = src.GetColor(prop);
            mat.SetColor(prop, new Color(c.r * mul.r, c.g * mul.g, c.b * mul.b, c.a));
        }
        EditorUtility.SetDirty(mat);
        materialCache[key] = mat;
        return mat;
    }

    // 絨毯用の単色マテリアル(URP Lit)。
    private Material GetFlatMaterial(string kind, Color color)
    {
        EnsureFolder(outputFolder);
        string path = $"{outputFolder}/{kind}{MatSuffix}.mat";
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (mat == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            mat = new Material(shader);
            AssetDatabase.CreateAsset(mat, path);
        }
        if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
        if (mat.HasProperty("_Color")) mat.SetColor("_Color", color);
        if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.1f);
        if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.1f);
        EditorUtility.SetDirty(mat);
        return mat;
    }

    private static string Sanitize(string name)
    {
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        return name;
    }

    // ------------------------------------------------------------ 壁の端を切りそろえる

    private const string TrimFolder = "Assets/Konno/Model/Generated/WallTrim";

    // 壁のモデルの左右の端を切りそろえたプレハブ(無ければ作る)。切らない設定なら元の壁。
    // 端の面取り(笠石のV字の欠け・縁の暗い線)の部分の頂点を、切る位置まで寄せて平らにする。
    // こうすると隣の壁と平らな面どうしで突き合わさるので、継ぎ目が目立たない。
    private GameObject WallSource()
    {
        if (wallPrefab == null || wallTrimEnds <= 0.001f) return wallPrefab;
        string key = $"{wallPrefab.name}_Trim{Mathf.RoundToInt(wallTrimEnds * 1000f)}";
        string path = $"{TrimFolder}/{key}.prefab";
        GameObject cached = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (cached != null) return cached;

        EnsureFolder(TrimFolder);
        GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(wallPrefab);
        PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        inst.transform.SetPositionAndRotation(Vector3.zero, wallPrefab.transform.rotation);
        MeshFilter[] filters = inst.GetComponentsInChildren<MeshFilter>(true);

        // 全体の範囲(ワールド)→ 長い辺(X か Z)
        Vector3 mn = Vector3.one * float.MaxValue, mx = Vector3.one * float.MinValue;
        foreach (MeshFilter mf in filters)
        {
            if (mf.sharedMesh == null) continue;
            Matrix4x4 m = mf.transform.localToWorldMatrix;
            foreach (Vector3 v in mf.sharedMesh.vertices)
            {
                Vector3 w = m.MultiplyPoint3x4(v);
                mn = Vector3.Min(mn, w);
                mx = Vector3.Max(mx, w);
            }
        }
        int axis = (mx.x - mn.x) >= (mx.z - mn.z) ? 0 : 2;
        float L = mx[axis] - mn[axis];
        float lo = mn[axis] + L * wallTrimEnds, hi = mx[axis] - L * wallTrimEnds;

        int idx = 0;
        foreach (MeshFilter mf in filters)
        {
            Mesh src = mf.sharedMesh;
            if (src == null) continue;
            Matrix4x4 m = mf.transform.localToWorldMatrix, inv = m.inverse;
            Vector3[] verts = src.vertices;
            for (int i = 0; i < verts.Length; i++)
            {
                Vector3 w = m.MultiplyPoint3x4(verts[i]);
                float c = Mathf.Clamp(w[axis], lo, hi);
                if (c != w[axis]) { w[axis] = c; verts[i] = inv.MultiplyPoint3x4(w); }
            }
            Mesh copy = Instantiate(src);
            copy.name = $"{key}_{idx}";
            copy.vertices = verts;
            copy.RecalculateBounds();
            string mpath = $"{TrimFolder}/{key}_{idx}.asset";
            AssetDatabase.DeleteAsset(mpath);
            AssetDatabase.CreateAsset(copy, mpath);
            mf.sharedMesh = copy;
            MeshCollider mc = mf.GetComponent<MeshCollider>();
            if (mc != null) mc.sharedMesh = copy;
            idx++;
        }
        GameObject saved = PrefabUtility.SaveAsPrefabAsset(inst, path);
        DestroyImmediate(inst);
        return saved != null ? saved : wallPrefab;
    }

    private static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        Directory.CreateDirectory(folder);
        AssetDatabase.Refresh();
    }


    // ------------------------------------------------------------ 保存

    private void SaveAsPrefab()
    {
        GameObject root = GameObject.Find(rootName);
        if (root == null)
        {
            EditorUtility.DisplayDialog("Castle Stage Generator",
                $"シーンに「{rootName}」がありません。先に生成してください。", "OK");
            return;
        }
        if (root.transform.position != Vector3.zero)
        {
            if (!EditorUtility.DisplayDialog("Castle Stage Generator",
                "ルートの位置が(0,0,0)ではありません。グリッドとずれますが保存しますか?", "保存", "やめる"))
                return;
        }

        EnsureFolder("Assets/Resources/Stages");
        if (saveTarget > 0)
        {
            StageVariantSave.Save(root, rootName, StageVariantSave.Targets[saveTarget], "Castle Stage Generator");
            return;
        }
        string path = $"Assets/Resources/Stages/{rootName}.prefab";
        if (File.Exists(path) &&
            !EditorUtility.DisplayDialog("Castle Stage Generator", $"{path} を上書きしますか?", "上書き", "やめる"))
            return;

        PrefabUtility.SaveAsPrefabAssetAndConnect(root, path, InteractionMode.UserAction);
        Debug.Log($"Castle Stage Generator: 保存しました {path}", root);
    }
}
#endif