using AssetManager.Domain.Security;
using Xunit;

namespace AssetManager.Domain.Tests;

public class SecurityTests
{
    [Theory]
    [InlineData("")]
    [InlineData("Abc!1")]
    [InlineData("abcdefghijkl1!")]   // thiếu chữ hoa
    [InlineData("ABCDEFGHIJKL1!")]   // thiếu chữ thường
    [InlineData("Abcdefghijkl!!")]   // thiếu chữ số
    [InlineData("Abcdefghijkl12")]   // thiếu ký tự đặc biệt
    public void PasswordPolicy_RejectsWeakPasswords(string password)
    {
        Assert.NotEmpty(PasswordPolicy.Validate(password));
    }

    [Fact]
    public void PasswordPolicy_AcceptsStrongPassword()
    {
        Assert.Empty(PasswordPolicy.Validate("Abcdefghijk1!"));
    }

    [Fact]
    public void PasswordHasher_VerifiesCorrectSecretOnly()
    {
        var hash = PasswordHasher.Hash("Abcdefghijk1!");

        Assert.True(PasswordHasher.Verify("Abcdefghijk1!", hash));
        Assert.False(PasswordHasher.Verify("Abcdefghijk1?", hash));
        Assert.False(PasswordHasher.Verify("Abcdefghijk1!", "khong-hop-le"));
    }

    [Fact]
    public void PasswordHasher_UsesRandomSalt()
    {
        var a = PasswordHasher.Hash("Abcdefghijk1!");
        var b = PasswordHasher.Hash("Abcdefghijk1!");

        Assert.NotEqual(a, b);
        Assert.DoesNotContain("Abcdefghijk1!", a);
    }

    [Fact]
    public void RecoveryKey_HasExpectedFormat()
    {
        var key = RecoveryKey.Generate();

        Assert.Matches("^[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}-[A-Z2-9]{4}$", key);
    }

    [Fact]
    public void RecoveryKey_VerifyIgnoresDashesAndCase()
    {
        var key = RecoveryKey.Generate();
        var stored = RecoveryKey.Hash(key);

        Assert.True(RecoveryKey.Verify(key, stored));
        Assert.True(RecoveryKey.Verify(key.Replace("-", "").ToLowerInvariant(), stored));
        Assert.False(RecoveryKey.Verify(RecoveryKey.Generate(), stored));
    }

    [Fact]
    public void RecoveryKey_RejectsWrongLength()
    {
        var key = RecoveryKey.Generate();
        var stored = RecoveryKey.Hash(key);

        Assert.False(RecoveryKey.Verify(key[..10], stored));
    }

    [Theory]
    [InlineData(0, null)]
    [InlineData(4, null)]
    [InlineData(5, 15)]
    [InlineData(9, 15)]
    [InlineData(10, 30)]
    [InlineData(15, 60)]
    public void LockoutPolicy_DoublesAfterEachThreshold(int failures, int? expectedMinutes)
    {
        var lockout = LockoutPolicy.LockoutFor(failures);

        if (expectedMinutes is null)
            Assert.Null(lockout);
        else
            Assert.Equal(TimeSpan.FromMinutes(expectedMinutes.Value), lockout);
    }

    [Fact]
    public void LockoutPolicy_CapsAtTwentyFourHours()
    {
        Assert.Equal(TimeSpan.FromHours(24), LockoutPolicy.LockoutFor(1000));
    }
}
