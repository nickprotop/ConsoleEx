# SharpConsoleUI Benchmarks

Headless, deterministic [BenchmarkDotNet](https://benchmarkdotnet.org/) measurements of the
core hot paths and the layout engine. Their purpose is **regression tracking** — comparable
run-to-run so a slowdown in a hot path shows up in a diff — and giving an optimization a number
to argue from. They have already earned that twice: the ScrollLayout refactor was measured here
before and after, and the per-child quadratic in `ScrollBenchmarks` was found by profiling a row
of this suite that looked wrong.

> **Not the same as `Examples/BenchmarkApp`.** That is a *live, interactive* "rate your
> terminal" showcase: it renders animated scenes to a real terminal and reports end-to-end FPS
> with a star rating. Its numbers depend on the machine, the terminal emulator, and the
> animation, so they are **not** comparable across commits. The suite documented here is the
> opposite: headless (in-memory `MockConsoleDriver`), allocation-aware, and deterministic. Use
> `BenchmarkApp` to *feel* the framework; use this suite to *measure* it.

## Running

The benchmark project is standalone (not in `SharpConsoleUI.sln`, not run in CI — performance
is too noisy on shared runners to gate on). Run it by path, in Release:

```bash
# Full suite (several minutes — the layout-tree macro is intentionally heavy):
dotnet run -c Release --project SharpConsoleUI.Benchmarks -- --filter '*'

# A single class:
dotnet run -c Release --project SharpConsoleUI.Benchmarks -- --filter '*MarkupParsingBenchmarks*'

# Fast pass (3 iterations) — what the baseline below was captured with:
dotnet run -c Release --project SharpConsoleUI.Benchmarks -- --filter '*' --job short
```

BenchmarkDotNet writes per-class markdown/CSV/HTML under `BenchmarkDotNet.Artifacts/results/`
(gitignored). To refresh the baseline below, run the suite and paste the `-report-github.md`
tables here, updating the "Captured on" line.

## Baseline

> **Captured on:** 2026-12-30, **SharpConsoleUI 2.17.0** (`65a30472`). AMD Ryzen 7
> 8845HS (8 physical / 16 logical cores), Ubuntu 26.04, .NET 10.0.15 (RyuJIT x86-64-v4),
> BenchmarkDotNet v0.15.8. The whole suite takes about 14 minutes. **`--job short`** (3 warmup + 3 iterations) — a fast pass, so the
> `Error` column is wide; treat these as order-of-magnitude baselines, not precise figures.
> Re-run with the default job for tighter numbers before drawing fine conclusions. Numbers are
> hardware-specific; only compare runs from the same machine.
>
> **Against the run of 2026-12-29:** the two tables with rows of their own no longer grow with the rows. The other
> rows read up to a tenth slower, and that is the computer: the older code (`c0c4a0da`) and this one, run in
> turns, came out the same.
>
> Pin the version when you refresh these tables. A figure with no version attached cannot be
> read as a regression or an improvement later — it is just a number from an unknown tree.

### MarkupParsingBenchmarks (micro)

`MarkupParser.Parse` / `StripLength` / `Truncate` over four input shapes.

| Method      | Markup               | Mean       | Allocated |
|------------ |--------------------- |-----------:|----------:|
| Parse       | heavy-nested [78]    | 1,636.6 ns |    2456 B |
| StripLength | heavy-nested [78]    |   358.3 ns |       0 B |
| Truncate    | heavy-nested [78]    |   581.5 ns |    1256 B |
| Parse       | moderate [51]        | 1,899.6 ns |    2728 B |
| StripLength | moderate [51]        |   666.4 ns |       0 B |
| Truncate    | moderate [51]        |   409.6 ns |     464 B |
| Parse       | wide-unicode [52]    | 2,526.3 ns |    4656 B |
| StripLength | wide-unicode [52]    |   989.1 ns |       0 B |
| Truncate    | wide-unicode [52]    |   359.9 ns |     416 B |
| Parse       | plain text [58]      | 3,855.1 ns |    4248 B |
| StripLength | plain text [58]      | 1,671.7 ns |       0 B |
| Truncate    | plain text [58]      |   338.7 ns |     184 B |

*Notes:* `StripLength` is zero-allocation. The **plain-text** row has the largest absolute
`Parse`/`StripLength` time, but that is an artifact of the inputs not being length-matched: it is
the longest string of the four in visible characters. **Per visible character, plain text is the
FASTEST path** (~66.5 ns/char against ~162.7 for heavy-nested), which is what you would expect —
there are no tags to open or close. Do not read this table as "untagged text needs a fast path";
an earlier revision did, and it was wrong.

### UnicodeWidthBenchmarks (micro)

`UnicodeWidth.GetStringWidth` over ASCII / CJK / emoji+VS16 / combining-mark strings.

| Method         | Text                 | Mean       | Allocated |
|--------------- |--------------------- |-----------:|----------:|
| GetStringWidth | emoji+vs16 [25]      |   507.9 ns |       0 B |
| GetStringWidth | combining marks [27] |   739.3 ns |       0 B |
| GetStringWidth | ascii [54]           | 1,470.1 ns |       0 B |
| GetStringWidth | cjk wide [27]        | 1,002.5 ns |       0 B |

*Notes:* Zero-allocation across the board. Cost tracks rune **count**, not display width — the
54-rune ASCII string costs more than the 27-rune CJK string despite being half the columns.

### CellDiffBenchmarks (micro, headless render diff)

Re-rendering an 80×25 window: an unchanged frame vs a small content change. Default
(no-diagnostics) render path. *(A per-`DirtyTrackingMode` comparison is intentionally omitted —
the only Line/Cell-mode test builders also enable diagnostics, which would dominate the
measurement.)*

| Method          | Mean     | Allocated | Alloc Ratio |
|---------------- |---------:|----------:|------------:|
| NoChange        | 21.90 μs |   7.86 KB |        1.00 |
| ScatteredChange | 28.82 μs |  12.57 KB |        1.60 |

*Notes:* Dirty tracking shows up in **allocations** (an unchanged frame allocates ~37% less) but
not in wall-clock at this size — the harness's per-call layout + `List<string>` snapshot dominates
the timing.

### LayoutTreeBenchmarks (macro — the headline)

`Measure` / `Arrange` / `Paint` over a balanced control tree (`ScrollablePanelControl` containers,
`MarkupControl` leaves), parameterized by depth × breadth. **`CreateSubtree` is inside the
measured region** because the real renderer rebuilds layout subtrees per frame.

| Method              | Depth | Breadth | Mean        | Allocated |
|-------------------- |------ |-------- |------------:|----------:|
| Measure             | 2     | 2       |     6.68 μs |   4.50 KB |
| MeasureArrange      | 2     | 2       |     7.13 μs |   6.45 KB |
| MeasureArrangePaint | 2     | 2       |     9.36 μs |   6.45 KB |
| Measure             | 2     | 3       |    11.74 μs |   7.31 KB |
| MeasureArrangePaint | 2     | 3       |    17.53 μs |  10.28 KB |
| Measure             | 3     | 2       |    17.32 μs |  13.69 KB |
| MeasureArrangePaint | 3     | 2       |    23.63 μs |  18.23 KB |
| Measure             | 3     | 3       |    48.95 μs |  31.92 KB |
| MeasureArrangePaint | 3     | 3       |    66.56 μs |  41.06 KB |
| Measure             | 4     | 2       |    53.61 μs |  45.19 KB |
| MeasureArrangePaint | 4     | 2       |    66.05 μs |  54.91 KB |
| Measure             | 4     | 3       |   439.39 μs | 295.73 KB |
| MeasureArrangePaint | 4     | 3       |   469.43 μs | 323.86 KB |

*(Abridged — `MeasureArrange` tracks `Measure` closely; see the full report for every row.)*

> ✅ **Improved since 2.10.8.** At depth 4, breadth 3, `MeasureArrangePaint` went from 5,996 μs and
> 2,653 KB to 469 μs and 324 KB, and painting is no longer the largest part: it adds little time and no
> allocation. Checked against the packages: the same leaves are painted in 2.10.8, 2.14.0 and 2.16.2, and
> the change came between the last two.
>
> **Still open:** `Measure` grows faster than the tree. From (depth 3, breadth 3) to (depth 4, breadth 3)
> the node count grows ~3× and the time ~9× (49 μs → 439 μs). (Params are capped at depth 4 / breadth 3
> because the node count itself is exponential.)

#### ScrollLayout refactor — before / after (historical)

> The figures in this subsection are from the refactor itself and are **not** the current
> numbers. They are kept because they record why the engine looks the way it does. The table
> above is what master measures today.

The table above is the **pre-refactor baseline** (SPC was a self-painting container; `CreateSubtree`
stopped at each SPC, so nested SPCs were never recursed into). The ScrollLayout refactor made SPC a
real layout-tree participant — so this synthetic all-nested-SPC tree now genuinely recurses through
every level (more work by design). A first cut of the refactor was **10× slower** here; the redundant
per-pass child re-measure (`ComputeChildHeight` rebuilt each child subtree via `CreateSubtree` on
every call) was then eliminated by reusing the persistent tree nodes. After that optimization the
refactored path is **faster than the original self-painter** on the overlapping configs:

| Config (Method)        | Pre-refactor baseline | Refactored + optimized | Δ |
|------------------------|----------------------:|-----------------------:|---|
| D2/B2 Measure          |      24.79 μs / 14.9 KB |        ~22 μs / ~16 KB | ≈ parity |
| D4/B3 Measure          |   1,731 μs / 1,156 KB  |        ~442 μs / ~479 KB | **~4× faster, ~2.4× less alloc** |
| D4/B3 MeasureArrangePaint | 4,626 μs / 2,878 KB |      ~2,619 μs / ~2,688 KB | **~1.8× faster** |

(The benchmark's `Depth` is now capped at 4 — nested-SPC node count is exponential and depth-6
all-SPC trees are a pathological synthetic case, not a real-UI shape. Real layouts nest scroll panels
1–3 deep at most. Re-run `./run-benchmarks.sh --filter '*LayoutTreeBenchmarks*'` to refresh; numbers
are hardware-specific.)

### MarkupAppendBenchmarks (macro — the append-heavy shape)

The cost of **one** line arriving in a `MarkupControl` that already holds a scrollback of N lines:
the shape every append-heavy view has (chat transcript, log pane, terminal output). `NoOpRepaint`
is the control — an unchanged frame is a pure cache hit. `AppendOneLine` is the same repaint with
one line added first, so the gap between them is the re-parse. `ParsesPerAppend` reports that gap
as a count via `MarkupControl.TotalParseCount`, which does not move with machine or noise.

| Lines  | NoOpRepaint        | AppendOneLine        | Alloc ratio |
|------- |-------------------:|---------------------:|------------:|
| 1,000  |  684.9 μs / 24.66 KB |  2,700.1 μs /  187.18 KB |   7.6× |
| 5,000  |  699.0 μs / 24.66 KB |  6,439.9 μs /  829.21 KB |  33.6× |
| 20,000 |  674.2 μs / 24.66 KB | 17,611.1 μs / 3136.20 KB | 127.2× |

> ⚠️ **Finding — an append costs the whole buffer, not the line.** `NoOpRepaint` is flat in N
> (24.66 KB at every size — the cache works), but one appended line into a 20,000-line control
> costs **17.6 ms and 3.1 MB**, 127 times what the no-op allocates. The parse cache is keyed on a content version
> that every mutator bumps, so appending invalidates the parse of the entire buffer; the
> multiplier is ~2N because the scroll-panel overflow probe measures children at two widths per
> layout pass. This is the cost a long-running transcript pays on every token, and it is the
> case `ScrollablePanelControl.VerticalScrollOffsetChanged` (2.10.8) exists to let a consumer
> virtualize away.
>
> The allocation halved at 2026-11-05 (`c7fb3968`, which pre-sized the row assembly lists) and
> the **time did not move at all** — that is the useful part of the result. This benchmark adds
> its `MarkupControl` straight to the window with no scroll panel, so the change is cleanly
> attributable: the lists were garbage, not work. The ratio falling 233× → 118× measures less GC
> pressure, not a cheaper append. The whole-buffer re-parse above is untouched and is still the
> thing to fix.

### ScrollBenchmarks (macro — moving a viewport over unchanged content)

Scrolling a long markup document: a chat transcript, a log pane, a file view. The parse cache
stays warm throughout, so this measures layout + paint + diff, never parsing. `NoScrollReRender`
is the control — the same window re-rendered without moving.

| Method           | Lines | Mean       | Allocated  | Alloc ratio |
|----------------- |------ |-----------:|-----------:|------------:|
| ScrollByOneLine  | 200   |   355.6 μs |  131.16 KB |       2.05× |
| ScrollPageDown   | 200   |   359.9 μs |  130.63 KB |       2.04× |
| NoScrollReRender | 200   |   165.0 μs |   63.98 KB |       1.00× |
| ScrollByOneLine  | 2,000 | 2,485.1 μs | 1015.08 KB |       2.89× |
| ScrollPageDown   | 2,000 | 2,518.9 μs | 1014.57 KB |       2.89× |
| NoScrollReRender | 2,000 |   326.3 μs |  351.31 KB |       1.00× |

> **Since 2.10.8** every row is faster, a frame without scrolling at 2,000 lines by almost four times. A
> scroll allocates more than it did, though: 1,015 KB against 687 KB at 2,000 lines. Nobody has looked
> into that yet.

> ✅ **Fixed 2026-11-05, in two steps — `GetPaintClipRect` was quadratic twice over.** It runs
> once per child during the paint walk, including for children scrolled out of view, so anything
> it does per-panel is paid N times.
>
> **`1a1db9de` removed the allocation.** It called `Bands()`, which materializes a list of every
> child, so one frame built N lists of N entries.
>
> **`a8a94c3c` removed the time.** The first fix summed the band rows by scanning the siblings
> instead, which is O(N) per child and left the walk quadratic in time rather than allocation —
> four million sibling visits per scroll at 2,000 children, **74.5% of the whole frame**. The band
> totals belong to the panel, and the arrange pass already computes them to place the bands, so it
> records them and paint reads them in O(1).
>
> | At 2,000 lines | Before both | After both | |
> |---|---:|---:|---|
> | ScrollByOneLine | 20,712.6 μs / 32,046.7 KB | 3,617.5 μs / 687.0 KB | **5.7× faster, 46.6× less** |
> | NoScrollReRender | 17,935.8 μs / 31,695.6 KB | 1,245.6 μs / 335.9 KB | **14.4× faster, 94.4× less** |
> | Gen1 collections | 3,875 | 27.3 | **142× fewer** |
>
> Both costs now fall per child as the panel grows instead of climbing. Measured on the raw frame:
> 1,000 → 8,000 children went 5.29 → 37.90 μs per child before, and 5.29 → 2.05 μs after. At 8,000
> children a scroll was a visible 303 ms freeze; it is now a 16 ms frame.
>
> **What a frame is made of now** (2,000 children): `Measure` 37%, painting the 38 genuinely
> visible children 25%, this hook 4.8%. That is a healthy shape — the remaining lead is the
> measure pass, which runs ~7 times per child per scroll and is the next thing to look at, not
> this one.
>
> Guarded by `ScrollPaintClipScalingTests.cs` (allocation) and `ScrollBandClipTests.cs` (frame
> cost, plus the band behaviour the cached totals could otherwise break). Both assert a complexity
> class rather than an absolute budget, so they do not become machine fingerprints.

### StreamingAppendBenchmarks (macro — a reply arriving token by token)

A model reply streaming into the LAST line of a transcript: the line is rewritten once per
token rather than a new line being added, so the buffer changes many times per visible line.
`TokensPerBurst = 10`.

| Scrollback | NoOpRepaint         | StreamTokenBurst        | Alloc ratio |
|----------- |--------------------:|------------------------:|------------:|
| 200        |  862.9 μs / 39.13 KB | 13,526.7 μs /  785.14 KB |      20.1× |
| 2,000      |  858.7 μs / 39.13 KB | 37,297.7 μs / 3714.83 KB |      94.9× |

> ⚠️ **Finding — the per-token cost grows with the history above the cursor.** Ten tokens into a
> 200-line transcript cost 13.5 ms; the same ten into a 2,000-line one cost 37.3 ms and 4.7× the
> allocation. A session therefore gets slower the longer it runs, which is the same whole-buffer
> re-parse `MarkupAppendBenchmarks` documents, paid per token instead of per line. Pre-sizing the
> assembly lists (`c7fb3968`) cut allocation 21–28% here with **no** change in time, which is the
> clean isolated measurement of that change: it removes garbage, not work.

### FullFrameRenderBenchmarks (macro — end-to-end)

A representative 120×40 window (header + a 12-row stack in a `ScrollablePanelControl`) rendered
via `Window.RenderAndGetVisibleContent()`.

| Method       | Mean      | Allocated |
|------------- |----------:|----------:|
| NoOpReRender |  71.09 μs |  18.62 KB |
| FullRebuild  |  86.69 μs |  21.64 KB |

*Notes:* `NoOpReRender` and `FullRebuild` cost nearly the same (the rebuild adds ~16% allocation and about 6%
time; its 86.69 μs here has a very wide error, and runs before and after it gave 66 to 69 μs). `RenderAndGetVisibleContent()`
performs a full layout + paint + snapshot pass regardless of dirty state — i.e. this **test seam**
does not exercise the dirty-tracking fast path. The live render loop (`ConsoleWindowSystem.Run()`)
gates on `shouldRender` *before* calling render, so in production an idle frame does no work; this
benchmark measures the cost of a frame *once render is invoked*, not the idle-skip path.

### ManyItemsBenchmarks (macro — a control that holds a lot)

One key press, one changed item and one new layout, each with the frame after it, in a control that holds
1,000 or 100,000 items.

**Read the shape, not the numbers.** Only a screenful is ever shown, so both sizes should cost about the
same. Where the second is far above the first, something goes through every item again, and you can see it
without an older run to compare with.

| Control | Key, 1,000 | Key, 100,000 | Change, 1,000 | Change, 100,000 | Layout, 1,000 | Layout, 100,000 |
|---|---:|---:|---:|---:|---:|---:|
| Table over a source | 229 μs | 230 μs | 287 μs | 292 μs | 228 μs | 279 μs |
| Table, full height | 430 μs | 448 μs | 1,600 μs | 1,867 μs | 427 μs | 459 μs |
| Table, own rows | 296 μs | 294 μs | 298 μs | 296 μs | 290 μs | 300 μs |
| Table, wrapping | 335 μs | 333 μs | 478 μs | 493 μs | 338 μs | 335 μs |
| Tree | 208 μs | 2,036 μs | 213 μs | 2,728 μs | 204 μs | 1,969 μs |
| List | 307 μs | 516 μs | 334 μs | 2,141 μs | 311 μs | 2,236 μs |
| Log viewer | 22 μs | 24 μs | 413 μs | 2,224 μs | 339 μs | 349 μs |
| Editor | 247 μs | 422 μs | 253 μs | 1,865 μs | 241 μs | 370 μs |

> ✅ **Fixed in 2.17.0, both found here.**
>
> **The editor.** Its change is one letter typed and deleted, two edits. At 100,000 lines that took 292,773 μs and
> allocated 75 MB: each key copied the whole text for undo, and each letter wrapped every line again. The editor
> now compares its lines with the ones before the edit, and wraps, measures, colors and keeps for undo only those
> that changed.
>
> **The table with rows of its own.** A key at 100,000 rows took 767 μs, against 274 μs at 1,000, because each
> frame copied the list of rows, twice. A frame now reads the list itself, and a copy is made only when another
> thread changes the rows while it is drawn.
>
> The rows that still grow copy or add up their items once in a layout, which stays under 3 ms at 100,000.

### ManyItemsFirstFrameBenchmarks (macro — showing a control that is already full)

From the filled control to its first frame. Building the items is not timed.

| Control | 1,000 | 100,000 |
|---|---:|---:|
| Table over a source | 6.2 ms | 6.1 ms |
| Table, full height | 6.7 ms | 7.8 ms |
| Table, own rows | 4.2 ms | 5.6 ms |
| Table, wrapping | 4.1 ms | 5.5 ms |
| Tree | 4.3 ms | 36.1 ms |
| List | 5.0 ms | 35.9 ms |
| Log viewer | 6.3 ms | 7.8 ms |
| Editor | 8.0 ms | 97.5 ms |

*Notes:* the tree and the list measure each item once, the first time they are shown.

### FillOneByOneBenchmarks (macro — a loop that adds)

Ten times the items should take about ten times as long. Around a hundred times means that each item goes
through the ones before it.

| Filled with | 1,000 | 10,000 | Growth |
|---|---:|---:|---:|
| Tree, root nodes | 0.04 ms | 0.93 ms | 22× |
| Tree, children of one node | 0.05 ms | 1.09 ms | 20× |
| List | 0.16 ms | 2.83 ms | 17× |
| Table, own rows | 0.16 ms | 4.10 ms | 26× |
| Table, own rows, sorted | 1.29 ms | 93.23 ms | 73× |
| Editor, `AppendContent` | 0.13 ms | 2.47 ms | 20× |

> ✅ **Fixed with the editor above:** 10,000 lines took 481.91 ms and allocated 1.3 GB, because each call put the
> whole text together for an event nobody listened to.

### TextMeasurementCacheBenchmarks (micro)

The width cache that the table, the tree and the list measure through, against measuring directly.

| Method          | Mean     | Allocated |
|---------------- |---------:|----------:|
| MeasureDirectly | 277.1 ns |       0 B |
| NewText         | 408.3 ns |     174 B |
| KnownText       |   5.7 ns |       0 B |

*Notes:* a text it knows costs almost nothing, and a new one costs a little more than measuring. Up to
2.16.2 a new text took about 7,500 ns, because the cache asked its dictionary for the count each time.

## Adding a benchmark

Add a `[MemoryDiagnoser]`-annotated class to `SharpConsoleUI.Benchmarks/`; `BenchmarkSwitcher`
in `Program.cs` discovers it automatically. Build heavy fixtures in `[GlobalSetup]` (see
`BenchTrees.cs`) so construction is never timed.
