using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace MindAttic.AssetForge.Library.Probes;

/// <summary>
/// Counts triangles in a child process (AF-T68): some damaged models crash native Assimp, which ends the process it runs
/// in. One child serves many files; when it dies or takes too long, that file has no count and the next one gets a new
/// child. The child is the host program, started with <see cref="Argument"/> and running <see cref="Serve"/>.
/// </summary>
/// <param name="start">How to start the child.</param>
/// <param name="timeout">The longest one file may take; a minute unless given.</param>
/// <param name="onFailure">Told about each file the child was lost on.</param>
public sealed class MeshWorker(Func<ProcessStartInfo> start, TimeSpan? timeout = null, Action<string>? onFailure = null) : IDisposable
{
    /// <summary>The argument that makes the host program run as the worker.</summary>
    public const string Argument = "--mesh-worker";

    // Marks a line as an answer: native code may print lines of its own.
    private const string Answer = "triangles:";

    private readonly TimeSpan _timeout = timeout ?? TimeSpan.FromMinutes(1);
    private Process? _child;

    /// <summary>The file's triangle count, or null when it cannot be read.</summary>
    public int? Count(string path)
    {
        var child = _child ??= Start();
        try
        {
            // As JSON the path is one line of ASCII, whatever the console's encoding.
            child.StandardInput.WriteLine(JsonSerializer.Serialize(Path.GetFullPath(path)));
            child.StandardInput.Flush();
            var clock = Stopwatch.StartNew();
            while (true)
            {
                var read = child.StandardOutput.ReadLineAsync();
                var left = _timeout - clock.Elapsed;
                if (left <= TimeSpan.Zero || !read.Wait(left)) return Lose($"took over {_timeout.TotalSeconds:0} s", path);
                if (read.Result is not { } line) return Lose("crashed the importer", path);
                if (line.StartsWith(Answer, StringComparison.Ordinal))
                    return int.TryParse(line.AsSpan(Answer.Length), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null;
            }
        }
        catch (Exception ex) when (ex is IOException or AggregateException)
        {
            return Lose("crashed the importer", path);
        }
    }

    /// <summary>The child's side: a path a line in, an answer a line out, until the input ends.</summary>
    public static void Serve(TextReader input, TextWriter output)
    {
        // Without this Windows Error Reporting holds a crashed worker open for most of a minute.
        if (OperatingSystem.IsWindows()) SetErrorMode(SemFailCriticalErrors | SemNoGpFaultErrorBox);
        while (input.ReadLine() is { } line)
        {
            var count = MeshProbe.Probe(JsonSerializer.Deserialize<string>(line)!);
            output.WriteLine(Answer + count?.ToString(CultureInfo.InvariantCulture));
            output.Flush();
        }
    }

    /// <inheritdoc />
    public void Dispose() => Stop();

    private const uint SemFailCriticalErrors = 1;
    private const uint SemNoGpFaultErrorBox = 2;

    [DllImport("kernel32.dll")]
    private static extern uint SetErrorMode(uint mode);

    private Process Start()
    {
        var info = start();
        info.UseShellExecute = false;
        // Assimp drops a debug dna.txt in the current folder for every .blend it reads.
        info.WorkingDirectory = Path.GetTempPath();
        info.CreateNoWindow = true;
        info.RedirectStandardInput = info.RedirectStandardOutput = info.RedirectStandardError = true;
        var child = Process.Start(info) ?? throw new InvalidOperationException($"could not start {info.FileName}");
        // A crash dump goes to stderr; unread, it would fill the pipe and block the child.
        child.ErrorDataReceived += (_, _) => { };
        child.BeginErrorReadLine();
        return child;
    }

    private int? Lose(string how, string path)
    {
        Stop();
        onFailure?.Invoke($"{path} {how}: no triangle count");
        return null;
    }

    private void Stop()
    {
        if (_child is not { } child) return;
        _child = null;
        using (child)
        {
            try
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit(5000);
            }
            catch (InvalidOperationException)
            {
                // Already gone.
            }
        }
    }
}
