using ContentFactory.Settings.Domain;

namespace ContentFactory.Settings.Tests;

public sealed class DatabaseSettingsTests
{
    [Fact]
    public void Valid_values_are_trimmed_except_the_password()
    {
        var result = DatabaseSettings.Create(" localhost ", 3306, " cf ", " root ", " p@ss ");

        Assert.True(result.IsSuccess);
        Assert.Equal("localhost", result.Value.Server);
        Assert.Equal(3306, result.Value.Port);
        Assert.Equal("cf", result.Value.Database);
        Assert.Equal("root", result.Value.UserName);
        Assert.Equal(" p@ss ", result.Value.Password);
    }

    [Fact]
    public void Missing_password_becomes_empty()
    {
        Assert.Equal(string.Empty, DatabaseSettings.Create("h", 1, "d", "u", null).Value.Password);
    }

    [Theory]
    [InlineData("", 3306, "d", "u", "Settings.ServerRequired")]
    [InlineData("h", 0, "d", "u", "Settings.PortOutOfRange")]
    [InlineData("h", 65536, "d", "u", "Settings.PortOutOfRange")]
    [InlineData("h", 3306, " ", "u", "Settings.DatabaseRequired")]
    [InlineData("h", 3306, "d", "", "Settings.UserNameRequired")]
    public void Invalid_values_are_rejected(string server, int port, string database, string user, string code)
    {
        var result = DatabaseSettings.Create(server, port, database, user, "p");

        Assert.True(result.IsFailure);
        Assert.Equal(code, result.Error.Code);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(65535)]
    public void Port_bounds_are_inclusive(int port)
    {
        Assert.True(DatabaseSettings.Create("h", port, "d", "u", "p").IsSuccess);
    }
}
