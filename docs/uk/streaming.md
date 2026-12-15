# Потокове отримання

`StreamAsync` повертає `IAsyncEnumerable<SynapseStreamUpdate>` з `Alias`, `TextDelta`, сирим `Contents`, `FinishReason`, `IsFinal`, `Status`, часом і TTFT. Фінальне синтетичне оновлення має `IsFinal = true`, `Status`, агрегований `Usage` без delta. Оновлення постачальника зберігають Microsoft-вміст у `Contents`; подання IChatClient зберігає сирі `ChatResponseUpdate` й метадані.

```csharp
await foreach (var update in ai.StreamAsync("Write a short C# example."))
{
    if (update.TextDelta is { } text) Console.Write(text);
}
```

Операція планує один маршрут, бере один дозвіл конкурентності, резервує бюджет до запиту й тримає їх до завершення, скасування, dispose або виходу споживача. Потік перелічується ліниво один раз; необмеженої черги немає. Споживач, що зупинився раніше, має звільнити enumerator (`await foreach` робить це сам). Подальша робота постачальника після відключення поза контролем Synapse; нарахування можливе.

Повторів, fallback, cache replay чи repair для потоків немає. Помилка MoveNext після видимого тексту/виклику дає `PartialStream` з attempts; до видимого вмісту — типізований timeout/помилка. Finish `Length` дає `Incomplete`, content filter — `Blocked`, відсутній фінал — `Incomplete`. Usage лише з `UsageContent`. Порожній фінальний статус треба перевіряти. Фрагментація SSE/NDJSON, CRLF, Unicode, heartbeats, невідомі події, malformed payload, обрив і ліміти байтів перевірені фікстурами/лімітами; некоректні послідовності явно падають.
