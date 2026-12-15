# Шаблони запитів

`PromptTemplate` — літеральна версійна підстановка, не виконуваний рушій. `Parse` перевіряє метадані, дужки, ідентифікатори змінних і розмір. `Render` суворий до відсутніх/зайвих змінних, обмежує вивід і ніколи не виконує вирази, reflection, файли, змінні середовища, C#/JS чи remote include.

```csharp
var template = PromptTemplate.Parse("Explain {{topic}} for {{audience}}.", "explain", "1.0", "en");
var prompt = template.Render(new Dictionary<string, string>
{
    ["topic"] = "CQRS",
    ["audience"] = "junior .NET developers"
});
```

Заповнювачі `{{name}}`, де name відповідає `[A-Za-z_][A-Za-z0-9_]*`. Літеральні подвійні дужки екрануються `{{{{` і `}}}}`. Значення вставляються дослівно один раз і не re-parse-яться. Відсутня/зайва змінна, некоректний/незакритий placeholder, порожній шаблон або завеликий вхід/вивід → `ArgumentException`. Метадані: name, version, language; діагностика не має містити чутливі значення. Прихованого system prompt немає; `PromptOnly` structured — задокументований виняток зі схемою.

Екранування не вирішує prompt injection. Інтерпольований user/retrieved вміст — недовірений; зберігайте рольовий поділ і авторизацію. Віддалених реєстрів і prompt fetch немає; версійні шаблони зберігає застосунок.
