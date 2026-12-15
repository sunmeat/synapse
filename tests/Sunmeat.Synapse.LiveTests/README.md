# Live provider smoke harness

This project is intentionally outside the default solution test legs. It makes **one** inference request for an explicitly named provider/model after checking `SYNAPSE_LIVE_TESTS_AUTHORIZED=1`. It is a manual workflow tool, not proof of comprehensive provider compatibility.

Inputs: `SYNAPSE_LIVE_PROVIDER` (openai, anthropic, google, xai, ollama, openai-compatible), `SYNAPSE_LIVE_MODEL`, optional `SYNAPSE_LIVE_ENDPOINT`, optional `SYNAPSE_LIVE_COST_CAP_USD` (local reservation, 0 < cap <= 1, default 0.01), provider credential env names documented in `.env.example`/workflow. The local USD budget reserves the cap and charges it conservatively when provider pricing is not supplied by this harness. That is an admission control, not a provider invoice guarantee; actual account pricing, quota, taxes and data terms apply.

No live call was executed during the repository review. The manual workflow is disabled unless the repository/environment is explicitly configured with a protected environment, secrets and `vars.SYNAPSE_LIVE_TESTS_ENABLED == 'true'`, and the dispatcher selects `confirm_spend=yes`. Never make live workflows run on pull_request/push or from untrusted forks.
