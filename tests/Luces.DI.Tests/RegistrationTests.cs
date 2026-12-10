using Microsoft.CodeAnalysis;
using Xunit;
using static Luces.DI.Tests.GeneratorTest;

namespace Luces.DI.Tests;

public class RegistrationTests
{
    [Fact]
    public void Attributes_and_markers_register_three_lifetimes()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IScopedClock { }

            public interface ISingletonClock { }

            public interface ITransientClock { }

            [RegisterScoped]
            public sealed class ScopedClock : IScopedClock { }

            [RegisterSingleton]
            public sealed class SingletonClock : ISingletonClock { }

            [RegisterTransient]
            public sealed class TransientClock : ITransientClock { }

            public sealed class AutoScopedClock : IAutoScoped, IScopedClock { }

            public sealed class AutoSingletonClock : IAutoSingleton, ISingletonClock { }

            public sealed class AutoTransientClock : IAutoTransient, ITransientClock { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddScoped<global::Demo.IScopedClock, global::Demo.AutoScopedClock>();",
            "services.AddSingleton<global::Demo.ISingletonClock, global::Demo.AutoSingletonClock>();",
            "services.AddTransient<global::Demo.ITransientClock, global::Demo.AutoTransientClock>();",
            "services.AddScoped<global::Demo.IScopedClock, global::Demo.ScopedClock>();",
            "services.AddSingleton<global::Demo.ISingletonClock, global::Demo.SingletonClock>();",
            "services.AddTransient<global::Demo.ITransientClock, global::Demo.TransientClock>();",
        }, result.Statements);
    }

    [Fact]
    public void Most_specific_interface_is_the_service()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IReader { }

            public interface IBufferedReader : IReader { }

            [RegisterScoped]
            public sealed class BufferedReader : IBufferedReader { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddScoped<global::Demo.IBufferedReader, global::Demo.BufferedReader>();",
        }, result.Statements);
    }

    [Fact]
    public void Type_without_a_contract_registers_itself()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            [RegisterSingleton]
            public sealed class Standalone { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddSingleton<global::Demo.Standalone>();",
        }, result.Statements);
    }

    [Fact]
    public void Record_inheritance_keeps_the_domain_interface_and_drops_equality()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IWalker { }

            public record Animal : IWalker;

            public record Dog : Animal;

            [RegisterScoped]
            public record ServiceDog : Dog { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddScoped<global::Demo.IWalker, global::Demo.ServiceDog>();",
        }, result.Statements);
    }

    [Fact]
    public void Accessible_nested_class_is_registered()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IInner { }

            public sealed class Outer
            {
                [RegisterTransient]
                public sealed class Inner : IInner { }
            }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddTransient<global::Demo.IInner, global::Demo.Outer.Inner>();",
        }, result.Statements);
    }

    [Fact]
    public void Multiple_explicit_services_register_in_service_order()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IAlpha { }

            public interface IBeta { }

            public interface IGamma { }

            [RegisterScoped(typeof(IBeta))]
            [RegisterScoped(typeof(IAlpha))]
            [RegisterScoped(typeof(IGamma))]
            public sealed class Multi : IAlpha, IBeta, IGamma { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddScoped<global::Demo.IAlpha, global::Demo.Multi>();",
            "services.AddScoped<global::Demo.IBeta, global::Demo.Multi>();",
            "services.AddScoped<global::Demo.IGamma, global::Demo.Multi>();",
        }, result.Statements);
    }

    [Fact]
    public void Unrelated_lookalike_attributes_and_markers_are_ignored()
    {
        var result = Run("""
            namespace Lookalike
            {
                [System.AttributeUsage(System.AttributeTargets.Class, AllowMultiple = true)]
                public sealed class RegisterScopedAttribute : System.Attribute
                {
                    public string? Key { get; set; }
                }

                public interface IAutoScoped { }

                public interface IAutoSingleton { }

                public interface IAutoTransient { }
            }

            namespace Demo
            {
                [Lookalike.RegisterScoped(Key = "nope")]
                public sealed class Decoy : Lookalike.IAutoScoped, Lookalike.IAutoSingleton, Lookalike.IAutoTransient { }
            }
            """);

        result.AssertDiagnostics();
        Assert.NotNull(result.Definitions);
        Assert.NotNull(result.Registrations);
        Assert.Empty(result.Statements);
    }

    [Fact]
    public void Partial_and_duplicate_registrations_collapse_in_deterministic_order()
    {
        var beta = Parse("""
            using Luces.DI;

            namespace Demo;

            public interface IAlpha { }

            public interface IBeta { }

            [RegisterTransient]
            [RegisterTransient(typeof(IBeta))]
            public sealed class Beta : IBeta { }

            [RegisterScoped]
            public partial class Alpha : IAlpha { }
            """, "Beta.cs");

        var alpha = Parse("""
            using Luces.DI;

            namespace Demo;

            [RegisterScoped]
            [RegisterScoped(Key = "alpha")]
            public partial class Alpha { }
            """, "Alpha.cs");

        var compilation = CreateCompilation([beta, alpha]);
        GeneratorDriver driver = CreateDriver();
        var result = Run(ref driver, compilation);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddScoped<global::Demo.IAlpha, global::Demo.Alpha>();",
            "services.AddKeyedScoped<global::Demo.IAlpha, global::Demo.Alpha>(\"alpha\");",
            "services.AddTransient<global::Demo.IBeta, global::Demo.Beta>();",
        }, result.Statements);
    }

    [Fact]
    public void Keys_keep_escapes_and_empty_string_distinct_from_unkeyed()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface ICache { }

            public static class Keys
            {
                public const string Escaped = "a\"b\\c";
            }

            [RegisterSingleton]
            [RegisterSingleton(Key = "")]
            [RegisterSingleton(Key = Keys.Escaped)]
            public sealed class Cache : ICache { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddSingleton<global::Demo.ICache, global::Demo.Cache>();",
            "services.AddKeyedSingleton<global::Demo.ICache, global::Demo.Cache>(\"\");",
            "services.AddKeyedSingleton<global::Demo.ICache, global::Demo.Cache>(\"a\\\"b\\\\c\");",
        }, result.Statements);
    }

    [Fact]
    public void Custom_namespace_replaces_the_default_definition_namespace()
    {
        var result = Run(
            """
            using Contoso.Injection;

            namespace Demo;

            public interface IWorker { }

            [RegisterScoped]
            public sealed class Worker : IWorker { }
            """,
            definitionNamespace: "Contoso.Injection");

        result.AssertDiagnostics();
        Assert.Contains("namespace Contoso.Injection", result.Definitions);
        Assert.DoesNotContain("namespace Luces.DI", result.Definitions);
        Assert.Equal(new[]
        {
            "services.AddScoped<global::Demo.IWorker, global::Demo.Worker>();",
        }, result.Statements);
    }

    [Fact]
    public void Assembly_name_is_sanitized_into_the_registration_namespace()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace Demo;

            [RegisterTransient]
            public sealed class Tool { }
            """,
            assemblyName: "9Acme.Tools-v1.class");

        result.AssertDiagnostics();
        Assert.Contains("namespace _9Acme.Tools_v1.@class;", result.Registrations);
        Assert.Equal(new[]
        {
            "services.AddTransient<global::Demo.Tool>();",
        }, result.Statements);
    }

    [Fact]
    public void Empty_input_emits_no_registrations()
    {
        var result = Run(string.Empty);

        result.AssertDiagnostics();
        Assert.NotNull(result.Definitions);
        Assert.NotNull(result.Registrations);
        Assert.Empty(result.Statements);
    }
}
