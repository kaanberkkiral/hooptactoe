using System.Reflection;
using System.Runtime.Versioning;
using HoopTacToe.Application;
using HoopTacToe.Application.Abstractions.Data;
using HoopTacToe.Infrastructure;
using HoopTacToe.Infrastructure.NbaData;
using HoopTacToe.Web.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HoopTacToe.Integration.Tests;

/// <summary>RAD implementation and supportability constraints that can be read from the built assemblies (no database).</summary>
public class ImplementationTests
{
    private static readonly Assembly[] ProductionAssemblies =
    [
        HoopTacToe.Domain.AssemblyReference.Assembly,
        typeof(HoopTacToe.Application.DependencyInjection).Assembly,
        typeof(HoopTacToe.Infrastructure.DependencyInjection).Assembly,
        typeof(HoopTacToe.Persistence.DependencyInjection).Assembly,
        typeof(MatchHub).Assembly,
    ];

    [Fact]
    [Trait("Category", "NFR-I1")]
    public void EveryProject_TargetsDotNet10_TheCurrentLts()
    {
        Assert.All(ProductionAssemblies, assembly =>
            Assert.Equal(".NETCoreApp,Version=v10.0", assembly.GetCustomAttribute<TargetFrameworkAttribute>()?.FrameworkName));
    }

    [Fact]
    [Trait("Category", "NFR-I2")]
    public void RealTimePlay_UsesSignalR_AndDataAccess_UsesEfCoreWithSqlServer()
    {
        Assert.Equal(typeof(Hub<>), typeof(MatchHub).BaseType!.GetGenericTypeDefinition());
        var persistence = typeof(HoopTacToe.Persistence.DependencyInjection).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.Contains("Microsoft.EntityFrameworkCore.SqlServer", persistence);
    }

    [Theory]
    [Trait("Category", "NFR-S2")]
    [InlineData("BallDontLie", typeof(BallDontLieClient))]
    [InlineData("Csv", typeof(CsvRosterProvider))]
    public void TheNbaDataSource_IsOneInterface_WhoseImplementationComesFromConfiguration(string source, Type expected)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["DataSync:Source"] = source })
            .Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddApplication(configuration)
            .AddInfrastructure(configuration)
            .BuildServiceProvider();

        using var scope = services.CreateScope();
        Assert.IsType(expected, scope.ServiceProvider.GetRequiredService<INbaDataProvider>());

        // The game rules (Application) know only the interface, never an implementation.
        Assert.Equal(typeof(INbaDataProvider).Assembly, typeof(HoopTacToe.Application.DependencyInjection).Assembly);
        Assert.DoesNotContain(typeof(HoopTacToe.Application.DependencyInjection).Assembly.GetReferencedAssemblies(),
            a => a.Name == "HoopTacToe.Infrastructure");
    }
}
