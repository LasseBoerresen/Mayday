# Pitfalls

Record recurring mistakes or hazards when there is evidence, not merely speculative risks. Each entry must have `# Pitfall`, `## Description`, `## Why It Is Dangerous`, `## Warning Signs`, `## Preferred Approach`, and `## Related Components`. Link related root causes or decisions where useful. Add entries to this list and update the [index](../INDEX.md).

## Entries

- [Physical runs are not ordinary tests](physical-runs.md)
- [Using measured angle as every interpolation baseline](interpolation-baseline.md)
- [Periodic loops in tests](periodic-loops-in-tests.md)
- [Q's `-` operator returns inverse(a)·b](q-minus-operator-direction.md)
- [Git location variables inherited from hooks](git-env-inherited-from-hooks.md)
- [Posture lookups that silently keep the current posture](posture-map-silent-fallback.md)
- [Native stderr under the Stop preference](native-stderr-under-stop-preference.md)
- [Tests that look for leftovers in the shared temp folder](leftovers-in-the-shared-temp-folder.md)
- [Stale saved leg regions after a code change without a `BuildVersion` bump](stale-saved-leg-regions.md)
