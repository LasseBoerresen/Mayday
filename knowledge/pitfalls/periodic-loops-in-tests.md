# Pitfall

## Description

Constructing a `PeriodicallyBatchedJointDriver` in a test without configuring the mocked bus or disposing the driver.

## Why It Is Dangerous

The constructor starts a loop that runs every millisecond on a background thread. Any exception there calls `Environment.FailFast` and ends the whole test process, long after the test that started the loop has finished. Moq defaults (`null` for an unconfigured dictionary, `0` for a number) are values the real bus never returns. Both crash sources in the [test host crash](../root-causes/test-host-crash-from-scheduler-failfast.md) came from this, and the failing test the runner names is often a bystander.

## Warning Signs

"Test host process crashed", a stack through `PeriodicScheduler.CallActionWithErrorLogging`, a crash that depends on which other tests run, or a test class that passes alone and aborts the full run. A test class that builds a driver but does not implement `IDisposable`. A test that asserts real-clock timing, passes alone and misses its periods in the full run.

## Preferred Approach

Configure every bus read the loop and `Initialize` use (`Read` for several ids and for one id), report a plausible position such as `StepAngle.StepCenter`, and dispose the driver when the test ends. Pass `RecordingFatalErrorHandler` wherever a scheduler is built, so a loop error is an assertion failure, not a lost run; physical tests keep `FailFastFatalErrorHandler`. Prefer `EchoJointDriver` or a fake `TimeProvider` where they fit; a fake clock does not step the scheduler by itself ([finding](../findings/periodic-scheduler-not-steppable-under-fake-time.md)), so a test of the real loop waits on the real clock and asserts "eventually". A test that asserts timing on the real clock goes in a collection that runs it without other tests in parallel, defined in its own test assembly: `RealClockCollection` in RobotDomainTests, `WallClockCollection` in MaydayTests. Parallel load stalled the 20 ms cadence test by up to 10 ms, and pushed an echo robot's 1 s stop past its bound one run in six ([root cause](../root-causes/real-clock-test-stalled-by-parallel-tests.md)). After a change, run the whole `Test` project and check that it completes, not only the class you changed.

## Related Components

[RobotDomain/Motion](../../RobotDomain/Motion/README.md), [RobotDomain/Time](../../RobotDomain/Time/README.md), [Test](../../TestSupport/README.md)
