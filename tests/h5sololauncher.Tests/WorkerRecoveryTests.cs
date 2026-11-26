using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Storage;
using H5SoloLauncher.Services;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class WorkerRecoveryTests
{
    [Fact]
    public async Task KilledWorkerLeavesCheckpointsThatAnotherWorkerCanResume()
    {
        using var f = new IndexFixture(); CacheFolders.Select(f.Destination, f.Root, null);
        for (var i = 0; i < 1000; i++) f.Write($"__cms__/recovery/{i:D4}.mapinfo", [1, 2, 3]);
        var executable = Environment.GetEnvironmentVariable("H5SOLO_TEST_WORKER") ?? Path.Combine(AppContext.BaseDirectory, "h5sololauncher.Worker.exe");
        var name = "h5solo-" + Guid.NewGuid().ToString("N");
        // This test failed intermittently in full runs without leaving its reason. Record where the time goes so that a
        // recurrence reports which step was slow or failed instead of a bare timeout.
        var steps = new StringBuilder(); var clock = Stopwatch.StartNew();
        void Step(string text) => steps.Append($"{clock.Elapsed.TotalSeconds:N1}s {text}\n");
        using var pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        var start = new ProcessStartInfo(executable) { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden };
        start.ArgumentList.Add("--pipe"); start.ArgumentList.Add(name);
        using var child = Process.Start(start)!;
        Step("first worker started");
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            try
            {
                await pipe.WaitForConnectionAsync(timeout.Token); Step("connected");
                using var reader = new StreamReader(pipe, Encoding.UTF8, leaveOpen: true);
                using var writer = new StreamWriter(pipe, new UTF8Encoding(false), leaveOpen: true) { AutoFlush = true };
                Assert.Equal("hello", JsonSerializer.Deserialize<WorkerMessage>((await reader.ReadLineAsync(timeout.Token))!)!.Type);
                await writer.WriteLineAsync(JsonSerializer.Serialize(new WorkerMessage("index", Request: new(f.Root, f.Cache))));
                Step("index requested");
                while (true)
                {
                    var message = JsonSerializer.Deserialize<WorkerMessage>((await reader.ReadLineAsync(timeout.Token))!)!;
                    Assert.NotEqual("result", message.Type);
                    if (message.Progress?.Completed > 0) { Step($"first checkpoint reported ({message.Progress.Completed})"); break; }
                }
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            { Assert.Fail("The first worker did not report a checkpoint within 20 s.\n" + steps); }
            child.Kill(); await child.WaitForExitAsync(timeout.Token); Step("first worker killed");
        }
        finally
        {
            if (!child.HasExited) { child.Kill(); await child.WaitForExitAsync(); }
        }
        var reused = 0;
        var result = await new IndexWorkerClient(executable).RunAsync(new(f.Root, f.Cache),
            new Callback(p => reused = Math.Max(reused, p.Reused)), default);
        Step($"second worker finished: {result.State}");
        var report = $"Result: {result.State} / {result.Code}: {result.Message}\n{result.Details}\nReused: {reused}\n{steps}";
        Assert.True(result.State == "Indexed", report);
        Assert.True(reused > 0, report);
        Assert.True(result.Summary!.Files == 1007, report);
    }

    private sealed class Callback(Action<IndexProgress> callback) : IProgress<IndexProgress>
    { public void Report(IndexProgress value) => callback(value); }
}
