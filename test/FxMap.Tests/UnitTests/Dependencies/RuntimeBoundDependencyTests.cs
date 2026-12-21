using System.Reflection;
using FxMap.EntityFrameworkCore.Exceptions;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace FxMap.Tests.UnitTests.Dependencies;

/// <summary>
/// Each target framework of the libraries is compiled against the major of the runtime-bound packages (EF Core,
/// Microsoft.Extensions.*) that goes with it, and the tests of a target framework run with that major. With one floor
/// for all (8.0.0), the net10.0 build was compiled against version 8 and could throw MissingMethodException in an
/// application on version 10, and no test ran it with version 10.
/// </summary>
public class RuntimeBoundDependencyTests
{
    private static readonly int RuntimeMajor = Environment.Version.Major;

    public static TheoryData<string, string> RuntimeBoundReferences => new()
    {
        { "FxMap", "Microsoft.Extensions.DependencyInjection.Abstractions" },
        { "FxMap", "Microsoft.Extensions.Logging.Abstractions" },
        { "FxMap.EntityFrameworkCore", "Microsoft.EntityFrameworkCore" },
        { "FxMap.Nats", "Microsoft.Extensions.Hosting.Abstractions" },
        { "FxMap.RabbitMq", "Microsoft.Extensions.Hosting.Abstractions" },
        { "FxMap.Kafka", "Microsoft.Extensions.Hosting.Abstractions" },
        { "FxMap.Aws.Sqs", "Microsoft.Extensions.Hosting.Abstractions" },
        { "FxMap.Azure.ServiceBus", "Microsoft.Extensions.Hosting.Abstractions" }
    };

    [Theory]
    [MemberData(nameof(RuntimeBoundReferences))]
    public void A_library_is_compiled_against_the_major_of_its_target_framework(string library, string dependency)
    {
        var reference = Assembly.Load(library).GetReferencedAssemblies().SingleOrDefault(a => a.Name == dependency);

        reference.ShouldNotBeNull($"{library} references {dependency}");
        reference.Version!.Major.ShouldBe(RuntimeMajor,
            $"the {RuntimeMajor}.0 build of {library} must be compiled against {dependency} {RuntimeMajor}");
    }

    [Fact]
    public void The_tests_run_with_the_ef_core_of_their_target_framework() =>
        typeof(DbContext).Assembly.GetName().Version!.Major.ShouldBe(RuntimeMajor);

    [Fact]
    public void The_ef_core_provider_is_loaded_with_the_ef_core_of_the_tests() =>
        typeof(EntityFrameworkCoreException).Assembly.GetReferencedAssemblies()
            .Single(a => a.Name == "Microsoft.EntityFrameworkCore").Version!.Major
            .ShouldBe(typeof(DbContext).Assembly.GetName().Version!.Major);
}
