# HTML report format

One HTML file in the temp folder, an extra to the chat list: it holds the before and after diagrams. It loads Tailwind and Mermaid from CDNs and needs network access to render.

## Scaffold

```html
<!doctype html>
<html lang="en">
  <head>
    <meta charset="utf-8" />
    <title>Architecture review for Mayday</title>
    <script src="https://cdn.tailwindcss.com"></script>
    <script type="module">
      import mermaid from "https://cdn.jsdelivr.net/npm/mermaid@11/dist/mermaid.esm.min.mjs";
      mermaid.initialize({ startOnLoad: true, theme: "neutral" });
    </script>
  </head>
  <body class="bg-stone-50 text-slate-900 font-sans">
    <main class="max-w-5xl mx-auto px-6 py-12 space-y-10">
      <header>...</header>
      <section id="candidates" class="space-y-10">...</section>
    </main>
  </body>
</html>
```

## Header

Repository, date, the scope and why it was chosen (the issue or area the user named, or the namespace the log pointed at). No introduction.

## Candidate card

One `<article>` per candidate, in the order the skill sets, so the first card is the one to do first. It renders what each candidate carries (step 4 of the skill):

- **Title**: names the change ("Collapse leg posture lookup into the leg planner", "Move the joint port to the domain").
- **Badges**: kind, risk level.
- **Makes cheaper**: the issue or gap, or "none known".
- **Layer**: owning layer and namespace, before and after.
- **Files**: monospaced list.
- **Before / After diagram**: two columns.
- **Problem**: one sentence, with the evidence counted.
- **Solution**: one sentence.
- **Seams**: each seam kept, added or removed, with its reason.
- **Tests**: which carry over, and whether every test stays untouched.
- **ADR callout**, for a "reopen the ADR" candidate: one line in an amber box, naming the ADR.

## Diagram

A Mermaid `flowchart` for each side, about 320px tall. Group nodes in a `subgraph` per layer, outermost at the top. Color an outward or leaking edge red with `linkStyle` (edges are numbered from 0 in the order written), and the deep module dark with `classDef`. Draw a seam, and nothing else, as a dashed edge.

```html
<div class="rounded-lg border border-slate-200 bg-white p-4">
  <pre class="mermaid">
    flowchart TB
      subgraph Behaviors
        A[SwayBehavior]
      end
      subgraph Domain
        B[LegPlanner] --> C[PostureLookup]
      end
      A --> B
      A --> C
      linkStyle 2 stroke:#dc2626,stroke-width:2px;
  </pre>
</div>
```

If a diagram needs a paragraph to be understood, redraw the diagram.

## Tone

Short, plain sentences. Architectural words come from [VOCABULARY.md](VOCABULARY.md), domain words from `CONTEXT.md`. Name the gain in those terms ("locality: clamp logic in one module", "the domain owns the port"), not as "cleaner" or "easier to maintain".
