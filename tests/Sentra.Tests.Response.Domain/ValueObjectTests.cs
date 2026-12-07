namespace Sentra.Tests.Response.Domain;

public sealed class ValueObjectTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_tenant_id_is_not_blank(string value) => Assert.Throws<ArgumentException>(() => new TenantId(value));

    [Fact]
    public void A_tenant_id_has_at_most_a_hundred_characters()
    {
        Assert.Equal(new string('t', 100), new TenantId(new string('t', 100)).Value);
        Assert.Throws<ArgumentOutOfRangeException>(() => new TenantId(new string('t', 101)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_entity_has_an_id_that_is_not_blank(string id) => Assert.Throws<ArgumentException>(() => new Entity(EntityKind.User, id));

    [Fact]
    public void An_entity_id_has_at_most_two_hundred_characters()
    {
        Assert.Equal(new string('e', 200), new Entity(EntityKind.Device, new string('e', 200)).Id);
        Assert.Throws<ArgumentOutOfRangeException>(() => new Entity(EntityKind.Device, new string('e', 201)));
    }
}
