# Нормалізація обліку токенів

`SynapseUsage`: nullable `InputTokens`, `OutputTokens`, `TotalTokens`, `CachedInputTokens`, `ReasoningTokens` і `UsageSource` (`Reported`, `Estimated`, `Cached`, `Unavailable`). Відсутні/від’ємні лічильники лишаються null; фіктивних нулів немає. `From(UsageDetails)` копіює лише наявні невід’ємні. `TotalTokens` не синтезується. Cached/reasoning не подвоюються: cached — підмножина input, враховується окремо при наявності cached rate; reasoning зазвичай уже в output.

`GenerateAsync` нормалізує usage кожної спроби. Auto tool раунди й structured repair агрегують `SynapseUsage.Sum`: якщо частина невідома, агрегат лишається null, а не занижує. Attempts зберігають latency/failure, але не повний usage кожної спроби; фінальний usage агрегований. Streaming читає лише `UsageContent`; відсутній фінал → `Unavailable`, резервація може бути списана консервативно. Embeddings використовують `GeneratedEmbeddings.Usage`; для вартості важливий вхід.

`UsageSource.Estimated` існує для майбутніх явних оцінювачів; 1.0.0 не подає евристику як reported. `Usage.GetSnapshot()` — стан бюджету (USD), не токени. Діагностичні лічильники рахують лише reported. Raw-деталі можуть бути в Microsoft `AdditionalProperties`; універсального breakdown немає. Невідомий usage не стає нульовою вартістю.
