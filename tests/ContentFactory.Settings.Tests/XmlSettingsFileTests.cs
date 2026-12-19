using ContentFactory.Settings.Infrastructure;

namespace ContentFactory.Settings.Tests;

public sealed class XmlSettingsFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cf-settings-").FullName;

    private string ConfigPath => Path.Combine(_dir, "config.xml");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Theory]
    [InlineData("ab]]>cd")]
    [InlineData("]]>]]>")]
    [InlineData("]]>start")]
    [InlineData("end]]>")]
    [InlineData("]]]]>>")]
    [InlineData("<a & b> \"q\" 'q'")]
    [InlineData("  có khoảng trắng  ")]
    [InlineData("Đèn ngủ 🌙 tiếng Việt")]
    [InlineData("")]
    public void Values_round_trip_exactly(string value)
    {
        var file = Open();

        Assert.True(file.SaveSection("Database", Map(("Password", value))).IsSuccess);

        Assert.Equal(value, Reopen().Values["Database:Password"]);
    }

    [Fact]
    public void Values_are_written_as_cdata_and_split_around_the_terminator()
    {
        Open().SaveSection("Database", Map(("Password", "ab]]>cd"), ("Server", "x<y")));

        var raw = File.ReadAllText(ConfigPath);
        Assert.Contains("<Password><![CDATA[ab]]]]><![CDATA[>cd]]></Password>", raw);
        Assert.Contains("<Server><![CDATA[x<y]]></Server>", raw);
        Assert.Contains("<ContentFactory>", raw);
    }

    [Fact]
    public void Missing_key_is_absent_while_empty_value_is_present()
    {
        Open().SaveSection("Database", Map(("Password", "")));

        var values = Reopen().Values;
        Assert.True(values.ContainsKey("Database:Password"));
        Assert.False(values.ContainsKey("Database:Server"));
    }

    [Theory]
    [InlineData("a\0b")]
    [InlineData("bell\u0007")]
    public void Characters_xml_cannot_hold_are_rejected_and_the_file_is_untouched(string value)
    {
        var file = Open();
        file.SaveSection("Database", Map(("Server", "giữ nguyên")));
        var before = File.ReadAllText(ConfigPath);

        var result = file.SaveSection("Database", Map(("Server", "ok"), ("Password", value)));

        Assert.True(result.IsFailure);
        Assert.Equal("Settings.InvalidCharacters", result.Error.Code);
        Assert.Contains("Database:Password", result.Error.Message);
        Assert.Equal(before, File.ReadAllText(ConfigPath));
        Assert.Equal("giữ nguyên", file.Values["Database:Server"]);
    }

    // Built at run time: a lone surrogate in an attribute argument is replaced by U+FFFD at compile time.
    [Fact]
    public void Lone_surrogate_is_rejected()
    {
        var result = Open().SaveSection("Database", Map(("Password", "lone" + (char)0xD800 + "x")));

        Assert.Equal("Settings.InvalidCharacters", result.Error.Code);
        Assert.False(File.Exists(ConfigPath));
    }

    [Fact]
    public void Saving_a_section_keeps_other_sections_and_unlisted_keys()
    {
        var file = Open();
        file.SaveSection("Gemini", Map(("ApiKey", "k")));
        file.SaveSection("Database", Map(("Server", "a"), ("Extra", "giữ")));

        file.SaveSection("Database", Map(("Server", "b")));

        var values = Reopen().Values;
        Assert.Equal("k", values["Gemini:ApiKey"]);
        Assert.Equal("b", values["Database:Server"]);
        Assert.Equal("giữ", values["Database:Extra"]);
    }

    [Theory]
    [InlineData("<ContentFactory><Database><Server>old1</Server><Server>old2</Server></Database></ContentFactory>")]
    [InlineData("<ContentFactory><Database><Server>old1</Server></Database><Database><Server>old2</Server><Port>1</Port></Database></ContentFactory>")]
    [InlineData("<ContentFactory><Database><Server>old1</Server><server>old2</server></Database></ContentFactory>")]
    public void Save_wins_over_duplicate_hand_edited_elements(string content)
    {
        File.WriteAllText(ConfigPath, content);
        var file = Open();

        file.SaveSection("Database", Map(("Server", "new")));

        Assert.Equal("new", file.Values["Database:Server"]);
        Assert.Equal("new", Reopen().Values["Database:Server"]);
    }

    [Fact]
    public void File_locked_at_startup_is_not_overwritten_with_partial_settings()
    {
        Open().SaveSection("Gemini", Map(("ApiKey", "k")));
        XmlSettingsFile file;
        using (new FileStream(ConfigPath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            file = Open();
            Assert.NotNull(file.LoadError);

            var whileLocked = file.SaveSection("Database", Map(("Server", "h")));

            Assert.True(whileLocked.IsFailure);
        }

        Assert.True(file.SaveSection("Database", Map(("Server", "h"))).IsSuccess);

        var values = Reopen().Values;
        Assert.Equal("k", values["Gemini:ApiKey"]);
        Assert.Equal("h", values["Database:Server"]);
        Assert.False(File.Exists(ConfigPath + ".bak"));
    }

    [Fact]
    public void Missing_file_loads_empty_without_error()
    {
        var file = Open();

        Assert.Empty(file.Values);
        Assert.Null(file.LoadError);
    }

    [Fact]
    public void Broken_file_loads_empty_with_error_and_first_save_keeps_a_backup()
    {
        File.WriteAllText(ConfigPath, "<ContentFactory><Database>");
        var file = Open();

        Assert.Empty(file.Values);
        Assert.NotNull(file.LoadError);

        Assert.True(file.SaveSection("Database", Map(("Server", "h"))).IsSuccess);

        Assert.Equal("<ContentFactory><Database>", File.ReadAllText(ConfigPath + ".bak"));
        Assert.Equal("h", Reopen().Values["Database:Server"]);
        Assert.Null(file.LoadError);
    }

    [Fact]
    public void Hand_edited_plain_text_and_indented_cdata_are_read()
    {
        File.WriteAllText(ConfigPath, """
            <ContentFactory>
              <Database>
                <Port>3307</Port>
                <Server>
                  <![CDATA[db.local]]>
                </Server>
              </Database>
            </ContentFactory>
            """);

        var values = Open().Values;

        Assert.Equal("3307", values["Database:Port"]);
        Assert.Equal("db.local", values["Database:Server"]);
    }

    [Fact]
    public void Save_leaves_no_temporary_file()
    {
        Open().SaveSection("Database", Map(("Server", "h")));

        Assert.Equal(["config.xml"], Directory.GetFiles(_dir).Select(Path.GetFileName));
    }

    [Fact]
    public void Windows_line_endings_read_back_as_newlines()
    {
        Open().SaveSection("Notes", Map(("Text", "a\r\nb")));

        Assert.Equal("a\nb", Reopen().Values["Notes:Text"]);
    }

    [Fact]
    public void Changed_is_raised_after_a_successful_save_only()
    {
        var file = Open();
        var raised = 0;
        file.Changed += () => raised++;

        file.SaveSection("Database", Map(("Server", "\0")));
        file.SaveSection("Database", Map(("Server", "h")));

        Assert.Equal(1, raised);
        Assert.Equal("h", file.Values["Database:Server"]);
    }

    private XmlSettingsFile Open()
    {
        var file = new XmlSettingsFile(ConfigPath);
        file.Load();
        return file;
    }

    private XmlSettingsFile Reopen() => Open();

    private static Dictionary<string, string> Map(params (string Key, string Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value);
}
