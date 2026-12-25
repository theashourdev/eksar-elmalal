using EksarElmalal.Domain.Common;

namespace EksarElmalal.Domain.Tests;

public class PublicIdTests
{
    [Fact]
    public void New_ids_are_unique_and_parse_back()
    {
        var ids = Enumerable.Range(0, 10_000).Select(_ => PublicId.New()).ToList();

        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Equal(id, PublicId.Parse(id.Value)));
    }

    [Fact]
    public void Lower_case_input_is_accepted() =>
        Assert.Equal("K7M2QX9WTB4H", PublicId.Parse("k7m2qx9wtb4h").Value);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("42")]
    [InlineData("K7M2QX9WTB4")]
    [InlineData("K7M2QX9WTB4HH")]
    [InlineData("K7M2QX9WTB4I")]
    [InlineData("K7M2QX9WTB4'")]
    [InlineData("K7M2QX9WTB4\u0661")]
    public void Anything_else_is_rejected(string? input) =>
        Assert.False(PublicId.TryParse(input, null, out _));

    [Fact]
    public void An_uninitialized_id_cannot_be_used() =>
        Assert.Throws<InvalidOperationException>(() => default(PublicId).Value);
}
