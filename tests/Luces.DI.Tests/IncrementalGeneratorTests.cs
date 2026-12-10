using Microsoft.CodeAnalysis;
using Xunit;
using static Luces.DI.Tests.GeneratorTest;

namespace Luces.DI.Tests;

public class IncrementalGeneratorTests
{
    [Fact]
    public void Replacing_a_candidate_tree_drops_its_registration_and_keeps_the_unchanged_peer()
    {
        var unchanged = Parse("""
            using Luces.DI;

            namespace App;

            public interface IClock { }

            public interface IStore { }

            [RegisterSingleton]
            public sealed class SystemClock : IClock { }
            """, "Clock.cs");

        var candidate = Parse("""
            using Luces.DI;

            namespace App;

            [RegisterScoped]
            public sealed class Store : IStore { }
            """, "Store.cs");

        var compilation = CreateCompilation([unchanged, candidate]);
        GeneratorDriver driver = CreateDriver();
        var first = Run(ref driver, compilation);

        first.AssertDiagnostics();
        Assert.Equal(
            new[]
            {
                "services.AddScoped<global::App.IStore, global::App.Store>();",
                "services.AddSingleton<global::App.IClock, global::App.SystemClock>();",
            },
            first.Statements);

        var removed = Parse("""
            namespace App;

            public sealed class Store { }
            """, "Store.cs");

        compilation = compilation.ReplaceSyntaxTree(candidate, removed);
        var second = Run(ref driver, compilation);

        second.AssertDiagnostics();
        Assert.Equal(
            new[]
            {
                "services.AddSingleton<global::App.IClock, global::App.SystemClock>();",
            },
            second.Statements);
    }
}
