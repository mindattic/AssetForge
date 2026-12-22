using System.Globalization;
using System.Text.RegularExpressions;

namespace MindAttic.AssetForge.Library.Fetch;

/// <summary>A site's robots.txt as it applies to one user agent (RFC 9309): the longest matching rule decides, and
/// Allow wins a tie.</summary>
public sealed class RobotsTxt
{
    private readonly List<(bool Allow, string Path)> _rules = [];

    /// <summary>The pause the site asks for between requests, if any.</summary>
    public TimeSpan? CrawlDelay { get; private set; }

    /// <summary>Reads the groups for <paramref name="agent"/>, or the <c>*</c> groups when it is not named.</summary>
    public static RobotsTxt Parse(string text, string agent)
    {
        var named = new RobotsTxt();
        var everyone = new RobotsTxt();
        var isNamed = false;
        var targets = new List<RobotsTxt>();
        var inAgents = false;
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Split('#')[0];
            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon].Trim().ToLowerInvariant();
            var value = line[(colon + 1)..].Trim();
            if (key == "user-agent")
            {
                if (!inAgents) targets.Clear();
                inAgents = true;
                if (value == "*") targets.Add(everyone);
                else if (value.Equals(agent, StringComparison.OrdinalIgnoreCase))
                {
                    targets.Add(named);
                    isNamed = true;
                }
                continue;
            }
            if (key is not ("allow" or "disallow" or "crawl-delay")) continue;
            inAgents = false;
            foreach (var target in targets)
            {
                if (key == "crawl-delay")
                {
                    if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) && seconds is > 0 and < 3600)
                        target.CrawlDelay = TimeSpan.FromSeconds(seconds);
                }
                else if (value.Length > 0) target._rules.Add((key == "allow", value));
            }
        }
        return isNamed ? named : everyone;
    }

    /// <summary>Whether this path (with its query) may be requested.</summary>
    public bool Allows(string pathAndQuery) => _rules
        .Where(rule => Matches(rule.Path, pathAndQuery))
        .OrderByDescending(rule => rule.Path.Length).ThenByDescending(rule => rule.Allow)
        .Select(rule => (bool?)rule.Allow).FirstOrDefault() ?? true;

    private static bool Matches(string rule, string path)
    {
        var end = rule.EndsWith('$');
        var pattern = Regex.Escape(end ? rule[..^1] : rule).Replace("\\*", ".*");
        return Regex.IsMatch(path, "^" + pattern + (end ? "$" : ""), RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
    }
}
