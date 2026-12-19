using ContentFactory.Crawler.Domain;

namespace ContentFactory.Crawler.Tests;

public sealed class RobotsRulesTests
{
    private const string Bot = "ContentFactoryBot";

    private static bool Allowed(string robots, string path) =>
        RobotsRules.Parse(robots, Bot).IsAllowed(new Uri("https://a.com" + path));

    [Fact]
    public void Robots_uses_named_group_before_star()
    {
        const string robots = "User-agent: *\nDisallow: /\n\nUser-agent: ContentFactoryBot\nDisallow: /x\n";

        Assert.False(Allowed(robots, "/x/1"));
        Assert.True(Allowed(robots, "/y"));
    }

    [Fact]
    public void Robots_falls_back_to_star_group()
    {
        const string robots = "User-agent: Googlebot\nDisallow: /\n\nUser-agent: *\nDisallow: /private\n";

        Assert.False(Allowed(robots, "/private/a"));
        Assert.True(Allowed(robots, "/public"));
    }

    [Fact]
    public void Robots_group_can_list_several_agents()
    {
        const string robots = "User-agent: Googlebot\nUser-agent: contentfactorybot\nDisallow: /a\n";

        Assert.False(Allowed(robots, "/a"));
    }

    [Fact]
    public void Robots_longest_match_wins_and_allow_wins_ties()
    {
        const string robots = "User-agent: *\nDisallow: /a\nAllow: /a/b\nDisallow: /t\nAllow: /t\n";

        Assert.False(Allowed(robots, "/a/c"));
        Assert.True(Allowed(robots, "/a/b/c"));
        Assert.True(Allowed(robots, "/t"));
    }

    [Fact]
    public void Robots_supports_wildcard_and_end_anchor()
    {
        const string robots = "User-agent: *\nDisallow: /*.pdf$\nDisallow: /*?sort=\n";

        Assert.False(Allowed(robots, "/f.pdf"));
        Assert.True(Allowed(robots, "/f.pdf?x=1"));
        Assert.False(Allowed(robots, "/list?sort=asc"));
    }

    [Fact]
    public void Robots_ignores_comments_and_empty_disallow()
    {
        const string robots = "# hi\nUser-agent: * # all\nDisallow: # nothing\n";

        Assert.True(Allowed(robots, "/anything"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>not robots</html>")]
    public void Robots_empty_or_garbage_allows_everything(string robots)
    {
        Assert.True(Allowed(robots, "/x"));
        Assert.True(RobotsRules.AllowAll.IsAllowed(new Uri("https://a.com/x")));
    }
}
