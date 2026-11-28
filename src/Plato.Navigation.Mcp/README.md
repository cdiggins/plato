# Plato.Navigation.Mcp

The MCP server (`PlatoNavigationMcp`) that exposes `Plato.Navigation` to agents: `plato_index_status`,
`plato_reload`, `plato_check`, `plato_search_symbols`, `plato_outline`, `plato_definition`,
`plato_references`, `plato_source`, `plato_simplify`, `plato_laws`, `plato_facts`, `plato_find`, `plato_digest`. The index library knows nothing
about MCP; the dependency runs one way.

Moved here on 2026-11-28 from studio `labs/PlatoNavigationMcp` (commit 6ea54603), source files
unchanged, so that an analysis and its tool can land in one commit. Studio's copy and
`plato-lawserver-host` are now duplicates the owner may retire. The MCP library it uses is
copied in as `src/Ara3D.MCP` (see its `SOURCE.md`).

## Build and start

```
dotnet build src/Plato.Navigation.Mcp -c Release
src/Plato.Navigation.Mcp/bin/Release/net8.0/PlatoNavigationMcp.exe --root <dir> [--root <dir>] [--port <n>]
```

At least one `--root` is required (bare positional folders also work); the port defaults to 8768.
It exits 1 with a usage line when no root is given or a root does not exist. Requests are
JSON-RPC `tools/call` over HTTP at the URL printed at start. A tool is declared and registered
in a `*McpTools.cs` file with a `Register(mcp, context)` call from `Program.cs`; imitate
`IndexMcpTools.cs`.

## Reuse analysis tools

`plato_facts` exports the bound index of labelled roots (`roots` = semicolon-separated `label=path`; default the server's own roots, and roots the server was not started with are fine) as JSON-lines fact tables in `out` (default a new temporary directory) and returns the header: counts per record kind, files bound and not bound with the first not-bound paths, seconds, directory. It calls `FactsExport.Build`, as the CLI `facts` verb does.

`plato_find` runs detectors (`detectors`, comma-separated codes; empty lists the registry) over a facts directory and returns the `BudgetedReport` as JSON: total, counts by code, root and file, and the top entries with sites, within `budget` characters (`detail` summary by default, `top`, `consumer` and `stdlib` labels, `options` = semicolon-separated key=value, `out` for a findings file). It calls `FindVerb.Run`, as the CLI `find` verb does.

`plato_digest` returns the one-line-per-declaration digest of a facts directory, filtered by `rootLabel`, `folder`, `kinds`, `names`, `ids`, `where`, `laws`, and cut at `budget` characters (default 12,000) on a line boundary, with `total`, `returned` and `omitted` line counts. It calls `DigestVerb.Run`, as the CLI `digest` verb does.
