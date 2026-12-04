using System;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace TopiaForge.ModManager.Tests
{
    internal static class PackageMonogramKitApiTests
    {
        internal static void Run()
        {
            var root = Program.FindRepoRoot();
            var baseline = Baseline();
            var source = CSharpSyntaxTree.ParseText(File.ReadAllText(Path.Combine(root, "src", "TopiaForge.Mods.UnityUi", "Widgets", "TopiaForgeContainer.cs")));
            var type = source.GetRoot().DescendantNodes().OfType<ClassDeclarationSyntax>().Single(item => item.Identifier.ValueText == "TopiaForgeContainer");
            var method = type.Members.OfType<MethodDeclarationSyntax>().Single(item => item.Identifier.ValueText == "Monogram");
            var declaration = method.WithBody(null).WithExpressionBody(null).WithSemicolonToken(SyntaxFactory.Token(SyntaxKind.SemicolonToken));
            Require(declaration.WithoutTrivia().NormalizeWhitespace().ToFullString() == baseline[0], "loader monogram source signature");
            Console.WriteLine("PackageMonogramKitApiTests passed (source declaration).");
        }

        internal static void RunReference(string reference)
        {
            Run();
            var baseline = Baseline();
            using var stream = File.OpenRead(reference);
            using var pe = new PEReader(stream);
            var reader = pe.GetMetadataReader();
            Require(reader.IsAssembly && reader.GetString(reader.GetAssemblyDefinition().Name) == "TopiaForge.Mods.UnityUi",
                "loader reference assembly identity");
            var container = reader.TypeDefinitions.Select(reader.GetTypeDefinition).Single(item =>
                reader.GetString(item.Name) == "TopiaForgeContainer" && reader.GetString(item.Namespace) == "TopiaForge.Mods.UnityUi");
            Require((container.Attributes & TypeAttributes.VisibilityMask) == TypeAttributes.Public, "public loader container");
            var member = container.GetMethods().Select(reader.GetMethodDefinition).Single(item => reader.GetString(item.Name) == "Monogram");
            Require((member.Attributes & MethodAttributes.MemberAccessMask) == MethodAttributes.Public
                && (member.Attributes & MethodAttributes.Static) == 0, "public instance loader member");
            var signature = member.DecodeSignature(new Names(), (object?)null);
            Require(signature.GenericParameterCount == 0 && signature.ParameterTypes.Length == 4, "four non-generic monogram arguments");
            var parameters = member.GetParameters().Select(reader.GetParameter).Where(item => item.SequenceNumber != 0)
                .OrderBy(item => item.SequenceNumber).ToArray();
            Require(parameters.Length == 4 && parameters.All(item => (item.Attributes & (ParameterAttributes.Optional | ParameterAttributes.HasDefault)) == 0),
                "four required monogram arguments");
            var actual = "public " + signature.ReturnType + " TopiaForge.Mods.UnityUi.TopiaForgeContainer.Monogram("
                + string.Join(", ", parameters.Select((item, index) => signature.ParameterTypes[index] + " " + reader.GetString(item.Name))) + ");";
            Require(actual == baseline[1], "built loader reference signature");
            Console.WriteLine("PackageMonogramKitApiTests passed (explicit reference metadata).");
        }

        private static string[] Baseline() => File.ReadAllLines(Path.Combine(Program.FindRepoRoot(), "baselines", "topiaforge.mods.unityui.monogram.api.txt"))
            .Where(line => line.Length != 0 && !line.StartsWith('#')).ToArray();

        private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

        private sealed class Names : ISignatureTypeProvider<string, object?>
        {
            public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind)
            { var value = reader.GetTypeDefinition(handle); return reader.GetString(value.Namespace) + "." + reader.GetString(value.Name); }
            public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind)
            { var value = reader.GetTypeReference(handle); return reader.GetString(value.Namespace) + "." + reader.GetString(value.Name); }
            public string GetPrimitiveType(PrimitiveTypeCode code) => code switch
            { PrimitiveTypeCode.String => "System.String", PrimitiveTypeCode.Single => "System.Single", _ => throw new InvalidOperationException("Unexpected API primitive.") };
            public string GetArrayType(string elementType, ArrayShape shape) => throw new InvalidOperationException();
            public string GetByReferenceType(string elementType) => throw new InvalidOperationException();
            public string GetFunctionPointerType(MethodSignature<string> signature) => throw new InvalidOperationException();
            public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => throw new InvalidOperationException();
            public string GetGenericMethodParameter(object? context, int index) => throw new InvalidOperationException();
            public string GetGenericTypeParameter(object? context, int index) => throw new InvalidOperationException();
            public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => throw new InvalidOperationException();
            public string GetPinnedType(string elementType) => throw new InvalidOperationException();
            public string GetPointerType(string elementType) => throw new InvalidOperationException();
            public string GetSZArrayType(string elementType) => throw new InvalidOperationException();
            public string GetTypeFromSpecification(MetadataReader reader, object? context, TypeSpecificationHandle handle, byte rawTypeKind) => throw new InvalidOperationException();
        }
    }
}
