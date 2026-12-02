using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Reflection;
using TopiaForge.ModManager.Core;
using TopiaForge.Mods;

namespace TopiaForge.ModManager
{
    public sealed partial class ModRuntime
    {
        private void DispatchSceneActivatedCore(
            SceneLoadEvent scene,
            int sceneInstanceId,
            bool publishDetailedLoadEvent)
        {
            RefreshRuntimeCapabilities();
            var lifecycle = new SceneLifecycleEvent(sceneInstanceId, scene.SceneName,
                SceneLifecyclePhase.Activated, scene.Mode, isActive: true);
            PublishSessionSceneLifecycle(lifecycle);
            var count = loadedMods.Count;
            for (var index = 0; index < count && index < loadedMods.Count; index++)
            {
                var loaded = loadedMods[index];
                try
                {
                    // Legacy string-only subscribers retain their one-callback-per-load behavior. The detailed
                    // load stream keeps its established activation callback for additive transitions; Single loads
                    // can suppress that compatibility callback while still publishing an exact lifecycle activation.
                    if (publishDetailedLoadEvent)
                    {
                        loaded.Context.RaiseSceneActivated(scene);
                    }
                    loaded.Context.RaiseSceneLifecycle(lifecycle);
                    sceneFailureLogged.Remove(loaded.Manifest.Id);
                }
                catch (Exception ex)
                {
                    if (sceneFailureLogged.Add(loaded.Manifest.Id))
                    {
                        logger.Error(ex, "Mod failed during SceneActivated '" + scene.SceneName + "': " + loaded.Manifest.Id);
                    }
                }
            }
        }

        private void DispatchSceneUnloadedCore(SceneLifecycleEvent scene)
        {
            NetworkSceneUnloaded(scene.SceneInstanceId);
            DispatchSceneLifecycleCore(scene, "SceneUnloaded");
        }

        private void DispatchInitialBackgroundSceneCore(SceneLifecycleEvent scene)
        {
            NetworkSceneLoaded(scene.SceneInstanceId);
            DispatchSceneLifecycleCore(scene, "InitialSceneLoaded");
        }

        private void DispatchSceneLifecycleCore(SceneLifecycleEvent scene, string phase)
        {
            RefreshRuntimeCapabilities();
            PublishSessionSceneLifecycle(scene);
            var count = loadedMods.Count;
            for (var index = 0; index < count && index < loadedMods.Count; index++)
            {
                var loaded = loadedMods[index];
                try
                {
                    loaded.Context.RaiseSceneLifecycle(scene);
                    sceneFailureLogged.Remove(loaded.Manifest.Id);
                }
                catch (Exception ex)
                {
                    if (sceneFailureLogged.Add(loaded.Manifest.Id))
                    {
                        logger.Error(ex, "Mod failed during " + phase + " '" + scene.SceneName + "': " + loaded.Manifest.Id);
                    }
                }
            }

            RefreshRuntimeCapabilities();
        }

        private void PublishSessionSceneLifecycle(SceneLifecycleEvent scene)
        {
            if (scene.IsActive && scene.Phase != SceneLifecyclePhase.Unloaded) followedScene.Activated(scene.SceneName, scene.SceneInstanceId);
            if (!(sessionShutdown is IRuntimeSessionSceneObserver observer)) return;
            try { observer.OnSceneLifecycle(scene); }
            catch (Exception exception)
            {
                try { logger.Error(exception, "Session scene-policy observation failed."); }
                catch { /* Independent package scene delivery must still proceed. */ }
            }
        }

        private void DispatchFixedUpdate(GameTimeSample sample)
        {
            UnityMainThreadGuard.AssertCurrent();
            var count = loadedMods.Count;
            for (var index = 0; index < count; index++)
            {
                loadedMods[index].Context.RaiseFixedUpdate(sample);
            }
        }

        private void DispatchLateUpdate(GameTimeSample sample)
        {
            UnityMainThreadGuard.AssertCurrent();

            // Replicas move to where a joined player should see them before any mod reads them.
            multiplayer.BeforeModsLateUpdate(sample);
            var count = loadedMods.Count;
            for (var index = 0; index < count; index++)
            {
                loadedMods[index].Context.RaiseLateUpdate(sample);
            }
        }

        private void RefreshRuntimeCapabilities()
        {
            UnityMainThreadGuard.AssertCurrent();
            var voiceAvailable = RuntimeCapabilityProbe.Refresh(runtimeInfo, serviceRegistry);
            if (coreGameplayServices is CoreGameplayServices native) native.SetCaptionVoiceCapability(voiceAvailable);
        }

        private Assembly? ResolveAssembly(object sender, ResolveEventArgs args)
        {
            AssemblyName requested;
            try
            {
                requested = new AssemblyName(args.Name);
            }
            catch
            {
                return null;
            }

            var requesterOwner = ResolveRequesterOwner(args.RequestingAssembly) ?? loadingOwnerId;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                AssemblyName definition;
                try
                {
                    definition = assembly.GetName();
                }
                catch
                {
                    continue;
                }

                if (!ModAssemblyResolutionCatalog.IdentityMatches(requested, definition))
                {
                    continue;
                }

                if (!assemblyOwners.TryGetValue(assembly, out var candidateOwner))
                {
                    candidateOwner = ResolveRequesterOwner(assembly);
                }

                // Runtime/framework assemblies are globally visible. Private mod assemblies are visible only
                // to their owner and that owner's explicit dependency consumers.
                if (candidateOwner == null ||
                    (requesterOwner != null &&
                     assemblyCatalog?.IsOwnerVisible(requesterOwner, candidateOwner) == true))
                {
                    return assembly;
                }
            }

            var candidate = assemblyCatalog?.FindCandidate(requesterOwner, requested);
            if (candidate == null)
            {
                return null;
            }

            var resolved = Assembly.LoadFrom(candidate);
            if (assemblyCatalog!.TryGetOwner(candidate, out var resolvedOwner))
            {
                RegisterAssemblyOwner(resolved, resolvedOwner);
            }

            return resolved;
        }

        private static Exception CombineCleanupFailures(Exception? current, Exception next)
        {
            return current == null ? next : new AggregateException(current, next);
        }

        private static Exception UnwrapInvocationException(Exception exception)
        {
            while (exception is TargetInvocationException invocation && invocation.InnerException != null)
            {
                exception = invocation.InnerException;
            }

            return exception;
        }

        private string? ResolveRequesterOwner(Assembly? assembly)
        {
            if (assembly == null)
            {
                return null;
            }

            if (assemblyOwners.TryGetValue(assembly, out var owner))
            {
                return owner;
            }

            try
            {
                return assemblyCatalog != null && assemblyCatalog.TryGetOwner(assembly.Location, out owner)
                    ? owner
                    : null;
            }
            catch
            {
                return null;
            }
        }

        private void RegisterAssemblyOwner(Assembly assembly, string owner)
        {
            if (assemblyOwners.TryGetValue(assembly, out var existingOwner) &&
                !string.Equals(existingOwner, owner, StringComparison.OrdinalIgnoreCase))
            {
                throw new FileLoadException("Assembly '" + assembly.FullName + "' is already owned by "
                    + existingOwner + " and cannot also be loaded for " + owner + ".");
            }

            assemblyOwners[assembly] = owner;
        }

        private void CleanupOwnedFrameworkServices(string ownerModId)
        {
            try
            {
                sceneCoordinator.ReleaseOwner(ownerModId);
            }
            catch (Exception ex)
            {
                logger.Error(ex, "Scene claim cleanup failed for " + ownerModId + ".");
            }
        }
    }
}
