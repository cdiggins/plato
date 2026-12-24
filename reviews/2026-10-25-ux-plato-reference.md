---
title: UX review, Plato reference reader
kind: ux
date: 2026-10-25
commit: 3b03db5
summary: 4 blocks, 8 slows, 5 polish; monochrome code, alphabetical nav against the teaching path, and no identifier cross-links keep this below Rust/MDN-class references
---

# UX review, Plato reference reader, 2026-10-25

Target: http://127.0.0.1:5391/#/ (and language, syntax, foundation API, numbers.library pages), viewed at desktop width and 375 px, light reading surface / dark nav, on 2026-10-25.
Workflow: assumed (Plato has no `PROJECT.md`) — a developer or scientist opens the reference to learn what a construct means or to look up a library declaration; Done when they reach the right page, read a readable example, and can jump to related definitions without leaving the reader for a blind search.
Method: cold read by a fresh subagent with no product brief; expert review against `UX.md` (platonic-coder), the reader's own related-work claim (Rust Reference, Haskell Report), and MDN/rustdoc documentation patterns. Inline expert pass by the reviewing session after the cold read.

## First impression

The cold reader took this for an online reference library for a programming language or math stack, aimed at developers and implementers. They tried the body link “language” first, matching the home prose. That matches the intended audience. Gaps: the first screen never defines Plato in one plain sentence; the sidebar leads with `api` while the prose says start with language; folder labels look like raw paths (`api`, `evidence`, `formal`) rather than a learning catalog. The kicker “PLATO REFERENCE / GUIDE” suggested a Guide section that does not exist as a crumb.

## Strengths

- Explicit Markdown links between chapters are rewritten to hash routes by `tools/reference/build.py` and work in the reader (language → syntax, ON THIS PAGE anchors, GitHub links for normative files).
- Search filters the full page set in place and reports a result count; empty search states say what matched.
- Language chapter intros already use a short definition + topic list + one complete example, close to the rustdoc item shape.
- Evidence, discrepancies, and “Specified / Implemented / Unresolved” labels are a genuine differentiator vs most language sites; keep them, but demote them in the default reading path.
- Dark nav / light article layout, heading outline, and Markdown download are usable once the reader knows where they are.

## Recommendations

### Blocks

**R1. Add color syntax highlighting for `plato`, `csharp`, and common fences.** Lens: design / newcomer (UX.md 8, 9). Kind: task. Size: M. Workflow: assumed. Fence: `tools/reference-reader/src/main.jsx`, `tools/reference-reader/package.json`, `tools/reference-reader/src/style.css`.
- Where: every fenced code block (e.g. Language reference → “A small complete example”).
- Seen: fences carry `language-plato` / similar classes; tokens render as one light monospace color on a dark block. No highlighter dependency is in `package.json`; `code` in `main.jsx` only special-cases Mermaid.
- Why it matters: MDN, Rust, Python, and TypeScript docs treat language tags as a highlighting contract. Uncolored code is harder to scan for keywords, types, and literals, and fails the reader's own claim to follow Rust-style references.
- Change: add a highlighter (e.g. Shiki or Prism) with a small Plato grammar (keywords `type`, `library`, `interface`, …; types; operators; comments) and C#; show a language label on the block; keep Mermaid as today.
- Done when: a `plato` fence shows at least three distinct token colors (keyword, type/identifier, punctuation or literal), and a `csharp` fence is similarly colored.

**R2. Hyperlink type and declaration names in API pages and in language examples.** Lens: goal (UX.md 2, 9). Kind: task. Size: L. Workflow: assumed. Fence: `tools/reference/build.py`, generated `docs/reference/api/**`, `tools/reference-reader/src/main.jsx`.
- Where: API catalog pages (e.g. `numbers.library`); language examples that mention `Number`, `Measurement`, product/sum names.
- Seen: chapter Markdown links work. Inside code fences and in generated declaration lists, names such as `Number`, `Add`, `Sqrt` are plain text. rustdoc and MDN auto-link signature types; this reader does not.
- Why it matters: with ~779 pages, lookup without clickable symbols forces search. The user asked specifically that pages and codes be hyperlinked.
- Change: at build time, emit a symbol index (qualified name → page id / heading). In the reader, wrap known identifiers in code and in signature prose with links; in fences, either pre-link in generated HTML spans or post-process highlighted tokens. Prefer exact matches from the catalog over fuzzy prose linking.
- Done when: from the Measurement example, `Number` opens its foundation API page; from `numbers.library`, a function name opens its section page; broken symbols fail `build.py --check`.

**R3. Reorder navigation to a teaching path, not filesystem / alphabetical title order.** Lens: goal / newcomer (UX.md 1, 2). Kind: task. Size: M. Workflow: assumed. Fence: `tools/reference-reader/src/navigation.js`, optionally `docs/reference/**` metadata or a `nav.yml`.
- Where: left sidebar root and under `language`.
- Seen: root order is `api`, `evidence`, `formal`, `implementation`, `language`, `library`, `review` (Map insertion / path order). Under language, pages sort by title (`Diagnostics…` first, `Programs…` later) while the language README says start with program model, then syntax and functions.
- Why it matters: the prose learning path and the chrome disagree; a newcomer who trusts the tree starts in the API catalog.
- Change: define an explicit section order (Start / Language / Library / API / Implementation / Formal / Evidence / Review) and a chapter order for language pages matching the README list; stop using bare folder stems as the only labels (Title Case human names: “Language”, “API catalog”, …).
- Done when: collapsed sidebar lists Language before API; expanding Language lists Program model, Syntax, Functions before Diagnostics.

**R4. Add a short Start path: What Plato is, Quick tour, and Getting started.** Lens: newcomer (UX.md 1, 2). Kind: task. Size: M. Workflow: assumed. Fence: `docs/reference/README.md`, new pages under `docs/reference/` (e.g. `start/`), reader home route.
- Where: home (`#/`) and missing first-run pages.
- Seen: home explains how to read the reference and authority rules, not what Plato is in one sentence or how to run a first program. Cold reader looked for a product pitch, install path, and numbered getting-started and did not find them.
- Why it matters: top references separate a book/tour (Rust Book, Python tutorial, MDN Learn) from the deep reference. Mixing implementer gates with first contact slows both audiences.
- Change: add pages roughly: (1) What is Plato — one screen definition and audience; (2) Quick tour — the Measurement example annotated, with links into language chapters; (3) Getting started — tools, build, open the reader. Link them from the brand/home and put “Start” first in the nav. Keep the current home as “How this reference is organized” or merge lightly.
- Done when: a newcomer lands on a page that defines Plato in ≤40 words and offers three next steps (tour, language, install), each a working link.

### Slows

**R5. Make breadcrumbs and the source path real navigation.** Lens: goal (UX.md 3, 9). Kind: task. Size: S. Fence: `tools/reference-reader/src/main.jsx`.
- Where: topbar crumbs (`language / Language reference`); `docs/reference/...` under the H1.
- Seen: crumbs and path are plain text; path looks like a file link (cold reader hovered expecting navigation).
- Change: each crumb segment links to that group's index or first page; source path links to the GitHub blob for the revision shown in the footer (builder already rewrites similar links).
- Done when: clicking `language` opens the language index; clicking the path opens the source file on GitHub at `sourceRevision`.

**R6. Add previous / next chapter controls on language and library guides.** Lens: goal (UX.md 6). Kind: task. Size: S. Fence: `tools/reference-reader/src/main.jsx`, nav order from R3.
- Where: article footer of each ordered guide page.
- Seen: only Download + revision; no sequential reading chrome (Rust Reference and MDN both offer adjacent-page links).
- Change: footer “Previous / Next” using the teaching order, with titles.
- Done when: Syntax shows Previous = Program model and Next = Functions (or the agreed order).

**R7. Replace duplicate folder+page rows and raw `*.concepts` labels in the API tree.** Lens: newcomer / design (UX.md 3, 8). Kind: defect. Size: M. Fence: `tools/reference-reader/src/navigation.js`, generated API index Markdown.
- Where: Foundation API sidebar: each `algebra.concepts` appears as a chevron folder and again as a page button; labels are source stems.
- Seen: expanded foundation shows dozens of nearly identical names; cold reader could not tell folders from pages.
- Change: one row per component (page); nest declaration pages under it without repeating the parent name; display titles from page front matter or a humanized stem (“Numbers library”, “Vector types”).
- Done when: each component name appears once in the open tree, as a navigable page with nested children only when there are declaration pages.

**R8. Show platform-correct search shortcut and focus feedback.** Lens: design (UX.md 9). Kind: defect. Size: S. Fence: `tools/reference-reader/src/main.jsx`.
- Where: search field `kbd` shows `⌘ K` on Windows; Ctrl/Meta+K already focuses search.
- Change: render `Ctrl K` on non-Apple platforms (or both); keep the existing keydown handler.
- Done when: on Windows the visible hint is Ctrl K and pressing it focuses search.

**R9. Stop putting `#` into heading accessible names.** Lens: design (UX.md 9). Kind: defect. Size: S. Fence: `tools/reference-reader/src/main.jsx`.
- Where: every H2+; accessibility tree shows names like `# How to read this reference`.
- Seen: heading component prepends `<a class="heading-anchor">#</a>` inside the heading.
- Change: move the `#` link outside the accessible name (aria-hidden on the glyph, or wrap children so the accessible name is only the title).
- Done when: heading accessible name equals the visible title without a leading `#`.

**R10. Add copy-to-clipboard on code blocks.** Lens: design (UX.md 8). Kind: task. Size: S. Fence: `tools/reference-reader/src/main.jsx`, `style.css`.
- Where: fenced blocks.
- Seen: no copy control (MDN/rustdoc convention).
- Change: a Copy button per fence; brief “Copied” state.
- Done when: activating Copy places the fence text on the clipboard and shows confirmation.

**R11. Surface search match context, not titles alone.** Lens: goal (UX.md 2). Kind: idea. Size: M. Fence: `tools/reference-reader/src/navigation.js`, `main.jsx`.
- Where: search results list.
- Seen: results show title + group path; no snippet or highlight (reader README already notes this limit).
- Change: show a one-line snippet with the matched term emphasized; prefer title hits.
- Done when: searching `Measurement` shows a snippet from the language example page, not only the title.

**R12. Demote implementer/evidence sections for the default audience.** Lens: goal (UX.md 1, 7). Kind: question. Size: M. Fence: nav config + `docs/reference/README.md`.
- Where: root sidebar and home “Authority and evidence”.
- Seen: evidence, formal, review sit at the same level as language; home leads with authority vocabulary before a tour.
- Change options: (A) nest Evidence / Formal / Review under “For implementers”; (B) keep flat but after Start/Language/Library/API; default B if nobody decides.
- Done when: owner picks A or B and the sidebar matches.

### Polish

**R13. Fix the GUIDE kicker and empty-group label.** Lens: design. Kind: defect. Size: S. Fence: `main.jsx`.
- Where: article kicker shows `PLATO REFERENCE / GUIDE` on the home page because `page.group` is empty and the code falls back to `GUIDE`.
- Change: use “Home” or omit the slash segment when group is empty.
- Done when: home kicker does not say GUIDE.

**R14. Label the mobile download control.** Lens: design. Kind: defect. Size: S. Fence: `style.css`.
- Where: at 375 px, Download Markdown collapses to a lone ↓.
- Change: keep a short visible label (“MD”) or `aria-label` that screen readers and tooltips expose; prefer visible text.
- Done when: the control’s accessible and visible name still includes Download or Markdown.

**R15. Cap line length and break up long API index lists.** Lens: design. Kind: task. Size: S. Fence: `style.css`, generated API indexes.
- Where: article body; Foundation API is a long flat bullet list of stems.
- Change: max-width ~70ch for prose; group API indexes by concepts / types / library with subheadings.
- Done when: body measure is ≤90 characters at desktop; Foundation API shows at least three grouped subheadings.

**R16. Add a Glossary page for Plato vocabulary.** Lens: newcomer. Kind: task. Size: M. Fence: new `docs/reference/language/glossary.md` (or `start/glossary.md`).
- Where: missing; cold reader flagged “formal”, “evidence”, “plato fences”, “Γ ⊢ e : T”.
- Change: short entries for type, product, sum, interface, library, Self, signature variable, Specified/Implemented/Unresolved, with links into chapters.
- Done when: Glossary is linked from Start and from the language index, and each term links to its chapter.

**R17. Add a one-page language cheat sheet.** Lens: goal. Kind: idea. Size: M. Fence: new `docs/reference/language/cheatsheet.md`.
- Where: missing companion to deep chapters (common in MDN / language books).
- Change: syntax shapes, product/sum/interface skeletons, operator table summary, with links out.
- Done when: Cheat sheet exists and is linked from the language README and Start tour.

## Questions for the owner

1. **Audience split (R12):** Keep one tree for scientists and implementers (option B), or nest implementer material (option A)? Default: B.
2. **Book vs reference:** Should Start + Tour live inside this reader, or as a separate “Plato book” site later? Default: inside this reader for now (R4).
3. **Symbol linking scope (R2):** Link only generated API symbols, or also hand-authored language prose identifiers? Default: API symbols + fenced identifiers that resolve uniquely; leave ambiguous prose unlinked.

## Checked with no findings

- Hash routes for explicit Markdown links between reference pages resolve and change the article.
- ON THIS PAGE jumps update the hash and scroll to the heading.
- Empty search and missing-page states exist and are readable.
- Mermaid path is isolated; non-Mermaid code does not crash.
- `build.py --check` already rejects broken local Markdown links (page-level), which is the right base for stronger symbol checks.

## Not checked

- Dark theme for the article (reader has none).
- Production `vite build` / `preview` bundle, only the running `dev` server.
- Keyboard-only full traversal and screen-reader pass beyond the heading `#` name issue.
- Whether every GitHub-rewritten link (SEMANTICS, CONVENTIONS, parakeet) returns 200.
- Interactive playground / runnable examples (out of current reader scope per its README).
