using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
using Xunit;

namespace Luces.DI.Tests;

internal static class GeneratorTest
{
    private const string DefinitionsHint = "DiRegistration.Definitions.g.cs";
    private const string RegistrationsHint = "GeneratedDiRegistrations.g.cs";

    private static readonly CSharpParseOptions ParseOptions = CSharpParseOptions.Default;

    private static readonly MetadataReference DependencyInjection = MetadataReference.CreateFromFile(
        typeof(Microsoft.Extensions.DependencyInjection.IServiceCollection).Assembly.Location);

    private static readonly ImmutableArray<MetadataReference> RuntimeReferences = LoadRuntimeReferences();

    public static Result Run(
        string source,
        string? definitionNamespace = null,
        string? singleResolve = null,
        string assemblyName = "TestApp",
        params MetadataReference[] extraReferences)
    {
        var compilation = CreateCompilation([Parse(source, "Program.cs")], assemblyName, extraReferences);
        var driver = CreateDriver(definitionNamespace, singleResolve);
        return Run(ref driver, compilation);
    }

    public static Result Run(ref GeneratorDriver driver, CSharpCompilation compilation)
    {
        driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var updated, out _);
        var run = driver.GetRunResult();

        var crash = run.Results.Select(static result => result.Exception).FirstOrDefault(static exception => exception is not null);
        if (crash is not null)
            throw new InvalidOperationException("The generator threw.", crash);

        var compilerErrors = updated.GetDiagnostics()
            .Where(static diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
            .ToArray();
        if (compilerErrors.Length > 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, compilerErrors.Select(static diagnostic => diagnostic.ToString())));

        string? definitions = null;
        SyntaxTree? registrations = null;
        foreach (var generated in run.Results.SelectMany(static result => result.GeneratedSources))
        {
            if (generated.HintName == DefinitionsHint)
                definitions = generated.SourceText.ToString();
            else if (generated.HintName == RegistrationsHint)
                registrations = generated.SyntaxTree;
        }

        return new Result(run.Diagnostics, definitions, registrations);
    }

    internal static SyntaxTree Parse(string source, string path) =>
        CSharpSyntaxTree.ParseText(source, ParseOptions, path);

    internal static CSharpCompilation CreateCompilation(
        IEnumerable<SyntaxTree> syntaxTrees,
        string assemblyName = "TestApp",
        params MetadataReference[] extraReferences)
    {
        var references = ImmutableArray.CreateBuilder<MetadataReference>(RuntimeReferences.Length + extraReferences.Length + 1);
        references.AddRange(RuntimeReferences);
        references.Add(DependencyInjection);
        references.AddRange(extraReferences);

        return CSharpCompilation.Create(
            assemblyName,
            syntaxTrees,
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    }

    internal static GeneratorDriver CreateDriver(
        string? definitionNamespace = null,
        string? singleResolve = null)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (definitionNamespace is not null)
            options["build_property.DiRegistrationNamespace"] = definitionNamespace;
        if (singleResolve is not null)
            options["build_property.AutoDiSingleResolveServices"] = singleResolve;

        return CSharpGeneratorDriver.Create(
            [new Luces.DI.Generators.DiRegistrationGenerator().AsSourceGenerator()],
            parseOptions: ParseOptions,
            optionsProvider: new OptionsProvider(options));
    }

    public static MetadataReference CompileReference(string assemblyName, string source, params MetadataReference[] references)
    {
        var compilation = CSharpCompilation.Create(
            assemblyName,
            [CSharpSyntaxTree.ParseText(source)],
            RuntimeReferences.AddRange(references),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        using var image = new MemoryStream();
        var emit = compilation.Emit(image);
        if (!emit.Success)
            throw new InvalidOperationException(string.Join(Environment.NewLine, emit.Diagnostics));

        return MetadataReference.CreateFromImage(image.ToArray());
    }

    private static ImmutableArray<MetadataReference> LoadRuntimeReferences()
    {
        const string trusted = "TRUSTED_PLATFORM_ASSEMBLIES";
        string[] names =
        [
            "System.Private.CoreLib.dll",
            "System.Runtime.dll",
            "System.Linq.dll",
            "System.Collections.dll",
            "System.Runtime.Extensions.dll",
            "System.ComponentModel.dll",
            "netstandard.dll"
        ];

        if (AppContext.GetData(trusted) is not string value)
            throw new InvalidOperationException($"{trusted} is not set.");

        var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        var builder = ImmutableArray.CreateBuilder<MetadataReference>(names.Length);
        foreach (var path in value.Split(Path.PathSeparator))
        {
            if (wanted.Remove(Path.GetFileName(path)))
                builder.Add(MetadataReference.CreateFromFile(path));
        }

        return builder.ToImmutable();
    }

    public sealed class Result(ImmutableArray<Diagnostic> diagnostics, string? definitions, SyntaxTree? registrations)
    {
        public string? Definitions { get; } = definitions;

        public string? Registrations { get; } = registrations?.GetText().ToString();

        public string[] Statements { get; } = ExtractStatements(registrations);

        public void AssertDiagnostics(params string[] ids)
        {
            Assert.All(diagnostics, static diagnostic => Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity));
            Assert.Equal(
                ids.OrderBy(static id => id, StringComparer.Ordinal),
                diagnostics.Select(static diagnostic => diagnostic.Id).OrderBy(static id => id, StringComparer.Ordinal));
        }

        public void AssertDiagnosticOn(string id, string declarationIdentifier)
        {
            Assert.Single(diagnostics, diagnostic =>
                diagnostic.Id == id && PointsAtDeclaration(diagnostic, declarationIdentifier));
        }

        private static bool PointsAtDeclaration(Diagnostic diagnostic, string declarationIdentifier)
        {
            var node = diagnostic.Location.SourceTree?.GetRoot().FindToken(diagnostic.Location.SourceSpan.Start).Parent;
            if (node is null)
                return false;

            var declaration = node.AncestorsAndSelf().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            return declaration?.Identifier.ValueText == declarationIdentifier;
        }

        private static string[] ExtractStatements(SyntaxTree? registrations)
        {
            if (registrations is null)
                return [];

            var method = registrations
                .GetRoot()
                .DescendantNodes()
                .OfType<MethodDeclarationSyntax>()
                .Single(static declaration => declaration.Identifier.ValueText == "AddGeneratedRegistrations");

            return method.Body!.Statements
                .OfType<ExpressionStatementSyntax>()
                .Select(static statement => statement.ToString())
                .ToArray();
        }
    }

    private sealed class OptionsProvider(Dictionary<string, string> values) : AnalyzerConfigOptionsProvider
    {
        private readonly Options _options = new(values);

        public override AnalyzerConfigOptions GlobalOptions => _options;

        public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => _options;

        public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => _options;

        private sealed class Options(Dictionary<string, string> values) : AnalyzerConfigOptions
        {
            public override IEnumerable<string> Keys => values.Keys;

            public override bool TryGetValue(string key, out string value) => values.TryGetValue(key, out value!);
        }
    }
}
