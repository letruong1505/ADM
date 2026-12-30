using AssetManager.Domain.Security;
using Xunit;

namespace AssetManager.Domain.Tests;

public class PasswordLengthTests
{
    [Fact]
    public void Eight_characters_with_all_groups_is_enough() => Assert.Empty(PasswordPolicy.Validate("Ktv@2026"));

    [Fact]
    public void Seven_characters_is_too_short() => Assert.Contains("Ít nhất 8 ký tự.", PasswordPolicy.Validate("Ktv@202"));
}
