# Security policy

## Reporting a vulnerability

Report security concerns privately through [GitHub private vulnerability reporting](https://github.com/sunmeat/synapse/security/advisories/new). Do not open a public issue with exploit details, real credentials, private prompts, tool arguments or another person's data. Include a sanitized description, affected package/version, impact and a minimal reproduction if possible. No response-time SLA is promised. This project does not publish an email address or a paid security support tier.

## Security model and boundaries

- Sunmeat.Synapse is a client-side orchestration library. Provider APIs, local servers, credentials, data handling and bills remain the application's responsibility. No GDPR, HIPAA, SOC 2 or equivalent compliance is claimed.
- Endpoints are validated by provider helpers: HTTPS is required except for explicitly configured loopback HTTP. A caller-supplied `HttpClient` owns its proxy, TLS, redirect and header policy; do not reuse a credential-bearing client for an untrusted host.
- API keys are accepted separately from descriptors, are not serialized into `ModelDescriptor` values, and are not logged by Synapse. Error messages are normalized and deliberately omit raw provider bodies, prompts and tool arguments. `InnerException` can still hold a third-party exception object; do not log it without reviewing your own provider-library configuration.
- `DataPolicy.LocalOnly` filters routes before admission and never falls back to another destination. Locality is based on the explicitly configured endpoint, not a provider name. LAN and cloud endpoints are classified remote unless the application constructs its own trusted local descriptor.
- Tools receive untrusted model arguments. Automatic execution is off by default, requires an approval callback and an explicit allowlist, validates arguments against the function JSON Schema, rejects duplicate call IDs, bounds rounds/calls/result bytes, and never retries or falls back after a local tool action. Validation and approvals reduce risk; application authorization remains mandatory. Never expose file-system, shell, SQL or network tools without a policy that is appropriate for your threat model.
- Budgets are local, in-memory USD admission controls. They do not guarantee a provider invoice cap. Provider-reported usage can exceed a reservation and cancellation can occur after the provider started work. Strict mode rejects unknown prices or bounds; the conservative charge keeps unknown usage from becoming zero.
- The exact-response cache is opt-in, bounded, expiring, and explicitly partitioned by an application-supplied tenant value. Do not cache secrets or regulated data without your own review. The cache key includes model configuration and request shape but the library does not scan prompt content for sensitivity.
- Retrieval, hosted tools, remote plugin loading, browser scraping, consumer-session reuse and automatic model downloads are not implemented. Do not add them by extracting cookies or bypassing quotas.

## Supported versions

Security fixes target the current source line and version 1.0.0 once published. There is no released-version support commitment until a package is actually published. Dependency audits and limiting known advisories are documented in the release checklist and CI workflow.
