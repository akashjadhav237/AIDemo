using System.Text.RegularExpressions;

namespace AIApp.Business.AI.Routing;

public sealed partial class ModelRouter
{
    private static readonly string[] CodingKeywords =
    [
        "c#", "csharp", ".net", "asp.net",
        "blazor", "programming", "code",
        "debug", "refactor", "exception",
        "class", "method", "linq",
        "sql", "query", "database",
        "api", "unit test", "architecture",
        "system design"
    ];

    private static readonly string[] MiniKeywords =
    [
        "classify",
        "classification",
        "extract",
        "extraction",
        "categorize",
        "detect intent",
        "convert to json",
        "identify sentiment"
    ];

    [GeneratedRegex(@"\bclass\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClassKeyword();

    public static string SelectModel(string input)
    {
        if (ContainsAny(input, CodingKeywords))
            return "gpt-coder";

        return ContainsAny(input, MiniKeywords) ? "gpt-mini" : "gpt-general";
    }

    private static bool ContainsAny(
        string input,
        IEnumerable<string> keywords)
    {
        return keywords.Any(keyword =>
            keyword.Equals("class", StringComparison.OrdinalIgnoreCase)
                ? ClassKeyword().IsMatch(input)
                : input.Contains(
                    keyword,
                    StringComparison.OrdinalIgnoreCase));
    }
}