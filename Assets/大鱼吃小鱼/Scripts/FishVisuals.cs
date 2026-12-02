using UnityEngine;
using TMPro;

public class FishVisuals : MonoBehaviour
{
    [Header("鱼身体的 MeshRenderer 或 SkinnedMeshRenderer；留空时自动查找")]
    public Renderer bodyRenderer;
    [Header("用于转向和吞噬动画的模型容器，必须是物理根节点的子物体")]
    public Transform visualTransform;
    [Header("鱼的游泳动画 Animator；关闭 Apply Root Motion")]
    public Animator animator;
    [Header("鱼上方的 3D TextMeshPro 文本")]
    public TextMeshPro levelText;
    [Header("模型在预制体初始姿态下是否头朝世界右侧")]
    public bool facesRightByDefault = true;
    [Header("上下游动时模型的最大倾斜角")]
    [Range(0f, 85f)] public float maxTiltAngle = 30f;
    [Header("左右转身和平滑倾斜速度，越大越快")]
    [Min(0f)] public float turnLerpSpeed = 5f;
    [Header("文字的左右偏移是否随鱼朝向镜像")]
    public bool mirrorLevelTextWithFish = true;
    [Header("文字是否始终朝向主摄像机")]
    public bool billboardLevelText = true;
    [Header("文字与鱼模型表面沿相机方向的最小间距")]
    [Min(0f)] public float textSurfaceOffset = 0.1f;
    [Header("吞噬时模型向前轻推的局部距离")]
    [Min(0f)] public float eatPunchDistance = 0.18f;
    [Header("吞噬时模型放大比例")]
    [Range(0f, 0.5f)] public float eatPunchScale = 0.1f;
    [Header("吞噬前冲和回弹总时长，秒")]
    [Min(0.05f)] public float eatPunchDuration = 0.28f;
    [Header("吞噬前冲阶段占总时长的比例")]
    [Range(0.1f, 0.9f)] public float eatPunchForwardPart = 0.32f;
    [Header("吞噬时保持文字大小")]
    public bool keepTextSizeDuringPunch = true;

    private Renderer[] bodyRenderers;
    private Vector3 originalVisualLocalPosition;
    private Vector3 originalVisualLocalScale;
    private Quaternion initialLocalRotation;
    private Vector3 originalTextLocalScale;
    private Vector3 originalTextWorldScale;
    private Vector3 textOffsetInRoot;
    private bool textInsideVisual;
    private bool hasTextAnchor;
    private bool facingLeft;
    private bool hasSwimFacing;
    private bool useSwimFacing;
    private float targetTilt;
    private float currentTilt;
    private float currentYaw;
    private bool eatPunchPlaying;
    private float eatPunchTime;
    private Vector3 eatPunchDirection = Vector3.right;
    private MeshRenderer textRenderer;
    private Camera cachedCamera;
    private int sortingOrder;
    private readonly System.Collections.Generic.List<OpacityState> opacityStates = new System.Collections.Generic.List<OpacityState>();
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private sealed class OpacityState
    {
        public Renderer renderer;
        public int materialIndex;
        public int colorId;
        public Color color;
        public bool wasEmpty;
        public MaterialPropertyBlock original;
        public MaterialPropertyBlock working;
    }

    private void Awake()
    {
        ResolveReferences();
        CachePose();
    }

    private void ResolveReferences()
    {
        if (bodyRenderer == null)
        {
            Renderer[] candidates = visualTransform != null ? visualTransform.GetComponentsInChildren<Renderer>(true) : GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < candidates.Length; i++)
            {
                Renderer candidate = candidates[i];
                if (!(candidate is MeshRenderer) && !(candidate is SkinnedMeshRenderer)) continue;
                if (candidate.GetComponent<TMP_Text>() != null || candidate.GetComponentInParent<ItemBase>() != null) continue;
                bodyRenderer = candidate;
                break;
            }
        }
        if (visualTransform == null && animator != null) visualTransform = animator.transform;
        if (visualTransform == null && bodyRenderer != null)
        {
            // 自动选择根节点下面的模型容器，避免只旋转蒙皮网格而没有旋转骨骼。
            Transform candidate = bodyRenderer.transform;
            while (candidate.parent != null && candidate.parent != transform) candidate = candidate.parent;
            if (candidate != transform && candidate.IsChildOf(transform)) visualTransform = candidate;
        }
        if (visualTransform == transform) visualTransform = null;
        if (animator == null && visualTransform != null) animator = visualTransform.GetComponentInChildren<Animator>(true);
        if (animator == null) animator = GetComponentInChildren<Animator>(true);
        if (animator != null) animator.applyRootMotion = false;
        if (levelText == null) levelText = GetComponentInChildren<TextMeshPro>(true);
        RefreshBodyRenderers();
    }

    private void RefreshBodyRenderers()
    {
        Transform root = visualTransform != null ? visualTransform : transform;
        Renderer[] candidates = root.GetComponentsInChildren<Renderer>(true);
        System.Collections.Generic.List<Renderer> bodies = new System.Collections.Generic.List<Renderer>();
        for (int i = 0; i < candidates.Length; i++)
        {
            Renderer candidate = candidates[i];
            if (!(candidate is MeshRenderer) && !(candidate is SkinnedMeshRenderer)) continue;
            if (candidate.GetComponent<TMP_Text>() != null || candidate.GetComponentInParent<ItemBase>() != null) continue;
            bodies.Add(candidate);
        }
        bodyRenderers = bodies.ToArray();
    }

    private void CachePose()
    {
        if (visualTransform != null)
        {
            initialLocalRotation = visualTransform.localRotation;
            originalVisualLocalPosition = visualTransform.localPosition;
            originalVisualLocalScale = visualTransform.localScale;
        }
        hasTextAnchor = levelText != null;
        if (!hasTextAnchor) return;
        originalTextLocalScale = levelText.transform.localScale;
        originalTextWorldScale = levelText.transform.lossyScale;
        textOffsetInRoot = transform.InverseTransformPoint(levelText.transform.position);
        textInsideVisual = visualTransform != null && levelText.transform.IsChildOf(visualTransform);
        textRenderer = levelText.GetComponent<MeshRenderer>();
    }

    private void OnEnable()
    {
        ResetEatPunch();
        ResetOpacity();
        facingLeft = false;
        hasSwimFacing = false;
        useSwimFacing = false;
        currentTilt = 0f;
        targetTilt = 0f;
        currentYaw = facesRightByDefault ? 0f : 180f;
        ApplyModelRotation();
        RefreshTextVisibility();
    }

    private void OnDisable()
    {
        ResetEatPunch();
        ResetOpacity();
    }

    private void LateUpdate()
    {
        float blend = 1f - Mathf.Exp(-Mathf.Max(0f, turnLerpSpeed) * Time.deltaTime);
        float targetYaw = facingLeft == facesRightByDefault ? 180f : 0f;
        currentYaw = Mathf.LerpAngle(currentYaw, targetYaw, blend);
        float tilt = useSwimFacing ? targetTilt * Mathf.Cos((currentYaw - (facesRightByDefault ? 0f : 180f)) * Mathf.Deg2Rad) : targetTilt;
        currentTilt = Mathf.LerpAngle(currentTilt, tilt, blend);
        ApplyModelRotation();
        UpdateEatPunch();
        UpdateLevelTextPosition();
        RefreshTextVisibility();
    }

    private void ApplyModelRotation()
    {
        if (visualTransform == null) return;
        visualTransform.localRotation = Quaternion.Euler(0f, 0f, currentTilt) * Quaternion.Euler(0f, currentYaw, 0f) * initialLocalRotation;
    }

    public void RefreshTextVisibility()
    {
        if (levelText == null) return;
        bool visible = FishManager.Instance != null && FishManager.Instance.HasGameplayParticipants;
        if (levelText.enabled != visible) levelText.enabled = visible;
        if (textRenderer != null && textRenderer.enabled != visible) textRenderer.enabled = visible;
    }

    private void UpdateLevelTextPosition()
    {
        if (!hasTextAnchor || levelText == null) return;
        Vector3 offset = textOffsetInRoot;
        if (mirrorLevelTextWithFish && facingLeft) offset.x = -offset.x;
        Vector3 worldPosition = transform.TransformPoint(offset);
        if (visualTransform != null) worldPosition += visualTransform.localPosition == originalVisualLocalPosition ? Vector3.zero : visualTransform.parent.TransformVector(visualTransform.localPosition - originalVisualLocalPosition);
        if (cachedCamera == null) cachedCamera = FishManager.Instance != null ? FishManager.Instance.mainCamera : Camera.main;
        if (cachedCamera != null)
        {
            Bounds bounds;
            if (TryGetBodyBounds(out bounds))
            {
                Vector3 forward = cachedCamera.transform.forward;
                Vector3 extents = bounds.extents;
                float depth = Mathf.Abs(forward.x) * extents.x + Mathf.Abs(forward.y) * extents.y + Mathf.Abs(forward.z) * extents.z;
                float textDepth = Vector3.Dot(worldPosition - bounds.center, forward);
                worldPosition -= forward * Mathf.Max(0f, textDepth + depth + textSurfaceOffset);
            }
            if (billboardLevelText) levelText.transform.rotation = cachedCamera.transform.rotation;
        }
        levelText.transform.position = worldPosition;
        if (keepTextSizeDuringPunch && textInsideVisual && levelText.transform.parent != null)
        {
            Vector3 parentScale = levelText.transform.parent.lossyScale;
            levelText.transform.localScale = new Vector3(SafeScale(originalTextWorldScale.x, parentScale.x), SafeScale(originalTextWorldScale.y, parentScale.y), SafeScale(originalTextWorldScale.z, parentScale.z));
        }
    }

    private static float SafeScale(float value, float divisor)
    {
        return Mathf.Abs(divisor) > 0.0001f ? value / divisor : value;
    }

    public bool TryGetBodyBounds(out Bounds bounds)
    {
        bounds = new Bounds(transform.position, Vector3.zero);
        bool found = false;
        if (bodyRenderers == null) return false;
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            Renderer body = bodyRenderers[i];
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy) continue;
            if (!found) bounds = body.bounds;
            else bounds.Encapsulate(body.bounds);
            found = true;
        }
        return found;
    }

    public void SetFacingDirection(Vector2 direction)
    {
        if (eatPunchPlaying || direction.sqrMagnitude < 0.000001f) return;
        useSwimFacing = false;
        if (Mathf.Abs(direction.x) > 0.001f) facingLeft = direction.x < 0f;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
        targetTilt = Mathf.Clamp(Mathf.DeltaAngle(facingLeft ? 180f : 0f, angle), -maxTiltAngle, maxTiltAngle);
    }

    public void SetSwimFacingDirection(Vector2 direction)
    {
        if (eatPunchPlaying || direction.sqrMagnitude < 0.000001f) return;
        useSwimFacing = true;
        // 接近竖直时保留当前侧向，避免编队微调时反复翻身。
        if (!hasSwimFacing || Mathf.Abs(direction.x) > 0.1f) facingLeft = direction.x < 0f;
        float pitch = Mathf.Atan2(direction.y, Mathf.Abs(direction.x)) * Mathf.Rad2Deg;
        targetTilt = Mathf.Clamp(pitch, -maxTiltAngle, maxTiltAngle);
        if (hasSwimFacing) return;
        hasSwimFacing = true;
        currentYaw = facingLeft == facesRightByDefault ? 180f : 0f;
        currentTilt = facingLeft ? -targetTilt : targetTilt;
        ApplyModelRotation();
    }

    public void PlayEatPunch()
    {
        if (visualTransform == null) return;
        eatPunchTime = 0f;
        Vector3 worldDirection = facingLeft ? Vector3.left : Vector3.right;
        eatPunchDirection = visualTransform.parent.InverseTransformVector(worldDirection).normalized;
        eatPunchPlaying = true;
    }

    public void PlayEatPunchTowards(Vector3 targetWorldPosition)
    {
        if (visualTransform == null) return;
        Vector2 direction = targetWorldPosition - transform.position;
        if (direction.sqrMagnitude < 0.000001f) { PlayEatPunch(); return; }
        eatPunchPlaying = false;
        SetFacingDirection(direction.normalized);
        PlayEatPunch();
        eatPunchDirection = visualTransform.parent.InverseTransformVector(new Vector3(direction.normalized.x, direction.normalized.y, 0f)).normalized;
    }

    private void UpdateEatPunch()
    {
        if (!eatPunchPlaying || visualTransform == null) return;
        eatPunchTime += Time.deltaTime;
        float progress = Mathf.Clamp01(eatPunchTime / Mathf.Max(0.05f, eatPunchDuration));
        float forwardPart = Mathf.Clamp(eatPunchForwardPart, 0.1f, 0.9f);
        float amount = progress <= forwardPart ? Mathf.SmoothStep(0f, 1f, progress / forwardPart) : 1f - Mathf.SmoothStep(0f, 1f, (progress - forwardPart) / (1f - forwardPart));
        visualTransform.localPosition = originalVisualLocalPosition + eatPunchDirection * (Mathf.Max(0f, eatPunchDistance) * amount);
        visualTransform.localScale = originalVisualLocalScale * (1f + Mathf.Max(0f, eatPunchScale) * amount);
        if (progress >= 1f) ResetEatPunch();
    }

    private void ResetEatPunch()
    {
        eatPunchPlaying = false;
        eatPunchTime = 0f;
        if (visualTransform != null)
        {
            visualTransform.localPosition = originalVisualLocalPosition;
            visualTransform.localScale = originalVisualLocalScale;
        }
        if (textInsideVisual && levelText != null) levelText.transform.localScale = originalTextLocalScale;
    }

    public void SetBodyOpacity(float opacity)
    {
        if (opacityStates.Count == 0) CacheOpacityStates();
        for (int i = 0; i < opacityStates.Count; i++)
        {
            OpacityState state = opacityStates[i];
            if (state.renderer == null) continue;
            Color color = state.color;
            color.a *= Mathf.Clamp01(opacity);
            state.working.SetColor(state.colorId, color);
            state.renderer.SetPropertyBlock(state.working, state.materialIndex);
        }
    }

    private void CacheOpacityStates()
    {
        if (bodyRenderers == null) return;
        for (int i = 0; i < bodyRenderers.Length; i++)
        {
            Renderer body = bodyRenderers[i];
            if (body == null) continue;
            Material[] materials = body.sharedMaterials;
            for (int j = 0; j < materials.Length; j++)
            {
                Material material = materials[j];
                if (material == null) continue;
                int colorId = material.HasProperty(BaseColorId) ? BaseColorId : ColorId;
                if (!material.HasProperty(colorId)) continue;
                OpacityState state = new OpacityState();
                state.renderer = body;
                state.materialIndex = j;
                state.colorId = colorId;
                state.color = material.GetColor(colorId);
                state.original = new MaterialPropertyBlock();
                state.working = new MaterialPropertyBlock();
                body.GetPropertyBlock(state.original, j);
                state.wasEmpty = state.original.isEmpty;
                if (state.wasEmpty) body.GetPropertyBlock(state.working);
                else body.GetPropertyBlock(state.working, j);
                state.working.SetColor(colorId, state.color);
                opacityStates.Add(state);
            }
        }
    }

    public void ResetOpacity()
    {
        for (int i = 0; i < opacityStates.Count; i++)
        {
            OpacityState state = opacityStates[i];
            if (state.renderer != null) state.renderer.SetPropertyBlock(state.wasEmpty ? null : state.original, state.materialIndex);
        }
        opacityStates.Clear();
    }

    public void SetPlayerLevelAppearance(GameObject playerPrefab, int level, int score, string playerName)
    {
        if (playerPrefab == null) return;
        FishVisuals source = playerPrefab.GetComponent<FishVisuals>();
        if (source == null || source.visualTransform == null || source.visualTransform == playerPrefab.transform)
        {
            Debug.LogWarning("等级鱼需要 FishVisuals.visualTransform 指向包含网格和骨骼的模型子节点：" + playerPrefab.name);
            return;
        }
        ResetEatPunch();
        ResetOpacity();
        Transform oldRoot = visualTransform;
        TextMeshPro oldText = levelText;
        bool oldTextInside = oldRoot != null && oldText != null && oldText.transform.IsChildOf(oldRoot);
        GameObject staging = new GameObject("FishVisualStaging");
        staging.SetActive(false);
        GameObject replacement = Instantiate(source.visualTransform.gameObject, staging.transform, false);
        Collider[] colliders = replacement.GetComponentsInChildren<Collider>(true);
        for (int i = 0; i < colliders.Length; i++) colliders[i].enabled = false;
        Rigidbody[] bodies = replacement.GetComponentsInChildren<Rigidbody>(true);
        for (int i = 0; i < bodies.Length; i++)
        {
            bodies[i].detectCollisions = false;
            bodies[i].isKinematic = true;
        }
        FishCore[] cores = replacement.GetComponentsInChildren<FishCore>(true);
        for (int i = 0; i < cores.Length; i++) cores[i].enabled = false;
        FishVisuals[] visualScripts = replacement.GetComponentsInChildren<FishVisuals>(true);
        for (int i = 0; i < visualScripts.Length; i++) visualScripts[i].enabled = false;
        MonoBehaviour[] scripts = replacement.GetComponentsInChildren<MonoBehaviour>(true);
        for (int i = 0; i < scripts.Length; i++) if (scripts[i] is IMovement) scripts[i].enabled = false;
        TextMeshPro replacementText = replacement.GetComponentInChildren<TextMeshPro>(true);
        if (source.levelText != null && !source.levelText.transform.IsChildOf(source.visualTransform))
        {
            GameObject textObject = Instantiate(source.levelText.gameObject, staging.transform, false);
            replacementText = textObject.GetComponent<TextMeshPro>();
            textObject.transform.localPosition = playerPrefab.transform.InverseTransformPoint(source.levelText.transform.position);
            textObject.transform.SetParent(transform, false);
        }
        if (oldRoot != null && oldRoot != transform) { oldRoot.gameObject.SetActive(false); Destroy(oldRoot.gameObject); }
        if (oldText != null && !oldTextInside) { oldText.gameObject.SetActive(false); Destroy(oldText.gameObject); }
        replacement.transform.SetParent(transform, false);
        replacement.SetActive(true);
        Destroy(staging);
        visualTransform = replacement.transform;
        bodyRenderer = null;
        animator = null;
        levelText = replacementText;
        facesRightByDefault = source.facesRightByDefault;
        ResolveReferences();
        CachePose();
        ApplyModelRotation();
        SetSortingOrder(sortingOrder);
        UpdateText(level, score, playerName);
    }

    public void SetSortingOrder(int order)
    {
        sortingOrder = Mathf.Clamp(order, -32768, 32766);
        // 不透明 3D 模型由深度缓冲决定遮挡；这里只为透明材质保留排序信息。
        if (bodyRenderers != null)
            for (int i = 0; i < bodyRenderers.Length; i++) if (bodyRenderers[i] != null) bodyRenderers[i].sortingOrder = sortingOrder;
        if (textRenderer != null) textRenderer.sortingOrder = sortingOrder + 1;
    }

    public void UpdateText(int level, int experience, string playerName)
    {
        UpdateText(level, experience, playerName, 0L, !string.IsNullOrEmpty(playerName) && playerName != "NPC");
    }

    public void UpdateText(int level, int experience, string playerName, long playerId, bool isPlayer)
    {
        if (levelText == null) return;
        if (!isPlayer || string.IsNullOrEmpty(playerName) || playerName == "NPC") levelText.text = $"Lv.{level}";
        else if (level >= FishCore.MaxLevel) levelText.text = $"{playerName}_{level}级";
        else
        {
            int index = Mathf.Clamp(level, 1, FishCore.LevelThresholds.Length - 1);
            int required = Mathf.Max(1, FishCore.LevelThresholds[index]);
            levelText.text = $"{playerName}_{level}级_{Mathf.Max(0, experience)}/{required}";
        }
        levelText.ForceMeshUpdate();
        RefreshTextVisibility();
    }

    public void SetAnimationSpeed(float speed)
    {
        if (animator != null) animator.speed = speed;
    }
}
