using HoopTacToe.Domain;

namespace HoopTacToe.Domain.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Assembly_IsDomainAssembly()
    {
        Assert.Equal("HoopTacToe.Domain", AssemblyReference.Assembly.GetName().Name);
    }
}
