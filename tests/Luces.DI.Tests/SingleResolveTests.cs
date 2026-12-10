using Xunit;
using static Luces.DI.Tests.GeneratorTest;

namespace Luces.DI.Tests;

public class SingleResolveTests
{
    [Fact]
    public void Single_implementation_with_an_unkeyed_registration_is_accepted()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface ICommand { }

            [RegisterSingleton]
            public sealed class SaveCommand : ICommand { }
            """,
            singleResolve: "App.ICommand");

        result.AssertDiagnostics();
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.ICommand, global::App.SaveCommand>();",
            },
            result.Statements);
    }

    [Fact]
    public void Keyed_only_registration_is_reported_and_still_emitted()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface ICommand { }

            [RegisterSingleton(typeof(ICommand), Key = "primary")]
            public sealed class SaveCommand : ICommand { }
            """,
            singleResolve: "App.ICommand");

        result.AssertDiagnostics("DIREG006");
        Assert.Equal(
            new[]
            {
                "services.AddKeyedSingleton<global::App.ICommand, global::App.SaveCommand>(\"primary\");",
            },
            result.Statements);
    }

    [Fact]
    public void Unannotated_implementation_of_a_configured_service_is_reported()
    {
        var result = Run(
            """
            namespace App;

            public interface ICommand { }

            public sealed class SaveCommand : ICommand { }
            """,
            singleResolve: "App.ICommand");

        result.AssertDiagnostics("DIREG006");
        Assert.Empty(result.Statements);
    }

    [Fact]
    public void Distinct_closed_services_are_accepted()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface IHandler<T> { }

            [RegisterSingleton]
            public sealed class IntHandler : IHandler<int> { }

            [RegisterSingleton]
            public sealed class StringHandler : IHandler<string> { }
            """,
            singleResolve: "App.IHandler:1");

        result.AssertDiagnostics();
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.IHandler<int>, global::App.IntHandler>();",
                "services.AddSingleton<global::App.IHandler<string>, global::App.StringHandler>();",
            },
            result.Statements);
    }

    [Fact]
    public void Open_generic_unkeyed_handler_satisfies_the_configured_contract()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface IHandler<T> { }

            [RegisterSingleton]
            public sealed class Handler<T> : IHandler<T> { }
            """,
            singleResolve: "App.IHandler:1");

        result.AssertDiagnostics();
        Assert.Equal(
            new[]
            {
                "services.AddSingleton(typeof(global::App.IHandler<>), typeof(global::App.Handler<>));",
            },
            result.Statements);
    }

    [Fact]
    public void Multiple_implementations_of_one_closed_service_are_reported_and_still_emitted()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface IHandler<T> { }

            [RegisterSingleton]
            public sealed class AlphaHandler : IHandler<int> { }

            [RegisterSingleton]
            public sealed class BetaHandler : IHandler<int> { }
            """,
            singleResolve: "App.IHandler:1");

        result.AssertDiagnostics("DIREG002");
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.IHandler<int>, global::App.AlphaHandler>();",
                "services.AddSingleton<global::App.IHandler<int>, global::App.BetaHandler>();",
            },
            result.Statements);
    }

    [Fact]
    public void Duplicate_implementation_in_a_referenced_assembly_is_reported()
    {
        var dependency = CompileReference(
            "Commands",
            """
            namespace Contoso.Commands;

            public interface ICommand { }

            public sealed class FirstCommand : ICommand { }
            """);

        var result = Run(
            """
            using Luces.DI;

            namespace Contoso.Commands;

            [RegisterSingleton]
            public sealed class SecondCommand : ICommand { }
            """,
            singleResolve: "Contoso.Commands.ICommand",
            extraReferences: dependency);

        result.AssertDiagnostics("DIREG002");
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::Contoso.Commands.ICommand, global::Contoso.Commands.SecondCommand>();",
            },
            result.Statements);
    }

    [Fact]
    public void Open_generic_explicit_unbound_registration_satisfies_the_configured_contract()
    {
        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public interface IHandler<T> { }

            [RegisterScoped(typeof(IHandler<>))]
            public sealed class Handler<T> : IHandler<T> { }
            """,
            singleResolve: "App.IHandler:1");

        result.AssertDiagnostics();
        Assert.Equal(
            new[]
            {
                "services.AddScoped(typeof(global::App.IHandler<>), typeof(global::App.Handler<>));",
            },
            result.Statements);
    }

    [Fact]
    public void Referenced_library_implementation_is_reported_and_the_source_registration_is_kept()
    {
        var contracts = CompileReference(
            "Contracts",
            """
            namespace App;

            public interface ICommand { }
            """);

        var library = CompileReference(
            "Library",
            """
            namespace App;

            public sealed class External : ICommand { }
            """,
            contracts);

        var result = Run(
            """
            using Luces.DI;

            namespace App;

            public class Container
            {
                [RegisterScoped]
                public sealed class Nested : ICommand { }
            }
            """,
            singleResolve: "App.ICommand",
            extraReferences: [contracts, library]);

        result.AssertDiagnostics("DIREG002");
        Assert.Equal(
            new[]
            {
                "services.AddScoped<global::App.ICommand, global::App.Container.Nested>();",
            },
            result.Statements);
    }

    [Fact]
    public void Invalid_arity_and_backtick_notation_still_detect_an_unregistered_implementation()
    {
        var result = Run(
            """
            namespace App;

            public interface ICommand { }

            public sealed class Save : ICommand { }
            """,
            singleResolve: "App.ICommand:-1; App.ICommand, App.ICommand:0; App.IHandler`1");

        result.AssertDiagnostics("DIREG006", "DIREG007", "DIREG007");
        Assert.Empty(result.Statements);
    }
}
