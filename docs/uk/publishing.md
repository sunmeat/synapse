# Публікація й реліз

**Не публікуйте 1.0.0 без окремого явного дозволу.** Це рев’ю створило лише локальні NuGet-пакети. Публікація NuGet, GitHub release, зміна версії, створення секретів, білінгу чи зовнішні provider-виклики не авторизовані. Версія — рівно 1.0.0.

Локальний workflow:

```powershell
dotnet restore Sunmeat.Synapse.sln
dotnet build Sunmeat.Synapse.sln -c Release --no-restore
dotnet test Sunmeat.Synapse.sln -c Release -f net11.0 --no-build
dotnet pack Sunmeat.Synapse.sln -c Release --no-build -o artifacts
python scripts/check-readme.py
python scripts/check-package.py artifacts
```

Package tests використовують ізольовані consumer-проєкти й NuGet cache; див. [чекліст](release-checklist.md). Перевірка: nuspec metadata/version, license, README/icon/notices, TFM assemblies/XML docs, symbols SourceLink, dependency groups і офлайн consumer. Вона не заявляє NuGet listing чи reserved prefix.

Перед авторизованою публікацією: перевірити diff і checklist; підтвердити NuGet ID ownership/2FA й policy; protected `publish` workflow ручним dispatch (не push/tag); OIDC/Trusted Publishing, якщо налаштовано; без довгоживучого API key у репо; `id-token: write` лише в захищеному publish job; artifacts із reviewed commit; environment approval; перевірити hashes і сторінки після. Якщо Trusted Publishing не налаштований, не вигадуйте token. `publish.yml` — ручний шаблон із protected environment і може потребувати account-side NuGet setup. Невдалу/очікувану публікацію позначте чесно. GitHub release — лише після перевірки й окремого дозволу.
