using System.Text.RegularExpressions;

namespace ContentFactory.Crawler.Domain;

/// <summary>
/// The Allow/Disallow rules of robots.txt for one user agent: its own group when the file names it, otherwise "*".
/// The longest matching rule wins; on a tie Allow wins. Supports the "*" wildcard and the "$" end anchor.
/// </summary>
public sealed class RobotsRules
{
    private readonly IReadOnlyList<Rule> _rules;

    private RobotsRules(IReadOnlyList<Rule> rules) => _rules = rules;

    public static RobotsRules AllowAll { get; } = new([]);

    public static RobotsRules Parse(string text, string userAgent)
    {
        var groups = new List<(List<string> Agents, List<Rule> Rules)>();
        (List<string> Agents, List<Rule> Rules)? current = null;
        var lastWasAgent = false;

        foreach (var rawLine in text.Split('\n'))
        {
            var line = rawLine.Split('#')[0].Trim();
            var colon = line.IndexOf(':');
            if (colon <= 0)
            {
                continue;
            }

            var field = line[..colon].Trim().ToLowerInvariant();
            var value = line[(colon + 1)..].Trim();
            if (field == "user-agent")
            {
                if (current is null || !lastWasAgent)
                {
                    current = ([], []);
                    groups.Add(current.Value);
                }

                current.Value.Agents.Add(value.ToLowerInvariant());
                lastWasAgent = true;
                continue;
            }

            lastWasAgent = false;
            if (current is not null && (field == "allow" || field == "disallow") && value.Length > 0)
            {
                current.Value.Rules.Add(new Rule(value, field == "allow"));
            }
        }

        var agent = userAgent.ToLowerInvariant();
        var group = groups.FirstOrDefault(g => g.Agents.Contains(agent));
        if (group.Agents is null)
        {
            group = groups.FirstOrDefault(g => g.Agents.Contains("*"));
        }

        return group.Rules is { Count: > 0 } rules ? new RobotsRules(rules) : AllowAll;
    }

    public bool IsAllowed(Uri url)
    {
        var target = url.PathAndQuery;
        var best = _rules.Where(r => r.Matches(target))
            .OrderByDescending(r => r.Pattern.Length)
            .ThenByDescending(r => r.Allow)
            .FirstOrDefault();
        return best?.Allow ?? true;
    }

    private sealed class Rule(string pattern, bool allow)
    {
        private readonly Regex _regex = new(
            "^" + Regex.Escape(pattern.TrimEnd('$')).Replace(@"\*", ".*", StringComparison.Ordinal) + (pattern.EndsWith('$') ? @"\z" : string.Empty),
            RegexOptions.CultureInvariant);

        public string Pattern { get; } = pattern;

        public bool Allow { get; } = allow;

        public bool Matches(string pathAndQuery) => _regex.IsMatch(pathAndQuery);
    }
}
