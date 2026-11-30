using System.Runtime.CompilerServices;

// The EditMode tests (Unity assembly "Vaultbreakers.Tests.EditMode"; Tests.DotNet builds it under the same name) drive
// internal hooks such as MatchController.DealDamage. Unity compiles Core and the tests as separate assemblies.
[assembly: InternalsVisibleTo("Vaultbreakers.Tests.EditMode")]
