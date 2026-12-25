using EksarElmalal.Contracts.Questions;

namespace EksarElmalal.Integration.Tests;

public class ContractTests
{
    /// <summary>Ids in contracts must be public id strings. A numeric one would be a leaked database key.</summary>
    [Fact]
    public void Contracts_never_expose_database_keys()
    {
        var leaks = typeof(QuestionPack).Assembly.GetExportedTypes()
            .SelectMany(t => t.GetProperties())
            .Where(p => p.Name.EndsWith("Id", StringComparison.Ordinal) && p.PropertyType != typeof(string))
            .Select(p => $"{p.DeclaringType!.Name}.{p.Name}");

        Assert.Empty(leaks);
    }
}
