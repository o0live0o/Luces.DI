using Xunit;
using static Luces.DI.Tests.GeneratorTest;

namespace Luces.DI.Tests;

public class GenericRegistrationTests
{
    [Fact]
    public void Open_closed_and_keyed_open_generics_register_in_order()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IRepo<T> { }

            [RegisterScoped]
            public sealed class Repo<T> : IRepo<T> { }

            [RegisterSingleton(typeof(IRepo<int>))]
            public sealed class IntRepo : IRepo<int> { }

            [RegisterTransient(typeof(IRepo<>), Key = "cache")]
            public sealed class KeyedRepo<T> : IRepo<T> { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddSingleton<global::Demo.IRepo<int>, global::Demo.IntRepo>();",
            "services.AddKeyedTransient(typeof(global::Demo.IRepo<>), \"cache\", typeof(global::Demo.KeyedRepo<>));",
            "services.AddScoped(typeof(global::Demo.IRepo<>), typeof(global::Demo.Repo<>));",
        }, result.Statements);
    }

    [Fact]
    public void Open_generic_registers_itself()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            [RegisterScoped]
            class Cache<T> { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddScoped(typeof(global::Demo.Cache<>), typeof(global::Demo.Cache<>));",
        }, result.Statements);
    }

    [Fact]
    public void Explicit_open_generic_base_registers_the_derived_type()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            class Base<T> { }

            [RegisterTransient(typeof(Base<>))]
            sealed class Worker<T> : Base<T> { }
            """);

        result.AssertDiagnostics();
        Assert.Equal(new[]
        {
            "services.AddTransient(typeof(global::Demo.Base<>), typeof(global::Demo.Worker<>));",
        }, result.Statements);
    }

    [Fact]
    public void Arity_mismatch_is_skipped()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IRepo<T> { }

            [RegisterScoped]
            sealed class Repo<T, U> : IRepo<T> { }
            """);

        result.AssertDiagnostics("DIREG004");
        Assert.Empty(result.Statements);
    }

    [Fact]
    public void Array_of_private_nested_type_argument_is_unreachable()
    {
        var result = Run("""
            using Luces.DI;

            namespace Demo;

            public interface IBox<T> { }

            public class Outer
            {
                private class Hidden { }

                [RegisterScoped(typeof(IBox<Hidden[]>))]
                public class Worker { }
            }
            """);

        result.AssertDiagnostics("DIREG003");
        Assert.Empty(result.Statements);
    }
}
