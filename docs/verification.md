# Verification

Verified on Apple Silicon in Docker on 31 December 2026 using Microsoft's SDK `10.0.405`. The source is .NET 10. All inputs and outputs are fictional; no commercial repository, original binaries, network service, API, credentials or client data was used.

## Automated tests

`dotnet test WorkerShowcase.sln` in the SDK container restored the xUnit test packages, built the projects and executed the tests. The initial build passed 25/25. After separating the state-machine assembly and adding the examples, the final offline re-run (`--no-restore`) passed **28/28 tests, 0 failed or skipped** (10 independently exercising the state machine and examples, 18 exercising the worker framework), including 2,000 concurrently submitted events with unique ordered receipts; invalid events; post-commit entry/observer failures and reentrant enqueue; cancellation and graceful channel disposal; file-mask and directory validation; interrupted claim and interrupted publication recovery; duplicate content after restart; persisted retry eligibility and exhaustion; cancellation recovery; output corruption protection; quoted, invalid and aggregate CSV. Tests use temporary isolated folders. Both actual console examples were run in the offline SDK container: the turnstile rejected a locked push and returned to Locked after coin/push; the watchdog emitted four ordered heartbeat receipts, processed a simulated timeout and returned to Online after retry. The independently runnable examples and trace are in the [example guide](../examples/StateMachineExamples/README.md).

## End-to-end restart

The two workers were started by actual .NET Generic Host using both the SDK and a separately built Release-mode runtime image. Four pending retry manifests were observed at attempt 1, then the service was stopped and restarted without seeding again. The same jobs persisted; both recoverable failures succeeded on attempt 3, both persistent failures reached the attempt limit, and two invalid CSVs were quarantined on attempt 1. Both initial byte-identical duplicates had zero transform attempts. The original completed outputs were not republished.

| Worker | Completed outputs | Duplicate claims | Quarantined claims |
| --- | ---: | ---: | ---: |
| Inventory | 2 | 1 | 2 |
| Analytics | 2 | 1 | 2 |
| Total | 4 | 2 | 4 |

A separate read-only verifier (`python3 tools/verify_demo.py`) checks all original file digests against the durable manifests, output envelope digest and publisher identity, terminal state, retry attempts, case-specific history and the dashboard counters. It succeeded with both worker instances, four JSON outputs, two duplicate claims and four quarantined files. The final Compose image was rebuilt and replayed with fresh demo fixtures; the recorded report is [demo-snapshot.html](demo-snapshot.html). Download or open it locally as HTML; it is generated from the real running demo rather than a fabricated mockup.

## Boundary and limitations

The container runs as the workstation user mapping, `network_mode: none`, without published ports. The report is a self-contained local file. The updated release image was rebuilt and restarted with existing data intact, all tests passed, and the HTML verifier checked the new narrative markers and actual counters. The runtime image was subsequently rebuilt with the independent FiniteStateMachine assembly, restart preserved the original data, and a new isolated ten-file run again produced the expected outcomes. Its snapshot records actual worker transitions. The HTML contents and counters were checked programmatically; automated browser visual inspection of the final layout and mobile-device rendering remain unverified. There is no public deployment, package release, Windows-service installation, real mail, external API, database, production concurrency certification or distributed crash guarantee.

The restart exercise uses graceful process stop; the separate tests simulate a process interruption after claim-before-manifest and publication-before-archive. A crash before publication may repeat pure computation, while the same committed output is not published twice. The implementation assumes a trusted local filesystem and one exclusive worker owner; the in-memory state transition channel is deliberately unbounded for this local single-poller showcase, not a general high-volume public ingress queue.
