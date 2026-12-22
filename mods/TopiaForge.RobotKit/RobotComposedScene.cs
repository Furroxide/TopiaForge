using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using TopiaForge.Mods;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace TopiaForge.RobotKit
{
    // Clean-room, guarded bindings to the native entity builder. No active scene import or prefab cloning.
    internal sealed class RobotComposedScene
    {
        private const BindingFlags PublicInstance = BindingFlags.Public | BindingFlags.Instance;
        private readonly object config, project, entity;
        private readonly RobotComposedCurrentness currentness;
        private readonly Type builderType, ownerType, reportType;
        private readonly MethodInfo build, addOwner, destroyAssets;
        private readonly bool hasPlacement;
        private bool bodyOnly;

        private RobotComposedScene(Func<WorldSessionSnapshot?> world, WorldSessionSnapshot state,
            Component host, object config, object sceneRoot, Transform mapRoot, object project, object entity)
        {
            this.config = config; this.project = project; this.entity = entity;
            currentness = new RobotComposedCurrentness(world, state, host, config, sceneRoot, mapRoot);
            builderType = Type.GetType("UgcSceneBuilder, GameCode", true)!; ownerType = Type.GetType("UgcRuntimeAssetOwner, GameCode", true)!;
            reportType = Type.GetType("UgcImportReport, GameCode", true)!;
            var legacy = builderType.GetMethod("BuildEntity", PublicInstance | BindingFlags.ExactBinding, null,
                new[] { project.GetType(), entity.GetType(), typeof(Transform) }, null);
            hasPlacement = legacy == null;
            if (legacy != null)
            {
                build = legacy;
            }
            else
            {
                // In 2679 the public builder takes a fourth, optional prefab placement.
                // A composed robot is a standalone entity with no placement override.
                var placement = builderType.Assembly.GetType("UgcPrefabPlacement", true)!;
                build = builderType.GetMethod("BuildEntity", PublicInstance | BindingFlags.ExactBinding, null,
                    new[] { project.GetType(), entity.GetType(), typeof(Transform), placement }, null)
                    ?? throw new InvalidOperationException("Native robot builder is unavailable.");
                var last = build.GetParameters()[3];
                Require(last.ParameterType == placement && !placement.IsValueType && last.IsOptional && last.DefaultValue == null);
            }
            Require(!build.IsGenericMethod && build.ReturnType == typeof(GameObject));
            addOwner = RequireMethod(builderType, "GetOrAddAssetOwner", true, ownerType, typeof(Transform));
            destroyAssets = RequireMethod(ownerType, "DestroyOwnedAssets", false, typeof(void));
            // Build 2640's builder collects import problems in a caller-owned report. Each build gets a fresh one.
            Require(builderType.GetConstructor(new[] { config.GetType(), reportType }) != null
                && reportType.GetConstructor(Type.EmptyTypes) != null);
        }

        internal static RobotPrefabCandidate? Discover(Func<WorldSessionSnapshot?>? world) => Discover(world, out _);

        internal static RobotPrefabCandidate? Discover(Func<WorldSessionSnapshot?>? world, out bool notPresent)
        {
            notPresent = false;
            if (world == null) return null;
            WorldSessionSnapshot? state = null;
            try
            {
                state = world();
                // Every run replaces the session's reason; a success or a later run never shows an older one.
                RobotKitDiagnostics.ClearComposedDiscovery(state);
                if (state == null || !CanSpawn(state.Phase) || state.Session == null || state.World?.Map?.IsAlive != true) return null;
                var scene = default(Scene);
                for (var index = 0; index < SceneManager.sceneCount; index++)
                {
                    var candidate = SceneManager.GetSceneAt(index);
                    if (candidate.handle == state.World.Scene.InstanceId) { scene = candidate; break; }
                }
                if (!scene.IsValid() || !scene.isLoaded) return Refuse(state, RobotComposedRefusal.SceneUnavailable);
                var hosts = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren(Type.GetType("UgcImportHostSceneController, GameCode", true)!, true)).ToArray();
                if (hosts.Length != 1) return Refuse(state, RobotComposedRefusal.HostCount);
                var host = hosts[0];
                var config = ReadProperty(host, "RuntimeAssetConfig", Type.GetType("UgcRuntimeAssetConfig, GameCode", true)!);
                var sceneRoot = ReadProperty(host, "SceneRoot", Type.GetType("UgcSceneRoot, GameCode", true)!);
                if (config == null || sceneRoot == null) return Refuse(state, RobotComposedRefusal.ContextUnverified);
                var mapRoot = ReadProperty(sceneRoot, "ActiveImportRoot", typeof(Transform)) as Transform;
                if (mapRoot is null) return Refuse(state, RobotComposedRefusal.ContextUnverified);
                if (mapRoot == null || mapRoot.gameObject.scene.handle != scene.handle) return Refuse(state, RobotComposedRefusal.MapRoot);
                var map = Property(config, "PrefabSceneMap", Type.GetType("UgcPrefabSceneMap, GameCode", true)!);
                var entries = Property(map, "Entries", Type.GetType("UgcPrefabSceneMap+Entry, GameCode", true)!.MakeArrayType()) as Array;
                if (entries == null || entries.Length > 256) return Refuse(state, RobotComposedRefusal.EntryBudget);
                RobotComposedScene? selected = null;
                foreach (var entry in entries)
                {
                    if (entry == null || !RobotComposedSceneShape.IsMunicipalPath(GameReflection.GetFieldValue(entry, "scenePath") as string)) continue;
                    if (!(GameReflection.GetFieldValue(entry, "sceneJson") is string json)
                        || !RobotComposedSceneShape.TryRead(json, out var data)) return Refuse(state, RobotComposedRefusal.SceneShape);
                    // Re-serialize parsed data: the native serializer receives plain data and explicit safe settings.
                    var sceneId = data!.TryGetValue("id", out var id) ? id as string : null;
                    if (string.IsNullOrEmpty(sceneId)) return Refuse(state, RobotComposedRefusal.SceneIdentity);
                    if (!Load(data, sceneId!, out var project, out var entity, out var loadRefusal)) return Refuse(state, loadRefusal);
                    var bodyOnly = false;
                    if (!ReferencesResolve(config, map, project!, entity!, out var referenceRefusal))
                    {
                        // Only unprepared catalogue content may fall back to the body. Rebuild the entity without
                        // its personality and lore and run every check again, so any body-part, voice or other
                        // catalogue gap still refuses.
                        if (referenceRefusal != RobotComposedRefusal.CatalogAssetsUnavailable) return Refuse(state, referenceRefusal);
                        WithoutCharacter(data);
                        if (!Load(data, sceneId!, out project, out entity, out _)
                            || !ReferencesResolve(config, map, project!, entity!, out _)) return Refuse(state, referenceRefusal);
                        bodyOnly = true;
                    }
                    // Ambiguous catalog identities are unavailable rather than chosen by ordering.
                    if (selected != null) return Refuse(state, RobotComposedRefusal.AmbiguousIdentity);
                    selected = new RobotComposedScene(world, state, host, config, sceneRoot, mapRoot, project!, entity!) { bodyOnly = bodyOnly };
                }
                notPresent = selected == null;
                if (selected == null) return Refuse(state, RobotComposedRefusal.NotPresent);
                if (selected.bodyOnly) RobotKitDiagnostics.ReportComposedDiscovery(state, RobotComposedRefusal.CharacterUnprepared);
                return new RobotPrefabCandidate(RobotComposedReferences.MunicipalId, "MuniciPal", selected.Create, selected.AdmitsSpawns,
                    selected.bodyOnly);
            }
            catch (Exception)
            {
                return Refuse(state, RobotComposedRefusal.NativeBinding);
            }
        }

        private static bool Load(Dictionary<string, object?> data, string sceneId, out object? project, out object? entity,
            out RobotComposedRefusal refusal)
        {
            entity = null;
            refusal = RobotComposedRefusal.EntityShape;
            var envelope = new Dictionary<string, object?>
            {
                ["scenes"] = new Dictionary<string, object?> { [sceneId] = data },
                ["assets"] = new Dictionary<string, object?>(),
                ["local-assets"] = new Dictionary<string, object?>()
            };
            project = DeserializeProject(MiniJson.Serialize(envelope));
            // Check the native alias and serializer result as well as the input envelope. This
            // synchronous factory owns no asset catalogue and must not acquire one through defaults.
            if (!(GameReflection.GetFieldValue(project, "assets") is IDictionary assets) || assets.Count != 0
                || !(GameReflection.GetFieldValue(project, "localAssets") is IDictionary localAssets) || localAssets.Count != 0)
            {
                refusal = RobotComposedRefusal.ProjectCatalogShape;
                return false;
            }
            var nativeScenes = GameReflection.GetFieldValue(project, "scenes") as IDictionary;
            var nativeScene = nativeScenes?[sceneId];
            if (nativeScene == null || nativeScene.GetType() != Type.GetType("UgcExportScene, GameCode", true)!) return false;
            var entities = GameReflection.GetFieldValue(nativeScene, "entities") as IDictionary;
            if (entities?.Count != 1) return false;
            entity = entities.Values.Cast<object>().Single();
            return entity != null && entity.GetType() == Type.GetType("UgcExportEntity, GameCode", true)!;
        }

        // The body-only fallback: the agent keeps its voice, and its personality and about (lore) references go.
        private static void WithoutCharacter(Dictionary<string, object?> data)
        {
            foreach (var record in ((Dictionary<string, object?>)data["entities"]!).Values)
            {
                var components = (Dictionary<string, object?>)((Dictionary<string, object?>)record!)["components"]!;
                var agent = (Dictionary<string, object?>)components["agent"]!;
                if (agent.ContainsKey("personality")) agent["personality"] = "";
                agent.Remove("about");
            }
        }

        private static RobotPrefabCandidate? Refuse(WorldSessionSnapshot? state, RobotComposedRefusal reason)
        {
            RobotKitDiagnostics.ReportComposedDiscovery(state, reason);
            return null;
        }

        private GameObject Create(Transform incubator)
        {
            currentness.RequireVerified();
            var parent = new GameObject("RobotKit Composed Agent");
            parent.SetActive(false);
            parent.transform.SetParent(incubator, false);
            var lease = parent.AddComponent<RobotComposedLifetime>();
            lease.Initialize(ownerType, destroyAssets);
            lease.Current = IsCurrent;
            try
            {
                // Force native ownership onto this brand-new subtree, never the provider or active map root.
                var owner = addOwner.Invoke(null, new object[] { parent.transform }) as Component;
                Require(owner != null && owner.transform == parent.transform);
                var report = Activator.CreateInstance(reportType);
                var builder = Activator.CreateInstance(builderType, config, report);
                var arguments = hasPlacement ? new object?[] { project, entity, parent.transform, null }
                    : new object[] { project, entity, parent.transform };
                var actor = build.Invoke(builder, arguments) as GameObject;
                RobotKitDiagnostics.ReportImportProblems("building a composed robot", report);
                Require(actor != null && actor.transform.IsChildOf(parent.transform) && !actor.activeInHierarchy);
                lease.Actor = actor;
                currentness.RequireVerified();
                Require(GameReflection.HasComponent(actor!, "RobotBody")
                    && GameReflection.HasComponent(actor!, "LLMAgent") && GameReflection.HasComponent(actor!, "AgentHead")
                    && GameReflection.HasComponent(actor!, "LocomotionController"));
                actor!.SetActive(false);
                return actor;
            }
            catch { lease.Dispose(); throw; }
        }

        private bool IsCurrent()
        {
            return currentness.IsCurrent();
        }

        private bool AdmitsSpawns() => currentness.AdmitsSpawns();

        private static bool CanSpawn(WorldSessionPhase phase) => phase == WorldSessionPhase.StartingMode || phase == WorldSessionPhase.Running;

        private static bool ReferencesResolve(object config, object sceneMap, object project, object entity,
            out RobotComposedRefusal refusal)
        {
            refusal = RobotComposedRefusal.EntityReferencesShape;
            var components = GameReflection.GetFieldValue(entity, "components");
            if (components == null || components.GetType() != Type.GetType("UgcExportEntityComponents, GameCode", true)!
                || !(GameReflection.GetFieldValue(components, "humanoidBodyParts") is IDictionary parts)) return false;
            // This synchronous factory has not prepared catalog lore for its empty project.
            // A part or voice resolver cannot attest personality/about data, even for equal strings.
            var preparedCatalogAssets = new HashSet<string>(StringComparer.Ordinal);
            var builder = Type.GetType("UgcSceneBuilder, GameCode", true)!;
            string Literal(string name)
            {
                var field = builder.GetField(name, BindingFlags.NonPublic | BindingFlags.Static);
                Require(field != null && field.IsLiteral && field.FieldType == typeof(string));
                return (string)field!.GetRawConstantValue()!;
            }
            var plastic = Literal("PlasticMaterialField"); var metal = Literal("MetalMaterialField");
            var partMap = Property(config, "RobotPartMap", Type.GetType("UgcRobotPartMap, GameCode", true)!);
            var partType = Type.GetType("ComposerPartType, GameCode", true)!;
            var resolve = RequireMethod(partMap.GetType(), "TryResolve", false, typeof(bool), typeof(string), partType.MakeByRefType(), typeof(GameObject).MakeByRefType());
            refusal = RobotComposedRefusal.BodyPartUnavailable;
            foreach (DictionaryEntry part in parts)
            {
                if (!(part.Key is string slot) || !(part.Value is string uri)) return false;
                // Preserve native symbolic materials unchanged; BuildEntity owns their interpretation.
                if (slot == plastic || slot == metal) continue;
                var names = Enum.GetNames(partType).Where(n => string.Equals(n, slot, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (names.Length != 1) return false;
                if (string.IsNullOrEmpty(uri)) continue;
                var args = new object?[] { uri, null, null };
                if (!(resolve.Invoke(partMap, args) is true) || !Equals(args[1], Enum.Parse(partType, names[0]))
                    || !(args[2] is GameObject prefab) || prefab == null || prefab.scene.IsValid()) return false;
            }
            refusal = RobotComposedRefusal.EntityReferencesShape;
            var agent = GameReflection.GetFieldValue(components, "agent");
            if (agent == null || agent.GetType() != Type.GetType("UgcAgentComponent, GameCode", true)!) return false;
            var voice = GameReflection.GetFieldValue(agent, "voiceset") as string;
            if (!string.IsNullOrEmpty(voice))
            {
                refusal = RobotComposedRefusal.VoiceUnavailable;
                var voiceMap = Property(config, "VoiceMap", Type.GetType("UgcVoiceMap, GameCode", true)!);
                var args = new object?[] { voice, null };
                var method = RequireMethod(voiceMap.GetType(), "TryResolve", false, typeof(bool), typeof(string), Type.GetType("TTSVoiceAsset, GameCode", true)!.MakeByRefType());
                if (!(method.Invoke(voiceMap, args) is true) || !(args[1] is UnityEngine.Object asset) || asset == null) return false;
            }
            var loader = Type.GetType("UgcCatalogLoreLoader, GameCode", true)!;
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.ExactBinding;
            var collector = loader.GetMethod("CollectReferencedAssetUris", flags, null,
                new[] { project.GetType(), sceneMap.GetType() }, null);
            object[] arguments;
            if (collector == null)
            {
                // The new overload scopes asset discovery to an explicit entity sequence.
                // Only pass the one entity whose private envelope has passed validation.
                var entityType = entity.GetType();
                var sequence = typeof(IEnumerable<>).MakeGenericType(entityType);
                collector = loader.GetMethod("CollectReferencedAssetUris", flags, null,
                    new[] { project.GetType(), sequence, sceneMap.GetType() }, null);
                var entities = Array.CreateInstance(entityType, 1);
                entities.SetValue(entity, 0);
                arguments = new object[] { project, entities, sceneMap };
            }
            else arguments = new[] { project, sceneMap };
            Require(collector != null && !collector.IsGenericMethod && collector.ReturnType == typeof(IReadOnlyList<string>));
            var assets = collector!.Invoke(null, arguments) as IReadOnlyList<string>;
            return RobotComposedReferences.AllAssetsResolved(assets, preparedCatalogAssets, out refusal);
        }

        private static object DeserializeProject(string json)
        {
            var settingsType = Type.GetType("Newtonsoft.Json.JsonSerializerSettings, Newtonsoft.Json", true)!;
            var settings = Activator.CreateInstance(settingsType)!;
            foreach (var pair in new[] { ("TypeNameHandling", "None"), ("MetadataPropertyHandling", "Ignore"), ("MissingMemberHandling", "Error") })
            {
                var property = settingsType.GetProperty(pair.Item1)!;
                property.SetValue(settings, Enum.Parse(property.PropertyType, pair.Item2));
            }
            settingsType.GetProperty("MaxDepth")!.SetValue(settings, (int?)16);
            var convert = Type.GetType("Newtonsoft.Json.JsonConvert, Newtonsoft.Json", true)!;
            return RequireMethod(convert, "DeserializeObject", true, typeof(object), typeof(string), typeof(Type), settingsType)
                .Invoke(null, new[] { json, (object)Type.GetType("UgcExportProject, GameCode", true)!, settings }) ?? throw new InvalidOperationException();
        }

        private static object Property(object instance, string name, Type type) =>
            ReadProperty(instance, name, type) ?? throw new InvalidOperationException();

        private static object? ReadProperty(object instance, string name, Type type)
        {
            var property = instance.GetType().GetProperty(name, PublicInstance);
            Require(property != null && property.PropertyType == type && property.GetIndexParameters().Length == 0);
            return property!.GetValue(instance);
        }
        private static MethodInfo RequireMethod(Type type, string name, bool isStatic, Type returns, params Type[] parameters)
        {
            var method = type.GetMethod(name, BindingFlags.Public | (isStatic ? BindingFlags.Static : BindingFlags.Instance), null, parameters, null);
            Require(method != null && method.ReturnType == returns);
            return method!;
        }
        private static void Require(bool condition) { if (!condition) throw new InvalidOperationException("Native composed robot context is unavailable."); }
    }
}
