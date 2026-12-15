using UnityEngine;
using Lean.Pool;
using System.Collections.Generic;

public class AIChaseMovement : MonoBehaviour, IMovement
{
    public bool IsActive { get; set; } = true;
    [Header("距离玩家小于此值时停止，避免抖动")]
    [Min(0f)] public float stopDistance = 0.15f;
    [Header("找不到目标时的搜索间隔，秒")]
    [Min(0.2f)] public float searchInterval = 0.5f;
    [Header("鲨鱼在场追逐总时长，秒")]
    [Min(1f)] public float chaseDuration = 60f;
    [Header("离场速度倍率")]
    [Min(1f)] public float exitSpeedMultiplier = 1.3f;
    [Header("左右边界外额外游出的距离")]
    [Min(0f)] public float exitMargin = 1f;

    private readonly List<FishCore> candidates = new List<FishCore>();
    private FishCore targetCore;
    private FishCore selfCore;
    private FishVisuals visuals;
    private float nextSearchTime;
    private float chaseEndTime;
    private float switchTargetTime;
    private float moveAfterTime;
    private float nextReactionTime;
    private Vector2 rememberedTargetPosition;
    private Vector2 moveDirection;
    private bool exiting;
    private Vector2 exitDirection;

    private void Awake()
    {
        visuals = GetComponent<FishVisuals>();
        selfCore = GetComponent<FishCore>();
    }

    private void OnEnable()
    {
        IsActive = true;
        targetCore = null;
        nextSearchTime = 0f;
        chaseEndTime = Time.time + Mathf.Max(1f, chaseDuration);
        switchTargetTime = 0f;
        moveAfterTime = Time.time + GetMoveDelay();
        nextReactionTime = 0f;
        moveDirection = Vector2.right;
        exiting = false;
        exitDirection = Vector2.right;
    }

    public void OnSpawnConfigured()
    {
        // 对象池OnEnable先于运行时预制体参数应用，应用后再确定本次追逐的截止时间。
        chaseEndTime = Time.time + Mathf.Max(1f, chaseDuration);
    }

    public void Tick(Rigidbody rb, float currentSpeed)
    {
        if (!IsActive || rb == null || currentSpeed <= 0f) return;
        FishManager manager = FishManager.Instance;
        if (!exiting && Time.time >= chaseEndTime) BeginExit(rb.position);
        if (exiting) { MoveOutOfCamera(rb, currentSpeed * Mathf.Max(1f, exitSpeedMultiplier)); return; }
        if (!IsValidTarget(targetCore))
        {
            targetCore = null;
            if (Time.time >= nextSearchTime) SelectTarget(null);
        }
        else if (Time.time >= switchTargetTime) SelectTarget(targetCore);
        // 未收到可追逐玩家、或玩家在出生保护/隐身期间，原地等待而不移动。
        if (targetCore == null || Time.time < moveAfterTime) return;
        if (Time.time >= nextReactionTime)
        {
            rememberedTargetPosition = targetCore.transform.position;
            float interval = manager != null ? manager.sharkReactionInterval : 0.25f;
            nextReactionTime = Time.time + Mathf.Max(0.02f, interval);
        }
        Vector2 position = rb.position;
        Vector2 toTarget = rememberedTargetPosition - position;
        float remaining = toTarget.magnitude - Mathf.Max(0f, stopDistance);
        if (remaining <= 0f) return;
        float turnSpeed = manager != null ? manager.sharkTurnSpeed : 65f;
        float currentAngle = Mathf.Atan2(moveDirection.y, moveDirection.x) * Mathf.Rad2Deg;
        float targetAngle = Mathf.Atan2(toTarget.y, toTarget.x) * Mathf.Rad2Deg;
        float angle = Mathf.MoveTowardsAngle(currentAngle, targetAngle, Mathf.Max(1f, turnSpeed) * Time.fixedDeltaTime) * Mathf.Deg2Rad;
        moveDirection = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        Vector2 next = position + moveDirection * Mathf.Min(currentSpeed * Time.fixedDeltaTime, remaining);
        if (manager != null) next = manager.ClampPosition(next);
        rb.MovePosition(new Vector3(next.x, next.y, rb.position.z));
        if (visuals != null) visuals.SetFacingDirection(moveDirection);
    }

    private static bool IsValidTarget(FishCore fish)
    {
        return fish != null && fish.gameObject.activeInHierarchy && fish.isPlayer && !fish.isDead && !fish.isInvisible && !fish.isInvincible;
    }

    private float GetMoveDelay()
    {
        return FishManager.Instance != null ? Mathf.Max(0.5f, FishManager.Instance.sharkTargetMoveDelay) : 0.5f;
    }

    private void SelectTarget(FishCore previous)
    {
        FishManager manager = FishManager.Instance;
        nextSearchTime = Time.time + Mathf.Max(0.2f, searchInterval);
        switchTargetTime = nextSearchTime;
        candidates.Clear();
        if (manager == null) return;
        manager.CopyChaseCandidates(candidates);
        if (candidates.Count == 0) return;
        // 有其他可追逐玩家时排除原目标，确保真正切换。
        if (previous != null && candidates.Count > 1) candidates.Remove(previous);
        FishCore selected = candidates[Random.Range(0, candidates.Count)];
        switchTargetTime = Time.time + Mathf.Max(0.5f, manager.sharkTargetSwitchInterval);
        if (selected == targetCore) return;
        targetCore = selected;
        rememberedTargetPosition = targetCore.transform.position;
        moveAfterTime = Time.time + GetMoveDelay();
        nextReactionTime = moveAfterTime;
        switchTargetTime = moveAfterTime + Mathf.Max(0.5f, manager.sharkTargetSwitchInterval);
    }

    private void BeginExit(Vector2 position)
    {
        exiting = true;
        targetCore = null;
        FishManager manager = FishManager.Instance;
        if (manager == null) { exitDirection = Vector2.right; return; }
        float leftDistance = Mathf.Abs(position.x - manager.minBounds.x);
        float rightDistance = Mathf.Abs(manager.maxBounds.x - position.x);
        exitDirection = leftDistance <= rightDistance ? Vector2.left : Vector2.right;
    }

    private void MoveOutOfCamera(Rigidbody rb, float speed)
    {
        Vector2 next = (Vector2)rb.position + exitDirection * speed * Time.fixedDeltaTime;
        rb.MovePosition(new Vector3(next.x, next.y, rb.position.z));
        if (visuals != null) visuals.SetFacingDirection(exitDirection);
        FishManager manager = FishManager.Instance;
        bool outside = manager != null ? next.x < manager.minBounds.x - exitMargin || next.x > manager.maxBounds.x + exitMargin : Time.time >= chaseEndTime + 5f;
        if (!outside) return;
        if (manager != null && selfCore != null)
        {
            manager.NotifyFishDespawned(selfCore);
            manager.NotifySharkDespawned(selfCore);
        }
        LeanPool.Despawn(gameObject);
    }
}
