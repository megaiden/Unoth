#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using Photon.Pun;
using UnityEditor;
using UnityEngine;
using UnityEngine.Audio;
using Unoth.DemoGameplay.Combat;
using Unoth.DemoGameplay.Enemies;
using Unoth.DemoGameplay.Player;

public static class UnothEnemyExpansionSetup
{
    private const string BaseResourceRoot =
        "Assets/Scenes/Multiplayer/Resources/Characters/Resources/";
    private const string EnemyFolder = BaseResourceRoot + "Prefabs/Enemies";
    private const string ProjectileFolder = EnemyFolder + "/Projectiles";
    private const string SpiderBasePath = EnemyFolder + "/SpiderEnemy.prefab";
    private const string SheetPath =
        "Assets/Art/Enemies/Placeholders/EnemyPlaceholderSheet.png";
    private const string MixerPath = "Assets/Audio/Mixers/UnothAudioMixer.mixer";
    private const string ShriekPath =
        "Assets/Audio/FX/Enemies/Spider/Spider_HurtShriek_01.wav";
    private const string PlaceholderMaterialFolder =
        "Assets/Art/Enemies/Placeholders/Materials";

    [MenuItem("UNOTH/Gameplay/Configure Enemy Expansion")]
    public static void ConfigureAll()
    {
        EnsureFolders();
        SlicePlaceholderSheet();
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        CreateProjectiles();
        ConfigureSpiderFamily();
        CreateNonSpiderEnemies();
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[Enemy Setup] Enemy expansion prefabs, art, audio and projectiles are ready.");
    }

    private static void EnsureFolders()
    {
        EnsureFolder(EnemyFolder);
        EnsureFolder(ProjectileFolder);
        EnsureFolder(PlaceholderMaterialFolder);
    }

    private static void EnsureFolder(string path)
    {
        string[] segments = path.Split('/');
        string current = segments[0];
        for (int i = 1; i < segments.Length; i++)
        {
            string next = current + "/" + segments[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, segments[i]);
            current = next;
        }
    }

    private static void SlicePlaceholderSheet()
    {
        TextureImporter importer = AssetImporter.GetAtPath(SheetPath) as TextureImporter;
        if (importer == null)
            return;
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Multiple;
        importer.alphaIsTransparency = true;
        importer.filterMode = FilterMode.Point;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.spritePixelsPerUnit = 320f;
        importer.spritesheet = new[]
        {
            Meta("GoblinSword", 0, 0, 365, 724),
            Meta("GoblinBow", 365, 0, 350, 724),
            Meta("GoblinStaff", 715, 0, 355, 724),
            Meta("Cyclops", 1040, 0, 655, 724),
            Meta("SpikesDemon", 1680, 0, 492, 724)
        };
        importer.SaveAndReimport();
    }

    private static SpriteMetaData Meta(string name, float x, float y, float w, float h)
    {
        return new SpriteMetaData
        {
            name = name,
            rect = new Rect(x, y, w, h),
            alignment = (int)SpriteAlignment.BottomCenter,
            pivot = new Vector2(0.5f, 0f)
        };
    }

    private static Dictionary<string, Sprite> LoadPlaceholderSprites()
    {
        return AssetDatabase.LoadAllAssetsAtPath(SheetPath)
            .OfType<Sprite>()
            .ToDictionary(sprite => sprite.name, sprite => sprite);
    }

    private static void ConfigureSpiderFamily()
    {
        GameObject baseAsset = AssetDatabase.LoadAssetAtPath<GameObject>(SpiderBasePath);
        if (baseAsset == null)
        {
            Debug.LogError("[Enemy Setup] SpiderEnemy.prefab was not found.");
            return;
        }

        ConfigureSpiderPrefab(SpiderBasePath, EnemyArchetype.BrownSpider,
            Color.white, 3, 1, null);
        CreateSpiderCopy(baseAsset, "Spider_Brown", EnemyArchetype.BrownSpider,
            new Color(0.68f, 0.45f, 0.25f), 3, 1, typeof(EnemyHatchDelay));
        CreateSpiderCopy(baseAsset, "Spider_RedBlack", EnemyArchetype.RedBlackSpider,
            new Color(0.68f, 0.12f, 0.1f), 4, 1, typeof(EnemyHatchDelay));
        CreateSpiderCopy(baseAsset, "Spider_Green", EnemyArchetype.GreenSpider,
            new Color(0.24f, 0.72f, 0.3f), 4, 1,
            typeof(EnemyRangedAttack), typeof(EnemyHatchDelay));
        CreateSpiderCopy(baseAsset, "Spider_White", EnemyArchetype.WhiteSpider,
            new Color(0.88f, 0.94f, 1f), 8, 2,
            typeof(WhiteSpiderAbilities), typeof(EnemyRangedAttack));
        CreateSpiderCopy(baseAsset, "Spider_Mother", EnemyArchetype.MotherSpider,
            new Color(0.38f, 0.16f, 0.43f), 12, 2,
            typeof(MotherSpiderAura), typeof(SpiderEggSpawner));
    }

    private static void CreateSpiderCopy(GameObject source, string name,
        EnemyArchetype archetype, Color tint, int maxHealth, int hitsPerPoint,
        params System.Type[] modules)
    {
        string path = EnemyFolder + "/" + name + ".prefab";
        GameObject instance = Object.Instantiate(source);
        instance.name = name;
        foreach (System.Type module in modules)
        {
            if (module != null && instance.GetComponent(module) == null)
                instance.AddComponent(module);
        }
        PrefabUtility.SaveAsPrefabAsset(instance, path);
        Object.DestroyImmediate(instance);
        ConfigureSpiderPrefab(path, archetype, tint, maxHealth, hitsPerPoint, modules);
    }

    private static void ConfigureSpiderPrefab(string path, EnemyArchetype archetype,
        Color tint, int maxHealth, int hitsPerPoint, params System.Type[] ignored)
    {
        GameObject root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            EnemyBehaviorProfile profile = GetOrAdd<EnemyBehaviorProfile>(root);
            profile.ConfigureRuntime(archetype);
            NetworkHealth health = root.GetComponent<NetworkHealth>();
            Set(health, "maxHealth", maxHealth);
            Set(health, "currentHealth", maxHealth);
            Set(health, "hitsPerHealthPoint", hitsPerPoint);

            SpriteRenderer renderer = root.GetComponentInChildren<SpriteRenderer>(true);
            if (renderer != null)
            {
                renderer.color = tint;
                if (archetype == EnemyArchetype.MotherSpider)
                    renderer.transform.localScale = Vector3.one * 2.15f;
            }

            AudioSource source = GetOrAdd<AudioSource>(root);
            source.playOnAwake = false;
            source.spatialBlend = 0.75f;
            source.outputAudioMixerGroup = FindFxGroup();
            EnemyAIController ai = root.GetComponent<EnemyAIController>();
            Set(ai, "reactionAudioSource", source);
            Set(ai, "hurtShriek", AssetDatabase.LoadAssetAtPath<AudioClip>(ShriekPath));
            Set(ai, "behaviorProfile", profile);
            Set(ai, "rangedAttack", root.GetComponent<EnemyRangedAttack>());

            if (archetype == EnemyArchetype.GreenSpider)
            {
                EnemyRangedAttack ranged = GetOrAdd<EnemyRangedAttack>(root);
                Set(ranged, "projectileResourceName", "Prefabs/Enemies/Projectiles/WebProjectile");
                Set(ranged, "preferredRange", 4.2f);
                Set(ranged, "status", PlayerStatusType.Webbed);
                Set(ranged, "statusDuration", 2.25f);
                Set(ai, "rangedAttack", ranged);
                Set(ai, "chaseSpeed", 2.9f);
                Set(ai, "patrolSpeed", 1.15f);
            }
            else if (archetype == EnemyArchetype.WhiteSpider)
            {
                EnemyRangedAttack ranged = GetOrAdd<EnemyRangedAttack>(root);
                Set(ranged, "projectileResourceName", "Prefabs/Enemies/Projectiles/MagicProjectile");
                Set(ranged, "preferredRange", 5.5f);
                Set(ranged, "damage", 2);
                Set(ranged, "statusDuration", 0f);
                Set(ranged, "areaRadius", 0.8f);
                Set(ai, "rangedAttack", ranged);
            }
            else if (archetype == EnemyArchetype.MotherSpider)
            {
                Set(ai, "chaseSpeed", 0.8f);
                Set(ai, "patrolSpeed", 0.45f);
            }
            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    private static void CreateProjectiles()
    {
        CreateProjectile("WebProjectile", new Color(0.75f, 0.82f, 0.72f), 0.16f);
        CreateProjectile("ArrowProjectile", new Color(0.55f, 0.3f, 0.1f), 0.12f);
        CreateProjectile("MagicProjectile", new Color(0.45f, 0.85f, 1f), 0.2f);
    }

    private static void CreateProjectile(string name, Color color, float radius)
    {
        GameObject root = new GameObject(name);
        PhotonView view = root.AddComponent<PhotonView>();
        SphereCollider collider = root.AddComponent<SphereCollider>();
        collider.radius = radius;
        collider.isTrigger = true;
        EnemyProjectile projectile = root.AddComponent<EnemyProjectile>();
        view.ObservedComponents = new List<Component> { projectile };
        view.Synchronization = ViewSynchronization.UnreliableOnChange;

        GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Quad);
        visual.name = "Visual";
        Object.DestroyImmediate(visual.GetComponent<Collider>());
        visual.transform.SetParent(root.transform, false);
        visual.transform.localScale = Vector3.one * radius * 2f;
        Renderer renderer = visual.GetComponent<Renderer>();
        string materialPath = PlaceholderMaterialFolder + "/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(material, materialPath);
        }
        material.color = color;
        EditorUtility.SetDirty(material);
        renderer.sharedMaterial = material;

        PrefabUtility.SaveAsPrefabAsset(root, ProjectileFolder + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
    }

    private static void CreateNonSpiderEnemies()
    {
        Dictionary<string, Sprite> sprites = LoadPlaceholderSprites();
        CreateEnemy("Goblin_Sword", sprites, EnemyArchetype.GoblinSword, 5, 2, 1.8f,
            null);
        CreateEnemy("Goblin_Bow", sprites, EnemyArchetype.GoblinBow, 4, 1, 1.7f,
            typeof(EnemyRangedAttack));
        CreateEnemy("Goblin_Staff", sprites, EnemyArchetype.GoblinStaff, 4, 1, 1.55f,
            typeof(GoblinStaffHealer));
        CreateEnemy("Cyclops", sprites, EnemyArchetype.Cyclops, 12, 2, 1.05f,
            typeof(CyclopsSmash));
        CreateEnemy("BattleShip_SpikesDemon", sprites, EnemyArchetype.SpikesDemon, 10, 2, 1.35f,
            typeof(SpikesDemonCharge));
    }

    private static void CreateEnemy(string name, Dictionary<string, Sprite> sprites,
        EnemyArchetype archetype, int maxHealth, int attackDamage, float chaseSpeed,
        params System.Type[] modules)
    {
        GameObject root = new GameObject(name);
        root.layer = 10;
        Rigidbody body = root.AddComponent<Rigidbody>();
        body.useGravity = false;
        body.constraints = RigidbodyConstraints.FreezeRotation;
        CapsuleCollider collider = root.AddComponent<CapsuleCollider>();
        collider.radius = archetype == EnemyArchetype.Cyclops ? 0.7f : 0.42f;
        collider.height = archetype == EnemyArchetype.Cyclops ? 1.5f : 0.8f;
        collider.center = Vector3.up * collider.height * 0.5f;
        PhotonView view = root.AddComponent<PhotonView>();
        NetworkHealth health = root.AddComponent<NetworkHealth>();
        EnemyAIController ai = root.AddComponent<EnemyAIController>();
        EnemyBehaviorProfile profile = root.AddComponent<EnemyBehaviorProfile>();
        profile.ConfigureRuntime(archetype);

        Set(health, "maxHealth", maxHealth);
        Set(health, "currentHealth", maxHealth);
        Set(health, "damageColliders", new Collider[] { collider });
        Set(ai, "attackDamage", attackDamage);
        Set(ai, "chaseSpeed", chaseSpeed);
        Set(ai, "behaviorProfile", profile);

        GameObject visual = new GameObject("Visual");
        visual.layer = 10;
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = Vector3.up * 0.35f;
        visual.transform.localRotation = Quaternion.Euler(60f, 0f, 0f);
        SpriteRenderer spriteRenderer = visual.AddComponent<SpriteRenderer>();
        string spriteName = archetype == EnemyArchetype.GoblinSword ? "GoblinSword" :
            archetype == EnemyArchetype.GoblinBow ? "GoblinBow" :
            archetype == EnemyArchetype.GoblinStaff ? "GoblinStaff" :
            archetype == EnemyArchetype.SpikesDemon ? "SpikesDemon" : name;
        if (sprites.TryGetValue(spriteName, out Sprite sprite))
            spriteRenderer.sprite = sprite;
        spriteRenderer.sortingOrder = 3;
        if (archetype == EnemyArchetype.Cyclops)
            visual.transform.localScale = Vector3.one * 1.25f;

        if (modules != null)
        {
            foreach (System.Type module in modules)
                if (module != null) root.AddComponent(module);
        }

        if (archetype == EnemyArchetype.GoblinSword ||
            archetype == EnemyArchetype.GoblinBow ||
            archetype == EnemyArchetype.GoblinStaff)
        {
            root.AddComponent<GoblinPackMember>();
        }

        if (archetype == EnemyArchetype.GoblinBow)
        {
            EnemyRangedAttack ranged = root.GetComponent<EnemyRangedAttack>();
            Set(ranged, "projectileResourceName", "Prefabs/Enemies/Projectiles/ArrowProjectile");
            Set(ranged, "preferredRange", 5f);
            Set(ranged, "statusDuration", 0f);
            Set(ai, "rangedAttack", ranged);
        }
        if (archetype == EnemyArchetype.SpikesDemon)
        {
            GameObject weakPoint = new GameObject("WeakPoint");
            weakPoint.transform.SetParent(visual.transform, false);
            weakPoint.transform.localPosition = new Vector3(0f, 0.45f, -0.02f);
            SpriteRenderer weakRenderer = weakPoint.AddComponent<SpriteRenderer>();
            weakRenderer.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>("UI/Skin/Knob.psd");
            weakRenderer.color = new Color(1f, 0.42f, 0.05f);
            weakRenderer.sortingOrder = 5;
            weakPoint.transform.localScale = Vector3.one * 0.2f;
            weakPoint.layer = 10;
            SphereCollider weakCollider = weakPoint.AddComponent<SphereCollider>();
            weakCollider.radius = 0.5f;
            weakCollider.isTrigger = true;
            weakPoint.AddComponent<SpikesWeakPointDamageable>();
            Set(root.GetComponent<SpikesDemonCharge>(), "weakPointVisual", weakPoint);
        }

        view.ObservedComponents = new List<Component> { health, ai };
        view.Synchronization = ViewSynchronization.UnreliableOnChange;
        PrefabUtility.SaveAsPrefabAsset(root, EnemyFolder + "/" + name + ".prefab");
        Object.DestroyImmediate(root);
    }

    private static T GetOrAdd<T>(GameObject root) where T : Component
    {
        T component = root.GetComponent<T>();
        return component != null ? component : root.AddComponent<T>();
    }

    private static void Set(Object target, string propertyName, object value)
    {
        if (target == null)
            return;
        SerializedObject serialized = new SerializedObject(target);
        SerializedProperty property = serialized.FindProperty(propertyName);
        if (property == null)
        {
            Debug.LogWarning($"[Enemy Setup] Missing serialized field {propertyName} on {target.GetType().Name}.");
            return;
        }
        if (value is int integer) property.intValue = integer;
        else if (value is float number) property.floatValue = number;
        else if (value is bool boolean) property.boolValue = boolean;
        else if (value is string text) property.stringValue = text;
        else if (value is System.Enum enumeration) property.enumValueIndex = System.Convert.ToInt32(enumeration);
        else if (value is Object unityObject) property.objectReferenceValue = unityObject;
        else if (value is Collider[] colliders)
        {
            property.arraySize = colliders.Length;
            for (int i = 0; i < colliders.Length; i++)
                property.GetArrayElementAtIndex(i).objectReferenceValue = colliders[i];
        }
        serialized.ApplyModifiedPropertiesWithoutUndo();
    }

    private static AudioMixerGroup FindFxGroup()
    {
        return AssetDatabase.LoadAllAssetsAtPath(MixerPath)
            .OfType<AudioMixerGroup>()
            .FirstOrDefault(group => group.name == "FX");
    }
}

[InitializeOnLoad]
public static class UnothEnemyExpansionAutoSetup
{
    private const string VersionKey = "Unoth.EnemyExpansion.SetupVersion";
    private const int CurrentVersion = 3;

    static UnothEnemyExpansionAutoSetup()
    {
        EditorApplication.delayCall += TryRun;
    }

    private static void TryRun()
    {
        if (EditorPrefs.GetInt(VersionKey, 0) >= CurrentVersion)
            return;
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            EditorApplication.playModeStateChanged += OnPlayModeChanged;
            return;
        }

        try
        {
            UnothEnemyExpansionSetup.ConfigureAll();
            EditorPrefs.SetInt(VersionKey, CurrentVersion);
        }
        catch (System.Exception exception)
        {
            Debug.LogError("[Enemy Setup] Automatic configuration failed: " + exception);
        }
    }

    private static void OnPlayModeChanged(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredEditMode)
            return;
        EditorApplication.playModeStateChanged -= OnPlayModeChanged;
        EditorApplication.delayCall += TryRun;
    }
}
#endif
