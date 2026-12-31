# Architecture and design rationale

## State machine and worker lifecycle

The framework runs configurable background workers through .NET Generic Host. Configuration defines the trusted worker implementation, input and output folders, file mask, polling interval and retry policy. Worker implementations supply transformation logic; the framework owns file lifecycle, scheduling, cancellation and observable state.

The finite state machine is a standalone dependency-free .NET library. The worker framework and both independent examples reference the same assembly. See the [example guide](../examples/StateMachineExamples/README.md) for transition diagrams and executable traces.

A transition graph defines valid state/event pairs. Producers submit events asynchronously and receive an ordered transition receipt. A single-reader channel serialises transitions without dedicating a thread to the machine or relying on a separate queue-empty check and busy flag. This avoids missed wake-ups during the hand-off between producers and the consumer. Entry actions and observers run after commit; callback failures are reported without stranding subsequent events. Reentrant enqueue is supported, but a callback must not synchronously wait for its successor. The unbounded channel is appropriate for this local single-poller model; a public or high-throughput ingress requires bounded admission and an overload policy.

## Worker implementation contract
The worker registry maps a named configuration kind to a trusted object that implements IFileWorker. NormalizeInventoryWorker and SummarizeInventoryWorker are two concrete implementations of the same interface and are configured with distinct folders and schedules. Their transformations have no externally visible side effects; file I/O lifecycle is the framework's job.

## Transaction boundary
A claim is the input rename into a UUIDv7 work directory. The manifest is persisted after claiming; a crash in that very small interval is recovered by inspecting the source directory. A SHA-256 input digest yields a stable publication name scoped to a worker. The output envelope records the original publishing job ID. Temporary files are flushed then renamed without overwriting; after a successful commit, recovery checks the envelope and can distinguish an interrupted publisher from a different duplicate file. The bytes of identical submissions are a deduplication key by design, not their filename.

The job journal persists retry count and next-attempt time; transient errors use capped exponential delays, invalid input is immediately quarantined, exhausted transient errors are quarantined. An unexpected exception leaves the claim and is logged by the host; restart can recover. Graceful cancellation leaves uncompleted claims recoverable. Different workers cannot share directories, and an OS-level exclusive lease prevents concurrent worker ownership of the same local work directory.

A process crash before publication may replay pure deterministic computation. A process crash after publication reuses the committed output and does not invoke the transformer again. The publication guarantee does not extend to exactly-once effects for arbitrary remote calls. For distributed deployment, use a transactional persistent job store with explicit idempotency keys and a fencing or lease protocol; this local portfolio tool deliberately has no database, queue service, external network, UI backend or production deployment.

## Monitoring
Per-worker committed transitions are kept in a small in-memory bounded history and job journals survive process restart. An independent hosted reporter renders current snapshots and durable job histories atomically to one self-contained HTML file. It is a read-only local artifact, not a remotely exposed admin UI. All metrics are derived from stored job manifests and committed worker state. Auto-refresh is optional and pauses while a detailed history or the scenario guide is expanded. The explanatory architecture overview is static context, not a claim about current job counts; the metrics, worker cards, job histories and transition feed are derived from the running host. The five-case guide describes the deterministic seeded fixture and explains where to inspect each outcome. The captured report is a timestamped record of real synthetic execution.

## Test strategy
The independent state-machine test project forces the failure sequence and exercises many concurrent event producers, cancellation and disposal. Additional tests verify the turnstile entry actions and both timeout paths of the simulated connection watchdog. File pipeline tests use independent temporary paths and reproduce the interrupted rename and interrupted publication cases. Integration runs exercise the actual Generic Host with two concrete registrations and stop/restart while four retries remain pending. A synthetic fixture explicitly injects controlled transient or persistent failures, never a real external call.

## Security and configuration
All source data is synthetic. Configuration folders are validated to remain under the configured data root and cannot overlap. The tool assumes its local data root and operating system are trusted; it is not an untrusted multi-tenant file-upload service. No credentials, access keys, actual client implementation, native binaries or personal data belong in the repository.
