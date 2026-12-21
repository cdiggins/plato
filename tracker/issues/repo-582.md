---
id: repo-582
title: Restore HTML status refresh when the tracker contains non-UTF8 plato-239
type: bug
status: done
priority: p2
effort: "?"
risk: "?"
area: repo
sprint:
created: 2026-12-20
closed: 2026-12-20
links: []
---

After the build recorder writes its JSON, gen-status-report.py fails in parse_issues on byte 0x96 at offset 582 of tracker/issues/plato-239.md. The CLI build succeeds but the HTML can be stale. Restore UTF-8 text and add a strict tracker decoding check.

## Done means

- [x] Restore readable tracker text, check encoding and verify the HTML generator on the affected data.
