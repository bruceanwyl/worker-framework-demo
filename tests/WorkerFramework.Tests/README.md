# Worker framework regression tests

Eighteen xUnit tests cover atomic claiming, duplicates, interrupted publication and claim recovery, durable retries, exhaustion, quarantine, cancellation, corrupt-output protection, masks and directory boundaries, and the synthetic CSV plugins. The independent state machine and example tests are in [FiniteStateMachine.Tests](../FiniteStateMachine.Tests). All test folders and data are synthetic.
