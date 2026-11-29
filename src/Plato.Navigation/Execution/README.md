# Execution

This folder holds the code for retaining compilations and execution backends between law requests. The namespace remains the project namespace; these folders separate responsibilities without introducing assembly boundaries.

Start with `WarmLawRunner.cs`, `WarmProgram.cs`. `ProgramText.cs` writes a compilation's elaborated bodies as text free of symbol identity, which is how a compilation that took body-only updates (`WarmLawRunner.IncrementalBodies`) is compared with one built whole. See the [project guide](../README.md) for usage, contracts and verification.
