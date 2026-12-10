using Xunit;
using static Luces.DI.Tests.GeneratorTest;

namespace Luces.DI.Tests;

public class DiagnosticTests
{
    [Fact]
    public void Lifetime_conflict_skips_the_type_and_keeps_a_valid_peer()
    {
        var result = Run("""
            using Luces.DI;

            namespace App;

            public interface IClock { }

            public interface IStore { }

            [RegisterSingleton]
            [RegisterScoped]
            public sealed class Store : IStore { }

            [RegisterSingleton]
            public sealed class SystemClock : IClock { }
            """);

        result.AssertDiagnostics("DIREG001");
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.IClock, global::App.SystemClock>();",
            },
            result.Statements);
    }

    [Fact]
    public void Private_and_file_local_types_are_skipped_and_a_public_peer_survives()
    {
        var result = Run("""
            using Luces.DI;

            namespace App;

            public interface IClock { }

            public interface ISecret { }

            public interface ILocal { }

            [RegisterSingleton]
            file sealed class LocalClock : ILocal { }

            public sealed class Holder
            {
                [RegisterSingleton]
                private sealed class Secret : ISecret { }
            }

            [RegisterSingleton]
            public sealed class SystemClock : IClock { }
            """);

        result.AssertDiagnostics("DIREG003", "DIREG003");
        result.AssertDiagnosticOn("DIREG003", "LocalClock");
        result.AssertDiagnosticOn("DIREG003", "Secret");
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.IClock, global::App.SystemClock>();",
            },
            result.Statements);
    }

    [Fact]
    public void Reordered_generic_arguments_and_an_open_containing_type_are_skipped()
    {
        var result = Run("""
            using Luces.DI;

            namespace App;

            public interface IPair<TFirst, TSecond> { }

            public interface IWorker<T> { }

            public interface IRepository<TEntity> { }

            [RegisterScoped]
            public sealed class Flipped<TFirst, TSecond> : IPair<TSecond, TFirst> { }

            public class Outer<T>
            {
                [RegisterScoped]
                public sealed class Inner : IWorker<T> { }
            }

            [RegisterScoped]
            public sealed class Repository<TEntity> : IRepository<TEntity> { }
            """);

        result.AssertDiagnostics("DIREG004", "DIREG004");
        result.AssertDiagnosticOn("DIREG004", "Flipped");
        result.AssertDiagnosticOn("DIREG004", "Inner");
        Assert.Equal(
            new[]
            {
                "services.AddScoped(typeof(global::App.IRepository<>), typeof(global::App.Repository<>));",
            },
            result.Statements);
    }

    [Fact]
    public void Ambiguous_service_inference_skips_the_type()
    {
        var result = Run("""
            using Luces.DI;

            namespace App;

            public interface IReader { }

            public interface IWriter { }

            [RegisterScoped]
            public sealed class Store : IReader, IWriter { }
            """);

        result.AssertDiagnostics("DIREG005");
        Assert.Empty(result.Statements);
    }

    [Fact]
    public void Incompatible_service_type_is_skipped_and_a_valid_peer_survives()
    {
        var result = Run("""
            using Luces.DI;

            namespace App;

            public interface IClock { }

            public interface IOther { }

            [RegisterSingleton(typeof(IOther))]
            public sealed class SystemClock : IClock { }

            [RegisterTransient]
            public sealed class OtherService : IOther { }
            """);

        result.AssertDiagnostics("DIREG008");
        Assert.Equal(
            new[]
            {
                "services.AddTransient<global::App.IOther, global::App.OtherService>();",
            },
            result.Statements);
    }

    [Fact]
    public void Array_and_null_service_arguments_are_rejected_without_self_fallback()
    {
        var result = Run("""
            using Luces.DI;

            namespace App;

            public interface IClock { }

            [RegisterSingleton(typeof(int[]))]
            [RegisterSingleton(null)]
            public sealed class SystemClock : IClock { }
            """);

        result.AssertDiagnostics("DIREG008", "DIREG008");
        Assert.Empty(result.Statements);
    }

    [Fact]
    public void Invalid_namespace_suppresses_both_generated_files()
    {
        var result = Run(
            """
            namespace App;

            public sealed class AppRoot { }
            """,
            definitionNamespace: "1Bad.Namespace");

        result.AssertDiagnostics("DIREG007");
        Assert.Null(result.Definitions);
        Assert.Null(result.Registrations);
    }

    [Fact]
    public void Invalid_single_resolve_option_still_emits_both_files()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface IClock { }

            [RegisterSingleton]
            public sealed class SystemClock : IClock { }
            """,
            singleResolve: "not a type!!");

        result.AssertDiagnostics("DIREG007");
        Assert.NotNull(result.Definitions);
        Assert.NotNull(result.Registrations);
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.IClock, global::App.SystemClock>();",
            },
            result.Statements);
    }

    [Fact]
    public void Non_interface_and_unresolved_single_resolve_entries_are_reported()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface IClock { }

            [RegisterSingleton]
            public sealed class SystemClock : IClock { }
            """,
            singleResolve: "App.SystemClock,App.IMissing");

        result.AssertDiagnostics("DIREG007", "DIREG007");
        Assert.NotNull(result.Definitions);
        Assert.NotNull(result.Registrations);
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.IClock, global::App.SystemClock>();",
            },
            result.Statements);
    }

    [Fact]
    public void Definition_namespace_collision_suppresses_both_generated_files()
    {
        var result = Run("""
            namespace Luces.DI;

            public interface IAutoScoped { }
            """);

        result.AssertDiagnostics("DIREG009");
        Assert.Null(result.Definitions);
        Assert.Null(result.Registrations);
    }
}
