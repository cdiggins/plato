# Directed edges of polygon faces

This probe isolates the runtime change in 06162241 against its parent
742a02f8. It compiles the same generated sources against both runtime
exports. Both overloads of DirectedEdges must still call FlatMap. The
no-loops recipe retains a callback per face that returns a fresh array of
oriented vertex pairs. With loop lowering enabled, other code paths may
bypass the runtime entirely.

Run the [library benchmark](../README.md) and supply its printed directory
from the repository root.

    python -B tools/benchmarks/libraries/edges/run.py .temp/libraries

The runner places fresh workers and recorded build logs beneath .temp/edges.
It uses the parent library timing driver. Each input has sequential vertex
indices with no vertices shared between faces. The worker checks every
ordered endpoint, including the closing edge from the final vertex back to
the first vertex of each face. Each measured call contributes its final
edge to a checked sum.

The size column counts faces. Array and Wrapper describe storage of the
outer face collection. Both return concrete arrays from the inner callback.
For a control with wrapped inner rows see the [face construction
benchmark](../faces/README.md). Each build runs four times in alternating
process order with tiering disabled, two warmups and nine timed batches
per input. [Summary](summary.csv) reports pooled medians per call over the
[individual batches](samples.csv). This measures construction of directed
edges only, without file parsing or tessellation.
