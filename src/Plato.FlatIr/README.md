# Plato.FlatIr

A low-level form of a Plato program, between the typed intermediate representation (TIR) and machine code. It has no
overloads, generics, records or function values left: a function is blocks of instructions on 64-bit floats, 32-bit
integers, Booleans and pointers. A record is several values, or memory at a stated offset from a pointer.

This project knows no target and no writer. [Plato.FlatIr.Lowering](../Plato.FlatIr.Lowering/README.md) makes flat
functions from Plato, and [Plato.LlvmWriter](../../writers/Plato.LlvmWriter/README.md) prints them for LLVM.

| To | Use |
|---|---|
| build a function | [FlatFunctionBuilder](FlatFunctionBuilder.cs) |
| reject a malformed module | `module.Verified()` in [FlatVerifier](FlatVerifier.cs) |
| read a function | `ToText()` in [FlatText](FlatText.cs) |
| know what a function does to memory, and whether it may run forever | [FlatEffects](FlatEffects.cs) |
| visit callees before callers | [FlatCallGraph](FlatCallGraph.cs) |

Values are in static single assignment form: each is defined once. Where paths meet, a block has parameters, and every
jump to it gives them values.

A function writes only to its own stack slots and allocations and to its outputs, which the verifier checks. Whoever
builds a function sees to the rest: memory is written before anything reads it, and an allocation is complete before its
address is stored, returned or passed on. That is why a pointer parameter can promise that nothing writes behind it.

The text of a function holds everything about it, and its values are numbered in the order of the text. So equal text
means equal code, which the cache of compiled functions relies on.
