using UnityEngine;
using Lean.Pool;
using MqttData;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using UnityEngine.Serialization;

// 先更新共同路径，再让各条鱼读取同一物理帧的目标点。
[DefaultExecutionOrder(-100)]
public class FishManager : MonoBehaviour
{
    public static FishManager Instance;
    public const int LightningFishType = 0;
    public const int GiantFishType = 1;
    public const int SharkFishType = 2;
    public const int SpecialFishTypeCount = 3;
    public const int NpcPrefabCount = 12;
    private const int MinNpcSchoolSize = 5;
    private const int MaxNpcSchoolSize = 8;
    private const int NpcSchoolPrefabSlot = 1;
    internal const float DefaultNpcTurnSpeed = 55f;
    private static readonly int[] NpcLevelByPrefabSlot = { 1, 2, 2, 2, 3, 3, 4, 5, 6, 7, 8, 9 };

    [Header("9次升级所需经验；下标0对应1升2，下标8对应9升10；10级封顶")]
    [Min(1)] public int[] levelThresholds = { 10, 45, 100, 175, 275, 400, 700, 1000, 1400 };
    [Header("吃掉一条鱼的基础经验，事件和猎食令倍率在此基础上相乘")]
    [Min(0)] public int eatFishExperience = 10;
    [Header("猎食令吞噬其他玩家时的额外经验倍率")]
    [Min(0f)] public float huntingExperienceMultiplier = 1.5f;
    [Header("尖刺护盾每次接触其他玩家扣除的经验")]
    [Min(0)] public int shieldExperiencePenalty = 20;
    [Header("吃到闪电鱼后的玩家加速倍率，1为不加速，可实时调整正在生效的闪电加速")]
    [Range(1f, 5f)] public float lightningBuffSpeedMultiplier = 1.6f;
    [Header("闪电鱼自身巡游速度倍率")]
    [Min(0f)] public float lightningFishSpeedMultiplier = 1.5f;
    [Header("巨人鱼临时增加的等级数，下次吃到时生效")]
    [Range(0, 8)] public int giantBonusLevels = 1;
    [Header("巨人鱼生成后的存在时间，秒；新生成时生效")]
    [Min(0.1f)] public float giantFishLifetime = 10f;
    [Header("闪电鱼和巨人鱼的最低随机等级")]
    [Range(1, 9)] public int specialFishLevelMin = 3;
    [Header("闪电鱼和巨人鱼的最高随机等级")]
    [Range(1, 9)] public int specialFishLevelMax = 6;
    [Header("玩家死亡后等待复活的时间，秒；下次死亡时生效")]
    [Min(0f)] public float playerRespawnDelay = 3f;
    [Header("玩家正常游泳动画速度")]
    [Min(0f)] public float playerAnimationSpeed = 1f;
    [Header("玩家主动加速时的游泳动画速度倍率")]
    [Min(0f)] public float playerBoostAnimationMultiplier = 1.5f;
    [Header("普通NPC和特殊鱼的游泳动画速度倍率，叠加各自原动画速度与事件倍率")]
    [Min(0f)] public float npcAnimationMultiplier = 1f;
    [Header("缓速道具影响其他鱼时保留的速度比例，0.6代表保留60%速度")]
    [Range(0f, 1f)] public float slowItemSpeedMultiplier = 0.6f;
    [Header("装备漩涡的作用半径相对于玩家鱼身最大直径的倍率")]
    [Min(0f)] public float itemVortexBodyRadiusMultiplier = 1.5f;
    [Header("场景漩涡每次随机转向的最大角度")]
    [Range(0f, 180f)] public float vortexTurnAngle = 85f;
    [Header("普通NPC出生位置的随机尝试次数")]
    [Range(1, 512)] public int npcSpawnAttempts = 96;
    [Header("鱼群追位强度，越大越快回到队形")]
    [Range(0.1f, 10f)] public float npcSchoolFollowStrength = 4f;
    [Header("鱼群加减速强度，越大越快跟上共同路径")]
    [Range(0.1f, 12f)] public float npcSchoolAcceleration = 6f;
    [Header("NPC独立游动时的加减速强度")]
    [Range(0.1f, 12f)] public float npcRouteAcceleration = 4f;
    [Header("NPC游动的最大升降坡度，0.3约为17度")]
    [Range(0.01f, 1f)] public float npcMaxSwimSlope = 0.3f;
    [Header("NPC随机路线左右两端保留的区域比例")]
    [Range(0f, 0.45f)] public float npcRouteSideMarginRatio = 0.12f;
    [Header("NPC随机路线的最短横向行程占活动区域宽度的比例")]
    [Range(0.01f, 1f)] public float npcRouteMinDistanceRatio = 0.16f;
    [Header("NPC随机路线的最长横向行程占活动区域宽度的比例")]
    [Range(0.01f, 1f)] public float npcRouteMaxDistanceRatio = 0.47f;
    [Header("NPC随机路线的优先横向行程相对于活动区域高度的倍率")]
    [Min(0f)] public float npcRoutePreferredSpanRatio = 0.65f;
    [Header("NPC游动路线距离上下边界保留的区域比例")]
    [Range(0f, 0.45f)] public float npcRouteVerticalMarginRatio = 0.14f;
    [Header("NPC随机路线的最大高度变化占活动区域高度的比例")]
    [Range(0f, 1f)] public float npcRouteMaxDepthRatio = 0.33f;
    [Header("NPC随机路线的最小高度变化相对于允许高度变化的比例")]
    [Range(0f, 1f)] public float npcRouteMinDepthRatio = 0.72f;
    [Header("巡游路线两端的最大高度差占活动区域高度的比例")]
    [Range(0f, 1f)] public float npcPatrolMaxRiseRatio = 0.32f;
    [Header("巡游路线端点高度变化可用的坡度预算比例")]
    [Range(0f, 1f)] public float npcPatrolSlopeBudget = 0.46f;
    [Header("巡游弧线最大弯曲幅度占活动区域高度的比例")]
    [Range(0f, 1f)] public float npcPatrolBendRatio = 0.18f;
    [Header("巡游弧线实际弯曲幅度的最小随机倍率")]
    [Range(0f, 1f)] public float npcPatrolBendMin = 0.45f;
    [Header("巡游弧线实际弯曲幅度的最大随机倍率")]
    [Range(0f, 1f)] public float npcPatrolBendMax = 0.95f;
    [Header("NPC被移动组件吸向漩涡时的速度倍率")]
    [Min(0f)] public float npcVortexSwimMultiplier = 1.8f;
    [Header("鱼群间随机速度差异的最小倍率；重新组群时生效")]
    [Range(0.2f, 1.5f)] public float npcSchoolSpeedFactorMin = 0.85f;
    [Header("鱼群间随机速度差异的最大倍率；重新组群时生效")]
    [Range(0.2f, 1.5f)] public float npcSchoolSpeedFactorMax = 1.1f;
    [Header("鱼群队形的随机倾斜幅度；重新组群时生效")]
    [Range(0f, 0.3f)] public float npcSchoolShear = 0.12f;
    [Header("鱼群队形的随机错位幅度；重新组群时生效")]
    [Range(0f, 0.15f)] public float npcSchoolJitter = 0.04f;
    [Header("鱼被吞噬时的特效存在时间，秒；新特效生效")]
    [Min(0f)] public float eatenEffectDuration = 1.5f;
    [Header("疯狂海域是否启用间歇黑暗")]
    public bool darknessEnabled = true;
    [Header("黑暗遮罩颜色；最终透明度为此颜色A乘以黑暗不透明度")]
    public Color darknessColor = Color.black;
    [Header("疯狂海域开始后，首次黑暗出现的最短等待时间，秒")]
    [Min(0f)] public float darknessFirstDelayMin = 0.5f;
    [Header("疯狂海域开始后，首次黑暗出现的最长等待时间，秒")]
    [Min(0f)] public float darknessFirstDelayMax = 2f;
    [Header("黑暗遮罩相对于活动区域的覆盖倍率")]
    [Min(1f)] public float darknessCoverage = 1.15f;
    [Header("黑暗遮罩在实体根节点下的局部Z坐标")]
    public float darknessLocalZ = -12f;
    [Header("黑暗遮罩的渲染排序")]
    [Range(-32768, 32767)] public int darknessSortingOrder = 32000;

    [Header("所有鱼的1级基础游动速度，其他等级在此速度上按比例递增")]
    public float globalBaseSpeed = 1f;

    [Header("鱼大小：每升1级身长增加比例，0.05=每级+5%；")]
    // [Range(0f, 0.5f)] public float levelSizeGrowth = 0.07f;
    [SerializeField, Range(0f, 0.5f)] private float levelSizeGrowth = 0.05f;//暂时改私有,避免写进配置 JSON

    [Header("鱼大小：普通NPC尺寸倍率；F5鱼大小分组可实时调整")]
    [Range(0f, 5f)] public float npcFishScale = 1f;
    [Header("鱼大小：玩家尺寸倍率")]
    [Range(0f, 5f)] public float playerFishScale = 1f;
    [Header("鱼大小：闪电鱼尺寸倍率")]
    [Range(0f, 5f)] public float lightningFishScale = 1f;
    [Header("鱼大小：巨人鱼尺寸倍率")]
    [Range(0f, 5f)] public float giantFishScale = 1f;
    [Header("鱼大小：鲨鱼尺寸倍率")]
    [Range(0f, 5f)] public float sharkFishScale = 1f;

    [Header("鱼大小：鲨鱼尺寸额外补偿倍率")]
    // [Range(0f, 3f)] public float sharkExtraScale = 2.15f;
    [SerializeField, Range(0f, 3f)] private float sharkExtraScale = 2.15f;//暂时改私有,避免写进配置 JSON。与sharkFishScale功能重复，仅用于调试
    
    [FormerlySerializedAs("globalFishScale")]
    [SerializeField, HideInInspector] private float legacyFishScale = 1f;
    [SerializeField, HideInInspector] private bool hasMigratedFishSizes;
    [SerializeField, HideInInspector] private bool hasMigratedNpcDefaults;
    [SerializeField, HideInInspector] private bool hasRestoredNpcTurnSpeed;
    [Header("每提高1级的基础移速增长比例：0.1代表每级增加10%，2级为1.1倍、3级为1.2倍")]
    [Min(0f)] public float levelSpeedIncreasePerLevel = 0.1f;
    [Header("有玩家时可吃的普通NPC补鱼目标，按各等级玩家人数分配")]
    [Min(0)]
    public int initialNpcCount = 35;
    [Header("每位新玩家进场时额外生成的可吃普通NPC数量")]
    [Min(0)] public int npcJoinPreyCount = 6;
    // 兼容旧场景和外部脚本引用；补鱼优先保留鱼种，其次兼顾玩家可吃等级和平均等级。
    [HideInInspector] public float npcNearbyLevelSpread = 1.6f;
    [HideInInspector] public float npcDiversityWeight = 0.15f;
    [HideInInspector] public float npcMaxSpeciesShare = 0.2f;
    [HideInInspector] public bool keepEveryNpcTypeVisible = true;
    [Header("普通特殊鱼及鲨鱼在场的基础数量上限，随平均等级增加")]
    [Min(0)] public int initialSpecialCount = 3;
    [Header("每次NPC刷新时尝试生成特殊鱼的基础概率（0.06=6%）")]
    [Range(0f, 1f)] public float specialFishBaseChance = 0.06f;
    [Header("每名在场玩家给特殊鱼增加的概率（0.006=0.6%）")]
    [Range(0f, 0.1f)] public float specialFishChancePerPlayer = 0.006f;
    [Header("玩家平均等级每提高一级，额外允许存在的特殊鱼数量")]
    [Min(0f)] public float specialExtraPerAverageLevel = 0.4f;
    [Header("吃到闪电鱼后加速的持续时间，秒；下次吃到时生效")]
    [Min(0f)] public float lightningBuffDuration = 10f;
    [Header("巨人鱼被吃后玩家临时提升一级持续时间，秒")]
    [Min(0f)] public float giantBonusDuration = 10f;
    [Header("鲨鱼在正常游动时使用的速度倍率")]
    [Min(1f)] public float sharkSpeedMultiplier = 1.3f;
    [Header("检查并补充普通NPC鱼的间隔秒数")]
    [Min(0.2f)] public float npcPopulationCheckInterval = 2f;
    [Header("普通NPC出生时与其他鱼的最小鱼身间距，世界单位")]
    [Min(0f)] public float npcSpawnSpacing = 0.8f;
    [Header("所有运行时鱼、道具、漩涡的父物体")]
    public Transform entityRoot;
    [Header("用于透视投影计算鱼活动范围的摄像机")]
    public Camera mainCamera;

    [Header("是否以实体根节点的世界Z坐标作为鱼平面")]
    public bool useEntityRootZ = true;
    [Header("未使用实体根节点Z时的鱼所在世界Z平面")]
    public float fishPlaneZ = 0f;
    [Header("鱼在屏幕四周保留的投影范围百分比")]
    [Range(0f, 0.2f)] public float screenEdgePadding = 0.02f;
    [Tooltip("下边界偏移：正数向上收缩，负数向下扩展")]
    [Header("鱼活动下边界相对相机计算值向上调整的距离")]
    public float bottomBoundaryOffset = 0f;
    [Tooltip("上边界偏移：正数向下收缩，负数向上扩展")]
    [Header("鱼活动上边界相对相机计算值向下调整的距离")]
    public float topBoundaryOffset = 0f;

    [Header("在编辑器中按此键创建本地键盘调试鱼")]
    public KeyCode localPlayerSpawnKey = KeyCode.F8;
    [Header("玩家出生或复活后无敌持续秒数")]
    public float playerSpawnInvincibleSeconds = 3f;
    [Header("键盘空格和MQTT加速时的速度倍率")]
    public float localBoostMultiplier = 1.8f;

    [Header("玩家死亡后减少的等级数，最低保留1级；F5可配置")]
    [Min(0)] public int playerDeathLevelLoss = 5;
    // 保留旧场景或外部脚本的字段引用，游动模式按场上普通 NPC 的数量分配。
    [HideInInspector] public float npcHorizontalChance = 0.85f;
    [Header("普通NPC最大转向速度，度每秒")]
    [Min(1f)] public float npcTurnSpeed = DefaultNpcTurnSpeed;
    [Header("NPCFish 下标1的鱼群组数，0关闭，建议2至3组")]
    [Range(0, 3)] public int npcSchoolCount = 3;
    [Header("每群基准条数；每群目标最少5条、最多8条")]
    [Range(MinNpcSchoolSize, MaxNpcSchoolSize)] public int npcSchoolSize = MinNpcSchoolSize;
    [Header("每群条数浮动；默认每群5至7条；0固定数量")]
    [Range(0, 3)] public int npcSchoolSizeVariation = 2;
    [Header("鱼群相邻鱼身之间的留白，世界单位")]
    [Min(0f)] public float npcSchoolSpacing = 1.5f;
    [Header("鱼群共同路径速度相对于本等级基础速度的倍率")]
    [Range(0.2f, 0.8f)] public float npcSchoolSpeedMultiplier = 0.55f;
    [Header("鲨鱼最大转向速度，度每秒，越小越容易逃脱")]
    [Min(1f)] public float sharkTurnSpeed = 65f;
    [Header("鲨鱼更新追逐位置的反应间隔，秒")]
    [Min(0.02f)] public float sharkReactionInterval = 0.25f;
    [Header("多玩家时鲨鱼追逐一个目标后切换的间隔，秒")]
    [Min(0.5f)] public float sharkTargetSwitchInterval = 6f;
    [Header("鲨鱼出生或切换目标后停止移动的时间，至少0.5秒")]
    [Min(0.5f)] public float sharkTargetMoveDelay = 0.5f;

    private float ActiveFishPlaneZ
    {
        get { return useEntityRootZ && entityRoot != null ? entityRoot.position.z : fishPlaneZ; }
    }

    private int lastCameraWidth;
    private int lastCameraHeight;
    private float lastCameraAspect;
    private float lastCameraFov;
    private float lastCameraSize;
    private float lastFishPlaneZ;
    private float lastBottomBoundaryOffset;
    private float lastTopBoundaryOffset;
    private float lastScreenEdgePadding;
    private Vector3 lastCameraPosition;
    private Quaternion lastCameraRotation;

    [Header("12种普通NPC预制体，等级顺序：1、2、2、2、3、3、4、5、6、7、8、9")]
    public GameObject[] NPCFish = new GameObject[12];
    [Header("10种玩家鱼预制体")]
    public GameObject[] PlayerFish = new GameObject[10];
    [Tooltip("顺序：0闪电鱼、1巨人鱼、2鲨鱼")]
    [Header("特殊鱼预制体，0闪电1巨人2鲨鱼")]
    public GameObject[] SpecialFish = new GameObject[3];
    [Tooltip("数组顺序：0护盾、1猎食令、2缓速、3隐身、4漩涡；道具模型与 ItemEffs 特效独立。")]
    [Header("五种道具Prefab：0护盾1猎食令2缓速3隐身4漩涡")]
    public GameObject[] Items = new GameObject[5];
    [Header("道具特效：0护盾1猎食令2缓速3隐身4漩涡；漩涡事件也使用第4槽")]
    public GameObject[] ItemEffs = new GameObject[5];

    [Header("首次创建及低平均等级时的道具基础数量")]
    [Min(0)] public int initialItemCount = 4;
    [Header("每次道具刷新判定的基础概率（0.04=4%）")]
    [Range(0f, 1f)] public float itemBaseChance = 0.04f;
    [Header("每名玩家给道具刷新增加的概率（0.004=0.4%）")]
    [Range(0f, 0.1f)] public float itemChancePerPlayer = 0.004f;
    [Header("玩家平均等级每提高一级，可额外出现的道具数量")]
    [Min(0f)] public float itemExtraPerAverageLevel = 0.5f;
    [Header("场景同时存在的道具最大数量")]
    [Min(0)] public int maxItemCount = 8;
    [Header("道具被拾取后补充道具的检查间隔，单位秒")]
    [Min(0.2f)] public float itemRespawnInterval = 8f;
    [Header("道具出生的中心区域比例（0.6表示屏幕中央60%宽高）")]
    [Range(0.1f, 1f)] public float itemSpawnCenterRatio = 0.6f;
    [Header("两件道具之间的最小中心距离，世界单位")]
    [Min(0.05f)] public float itemMinSpacing = 0.8f;
    [Header("道具避让玩家身体、中心出生点和待复活位置的距离，世界单位")]
    [Min(0.1f)] public float itemPlayerSpawnSpacing = 2f;
    [Header("道具与玩家首次入场点、待复活位置的最小距离；独立于游动中玩家的避让")]
    [Min(0.1f)] public float itemPlayerEntrySpacing = 4f;
    [Header("道具与漩涡之间的最小中心距离，世界单位")]
    [Min(0f)] public float itemVortexSpacing = 0.8f;
    [Header("单次寻找道具空位的最大随机尝试次数")]
    [Min(1)] public int itemPlacementAttempts = 50;

    [Header("每次漩涡风暴事件开始时创建的漩涡数量，至少1个")]
    [Min(1)] public int initialVortexCount = 2;
    [Header("屏幕内同时存在的漩涡数量上限，至少1个")]
    [Min(1)] public int maxActiveVortices = 3;
    [Header("两次随机生成漩涡的最短间隔，单位秒")]
    [Min(0.5f)] public float vortexSpawnIntervalMin = 12f;
    [Header("两次随机生成漩涡的最长间隔，单位秒")]
    [Min(0.5f)] public float vortexSpawnIntervalMax = 22f;
    [Header("单个漩涡的最短存在时间，单位秒")]
    [Min(0.5f)] public float vortexLifetimeMin = 8f;
    [Header("单个漩涡的最长存在时间，单位秒")]
    [Min(0.5f)] public float vortexLifetimeMax = 14f;
    [Header("漩涡中心位置移动速度，世界单位/秒")]
    [Min(0f)] public float vortexMoveSpeed = 0.8f;
    [Header("漩涡最短随机转向间隔，单位秒")]
    [Min(0.2f)] public float vortexTurnIntervalMin = 1.2f;
    [Header("漩涡最长随机转向间隔，单位秒")]
    [Min(0.2f)] public float vortexTurnIntervalMax = 3f;
    [Header("漩涡吸附作用范围半径，世界单位")]
    [Min(0.1f)] public float vortexAttractionRadius = 1.5f;
    [Header("靠近漩涡中心此半径后直接锁定中心，世界单位")]
    [Min(0.02f)] public float vortexCaptureRadius = 0.25f;
    [Header("漩涡把鱼拉向中心的基础速度，世界单位/秒")]
    [Min(0f)] public float vortexPullSpeed = 2.5f;
    [Header("拾取漩涡道具后将附近低等级鱼吸向中心的速度，世界单位每秒")]
    [Min(0f)] public float itemVortexPullSpeed = 4f;
    [Header("漩涡消失后，鱼继续禁止吞噬的时间，单位秒")]
    [Min(0f)] public float vortexReleaseEatDelay = 2f;
    [Header("漩涡事件Prefab的额外缩放倍率；用于与道具共用Prefab时增强可见性")]
    [Min(0.1f)] public float vortexEventScaleMultiplier = 1.5f;
    [Header("兼容旧配置：事件漩涡按全屏范围生成，不再使用中心区域比例")]
    [Tooltip("保留此字段以兼容旧场景和JSON配置；漩涡风暴现在使用完整相机活动范围，此值不再影响生成位置。")]
    [Range(0.1f, 1f)] public float vortexSpawnCenterRatio = 0.65f;
    [Header("漩涡与其他漩涡的最小生成距离，世界单位")]
    [Min(0f)] public float vortexMinSpacing = 1.4f;
    [Header("单次寻找漩涡出生位置的随机尝试次数")]
    [Min(1)] public int vortexPlacementAttempts = 50;
    [Header("漩涡是否吸附玩家鱼")]
    public bool vortexAffectsPlayers = true;
    [Header("漩涡是否吸附普通NPC鱼")]
    public bool vortexAffectsNpc = true;
    [Header("漩涡是否吸附特殊鱼（含鲨鱼）")]
    public bool vortexAffectsSpecialFish = true;

    [Header("鱼被吞噬时播放的特效预制体")]
    public GameObject BeEatenEff;

    [Header("玩家鱼等级提升时生成的升级特效预制体")]
    public GameObject UpgradeEff;
    [Header("极光祝福：拖入Hierarchy中的现有特效物体，只启停，不生成或回收")]
    [FormerlySerializedAs("auroraEventPrefab")]
    public GameObject auroraSceneEffect;
    [Header("疯狂海域事件可选的全屏黑暗Sprite预制体")]
    public GameObject darknessOverlayPrefab;

    [Header("两次随机事件之间的最短等待时间，秒")]
    [Min(1f)] public float specialEventIntervalMin = 30f;
    [Header("两次事件之间的最长等待时间，秒；只有等待时间随机，事件按顺序轮换")]
    [Min(1f)] public float specialEventIntervalMax = 60f;
    [Header("事件轮换从哪种开始：1疯狂海域、2极光祝福、3漩涡风暴")]
    [Range(1, 3)] public int firstSpecialEventType = 1;
    [Header("疯狂海域事件持续时间，秒")]
    [Min(1f)] public float madnessEventDuration = 15f;
    [Header("疯狂海域期间非玩家鱼移动和游泳动画速度倍率；默认2.2倍")]
    [Min(1f)] public float madnessSpeedMultiplier = 2.2f;
    [Header("疯狂海域期间NPC刷新检查加速倍率；默认3倍，更容易看到补鱼")]
    [Min(1f)] public float madnessRefreshMultiplier = 3f;
    [Header("疯狂海域期间额外补充的可吃普通NPC目标数量")]
    [Min(0)] public int madnessNpcExtraCount = 8;
    [Header("疯狂海域每次刷新检查最多补充多少条NPC；与刷新倍率共同生效")]
    [Min(1)] public int madnessNpcSpawnPerTick = 3;
    [Header("疯狂海域黑暗的间歇时长，秒")]
    [Min(0.1f)] public float darknessFlashDuration = 2f;
    [Header("疯狂海域随机黑暗之间的最短间隔，秒")]
    [Min(0.1f)] public float darknessFlashIntervalMin = 3f;
    [Header("疯狂海域随机黑暗之间的最长间隔，秒")]
    [Min(0.1f)] public float darknessFlashIntervalMax = 6f;
    [Header("疯狂海域黑暗叠加层的不透明度")]
    [Range(0f, 1f)] public float darknessOpacity = 0.72f;
    [Header("极光祝福事件持续时间，秒")]
    [Min(1f)] public float auroraEventDuration = 15f;
    [Header("极光祝福期间本次吞噬获得的积分倍率")]
    [Min(1f)] public float auroraScoreMultiplier = 1.5f;
    [Header("漩涡风暴随机事件持续时间，秒")]
    [Min(1f)] public float vortexStormDuration = 18f;
    [Header("升级特效在鱼身上持续显示的时间，单位秒")]
    [Min(0.1f)] public float upgradeEffectDuration = 3f;
    [Header("升级特效相对玩家鱼根节点的局部位置偏移")]
    public Vector3 upgradeEffectLocalOffset = Vector3.zero;
    [Header("是否让升级特效自动使用玩家鱼的渲染层级并显示在鱼前面")]
    public bool upgradeEffectInFront = true;
    [Header("F5运行时参数面板缩放倍率；可以在JSON中设置")]
    [Range(0.5f, 3f)] public float debugPanelScale = 1f;

    [HideInInspector] public Vector2 minBounds;
    [HideInInspector] public Vector2 maxBounds;

    private Dictionary<long, FishCore> remotePlayerFish = new Dictionary<long, FishCore>();
    private FishCore sharkFish;
    private FishCore localKeyboardFish;
    private bool localKeyboardRespawnPending;

    private bool initialItemsSeeded;
    private FishManagerRuntimeConfig runtimeConfig;
    private float nextNpcPopulationCheck;
    private bool npcPreyRefreshPending;
    private float nextItemSpawnTime;
    private float nextVortexSpawnTime;
    private float nextEventTime;
    private float activeEventEndTime;
    private float nextDarknessTime;
    private float darknessEndTime;
    private int activeEventType;
    private int nextSpecialEventType = 1;
    private bool hasStartedSpecialEvent;
    private GameObject darknessEffectInstance;
    private SpriteRenderer darknessRenderer;
    private Texture2D generatedOverlayTexture;
    private Sprite generatedOverlaySprite;
    private GameObject generatedOverlayPrefab;
    private readonly List<ItemVortexState> activeItemVortices = new List<ItemVortexState>();
    private readonly List<SlowFieldState> activeSlowFields = new List<SlowFieldState>();
    private readonly List<FishCore> activeNpcFish = new List<FishCore>();
    private readonly List<Rect> npcSpawnExclusions = new List<Rect>();
    private readonly List<FishCore> activeSpecialFish = new List<FishCore>();
    private readonly List<FishCore> allActiveFish = new List<FishCore>();
    private readonly List<FishVisuals> activeFishVisuals = new List<FishVisuals>();
    private readonly List<GameObject> pendingUpgradeEffectDespawn = new List<GameObject>();
    private readonly List<GameObject> pendingEquippedVortexDespawn = new List<GameObject>();
    private int nextFishSortingOrder = 1;
    private readonly List<GameObject> activeItems = new List<GameObject>();
    private readonly List<VortexState> vortices = new List<VortexState>();
    private readonly HashSet<long> pendingRemoteRespawns = new HashSet<long>();
    private int nextVortexId = 1;
    private int nextRespawnTicket;
    private readonly Dictionary<long, int> respawnTickets = new Dictionary<long, int>();
    private readonly Dictionary<long, Vector2> playerRespawnPositions = new Dictionary<long, Vector2>();
    private bool gameplayParticipantsPresent;
    private bool npcSchoolsDirty = true;
    private bool npcSwimModesDirty = true;
    private int cachedNpcSchoolSettingsHash;
    private int nextSchoolId = 1;
    private readonly List<NpcSchoolState> npcSchools = new List<NpcSchoolState>();

    public bool HasGameplayParticipants { get { return gameplayParticipantsPresent; } }

    private sealed class NpcSchoolState
    {
        public int id;
        public Vector2[] directions;
        public Vector2[] offsets;
        public Vector2[] bodyHalfSizes;
        public Vector2[] bodyCenters;
        public NpcSchoolBodyState[] bodyMetrics;
        public Vector2 spacingUnit;
        public Rect travelArea;
        public float speedFactor;
        public Vector2 center;
        public readonly AIWanderMovement.WanderRoute route = new AIWanderMovement.WanderRoute();
        public FishCore[] members;
    }

    private struct NpcSchoolBodyState
    {
        public FishCore fish;
        public Vector2 halfSize;
        public Vector2 center;
        public Vector2 scale;
    }

    private readonly List<FishItemEffectState> activeFishItemEffects = new List<FishItemEffectState>();

    private sealed class FishItemEffectState
    {
        public FishCore owner;
        public int slot;
        public GameObject visual;
        public float expiresAt;
    }

    private sealed class SlowFieldState
    {
        public FishCore owner;
        public float radius;
        public float multiplier;
        public float expiresAt;
    }

    private sealed class ItemVortexState
    {
        public GameObject visual;
        public FishCore owner;
        public int ownerLevel;
        public float radius;
        public float expiresAt;
    }

    // 事件类型：0无、1疯狂海域、2极光祝福、3漩涡风暴
    public float NonPlayerEventSpeedMultiplier
    {
        get { return activeEventType == 1 && Time.time < activeEventEndTime ? Mathf.Max(1f, madnessSpeedMultiplier) : 1f; }
    }

    public float NpcScoreMultiplier
    {
        get { return activeEventType == 2 && Time.time < activeEventEndTime ? Mathf.Max(1f, auroraScoreMultiplier) : 1f; }
    }

    private sealed class VortexState
    {
        public int id;
        public GameObject visual;
        public Vector2 position;
        public Vector2 direction;
        public float expiresAt;
        public float nextTurnTime;
    }

    private void OnValidate()
    {
        NormalizeLevelThresholds(false);
        NormalizeLegacyItemSlots();
        NormalizeSpecialFishSlots();
        NormalizeFishPrefabSlots();
        MigrateLegacyDefaults();
    }

    private void MigrateLegacyDefaults()
    {
        if (!hasMigratedFishSizes)
        {
            float scale = Mathf.Clamp(legacyFishScale, 0f, 2f);
            if (Mathf.Approximately(npcFishScale, 1f)) npcFishScale = scale;
            if (Mathf.Approximately(playerFishScale, 1f)) playerFishScale = scale;
            if (Mathf.Approximately(lightningFishScale, 1f)) lightningFishScale = scale;
            if (Mathf.Approximately(giantFishScale, 1f)) giantFishScale = scale;
            if (Mathf.Approximately(sharkFishScale, 1f)) sharkFishScale = scale;
            hasMigratedFishSizes = true;
        }
        if (!hasMigratedNpcDefaults)
        {
            if (initialNpcCount == 20) initialNpcCount = 35;
            hasMigratedNpcDefaults = true;
        }
        if (!hasRestoredNpcTurnSpeed)
        {
            npcTurnSpeed = RestoreNpcTurnSpeed(npcTurnSpeed);
            hasRestoredNpcTurnSpeed = true;
        }
    }

    internal static float RestoreNpcTurnSpeed(float speed)
    {
        return Mathf.Approximately(speed, 150f) ? DefaultNpcTurnSpeed : speed;
    }

    private void NormalizeFishPrefabSlots()
    {
        if (NPCFish == null) NPCFish = new GameObject[NpcPrefabCount];
        else if (NPCFish.Length != NpcPrefabCount)
        {
            GameObject[] corrected = new GameObject[NpcPrefabCount];
            System.Array.Copy(NPCFish, corrected, Mathf.Min(NPCFish.Length, corrected.Length));
            NPCFish = corrected;
        }
        if (PlayerFish == null) PlayerFish = new GameObject[FishCore.MaxLevel];
        else if (PlayerFish.Length != FishCore.MaxLevel)
        {
            GameObject[] corrected = new GameObject[FishCore.MaxLevel];
            System.Array.Copy(PlayerFish, corrected, Mathf.Min(PlayerFish.Length, corrected.Length));
            PlayerFish = corrected;
        }
    }

    public int GetNpcLevelForSlot(int slot)
    {
        return slot >= 0 && slot < NpcLevelByPrefabSlot.Length ? NpcLevelByPrefabSlot[slot] : 0;
    }

    private void NormalizeSpecialFishSlots()
    {
        if (SpecialFish == null) { SpecialFish = new GameObject[3]; return; }
        if (SpecialFish.Length == SpecialFishTypeCount) return;

        GameObject[] corrected = new GameObject[3];
        if (SpecialFish.Length >= 4)
        {
            // 旧四槽配置迁移为三槽，保留旧0、2、3号引用，跳过已删除的旧1号。
            corrected[LightningFishType] = SpecialFish[0];
            corrected[GiantFishType] = SpecialFish[2];
            corrected[SharkFishType] = SpecialFish[3];
        }
        else
        {
            for (int i = 0; i < SpecialFish.Length; i++) corrected[i] = SpecialFish[i];
        }
        SpecialFish = corrected;
    }

    private void NormalizeLegacyItemSlots()
    {
        if (Items == null) { Items = new GameObject[5]; return; }
        if (Items.Length == 5) return;

        // 从V7升级：原来的4个顺序不变，第5槽追加漩涡道具，避免旧Prefab被错误重排。
        GameObject[] corrected = new GameObject[5];
        for (int i = 0; i < Mathf.Min(4, Items.Length); i++) corrected[i] = Items[i];
        Items = corrected;
    }

    private void Awake()
    {
        NormalizeLegacyItemSlots();
        NormalizeSpecialFishSlots();
        NormalizeFishPrefabSlots();
        MigrateLegacyDefaults();
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        StopAuroraVisual();

        if (entityRoot == null)
        {
            GameObject rootObj = new GameObject("EntityRoot");
            rootObj.transform.position = Vector3.zero;
            entityRoot = rootObj.transform;
        }

        if (mainCamera == null) mainCamera = Camera.main;
        NormalizeLevelThresholds();
        runtimeConfig = GetComponent<FishManagerRuntimeConfig>();
        if (runtimeConfig == null) runtimeConfig = gameObject.AddComponent<FishManagerRuntimeConfig>();
        runtimeConfig.Initialize(this);
        CalculateScreenBounds();
    }

    private void Start()
    {
        nextSpecialEventType = Mathf.Clamp(firstSpecialEventType, 1, 3);
        SpawnInitialEntities();
        nextNpcPopulationCheck = Time.time + Mathf.Max(0.2f, npcPopulationCheckInterval);
        nextItemSpawnTime = Time.time + Mathf.Max(0.2f, itemRespawnInterval);
        ScheduleNextSpecialEvent();
    }

    private void Update()
    {
        if (Input.GetKeyDown(localPlayerSpawnKey))
            SpawnLocalKeyboardFish();

        UpdateParticipationState();
        TickSpecialEvents();
        TickFishItemEffects();

        bool npcCheckDue = Time.time >= nextNpcPopulationCheck;
        if (npcCheckDue || npcPreyRefreshPending)
        {
            bool fillAll = npcPreyRefreshPending;
            npcPreyRefreshPending = false;
            RefreshNpcPopulation(fillAll);
            if (npcCheckDue)
            {
                float refreshMultiplier = activeEventType == 1 ? Mathf.Max(1f, madnessRefreshMultiplier) : 1f;
                nextNpcPopulationCheck = Time.time + Mathf.Max(0.2f, npcPopulationCheckInterval / refreshMultiplier);
                RefreshSpecialFishPopulation();
            }
        }

        if (Time.time >= nextItemSpawnTime)
        {
            nextItemSpawnTime = Time.time + Mathf.Max(0.2f, itemRespawnInterval);
            if (activeEventType != 2) RefreshItemPopulation(false);
        }

        if (activeEventType == 3 && Time.time >= nextVortexSpawnTime)
        {
            if (vortices.Count < Mathf.Max(1, maxActiveVortices)) SpawnVortexEvent();
            ScheduleNextVortex();
        }
    }

    private void FixedUpdate()
    {
        if (npcSwimModesDirty) BalanceNpcSwimModes();
        TickNpcSchools();
        TickVortexEvents();
        TickItemVortices();
        TickSlowFields();
    }

    private void LateUpdate()
    {
        // 不在 FishCore.OnDisable() 的父物体禁用回调中调用 LeanPool.Despawn。
        // 等整棵层级的启用/禁用过程结束后，统一安全回收到 LeanPool。
        for (int i = 0; i < pendingUpgradeEffectDespawn.Count; i++)
        {
            GameObject effect = pendingUpgradeEffectDespawn[i];
            if (effect != null) LeanPool.Despawn(effect);
        }
        pendingUpgradeEffectDespawn.Clear();

        // 若外部脚本突然禁用了玩家鱼，在 OnDisable 后再回收其道具漩涡，
        // 避免 LeanPool 在父物体启停过程中调用 Transform.SetParent 报错。
        for (int i = 0; i < pendingEquippedVortexDespawn.Count; i++)
        {
            GameObject itemObj = pendingEquippedVortexDespawn[i];
            if (itemObj != null) ReturnPooledEventVisual(itemObj);
        }
        pendingEquippedVortexDespawn.Clear();

        if (mainCamera == null) return;
        if (lastCameraWidth != mainCamera.pixelWidth || lastCameraHeight != mainCamera.pixelHeight || !Mathf.Approximately(lastCameraAspect, mainCamera.aspect) || !Mathf.Approximately(lastCameraFov, mainCamera.fieldOfView) || !Mathf.Approximately(lastCameraSize, mainCamera.orthographicSize) || !Mathf.Approximately(lastFishPlaneZ, ActiveFishPlaneZ) || !Mathf.Approximately(lastBottomBoundaryOffset, bottomBoundaryOffset) || !Mathf.Approximately(lastTopBoundaryOffset, topBoundaryOffset) || !Mathf.Approximately(lastScreenEdgePadding, screenEdgePadding) || lastCameraPosition != mainCamera.transform.position || lastCameraRotation != mainCamera.transform.rotation)
            CalculateScreenBounds();
    }

    private void CalculateScreenBounds()
    {
        if (mainCamera == null) return;

        Plane fishPlane = new Plane(Vector3.forward, new Vector3(0f, 0f, ActiveFishPlaneZ));
        Vector3 bottomLeft, bottomRight, topLeft, topRight;
        if (!TryGetWorldPoint(0f, 0f, fishPlane, out bottomLeft) || !TryGetWorldPoint(1f, 0f, fishPlane, out bottomRight) || !TryGetWorldPoint(0f, 1f, fishPlane, out topLeft) || !TryGetWorldPoint(1f, 1f, fishPlane, out topRight))
        {
            Debug.LogWarning("相机没有朝向鱼所在的 Z 平面，请检查 Camera 和 fishPlaneZ！");
            return;
        }

        float minX = Mathf.Min(Mathf.Min(bottomLeft.x, bottomRight.x), Mathf.Min(topLeft.x, topRight.x));
        float maxX = Mathf.Max(Mathf.Max(bottomLeft.x, bottomRight.x), Mathf.Max(topLeft.x, topRight.x));
        float minY = Mathf.Min(Mathf.Min(bottomLeft.y, bottomRight.y), Mathf.Min(topLeft.y, topRight.y));
        float maxY = Mathf.Max(Mathf.Max(bottomLeft.y, bottomRight.y), Mathf.Max(topLeft.y, topRight.y));
        float padX = (maxX - minX) * screenEdgePadding;
        float padY = (maxY - minY) * screenEdgePadding;
        float adjustedMinY = minY + padY + bottomBoundaryOffset;
        float adjustedMaxY = maxY - padY - topBoundaryOffset;
        if (adjustedMinY >= adjustedMaxY)
        {
            float centerY = (minY + maxY) * 0.5f;
            adjustedMinY = centerY - 0.01f;
            adjustedMaxY = centerY + 0.01f;
        }
        minBounds = new Vector2(minX + padX, adjustedMinY);
        maxBounds = new Vector2(maxX - padX, adjustedMaxY);

        lastCameraWidth = mainCamera.pixelWidth;
        lastCameraHeight = mainCamera.pixelHeight;
        lastCameraAspect = mainCamera.aspect;
        lastCameraFov = mainCamera.fieldOfView;
        lastCameraSize = mainCamera.orthographicSize;
        lastFishPlaneZ = ActiveFishPlaneZ;
        lastBottomBoundaryOffset = bottomBoundaryOffset;
        lastTopBoundaryOffset = topBoundaryOffset;
        lastScreenEdgePadding = screenEdgePadding;
        lastCameraPosition = mainCamera.transform.position;
        lastCameraRotation = mainCamera.transform.rotation;

        Debug.Log($"<color=green>鱼活动范围：X [{minBounds.x:F2}, {maxBounds.x:F2}], Y [{minBounds.y:F2}, {maxBounds.y:F2}], 相机 {mainCamera.name}，宽高比 {mainCamera.aspect:F3}，鱼平面 Z={ActiveFishPlaneZ:F2}</color>");
    }

    private bool TryGetWorldPoint(float x, float y, Plane plane, out Vector3 point)
    {
        Ray ray = mainCamera.ViewportPointToRay(new Vector3(x, y, 0f));
        float distance;
        if (plane.Raycast(ray, out distance))
        {
            point = ray.GetPoint(distance);
            return true;
        }

        point = Vector3.zero;
        return false;
    }

    public Vector2 ClampPosition(Vector2 pos)
    {
        return new Vector2(Mathf.Clamp(pos.x, minBounds.x, maxBounds.x), Mathf.Clamp(pos.y, minBounds.y, maxBounds.y));
    }

    private void OnDrawGizmosSelected()
    {
        if (!Application.isPlaying) return;
        Gizmos.color = Color.green;
        Gizmos.DrawWireCube(new Vector3((minBounds.x + maxBounds.x) * 0.5f, (minBounds.y + maxBounds.y) * 0.5f, ActiveFishPlaneZ), new Vector3(maxBounds.x - minBounds.x, maxBounds.y - minBounds.y, 0f));

        Gizmos.color = Color.cyan;
        for (int i = 0; i < vortices.Count; i++)
        {
            if (vortices[i].visual == null) continue;
            Vector2 center = vortices[i].position;
            Gizmos.DrawWireSphere(new Vector3(center.x, center.y, ActiveFishPlaneZ), Mathf.Max(0.1f, vortexAttractionRadius));
        }
    }

    private void SpawnInitialEntities()
    {
        if (HasGameplayParticipants && !initialItemsSeeded)
        {
            initialItemsSeeded = true;
            RefreshItemPopulation(true);
        }

        // 场景漩涡只由随机的“漩涡风暴”事件生成；特殊鱼不再开场保底生成。
        RefreshNpcPopulation(true);
    }

    private int GetDefaultSpecialFishLevel()
    {
        int minimum = Mathf.Clamp(Mathf.Min(specialFishLevelMin, specialFishLevelMax), 1, FishCore.MaxLevel);
        int maximum = Mathf.Clamp(Mathf.Max(specialFishLevelMin, specialFishLevelMax), minimum, FishCore.MaxLevel);
        return Random.Range(minimum, maximum + 1);
    }

    private int CountActiveSpecialFish()
    {
        for (int i = activeSpecialFish.Count - 1; i >= 0; i--)
        {
            FishCore fish = activeSpecialFish[i];
            if (fish == null || !fish.gameObject.activeInHierarchy || fish.isDead || fish.specialFishType < 0)
                activeSpecialFish.RemoveAt(i);
        }
        return activeSpecialFish.Count;
    }

    public int GetActivePlayerCount()
    {
        int count = 0;
        for (int i = 0; i < allActiveFish.Count; i++)
        {
            FishCore fish = allActiveFish[i];
            if (fish != null && fish.isPlayer && !fish.isDead && fish.gameObject.activeInHierarchy) count++;
        }
        return count;
    }

    public float GetAveragePlayerLevel()
    {
        float levels = 0f;
        int count = 0;
        for (int i = 0; i < allActiveFish.Count; i++)
        {
            FishCore fish = allActiveFish[i];
            if (fish == null || !fish.isPlayer || fish.isDead || !fish.gameObject.activeInHierarchy) continue;
            levels += Mathf.Clamp(fish.level, 1, FishCore.MaxLevel);
            count++;
        }
        return count > 0 ? levels / count : 1f;
    }

    public float GetSpecialFishSpawnChance()
    {
        return Mathf.Clamp01(specialFishBaseChance + GetActivePlayerCount() * specialFishChancePerPlayer);
    }

    public float GetItemSpawnChance()
    {
        return Mathf.Clamp01(itemBaseChance + GetActivePlayerCount() * itemChancePerPlayer);
    }

    private int GetDynamicMaxSpecialCount()
    {
        int baseCount = Mathf.Max(0, initialSpecialCount);
        int extra = Mathf.FloorToInt(Mathf.Max(0f, GetAveragePlayerLevel() - 1f) * Mathf.Max(0f, specialExtraPerAverageLevel));
        return baseCount + extra;
    }

    private int GetDynamicMaxItemCount()
    {
        int baseCount = Mathf.Max(0, initialItemCount);
        int extra = Mathf.FloorToInt(Mathf.Max(0f, GetAveragePlayerLevel() - 1f) * Mathf.Max(0f, itemExtraPerAverageLevel));
        return Mathf.Min(Mathf.Max(0, maxItemCount), baseCount + extra);
    }

    private void SpawnInitialSpecialFish()
    {
        // 保留原方法名便于旧工程扩展；本版本改为概率刷新，不在开场保底生成。
    }

    private void RefreshSpecialFishPopulation()
    {
        if (!HasGameplayParticipants) return;
        int alive = CountActiveSpecialFish();
        int limit = GetDynamicMaxSpecialCount();

        // 缩容时先回收普通特殊鱼；鲨鱼仍按照追逐结束或无人时向左右离场。
        for (int i = activeSpecialFish.Count - 1; i >= 0 && alive > limit; i--)
        {
            FishCore fish = activeSpecialFish[i];
            if (fish == null || fish.specialFishType == SharkFishType) continue;
            activeSpecialFish.RemoveAt(i);
            if (fish.gameObject.activeInHierarchy) LeanPool.Despawn(fish.gameObject);
            alive--;
        }

        if (activeEventType == 2 || alive >= limit) return;
        if (Random.value >= GetSpecialFishSpawnChance()) return;

        List<int> available = new List<int>();
        if (SpecialFish == null) return;
        int numPlayers = GetActivePlayerCount();
        for (int i = 0; i < SpecialFish.Length && i < SpecialFishTypeCount; i++)
        {
            if (SpecialFish[i] == null) continue;
            if (i == SharkFishType && (numPlayers == 0 || (sharkFish != null && sharkFish.gameObject.activeInHierarchy))) continue;
            available.Add(i);
        }

        if (available.Count == 0) return;

        int specialType = available[Random.Range(0, available.Count)];
        int level = specialType == SharkFishType ? FishCore.MaxLevel : GetDefaultSpecialFishLevel();
        SpawnFish(SpecialFish[specialType], GetRandomPosition(), level, false);
    }

    private void AssignFishSortingOrder(FishVisuals fishVisuals)
    {
        if (fishVisuals == null || fishVisuals.bodyRenderer == null) return;

        // 同一个LeanPool实例每次重新生成，也要获得最新的排序序号。
        activeFishVisuals.Remove(fishVisuals);
        if (nextFishSortingOrder > 32000) RebuildActiveFishSortingOrders();

        int order = nextFishSortingOrder++;
        fishVisuals.SetSortingOrder(order);
        activeFishVisuals.Add(fishVisuals);
    }

    private void RebuildActiveFishSortingOrders()
    {
        for (int i = activeFishVisuals.Count - 1; i >= 0; i--)
        {
            FishVisuals fish = activeFishVisuals[i];
            if (fish == null || !fish.gameObject.activeInHierarchy)
                activeFishVisuals.RemoveAt(i);
        }

        nextFishSortingOrder = 1;
        for (int i = 0; i < activeFishVisuals.Count; i++)
        {
            if (nextFishSortingOrder > 32766)
            {
                Debug.LogError("场上鱼数量超过透明渲染排序序号支持上限。");
                nextFishSortingOrder = 32767;
                break;
            }

            activeFishVisuals[i].SetSortingOrder(nextFishSortingOrder++);
        }
    }

    private bool CanCreateNpcSchool()
    {
        if (npcSchoolCount <= 0 || !IsNpcSlotAvailable(NpcSchoolPrefabSlot)) return false;
        GameObject prefab = NPCFish[NpcSchoolPrefabSlot];
        return prefab.GetComponent<AIWanderMovement>() != null;
    }

    private int GetNpcSchoolSettingsHash()
    {
        unchecked
        {
            int hash = 17;
            hash = hash * 31 + npcSchoolCount;
            hash = hash * 31 + npcSchoolSize;
            hash = hash * 31 + npcSchoolSizeVariation;
            if (NPCFish != null)
                for (int i = 0; i < NPCFish.Length; i++) hash = hash * 31 + (NPCFish[i] != null ? NPCFish[i].GetInstanceID() : 0);
            return hash;
        }
    }

    private Vector2[] CreateSchoolDirections(int size)
    {
        // 从中央鱼向外排位。两侧有前后错位，各群会随机镜像并轻微倾斜。
        Vector2[] pattern = { Vector2.zero, new Vector2(1f, 0.14f), new Vector2(-0.91f, -0.32f), new Vector2(0.36f, 1f), new Vector2(0.44f, -1f), new Vector2(-0.66f, 0.87f), new Vector2(-0.57f, -1f), new Vector2(0.92f, 0.78f) };
        Vector2[] directions = new Vector2[size];
        float mirrorX = Random.value < 0.5f ? -1f : 1f;
        float mirrorY = Random.value < 0.5f ? -1f : 1f;
        float shear = Random.Range(-npcSchoolShear, npcSchoolShear);
        for (int i = 1; i < size; i++)
        {
            Vector2 point = pattern[i];
            directions[i] = new Vector2(point.x * mirrorX + Random.Range(-npcSchoolJitter, npcSchoolJitter), point.y * mirrorY + point.x * shear + Random.Range(-npcSchoolJitter, npcSchoolJitter));
        }
        return directions;
    }

    private static Vector2 GetFishBodyHalfSize(FishCore fish, out Vector2 center)
    {
        FishVisuals visuals = fish.GetComponent<FishVisuals>();
        Bounds bounds;
        if (visuals == null || !visuals.TryGetBodyBounds(out bounds))
        {
            Collider body = fish.GetComponent<Collider>();
            if (body == null || !body.enabled)
            {
                Vector3 scale = fish.transform.lossyScale;
                center = Vector2.zero;
                return new Vector2(Mathf.Abs(scale.x) * 0.3f, Mathf.Abs(scale.y) * 0.18f);
            }
            bounds = body.bounds;
        }

        center = (Vector2)(bounds.center - fish.transform.position);
        return bounds.extents;
    }

    private static Vector2 GetSchoolBodyHalfSize(NpcSchoolState school, int slot, FishCore fish, out Vector2 center)
    {
        Vector3 worldScale = fish.transform.lossyScale;
        Vector2 scale = new Vector2(Mathf.Abs(worldScale.x), Mathf.Abs(worldScale.y));
        NpcSchoolBodyState body = school.bodyMetrics[slot];
        if (body.fish != fish || body.scale.x <= 0.0001f || body.scale.y <= 0.0001f)
        {
            // 每个成员只取一次鱼身参考尺寸，避免把摆尾和转身造成的包围盒变化反馈给队形。
            body.fish = fish;
            body.halfSize = GetFishBodyHalfSize(fish, out body.center);
            body.scale = scale;
            school.bodyMetrics[slot] = body;
        }
        Vector2 ratio = new Vector2(body.scale.x > 0.0001f ? scale.x / body.scale.x : 0f, body.scale.y > 0.0001f ? scale.y / body.scale.y : 0f);
        center = Vector2.Scale(body.center, ratio);
        return Vector2.Scale(body.halfSize, ratio);
    }

    private void UpdateSchoolLayout(NpcSchoolState school)
    {
        Vector2 averageHalfSize = Vector2.zero;
        int liveCount = 0;
        for (int i = 0; i < school.members.Length; i++)
        {
            FishCore fish = school.members[i];
            if (fish == null || fish.isDead || !fish.gameObject.activeInHierarchy) continue;
            school.bodyHalfSizes[i] = GetSchoolBodyHalfSize(school, i, fish, out school.bodyCenters[i]);
            averageHalfSize += school.bodyHalfSizes[i];
            liveCount++;
        }
        if (liveCount > 0) averageHalfSize /= liveCount;
        for (int i = 0; i < school.members.Length; i++)
        {
            FishCore fish = school.members[i];
            if (fish != null && !fish.isDead && fish.gameObject.activeInHierarchy) continue;
            school.bodyHalfSizes[i] = averageHalfSize;
            school.bodyCenters[i] = Vector2.zero;
        }

        float gap = Mathf.Max(0f, npcSchoolSpacing);
        school.spacingUnit = Vector2.Max(averageHalfSize * 2f + Vector2.one * gap, Vector2.one * 0.001f);
        Vector2 arenaSize = maxBounds - minBounds;
        Rect extent = PackSchool(school, gap);
        if (!SchoolFits(extent, arenaSize))
        {
            extent = PackSchool(school, 0f);
            if (SchoolFits(extent, arenaSize))
            {
                // 场地紧张时先减留白，保留鱼身间不重叠的槽位。
                float low = 0f;
                float high = gap;
                for (int i = 0; i < 7; i++)
                {
                    float trial = (low + high) * 0.5f;
                    if (SchoolFits(PackSchool(school, trial), arenaSize)) low = trial;
                    else high = trial;
                }
                extent = PackSchool(school, low);
            }
            else
            {
                // 连零留白的队形都放不下时，只缩中心间距，再用边界限制游动。
                float positionScale = GetSchoolFittingScale(school, arenaSize);
                extent = GetSchoolExtent(school, positionScale);
                for (int i = 0; i < school.offsets.Length; i++) school.offsets[i] *= positionScale;
            }
        }

        Vector2 midpoint = extent.center;
        for (int i = 0; i < school.offsets.Length; i++) school.offsets[i] -= midpoint + school.bodyCenters[i];
        Vector2 half = extent.size * 0.5f;
        Vector2 lower = minBounds + half;
        Vector2 upper = maxBounds - half;
        Vector2 middle = (lower + upper) * 0.5f;
        lower = Vector2.Min(lower, middle);
        upper = Vector2.Max(upper, middle);
        school.travelArea = Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
    }

    private static Rect PackSchool(NpcSchoolState school, float gap)
    {
        school.offsets[0] = Vector2.zero;
        for (int i = 1; i < school.offsets.Length; i++)
        {
            Vector2 hint = school.directions[i];
            Vector2 ray = Vector2.Scale(hint, school.spacingUnit).normalized;
            float distance = 0f;
            for (int j = 0; j < i; j++)
            {
                Vector2 half = school.bodyHalfSizes[i] + school.bodyHalfSizes[j];
                distance = Mathf.Max(distance, GetSchoolClearanceExit(ray, school.offsets[j], half, gap));
            }
            school.offsets[i] = ray * distance;
        }
        return GetSchoolExtent(school, 1f);
    }

    private static float GetSchoolClearanceExit(Vector2 ray, Vector2 center, Vector2 half, float gap)
    {
        // 鱼身包围盒加留白是圆角矩形，有效区域由两个矩形和四个圆角组成。
        float exit = GetSchoolRectangleExit(ray, center, new Vector2(half.x + gap, half.y));
        if (gap <= 0f) return exit;
        exit = Mathf.Max(exit, GetSchoolRectangleExit(ray, center, new Vector2(half.x, half.y + gap)));
        exit = Mathf.Max(exit, GetSchoolCornerExit(ray, center + half, gap));
        exit = Mathf.Max(exit, GetSchoolCornerExit(ray, center - half, gap));
        exit = Mathf.Max(exit, GetSchoolCornerExit(ray, center + new Vector2(half.x, -half.y), gap));
        return Mathf.Max(exit, GetSchoolCornerExit(ray, center + new Vector2(-half.x, half.y), gap));
    }

    private static float GetSchoolRectangleExit(Vector2 ray, Vector2 center, Vector2 half)
    {
        float enter = 0f;
        float exit = float.PositiveInfinity;
        if (!ClipSchoolRay(ray.x, center.x, half.x, ref enter, ref exit)) return 0f;
        return ClipSchoolRay(ray.y, center.y, half.y, ref enter, ref exit) ? exit : 0f;
    }

    private static bool ClipSchoolRay(float direction, float center, float half, ref float enter, ref float exit)
    {
        if (Mathf.Abs(direction) <= 0.000001f) return Mathf.Abs(center) <= half;
        float near = (center - half) / direction;
        float far = (center + half) / direction;
        enter = Mathf.Max(enter, Mathf.Min(near, far));
        exit = Mathf.Min(exit, Mathf.Max(near, far));
        return exit >= enter;
    }

    private static float GetSchoolCornerExit(Vector2 ray, Vector2 corner, float gap)
    {
        float projection = Vector2.Dot(ray, corner);
        float perpendicular = ray.x * corner.y - ray.y * corner.x;
        float discriminant = gap * gap - perpendicular * perpendicular;
        return discriminant >= 0f ? Mathf.Max(0f, projection + Mathf.Sqrt(discriminant)) : 0f;
    }

    private static Rect GetSchoolExtent(NpcSchoolState school, float scale)
    {
        Vector2 lower = school.offsets[0] * scale;
        Vector2 upper = lower;
        for (int i = 0; i < school.offsets.Length; i++)
        {
            Vector2 center = school.offsets[i] * scale;
            Vector2 root = center - school.bodyCenters[i];
            lower = Vector2.Min(lower, Vector2.Min(center - school.bodyHalfSizes[i], root));
            upper = Vector2.Max(upper, Vector2.Max(center + school.bodyHalfSizes[i], root));
        }
        return Rect.MinMaxRect(lower.x, lower.y, upper.x, upper.y);
    }

    private static bool SchoolFits(Rect extent, Vector2 arenaSize)
    {
        return extent.width <= arenaSize.x && extent.height <= arenaSize.y;
    }

    private static float GetSchoolFittingScale(NpcSchoolState school, Vector2 arenaSize)
    {
        float low = 0f;
        float high = 1f;
        for (int pass = 0; pass < 7; pass++)
        {
            float scale = (low + high) * 0.5f;
            if (SchoolFits(GetSchoolExtent(school, scale), arenaSize)) low = scale;
            else high = scale;
        }
        return low;
    }

    private void EnsureNpcSchools()
    {
        int settingsHash = GetNpcSchoolSettingsHash();
        npcSchoolsDirty = npcSchoolsDirty || cachedNpcSchoolSettingsHash != settingsHash;
        if (npcSchoolsDirty)
        {
            for (int i = 0; i < activeNpcFish.Count; i++)
            {
                AIWanderMovement wander = activeNpcFish[i] != null ? activeNpcFish[i].GetComponent<AIWanderMovement>() : null;
                if (wander != null) wander.ClearSchool();
            }
            npcSchools.Clear();
            npcSchoolsDirty = false;
        }
        cachedNpcSchoolSettingsHash = settingsHash;
        if (!CanCreateNpcSchool()) return;
        int groups = Mathf.Clamp(npcSchoolCount, 0, 3);
        int variation = Mathf.Clamp(npcSchoolSizeVariation, 0, 3);
        int baseSize = Mathf.Clamp(npcSchoolSize, MinNpcSchoolSize, MaxNpcSchoolSize);
        int minimumSize = Mathf.Max(MinNpcSchoolSize, baseSize - variation);
        int maximumSize = Mathf.Min(MaxNpcSchoolSize, baseSize + variation);
        List<int> sizes = new List<int>();
        for (int size = minimumSize; size <= maximumSize; size++) sizes.Add(size);
        // 先清掉陈旧引用，再取用对象池，避免同一个实例同时占两个鱼群槽位。
        for (int group = 0; group < groups; group++)
        {
            if (group < npcSchools.Count && PruneSchoolMembers(npcSchools[group]) > 0) continue;
            int sizeChoice = Random.Range(0, sizes.Count);
            int size = sizes[sizeChoice];
            if (sizes.Count > 1) sizes.RemoveAt(sizeChoice);
            NpcSchoolState school = new NpcSchoolState();
            school.id = nextSchoolId++;
            if (nextSchoolId == int.MaxValue) nextSchoolId = 1;
            school.members = new FishCore[size];
            school.directions = CreateSchoolDirections(size);
            school.offsets = new Vector2[size];
            school.bodyHalfSizes = new Vector2[size];
            school.bodyCenters = new Vector2[size];
            school.bodyMetrics = new NpcSchoolBodyState[size];
            school.speedFactor = Random.Range(Mathf.Min(npcSchoolSpeedFactorMin, npcSchoolSpeedFactorMax), Mathf.Max(npcSchoolSpeedFactorMin, npcSchoolSpeedFactorMax));
            UpdateSchoolLayout(school);
            Rect area = school.travelArea;
            float spawnFraction = (group + Random.Range(0.2f, 0.8f)) / groups;
            school.center = new Vector2(Random.Range(area.xMin, area.xMax), Mathf.Lerp(area.yMin, area.yMax, spawnFraction));
            school.route.Reset(Vector2.zero, group % 2 == 0);
            if (group < npcSchools.Count) npcSchools[group] = school;
            else npcSchools.Add(school);
        }
        for (int group = 0; group < npcSchools.Count; group++)
        {
            NpcSchoolState school = npcSchools[group];
            for (int i = 0; i < school.members.Length; i++)
            {
                if (school.members[i] != null) continue;
                Vector2 position = ClampPosition(school.center + school.offsets[i]);
                school.members[i] = SpawnNpcFish(NpcSchoolPrefabSlot, position);
                FishCore fish = school.members[i];
                if (fish == null) continue;
                AIWanderMovement wander = fish.GetComponent<AIWanderMovement>();
                if (wander != null) wander.ConfigureSchool(school.id, i);

                // 用新成员的实际尺寸更新槽位，成员从自己的出生点游向编队。
                UpdateSchoolLayout(school);
                school.center = AIWanderMovement.WanderRoute.ClampToArea(school.center, school.travelArea);
            }
        }
    }

    private int PruneSchoolMembers(NpcSchoolState school)
    {
        int livingCount = 0;
        for (int i = 0; i < school.members.Length; i++)
        {
            FishCore fish = school.members[i];
            AIWanderMovement wander = fish != null ? fish.GetComponent<AIWanderMovement>() : null;
            if (fish != null && !fish.isDead && fish.gameObject.activeInHierarchy && fish.npcPrefabSlot == NpcSchoolPrefabSlot && wander != null && wander.SchoolId == school.id) livingCount++;
            else school.members[i] = null;
        }
        return livingCount;
    }

    private void BalanceNpcSwimModes()
    {
        npcSwimModesDirty = false;
        List<AIWanderMovement> soloFish = new List<AIWanderMovement>();
        int soloPatrol = 0;
        for (int i = 0; i < activeNpcFish.Count; i++)
        {
            FishCore fish = activeNpcFish[i];
            if (fish == null || fish.isDead || !fish.gameObject.activeInHierarchy) continue;
            AIWanderMovement wander = fish.GetComponent<AIWanderMovement>();
            if (wander == null || wander.SchoolId >= 0) continue;
            soloFish.Add(wander);
            if (wander.IsPatrol) soloPatrol++;
        }

        int[] schoolSizes = new int[npcSchools.Count];
        int total = soloFish.Count;
        int currentMask = 0;
        for (int i = 0; i < npcSchools.Count; i++)
        {
            NpcSchoolState school = npcSchools[i];
            schoolSizes[i] = PruneSchoolMembers(school);
            total += schoolSizes[i];
            if (school.route.IsPatrol) currentMask |= 1 << i;
        }

        // 鱼群整组使用同一模式，由散游鱼补齐人数。数量相差相同时，优先保留现有路线。
        int bestDifference = int.MaxValue;
        int fewestChanges = int.MaxValue;
        int bestMask = currentMask;
        int bestSoloTarget = soloPatrol;
        for (int mask = 0; mask < (1 << schoolSizes.Length); mask++)
        {
            int schoolPatrol = 0;
            int changes = 0;
            for (int i = 0; i < schoolSizes.Length; i++)
            {
                int bit = 1 << i;
                if ((mask & bit) != 0) schoolPatrol += schoolSizes[i];
                if (((mask ^ currentMask) & bit) != 0) changes += schoolSizes[i];
            }
            int minSoloPatrol = Mathf.Clamp(total / 2 - schoolPatrol, 0, soloFish.Count);
            int maxSoloPatrol = Mathf.Clamp((total + 1) / 2 - schoolPatrol, 0, soloFish.Count);
            int soloTarget = Mathf.Clamp(soloPatrol, minSoloPatrol, maxSoloPatrol);
            int patrol = schoolPatrol + soloTarget;
            int difference = Mathf.Abs(total - patrol * 2);
            changes += Mathf.Abs(soloTarget - soloPatrol);
            if (difference > bestDifference || (difference == bestDifference && changes >= fewestChanges)) continue;
            bestDifference = difference;
            fewestChanges = changes;
            bestMask = mask;
            bestSoloTarget = soloTarget;
        }

        for (int i = 0; i < npcSchools.Count; i++) npcSchools[i].route.SetPatrol((bestMask & (1 << i)) != 0);
        for (int i = soloFish.Count - 1; i >= 0 && soloPatrol != bestSoloTarget; i--)
        {
            bool needsPatrol = soloPatrol < bestSoloTarget;
            if (soloFish[i].IsPatrol == needsPatrol) continue;
            soloFish[i].SetPatrol(needsPatrol);
            soloPatrol += needsPatrol ? 1 : -1;
        }
    }

    private void TickNpcSchools()
    {
        for (int i = 0; i < npcSchools.Count; i++)
        {
            NpcSchoolState school = npcSchools[i];
            int level = GetNpcLevelForSlot(NpcSchoolPrefabSlot);
            float speed = Mathf.Max(0f, globalBaseSpeed) * (1f + (level - 1) * Mathf.Max(0f, levelSpeedIncreasePerLevel)) * Mathf.Clamp(npcSchoolSpeedMultiplier, 0.2f, 0.8f) * school.speedFactor * NonPlayerEventSpeedMultiplier;
            UpdateSchoolLayout(school);
            school.center = school.route.Step(school.center, school.travelArea, speed, npcTurnSpeed, Time.fixedDeltaTime);
        }
    }

    public bool TryGetSchoolTarget(int schoolId, int slot, out Vector2 target, out Vector2 heading)
    {
        target = Vector2.zero;
        heading = Vector2.zero;
        for (int i = 0; i < npcSchools.Count; i++)
        {
            NpcSchoolState school = npcSchools[i];
            if (school.id != schoolId) continue;
            if (slot < 0 || slot >= school.offsets.Length) return false;
            target = ClampPosition(school.center + school.offsets[slot]);
            heading = school.route.Heading;
            return true;
        }
        return false;
    }

    private int GetEdibleNpcTargetCount()
    {
        int eventExtra = activeEventType == 1 && Time.time < activeEventEndTime ? Mathf.Max(0, madnessNpcExtraCount) : 0;
        return (int)System.Math.Min(int.MaxValue, (long)Mathf.Max(0, initialNpcCount) + eventExtra);
    }

    private bool IsNpcSlotAvailable(int slot)
    {
        if (NPCFish == null || slot < 0 || slot >= NPCFish.Length) return false;
        int level = GetNpcLevelForSlot(slot);
        if (level < 1 || level > FishCore.MaxLevel) return false;
        GameObject prefab = NPCFish[slot];
        if (prefab == null || prefab.GetComponent<FishCore>() == null) return false;
        if (SpecialFish != null && System.Array.IndexOf(SpecialFish, prefab) >= 0) return false;
        for (int i = 0; i < slot; i++) if (NPCFish[i] == prefab) return false;
        return true;
    }

    private bool[] GetAvailableNpcSlots()
    {
        bool[] available = new bool[NPCFish != null ? NPCFish.Length : 0];
        for (int slot = 0; slot < available.Length; slot++) available[slot] = IsNpcSlotAvailable(slot);
        return available;
    }

    private int GetNpcSlotForLevel(int level)
    {
        if (NPCFish == null || NPCFish.Length == 0) return -1;
        int firstSlot = Random.Range(0, NPCFish.Length);
        for (int index = 0; index < NPCFish.Length; index++)
        {
            int slot = (firstSlot + index) % NPCFish.Length;
            if (IsNpcSlotAvailable(slot) && GetNpcLevelForSlot(slot) == level) return slot;
        }
        return -1;
    }

    private FishCore SpawnNpcFish(int slot, Vector2 position)
    {
        if (!IsNpcSlotAvailable(slot)) return null;
        return SpawnFish(NPCFish[slot], position, GetNpcLevelForSlot(slot), false);
    }

    private void CountNpcPopulation(out int[] fishByLevel, out int[] fishBySlot)
    {
        fishByLevel = new int[FishCore.MaxLevel + 1];
        fishBySlot = new int[NPCFish != null ? NPCFish.Length : 0];
        for (int i = 0; i < activeNpcFish.Count; i++)
        {
            FishCore fish = activeNpcFish[i];
            if (fish == null || !fish.gameObject.activeInHierarchy || fish.isDead || fish.isPlayer || fish.specialFishType >= 0) continue;
            int slot = fish.npcPrefabSlot;
            int level = GetNpcLevelForSlot(slot);
            fishByLevel[level > 0 ? level : Mathf.Clamp(fish.level, 1, FishCore.MaxLevel)]++;
            if (slot >= 0 && slot < fishBySlot.Length) fishBySlot[slot]++;
        }
    }

    private FishCore TrySpawnNpcSlot(int slot, bool[] available, int[] fishByLevel, int[] fishBySlot)
    {
        if (slot < 0 || slot >= available.Length || !available[slot]) return null;
        FishCore fish = SpawnNpcFish(slot, GetRandomPosition());
        if (fish == null)
        {
            // 本轮跳过找不到空位的模型，等下次补鱼再试。
            available[slot] = false;
            return null;
        }
        fishByLevel[GetNpcLevelForSlot(slot)]++;
        fishBySlot[slot]++;
        return fish;
    }

    private FishCore TrySpawnNpcInLevelRange(int minLevel, int maxLevel, bool[] available, int[] fishByLevel, int[] fishBySlot, float targetAverage)
    {
        if (available.Length == 0) return null;
        int population = 0;
        float levelSum = 0f;
        for (int level = 1; level < fishByLevel.Length; level++)
        {
            population += fishByLevel[level];
            levelSum += (float)level * fishByLevel[level];
        }
        int firstSlot = Random.Range(0, available.Length);
        for (int attempt = 0; attempt < available.Length; attempt++)
        {
            int bestSlot = -1;
            int fewestFish = int.MaxValue;
            float bestAverageError = float.PositiveInfinity;
            for (int index = 0; index < available.Length; index++)
            {
                int slot = (firstSlot + index) % available.Length;
                int level = GetNpcLevelForSlot(slot);
                if (!available[slot] || level < minLevel || level > maxLevel || fishBySlot[slot] > fewestFish) continue;
                float averageError = Mathf.Abs((levelSum + level) / (population + 1f) - targetAverage);
                if (fishBySlot[slot] == fewestFish && averageError >= bestAverageError) continue;
                // 鱼种数量优先：只有数量相同时，才选择更接近玩家平均等级的固定等级鱼种。
                bestSlot = slot;
                fewestFish = fishBySlot[slot];
                bestAverageError = averageError;
            }
            if (bestSlot < 0) return null;
            FishCore fish = TrySpawnNpcSlot(bestSlot, available, fishByLevel, fishBySlot);
            if (fish != null) return fish;
        }
        return null;
    }

    private void SpawnNpcPreyForEnteringPlayer(FishCore player)
    {
        if (player == null || npcJoinPreyCount <= 0) return;
        bool[] available = GetAvailableNpcSlots();
        CountNpcPopulation(out int[] fishByLevel, out int[] fishBySlot);
        float targetAverage = GetAveragePlayerLevel();
        for (int i = 0; i < npcJoinPreyCount; i++)
        {
            if (TrySpawnNpcInLevelRange(1, player.level, available, fishByLevel, fishBySlot, targetAverage) == null) break;
        }
    }

    private void RefreshNpcPopulation(bool fillAll)
    {
        for (int i = activeNpcFish.Count - 1; i >= 0; i--)
        {
            FishCore fish = activeNpcFish[i];
            if (fish != null && fish.gameObject.activeInHierarchy && !fish.isDead && !fish.isPlayer && fish.specialFishType < 0) continue;
            activeNpcFish.RemoveAt(i);
            npcSwimModesDirty = true;
        }

        EnsureNpcSchools();
        npcSwimModesDirty = true;

        CountNpcPopulation(out int[] fishByLevel, out int[] fishBySlot);
        bool[] available = GetAvailableNpcSlots();
        // 每种有效预制体至少保留一条；种类保底优先于补鱼参考数量，已有鱼只保留、不替换。
        for (int slot = 0; slot < available.Length; slot++)
        {
            if (available[slot] && fishBySlot[slot] == 0) TrySpawnNpcSlot(slot, available, fishByLevel, fishBySlot);
        }
        if (!HasGameplayParticipants) return;

        RefillEdibleNpcFish(fishByLevel, fishBySlot, available, fillAll);
    }

    private void RefillEdibleNpcFish(int[] fishByLevel, int[] fishBySlot, bool[] available, bool fillAll)
    {
        int target = GetEdibleNpcTargetCount();
        if (target <= 0) return;
        int[] playersByLevel = new int[FishCore.MaxLevel + 1];
        int playerCount = 0;
        for (int i = 0; i < allActiveFish.Count; i++)
        {
            FishCore fish = allActiveFish[i];
            if (fish == null || !fish.isPlayer || fish.isDead || !fish.gameObject.activeInHierarchy) continue;
            playersByLevel[Mathf.Clamp(fish.level, 1, FishCore.MaxLevel)]++;
            playerCount++;
        }
        if (playerCount == 0) return; // 玩家等待复活期间暂停按等级补鱼。

        bool madness = activeEventType == 1 && Time.time < activeEventEndTime;
        float targetAverage = GetAveragePlayerLevel();
        int budget = fillAll ? target : (madness ? Mathf.Max(1, madnessNpcSpawnPerTick) : 1);
        int coveredPlayers = 0;
        int edibleFish = 0;
        for (int level = 1; level <= FishCore.MaxLevel && budget > 0; level++)
        {
            edibleFish += fishByLevel[level];
            if (playersByLevel[level] == 0) continue;

            coveredPlayers += playersByLevel[level];
            // 从低等级向上补足可吃的鱼，确保高等级鱼不会占用低等级玩家的名额。
            int demand = (int)(((long)target * coveredPlayers + playerCount - 1) / playerCount);
            while (edibleFish < demand && budget > 0)
            {
                if (TrySpawnNpcInLevelRange(1, level, available, fishByLevel, fishBySlot, targetAverage) == null) break;
                edibleFish++;
                budget--;
            }
        }
    }

    public void NotifyFishDespawned(FishCore fish)
    {
        if (fish == null) return;
        if (runtimeConfig != null) runtimeConfig.ForgetInstance(fish.gameObject);
        ReleaseFishItemEffects(fish);
        ReleaseEquippedVorticesForOwner(fish);
        if (activeNpcFish.Remove(fish)) npcSwimModesDirty = true;
        activeSpecialFish.Remove(fish);
        allActiveFish.Remove(fish);
        FishVisuals visuals = fish.GetComponent<FishVisuals>();
        if (visuals != null) activeFishVisuals.Remove(visuals);
    }

    private void RefreshItemPopulation(bool fillAll)
    {
        if (!HasGameplayParticipants) return;
        NormalizeLegacyItemSlots();

        for (int i = activeItems.Count - 1; i >= 0; i--)
            if (activeItems[i] == null || !activeItems[i].activeInHierarchy) activeItems.RemoveAt(i);

        int allowedCount = GetDynamicMaxItemCount();
        while (activeItems.Count > allowedCount)
        {
            GameObject item = activeItems[activeItems.Count - 1];
            activeItems.RemoveAt(activeItems.Count - 1);
            if (item != null && item.activeInHierarchy) LeanPool.Despawn(item);
        }

        int targetCount = fillAll ? Mathf.Min(Mathf.Max(0, initialItemCount), allowedCount) : allowedCount;
        int missing = targetCount - activeItems.Count;
        if (missing <= 0 || Items == null) return;

        // 游戏启动时仍然按初始数量出现一些道具；之后每次只做一次概率判定。
        if (!fillAll && Random.value >= GetItemSpawnChance()) return;

        List<int> availableTypes = new List<int>();
        for (int i = 0; i < Items.Length; i++)
        {
            if (Items[i] == null) continue;
            ItemType type = GetItemTypeByIndex(i);
            bool exists = false;

            for (int j = 0; j < activeItems.Count; j++)
            {
                GameObject obj = activeItems[j];
                if (obj == null || !obj.activeInHierarchy) continue;
                ItemBase item = obj.GetComponent<ItemBase>();
                if (item != null && item.type == type) { exists = true; break; }
            }

            if (!exists) availableTypes.Add(i);
        }

        if (availableTypes.Count == 0) return;

        // 不允许同种道具在场重复；初始尽量凑齐不同的种类。
        int spawnCount = fillAll ? Mathf.Min(missing, availableTypes.Count) : 1;
        for (int i = 0; i < spawnCount && availableTypes.Count > 0; i++)
        {
            Vector2 spawnPosition;
            if (!TryFindItemSpawnPosition(out spawnPosition)) break;
            int choice = Random.Range(0, availableTypes.Count);
            int slot = availableTypes[choice];
            availableTypes.RemoveAt(choice);
            SpawnItem(slot, spawnPosition);
        }
    }

    public void NotifyItemDespawned(GameObject item)
    {
        if (runtimeConfig != null && item != null) runtimeConfig.ForgetInstance(item);
        if (item != null) activeItems.Remove(item);
    }

    private void SpawnLocalKeyboardFish()
    {
        if (localKeyboardRespawnPending)
        {
            Debug.Log("本地键盘鱼正在等待复活；请稍候。");
            return;
        }

        if (localKeyboardFish != null && localKeyboardFish.gameObject.activeInHierarchy)
        {
            Debug.Log("本地键盘鱼已存在；无需重复创建。");
            return;
        }

        if (PlayerFish == null || PlayerFish.Length == 0 || PlayerFish[0] == null)
        {
            Debug.LogWarning("无法创建本地键盘鱼：请在 FishManager.PlayerFish[0] 配置玩家鱼预制体。");
            return;
        }

        localKeyboardFish = SpawnFish( PlayerFish[0], (minBounds + maxBounds) * 0.5f, 1, true, 0L, "本地键盘玩家");
        if (localKeyboardFish != null)
        {
            localKeyboardFish.SetBoostMultiplier(localBoostMultiplier);
            SpawnNpcPreyForEnteringPlayer(localKeyboardFish);
            Debug.Log("已创建本地键盘鱼：方向键/WASD 移动，空格加速。");
        }
    }

    private Vector2 GetRandomPosition()
    {
        return new Vector2(Random.Range(minBounds.x, maxBounds.x), Random.Range(minBounds.y, maxBounds.y));
    }

    private bool TryFindNpcSpawnPosition(FishCore fish, Vector2 preferred, out Vector2 position)
    {
        Physics.SyncTransforms();
        Vector2 half = GetFishBodyHalfSize(fish, out Vector2 center);
        Vector2 bodyMin = center - half;
        Vector2 bodyMax = center + half;
        Vector2 low = Vector2.Max(minBounds, minBounds - bodyMin);
        Vector2 high = Vector2.Min(maxBounds, maxBounds - bodyMax);
        position = preferred;
        if (low.x > high.x || low.y > high.y) return false;

        Vector2 gap = Vector2.one * Mathf.Max(0f, npcSpawnSpacing);
        npcSpawnExclusions.Clear();
        for (int i = 0; i < allActiveFish.Count; i++)
        {
            FishCore other = allActiveFish[i];
            if (other == null || other == fish || other.isDead || !other.gameObject.activeInHierarchy) continue;
            Vector2 otherHalf = GetFishBodyHalfSize(other, out Vector2 otherOffset);
            Vector2 otherCenter = (Vector2)other.transform.position + otherOffset;
            Vector2 forbiddenMin = otherCenter - otherHalf - gap - bodyMax;
            Vector2 forbiddenMax = otherCenter + otherHalf + gap - bodyMin;
            npcSpawnExclusions.Add(Rect.MinMaxRect(forbiddenMin.x, forbiddenMin.y, forbiddenMax.x, forbiddenMax.y));
        }

        preferred = new Vector2(Mathf.Clamp(preferred.x, low.x, high.x), Mathf.Clamp(preferred.y, low.y, high.y));
        if (IsNpcSpawnClear(preferred))
        {
            position = preferred;
            return true;
        }

        // 优先在建议位置附近找空位，再逐步扩大到整片水域。
        int attempts = Mathf.Max(1, npcSpawnAttempts);
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            float reach = Mathf.Clamp01(attempt * 2f / attempts);
            Vector2 radius = (high - low) * reach;
            Vector2 searchLow = Vector2.Max(low, preferred - radius);
            Vector2 searchHigh = Vector2.Min(high, preferred + radius);
            Vector2 candidate = new Vector2(Random.Range(searchLow.x, searchHigh.x), Random.Range(searchLow.y, searchHigh.y));
            if (!IsNpcSpawnClear(candidate)) continue;
            position = candidate;
            return true;
        }
        return false;
    }

    private bool IsNpcSpawnClear(Vector2 position)
    {
        for (int i = 0; i < npcSpawnExclusions.Count; i++)
        {
            Rect blocked = npcSpawnExclusions[i];
            if (position.x > blocked.xMin && position.x < blocked.xMax && position.y > blocked.yMin && position.y < blocked.yMax) return false;
        }
        return true;
    }

    public FishCore SpawnFish(GameObject prefab, Vector2 pos, int level, bool isPlayer, long playerId = 0L, string name = "NPC", bool grantSpawnInvincibility = true)
    {
        if (prefab == null) return null;
        int specialFishType = SpecialFish != null ? System.Array.IndexOf(SpecialFish, prefab) : -1;
        if (specialFishType >= SpecialFishTypeCount) specialFishType = -1;
        int npcPrefabSlot = -1;
        if (!isPlayer && specialFishType < 0)
        {
            // 普通NPC先选定目标等级对应的模型，不能把其他等级的模型改级使用。
            npcPrefabSlot = NPCFish != null ? System.Array.IndexOf(NPCFish, prefab) : -1;
            if (!IsNpcSlotAvailable(npcPrefabSlot) || GetNpcLevelForSlot(npcPrefabSlot) != level) npcPrefabSlot = GetNpcSlotForLevel(level);
            if (npcPrefabSlot < 0)
            {
                Debug.LogWarning("未配置可用的" + level + "级普通NPC预制体，本次跳过生成。");
                return null;
            }
            prefab = NPCFish[npcPrefabSlot];
            level = GetNpcLevelForSlot(npcPrefabSlot);
        }
        else level = Mathf.Clamp(level, 1, FishCore.MaxLevel);
        if (!isPlayer && !HasGameplayParticipants && specialFishType >= 0) return null;
        GameObject obj = LeanPool.Spawn(prefab, entityRoot);
        if (obj == null) return null;

        FishCore core = obj.GetComponent<FishCore>();
        if (core == null)
        {
            Debug.LogError("鱼预制体缺少 FishCore：" + prefab.name);
            LeanPool.Despawn(obj);
            return null;
        }

        // 普通NPC的模型和固定等级已在生成前确定，对象池复用时也按同一规则初始化。
        core.level = level;
        core.isPlayer = isPlayer;
        core.playerName = name;
        core.playerId = playerId;
        core.specialFishType = specialFishType;
        core.npcPrefabSlot = npcPrefabSlot;

        // 每次从LeanPool取出都按预制体的原始尺寸应用全局倍率，避免反复缩放造成累计误差。
        core.ApplyGlobalSizeMultiplier(GetFishSizeScale(core));
        pos = ClampPosition(pos);
        if (!isPlayer && core.specialFishType < 0 && !TryFindNpcSpawnPosition(core, pos, out pos))
        {
            LeanPool.Despawn(obj);
            return null;
        }
        Vector3 worldPosition = new Vector3(pos.x, pos.y, ActiveFishPlaneZ);
        obj.transform.position = worldPosition;
        Rigidbody body = obj.GetComponent<Rigidbody>();
        if (body != null)
        {
            body.position = worldPosition;
            body.useGravity = false;
            body.isKinematic = true;
            body.detectCollisions = true;
        }
        core.ResetGameplayEffects();
        core.isDead = false;
        core.score = 0;
        core.currentGrowth = 0;
        core.isInvincible = false;
        core.isInvisible = false;
        core.canEatHigher = false;
        core.SetBoosting(false);
        core.SetBoostMultiplier(localBoostMultiplier);
        core.speedMultiplier = core.specialFishType == LightningFishType ? Mathf.Max(0f, lightningFishSpeedMultiplier) : (core.specialFishType == SharkFishType ? Mathf.Max(1f, sharkSpeedMultiplier) : 1f);
        core.baseSpeed = globalBaseSpeed;
        core.RefreshLevelSpeed();
        if (runtimeConfig != null) runtimeConfig.RegisterFish(core);

        if (isPlayer)
        {
            obj.tag = "Player";
            PlayerInputMovement inputComp = obj.GetComponent<PlayerInputMovement>();
            if (inputComp != null)
            {
                if (playerId > 0)
                {
                    inputComp.SetRemoteMode(true);
                    remotePlayerFish[playerId] = core;
                }
                else inputComp.SetRemoteMode(false);
            }
        }
        else obj.tag = "Untagged";

        core.UpdateVisuals();
        allActiveFish.Remove(core);
        allActiveFish.Add(core);
        AssignFishSortingOrder(obj.GetComponent<FishVisuals>());

        if (!isPlayer && core.specialFishType >= 0 && core.specialFishType < SpecialFishTypeCount)
        {
            activeSpecialFish.Remove(core);
            activeSpecialFish.Add(core);
        }

        if (!isPlayer && core.specialFishType < 0)
        {
            activeNpcFish.Remove(core);
            activeNpcFish.Add(core);
            npcSwimModesDirty = true;
        }
        if (isPlayer)
        {
            if (grantSpawnInvincibility)
                core.ApplyInvincibility(playerSpawnInvincibleSeconds);
            if (playerId == 0L) localKeyboardFish = core;
        }
        if (core.specialFishType == SharkFishType) sharkFish = core;
        if (core.specialFishType == GiantFishType) core.StartSpecialLifetime(Mathf.Max(0.1f, giantFishLifetime));
        if (isPlayer)
        {
            UpdateParticipationState();
            npcPreyRefreshPending = true;
        }
        return core;
    }


    public bool HasActivePlayers()
    {
        return GetActivePlayerCount() > 0;
    }

    public void CopyChaseCandidates(List<FishCore> destination)
    {
        destination.Clear();
        for (int i = 0; i < allActiveFish.Count; i++)
        {
            FishCore fish = allActiveFish[i];
            if (fish == null || !fish.isPlayer || fish.isDead || fish.isInvisible || fish.isInvincible || !fish.gameObject.activeInHierarchy) continue;
            destination.Add(fish);
        }
    }

    private void UpdateParticipationState()
    {
        bool present = HasActivePlayers() || pendingRemoteRespawns.Count > 0 || localKeyboardRespawnPending;
        if (present == gameplayParticipantsPresent) return;
        gameplayParticipantsPresent = present;
        if (present)
        {
            ScheduleNextSpecialEvent();
            initialItemsSeeded = true;
            RefreshItemPopulation(true);
            npcPreyRefreshPending = true;
            nextItemSpawnTime = Time.time + Mathf.Max(0.2f, itemRespawnInterval);
        }
        else
        {
            npcPreyRefreshPending = false;
            EnterImmersiveMode();
        }
        for (int i = 0; i < activeFishVisuals.Count; i++)
            if (activeFishVisuals[i] != null) activeFishVisuals[i].RefreshTextVisibility();
    }

    private void EnterImmersiveMode()
    {
        StopAuroraVisual();
        if (activeEventType != 0) EndSpecialEvent();
        for (int i = vortices.Count - 1; i >= 0; i--) DespawnVortexEvent(vortices[i]);
        vortices.Clear();
        for (int i = activeSpecialFish.Count - 1; i >= 0; i--) DespawnManagedFish(activeSpecialFish[i]);
        activeSpecialFish.Clear();
        sharkFish = null;
        for (int i = activeItems.Count - 1; i >= 0; i--)
            if (activeItems[i] != null && activeItems[i].activeInHierarchy) ReturnPooledEventVisual(activeItems[i]);
        activeItems.Clear();
        for (int i = activeItemVortices.Count - 1; i >= 0; i--) ReturnEquippedVortex(activeItemVortices[i]);
        activeItemVortices.Clear();
        activeSlowFields.Clear();
        ClearFishItemEffects();
        initialItemsSeeded = false;
        RefreshNpcPopulation(true);
    }

    private void DespawnManagedFish(FishCore fish)
    {
        if (fish == null) return;
        NotifyFishDespawned(fish);
        NotifySharkDespawned(fish);
        fish.isDead = true;
        fish.PrepareUpgradeEffectForDespawn();
        if (fish.gameObject.activeInHierarchy) LeanPool.Despawn(fish.gameObject);
    }

    public GameObject GetItemEffectPrefab(int slot)
    {
        return ItemEffs != null && slot >= 0 && slot < ItemEffs.Length ? ItemEffs[slot] : null;
    }

    private GameObject SpawnFollowingItemEffect(FishCore owner, int slot)
    {
        GameObject prefab = GetItemEffectPrefab(slot);
        if (owner == null || prefab == null) return null;
        GameObject visual = LeanPool.Spawn(prefab, owner.transform);
        if (visual == null) return null;
        visual.transform.localPosition = prefab.transform.localPosition;
        visual.transform.localRotation = prefab.transform.localRotation;
        visual.transform.localScale = prefab.transform.localScale;
        Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
        Rigidbody[] bodies = visual.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++) bodies[i].detectCollisions = false;
        ParticleSystem[] systems = visual.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
        }
        visual.SetActive(true);
        RestartPooledParticles(visual);
        return visual;
    }

    public void ShowFishItemEffect(FishCore owner, int slot, float duration)
    {
        if (owner == null || owner.isDead || !owner.gameObject.activeInHierarchy || slot < 0 || slot > 3 || duration <= 0f) return;
        for (int i = 0; i < activeFishItemEffects.Count; i++)
        {
            FishItemEffectState existing = activeFishItemEffects[i];
            if (existing.owner != owner || existing.slot != slot) continue;
            existing.expiresAt = Time.time + duration;
            if (existing.visual == null) existing.visual = SpawnFollowingItemEffect(owner, slot);
            else RestartPooledParticles(existing.visual);
            return;
        }
        GameObject visual = SpawnFollowingItemEffect(owner, slot);
        if (visual == null) return;
        FishItemEffectState state = new FishItemEffectState();
        state.owner = owner;
        state.slot = slot;
        state.visual = visual;
        state.expiresAt = Time.time + duration;
        activeFishItemEffects.Add(state);
    }

    private void TickFishItemEffects()
    {
        for (int i = activeFishItemEffects.Count - 1; i >= 0; i--)
        {
            FishItemEffectState state = activeFishItemEffects[i];
            if (state.visual != null && state.owner != null && !state.owner.isDead && state.owner.gameObject.activeInHierarchy && Time.time < state.expiresAt) continue;
            activeFishItemEffects.RemoveAt(i);
            ReturnPooledEventVisual(state.visual);
        }
    }

    public void ReleaseFishItemEffects(FishCore owner)
    {
        for (int i = activeFishItemEffects.Count - 1; i >= 0; i--)
        {
            FishItemEffectState state = activeFishItemEffects[i];
            if (state.owner != owner) continue;
            activeFishItemEffects.RemoveAt(i);
            ReturnPooledEventVisual(state.visual);
        }
    }

    public void QueueFishItemEffectsForSafeDespawn(FishCore owner)
    {
        for (int i = activeFishItemEffects.Count - 1; i >= 0; i--)
        {
            FishItemEffectState state = activeFishItemEffects[i];
            if (state.owner != owner) continue;
            activeFishItemEffects.RemoveAt(i);
            QueueUpgradeEffectForSafeDespawn(state.visual);
        }
    }

    private void ClearFishItemEffects()
    {
        for (int i = activeFishItemEffects.Count - 1; i >= 0; i--) ReturnPooledEventVisual(activeFishItemEffects[i].visual);
        activeFishItemEffects.Clear();
    }

    private static Vector3 GetSafeVortexScale(Vector3 scale)
    {
        if (Mathf.Abs(scale.z) < 0.001f) scale.z = Mathf.Max(0.01f, Mathf.Abs(scale.x));
        return scale;
    }

    private void TrySpawnSharkIfNeeded()
    {
        // 不再由玩家入场必定生成，鲨鱼仅在随机刷新命中概率并选中鲨鱼时出现。
        if (!HasActivePlayers() || SpecialFish == null || SpecialFish.Length <= SharkFishType || SpecialFish[SharkFishType] == null) return;
        if (sharkFish != null && sharkFish.gameObject.activeInHierarchy) return;
        if (CountActiveSpecialFish() >= GetDynamicMaxSpecialCount()) return;
        SpawnFish(SpecialFish[SharkFishType], GetRandomPosition(), FishCore.MaxLevel, false);
    }

    public void NotifySharkDespawned(FishCore shark)
    {
        if (sharkFish == shark) sharkFish = null;
    }

    public void ApplySlowTime(FishCore source, float multiplier, float duration)
    {
        ApplySlowTime(source, multiplier, duration, 3f);
    }

    public void ApplySlowTime(FishCore source, float multiplier, float duration, float radius)
    {
        if (source == null || duration <= 0f) return;

        // 同一持有者重复拾取刷新计时，确保减速场与特效同步结束。
        for (int i = 0; i < activeSlowFields.Count; i++)
        {
            SlowFieldState existing = activeSlowFields[i];
            if (existing.owner != source) continue;
            existing.radius = Mathf.Max(0.1f, radius);
            existing.multiplier = Mathf.Clamp01(multiplier);
            existing.expiresAt = Time.time + duration;
            TickSlowFields();
            return;
        }
        // 范围始终随持有者移动，后续靠近的鱼也会被减速。
        SlowFieldState field = new SlowFieldState();
        field.owner = source;
        field.radius = Mathf.Max(0.1f, radius);
        field.multiplier = Mathf.Clamp01(multiplier);
        field.expiresAt = Time.time + duration;
        activeSlowFields.Add(field);
        TickSlowFields();
    }

    private void TickSlowFields()
    {
        for (int i = activeSlowFields.Count - 1; i >= 0; i--)
        {
            SlowFieldState field = activeSlowFields[i];
            if (field.owner == null || field.owner.isDead || !field.owner.gameObject.activeInHierarchy || Time.time >= field.expiresAt)
            {
                activeSlowFields.RemoveAt(i);
                continue;
            }

            float radiusSquared = field.radius * field.radius;
            Vector2 center = field.owner.transform.position;
            for (int j = 0; j < allActiveFish.Count; j++)
            {
                FishCore target = allActiveFish[j];
                if (target == null || target == field.owner || target.isDead || !target.gameObject.activeInHierarchy)
                    continue;
                if (((Vector2)target.transform.position - center).sqrMagnitude > radiusSquared) continue;
                target.ApplyAreaSlow(field.multiplier, Time.fixedDeltaTime * 2f + 0.02f);
            }
        }
    }

    private float GetItemVortexRadius(FishCore owner, float fallbackRadius)
    {
        if (owner != null)
        {
            FishVisuals fishVisuals = owner.GetComponent<FishVisuals>();
            Bounds bodyBounds;
            if (fishVisuals != null && fishVisuals.TryGetBodyBounds(out bodyBounds))
            {
                float diameter = Mathf.Max(bodyBounds.size.x, bodyBounds.size.y);
                if (diameter > 0.001f) return diameter * Mathf.Max(0f, itemVortexBodyRadiusMultiplier);
            }
        }

        return Mathf.Max(0.1f, fallbackRadius);
    }

    public bool EquipVortexItem(FishCore owner, ItemBase item, float duration, float fallbackRadius)
    {
        if (owner == null || !owner.isPlayer || owner.isDead || item == null || item.type != ItemType.Vortex || item.IsEquippedVortex || !item.gameObject.activeInHierarchy) return false;

        if (GetItemEffectPrefab(4) == null)
        {
            Debug.LogWarning("[FishManager] 请在 ItemEffs[4] 绑定漩涡特效；此次未消耗漩涡道具。");
            return false;
        }
        GameObject visual = SpawnFollowingItemEffect(owner, 4);
        if (visual == null) return false;
        if (!item.MarkAsEquippedVortex())
        {
            ReturnPooledEventVisual(visual);
            return false;
        }
        NotifyItemDespawned(item.gameObject);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localScale = GetSafeVortexScale(item.equippedVortexLocalScale);
        LeanPool.Despawn(item.gameObject);

        ItemVortexState state = new ItemVortexState();
        state.visual = visual;
        state.owner = owner;
        state.ownerLevel = owner.level;
        state.radius = GetItemVortexRadius(owner, fallbackRadius);
        state.expiresAt = Time.time + Mathf.Max(0.1f, duration);
        activeItemVortices.Add(state);
        return true;
    }

    private void ReturnEquippedVortex(ItemVortexState state)
    {
        if (state == null || state.visual == null) return;
        GameObject itemObj = state.visual;
        state.visual = null;
        ReturnPooledEventVisual(itemObj);
    }

    public void ReleaseEquippedVorticesForOwner(FishCore owner)
    {
        if (owner == null) return;

        // 在父鱼调用 LeanPool.Despawn 前回收其所有道具，防止 SetParent 在 OnDisable 内发生。
        for (int i = activeItemVortices.Count - 1; i >= 0; i--)
        {
            if (activeItemVortices[i].owner != owner) continue;
            ItemVortexState state = activeItemVortices[i];
            activeItemVortices.RemoveAt(i);
            ReturnEquippedVortex(state);
        }
    }

    public void TransferEquippedVorticesToUpgradedFish(FishCore oldFish, FishCore newFish)
    {
        if (oldFish == null || newFish == null) return;

        // 升级换整条玩家鱼时，继续使用同一个漩涡特效和原定时长。
        for (int i = 0; i < activeItemVortices.Count; i++)
        {
            ItemVortexState state = activeItemVortices[i];
            if (state.owner != oldFish || state.visual == null) continue;

            Quaternion localRotation = state.visual.transform.localRotation;
            Vector3 localScale = state.visual.transform.localScale;
            state.visual.transform.SetParent(newFish.transform, false);
            state.visual.transform.localPosition = Vector3.zero;
            state.visual.transform.localRotation = localRotation;
            state.visual.transform.localScale = localScale;

            FishVisuals newVisuals = newFish.GetComponent<FishVisuals>();
            Renderer newFishRenderer = newVisuals != null ? newVisuals.bodyRenderer : null;
            if (newFishRenderer != null)
            {
                Renderer[] renderers = state.visual.GetComponentsInChildren<Renderer>(true);
                for (int rendererIndex = 0; rendererIndex < renderers.Length; rendererIndex++)
                {
                    renderers[rendererIndex].sortingLayerID = newFishRenderer.sortingLayerID;
                    renderers[rendererIndex].sortingOrder = Mathf.Min(32767, newFishRenderer.sortingOrder + 1);
                }
            }

            state.owner = newFish;
            state.ownerLevel = newFish.level;
            state.radius = GetItemVortexRadius(newFish, state.radius);
        }
    }

    public void QueueEquippedVorticesForSafeDespawn(FishCore owner)
    {
        if (owner == null) return;

        // 只移除逻辑记录，绝不在 OnDisable 中回收或修改道具父节点。
        for (int i = activeItemVortices.Count - 1; i >= 0; i--)
        {
            ItemVortexState state = activeItemVortices[i];
            if (state.owner != owner) continue;
            activeItemVortices.RemoveAt(i);
            if (state.visual != null && !pendingEquippedVortexDespawn.Contains(state.visual))
                pendingEquippedVortexDespawn.Add(state.visual);
        }
    }

    private void TickItemVortices()
    {
        if (activeItemVortices.Count == 0) return;

        for (int i = allActiveFish.Count - 1; i >= 0; i--)
        {
            FishCore fish = allActiveFish[i];
            if (fish == null || !fish.gameObject.activeInHierarchy || fish.isDead)
                allActiveFish.RemoveAt(i);
        }

        for (int i = activeItemVortices.Count - 1; i >= 0; i--)
        {
            ItemVortexState state = activeItemVortices[i];
            if (state.visual == null || state.owner == null || state.owner.isDead || !state.owner.gameObject.activeInHierarchy || Time.time >= state.expiresAt)
            {
                activeItemVortices.RemoveAt(i);
                ReturnEquippedVortex(state);
                continue;
            }

            // 父子关系自动让漩涡跟随鱼移动，不通过逐帧修改漩涡世界坐标来“假跟随”。
            state.ownerLevel = state.owner.level;
            ItemBase equippedItem = state.visual.GetComponent<ItemBase>();
            float fallbackRadius = equippedItem != null ? equippedItem.vortexRadius : state.radius;
            state.radius = GetItemVortexRadius(state.owner, fallbackRadius);
            Vector2 center = state.owner.transform.position;
            float radiusSquared = state.radius * state.radius;

            for (int j = 0; j < allActiveFish.Count; j++)
            {
                FishCore fish = allActiveFish[j];
                if (fish == null || fish == state.owner || fish.isDead || !fish.gameObject.activeInHierarchy) continue;

                // 只吸附持有者当前规则下真正能吃的鱼，而不是简单比较等级：
                // 1) NPC/特殊鱼：玩家等级 >= 目标等级即可吸附；
                // 2) 其他玩家鱼：必须持有猎食令、等级高于目标，且目标不处于无敌状态；
                // 3) 漩涡禁食保护生效时，暂不吸附，避免吸到却无法吞噬。
                if (state.owner.IsVortexEatingBlocked() || fish.IsVortexEatingBlocked()) continue;

                bool canOwnerEat;
                if (fish.isPlayer)
                {
                    canOwnerEat = state.owner.canEatHigher && state.owner.level > fish.level && !fish.isInvincible;
                }
                else
                {
                    canOwnerEat = state.owner.level >= fish.level;
                }

                if (!canOwnerEat) continue;
                if (((Vector2)fish.transform.position - center).sqrMagnitude > radiusSquared) continue;

                // 道具漩涡不施加漩涡风暴的禁食保护；吸入的目标仍按普通吃鱼规则处理。
                fish.ApplyItemVortexPull(state.visual.transform, Mathf.Max(0.1f, state.expiresAt - Time.time));
            }
        }
    }

    public void HandlePlayerDeath(FishCore player)
    {
        if (player == null) return;
        int respawnLevel = Mathf.Max(1, Mathf.Clamp(player.level, 1, FishCore.MaxLevel) - Mathf.Max(0, playerDeathLevelLoss));
        Vector3 spawnPosition = player.transform.position;
        long playerId = player.playerId;
        string playerName = player.playerName;
        if (playerId > 0)
        {
            remotePlayerFish.Remove(playerId);
            pendingRemoteRespawns.Add(playerId);
        }
        else
        {
            if (localKeyboardFish == player) localKeyboardFish = null;
            localKeyboardRespawnPending = true;
        }
        int respawnTicket = ++nextRespawnTicket;
        respawnTickets[playerId] = respawnTicket;
        playerRespawnPositions[playerId] = ClampPosition(new Vector2(spawnPosition.x, spawnPosition.y));
        player.PrepareUpgradeEffectForDespawn();
        LeanPool.Despawn(player.gameObject);
        StartCoroutine(RespawnPlayerAfterDelay(playerId, playerName, spawnPosition, respawnLevel, respawnTicket));
    }

    private System.Collections.IEnumerator RespawnPlayerAfterDelay(long playerId, string playerName, Vector3 spawnPosition, int respawnLevel, int respawnTicket)
    {
        yield return new WaitForSeconds(Mathf.Max(0f, playerRespawnDelay));
        int currentTicket;
        if (!respawnTickets.TryGetValue(playerId, out currentTicket) || currentTicket != respawnTicket) yield break;
        respawnTickets.Remove(playerId);
        playerRespawnPositions.Remove(playerId);
        if (playerId > 0 && !pendingRemoteRespawns.Remove(playerId)) yield break;
        if (playerId == 0L && !localKeyboardRespawnPending) yield break;
        int prefabIndex = Mathf.Clamp(respawnLevel, 1, FishCore.MaxLevel) - 1;
        if (PlayerFish == null || PlayerFish.Length == 0 || prefabIndex < 0 || prefabIndex >= PlayerFish.Length || PlayerFish[prefabIndex] == null)
        {
            if (playerId == 0L) localKeyboardRespawnPending = false;
            Debug.LogError("复活失败：未配置对应等级的 PlayerFish，等级=" + respawnLevel);
            UpdateParticipationState();
            yield break;
        }
        Vector2 position = ClampPosition(new Vector2(spawnPosition.x, spawnPosition.y));
        SpawnFish(PlayerFish[prefabIndex], position, respawnLevel, true, playerId, playerName);
        if (playerId == 0L) localKeyboardRespawnPending = false;
    }

    /// <summary>
    /// 升级时生成对应等级的完整玩家鱼，并回收旧对象，确保场景里只存在一条玩家鱼。
    /// 新对象仍由 SpawnFish 放在 entityRoot 下，玩家ID、昵称、位置和经验规则保持一致。
    /// </summary>
    public FishCore ReplacePlayerFishForLevelUp(FishCore oldFish, int newLevel)
    {
        if (oldFish == null || !oldFish.isPlayer || oldFish.isDead) return null;
        if (PlayerFish == null || PlayerFish.Length == 0) return null;

        newLevel = Mathf.Clamp(newLevel, 1, FishCore.MaxLevel);
        int prefabIndex = newLevel - 1;
        GameObject levelPrefab = prefabIndex < PlayerFish.Length ? PlayerFish[prefabIndex] : null;
        if (levelPrefab == null)
        {
            Debug.LogError("升级失败：PlayerFish[" + prefabIndex + "] 未配置。");
            return null;
        }

        Vector3 oldPosition = oldFish.transform.position;
        long oldPlayerId = oldFish.playerId;
        string oldPlayerName = oldFish.playerName;
        float oldSpeedMultiplier = oldFish.speedMultiplier;
        float oldBoostMultiplier = oldFish.boostMultiplier;
        bool oldBoosting = oldFish.isBoosting;
        FishCore newFish = SpawnFish( levelPrefab, new Vector2(oldPosition.x, oldPosition.y), newLevel, true, oldPlayerId, oldPlayerName, false);

        if (newFish == null) return null;

        // 升级经验已在 FishCore 中清零；继承常规移动/Buff参数和玩家身份。
        newFish.score = 0;
        newFish.currentGrowth = 0;
        newFish.speedMultiplier = oldSpeedMultiplier;
        newFish.SetBoostMultiplier(oldBoostMultiplier);
        newFish.SetBoosting(oldBoosting);
        newFish.UpdateVisuals();
        TransferEquippedVorticesToUpgradedFish(oldFish, newFish);

        // SpawnFish 已将远程玩家字典更新到新对象；本地键盘鱼引用也会在 SpawnFish 中更新。
        // 从活动列表中移除旧对象，再回收到对象池，不调用 Die，避免触发复活流程。
        NotifyFishDespawned(oldFish);
        oldFish.isDead = true;
        oldFish.PrepareUpgradeEffectForDespawn();
        LeanPool.Despawn(oldFish.gameObject);

        return newFish;
    }

    public void QueueUpgradeEffectForSafeDespawn(GameObject effect)
    {
        if (effect == null || pendingUpgradeEffectDespawn.Contains(effect)) return;
        pendingUpgradeEffectDespawn.Add(effect);
    }

    public GameObject SpawnUpgradeEffect(Transform fishRoot)
    {
        if (fishRoot == null || UpgradeEff == null) return null;

        // 升级特效作为玩家鱼的子物体生成：鱼移动、转向或被漩涡吸附时自动跟随。
        GameObject effect = LeanPool.Spawn(UpgradeEff, fishRoot);
        if (effect == null) return null;

        effect.transform.localPosition = upgradeEffectLocalOffset;
        effect.transform.localScale = Vector3.one;

        if (upgradeEffectInFront)
        {
            FishVisuals fishVisuals = fishRoot.GetComponent<FishVisuals>();
            Renderer fishRenderer = fishVisuals != null ? fishVisuals.bodyRenderer : null;
            if (fishRenderer != null)
            {
                Renderer[] effectRenderers = effect.GetComponentsInChildren<Renderer>(true);
                for (int i = 0; i < effectRenderers.Length; i++)
                {
                    effectRenderers[i].sortingLayerID = fishRenderer.sortingLayerID;
                    effectRenderers[i].sortingOrder = Mathf.Clamp(fishRenderer.sortingOrder + 1, -32768, 32767);
                }
            }
        }

        ParticleSystem[] particleSystems = effect.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            ParticleSystem.MainModule main = particleSystems[i].main;
            main.stopAction = ParticleSystemStopAction.None;
            particleSystems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            particleSystems[i].Play(false);
        }

        return effect;
    }

    public void SpawnBeEatenEffect(Vector3 pos)
    {
        if (BeEatenEff == null) return;
        GameObject effObj = LeanPool.Spawn(BeEatenEff, entityRoot);
        effObj.transform.position = new Vector3(pos.x, pos.y, ActiveFishPlaneZ);
        LeanPool.Despawn(effObj, Mathf.Max(0f, eatenEffectDuration));
    }

    private Rect GetCentralSpawnRect(float centerRatio)
    {
        float ratio = Mathf.Clamp(centerRatio, 0.1f, 1f);
        float width = Mathf.Max(0.001f, maxBounds.x - minBounds.x);
        float height = Mathf.Max(0.001f, maxBounds.y - minBounds.y);
        Vector2 center = (minBounds + maxBounds) * 0.5f;
        Vector2 size = new Vector2(width * ratio, height * ratio);
        return new Rect(center - size * 0.5f, size);
    }

    private Vector2 GetRandomCentralSpawnPosition(float centerRatio)
    {
        Rect area = GetCentralSpawnRect(centerRatio);
        return new Vector2(Random.Range(area.xMin, area.xMax), Random.Range(area.yMin, area.yMax));
    }

    private bool IsItemSpawnPositionAwayFromPlayers(Vector2 position)
    {
        float spacing = Mathf.Max(0.1f, itemPlayerSpawnSpacing);
        float squared = spacing * spacing;
        float entrySpacing = Mathf.Max(spacing, Mathf.Max(0.1f, itemPlayerEntrySpacing));
        float entrySquared = entrySpacing * entrySpacing;
        if ((position - (minBounds + maxBounds) * 0.5f).sqrMagnitude < entrySquared) return false;
        foreach (Vector2 spawn in playerRespawnPositions.Values)
            if ((position - spawn).sqrMagnitude < entrySquared) return false;
        for (int i = 0; i < allActiveFish.Count; i++)
        {
            FishCore fish = allActiveFish[i];
            if (fish == null || !fish.isPlayer || fish.isDead || !fish.gameObject.activeInHierarchy) continue;
            if ((position - (Vector2)fish.transform.position).sqrMagnitude < squared) return false;
            FishVisuals visuals = fish.GetComponent<FishVisuals>();
            Bounds bounds;
            if (visuals == null || !visuals.TryGetBodyBounds(out bounds)) continue;
            Vector2 closest = new Vector2(Mathf.Clamp(position.x, bounds.min.x, bounds.max.x), Mathf.Clamp(position.y, bounds.min.y, bounds.max.y));
            if ((position - closest).sqrMagnitude < squared) return false;
        }
        return true;
    }

    private bool IsItemSpawnPositionFree(Vector2 position)
    {
        if (!IsItemSpawnPositionAwayFromPlayers(position)) return false;
        float minimum = Mathf.Max(0.05f, itemMinSpacing);
        float minimumSquared = minimum * minimum;

        for (int i = 0; i < activeItems.Count; i++)
        {
            GameObject itemObj = activeItems[i];
            if (itemObj == null || !itemObj.activeInHierarchy) continue;
            if (((Vector2)itemObj.transform.position - position).sqrMagnitude < minimumSquared) return false;
        }

        float vortexSquared = itemVortexSpacing * itemVortexSpacing;
        if (vortexSquared > 0f)
        {
            for (int i = 0; i < vortices.Count; i++)
            {
                VortexState vortex = vortices[i];
                if (vortex.visual == null || Time.time >= vortex.expiresAt) continue;
                if ((vortex.position - position).sqrMagnitude < vortexSquared) return false;
            }
        }
        return true;
    }

    private bool TryFindItemSpawnPosition(out Vector2 result)
    {
        int attempts = Mathf.Max(1, itemPlacementAttempts);
        for (int i = 0; i < attempts; i++)
        {
            Vector2 position = GetRandomCentralSpawnPosition(itemSpawnCenterRatio);
            if (!IsItemSpawnPositionFree(position)) continue;
            result = position;
            return true;
        }

        // 区域不足以放下更多道具时选择暂缓补充，而不是把道具生成在同一坐标。
        result = Vector2.zero;
        return false;
    }

    private bool TryFindVortexSpawnPosition(out Vector2 result)
    {
        // 事件漩涡属于全屏特殊事件：使用完整相机活动边界，道具的位置和间距不参与判断。
        float minVortexSquared = Mathf.Max(0f, vortexMinSpacing) * Mathf.Max(0f, vortexMinSpacing);
        int attempts = Mathf.Max(1, vortexPlacementAttempts);

        for (int i = 0; i < attempts; i++)
        {
            Vector2 position = GetRandomPosition();
            bool overlapsVortex = false;

            // 只检查其他事件漩涡之间的间距；普通道具不会限制事件漩涡生成。
            if (minVortexSquared > 0f)
            {
                for (int j = 0; j < vortices.Count; j++)
                {
                    if (vortices[j].visual == null || Time.time >= vortices[j].expiresAt) continue;
                    if ((vortices[j].position - position).sqrMagnitude < minVortexSquared)
                    {
                        overlapsVortex = true;
                        break;
                    }
                }
            }

            if (overlapsVortex) continue;
            result = ClampPosition(position);
            return true;
        }

        // 全屏范围内仍找不到足够间距时，允许事件漩涡彼此重叠，避免事件空跑。
        result = ClampPosition(GetRandomPosition());
        Debug.LogWarning("[FishManager] 全屏范围内没有满足漩涡之间最小距离的位置，已允许事件漩涡重叠；普通道具位置不参与生成判定。");
        return true;
    }

    private ItemType GetItemTypeByIndex(int index)
    {
        switch (index)
        {
            case 0: return ItemType.SpikeShield;
            case 1: return ItemType.HuntingOrder;
            case 2: return ItemType.SlowTime;
            case 3: return ItemType.Invisibility;
            default: return ItemType.Vortex;
        }
    }

    public void SpawnItem(int itemType, Vector2 pos)
    {
        if (!HasGameplayParticipants) return;
        NormalizeLegacyItemSlots();
        if (itemType < 0 || itemType >= Items.Length || Items[itemType] == null) return;
        if (activeItems.Count >= GetDynamicMaxItemCount()) return;

        ItemType desiredType = GetItemTypeByIndex(itemType);
        for (int i = 0; i < activeItems.Count; i++)
        {
            if (activeItems[i] == null || !activeItems[i].activeInHierarchy) continue;
            ItemBase otherItem = activeItems[i].GetComponent<ItemBase>();
            if (otherItem != null && otherItem.type == desiredType) return;
        }

        Rect area = GetCentralSpawnRect(itemSpawnCenterRatio);
        Vector2 position = new Vector2(Mathf.Clamp(pos.x, area.xMin, area.xMax), Mathf.Clamp(pos.y, area.yMin, area.yMax));

        if (!IsItemSpawnPositionFree(position) && !TryFindItemSpawnPosition(out position)) return;

        GameObject itemObj = LeanPool.Spawn(Items[itemType], entityRoot);
        itemObj.transform.position = new Vector3(position.x, position.y, ActiveFishPlaneZ);

        ItemBase itemBase = itemObj.GetComponent<ItemBase>();
        if (itemBase == null)
        {
            Debug.LogWarning("生成的道具预制体没有 ItemBase：" + Items[itemType].name);
            LeanPool.Despawn(itemObj);
            return;
        }

        itemBase.PrepareForWorldSpawn();
        itemBase.type = desiredType;
        if (runtimeConfig != null) runtimeConfig.RegisterInstance(itemObj, "Items[" + itemType + "]");
        activeItems.Remove(itemObj);
        activeItems.Add(itemObj);
    }

    private void ScheduleNextSpecialEvent()
    {
        float minimum = Mathf.Max(1f, Mathf.Min(specialEventIntervalMin, specialEventIntervalMax));
        float maximum = Mathf.Max(minimum, Mathf.Max(specialEventIntervalMin, specialEventIntervalMax));
        nextEventTime = Time.time + Random.Range(minimum, maximum);
    }

    private void TickSpecialEvents()
    {
        if (!HasGameplayParticipants) return;
        if (activeEventType == 0)
        {
            if (Time.time >= nextEventTime) BeginNextSpecialEvent();
            return;
        }

        if (Time.time >= activeEventEndTime)
        {
            EndSpecialEvent();
            return;
        }

        if (activeEventType == 1) TickMadnessDarkness();
    }

    private void BeginNextSpecialEvent()
    {
        if (!HasGameplayParticipants) return;
        // 固定按1疯狂海域 -> 2极光祝福 -> 3漩涡风暴轮换，不再随机抽事件。
        activeEventType = Mathf.Clamp(nextSpecialEventType, 1, 3);
        nextSpecialEventType = activeEventType == 3 ? 1 : activeEventType + 1;
        hasStartedSpecialEvent = true;
        if (activeEventType == 1)
        {
            activeEventEndTime = Time.time + Mathf.Max(1f, madnessEventDuration);
            nextNpcPopulationCheck = Time.time;
            nextDarknessTime = Time.time + Random.Range(Mathf.Min(darknessFirstDelayMin, darknessFirstDelayMax), Mathf.Max(darknessFirstDelayMin, darknessFirstDelayMax));
            darknessEndTime = 0f;
        }
        else if (activeEventType == 2)
        {
            activeEventEndTime = Time.time + Mathf.Max(1f, auroraEventDuration);
            StartAuroraVisual();
            RefreshNpcPopulation(true);
        }
        else
        {
            activeEventEndTime = Time.time + Mathf.Max(1f, vortexStormDuration);
            int maxCount = Mathf.Max(1, maxActiveVortices);
            int count = Mathf.Clamp(initialVortexCount, 1, maxCount);
            int spawnedCount = 0;
            Debug.Log("[FishManager] 漩涡风暴开始：Prefab=" + (GetItemEffectPrefab(4) != null ? GetItemEffectPrefab(4).name : "ItemEffs[4] 未配置") + "，初始数量=" + count + "，最大数量=" + maxCount + "，生成范围=全屏，事件漩涡最小间距=" + vortexMinSpacing.ToString("F2") + "，普通道具间距不参与判定");
            for (int i = 0; i < count; i++)
                if (SpawnVortexEvent()) spawnedCount++;
            if (spawnedCount == 0)
                Debug.LogError("[FishManager] 漩涡风暴已触发，但没有成功生成任何漩涡。请检查前面的Spawn日志、EntityRoot和Prefab组件。");
            ScheduleNextVortex();
        }

        Debug.Log("触发轮换事件：" + GetEventName(activeEventType) + "，下一事件：" + GetEventName(nextSpecialEventType) + "，当前普通NPC：" + activeNpcFish.Count + "，可吃普通NPC补鱼目标：" + GetEdibleNpcTargetCount() + (activeEventType == 1 ? "，NPC速度倍率：" + madnessSpeedMultiplier.ToString("F1") : ""));
    }

    private void EndSpecialEvent()
    {
        if (activeEventType == 3)
        {
            for (int i = vortices.Count - 1; i >= 0; i--)
            {
                DespawnVortexEvent(vortices[i]);
                vortices.RemoveAt(i);
            }
        }

        StopMadnessDarkness();
        StopAuroraVisual();

        bool wasMadness = activeEventType == 1;
        activeEventType = 0;
        activeEventEndTime = 0f;
        if (wasMadness && HasGameplayParticipants) RefreshNpcPopulation(true);
        ScheduleNextSpecialEvent();
    }

    private void TickMadnessDarkness()
    {
        if (!darknessEnabled) { StopMadnessDarkness(); return; }
        RefreshDarknessAppearance();
        if (darknessEffectInstance != null && Time.time >= darknessEndTime)
            StopMadnessDarkness();

        if (darknessEffectInstance == null && Time.time >= nextDarknessTime)
        {
            StartMadnessDarkness();
            darknessEndTime = Time.time + Mathf.Max(0.1f, darknessFlashDuration);
            float minimum = Mathf.Max(0.1f, Mathf.Min(darknessFlashIntervalMin, darknessFlashIntervalMax));
            float maximum = Mathf.Max(minimum, Mathf.Max(darknessFlashIntervalMin, darknessFlashIntervalMax));
            nextDarknessTime = darknessEndTime + Random.Range(minimum, maximum);
        }
    }

    private GameObject CreateDarknessFallbackPrefab()
    {
        if (generatedOverlayPrefab != null) return generatedOverlayPrefab;

        generatedOverlayTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        Color[] colors = { Color.white, Color.white, Color.white, Color.white };
        generatedOverlayTexture.SetPixels(colors);
        generatedOverlayTexture.Apply();
        generatedOverlaySprite = Sprite.Create(generatedOverlayTexture, new Rect(0f, 0f, 2f, 2f), new Vector2(0.5f, 0.5f), 1f);

        generatedOverlayPrefab = new GameObject("MadnessDarkness_RuntimePrefab");
        generatedOverlayPrefab.transform.position = new Vector3(99999f, 99999f, 99999f);
        SpriteRenderer renderer = generatedOverlayPrefab.AddComponent<SpriteRenderer>();
        renderer.sprite = generatedOverlaySprite;
        renderer.sortingOrder = darknessSortingOrder;
        generatedOverlayPrefab.SetActive(false);
        return generatedOverlayPrefab;
    }

    private void StartMadnessDarkness()
    {
        GameObject prefab = darknessOverlayPrefab != null ? darknessOverlayPrefab : CreateDarknessFallbackPrefab();
        darknessEffectInstance = LeanPool.Spawn(prefab, entityRoot);
        if (darknessEffectInstance == null) return;

        darknessEffectInstance.SetActive(true);
        darknessEffectInstance.transform.position = new Vector3( (minBounds.x + maxBounds.x) * 0.5f, (minBounds.y + maxBounds.y) * 0.5f, ActiveFishPlaneZ - 0.05f);
        darknessEffectInstance.transform.localScale = new Vector3(Mathf.Max(0.1f, maxBounds.x - minBounds.x) * darknessCoverage, Mathf.Max(0.1f, maxBounds.y - minBounds.y) * darknessCoverage, 1f);
        // 黑暗遮罩挂在 EntityRoot 下后，使用指定局部 Z 层级覆盖全屏。
        Vector3 darknessLocalPosition = darknessEffectInstance.transform.localPosition;
        darknessLocalPosition.z = darknessLocalZ;
        darknessEffectInstance.transform.localPosition = darknessLocalPosition;

        darknessRenderer = darknessEffectInstance.GetComponentInChildren<SpriteRenderer>();
        RefreshDarknessAppearance();
        RestartPooledParticles(darknessEffectInstance);
    }

    public void RefreshDarknessAppearance()
    {
        if (!darknessEnabled) { StopMadnessDarkness(); return; }
        if (darknessRenderer == null || darknessEffectInstance == null) return;
        Color color = darknessColor;
        color.a = Mathf.Clamp01(darknessOpacity) * Mathf.Clamp01(color.a);
        darknessRenderer.color = color;
        darknessRenderer.sortingOrder = darknessSortingOrder;
        Vector3 worldPosition = darknessEffectInstance.transform.position;
        worldPosition.x = (minBounds.x + maxBounds.x) * 0.5f;
        worldPosition.y = (minBounds.y + maxBounds.y) * 0.5f;
        darknessEffectInstance.transform.position = worldPosition;
        Vector3 position = darknessEffectInstance.transform.localPosition;
        position.z = darknessLocalZ;
        darknessEffectInstance.transform.localPosition = position;
        darknessEffectInstance.transform.localScale = new Vector3(Mathf.Max(0.1f, maxBounds.x - minBounds.x) * Mathf.Max(1f, darknessCoverage), Mathf.Max(0.1f, maxBounds.y - minBounds.y) * Mathf.Max(1f, darknessCoverage), 1f);
    }

    private void StopMadnessDarkness()
    {
        if (darknessEffectInstance != null)
        {
            ReturnPooledEventVisual(darknessEffectInstance);
            darknessEffectInstance = null;
        }
        darknessRenderer = null;
    }

    private void StartAuroraVisual()
    {
        if (auroraSceneEffect == null)
        {
            Debug.LogWarning("极光祝福：请绑定场景Hierarchy中的极光特效物体。");
            return;
        }
        if (!auroraSceneEffect.scene.IsValid())
        {
            Debug.LogWarning("极光祝福只支持场景物体，请勿绑定Project中的预制体资源。");
            return;
        }
        auroraSceneEffect.SetActive(true);
    }

    private void StopAuroraVisual()
    {
        if (auroraSceneEffect != null && auroraSceneEffect.scene.IsValid()) auroraSceneEffect.SetActive(false);
    }

    private void RestartPooledParticles(GameObject visual)
    {
        if (visual == null) return;
        ParticleSystem[] systems = visual.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            ParticleSystem.MainModule main = systems[i].main;
            main.stopAction = ParticleSystemStopAction.None;
            systems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            systems[i].Play(false);
        }
    }

    private void ReturnPooledEventVisual(GameObject visual)
    {
        if (visual == null) return;
        ParticleSystem[] systems = visual.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
            systems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        LeanPool.Despawn(visual);
    }

    private GameObject GetVortexPrefabSource()
    {
        return GetItemEffectPrefab(4);
    }

    private void EnsureVortexEventRenderersEnabled(GameObject visual)
    {
        if (visual == null) return;

        // 漩涡特效沿用Prefab本身配置的GameObject Layer、Sorting Layer和Order in Layer。
        // 这里只确保可见节点及Renderer处于启用状态，不强制修改渲染层级。
        Renderer[] renderers = visual.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] == null) continue;

            Transform current = renderers[i].transform;
            while (current != null)
            {
                if (!current.gameObject.activeSelf) current.gameObject.SetActive(true);
                if (current == visual.transform) break;
                current = current.parent;
            }

            renderers[i].enabled = true;
        }

        if (renderers.Length == 0)
            Debug.LogWarning("[FishManager] 漩涡Prefab中没有找到Renderer，可能没有可见的Sprite/粒子渲染器：" + visual.name);
    }

    private void ScheduleNextVortex()
    {
        float minimum = Mathf.Max(0.5f, Mathf.Min(vortexSpawnIntervalMin, vortexSpawnIntervalMax));
        float maximum = Mathf.Max(minimum, Mathf.Max(vortexSpawnIntervalMin, vortexSpawnIntervalMax));
        float delay = Random.Range(minimum, maximum);
        // 不允许随机间隔超过事件剩余时间太多，避免前一个漩涡消失后直到事件结束都不再补充。
        if (activeEventType == 3 && activeEventEndTime > Time.time + 1f)
            delay = Mathf.Min(delay, Mathf.Max(0.5f, activeEventEndTime - Time.time - 1f));
        nextVortexSpawnTime = Time.time + delay;
    }

    private bool SpawnVortexEvent()
    {
        if (!HasGameplayParticipants) return false;
        int maxCount = Mathf.Max(1, maxActiveVortices);
        if (vortices.Count >= maxCount)
        {
            Debug.LogWarning("[FishManager] 漩涡生成跳过：已达到maxActiveVortices=" + maxCount);
            return false;
        }

        Vector2 position;
        if (!TryFindVortexSpawnPosition(out position))
        {
            // 保护性兜底：即使场上道具很多、无法满足间距，也不能让整个事件空白。
            position = ClampPosition((minBounds + maxBounds) * 0.5f);
            Debug.LogWarning("[FishManager] 无法找到满足间距的漩涡位置，改在屏幕中心生成。");
        }

        GameObject prefab = GetVortexPrefabSource();
        if (prefab == null)
        {
            Debug.LogError("[FishManager] ItemEffs[4] 未配置，无法生成漩涡。");
            return false;
        }

        GameObject visual = LeanPool.Spawn(prefab, entityRoot);
        if (visual == null)
        {
            Debug.LogError("[FishManager] LeanPool.Spawn返回空对象，Prefab=" + prefab.name + "。请确认该对象是有效Prefab且LeanPool可正常使用。");
            return false;
        }

        VortexState state = new VortexState();
        state.id = nextVortexId++;
        if (nextVortexId == int.MaxValue) nextVortexId = 1;
        state.position = position;
        state.direction = Random.insideUnitCircle.normalized;
        if (state.direction.sqrMagnitude < 0.01f) state.direction = Vector2.right;
        float minLifetime = Mathf.Max(0.5f, Mathf.Min(vortexLifetimeMin, vortexLifetimeMax));
        float maxLifetime = Mathf.Max(minLifetime, Mathf.Max(vortexLifetimeMin, vortexLifetimeMax));
        state.expiresAt = Time.time + Random.Range(minLifetime, maxLifetime);
        state.nextTurnTime = Time.time + Random.Range( Mathf.Max(0.2f, Mathf.Min(vortexTurnIntervalMin, vortexTurnIntervalMax)), Mathf.Max(0.2f, Mathf.Max(vortexTurnIntervalMin, vortexTurnIntervalMax)));
        state.visual = visual;

        visual.SetActive(true);
        visual.transform.position = new Vector3(position.x, position.y, ActiveFishPlaneZ);
        visual.transform.rotation = prefab.transform.rotation;
        Vector3 prefabScale = GetSafeVortexScale(prefab.transform.localScale);
        visual.transform.localScale = prefabScale * Mathf.Max(0.1f, vortexEventScaleMultiplier);

        // 漩涡事件不参与道具拾取；即使复用道具Prefab也关闭其所有碰撞体。
        Collider[] colliders = visual.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++)
            if (colliders[i] != null) colliders[i].enabled = false;

        EnsureVortexEventRenderersEnabled(visual);

        // 每个粒子系统都重新启动，并禁止StopAction自动销毁对象池实例。
        ParticleSystem[] particleSystems = visual.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
        {
            if (particleSystems[i] == null) continue;
            ParticleSystem.MainModule main = particleSystems[i].main;
            main.stopAction = ParticleSystemStopAction.None;
            particleSystems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
            particleSystems[i].Play(false);
        }

        if (visual.GetComponentInChildren<ItemBase>(true) != null)
            Debug.LogWarning("[FishManager] 漩涡事件复用了带ItemBase的道具Prefab；碰撞已关闭。如果视觉正常可忽略此提示。");

        vortices.Add(state);
        Debug.Log("[FishManager] 漩涡生成成功：实例=" + visual.name + "，位置=" + position.ToString() + "，渲染器=" + visual.GetComponentsInChildren<Renderer>(true).Length + "，粒子系统=" + particleSystems.Length + "，缩放=" + visual.transform.localScale.ToString() + "，剩余时间=" + (state.expiresAt - Time.time).ToString("F1") + "秒");
        return true;
    }

    private void DespawnVortexEvent(VortexState state)
    {
        if (state == null || state.visual == null) return;

        GameObject visual = state.visual;
        state.visual = null;
        ParticleSystem[] particleSystems = visual.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < particleSystems.Length; i++)
            particleSystems[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);

        LeanPool.Despawn(visual);
    }

    private void TickVortexEvents()
    {
        int maxCount = Mathf.Max(1, maxActiveVortices);
        for (int i = vortices.Count - 1; i >= 0; i--)
        {
            VortexState state = vortices[i];
            if (state.visual == null || Time.time >= state.expiresAt || i >= maxCount)
            {
                DespawnVortexEvent(state);
                vortices.RemoveAt(i);
                continue;
            }

            if (Time.time >= state.nextTurnTime)
            {
                float angle = Random.Range(-vortexTurnAngle, vortexTurnAngle) * Mathf.Deg2Rad;
                float sine = Mathf.Sin(angle);
                float cosine = Mathf.Cos(angle);
                state.direction = new Vector2(state.direction.x * cosine - state.direction.y * sine, state.direction.x * sine + state.direction.y * cosine).normalized;
                state.nextTurnTime = Time.time + Random.Range( Mathf.Max(0.2f, Mathf.Min(vortexTurnIntervalMin, vortexTurnIntervalMax)), Mathf.Max(0.2f, Mathf.Max(vortexTurnIntervalMin, vortexTurnIntervalMax)));
            }

            Vector2 next = state.position + state.direction * Mathf.Max(0f, vortexMoveSpeed) * Time.fixedDeltaTime;
            bool hitLeft = next.x < minBounds.x;
            bool hitRight = next.x > maxBounds.x;
            bool hitBottom = next.y < minBounds.y;
            bool hitTop = next.y > maxBounds.y;

            if (hitLeft || hitRight) state.direction.x *= -1f;
            if (hitBottom || hitTop) state.direction.y *= -1f;

            state.position = ClampPosition(next);
            state.visual.transform.position = new Vector3(state.position.x, state.position.y, ActiveFishPlaneZ);
        }
    }

    public bool TryGetVortexPosition(int vortexId, out Vector2 center)
    {
        center = Vector2.zero;
        if (vortexId <= 0) return false;

        for (int i = 0; i < vortices.Count; i++)
        {
            VortexState state = vortices[i];
            if (state.id != vortexId || state.visual == null || Time.time >= state.expiresAt) continue;
            center = state.position;
            return true;
        }

        return false;
    }

    public bool TryGetVortexCaptureTarget(FishCore fish, Vector2 fishPosition, out int vortexId, out Vector2 center)
    {
        vortexId = -1;
        center = Vector2.zero;
        if (fish == null || fish.isDead || vortices.Count == 0) return false;
        if (fish.isPlayer && !vortexAffectsPlayers) return false;
        if (!fish.isPlayer && fish.specialFishType < 0 && !vortexAffectsNpc) return false;
        if (!fish.isPlayer && fish.specialFishType >= 0 && !vortexAffectsSpecialFish) return false;

        float radius = Mathf.Max(0.1f, vortexAttractionRadius);
        float closestDistance = radius * radius;

        for (int i = 0; i < vortices.Count; i++)
        {
            VortexState state = vortices[i];
            if (state.visual == null || Time.time >= state.expiresAt) continue;
            float sqrDistance = (state.position - fishPosition).sqrMagnitude;
            if (sqrDistance > closestDistance) continue;
            closestDistance = sqrDistance;
            vortexId = state.id;
            center = state.position;
        }
        return vortexId > 0;
    }

    // 保留原接口，防止你工程中其他脚本使用时找不到这个方法。
    public bool TryGetVortexInfluence(FishCore fish, Vector2 fishPosition, out Vector2 vortexCenter)
    {
        int vortexId;
        return TryGetVortexCaptureTarget(fish, fishPosition, out vortexId, out vortexCenter);
    }

    // 运行时调参面板由FishManagerRuntimeConfig独立组件绘制和保存；这里仅提供状态/动作接口。
    public string GetRuntimeStatusText()
    {
        if (!HasGameplayParticipants) return "沉浸展示中 | NPC：" + activeNpcFish.Count + " | 无特殊鱼、道具和事件";
        int remaining = Mathf.CeilToInt(Mathf.Max(0f, (activeEventType == 0 ? nextEventTime : activeEventEndTime) - Time.time));
        return "当前：" + GetEventName(activeEventType) + " | 下一次：" + GetEventName(nextSpecialEventType) + " | 倒计时：" + remaining + "秒 | NPC：" + activeNpcFish.Count + " | 非玩家速度：x" + NonPlayerEventSpeedMultiplier.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
    }

    public void RequestRuntimeNextEvent()
    {
        if (!HasGameplayParticipants) return;
        if (activeEventType != 0) EndSpecialEvent();
        nextEventTime = Time.time;
    }

    private bool HaveNpcSchoolSettingsChanged()
    {
        return cachedNpcSchoolSettingsHash != GetNpcSchoolSettingsHash();
    }

    private void NormalizeLevelThresholds(bool syncRuntime = true)
    {
        int[] defaults = { 10, 45, 100, 175, 275, 400, 700, 1000, 1400 };
        if (levelThresholds == null || levelThresholds.Length != defaults.Length)
        {
            int offset = levelThresholds != null && (levelThresholds.Length == 9 || levelThresholds.Length == 10) && levelThresholds[0] == 0 ? 1 : 0;
            if (levelThresholds != null) System.Array.Copy(levelThresholds, offset, defaults, 0, Mathf.Min(levelThresholds.Length - offset, defaults.Length));
            levelThresholds = defaults;
        }
        for (int i = 0; i < levelThresholds.Length; i++) levelThresholds[i] = Mathf.Max(1, levelThresholds[i]);
        if (syncRuntime) System.Array.Copy(levelThresholds, FishCore.LevelThresholds, Mathf.Min(levelThresholds.Length, FishCore.LevelThresholds.Length));
    }

    public void NotifyRuntimeConfigApplied()
    {
        NormalizeLevelThresholds();
        npcSchoolsDirty = npcSchoolsDirty || HaveNpcSchoolSettingsChanged();
        playerDeathLevelLoss = Mathf.Max(0, playerDeathLevelLoss);
        npcFishScale = Mathf.Clamp(npcFishScale, 0f, 5f);
        playerFishScale = Mathf.Clamp(playerFishScale, 0f, 5f);
        lightningFishScale = Mathf.Clamp(lightningFishScale, 0f, 5f);
        giantFishScale = Mathf.Clamp(giantFishScale, 0f, 5f);
        sharkFishScale = Mathf.Clamp(sharkFishScale, 0f, 5f);
        ApplyFishSizesToActiveFish();
        if (runtimeConfig != null) runtimeConfig.ApplyToRegisteredInstances();
        for (int i = 0; i < allActiveFish.Count; i++)
        {
            FishCore fish = allActiveFish[i];
            if (fish == null || !fish.gameObject.activeInHierarchy || fish.isDead) continue;
            fish.SetBoostMultiplier(localBoostMultiplier);
            if (!fish.isPlayer && fish.specialFishType == LightningFishType) fish.speedMultiplier = Mathf.Max(0f, lightningFishSpeedMultiplier);
            if (!fish.isPlayer && fish.specialFishType == SharkFishType) fish.speedMultiplier = Mathf.Max(1f, sharkSpeedMultiplier);
            fish.RefreshRuntimePresentation();
        }
        if (mainCamera != null) CalculateScreenBounds();
        RefreshDarknessAppearance();
        nextNpcPopulationCheck = Mathf.Min(nextNpcPopulationCheck, Time.time + 0.1f);
        nextItemSpawnTime = Mathf.Min(nextItemSpawnTime, Time.time + 0.1f);
        if (!hasStartedSpecialEvent) nextSpecialEventType = Mathf.Clamp(firstSpecialEventType, 1, 3);
    }

    public static bool IsFishSizeParameter(string fieldName)
    {
        return fieldName == nameof(npcFishScale) || fieldName == nameof(playerFishScale) || fieldName == nameof(lightningFishScale) || fieldName == nameof(giantFishScale) || fieldName == nameof(sharkFishScale);
    }

    /// <summary>
    /// 尺寸倍率 = 类型倍率 × (1 + levelSizeGrowth) ^ 等级。
    /// </summary>
    public float GetFishSizeScale(FishCore fish)
    {

        if (fish == null) return 1f;
        //
        // if (fish.isPlayer) return Mathf.Clamp(playerFishScale, 0f, 2f);
        // if (fish.specialFishType == LightningFishType) return Mathf.Clamp(lightningFishScale, 0f, 2f);
        // if (fish.specialFishType == GiantFishType) return Mathf.Clamp(giantFishScale, 0f, 2f);
        // if (fish.specialFishType == SharkFishType) return Mathf.Clamp(sharkFishScale, 0f, 2f);
        //
        // return Mathf.Clamp(npcFishScale, 0f, 2f);

        int level = Mathf.Clamp(fish.level, 1, FishCore.MaxLevel);
        int exponent = fish.isPlayer ? level : level - 1; //玩家鱼比其他鱼体型大一级
        float growth = Mathf.Pow(1f + Mathf.Max(0f, levelSizeGrowth), exponent);//等级成长倍率 = (1 + levelSizeGrowth) ^ 等级

        float fishScale;

        switch (fish.specialFishType)
        {
            case LightningFishType: fishScale = lightningFishScale; break;
            case GiantFishType: fishScale = giantFishScale; break;
            //case SharkFishType: fishScale = sharkFishScale; break;
            case SharkFishType: fishScale = sharkFishScale * Mathf.Max(0f, sharkExtraScale); break;
            default: fishScale = (fish.isPlayer ? playerFishScale : npcFishScale); break;
        }

        return Mathf.Clamp(fishScale * growth, 0f, 5f);
    }

    public void SetFishSizeParameter(string fieldName, float value)
    {
        float scale = Mathf.Clamp(value, 0f, 5f);
        switch (fieldName)
        {
            case nameof(npcFishScale): npcFishScale = scale; break;
            case nameof(playerFishScale): playerFishScale = scale; break;
            case nameof(lightningFishScale): lightningFishScale = scale; break;
            case nameof(giantFishScale): giantFishScale = scale; break;
            case nameof(sharkFishScale): sharkFishScale = scale; break;
            default: return;
        }
        ApplyFishSizesToActiveFish();
    }

    private void ApplyFishSizesToActiveFish()
    {
        for (int i = allActiveFish.Count - 1; i >= 0; i--)
        {
            FishCore fish = allActiveFish[i];
            if (fish == null || !fish.gameObject.activeInHierarchy)
            {
                allActiveFish.RemoveAt(i);
                continue;
            }
            fish.ApplyGlobalSizeMultiplier(GetFishSizeScale(fish));
        }
    }

    // 特殊事件名称转换，供游戏事件日志使用。
    // Prefab、Transform、Camera 和数组只能由 Unity Inspector 绑定，运行时只读显示，避免丢失引用。
    private static string GetEventName(int type)
    {
        if (type == 1) return "疯狂海域";
        if (type == 2) return "极光祝福";
        if (type == 3) return "漩涡风暴";
        return "等待中";
    }

    private void OnDestroy()
    {
        ClearFishItemEffects();
        for (int i = 0; i < pendingUpgradeEffectDespawn.Count; i++) ReturnPooledEventVisual(pendingUpgradeEffectDespawn[i]);
        pendingUpgradeEffectDespawn.Clear();
        if (Instance == this) Instance = null;

        for (int i = vortices.Count - 1; i >= 0; i--) DespawnVortexEvent(vortices[i]);
        vortices.Clear();
        for (int i = activeItemVortices.Count - 1; i >= 0; i--)
            if (activeItemVortices[i].visual != null) ReturnPooledEventVisual(activeItemVortices[i].visual);
        activeItemVortices.Clear();
        for (int i = 0; i < pendingEquippedVortexDespawn.Count; i++)
            if (pendingEquippedVortexDespawn[i] != null)
                ReturnPooledEventVisual(pendingEquippedVortexDespawn[i]);
        pendingEquippedVortexDespawn.Clear();
        activeSlowFields.Clear();

        StopMadnessDarkness();
        StopAuroraVisual();
        if (generatedOverlayPrefab != null) Destroy(generatedOverlayPrefab);
        if (generatedOverlaySprite != null) Destroy(generatedOverlaySprite);
        if (generatedOverlayTexture != null) Destroy(generatedOverlayTexture);
    }

    private void OnEnable()
    {
        MyMqtt.MainThreadMessageReceived += OnMqttMainThreadMessage;
        if (activeEventType == 2 && HasGameplayParticipants && Time.time < activeEventEndTime) StartAuroraVisual();
    }
    private void OnDisable()
    {
        MyMqtt.MainThreadMessageReceived -= OnMqttMainThreadMessage;
        StopAuroraVisual();
    }

    private void OnMqttMainThreadMessage(MQTTMsg msg)
    {
        if (msg == null || msg.CommandType != MsgType.小鱼游戏 || string.IsNullOrWhiteSpace(msg.Data)) return;

        JObject data;
        try
        {
            data = JObject.Parse(msg.Data);
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("小鱼游戏 MQTT Data 不是有效 JSON：" + ex.Message + "；Data=" + msg.Data);
            return;
        }

        if (data["subcmd"] == null)
        {
            Debug.LogWarning("小鱼游戏 MQTT 消息缺少 subcmd：" + msg.Data);
            return;
        }

        int subcmd = data["subcmd"].Value<int>();
        Debug.Log("收到小鱼游戏 MQTT：subcmd=" + subcmd + "，Data=" + msg.Data);

        // 接口文档定义 subcmd=2 为离场；兼容服务端误标记的方向消息。
        // 只有 subcmd=2 同时带 angle/force/active 时，才按方向处理。
        bool containsDirection = data["angle"] != null && data["force"] != null && data["active"] != null;
        if (subcmd == 2 && containsDirection)
        {
            Debug.LogWarning("收到 subcmd=2 但 Data 包含 angle/force/active，按方向消息兼容处理。请核对服务端协议。");
            HandleMqttDirection(data.ToObject<SC_小鱼游戏_方向>());
            return;
        }

        switch (subcmd)
        {
            case 1:
                HandleMqttJoin(data.ToObject<SC_小鱼游戏_进场>());
                break;
            case 2:
                HandleMqttLeave(data.ToObject<SC_小鱼游戏_离场>());
                break;
            case 3:
                HandleMqttDirection(data.ToObject<SC_小鱼游戏_方向>());
                break;
            case 4:
                HandleMqttBoost(data.ToObject<SC_小鱼游戏_加速>());
                break;
            default:
                Debug.LogWarning("未知的小鱼游戏 subcmd=" + subcmd + "；Data=" + msg.Data);
                break;
        }
    }

    private void HandleMqttJoin(SC_小鱼游戏_进场 command)
    {
        if (command == null || command.playerId <= 0)
        {
            Debug.LogWarning("进场消息缺少有效 playerId。");
            return;
        }

        pendingRemoteRespawns.Remove(command.playerId);
        respawnTickets.Remove(command.playerId);
        playerRespawnPositions.Remove(command.playerId);
        if (remotePlayerFish.TryGetValue(command.playerId, out FishCore existing))
        {
            if (existing != null && existing.gameObject.activeInHierarchy)
            {
                existing.playerName = string.IsNullOrEmpty(command.nickName) ? "玩家" : command.nickName;
                existing.UpdateVisuals();
                return;
            }
            remotePlayerFish.Remove(command.playerId);
        }

        if (PlayerFish == null || PlayerFish.Length == 0 || PlayerFish[0] == null)
        {
            Debug.LogError("收到玩家进场消息，但 FishManager.PlayerFish[0] 未配置。");
            return;
        }

        Vector2 center = (minBounds + maxBounds) * 0.5f;
        string nickName = string.IsNullOrEmpty(command.nickName) ? "玩家" : command.nickName;
        FishCore player = SpawnFish(PlayerFish[0], center, 1, true, command.playerId, nickName);
        if (player == null) return;
        SpawnNpcPreyForEnteringPlayer(player);
        Debug.Log("玩家进场：" + nickName + "，playerId=" + command.playerId);
    }

    private void HandleMqttLeave(SC_小鱼游戏_离场 command)
    {
        if (command == null || command.playerId <= 0)
        {
            Debug.LogWarning("离场消息缺少有效 playerId。");
            return;
        }

        respawnTickets.Remove(command.playerId);
        playerRespawnPositions.Remove(command.playerId);
        if (!remotePlayerFish.TryGetValue(command.playerId, out FishCore fish))
        {
            if (pendingRemoteRespawns.Remove(command.playerId))
                Debug.Log("已取消离场玩家的待执行复活，playerId=" + command.playerId);
            else
                Debug.LogWarning("收到离场消息，但找不到玩家 playerId=" + command.playerId);
            UpdateParticipationState();
            return;
        }

        remotePlayerFish.Remove(command.playerId);
        if (fish != null && fish.gameObject.activeInHierarchy)
        {
            fish.isDead = true; // 离场不触发死亡复活流程
            DespawnManagedFish(fish);
        }
        UpdateParticipationState();
        Debug.Log("玩家离场：playerId=" + command.playerId);
    }

    private void HandleMqttDirection(SC_小鱼游戏_方向 command)
    {
        if (command == null || command.playerId <= 0) return;
        if (remotePlayerFish.TryGetValue(command.playerId, out FishCore fish))
        {
            if (fish != null && fish.gameObject.activeInHierarchy)
            {
                PlayerInputMovement inputComp = fish.GetComponent<PlayerInputMovement>();
                if (inputComp != null) inputComp.SetRemoteJoystick(command.angle, command.force, command.active);
                fish.MarkInitialMqttControlReceived();
            }
            else remotePlayerFish.Remove(command.playerId);
        }
        else
        {
            Debug.LogWarning("方向消息没有匹配的玩家鱼，playerId=" + command.playerId + "。请确认先收到 subcmd=1 进场消息。");
        }
    }

    private void HandleMqttBoost(SC_小鱼游戏_加速 command)
    {
        if (command == null || command.playerId <= 0) return;
        if (remotePlayerFish.TryGetValue(command.playerId, out FishCore fish))
        {
            if (fish != null && fish.gameObject.activeInHierarchy)
            {
                fish.SetBoosting(command.pressed);
                fish.MarkInitialMqttControlReceived();
            }
            else remotePlayerFish.Remove(command.playerId);
        }
        else
        {
            Debug.LogWarning("加速消息没有匹配的玩家鱼，playerId=" + command.playerId + "。请确认先收到 subcmd=1 进场消息。");
        }
    }
}
