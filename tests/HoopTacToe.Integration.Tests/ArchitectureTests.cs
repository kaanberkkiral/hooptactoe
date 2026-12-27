using System.Reflection;
using System.Xml.Linq;
using NetArchTest.Rules;

namespace HoopTacToe.Integration.Tests;

/// <summary>
/// Enforces the Onion dependency rule (SDD): dependencies point inward only.
/// </summary>
[Trait("Category", "NFR-S1")]
public class ArchitectureTests
{
    private const string Domain = "HoopTacToe.Domain";
    private const string Application = "HoopTacToe.Application";
    private const string Infrastructure = "HoopTacToe.Infrastructure";
    private const string Persistence = "HoopTacToe.Persistence";
    private const string Web = "HoopTacToe.Web";

    private static readonly Assembly DomainAssembly = HoopTacToe.Domain.AssemblyReference.Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(HoopTacToe.Application.DependencyInjection).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(HoopTacToe.Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly PersistenceAssembly = typeof(HoopTacToe.Persistence.DependencyInjection).Assembly;

    // Frameworks the inner layers must never see.
    private static readonly string[] OuterFrameworks =
        ["Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "System.Net.Http"];

    /// <summary>Allowed project references per project (the Onion rule).</summary>
    public static TheoryData<string, string[]> AllowedProjectReferences => new()
    {
        { Domain, [] },
        { Application, [Domain] },
        { Infrastructure, [Application, Domain] },
        { Persistence, [Application, Domain] },
        { Web, [Application, Domain, Infrastructure, Persistence] },
    };

    [Theory]
    [MemberData(nameof(AllowedProjectReferences))]
    public void ProjectReferences_FollowOnionRule(string project, string[] expected)
    {
        var csproj = Path.Combine(TestPaths.RepositoryRoot, "src", project, $"{project}.csproj");

        var actual = XDocument.Load(csproj)
            .Descendants("ProjectReference")
            // csproj paths use '\'; normalize so the test also runs on Linux CI.
            .Select(r => Path.GetFileNameWithoutExtension(r.Attribute("Include")!.Value.Replace('\\', '/')))
            .Order()
            .ToArray();

        Assert.Equal(expected.Order().ToArray(), actual);
    }

    [Fact]
    public void Domain_DependsOnNoOtherLayerOrFramework()
    {
        AssertNoDependency(DomainAssembly, [Application, Infrastructure, Persistence, Web, .. OuterFrameworks, "Microsoft.Extensions"]);
    }

    [Fact]
    public void DomainEntities_UseNoMappingAttributes()
    {
        // Mapping is done with the Fluent API in Persistence (SDD).
        AssertNoDependency(DomainAssembly, ["System.ComponentModel.DataAnnotations"]);
    }

    [Fact]
    public void Application_DependsOnlyOnDomain()
    {
        AssertNoDependency(ApplicationAssembly, [Infrastructure, Persistence, Web, .. OuterFrameworks]);
    }

    [Fact]
    public void Infrastructure_DoesNotDependOnPersistenceOrWeb()
    {
        AssertNoDependency(InfrastructureAssembly, [Persistence, Web]);
    }

    [Fact]
    public void Persistence_DoesNotDependOnInfrastructureOrWeb()
    {
        AssertNoDependency(PersistenceAssembly, [Infrastructure, Web]);
    }

    [Fact]
    public void InnerAssemblies_DoNotReferenceOuterAssemblies()
    {
        // Assembly-level check complements the type-level NetArchTest rules.
        string[] forbiddenForApplication = [Infrastructure, Persistence, Web, "Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore"];

        Assert.Empty(ReferencedAssembliesStartingWith(DomainAssembly, [Application, .. forbiddenForApplication]));
        Assert.Empty(ReferencedAssembliesStartingWith(ApplicationAssembly, forbiddenForApplication));
    }

    private static void AssertNoDependency(Assembly assembly, string[] forbidden)
    {
        var result = Types.InAssembly(assembly)
            .Should()
            .NotHaveDependencyOnAny(forbidden)
            .GetResult();

        Assert.True(result.IsSuccessful,
            $"{assembly.GetName().Name} has forbidden dependencies: {string.Join(", ", result.FailingTypeNames ?? [])}");
    }

    private static string[] ReferencedAssembliesStartingWith(Assembly assembly, string[] prefixes) =>
        assembly.GetReferencedAssemblies()
            .Select(a => a.Name!)
            .Where(name => prefixes.Any(p => name.StartsWith(p, StringComparison.Ordinal)))
            .ToArray();
}
