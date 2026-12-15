using UnityEngine;
using Newtonsoft.Json.Linq;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;

[DisallowMultipleComponent]
public class FishManagerRuntimeConfig : MonoBehaviour
{
    private FishManager manager;
    private bool initialized;
    private bool panelVisible;
    private ConfigField[] configFields;
    private readonly Dictionary<string, string> editText = new Dictionary<string, string>();
    private readonly Dictionary<string, string> originalText = new Dictionary<string, string>();
    private readonly Dictionary<string, bool> boolDraft = new Dictionary<string, bool>();
    private readonly HashSet<string> dirtyFields = new HashSet<string>();
    private Vector2 scrollPosition;
    private string searchText = "";
    private int selectedCategory;
    private string statusText = "F5 打开/隐藏配置面板";
    private float descriptionWidth = 700f;
    private Texture2D panelTexture;
    private Font guiFont;
    private GUIStyle panelStyle;
    private GUIStyle titleStyle;
    private GUIStyle descriptionStyle;
    private GUIStyle keyStyle;
    private GUIStyle statusStyle;
    private GUIStyle buttonStyle;
    private GUIStyle inputStyle;
    private GUIStyle toggleStyle;
    private GUIStyle rowStyle;
    private readonly string[] categories = { "全部", "经验/等级", "玩家/移动", "鱼大小", "NPC/鱼群", "特殊鱼", "鲨鱼追逐", "道具生成", "道具效果", "漩涡", "黑暗事件", "其他事件", "外观/动画", "边界/相机", "界面", "资源" };
    private readonly string[] scopes = { "全部对象", "全局设置", "玩家鱼", "普通NPC", "特殊鱼", "道具" };
    private int selectedScope;
    private readonly Dictionary<GameObject, string> instances = new Dictionary<GameObject, string>();
    private readonly Dictionary<string, List<ConfigField>> profiles = new Dictionary<string, List<ConfigField>>();

    private sealed class ConfigField
    {
        public FieldInfo Info;
        public object Target;
        public string Name;
        public string Profile = "";
        public string Label = "";
        public string Category;
        public bool HasOverride;
        private object configuredValue;
        public Type FieldType { get { return Info.FieldType; } }
        public object GetValue(object unused) { return HasOverride ? configuredValue : Info.GetValue(Target); }
        public void SetValue(object unused, object value)
        {
            if (Profile.Length == 0) Info.SetValue(Target, value);
            else { configuredValue = value is Array ? ((Array)value).Clone() : value; HasOverride = true; }
        }
    }

    public void Initialize(FishManager target)
    {
        if (target == null) return;
        if (initialized && manager == target) return;
        manager = target;
        initialized = true;
        LoadOrCreateConfig();
    }

    private void Awake()
    {
        FishManager found = GetComponent<FishManager>();
        if (found != null) Initialize(found);
    }

    private void Update()
    {
        if (manager == null) manager = GetComponent<FishManager>();
        if (manager == null || !manager.isActiveAndEnabled) return;
        if (!initialized) Initialize(manager);
        if (Input.GetKeyDown(KeyCode.F5)) panelVisible = !panelVisible;
    }

    private void OnDestroy()
    {
        if (panelTexture != null) Destroy(panelTexture);
        if (guiFont != null) Destroy(guiFont);
    }

    private void InitializeConfigFields()
    {
        if (configFields != null || manager == null) return;
        FieldInfo[] source = typeof(FishManager).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        Array.Sort(source, (a, b) => a.MetadataToken.CompareTo(b.MetadataToken));
        List<ConfigField> visible = new List<ConfigField>();
        for (int i = 0; i < source.Length; i++)
        {
            if (Attribute.IsDefined(source[i], typeof(HideInInspector))) continue;
            visible.Add(new ConfigField { Info = source[i], Target = manager, Name = source[i].Name, Category = GetGlobalCategory(source[i]) });
        }
        AddProfiles(visible, manager.PlayerFish, "PlayerFish", "玩家鱼");
        AddProfiles(visible, manager.NPCFish, "NPCFish", "普通NPC");
        AddProfiles(visible, manager.SpecialFish, "SpecialFish", "特殊鱼");
        AddProfiles(visible, manager.Items, "Items", "道具");
        configFields = visible.ToArray();
    }

    private static string GetGlobalCategory(FieldInfo field)
    {
        if (!IsEditableType(field.FieldType)) return "资源";
        string name = field.Name.ToLowerInvariant();
        if (FishManager.IsFishSizeParameter(field.Name)) return "鱼大小";
        if (name.Contains("threshold") || name.Contains("experience")) return "经验/等级";
        if (name.Contains("darkness")) return "黑暗事件";
        if (name.Contains("shark")) return "鲨鱼追逐";
        if (name.Contains("vortex")) return "漩涡";
        if (name.Contains("animation") || name.Contains("effectduration") || name.StartsWith("upgradeeffect")) return "外观/动画";
        if (name.Contains("lightning") || name.Contains("giant") || name.Contains("specialfish") || name == "initialspecialcount" || name == "specialextraperaveragelevel") return "特殊鱼";
        if (name.Contains("event") || name.Contains("madness") || name.Contains("aurora")) return "其他事件";
        if (name.Contains("npc")) return "NPC/鱼群";
        if (name.StartsWith("slowitem")) return "道具效果";
        if (name.Contains("item")) return "道具生成";
        if (name.Contains("debugpanel")) return "界面";
        if (name.Contains("boundary") || name.Contains("bounds") || name.Contains("camera") || name.Contains("fishplane") || name.Contains("root") || name.Contains("padding")) return "边界/相机";
        return "玩家/移动";
    }

    private void AddProfiles(List<ConfigField> fields, GameObject[] prefabs, string group, string label)
    {
        if (prefabs == null) return;
        Type[] components = { typeof(FishCore), typeof(FishVisuals), typeof(AIChaseMovement), typeof(ItemBase) };
        for (int slot = 0; slot < prefabs.Length; slot++)
        {
            GameObject prefab = prefabs[slot];
            if (prefab == null) continue;
            string profile = group + "[" + slot + "]";
            List<ConfigField> entries = new List<ConfigField>();
            profiles[profile] = entries;
            for (int typeIndex = 0; typeIndex < components.Length; typeIndex++)
            {
                Type componentType = components[typeIndex];
                Component component = prefab.GetComponent(componentType);
                if (component == null) continue;
                FieldInfo[] source = componentType.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
                Array.Sort(source, (a, b) => a.MetadataToken.CompareTo(b.MetadataToken));
                for (int i = 0; i < source.Length; i++)
                {
                    FieldInfo info = source[i];
                    if (Attribute.IsDefined(info, typeof(HideInInspector)) || !IsEditableType(info.FieldType)) continue;
                    if (componentType == typeof(FishCore) && info.Name != nameof(FishCore.invisibilityOpacity)) continue;
                    if (componentType == typeof(ItemBase) && info.Name == nameof(ItemBase.type)) continue;
                    string category = componentType == typeof(FishVisuals) ? "外观/动画" : (componentType == typeof(AIChaseMovement) ? "鲨鱼追逐" : "道具效果");
                    ConfigField entry = new ConfigField { Info = info, Target = component, Name = profile + "." + componentType.Name + "." + info.Name, Profile = profile, Label = label + "[" + slot + "] " + prefab.name, Category = category };
                    fields.Add(entry);
                    entries.Add(entry);
                }
            }
        }
    }

    public void RegisterFish(FishCore fish)
    {
        if (fish == null) return;
        string profile = fish.isPlayer ? "PlayerFish[" + (Mathf.Clamp(fish.level, 1, FishCore.MaxLevel) - 1) + "]" : (fish.specialFishType >= 0 ? "SpecialFish[" + fish.specialFishType + "]" : "NPCFish[" + fish.npcPrefabSlot + "]");
        RegisterInstance(fish.gameObject, profile);
        AIChaseMovement chase = fish.GetComponent<AIChaseMovement>();
        if (chase != null) chase.OnSpawnConfigured();
    }

    public void RegisterInstance(GameObject instance, string profile)
    {
        if (instance == null) return;
        InitializeConfigFields();
        instances[instance] = profile;
        ApplyProfile(instance, profile, true);
    }

    public void ForgetInstance(GameObject instance)
    {
        if (instance != null) instances.Remove(instance);
    }

    private void ApplyProfile(GameObject instance, string profile, bool resetDefaults = false)
    {
        List<ConfigField> fields;
        if (!profiles.TryGetValue(profile, out fields)) return;
        for (int i = 0; i < fields.Count; i++)
        {
            ConfigField field = fields[i];
            if (!field.HasOverride && !resetDefaults) continue;
            Component component = instance.GetComponent(field.Info.DeclaringType);
            if (component == null) continue;
            object value = field.GetValue(null);
            field.Info.SetValue(component, value is Array ? ((Array)value).Clone() : value);
        }
    }

    public void ApplyToRegisteredInstances()
    {
        List<GameObject> stale = new List<GameObject>();
        foreach (KeyValuePair<GameObject, string> pair in instances)
        {
            if (pair.Key == null || !pair.Key.activeInHierarchy) { stale.Add(pair.Key); continue; }
            ApplyProfile(pair.Key, pair.Value);
        }
        for (int i = 0; i < stale.Count; i++) instances.Remove(stale[i]);
    }

    private static bool IsEditableType(Type type)
    {
        return type == typeof(float) || type == typeof(int) || type == typeof(bool) || type.IsEnum || type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Color) || type == typeof(int[]) || type == typeof(float[]);
    }

    private static string GetFieldDescription(ConfigField field)
    {
        HeaderAttribute header = Attribute.GetCustomAttribute(field.Info, typeof(HeaderAttribute)) as HeaderAttribute;
        TooltipAttribute tooltip = Attribute.GetCustomAttribute(field.Info, typeof(TooltipAttribute)) as TooltipAttribute;
        string description = header != null ? header.header : field.Name;
        if (tooltip != null && !string.IsNullOrEmpty(tooltip.tooltip)) description += "（" + tooltip.tooltip + "）";
        if (field.Info.DeclaringType == typeof(AIChaseMovement) && field.Info.Name == nameof(AIChaseMovement.chaseDuration)) description += "（新生成时生效）";
        if (field.Info.DeclaringType == typeof(ItemBase)) description += "（下次拾取时采用）";
        return field.Label.Length == 0 ? description : field.Label + " / " + description;
    }

    // 保留小概率参数所需的小数位；保存时仍使用底层float的完整值。
    private static string FormatFloat(float value)
    {
        return value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static string FormatValue(object value, Type type)
    {
        if (type == typeof(float)) return FormatFloat((float)value);
        if (type == typeof(int)) return ((int)value).ToString(CultureInfo.InvariantCulture);
        return value != null ? value.ToString() : "";
    }

    private void RebuildEditTexts()
    {
        InitializeConfigFields();
        editText.Clear();
        originalText.Clear();
        boolDraft.Clear();
        dirtyFields.Clear();
        if (manager == null || configFields == null) return;
        for (int i = 0; i < configFields.Length; i++)
        {
            ConfigField field = configFields[i];
            if (!IsEditableType(field.FieldType)) continue;
            object value = field.GetValue(manager);
            if (field.FieldType == typeof(bool)) boolDraft[field.Name] = (bool)value;
            else if (IsVector(field.FieldType))
            {
                float[] parts = GetVectorParts(value);
                string[] labels = GetVectorLabels(field.FieldType);
                for (int part = 0; part < parts.Length; part++) editText[field.Name + "." + labels[part]] = FormatFloat(parts[part]);
            }
            else if (field.FieldType.IsArray)
            {
                Array array = value as Array;
                if (array == null) continue;
                for (int index = 0; index < array.Length; index++) editText[field.Name + "[" + index + "]"] = FormatValue(array.GetValue(index), field.FieldType.GetElementType());
            }
            else editText[field.Name] = FormatValue(value, field.FieldType);
        }
        foreach (KeyValuePair<string, string> pair in editText) originalText[pair.Key] = pair.Value;
    }

    private static bool IsVector(Type type) { return type == typeof(Vector2) || type == typeof(Vector3) || type == typeof(Color); }
    private static string[] GetVectorLabels(Type type) { return type == typeof(Color) ? new string[] { "r", "g", "b", "a" } : (type == typeof(Vector2) ? new string[] { "x", "y" } : new string[] { "x", "y", "z" }); }
    private static float[] GetVectorParts(object value)
    {
        if (value is Color) { Color c = (Color)value; return new float[] { c.r, c.g, c.b, c.a }; }
        if (value is Vector2) { Vector2 v = (Vector2)value; return new float[] { v.x, v.y }; }
        Vector3 vector = (Vector3)value;
        return new float[] { vector.x, vector.y, vector.z };
    }
    private static object MakeVector(Type type, float[] parts)
    {
        if (type == typeof(Color)) return new Color(Mathf.Clamp01(parts[0]), Mathf.Clamp01(parts[1]), Mathf.Clamp01(parts[2]), Mathf.Clamp01(parts[3]));
        if (type == typeof(Vector2)) return new Vector2(parts[0], parts[1]);
        return new Vector3(parts[0], parts[1], parts[2]);
    }

    private static bool TryParseFloat(string source, out float value)
    {
        bool parsed = float.TryParse(source, NumberStyles.Float, CultureInfo.InvariantCulture, out value) || float.TryParse(source, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        return parsed && !float.IsNaN(value) && !float.IsInfinity(value);
    }

    private static object ClampFieldValue(ConfigField field, object value)
    {
        if (!(value is float) && !(value is int)) return value;
        double number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        RangeAttribute range = Attribute.GetCustomAttribute(field.Info, typeof(RangeAttribute)) as RangeAttribute;
        MinAttribute minimum = Attribute.GetCustomAttribute(field.Info, typeof(MinAttribute)) as MinAttribute;
        if (range != null) number = Math.Max(range.min, Math.Min(range.max, number));
        if (minimum != null) number = Math.Max(number, minimum.min);
        return value is int ? (object)(int)Math.Max(int.MinValue, Math.Min(int.MaxValue, Math.Round(number))) : (float)number;
    }

    private static bool TryReadJsonValue(ConfigField field, JToken token, out object value)
    {
        value = null;
        if (token == null || token.Type == JTokenType.Null) return false;
        Type type = field.FieldType;
        if (type == typeof(bool))
        {
            bool parsed;
            if (!bool.TryParse(token.ToString(), out parsed)) return false;
            value = parsed;
            return true;
        }
        if (type == typeof(int))
        {
            int parsed;
            if (!int.TryParse(token.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return false;
            value = ClampFieldValue(field, parsed);
            return true;
        }
        if (type == typeof(float))
        {
            float parsed;
            if (!TryParseFloat(token.ToString(), out parsed)) return false;
            value = ClampFieldValue(field, parsed);
            return true;
        }
        if (type.IsEnum)
        {
            try
            {
                object parsed = Enum.Parse(type, token.ToString(), true);
                if (!Enum.IsDefined(type, parsed)) return false;
                value = parsed;
                return true;
            }
            catch { return false; }
        }
        if (IsVector(type))
        {
            JObject vector = token as JObject;
            if (vector == null) return false;
            string[] labels = GetVectorLabels(type);
            float[] parts = new float[labels.Length];
            for (int i = 0; i < parts.Length; i++) if (!TryParseFloat(vector[labels[i]] != null ? vector[labels[i]].ToString() : "", out parts[i])) return false;
            value = MakeVector(type, parts);
            return true;
        }
        if (type == typeof(int[]) || type == typeof(float[]))
        {
            JArray entries = token as JArray;
            Array current = field.GetValue(null) as Array;
            if (entries == null || current == null || entries.Count != current.Length) return false;
            Array result = Array.CreateInstance(type.GetElementType(), entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                if (type == typeof(int[]))
                {
                    int parsed;
                    if (!int.TryParse(entries[i].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) return false;
                    result.SetValue(ClampFieldValue(field, parsed), i);
                }
                else
                {
                    float parsed;
                    if (!TryParseFloat(entries[i].ToString(), out parsed)) return false;
                    result.SetValue(ClampFieldValue(field, parsed), i);
                }
            }
            value = result;
            return true;
        }
        return false;
    }

    private JToken WriteJsonValue(ConfigField field)
    {
        object value = field.GetValue(manager);
        if (IsVector(field.FieldType))
        {
            float[] parts = GetVectorParts(value);
            string[] labels = GetVectorLabels(field.FieldType);
            JObject vector = new JObject();
            for (int i = 0; i < parts.Length; i++) vector[labels[i]] = parts[i];
            return vector;
        }
        if (field.FieldType.IsEnum) return new JValue(value.ToString());
        return JToken.FromObject(value);
    }

    private string GetConfigPath()
    {
        return Path.Combine(Application.streamingAssetsPath, "FishManagerConfig.txt");
    }

    private string GetLegacyJsonPath()
    {
        return Path.Combine(Application.streamingAssetsPath, "FishManagerConfig.json");
    }

    private void LoadOrCreateConfig()
    {
        InitializeConfigFields();
        string currentPath = GetConfigPath();
        if (File.Exists(currentPath))
        {
            LoadConfigFromPath(currentPath);
        }
        else if (File.Exists(GetLegacyJsonPath()))
        {
            // 旧文件只改扩展名；内容仍按原有JSON结构读取，再写入新的.txt文件。
            if (LoadConfigFromPath(GetLegacyJsonPath()))
            {
                if (SaveConfig()) statusText = "已从旧JSON迁移到TXT（内容仍为JSON）；旧文件保留不删除。";
            }
            else SaveConfig();
        }
        else SaveConfig();
        RebuildEditTexts();
    }

    private bool SaveConfig()
    {
        try
        {
            InitializeConfigFields();
            JArray parameters = new JArray();
            for (int i = 0; i < configFields.Length; i++)
            {
                ConfigField field = configFields[i];
                if (!IsEditableType(field.FieldType)) continue;
                JObject parameter = new JObject();
                parameter["name"] = field.Name;
                parameter["description"] = GetFieldDescription(field);
                parameter["type"] = field.FieldType.Name;
                parameter["category"] = field.Category;
                parameter["target"] = field.Profile.Length == 0 ? "全局" : field.Profile;
                parameter["value"] = WriteJsonValue(field);
                parameters.Add(parameter);
            }
            JObject document = new JObject();
            document["version"] = 5;
            document["note"] = "文件扩展名为.txt，内容仍是JSON；支持数值、数值数组、向量和颜色。带预制体槽位的键只修改对应实例，Prefab资源引用仍由Inspector绑定。";
            document["parameters"] = parameters;
            string path = GetConfigPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, document.ToString(Newtonsoft.Json.Formatting.Indented), new UTF8Encoding(false));
            statusText = "配置已保存（JSON内容）：" + path;
            Debug.Log("[FishManagerRuntimeConfig] " + statusText);
            return true;
        }
        catch (Exception ex)
        {
            statusText = "保存TXT配置失败：" + ex.Message;
            Debug.LogError("[FishManagerRuntimeConfig] " + statusText);
            return false;
        }
    }

    private static void MigrateLegacyConfig(JObject document, JArray entries)
    {
        int version;
        if (!int.TryParse(document["version"] != null ? document["version"].ToString() : "1", out version)) version = 1;
        if (version < 5)
        {
            foreach (JToken entry in entries)
            {
                if (!(entry is JObject) || entry["name"] == null || entry["name"].ToString() != nameof(FishManager.levelThresholds)) continue;
                JArray oldThresholds = entry["value"] as JArray;
                int first;
                if (oldThresholds == null || (oldThresholds.Count != 9 && oldThresholds.Count != 10) || !int.TryParse(oldThresholds[0].ToString(), out first) || first != 0) continue;
                JArray thresholds = new JArray();
                for (int index = 1; index <= FishCore.MaxLevel - 1; index++) thresholds.Add(oldThresholds[index].DeepClone());
                entry["value"] = thresholds;
            }
        }
        if (version >= 3) return;
        foreach (JToken entry in entries)
        {
            if (!(entry is JObject) || entry["name"] == null || entry["name"].ToString() != nameof(FishManager.npcTurnSpeed) || entry["value"] == null) continue;
            if (TryParseFloat(entry["value"].ToString(), out float turnSpeed)) entry["value"] = FishManager.RestoreNpcTurnSpeed(turnSpeed);
        }
        if (version >= 2) return;
        Dictionary<string, JToken> values = new Dictionary<string, JToken>();
        foreach (JToken entry in entries)
        {
            if (!(entry is JObject) || entry["name"] == null) continue;
            string name = entry["name"].ToString();
            values[name] = entry["value"];
            int oldCount;
            if (name == nameof(FishManager.initialNpcCount) && int.TryParse(entry["value"] != null ? entry["value"].ToString() : "", out oldCount) && oldCount == 20) entry["value"] = 35;
        }
        JToken legacyScale;
        float scale;
        if (!values.TryGetValue("globalFishScale", out legacyScale) || legacyScale == null || !TryParseFloat(legacyScale.ToString(), out scale)) return;
        string[] scaleNames = { nameof(FishManager.npcFishScale), nameof(FishManager.playerFishScale), nameof(FishManager.lightningFishScale), nameof(FishManager.giantFishScale), nameof(FishManager.sharkFishScale) };
        for (int i = 0; i < scaleNames.Length; i++)
        {
            if (values.ContainsKey(scaleNames[i])) continue;
            JObject entry = new JObject();
            entry["name"] = scaleNames[i];
            // entry["value"] = Mathf.Clamp(scale, 0f, 2f);
            entry["value"] = Mathf.Clamp(scale, 0f, 5f);
            entries.Add(entry);
        }
    }

    private bool LoadConfigFromPath(string path)
    {
        try
        {
            JObject document = JObject.Parse(File.ReadAllText(path, Encoding.UTF8));
            JArray entries = document["parameters"] as JArray;
            if (entries == null) throw new Exception("JSON缺少parameters数组");
            MigrateLegacyConfig(document, entries);
            InitializeConfigFields();
            Dictionary<string, ConfigField> lookup = new Dictionary<string, ConfigField>();
            for (int i = 0; i < configFields.Length; i++)
                if (IsEditableType(configFields[i].FieldType)) lookup[configFields[i].Name] = configFields[i];

            int loaded = 0;
            int rejected = 0;
            foreach (JToken entry in entries)
            {
                if (!(entry is JObject)) { rejected++; continue; }
                string name = entry["name"] != null ? entry["name"].ToString() : "";
                ConfigField field;
                if (!lookup.TryGetValue(name, out field)) continue;
                object value;
                if (!TryReadJsonValue(field, entry["value"], out value))
                {
                    rejected++;
                    Debug.LogWarning("[FishManagerRuntimeConfig] 配置值无效，已忽略：" + name);
                    continue;
                }
                field.SetValue(manager, value);
                loaded++;
            }
            RebuildEditTexts();
            manager.NotifyRuntimeConfigApplied();
            statusText = "加载配置完成：" + loaded + "项" + (rejected > 0 ? "；忽略无效项" + rejected : "");
            Debug.Log("[FishManagerRuntimeConfig] " + statusText + "，文件=" + path);
            return true;
        }
        catch (Exception ex)
        {
            statusText = "读取配置失败，继续使用当前Inspector参数：" + ex.Message;
            Debug.LogError("[FishManagerRuntimeConfig] " + statusText);
            return false;
        }
    }

    private bool ApplyEdits()
    {
        InitializeConfigFields();
        Dictionary<ConfigField, object> changes = new Dictionary<ConfigField, object>();
        List<string> invalid = new List<string>();
        for (int i = 0; i < configFields.Length; i++)
        {
            ConfigField field = configFields[i];
            Type type = field.FieldType;
            if (!IsEditableType(type)) continue;
            if (type == typeof(bool))
            {
                if (dirtyFields.Contains(field.Name) && boolDraft.ContainsKey(field.Name)) changes[field] = boolDraft[field.Name];
                continue;
            }
            if (IsVector(type))
            {
                float[] parts = GetVectorParts(field.GetValue(manager));
                string[] labels = GetVectorLabels(type);
                bool changed = false;
                for (int part = 0; part < parts.Length; part++)
                {
                    string key = field.Name + "." + labels[part];
                    if (!dirtyFields.Contains(key)) continue;
                    float parsed;
                    if (TryParseFloat(GetEditText(key), out parsed)) { parts[part] = parsed; changed = true; }
                    else invalid.Add(key);
                }
                if (changed) changes[field] = MakeVector(type, parts);
                continue;
            }
            if (type.IsArray)
            {
                Array current = field.GetValue(manager) as Array;
                if (current == null) continue;
                Array edited = (Array)current.Clone();
                bool changed = false;
                for (int index = 0; index < edited.Length; index++)
                {
                    string key = field.Name + "[" + index + "]";
                    if (!dirtyFields.Contains(key)) continue;
                    if (type == typeof(int[]))
                    {
                        int parsed;
                        if (!int.TryParse(GetEditText(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed)) { invalid.Add(key); continue; }
                        edited.SetValue(ClampFieldValue(field, parsed), index);
                    }
                    else
                    {
                        float parsed;
                        if (!TryParseFloat(GetEditText(key), out parsed)) { invalid.Add(key); continue; }
                        edited.SetValue(ClampFieldValue(field, parsed), index);
                    }
                    changed = true;
                }
                if (changed) changes[field] = edited;
                continue;
            }
            if (!dirtyFields.Contains(field.Name)) continue;
            object value;
            if (TryReadJsonValue(field, new JValue(GetEditText(field.Name)), out value)) changes[field] = value;
            else invalid.Add(field.Name);
        }
        if (invalid.Count > 0)
        {
            statusText = "参数格式有误，请检查：" + string.Join("、", invalid.ToArray());
            return false;
        }
        foreach (KeyValuePair<ConfigField, object> change in changes) change.Key.SetValue(manager, change.Value);
        manager.NotifyRuntimeConfigApplied();
        RebuildEditTexts();
        statusText = changes.Count > 0 ? "已应用 " + changes.Count + " 项修改；持续时间类参数在下一次触发或生成时使用。" : "没有待应用的输入；当前参数未改变。";
        return true;
    }

    private string GetEditText(string key)
    {
        string value;
        return editText.TryGetValue(key, out value) ? value : "";
    }

    private void DrawTextInput(string key, params GUILayoutOption[] options)
    {
        string before = GetEditText(key);
        string after = GUILayout.TextField(before, inputStyle, options);
        if (after != before)
        {
            editText[key] = after;
            string original;
            if (originalText.TryGetValue(key, out original) && after == original) dirtyFields.Remove(key);
            else dirtyFields.Add(key);
        }
    }

    private void InitializeStyles()
    {
        if (panelStyle != null) return;
        panelTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false);
        panelTexture.SetPixel(0, 0, new Color(0.055f, 0.085f, 0.15f, 0.95f));
        panelTexture.Apply();
        try { guiFont = Font.CreateDynamicFontFromOSFont("Microsoft YaHei", 16); }
        catch { guiFont = null; }

        panelStyle = new GUIStyle(GUI.skin.box);
        panelStyle.normal.background = panelTexture;
        panelStyle.padding = new RectOffset(12, 12, 12, 12);
        titleStyle = new GUIStyle(GUI.skin.label);
        titleStyle.fontSize = 18;
        titleStyle.fontStyle = FontStyle.Bold;
        titleStyle.normal.textColor = Color.white;
        descriptionStyle = new GUIStyle(GUI.skin.label);
        descriptionStyle.fontSize = 14;
        descriptionStyle.wordWrap = true;
        descriptionStyle.alignment = TextAnchor.UpperLeft;
        descriptionStyle.padding = new RectOffset(0, 0, 2, 3);
        descriptionStyle.normal.textColor = new Color(0.92f, 0.95f, 1f);
        keyStyle = new GUIStyle(GUI.skin.label);
        keyStyle.fontSize = 12;
        keyStyle.wordWrap = true;
        keyStyle.alignment = TextAnchor.UpperLeft;
        keyStyle.normal.textColor = new Color(0.58f, 0.80f, 0.95f);
        statusStyle = new GUIStyle(GUI.skin.label);
        statusStyle.fontSize = 12;
        statusStyle.wordWrap = true;
        statusStyle.normal.textColor = new Color(0.98f, 0.90f, 0.55f);
        buttonStyle = new GUIStyle(GUI.skin.button);
        buttonStyle.fontSize = 14;
        buttonStyle.wordWrap = true;
        buttonStyle.alignment = TextAnchor.MiddleCenter;
        buttonStyle.padding = new RectOffset(6, 6, 4, 4);
        inputStyle = new GUIStyle(GUI.skin.textField);
        toggleStyle = new GUIStyle(GUI.skin.toggle);
        rowStyle = new GUIStyle(GUI.skin.box);
        rowStyle.padding = new RectOffset(8, 8, 6, 6);
        rowStyle.stretchWidth = true;
        if (guiFont != null)
        {
            titleStyle.font = guiFont;
            descriptionStyle.font = guiFont;
            keyStyle.font = guiFont;
            statusStyle.font = guiFont;
            panelStyle.font = guiFont;
            buttonStyle.font = guiFont;
            inputStyle.font = guiFont;
            toggleStyle.font = guiFont;
            rowStyle.font = guiFont;
        }
    }

    private float GetLabelHeight(GUIStyle style, string text, float width)
    {
        float safeWidth = Mathf.Max(80f, width);
        return Mathf.Max(style.lineHeight + 2f, style.CalcHeight(new GUIContent(text), safeWidth) + 5f);
    }

    private void DrawConfigEditor(ConfigField field, float availableWidth)
    {
        Type type = field.FieldType;
        float safeWidth = Mathf.Max(90f, availableWidth);
        if (field.Profile.Length == 0 && type == typeof(float) && (FishManager.IsFishSizeParameter(field.Name) || field.Name == nameof(FishManager.darknessOpacity)))
        {
            bool size = FishManager.IsFishSizeParameter(field.Name);
            float limit = size ? 5f : 1f;
            // float before = Mathf.Clamp((float)field.GetValue(manager), 0f, 2f);
            float before = Mathf.Clamp((float)field.GetValue(manager), 0f, limit);
            GUILayout.BeginHorizontal();
            GUILayout.Label(size ? "实时大小" : "实时暗度", keyStyle, GUILayout.Width(62f));
            // float after = GUILayout.HorizontalSlider(before, 0f, 2f, GUILayout.ExpandWidth(true), GUILayout.MinWidth(100f));
            float after = GUILayout.HorizontalSlider(before, 0f, limit, GUILayout.ExpandWidth(true), GUILayout.MinWidth(size ? 100f : 90f));
            GUILayout.Label(after.ToString("F2", CultureInfo.InvariantCulture), keyStyle, GUILayout.Width(size ? 52f : 48f));
            GUILayout.EndHorizontal();
            if (!Mathf.Approximately(after, before))
            {
                if (size) manager.SetFishSizeParameter(field.Name, after);
                else { manager.darknessOpacity = after; manager.RefreshDarknessAppearance(); }
                string formatted = FormatFloat((float)field.GetValue(manager));
                editText[field.Name] = formatted;
                originalText[field.Name] = formatted;
                dirtyFields.Remove(field.Name);
                statusText = "已实时调整；点击“应用并保存TXT”可保留设置。";
            }
            if (!size) GUILayout.Label("0：无遮罩，最亮；1：遮罩最深。颜色的A也会影响最终暗度。", keyStyle);
            return;
        }
        if (type == typeof(bool))
        {
            bool before = boolDraft.ContainsKey(field.Name) ? boolDraft[field.Name] : (bool)field.GetValue(manager);
            bool after = GUILayout.Toggle(before, before ? "开启" : "关闭", toggleStyle, GUILayout.Width(Mathf.Min(130f, safeWidth)), GUILayout.MinHeight(27f));
            if (after != before) { boolDraft[field.Name] = after; dirtyFields.Add(field.Name); }
        }
        else if (IsVector(type))
        {
            string[] labels = GetVectorLabels(type);
            for (int part = 0; part < labels.Length; part++)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label(labels[part].ToUpperInvariant(), keyStyle, GUILayout.Width(24f));
                DrawTextInput(field.Name + "." + labels[part], GUILayout.Width(Mathf.Min(140f, safeWidth - 35f)), GUILayout.MinHeight(27f));
                GUILayout.EndHorizontal();
            }
            if (type == typeof(Color)) GUILayout.Label("R/G/B/A：0至1，A为透明度。", keyStyle);
        }
        else if (type.IsArray)
        {
            Array array = field.GetValue(manager) as Array;
            if (array == null) return;
            bool experience = field.Info.Name == nameof(FishManager.levelThresholds);
            for (int index = 0; index < array.Length; index++)
            {
                GUILayout.BeginHorizontal();
                string label = experience ? (index + 1) + " → " + (index + 2) + "级" : "第" + index + "项";
                GUILayout.Label(label, keyStyle, GUILayout.Width(92f));
                DrawTextInput(field.Name + "[" + index + "]", GUILayout.Width(Mathf.Min(140f, Mathf.Max(40f, safeWidth - 105f))), GUILayout.MinHeight(27f));
                GUILayout.EndHorizontal();
            }
            if (experience) GUILayout.Label("每项是该次升级需要的经验；升级后经验清零，10级封顶。", keyStyle);
        }
        else if (IsEditableType(type)) DrawTextInput(field.Name, GUILayout.Width(Mathf.Min(220f, safeWidth)), GUILayout.MinHeight(27f));
    }

    private void DrawConfigField(ConfigField field)
    {
        string description = GetFieldDescription(field);
        Type type = field.FieldType;
        float width = Mathf.Max(120f, descriptionWidth);
        float height = GetLabelHeight(descriptionStyle, description, width);
        GUILayout.BeginVertical(rowStyle, GUILayout.ExpandWidth(true));
        GUILayout.Label(description, descriptionStyle, GUILayout.Width(width), GUILayout.MinHeight(height));
        GUILayout.Space(3f);

        if (!IsEditableType(type))
        {
            object value = field.GetValue(manager);
            string info = value == null ? "未配置" : value.ToString();
            Array array = value as Array;
            if (array != null)
            {
                List<string> assigned = new List<string>();
                for (int i = 0; i < array.Length; i++)
                {
                    UnityEngine.Object asset = array.GetValue(i) as UnityEngine.Object;
                    assigned.Add(i + ":" + (asset != null ? asset.name : "空"));
                }
                info = string.Join("  ", assigned.ToArray());
            }
            GUILayout.Label(field.Name, keyStyle, GUILayout.Width(width), GUILayout.MinHeight(GetLabelHeight(keyStyle, field.Name, width)));
            string referenceText = "Inspector引用（只读）:" + info;
            GUILayout.Label(referenceText, keyStyle, GUILayout.Width(width), GUILayout.MinHeight(GetLabelHeight(keyStyle, referenceText, width)));
        }
        else if (width < 620f)
        {
            GUILayout.Label(field.Name, keyStyle, GUILayout.Width(width), GUILayout.MinHeight(GetLabelHeight(keyStyle, field.Name, width)));
            DrawConfigEditor(field, width);
        }
        else
        {
            GUILayout.BeginHorizontal();
            float keyWidth = Mathf.Min(320f, width * 0.48f);
            GUILayout.Label(field.Name, keyStyle, GUILayout.Width(keyWidth), GUILayout.MinHeight(GetLabelHeight(keyStyle, field.Name, keyWidth)));
            GUILayout.FlexibleSpace();
            GUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            DrawConfigEditor(field, width - keyWidth - 12f);
            GUILayout.EndVertical();
            GUILayout.EndHorizontal();
        }
        GUILayout.EndVertical();
    }

    private bool MatchesCategory(ConfigField field)
    {
        if (selectedCategory != 0 && field.Category != categories[Mathf.Clamp(selectedCategory, 0, categories.Length - 1)]) return false;
        if (selectedScope == 0) return true;
        if (selectedScope == 1) return field.Profile.Length == 0;
        string group = selectedScope == 2 ? "PlayerFish[" : (selectedScope == 3 ? "NPCFish[" : (selectedScope == 4 ? "SpecialFish[" : "Items["));
        return field.Profile.StartsWith(group, StringComparison.Ordinal);
    }

    private void OnGUI()
    {
        if (!panelVisible || manager == null || !manager.isActiveAndEnabled) return;
        InitializeConfigFields();
        InitializeStyles();

        float autoScale = Mathf.Clamp(Mathf.Min(Screen.width / 1920f, Screen.height / 1080f), 1f, 2.4f);
        float scale = Mathf.Clamp(autoScale * Mathf.Clamp(manager.debugPanelScale, 0.5f, 3f), 0.75f, 2.4f);
        Matrix4x4 oldMatrix = GUI.matrix;
        int oldDepth = GUI.depth;
        GUI.depth = -1000;
        GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
        float width = Mathf.Max(200f, Screen.width / scale - 20f);
        float height = Mathf.Max(170f, Screen.height / scale - 20f);
        Rect panelRect = new Rect(10f, 10f, Mathf.Min(1080f, width), height);
        descriptionWidth = Mathf.Max(120f, panelRect.width - 76f);
        GUILayout.BeginArea(panelRect, panelStyle);

        GUILayout.Label("大鱼吃小鱼 | 运行时调参（F5关闭）", titleStyle);
        GUILayout.Label(manager.GetRuntimeStatusText(), descriptionStyle);

        // 操作按钮分行并自动分配宽度，避免固定宽度导致中文按钮文字被裁切。
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("应用修改", buttonStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(36f))) ApplyEdits();
        if (GUILayout.Button("应用并保存TXT", buttonStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(36f)))
            if (ApplyEdits()) SaveConfig();
        if (GUILayout.Button("从TXT重新加载", buttonStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(36f)))
            LoadConfigFromPath(GetConfigPath());
        GUILayout.EndHorizontal();
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("撤销未应用输入", buttonStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(36f))) RebuildEditTexts();
        if (GUILayout.Button("立即测试下一事件", buttonStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(36f))) manager.RequestRuntimeNextEvent();
        GUILayout.EndHorizontal();

        GUILayout.Label(statusText, statusStyle);
        GUILayout.Label("TXT配置位置（文件内容仍为JSON）: " + GetConfigPath(), keyStyle);
        GUILayout.Label("全局与各鱼种/道具独立设置；支持数值数组、向量和颜色。速度/明暗等实时应用，持续时间在下次触发时生效。", keyStyle);
        GUILayout.BeginHorizontal();
        GUILayout.Label("查找：", descriptionStyle, GUILayout.Width(46f));
        searchText = GUILayout.TextField(searchText, inputStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(27f));
        GUILayout.EndHorizontal();

        GUILayout.Label("作用对象", keyStyle);
        selectedScope = GUILayout.SelectionGrid(selectedScope, scopes, descriptionWidth >= 650f ? 6 : 3, buttonStyle, GUILayout.MinHeight(descriptionWidth >= 650f ? 28f : 56f));
        int columns = descriptionWidth >= 650f ? 4 : 3;
        selectedCategory = GUILayout.SelectionGrid(selectedCategory, categories, columns, buttonStyle, GUILayout.MinHeight(((categories.Length + columns - 1) / columns) * 28f));

        scrollPosition = GUILayout.BeginScrollView(scrollPosition, GUILayout.ExpandHeight(true));
        int shown = 0;
        for (int i = 0; i < configFields.Length; i++)
        {
            ConfigField field = configFields[i];
            string description = GetFieldDescription(field);
            if (!MatchesCategory(field)) continue;
            if (!string.IsNullOrEmpty(searchText) && field.Name.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) < 0 && description.IndexOf(searchText, StringComparison.OrdinalIgnoreCase) < 0) continue;
            DrawConfigField(field);
            shown++;
        }
        if (shown == 0) GUILayout.Label("当前没有匹配的参数，请切换分类、作用对象或清空查找。", descriptionStyle);
        GUILayout.EndScrollView();
        GUILayout.EndArea();
        GUI.matrix = oldMatrix;
        GUI.depth = oldDepth;
    }
}
