using System.Text.RegularExpressions;

namespace Sunmeat.Synapse;

/// <summary>A named, explicitly versioned template for literal token substitution.</summary>
public sealed partial record PromptTemplate(string Name, string Version, string Text)
{
    /// <summary>Replaces each {{name}} token once, without interpreting the supplied data.</summary>
    public string Render(IReadOnlyDictionary<string, string> variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        return Placeholder().Replace(Text, match => variables.TryGetValue(match.Groups[1].Value, out var value)
            ? value : throw new ArgumentException("A required prompt variable is missing.", nameof(variables)));
    }

    [GeneratedRegex(@"{{([A-Za-z_][A-Za-z0-9_]*)}}", RegexOptions.CultureInvariant)]
    private static partial Regex Placeholder();
}
