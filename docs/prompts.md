# Prompt templates

`PromptTemplate` is a literal, versioned substitution helper, not an executable template engine. `Parse` validates metadata, braces, identifier-style placeholders, and template size. `Render` is strict about missing and unused variables, bounds output size, and never evaluates expressions, reflection, files, environment variables, C#/JavaScript or remote includes.

```csharp
var template = PromptTemplate.Parse("Explain {{topic}} for {{audience}}.", "explain", "1.0", "en");
var prompt = template.Render(new Dictionary<string, string>
{
    ["topic"] = "CQRS",
    ["audience"] = "junior .NET developers"
});
```

Named placeholders use `{{name}}` where name matches `[A-Za-z_][A-Za-z0-9_]*`. Escape literal doubled braces as `{{{{` and `}}}}`. Interpolated values are inserted verbatim once and never re-parsed. Missing variable, unused extra variable, malformed or unclosed placeholder, empty template and oversized input/output throw `ArgumentException`. Template metadata is name, version, optional language; diagnostics can record these and must not include sensitive variable values. There is no default hidden system prompt; `StructuredOutputMode.PromptOnly` is the documented explicit exception that adds a schema system instruction.

Prompt injection cannot be solved by escaping. Treat interpolated user/retrieved content as untrusted; keep role separation and application authorization. Templates do not fetch remote registries. Versioned templates should be stored locally by the application; no remote prompt fetch is implemented.
