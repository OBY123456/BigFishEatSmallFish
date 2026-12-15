using TMPro;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(Animator), typeof(CanvasGroup))]
public class UINotice : MonoBehaviour
{
    public enum Kind
    {
        None = 0,
        SpikeShield = 1,//尖刺护盾
        Vortex = 2,//漩涡
        HuntingOrder = 3,//狩猎指令
        SlowTime = 4,//时间缓速
        Invisibility = 5,//隐身
        LightningFish = 6,//闪电鱼
        GiantFish = 7,// 巨人鱼
        FrenziedWaters = 8,//疯狂海域
        AuroraBlessing = 9,//极光祝福
        VortexStorm = 10,//漩涡风暴
        SharkAlert = 11//鲨鱼警报
    }

    private static readonly int ShowState = Animator.StringToHash("Base Layer.Show");

    [System.Serializable]
    private struct Preset
    {
        public Kind kind;
        public string name;
        public Sprite artwork;
        public Sprite title;
        [TextArea] public string description;
        public Material emberMaterial;
    }

    [Header("可选配置")]
    [SerializeField] private Preset[] presets;
    [HideInInspector] public int selectedIndex;

    [Header("视图引用")]
    public Image artwork;
    public Image title;
    public TMP_Text description;
    public Image ember;

    private void Awake() => ApplyPreview();

    // 播放提示动画，示例：uiNotice.Show(UINotice.Kind.SpikeShield)。
    // 如果需要自定义描述文本，可传入第二个参数覆盖默认描述。示例：uiNotice.Show(UINotice.Kind.AuroraBlessing, "吃鱼得分 ×2.5")
    public bool Show(Kind kind, string descriptionOverride = null)
    {
        if (kind == Kind.None || presets == null) return false;

        int index = System.Array.FindIndex(presets, entry => entry.kind == kind);
        if (index < 0) return false;

        var animator = GetComponent<Animator>();
        if (!animator.enabled || animator.runtimeAnimatorController == null)
            return false;

        var parent = transform.parent;
        if (parent != null && !parent.gameObject.activeInHierarchy)
            return false;

        bool wasActive = gameObject.activeSelf;
        if (!wasActive) gameObject.SetActive(true);

        if (!animator.HasState(0, ShowState))
        {
            if (!wasActive) Hide();
            return false;
        }

        Apply(presets[index], descriptionOverride);
        animator.Play(ShowState, 0, 0f);
        animator.Update(0f);
        return true;
    }

    // 隐藏当前实例，之后用 Show 重新播放
    public void Hide() => gameObject.SetActive(false);

    private void ApplyPreview()
    {
        if (presets == null || presets.Length == 0) return;
        Apply(presets[Mathf.Clamp(selectedIndex, 0, presets.Length - 1)]);
    }

    private void Apply(Preset preset, string descriptionOverride = null)
    {
        if (artwork != null) artwork.sprite = preset.artwork;
        if (title != null) title.sprite = preset.title;
        if (description != null) description.text = descriptionOverride ?? preset.description;
        if (ember != null) ember.material = preset.emberMaterial;
    }

#if UNITY_EDITOR
    [CustomEditor(typeof(UINotice))]
    private class Inspector : Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            var list = serializedObject.FindProperty("presets");
            var index = serializedObject.FindProperty("selectedIndex");

            if (list.arraySize > 0)
            {
                var names = new string[list.arraySize];
                for (int i = 0; i < names.Length; i++)
                {
                    var entry = list.GetArrayElementAtIndex(i);
                    names[i] = entry.FindPropertyRelative("name").stringValue;
                }

                index.intValue = EditorGUILayout.Popup("提示类型", Mathf.Clamp(index.intValue, 0, names.Length - 1), names);
            }

            DrawPropertiesExcluding(serializedObject, "m_Script", "selectedIndex");
            if (!serializedObject.ApplyModifiedProperties()) return;

            var notice = (UINotice)target;
            var graphics = notice.GetComponentsInChildren<Graphic>(true);

            Undo.RecordObjects(graphics, "应用提示配置");
            notice.ApplyPreview();

            foreach (var graphic in graphics)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(graphic))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(graphic);
            }
        }
    }
#endif
}
