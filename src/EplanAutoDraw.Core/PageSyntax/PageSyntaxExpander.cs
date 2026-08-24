using System.Text.RegularExpressions;
using EplanAutoDraw.Core.Models;

namespace EplanAutoDraw.Core.PageSyntax;

public static partial class PageSyntaxExpander
{
    public static IReadOnlyList<PageKey> Expand(PageKey raw)
    {
        var highLevels = ExpandPart(raw.HighLevelCode);
        var locations = ExpandPart(raw.LocationCode);
        var pageNames = ExpandPart(raw.PageName);

        var result = new List<PageKey>();
        foreach (var high in highLevels)
        {
            foreach (var location in locations)
            {
                foreach (var page in pageNames)
                {
                    result.Add(raw with
                    {
                        HighLevelCode = high,
                        LocationCode = location,
                        PageName = page
                    });
                }
            }
        }

        return result;
    }

    public static IReadOnlyList<PageGroup> ExpandGroups(IEnumerable<PageGroup> groups)
    {
        var result = new List<PageGroup>();
        foreach (var group in groups)
        {
            foreach (var page in Expand(group.Page))
            {
                var expanded = new PageGroup { Page = page };
                expanded.Slots.AddRange(group.Slots);
                result.Add(expanded);
            }
        }

        return result;
    }

    private static List<string> ExpandPart(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new List<string> { "" };
        }

        var result = new List<string>();
        foreach (var token in value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var match = RangeRegex().Match(token);
            if (match.Success
                && match.Groups["prefix"].Value == match.Groups["endPrefix"].Value
                && int.TryParse(match.Groups["start"].Value, out var start)
                && int.TryParse(match.Groups["end"].Value, out var end)
                && end > start)
            {
                var prefix = match.Groups["prefix"].Value;
                var digits = match.Groups["start"].Value.Length;
                for (var i = start; i <= end; i++)
                {
                    result.Add(prefix + i.ToString($"D{digits}"));
                }
            }
            else
            {
                result.Add(token);
            }
        }

        return result;
    }

    [GeneratedRegex(@"^(?<prefix>\D*)(?<start>\d+)-(?<endPrefix>\D*)(?<end>\d+)$")]
    private static partial Regex RangeRegex();
}
