using UnityEngine;

public class AIWanderMovement : MonoBehaviour, IMovement
{
    public bool IsActive { get; set; } = true;
    public int SchoolId { get { return schoolId; } }
    internal bool IsPatrol { get { return route.IsPatrol; } }

    private readonly WanderRoute route = new WanderRoute();
    private Vector2 moveDir;
    private FishVisuals visuals;
    private Transform vortexTarget;
    private Rect? standaloneArea;
    private float vortexEndTime;
    private int schoolId = -1;
    private int schoolSlot;
    private Vector2 schoolVelocity;
    private Vector2 previousSchoolTarget;
    private bool hasSchoolTarget;

    private void Awake()
    {
        visuals = GetComponent<FishVisuals>();
    }

    private void OnEnable()
    {
        IsActive = true;
        vortexTarget = null;
        standaloneArea = null;
        schoolId = -1;
        ResetSchoolTracking();
        route.Reset(Vector2.zero, Random.value < 0.5f);
        moveDir = route.Heading;
    }

    public void ConfigureSchool(int id, int slot)
    {
        if (schoolId != id || schoolSlot != slot) ResetSchoolTracking();
        schoolId = id;
        schoolSlot = slot;
        Rigidbody body = GetComponent<Rigidbody>();
        if (body != null) body.interpolation = RigidbodyInterpolation.Interpolate;
    }

    public void ClearSchool()
    {
        if (schoolId < 0) return;
        schoolId = -1;
        ResetSchoolTracking();
        route.Reset(moveDir, route.IsPatrol);
    }

    internal void SetPatrol(bool patrol)
    {
        if (route.IsPatrol != patrol) route.Reset(moveDir, patrol);
    }

    public void ApplyVortex(Transform target, float duration)
    {
        ResetSchoolTracking();
        vortexTarget = target;
        vortexEndTime = Time.time + Mathf.Max(0.1f, duration);
    }

    public void Tick(Rigidbody rb, float currentSpeed)
    {
        if (!IsActive || rb == null || currentSpeed <= 0f)
        {
            ResetSchoolTracking();
            return;
        }
        FishManager manager = FishManager.Instance;
        Vector2 position = rb.position;
        if (vortexTarget != null && vortexTarget.gameObject.activeInHierarchy && Time.time < vortexEndTime)
        {
            ResetSchoolTracking();
            Vector2 target = vortexTarget.position;
            Vector2 next = Vector2.MoveTowards(position, target, Mathf.Max(0.05f, currentSpeed * (manager != null ? manager.npcVortexSwimMultiplier : 1.8f)) * Time.fixedDeltaTime);
            MoveOnPlane(rb, next, manager);
            if (visuals != null) visuals.SetFacingDirection(target - position);
            return;
        }
        vortexTarget = null;
        if (schoolId >= 0 && manager != null && manager.TryGetSchoolTarget(schoolId, schoolSlot, out Vector2 schoolTarget, out Vector2 schoolHeading))
        {
            float deltaTime = Time.fixedDeltaTime;
            if (deltaTime <= 0f) return;
            Vector2 next = FollowSchool(position, schoolTarget, currentSpeed, deltaTime);
            next = manager.ClampPosition(next);
            schoolVelocity = (next - position) / deltaTime;
            Vector2 facing = WanderRoute.LimitSwimSlope(schoolVelocity);
            if (facing.sqrMagnitude > 0.0004f) moveDir = facing.normalized;
            else if (moveDir.sqrMagnitude <= 0.0004f) moveDir = schoolHeading;
            MoveOnPlane(rb, next, manager);
            if (visuals != null) visuals.SetSwimFacingDirection(moveDir);
            return;
        }
        ClearSchool();

        Rect area;
        if (manager != null) area = Rect.MinMaxRect(manager.minBounds.x, manager.minBounds.y, manager.maxBounds.x, manager.maxBounds.y);
        else
        {
            if (!standaloneArea.HasValue) standaloneArea = new Rect(position - Vector2.one * 6f, Vector2.one * 12f);
            area = standaloneArea.Value;
        }
        float turnSpeed = manager != null ? manager.npcTurnSpeed : FishManager.DefaultNpcTurnSpeed;
        Vector2 wanderPosition = route.Step(position, area, currentSpeed, turnSpeed, Time.fixedDeltaTime);
        moveDir = route.Heading;
        MoveOnPlane(rb, wanderPosition, manager);
        if (visuals != null) visuals.SetSwimFacingDirection(moveDir);
    }

    private void ResetSchoolTracking()
    {
        schoolVelocity = Vector2.zero;
        previousSchoolTarget = Vector2.zero;
        hasSchoolTarget = false;
    }

    private Vector2 FollowSchool(Vector2 position, Vector2 target, float speed, float deltaTime)
    {
        Vector2 reference = hasSchoolTarget ? previousSchoolTarget : target;
        Vector2 targetVelocity = hasSchoolTarget ? (target - previousSchoolTarget) / deltaTime : Vector2.zero;
        previousSchoolTarget = target;
        hasSchoolTarget = true;
        // 先跟随槽位的平移速度，再温和纠正落位误差；到位后持续巡游，不反复急停和追赶。
        targetVelocity = Vector2.ClampMagnitude(targetVelocity, speed);
        FishManager manager = FishManager.Instance;
        float followStrength = manager != null ? manager.npcSchoolFollowStrength : 4f;
        float acceleration = manager != null ? manager.npcSchoolAcceleration : 6f;
        Vector2 desiredVelocity = Vector2.ClampMagnitude(targetVelocity + (reference - position) * followStrength, speed);
        schoolVelocity = Vector2.MoveTowards(schoolVelocity, desiredVelocity, speed * acceleration * deltaTime);
        return position + schoolVelocity * deltaTime;
    }

    private static void MoveOnPlane(Rigidbody rb, Vector2 next, FishManager manager)
    {
        if (manager != null) next = manager.ClampPosition(next);
        rb.MovePosition(new Vector3(next.x, next.y, rb.position.z));
    }

    internal sealed class WanderRoute
    {
        private static float MaxSwimSlope { get { return FishManager.Instance != null ? Mathf.Max(0.01f, FishManager.Instance.npcMaxSwimSlope) : 0.3f; } }

        public Vector2 Heading { get; private set; }
        public bool IsPatrol { get; private set; }

        private Vector2 destination;
        private Vector2 patrolStart;
        private float pitch;
        private float travelSpeed;
        private float patrolBend;
        private bool hasDestination;
        private bool goRight;

        public void Reset(Vector2 heading, bool usePatrol = false)
        {
            hasDestination = false;
            IsPatrol = usePatrol;
            travelSpeed = 0f;
            Heading = heading.sqrMagnitude < 0.000001f ? (Random.value < 0.5f ? Vector2.right : Vector2.left) : LimitSwimSlope(heading);
            pitch = GetPitch(Heading);
        }

        public void SetPatrol(bool patrol)
        {
            if (IsPatrol != patrol) Reset(Heading, patrol);
        }

        public Vector2 Step(Vector2 position, Rect area, float speed, float turnSpeed, float deltaTime)
        {
            position = ClampToArea(position, area);
            if (area.width <= 0.001f || speed <= 0f || deltaTime <= 0f) return position;

            float goalX = IsPatrol ? GetPatrolEdge(area) : Mathf.Clamp(destination.x, area.xMin, area.xMax);
            float arrivalDistance = IsPatrol ? 0.00001f : Mathf.Min(area.width * 0.005f, 0.025f);
            if (!hasDestination || Mathf.Abs(goalX - position.x) <= arrivalDistance)
            {
                destination = IsPatrol ? PickPatrolDestination(position, area) : PickDestination(position, area);
                goalX = destination.x;
                hasDestination = true;
                travelSpeed = 0f;
            }

            Vector2 goal = new Vector2(goalX, Mathf.Clamp(destination.y, area.yMin, area.yMax));
            Vector2 toGoal = LimitSwimSlope(goal - position);
            if (Mathf.Abs(toGoal.x) <= 0.000001f) return position;

            // 换向时先减速再起游，模型沿用自己的转身插值。
            float acceleration = speed * (FishManager.Instance != null ? Mathf.Max(0.1f, FishManager.Instance.npcRouteAcceleration) : 4f);
            float approachSpeed = Mathf.Sqrt(2f * acceleration * toGoal.magnitude);
            travelSpeed = Mathf.MoveTowards(travelSpeed, Mathf.Min(speed, approachSpeed), acceleration * deltaTime);
            float step = Mathf.Min(speed, travelSpeed) * deltaTime;
            Vector2 next = IsPatrol ? FollowPatrolCurve(position, goal, area, step) : Vector2.MoveTowards(position, position + toGoal, step);
            Vector2 swimDirection = IsPatrol && next.x != position.x ? next - position : toGoal;
            pitch = Mathf.MoveTowards(pitch, GetPitch(swimDirection), Mathf.Max(1f, turnSpeed) * deltaTime);
            Heading = new Vector2(Mathf.Sign(toGoal.x), Mathf.Tan(pitch * Mathf.Deg2Rad)).normalized;
            return next;
        }

        private Vector2 PickPatrolDestination(Vector2 position, Rect area)
        {
            goRight = hasDestination ? !goRight : position.x <= area.center.x;
            patrolStart = position;
            float x = GetPatrolEdge(area);
            float span = Mathf.Abs(x - position.x);
            FishManager manager = FishManager.Instance;
            float edgeMargin = area.height * (manager != null ? manager.npcRouteVerticalMarginRatio : 0.14f);
            float maxRise = Mathf.Min(span * MaxSwimSlope * (manager != null ? manager.npcPatrolSlopeBudget : 0.46f), area.height * (manager != null ? manager.npcPatrolMaxRiseRatio : 0.32f));
            float lowest = Mathf.Clamp(area.yMin + edgeMargin, position.y - maxRise, position.y + maxRise);
            float highest = Mathf.Clamp(area.yMax - edgeMargin, position.y - maxRise, position.y + maxRise);
            float y = Random.Range(lowest, highest);

            // 端点高度变化与弧线共用坡度预算，限制整条路线的升降角度。
            float bendLimit = Mathf.Min(area.height * (manager != null ? manager.npcPatrolBendRatio : 0.18f), Mathf.Max(0f, span * MaxSwimSlope - 1.5f * Mathf.Abs(y - position.y)) / Mathf.PI);
            float down = Mathf.Clamp(Mathf.Min(position.y, y) - area.yMin - edgeMargin * 0.5f, 0f, bendLimit);
            float up = Mathf.Clamp(area.yMax - Mathf.Max(position.y, y) - edgeMargin * 0.5f, 0f, bendLimit);
            bool bendUp = up > 0f && (down <= 0f || Random.value < 0.5f);
            float bendMin = manager != null ? Mathf.Min(manager.npcPatrolBendMin, manager.npcPatrolBendMax) : 0.45f;
            float bendMax = manager != null ? Mathf.Max(manager.npcPatrolBendMin, manager.npcPatrolBendMax) : 0.95f;
            patrolBend = (bendUp ? up : -down) * Random.Range(bendMin, bendMax);
            return new Vector2(x, y);
        }

        private float GetPatrolEdge(Rect area)
        {
            return goRight ? area.xMax : area.xMin;
        }

        private Vector2 FollowPatrolCurve(Vector2 position, Vector2 goal, Rect area, float step)
        {
            float x = Mathf.MoveTowards(position.x, goal.x, step);
            float span = goal.x - patrolStart.x;
            float t = Mathf.Abs(span) > 0.000001f ? Mathf.Clamp01((x - patrolStart.x) / span) : 1f;
            float wave = Mathf.Sin(Mathf.PI * t);
            float y = Mathf.SmoothStep(patrolStart.y, goal.y, t) + patrolBend * wave * wave;
            Vector2 offset = LimitSwimSlope(new Vector2(x - position.x, Mathf.Clamp(y, area.yMin, area.yMax) - position.y));
            return position + Vector2.ClampMagnitude(offset, step);
        }

        private Vector2 PickDestination(Vector2 position, Rect area)
        {
            FishManager manager = FishManager.Instance;
            float sideMargin = manager != null ? manager.npcRouteSideMarginRatio : 0.12f;
            float left = area.xMin + area.width * sideMargin;
            float right = area.xMax - area.width * sideMargin;
            float minDistance = area.width * (manager != null ? manager.npcRouteMinDistanceRatio : 0.16f);
            float leftRoom = position.x - left;
            float rightRoom = right - position.x;
            // 每段重新抽取左右方向，水域中间也可以掉头。
            bool chooseRight = rightRoom >= minDistance && (leftRoom < minDistance || Random.value < 0.5f);
            float room = chooseRight ? rightRoom : leftRoom;
            float maxDistance = Mathf.Min(area.width * (manager != null ? manager.npcRouteMaxDistanceRatio : 0.47f), room);
            float preferredDistance = Mathf.Min(maxDistance, Mathf.Max(minDistance, area.height * (manager != null ? manager.npcRoutePreferredSpanRatio : 0.65f)));
            float distance = Random.Range(preferredDistance, maxDistance);
            float x = Mathf.Clamp(position.x + (chooseRight ? distance : -distance), left, right);

            // 按横向行程计算可用高度差，优先在离当前高度有一定距离的区间内抽样。
            float verticalMargin = manager != null ? manager.npcRouteVerticalMarginRatio : 0.14f;
            float lower = area.yMin + area.height * verticalMargin;
            float upper = area.yMax - area.height * verticalMargin;
            float maxDepthChange = Mathf.Min(Mathf.Abs(x - position.x) * MaxSwimSlope, area.height * (manager != null ? manager.npcRouteMaxDepthRatio : 0.33f));
            float minDepthChange = maxDepthChange * (manager != null ? manager.npcRouteMinDepthRatio : 0.72f);
            float upRoom = Mathf.Clamp(upper - position.y, 0f, maxDepthChange);
            float downRoom = Mathf.Clamp(position.y - lower, 0f, maxDepthChange);
            bool chooseUp = upRoom >= minDepthChange && (downRoom < minDepthChange || Random.value < 0.5f);
            float depthChange = Random.Range(minDepthChange, chooseUp ? upRoom : downRoom);
            float y = position.y + (chooseUp ? depthChange : -depthChange);
            return new Vector2(x, y);
        }

        public static Vector2 LimitSwimSlope(Vector2 movement)
        {
            float maxRise = Mathf.Abs(movement.x) * MaxSwimSlope;
            movement.y = Mathf.Clamp(movement.y, -maxRise, maxRise);
            return movement;
        }

        public static Vector2 ClampToArea(Vector2 point, Rect area)
        {
            return new Vector2(Mathf.Clamp(point.x, area.xMin, area.xMax), Mathf.Clamp(point.y, area.yMin, area.yMax));
        }

        private static float GetPitch(Vector2 direction)
        {
            return Mathf.Atan2(direction.y, Mathf.Abs(direction.x)) * Mathf.Rad2Deg;
        }
    }
}
