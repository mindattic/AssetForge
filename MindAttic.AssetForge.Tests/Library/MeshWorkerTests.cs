using System.Diagnostics;
using MindAttic.AssetForge.Library.Probes;

namespace MindAttic.AssetForge.Tests.Library;

public class MeshWorkerTests
{
    // The CLI is beside the tests: its project is referenced.
    private static ProcessStartInfo Cli() => new("dotnet")
    {
        ArgumentList = { Path.Combine(AppContext.BaseDirectory, "assetforge.dll"), MeshWorker.Argument },
    };

    [Test]
    public void Count_AnswersFileAfterFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"assetforge-é-{Guid.NewGuid():N}.obj");
        File.WriteAllText(path, "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n");
        try
        {
            using var worker = new MeshWorker(Cli);
            Assert.That(worker.Count(path), Is.EqualTo(1));
            Assert.That(worker.Count(path + ".missing"), Is.Null);
            Assert.That(worker.Count(path), Is.EqualTo(1));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void Count_AChildThatDiesCostsOnlyItsFile()
    {
        var starts = 0;
        var failures = new List<string>();
        // "dotnet --version" ends without answering, as a crashed importer does.
        using var worker = new MeshWorker(() =>
        {
            starts++;
            return new ProcessStartInfo("dotnet") { ArgumentList = { "--version" } };
        }, onFailure: failures.Add);
        Assert.That(worker.Count("a.fbx"), Is.Null);
        Assert.That(worker.Count("b.fbx"), Is.Null);
        Assert.That(starts, Is.EqualTo(2));
        Assert.That(failures, Has.Count.EqualTo(2));
    }
}
