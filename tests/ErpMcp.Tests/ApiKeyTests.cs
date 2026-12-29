using ErpMcp.Domain;

namespace ErpMcp.Tests;

public sealed class ApiKeyTests
{
    [Fact]
    public void Generated_keys_carry_the_prefix_and_never_repeat()
    {
        var keys = Enumerable.Range(0, 50).Select(_ => ApiKey.Generate()).ToList();

        keys.Should().AllSatisfy(k => k.Should().StartWith(ApiKey.Prefix));
        keys.Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void A_key_verifies_against_its_own_hash()
    {
        var key = ApiKey.Generate();
        var (hash, salt, prefix) = ApiKey.Hash(key);

        ApiKey.Verify(key, hash, salt).Should().BeTrue();
        prefix.Should().Be(key[..ApiKey.LookupPrefixLength]);
    }

    [Fact]
    public void The_same_key_hashed_twice_gets_different_salts()
    {
        var key = ApiKey.Generate();

        var first = ApiKey.Hash(key);
        var second = ApiKey.Hash(key);

        second.Salt.Should().NotBe(first.Salt);
        second.Hash.Should().NotBe(first.Hash);
        ApiKey.Verify(key, first.Hash, first.Salt).Should().BeTrue();
        ApiKey.Verify(key, second.Hash, second.Salt).Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData("erpk_wrong")]
    [InlineData("not-a-key")]
    public void A_wrong_key_does_not_verify(string wrong)
    {
        var (hash, salt, _) = ApiKey.Hash(ApiKey.Generate());

        ApiKey.Verify(wrong, hash, salt).Should().BeFalse();
    }

    [Fact]
    public void A_malformed_stored_hash_is_rejected_rather_than_throwing()
    {
        var key = ApiKey.Generate();

        ApiKey.Verify(key, "not base64 !!", "also not base64 !!").Should().BeFalse();
        ApiKey.Verify(key, "", "").Should().BeFalse();
    }
}
