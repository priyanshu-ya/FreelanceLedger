using FreelanceLedger.Domain.Identity;

namespace FreelanceLedger.UnitTests;

public class LoginIdentifierTests
{
    [Theory]
    [InlineData("98765 43210", "+919876543210")]
    [InlineData("+91 98765-43210", "+919876543210")]
    [InlineData("919876543210", "+919876543210")]
    [InlineData("09876543210", "+919876543210")]
    [InlineData("+44 7911 123456", "+447911123456")]
    [InlineData("  Asha@Example.COM ", "asha@example.com")]
    public void Normalises_to_one_form(string input, string expected) =>
        Assert.Equal(expected, LoginIdentifier.Parse(input).Value);

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("5876543210")]
    [InlineData("+91 12345 67890")]
    [InlineData("asha@localhost")]
    [InlineData("Asha <asha@example.com>")]
    public void Rejects_anything_else(string input) => Assert.False(LoginIdentifier.TryParse(input, out _));
}
