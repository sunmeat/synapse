using System.Text;
using System.Text.RegularExpressions;

namespace Sunmeat.Synapse;

/// <summary>A versioned, literal-substitution prompt template with strict variable checking and no executable expressions.</summary>
public sealed record PromptTemplate(string Name, string Version, string Text, string? Language = null)
{
    private const int MaximumTemplateCharacters = 256 * 1024;
    private const int MaximumOutputCharacters = 1_000_000;
    private static readonly Regex PlaceholderPattern = new(@"\{\{([A-Za-z_][A-Za-z0-9_]*)\}\}",
        RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Parses a template and validates its metadata. Parse does not evaluate any variables.</summary>
    public static PromptTemplate Parse(string text, string name = "inline", string version = "1", string? language = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        if (name.Length > 128 || version.Length > 64 || language?.Length > 32)
        {
            throw new ArgumentException("Prompt template metadata is too long.");
        }

        if (text.Length is 0 or > MaximumTemplateCharacters)
        {
            throw new ArgumentException("Prompt template text is empty or exceeds the configured size limit.", nameof(text));
        }

        _ = ValidateBraces(text);
        return new PromptTemplate(name, version, text, language);
    }

    /// <summary>
    /// Replaces every {{name}} placeholder literally. Missing and unused variables are errors. Use doubled braces
    /// <c>{{{{</c> and <c>}}}}</c> for literal braces; interpolated values are never re-parsed.
    /// </summary>
    public string Render(IReadOnlyDictionary<string, string> variables)
    {
        ArgumentNullException.ThrowIfNull(variables);
        const string open = "\uE000";
        const string close = "\uE001";
        var protectedText = Text.Replace("{{{{", open, StringComparison.Ordinal).Replace("}}}}", close, StringComparison.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var match in PlaceholderPattern.Matches(protectedText).Cast<Match>())
        {
            names.Add(match.Groups[1].Value);
        }

        foreach (var name in names)
        {
            if (!variables.ContainsKey(name))
            {
                throw new ArgumentException("A required prompt variable is missing: " + name + ".", nameof(variables));
            }
        }

        foreach (var name in variables.Keys)
        {
            if (!names.Contains(name))
            {
                throw new ArgumentException("The supplied prompt variable is not used by the template: " + name + ".", nameof(variables));
            }
        }

        var output = new StringBuilder(protectedText.Length + 64);
        var position = 0;
        foreach (var match in PlaceholderPattern.Matches(protectedText).Cast<Match>())
        {
            output.Append(protectedText, position, match.Index - position);
            var value = variables[match.Groups[1].Value];
            ArgumentNullException.ThrowIfNull(value);
            output.Append(value);
            position = match.Index + match.Length;
        }

        output.Append(protectedText, position, protectedText.Length - position);
        var rendered = output.ToString().Replace(open, "{{", StringComparison.Ordinal).Replace(close, "}}", StringComparison.Ordinal);
        if (rendered.Length > MaximumOutputCharacters)
        {
            throw new ArgumentException("Rendered prompt exceeds the configured size limit.", nameof(variables));
        }

        return rendered;
    }

    private static bool ValidateBraces(string text)
    {
        int i = 0;
        while (i < text.Length)
        {
            if (i + 1 < text.Length && text[i] == '{' && text[i + 1] == '{')
            {
                if (i + 3 < text.Length && text[i + 2] == '{' && text[i + 3] == '{')
                {
                    i += 4;
                    continue;
                }

                var end = text.IndexOf("}}", i + 2, StringComparison.Ordinal);
                if (end < 0)
                {
                    throw new ArgumentException("A prompt placeholder has no closing braces.", nameof(text));
                }

                var name = text[(i + 2)..end];
                if (!PlaceholderPattern.IsMatch("{{" + name + "}}"))
                {
                    throw new ArgumentException("Prompt placeholders must be simple identifiers.", nameof(text));
                }

                i = end + 2;
                continue;
            }

            i++;
        }

        return true;
    }
}
