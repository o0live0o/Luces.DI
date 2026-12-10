using System.Diagnostics;
using System.Globalization;
using System.Text;
using Xunit;
using Xunit.Abstractions;
using static Luces.DI.Tests.GeneratorTest;

namespace Luces.DI.Tests;

// Larger compile: $env:LUCES_DI_LOAD_COUNT = "5000"
// dotnet test tests/Luces.DI.Tests --filter Category=Load
public class GeneratorLoadTests
{
    private const int DefaultCount = 256;
    private const int MinimumCount = 1;
    private const int MaximumCount = 10000;
    private const string CountVariable = "LUCES_DI_LOAD_COUNT";

    private readonly ITestOutputHelper _output;

    public GeneratorLoadTests(ITestOutputHelper output) => _output = output;

    [Fact]
    [Trait("Category", "Load")]
    public void Many_scoped_handlers_register_in_name_order_without_diagnostics()
    {
        var count = ReadCount();
        var width = count.ToString(CultureInfo.InvariantCulture).Length;
        var format = "D" + width.ToString(CultureInfo.InvariantCulture);
        var source = BuildSource(count, format);

        var stopwatch = Stopwatch.StartNew();
        var result = Run(source, singleResolve: "LoadFixture.IHandler:1");
        stopwatch.Stop();

        _output.WriteLine(
            "Load handlers: {0}. Source characters: {1}. Generator and compilation checks elapsed: {2}.",
            count.ToString(CultureInfo.InvariantCulture),
            source.Length.ToString(CultureInfo.InvariantCulture),
            stopwatch.Elapsed.ToString("c", CultureInfo.InvariantCulture));

        result.AssertDiagnostics();
        Assert.NotNull(result.Definitions);
        Assert.NotNull(result.Registrations);

        var expected = new string[count];
        for (var index = 1; index <= count; index++)
        {
            var name = index.ToString(format, CultureInfo.InvariantCulture);
            expected[index - 1] =
                "services.AddScoped<global::LoadFixture.IHandler<global::LoadFixture.Model" + name
                + ">, global::LoadFixture.Handler" + name + ">();";
        }

        Assert.Equal(expected, result.Statements);
    }

    private static int ReadCount()
    {
        var raw = Environment.GetEnvironmentVariable(CountVariable);
        if (string.IsNullOrEmpty(raw))
            return DefaultCount;

        if (!int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var count)
            || count < MinimumCount
            || count > MaximumCount)
        {
            throw new InvalidOperationException(
                CountVariable + " must be an invariant integer from "
                + MinimumCount.ToString(CultureInfo.InvariantCulture) + " to "
                + MaximumCount.ToString(CultureInfo.InvariantCulture)
                + ". Set it with: $env:" + CountVariable + " = \"5000\". Actual value: '" + raw + "'.");
        }

        return count;
    }

    private static string BuildSource(int count, string format)
    {
        var builder = new StringBuilder(count * 160);
        builder.AppendLine("using Luces.DI;");
        builder.AppendLine("namespace LoadFixture;");
        builder.AppendLine("public interface IHandler<T>{}");

        for (var index = count; index >= 1; index--)
        {
            var name = index.ToString(format, CultureInfo.InvariantCulture);
            builder.Append("public sealed class Model").Append(name).AppendLine("{}");
            builder.Append("[RegisterScoped]");
            if (index % 10 == 0)
                builder.Append("[RegisterScoped]");
            builder.Append("public sealed class Handler").Append(name)
                .Append(":IHandler<Model").Append(name).AppendLine(">{}");
        }

        return builder.ToString();
    }
}
