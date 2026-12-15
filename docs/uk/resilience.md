# Стійкість, повтори й дедлайни

Вбудовані адаптери вимикають повтори SDK (OpenAI `ClientRetryPolicy(0)`, Anthropic `MaxRetries=0`, Google `Attempts=1`, Ollama без циклу). Надані клієнти/шлюзи можуть повторювати всередині; Synapse не рахує й не запобігає цьому. Вимкніть або задокументуйте їх, якщо важливі кількість спроб/вартість.

Opt-in retry — на маршрут (`TransientRetries`, 0–2), fallback обмежений `MaxAttempts` (усього спроб). Backoff: 200 мс експоненційно до 2 с, jitter 20%, `Retry-After` з обмеженням max delay. `Retry(baseDelay,maxDelay,jitter)`; нульові значення для детермінованих тестів із `TimeProvider`. Прихованого sleep після успіху немає. Повторюються лише транзитні категорії з [fallback](fallback.md).

Загальний `Timeout` (типово 90 с) спільний для черги, спроб, backoff, tool-раундів, repair; не скидається. `AttemptTimeout` обмежує один виклик. Скасування викликачем — стандартний `OperationCanceledException`; тайм-аут — `SynapseException(Timeout)`. Потік після видимого виводу дає `PartialStream`. Sync-over-async немає. HttpClient/SDK повторно використовуються на реєстрацію; надані клієнти не звільняються без явної передачі володіння. Dispose звільняє власні ресурси один раз. Завершіть активні операції перед dispose; dispose не є бар’єром скасування.
