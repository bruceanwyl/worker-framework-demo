# Worker Framework Showcase

**Reliable configurable background workers, with a deterministic state machine and recoverable file workflows.**

A modern .NET 10 reconstruction of Bruce Anwyl's historical C# worker and finite-state-machine architecture, collaboratively developed with AI assistance under his direction. Everything here is independently implemented and uses entirely synthetic inventory files. The former commercial application, its binaries, configuration and data are not included.

This repository is a source snapshot for portfolio evaluation. It contains no private development history, original commercial implementation, credentials or operational data. No open-source license is granted; GitHub's public repository functionality permits viewing and forking.

## Reviewer quick start

**What this showcases:** separating orchestration and business logic, deterministic asynchronous state transitions, reliable local file processing, precise failure boundaries, and observable recovery.

- [Operations dashboard snapshot](docs/demo-snapshot.html) — download and open the actual generated HTML to see both workers, their configuration, job histories and state transitions. The dashboard explains the architecture and each test scenario above the live counters.
- [Design decisions](docs/design.md) — why channels replace the old thread/monitor implementation, how the plugin architecture works, and exactly where the commit boundary is.
- [Verification results](docs/verification.md) — 28 automated tests (10 independent state-machine tests and 18 worker tests), including 2,000 concurrent events; the ten-file integration run and restart evidence.
- [Independent state machine examples](examples/StateMachineExamples/README.md) — turnstile and simulated connection watchdog, runnable without the worker host.
- [State machine](src/FiniteStateMachine/StateMachine.cs), [worker host](src/WorkerFramework/Hosting/WorkerService.cs), [durable job store](src/WorkerFramework/JobStore/JobStore.cs), [application registration](src/WorkerDemo/Program.cs) — four useful code entry points.

## The problem

A generic host needs to run different worker implementations selected from configuration, without tying their business logic to a manually managed thread. An input file must be claimed safely, transformed, published once per content key, retried after a transient failure and quarantined after a permanent failure. Restarting the host must not lose an accepted file or publish duplicate output.

## Architecture

```mermaid
flowchart LR
  CFG[JSON worker definitions] --> HOST[.NET Generic Host]
  HOST --> W1[Inventory worker]
  HOST --> W2[Analytics worker]
  W1 --> PIPE[Reusable file pipeline]
  W2 --> PIPE
  PIPE --> FSM[Ordered channel state machine]
  PIPE --> CLAIM[Atomic claim + job journal]
  CLAIM --> PLUG[Registered IFileWorker plugin]
  PLUG --> OUT[Content-addressed JSON]
  CLAIM --> ARC[Archive / quarantine]
  FSM --> DASH[Local HTML monitor]
  CLAIM --> DASH
```

- **FiniteStateMachine** — a standalone, dependency-free .NET library for named state transitions, one logical event consumer, ordered receipts, entry actions and cancellation. Both independent examples and the worker library depend on this exact assembly.
- **WorkerFramework** — reusable library: file lifecycle, durable manifests, retry policy and hosted worker supervision; consumes FiniteStateMachine.
- **WorkerDemo** — .NET Generic Host, two separately registered transformer implementations using one contract, synthetic fault injection and the local operations dashboard.
- **StateMachineExamples** — turnstile and simulated connection watchdog, referencing only the core state machine.
- **FiniteStateMachine.Tests** — ten xUnit tests of concurrent dispatch, observer failure, cancellation, entry actions and the standalone examples.
- **WorkerFramework.Tests** — eighteen xUnit tests of recovery at two crash boundaries, idempotency, retries and CSV validation.

The compile-time dependencies demonstrate that the examples are independent of the worker host:

```mermaid
flowchart LR
  DEMO[WorkerDemo] --> WORKER[WorkerFramework]
  WORKER --> CORE[FiniteStateMachine]
  EXAMPLES[StateMachineExamples] --> CORE
```

The dashboard reads both the committed transition history and persistent job manifests; it does not control the workers. The report is written atomically to the mounted data directory so viewing it cannot affect the processing pipeline.

## The five cases in the demo

The same five cases run independently through the inventory and analytics workers:

| Input | Expected result per worker | What to inspect |
| --- | --- | --- |
| Ordinary CSV | Completed, one published output | Journal and content-addressed output |
| Byte-identical CSV | Duplicate, zero transform attempts | Duplicate history and shared content digest |
| `retry-*.csv` | Completed on attempt 3 | Persisted retry events and successful publication |
| `invalid-*.csv` | Quarantined on attempt 1 | Validation failure without unnecessary retries |
| `fail-*.csv` | Quarantined on attempt 3 | Capped retry history |

The expected initial ten-file result is **4 outputs, 2 duplicates, 4 quarantines**. The separate restart test stops the host while retry jobs are pending, then starts it again without reseeding. The pending manifests survive and already committed outputs are not republished. All visible counters and journal entries are derived from actual records.

## Run the demo

Docker with Compose is sufficient; no .NET installation, database, network listener or other host services are needed. Run from the repository root:

```sh
mkdir -p .data
export WORKER_UID=$(id -u)
export WORKER_GID=$(id -g)
docker compose build
docker compose run --rm worker --DataRoot=/data --seed-only
docker compose up -d
```

Open **`.data/dashboard.html`** in a normal desktop browser. This is a real snapshot of the running process, regenerated every second. Use Refresh or enable auto-refresh. Expand a job to see its persisted events; auto-refresh pauses while details are expanded.

On macOS: `open .data/dashboard.html`. On Linux, open the HTML file with your browser. Windows users can open the file in Explorer; the UID/GID defaults may be adapted to their Docker filesystem mapping.

On a fresh data root, the two workers process five synthetic files each: an ordinary file, its byte-identical duplicate, a recoverable transient failure, invalid CSV, and an exhausted retry. Within approximately 20 seconds the ordinary demonstration produces **four published JSON outputs, two duplicates and four quarantined inputs**. Retries are 3s/6s or 5s/10s; no external service is contacted. The names of duplicate and original winners depend on claim order.

```sh
docker compose logs -f worker       # actual worker activity
docker compose restart worker       # preserve the entire persisted data directory
docker compose stop worker          # graceful cancellation, no data deleted
```

Drop your own fictional CSV into `.data/inventory/inbox` or `.data/analytics/inbox`. Write with a temporary extension first, then rename to .csv once complete. The two example workers accept `Sku,Quantity,UnitPrice` with quoted CSV support. The first emits normalized item records, the second aggregate totals. See [configuration](src/WorkerDemo/appsettings.json).

## Tests

```sh
mkdir -p .nuget
docker run --rm -u "$(id -u):$(id -g)" \
  -e DOTNET_CLI_HOME=/tmp/dotnet -e HOME=/tmp \
  -e NUGET_PACKAGES=/src/.nuget/packages \
  -v "$PWD:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 \
  dotnet test WorkerShowcase.sln
```

For the exact initial ten-file demo after all jobs finish, optionally run `python3 tools/verify_demo.py` (read-only).

The first test restore downloads the standard test packages from NuGet. No project dependencies are installed directly on the host. [Verification results](docs/verification.md) explain precisely what the tests and the end-to-end restart established.

## Engineering guarantees and boundaries

* A state machine never owns a dedicated thread. The channel has one reader; all transitions are serialized. Invalid/cancelled events do not strand the queue. An observer failure is reported after the transition commits, rather than blocking future events.
* A worker holds an exclusive local work-folder lease. Atomic same-filesystem rename claims inputs, job manifests are replaced atomically, retry state is persisted, and outputs are content-addressed. A crash **after publication** does not re-run the transformer. A crash **before publication** may re-run a deterministic transformation. Exactly-once external side effects, distributed locks and power-loss guarantees are deliberately not claimed.
* All five worker folders must be disjoint, within one trusted local root, on the same filesystem. A producer must finish and rename input before it is visible to the configured mask. No public service, arbitrary uploaded executable or external customer integration is included.
* Configuration selects a trusted implementation registered in code. Adding an implementation only requires implementing `IFileWorker` and registering its factory; file handling, scheduling and state monitoring stay in the framework.
* The [design decisions](docs/design.md) record the migration from the historical threading approach and the trade-offs of a small standalone tool.

This is a portfolio demonstration and not a production release.
