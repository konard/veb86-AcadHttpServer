# Inspect the nanoCAD API references

Run from the root after a Release build. This optional experiment uses the metadata reader from
[TeplovPrint](https://github.com/veb86/TeplovPrint-AutoCAD/blob/ed33e959163b257dcb2f9f943b9d3f7be82ef53a/tests/NcadBatchPlot.Tests/NanoCadApiStubs.cs).
Review that pinned source before compiling it. The normal build and tests have no dependency on that repository.

```bash
mkdir -p experiments/inspect-host/obj
gh api repos/veb86/TeplovPrint-AutoCAD/contents/tests/NcadBatchPlot.Tests/NanoCadApiStubs.cs?ref=ed33e959163b257dcb2f9f943b9d3f7be82ef53a --jq .content | base64 -d > experiments/inspect-host/obj/NanoCadApiStubs.cs
dotnet run --project experiments/inspect-host
```

The check compares member signatures and looks for calls to nanoCAD's known unimplemented-method logger.
The 26 package has no detectable instances of that pattern, so only signature coverage is established there.
Live host behavior requires Windows with each CAD application installed.
