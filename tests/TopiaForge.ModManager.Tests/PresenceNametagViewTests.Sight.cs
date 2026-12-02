namespace TopiaForge.ModManager.Tests
{
    internal static partial class PresenceNametagViewTests
    {
        private const string SightProbe = """
            using System;
            using System.Linq;
            using TopiaForge.ModManager;
            using TopiaForge.Mods;
            using TopiaForge.Mods.Internal;
            using UnityEngine;

            public static partial class NametagProbe
            {
                public static void RunSight()
                {
                    SightRays();
                    SightHysteresisAndFade();
                    Console.WriteLine("Presence name-tag sight passed: exact head/chest casts, static filter, hysteresis and resolved opacity.");
                }

                private static void SightRays()
                {
                    var sight = new UnityNametagSight();
                    var camera = new Vec3(1f, 1.75f, 3f);
                    var head = new Vec3(5f, 2.2f, 9f);
                    var viewerObject = new GameObject();
                    var targetObject = new GameObject();
                    var viewer = UnityNametagSight.ColliderRoot(new NativeEntity(viewerObject));
                    var target = UnityNametagSight.ColliderRoot(new NativeEntity(targetObject));
                    Check(ReferenceEquals(viewer, viewerObject.transform) && ReferenceEquals(target, targetObject.transform),
                        "native entity wrappers supply the roots of the viewer and target colliders");
                    var viewerBody = new Collider { transform = viewer };
                    var targetBody = new Collider { transform = new Transform { Parent = new Transform { Parent = target } } };
                    var movingBody = new Collider { attachedRigidbody = new Rigidbody() };
                    var articulation = new Collider { attachedArticulationBody = new ArticulationBody() };
                    var character = new CharacterController();
                    var trigger = new Collider { IsTrigger = true };
                    Physics.Upper = [viewerBody, targetBody, movingBody, articulation, character, trigger];
                    Physics.Lower = [];
                    Physics.UpperHeight = head.Y;
                    Physics.Calls = 0;
                    Check(sight.HasSight(camera, head, viewer, target, out var slots) && slots == 1 && Physics.Calls == 1,
                        "a clear head completes the sample after ignoring the player colliders, moving bodies and trigger");
                    Check(Physics.Mask == Physics.AllLayers && Physics.Query == QueryTriggerInteraction.Ignore,
                        "cast includes every layer and explicitly ignores triggers");
                    Check(Near(Physics.Start.x, camera.X) && Near(Physics.Start.y, camera.Y) && Near(Physics.Start.z, camera.Z),
                        "cast starts at the camera");
                    Check(Near(Physics.Endpoint.x, head.X) && Near(Physics.Endpoint.y, head.Y) && Near(Physics.Endpoint.z, head.Z),
                        "first cast ends exactly at the geometric head");
                    var buffer = Physics.Buffer;

                    Physics.Upper = [new Collider()];
                    Check(sight.HasSight(camera, head, viewer, target, out slots) && slots == 2 && Physics.Calls == 3,
                        "one clear point is enough after a blocked head");
                    Check(Near(Physics.Endpoint.x, head.X) && Near(Physics.Endpoint.y, head.Y - .6f) && Near(Physics.Endpoint.z, head.Z),
                        "the second cast ends 0.6 meters below the head");
                    Check(ReferenceEquals(Physics.Buffer, buffer), "both casts share the same preallocated hit buffer");

                    Physics.Lower = [new Collider()];
                    Check(!sight.HasSight(camera, head, viewer, target, out slots) && slots == 2 && Physics.Calls == 5,
                        "static geometry at both points blocks the tag");
                    Physics.Upper = Physics.Lower = Enumerable.Repeat(targetBody, buffer.Length + 1).ToArray();
                    Check(!sight.HasSight(camera, head, viewer, target, out _),
                        "a truncated hit buffer cannot prove a clear line");
                    var calls = Physics.Calls;
                    Check(sight.HasSight(camera, camera, viewer, target, out _) && Physics.Calls == calls,
                        "coincident points consume no physics cast");
                    var invalid = new Vec3(float.NaN, head.Y, head.Z);
                    Check(!sight.HasSight(invalid, head, viewer, target, out _) && Physics.Calls == calls,
                        "a nonfinite camera is excluded from physics");

                    Physics.Upper = [new Collider(), movingBody, viewerBody];
                    Physics.Lower = [targetBody, trigger];
                    var bytes = TopiaForge.TestSupport.AllocationProbe.Measure("nametag physics sight", () =>
                    {
                        if (!sight.HasSight(camera, head, viewer, target, out _)) throw new Exception("Expected chest sight.");
                    }, 10000, 200);
                    Check(bytes == 0, "steady sight samples allocate zero managed bytes");
                    Console.WriteLine("Presence name-tag sight: " + bytes + " bytes across 10,000 head/chest samples.");
                }

                private static void SightHysteresisAndFade()
                {
                    var visibility = new NametagSightVisibility();
                    const float fast = .08f;
                    Check(visibility.Advance(0d, fast) == 0f, "an unsampled tag starts entirely hidden");
                    visibility.Observe(false);
                    Check(visibility.Advance(.1d, fast) == 0f, "a blocked first sample stays hidden");
                    visibility.Observe(true);
                    Check(visibility.Advance(.2d, fast) == 0f && Near(visibility.Advance(.24d, fast), .5f)
                        && visibility.Advance(.28d, fast) == 1f, "the first clear sample begins the fast fade in");
                    visibility.Observe(false);
                    Check(visibility.Advance(.3d, fast) == 1f && visibility.Advance(.34d, fast) == 1f,
                        "one blocked test leaves the tag fully visible");
                    visibility.Observe(true);
                    Check(visibility.Advance(.4d, fast) == 1f, "a clear test breaks the consecutive blocked count");
                    visibility.Observe(false);
                    Check(visibility.Advance(.5d, fast) == 1f, "a new single failure still does not hide the tag");
                    visibility.Observe(false);
                    Check(visibility.Advance(.6d, fast) == 1f && Near(visibility.Advance(.64d, fast), .5f),
                        "two consecutive blocked tests start the fast fade out");
                    visibility.Observe(true);
                    Check(Near(visibility.Advance(.64d, fast), .5f) && Near(visibility.Advance(.68d, fast), .75f)
                        && visibility.Advance(.72d, fast) == 1f, "reversing the fade begins at its painted opacity");
                    visibility.Observe(false);
                    visibility.Advance(.8d, fast);
                    visibility.Observe(false);
                    visibility.Advance(.9d, fast);
                    Check(visibility.Advance(.98d, fast) == 0f, "a finished fade leaves no visible occluded tag");
                    visibility.Observe(true);
                    Check(visibility.Advance(1d, 0f) == 1f, "reduced motion settles the first clear sample immediately");
                    visibility.Observe(false);
                    visibility.Observe(false);
                    Check(visibility.Advance(1.1d, 0f) == 0f, "reduced motion settles the blocked verdict immediately");
                }

                private static bool Near(float a, float b) => MathF.Abs(a - b) < .00001f;

                private sealed class NativeEntity : IEntity, IInternalNativeObjectEntity
                {
                    public NativeEntity(GameObject root) { NativeObject = root; }
                    public object NativeObject { get; }
                }
            }

            namespace TopiaForge.Mods
            {
                public interface IEntity { }
            }

            namespace TopiaForge.Mods.Internal
            {
                internal interface IInternalNativeObjectEntity { object NativeObject { get; } }
            }

            namespace UnityEngine
            {
                public readonly record struct Vector3(float x, float y, float z)
                {
                    public float magnitude => MathF.Sqrt(x * x + y * y + z * z);
                    public static Vector3 operator +(Vector3 a, Vector3 b) => new Vector3(a.x + b.x, a.y + b.y, a.z + b.z);
                    public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x - b.x, a.y - b.y, a.z - b.z);
                    public static Vector3 operator *(Vector3 a, float p) => new Vector3(a.x * p, a.y * p, a.z * p);
                    public static Vector3 operator /(Vector3 a, float p) => new Vector3(a.x / p, a.y / p, a.z / p);
                }

                public sealed class Transform
                {
                    public Transform Parent;
                    public bool IsChildOf(Transform root)
                    {
                        for (var item = Parent; item != null; item = item.Parent) if (item == root) return true;
                        return false;
                    }
                }

                public sealed class Rigidbody { }
                public sealed class ArticulationBody { }
                public class Collider
                {
                    public Transform transform = new Transform();
                    public bool IsTrigger;
                    public Rigidbody attachedRigidbody;
                    public ArticulationBody attachedArticulationBody;
                }
                public sealed class CharacterController : Collider { }
                public struct RaycastHit { public Collider collider; }
                public enum QueryTriggerInteraction { UseGlobal, Ignore, Collide }

                public static class Physics
                {
                    public const int DefaultRaycastLayers = ~(1 << 2);
                    public const int AllLayers = -1;
                    public static Collider[] Upper = Array.Empty<Collider>();
                    public static Collider[] Lower = Array.Empty<Collider>();
                    public static float UpperHeight;
                    public static int Calls, Mask;
                    public static QueryTriggerInteraction Query;
                    public static Vector3 Start, Endpoint;
                    public static RaycastHit[] Buffer;
                    public static Action<Vector3> Cast;

                    public static int RaycastNonAlloc(Vector3 start, Vector3 ray, RaycastHit[] buffer, float length,
                        int mask, QueryTriggerInteraction query)
                    {
                        Calls++;
                        Start = start;
                        Endpoint = start + ray * length;
                        Cast?.Invoke(Endpoint);
                        Mask = mask;
                        Query = query;
                        Buffer = buffer;
                        var geometry = Endpoint.y >= UpperHeight - .15f ? Upper : Lower;
                        var count = 0;
                        for (var index = 0; index < geometry.Length && count < buffer.Length; index++)
                        {
                            if (geometry[index].IsTrigger && query == QueryTriggerInteraction.Ignore) continue;
                            buffer[count++] = new RaycastHit { collider = geometry[index] };
                        }
                        return count;
                    }
                }
            }
            """;
    }
}
