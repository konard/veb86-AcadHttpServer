using NcadBatchPlot.Tests;

// Run from the repository root after building the three plugins in Release mode.
var packages = Environment.GetEnvironmentVariable("NUGET_PACKAGES")
    ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
foreach (int major in new[] { 24, 25, 26 })
{
    var api = Path.Combine(packages, $"modplus.nanocad.api.{major}", "2.0.0", "lib", "net6.0");
    var plugin = $"src/NanoCADHttp/{major}/bin/Release/NanoCADHttp{major}.dll";
    var references = NanoCadApiStubs.FindHostApiReferences(plugin);
    var stubs = NanoCadApiStubs.FindStubs(api);
    var definitions = NanoCadApiStubs.FindDefinedMembers(api);
    var problems = references.Except(definitions).Union(references.Intersect(stubs)).ToList();
    Console.WriteLine($"nanoCAD {major}: {references.Count} references, {stubs.Count} known API stubs");
    foreach (var member in problems)
        Console.Error.WriteLine($"Missing or stubbed: {member}");
    if (references.Count == 0 || problems.Count > 0)
        Environment.ExitCode = 1;
}
