# Freight Policy Agent

[![ci](https://github.com/NLionel/freight-policy-agent/actions/workflows/ci.yml/badge.svg)](https://github.com/NLionel/freight-policy-agent/actions/workflows/ci.yml)

A customer-support AI for a (fictitious) LTL freight carrier, built with **.NET 10, Semantic Kernel, Azure OpenAI and Azure AI Search**.

- `POST /ask` answers policy questions with **retrieval-augmented generation (RAG)** and returns **citations** to the policy sections it used.
- `POST /chat` is a **tool-calling agent**: the model decides when to price a shipment, track it or search the policies, and combines the results.

It runs **without API keys** (Microsoft Entra ID + Azure RBAC), its infrastructure is code (Bicep), and the answers go through **guardrails**: citations are checked against what was actually retrieved, and the agent has a step limit. Every turn is **traced with OpenTelemetry**, with its tokens and estimated cost.

## Demo

A question that needs three tool calls and some date math:

```http
POST /chat
{ "message": "CF-1004 arrived with a crushed pallet. Until when can I file a claim, and what do I need to send?" }
```

```jsonc
// Response trimmed for readability
{
  "answer": "File the claim no later than 9 months after delivery — for PRO CF-1004 (delivered 2026-12-15) the deadline is 2027-09-15. Because the delivery receipt already notes visible damage, you've met the visible-damage requirement. To file, send: the PRO number, the original bill of lading, the signed delivery receipt, the commercial invoice showing the goods' value, photos of the damaged pallet, and the amount you are claiming with your calculation. ...",
  "answered": true,
  "citations": [
    { "id": "POL-005-filing-deadline", "section": "Filing deadline" },
    { "id": "POL-005-visible-and-concealed-damage", "section": "Visible and concealed damage" },
    { "id": "POL-005-required-documents", "section": "Required documents" }
  ],
  "toolCalls": [
    { "name": "track_shipment", "arguments": "proNumber=CF-1004" },
    { "name": "search_policies", "arguments": "query=claims filing deadline and required documentation crushed pallet delivery receipt ..." },
    { "name": "search_policies", "arguments": "query=claims required documentation photographs inspection report delivery receipt ..." }
  ]
}
```

More examples, including a prompt-injection attempt and an out-of-scope question, are in [`FreightPolicyAgent.Api.http`](src/FreightPolicyAgent.Api/FreightPolicyAgent.Api.http).

## Architecture

```mermaid
flowchart LR
    client[Client] -->|POST /ask| api[ASP.NET Core Minimal API]
    client -->|POST /chat| api

    api --> rag[PolicyQuestionAnswerer]
    api --> agent[FreightAgent - Semantic Kernel]

    agent -->|get_quote| rating[RateCalculator]
    agent -->|track_shipment| tms[(Shipments - sample TMS data)]
    agent -->|search_policies| retriever[Hybrid retriever]
    rag --> retriever

    retriever --> embed[Azure OpenAI - text-embedding-3-small]
    retriever --> search[(Azure AI Search - BM25 + HNSW vectors)]
    rag --> llm[Azure OpenAI - gpt-5-mini]
    agent --> llm

    ingest[Ingest CLI] -->|section chunks| embed
    ingest --> search
```

| Project | Responsibility |
|---|---|
| `FreightPolicyAgent.Core` | Domain and ports, no dependencies: rating engine, shipments, policy chunking, answer contracts |
| `FreightPolicyAgent.Infrastructure` | Semantic Kernel, Azure OpenAI, Azure AI Search, ingestion, RAG, agent, DI |
| `FreightPolicyAgent.Api` | Minimal API: `/ask`, `/chat`, `/health` |
| `FreightPolicyAgent.Ingest` | CLI that indexes the policies and runs ad-hoc hybrid searches |
| `FreightPolicyAgent.Tests` | xUnit tests with fakes: no network or credentials needed |
| `infra/` | Bicep and PowerShell scripts: deploy, smoke test, destroy |
| `data/` | Fictitious policies (Markdown) and TMS data (JSON) |

## Design decisions

**Retrieval**
- **Structure-based chunking.** One chunk per `##` section: sections are short and self-contained, so every citation points to something meaningful (`POL-005 / Filing deadline`). No fixed-size windows or overlap.
- **Contextual header.** The embedded text starts with the policy title and section name, so a question can match a section whose body uses other words.
- **Hybrid search.** Keyword search (BM25) catches exact terms such as `LIFTGATE_DELIVERY` or "class 77.5"; vector search catches paraphrases. Azure AI Search fuses both rankings with Reciprocal Rank Fusion.

**Generation**
- **Structured outputs.** The model must return `{ answer, answered, citations }`, enforced with a JSON schema generated from a .NET type. No free-text parsing.
- **Reasoning model settings.** gpt-5-mini takes no `temperature`; reasoning effort is set to `low`, which is enough for grounded answers and keeps latency and cost down.
- **The model orchestrates; code calculates.** Prices always come from a deterministic, unit-tested `RateCalculator`, never from the model.

**Agent**
- **Semantic Kernel plugin.** Three `[KernelFunction]` tools whose descriptions say *when* to use them, not only what they do.
- **One kernel per turn.** The kernel is cloned per request and gets its own plugin instance and filter, so no state leaks between requests.
- **Stateless API.** The client sends the conversation history, so any instance can serve any request.

**Security and governance**
- **Keyless.** Local development uses `az login`; in Azure the same code would use a managed identity. Visual Studio credentials are excluded from `DefaultAzureCredential`, so a work account signed in to another tenant cannot be picked up by mistake.
- **Least privilege.** Data-plane roles are assigned per resource (`Cognitive Services OpenAI User`, `Search Index Data Contributor`, `Search Service Contributor`). Subscription `Owner` grants none of them.
- **Citation guardrail.** Only excerpts that were actually retrieved in the request can be cited; anything else is dropped and logged.
- **Safe failures.** No retrieved excerpts means no model call. Invalid model output becomes a safe "not found" answer instead of an error.
- **Step limit.** An auto-function-invocation filter records every tool call (name, arguments, duration) and stops the agent after 6 model round trips.
- **Prompt-injection defenses.** Excerpts and questions are delimited and escaped, and the system prompt treats them as data.
- **Data tests.** Prices appear both in the rate table (quote tool) and in the policies (RAG). A test keeps both sources consistent, so the model is never grounded on contradicting facts.

**Observability and cost**
- **One trace per request.** OpenTelemetry traces, metrics and logs go out over OTLP. A turn has child spans for retrieval, embeddings, each model call and each tool.
- **Usage of the whole turn.** An agent turn makes several model requests. Semantic Kernel leaves the usage of each intermediate one in the chat history, so the turn adds them all up, plus the query embeddings. Turns that fail halfway still report what they spent.
- **Estimated cost.** `usage` and `estimatedCostUsd` are in every response and span. Prices are configuration (`Pricing` in `appsettings.json`), with their source and date. Cached input has its own price, and reasoning tokens are already part of the output. If a price is missing, the cost is `null`, never a partial amount.
- **No customer text in the telemetry.** Prompts, questions, answers, search queries and tool arguments are not exported. Semantic Kernel's sensitive switch stays off, but that was not enough: when a tool fails, it copies the exception message, which can quote an argument, to the log and to the span status. Both are redacted, and tests cover it.

## Telemetry

One `/chat` turn against Azure, in the Aspire dashboard. It took three model requests and two tools: 3,784 input tokens, 493 output tokens and about USD 0.0019. Looking only at the last request would have shown 1,620 input tokens, less than half.

![Trace of a /chat turn: model calls, tools, retrieval and embeddings, with the tokens and estimated cost of the whole turn](docs/images/trace-chat.png)

![Metrics of the app: estimated cost, turn duration and tokens](docs/images/metrics.png)

## What I learned from testing it

The question *"My pallet arrived crushed. What should I do?"* exposed a retrieval gap. BM25 weighs "pallet" heavily, so the top 5 results were packaging rules. The section the customer needs, which says to note visible damage on the delivery receipt, was not among them. Through `/ask` the model answered correctly from what it received, but that was not the most useful answer.

Through `/chat`, the agent **rewrote the query in policy vocabulary** ("concealed damage delivery receipt") and searched twice, which retrieved the right section. The retrieval problem was fixed with an agent technique, without changing the index. The next step is to measure it (see below) rather than tune by eye.

## Run it

**Prerequisites:** .NET SDK (see `global.json`), Azure CLI, an Azure subscription where you are Owner, and quota for `gpt-5-mini` and `text-embedding-3-small` (Global Standard).

```powershell
az login

# 1. Infrastructure: AI Services + 2 model deployments + AI Search (Free) + role assignments (~5 min)
#    AI Search Free capacity varies by region; -SearchLocation lets it live elsewhere.
./infra/deploy.ps1 -SearchLocation centralus
./infra/smoke-test.ps1          # wait ~5-10 min for role assignments first
./infra/set-user-secrets.ps1    # endpoints -> .NET user secrets

# 2. Index the policies, then try a search
dotnet run --project src/FreightPolicyAgent.Ingest
dotnet run --project src/FreightPolicyAgent.Ingest -- search "how long do I have to file a damage claim"

# 3. Optional: traces, metrics and logs on http://localhost:18888 (needs Docker)
./infra/dashboard.ps1

# 4. API on http://localhost:5080 (requests in FreightPolicyAgent.Api.http)
dotnet run --project src/FreightPolicyAgent.Api

# 5. Clean up: deletes and purges everything
./infra/destroy.ps1
```

`dotnet test` runs everywhere without Azure.

**Telemetry.** `launchSettings.json` points `OTEL_EXPORTER_OTLP_ENDPOINT` to the local dashboard. Without that variable nothing is exported. Any OTLP backend works by changing it. For Application Insights, Microsoft documents its own [OpenTelemetry distro](https://learn.microsoft.com/en-us/azure/azure-monitor/app/opentelemetry-enable?tabs=aspnetcore); this repo does not include or test it, and the redaction in `src/FreightPolicyAgent.Api/Telemetry` would have to be kept in front of that exporter.

**Cost.** Indexing the 8 policies (38 sections) used 2,935 embedding tokens. A `/ask` request uses about 600-800 input and 200-500 output tokens. At the prices in `appsettings.json` that is roughly USD 0.0006-0.0012 per `/ask`. AI Search Free has no hourly cost, and the models are billed per token.

## Limitations

- All data is fictitious and the tariff is simplified (see [`data/README.md`](data/README.md)).
- The API has no authentication; it is meant to run locally. A deployment would add Entra ID authentication or API Management in front.
- Costs are estimates at list prices, not the Azure bill.
- Azure retires gpt-5-mini 2025-08-07 on [July 13, 2027](https://learn.microsoft.com/en-us/azure/foundry/openai/concepts/model-retirement-schedule).
- AI Search Free has no semantic ranker.

## Next steps

- **Evaluation:** a golden set of questions with expected citations, to measure retrieval recall and answer quality before tuning anything (for example, the vector weight in hybrid search).
- **Deployment:** App Service with a managed identity, reusing the same role assignments.
