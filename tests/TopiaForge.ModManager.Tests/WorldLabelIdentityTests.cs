using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using TopiaForge.Mods;

namespace TopiaForge.ModManager.Tests
{
    internal static class WorldLabelIdentityTests
    {
        internal static void Run() { NativeEntityPoseTests.RunLabels(); NativeEntityPoseTests.RunAnchorLabels(); }
    }

    internal static partial class NativeEntityPoseTests
    {
        internal static void RunLabels()
        {
            foreach (var path in new[] { "src/TopiaForge.ModManager/ModContext.cs", "src/TopiaForge.ModManager/ModContext.Scopes.cs" })
            {
                var calls = CSharpSyntaxTree.ParseText(Read(path)).GetRoot().DescendantNodes()
                    .OfType<ObjectCreationExpressionSyntax>().Where(node => node.Type.ToString() == "NetUiService").ToArray();
                if (calls.Length != 1 || calls[0].ArgumentList?.Arguments.Count != 3
                    || calls[0].ArgumentList!.Arguments[2].Expression.ToString() != "MatchesViewLabel")
                    throw new InvalidOperationException("Root and scoped gameplay UI must both follow the private label target matcher.");
            }
            var registry = Read("src/TopiaForge.ModManager/UnityEntityRegistry.cs");
            var world = Read("src/TopiaForge.ModManager/ModContext.WorldView.cs");
            var owner = Read("mods/TopiaForge.RobotKit/RobotAgentService.OwnerFacade.cs");
            var engine = Engine.Replace("/* registry */", Methods(registry, "TryResolve", "TryGetGameObject"))
                .Replace("/* owner service */", "")
                .Replace("/* net read */", "")
                .Replace("/* lifetime read */", "")
                .Replace("/* context scope */", Method(world, "CaptureNativeEntityReadScope") + Class(world, "NativeEntityReadScope")
                    + " internal IEntityLabelTargetSource? authoredMapInterop; public bool Match(IEntity a,IEntity b)=>MatchesViewLabel(a,b);"
                    + Method(Read("src/TopiaForge.ModManager/ModContext.ViewEntities.cs"), "MatchesViewLabel"))
                .Replace("/* robot wrapper */", Class(owner, "OwnerRobotAgent") + Method(owner, "IsScopeCurrent"));
            var sources = new[]
            {
                engine, LabelScenarios,
                Read("src/TopiaForge.ModManager/UnityMainThreadGuard.cs"),
                Read("src/TopiaForge.ModManager/EntityLabelViewReceiver.cs"),
                Read("src/TopiaForge.ModManager/WorldView/NativeViewProviderTarget.cs"),
                "using System; using System.Threading; using TopiaForge.Mods; using UnityEngine; namespace TopiaForge.ModManager {"
                    + "internal static class SpawnFactory { public static IEntity Wrap(GameObject root,IEntity entity)=>new UnitySpawnedEntity(root,entity,TransformState.Identity);"
                    + Class(Read("src/TopiaForge.ModManager/UnityAssetService.cs"), "UnitySpawnedEntity") + "}"
                    + "internal sealed class LabelObjects : IEntityLabelTargetSource { private readonly IModLifetime lifetime; private readonly UnityEntityRegistry entities;"
                    + "public LabelObjects(IModLifetime lifetime,UnityEntityRegistry entities){this.lifetime=lifetime;this.entities=entities;}"
                    + Method(Read("src/TopiaForge.ModManager/OwnerUnityInteropService.cs"), "RegisteredLabelTarget") + "}}"
                    + "namespace UnityEngine { public static class Object { public static void Destroy(GameObject root){root.Destroyed=true;} } }"
            };
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("UnityEngine", StringComparison.Ordinal))
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager",
                sources.Select(source => CSharpSyntaxTree.ParseText(source)), references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream();
            var result = compilation.Emit(bytes);
            if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var probe = Assembly.Load(bytes.ToArray()).GetType("LabelScenarios", true)!;
            Func<IEntity, IEntity, Func<IEntity, IEntity, bool>, bool, bool> verdict =
                TopiaForge.ModRuntime.Tests.SessionWorldViewTests.WrapperLabel;
            ((Action<Func<IEntity, IEntity, Func<IEntity, IEntity, bool>, bool, bool>>)probe.GetMethod("Run")!
                .CreateDelegate(typeof(Action<Func<IEntity, IEntity, Func<IEntity, IEntity, bool>, bool, bool>>)))(verdict);
            Console.WriteLine("World label identity passed: shipped spawn/robot wrappers, follow callback, native and world boundaries, allocation-free reads.");
        }

        internal static void RunAnchorLabels()
        {
            var registry = Read("src/TopiaForge.ModManager/UnityEntityRegistry.cs");
            var backend = Read("src/TopiaForge.ModManager/Multiplayer/Presence/Unity/UnityPresenceBackend.cs");
            var player = backend.Substring(backend.IndexOf("        public IEntity? LocalPlayerEntity", StringComparison.Ordinal),
                backend.IndexOf("        public bool TryReadLocalPlayer", StringComparison.Ordinal)
                    - backend.IndexOf("        public IEntity? LocalPlayerEntity", StringComparison.Ordinal));
            var source = AnchorEngine.Replace("/* registry */", Methods(registry, "GetOrCreate", "TryFindRuntimeIdentityAnchor",
                "TryResolve", "TryGetGameObject", "MatchesCanonicalRoot")).Replace("/* player */", player);
            var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
                .Where(path => !Path.GetFileName(path).StartsWith("UnityEngine", StringComparison.Ordinal))
                .Select(path => MetadataReference.CreateFromFile(path));
            var compilation = CSharpCompilation.Create("TopiaForge.ModManager",
                new[] { CSharpSyntaxTree.ParseText(source) }, references,
                new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary,
                    optimizationLevel: OptimizationLevel.Release, nullableContextOptions: NullableContextOptions.Enable));
            using var bytes = new MemoryStream(); var result = compilation.Emit(bytes);
            if (!result.Success) throw new InvalidOperationException(string.Join("\n", result.Diagnostics.Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)));
            var probe = Assembly.Load(bytes.ToArray()).GetType("NativeContracts.AnchorCases", true)!;
            Action<Func<IEntity?>, Func<IEntity, bool>, Func<IEntity>, Func<int>, bool> run = WorldViewTests.AnchoredPlayerLabels;
            ((Action<Action<Func<IEntity?>, Func<IEntity, bool>, Func<IEntity>, Func<int>, bool>>)probe.GetMethod("Run")!
                .CreateDelegate(typeof(Action<Action<Func<IEntity?>, Func<IEntity, bool>, Func<IEntity>, Func<int>, bool>>)))(run);
            Console.WriteLine("Anchored player labels passed: canonical registry hierarchy, directory/fallback host callbacks and read purity.");
        }

        private const string AnchorEngine = """
using System;
using System.Collections.Generic;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
namespace NativeContracts {
 internal static class UnityMainThreadGuard {internal static void AssertCurrent(){}}
 internal interface IUnityOwnedEntity {IEntity InnerEntity {get;} }
 internal sealed class Marker:IRuntimeEntityIdentityAnchor {public string RuntimeEntityId {get;} internal Marker(string id){RuntimeEntityId=id;}}
 internal sealed class Transform {internal GameObject gameObject;internal Transform? parent;internal Transform(GameObject go,Transform? p){gameObject=go;parent=p;}}
 internal class Rigidbody {internal GameObject gameObject=null!;internal Transform transform=>gameObject.transform;internal int GetInstanceID()=>gameObject.GetInstanceID();}
 internal class Collider {internal GameObject gameObject=null!;internal Transform transform=>gameObject.transform;}
 internal sealed class GameObject {
  private static int next;private readonly int id=++next;internal readonly string name;internal Transform transform;private readonly Marker? marker;
  internal GameObject(string n,GameObject? p=null,string? anchor=null){name=n;transform=new Transform(this,p?.transform);marker=anchor==null?null:new Marker(anchor);}
  internal int GetInstanceID()=>id;internal T? GetComponent<T>() where T:class=>null;
  internal object? GetComponent(Type t)=>t==typeof(IRuntimeEntityIdentityAnchor)?marker:null;
 }
 internal sealed class UnityEntityRegistry {
  private readonly object sync=new();private readonly Dictionary<int,UnityEntity> entities=new();internal int Registrations;
  private void ThrowIfDisposed(){Registrations++;}
  internal sealed class UnityEntity:IEntity {
   internal UnityEntityRegistry Owner;internal GameObject GameObject;public string Id{get;} public string Name=>GameObject.name;public Vec3 Position=>Vec3.Zero;public bool IsAlive=>true;
   internal UnityEntity(UnityEntityRegistry owner,int id,GameObject root,Rigidbody? body,string? key){Owner=owner;GameObject=root;Id=key??id.ToString();}
  }
  /* registry */
 }
 internal sealed class PlayerController {
  internal GameObject gameObject=null!;internal static PlayerController? Value;internal static PlayerController? FindPlayer()=>Value;
 }
 internal sealed class PlayerRead {
  internal readonly UnityEntityRegistry entities=new();private IEntity? playerEntity;
  internal void Replace(GameObject gameObject){PlayerController.Value=new PlayerController{gameObject=gameObject};playerEntity=null;}
  private PlayerController? Resolve()=>PlayerController.FindPlayer();
  /* player */
 }
 public static class AnchorCases {
  private static void Check(bool value,string why){if(!value)throw new InvalidOperationException(why);}
  public static void Run(Action<Func<IEntity?>,Func<IEntity,bool>,Func<IEntity>,Func<int>,bool> run) {
   var failures=new List<string>();
   foreach(var directory in new[]{true,false}) {
    var reader=new PlayerRead();reader.Replace(new GameObject("old-controller"));
    IEntity Replace(){var parent=new GameObject("authored-platform",anchor:"map:platform");var child=new GameObject("replacement-controller",parent);
     var candidate=reader.entities.GetOrCreate(parent);reader.Replace(child);return candidate;}
    try {run(()=>reader.LocalPlayerEntity,reader.IsLocalPlayerEntity,Replace,()=>reader.entities.Registrations,directory);}
    catch(Exception error){failures.Add("directory="+directory+": "+error.Message);}
   }
   if(failures.Count!=0)throw new InvalidOperationException(string.Join("; ",failures));
   var sample=new PlayerRead();var outer=new GameObject("outer",anchor:"map:outer");var inner=new GameObject("inner",outer,"map:inner");var controller=new GameObject("nested",inner);
   var closest=sample.entities.GetOrCreate(inner);var ancestor=sample.entities.GetOrCreate(outer);sample.Replace(controller);
   Check(sample.IsLocalPlayerEntity(closest)&&!sample.IsLocalPlayerEntity(ancestor),"closest identity anchor must win");
   Check(!sample.IsLocalPlayerEntity(new UnityEntityRegistry().GetOrCreate(inner)),"foreign registry must not borrow the canonical anchor");
   var sameId=new GameObject("other-root",anchor:"map:inner");Check(!sample.IsLocalPlayerEntity(sample.entities.GetOrCreate(sameId)),"same identity text must not replace the exact native root");
   var plain=new GameObject("plain-parent");var unanchored=new GameObject("unanchored",plain);var plainEntity=sample.entities.GetOrCreate(plain);var direct=sample.entities.GetOrCreate(unanchored);sample.Replace(unanchored);
   Check(sample.IsLocalPlayerEntity(direct)&&!sample.IsLocalPlayerEntity(plainEntity),"an unanchored parent cannot become the local player root");
   var blank=new GameObject("blank",outer," ");var blankChild=new GameObject("blank-child",blank);sample.Replace(blankChild);
   Check(sample.IsLocalPlayerEntity(ancestor),"blank anchors must retain the existing ancestor search rule");
  }
 }
}
""";

        private const string LabelScenarios = """
using System;
using TopiaForge.ModManager;
using TopiaForge.Mods;
using TopiaForge.Mods.Internal;
using TopiaForge.Mods.Testing;
using TopiaForge.RobotKit;
using UnityEngine;
public static class LabelScenarios {
 private static readonly System.Collections.Generic.List<string> failures=new();
 private static void Check(bool value,string why) { if(!value) failures.Add(why); }
 public static void Run(Func<IEntity,IEntity,Func<IEntity,IEntity,bool>,bool,bool> visible) {
  failures.Clear(); UnityMainThreadGuard.CaptureCurrentThread();
  var registry=new UnityEntityRegistry();
  var context=new ModContext();
  context.authoredMapInterop=new LabelObjects(context.Lifetime,registry);
  var root=new GameObject();
  var current=new UnityEntityRegistry.UnityEntity {Owner=registry,GameObject=root};
  var spawned=SpawnFactory.Wrap(root,current);
  Check(!visible(current,spawned,context.Match,true),"spawned wrapper label must follow the hidden canonical root");
  Check(visible(current,spawned,context.Match,false),"spawned wrapper label stays visible for another viewer");
  var raw=new NativeRobot {Native=root};
  var robot=WrapperFactory.Wrap(raw,context.Lifetime,context.CaptureNativeEntityReadScope());
  Check(!visible(current,robot,context.Match,true),"RobotKit owner wrapper label must follow the hidden canonical native root");
  Check(visible(current,robot,context.Match,false),"robot label stays visible for another viewer");
  var sameId=new FakeEntity(current.Id,"Unrelated",Vec3.Zero);
  Check(visible(current,sameId,context.Match,true),"same string ID never grants label identity");
  var foreign=new UnityEntityRegistry.UnityEntity {Owner=new UnityEntityRegistry(),GameObject=root};
  Check(visible(current,foreign,context.Match,true),"foreign registry cannot borrow the same native root");
  var otherRoot=new UnityEntityRegistry.UnityEntity {Owner=registry};
  Check(visible(current,SpawnFactory.Wrap(otherRoot.GameObject,otherRoot),context.Match,true),"different registered root remains visible");
  var foreignContext=new ModContext();
  var foreignRobot=WrapperFactory.Wrap(new NativeRobot {Native=root},foreignContext.Lifetime,foreignContext.CaptureNativeEntityReadScope());
  Check(visible(current,foreignRobot,context.Match,true),"foreign world provider cannot borrow the native root");
  context.World=new WorldReadiness(new WorldSceneIdentity(7,"World"),TransformState.Identity);
  Check(visible(current,robot,context.Match,true),"same-scene world replacement retires native wrapper identity");
  var ended=WrapperFactory.Wrap(new NativeRobot {Native=root},context.Lifetime,context.CaptureNativeEntityReadScope());
  context.WorldLifetime.Dispose();
  Check(visible(current,ended,context.Match,true),"ended world scope cannot suppress a surviving wrapper label");
  Check(visible(otherRoot,robot,context.Match,true),"stale native root never matches a replacement root");
  if(failures.Count!=0) throw new InvalidOperationException(string.Join("; ",failures));
 }
}
""";
    }
}
