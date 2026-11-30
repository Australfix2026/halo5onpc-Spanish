using H5SoloLauncher.Core;
using H5SoloLauncher.Core.Preparation;
using H5SoloLauncher.Core.Runtime;
using H5SoloLauncher.Services;
using H5SoloLauncher.ViewModels;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class PreparationFlowTests
{
    private static async Task<CacheViewModel> Model(IndexFixture fixture, Worker worker)
    {
        var model=new CacheViewModel(new LauncherSettingsStore(Path.Combine(fixture.Destination,"settings.json")),worker);
        model.Configure(fixture.Root,string.Empty,true,"installed-test-package");
        await model.ChooseAsync(fixture.Destination);
        return model;
    }

    [Fact]
    public async Task OneActionPreparesPlaysAndMonitorsWithoutDuplicateJobs()
    {
        using var fixture=new IndexFixture();var worker=new Worker();var model=await Model(fixture,worker);
        var job=model.PrimaryAsync();await worker.StartedPrepare.Task.WaitAsync(TimeSpan.FromSeconds(10));await model.PrimaryAsync();
        Assert.Equal(new[]{"prepare"},worker.Calls);Assert.True(model.IsWorking);Assert.False(model.CanChoose);
        worker.Prepared.SetResult(new("Ready","Ready","Prepared",PreparedId:new string('A',64)));
        await worker.StartedPlay.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(fixture.Root,worker.PlayRequest!.Locations.SourceRoot);Assert.Equal(fixture.Cache,worker.PlayRequest.Locations.CacheRoot);
        worker.Played.SetResult(new("Ready","Solo","Choose a mission",123,ProcessCreated:456));
        await worker.StartedWatch.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(model.IsWatching);Assert.False(model.IsWorking);Assert.Equal("Stop monitoring",model.PauseLabel);
        Assert.Equal(123,worker.WatchRequest!.ProcessId);Assert.Equal(456,worker.WatchRequest.ProcessCreated);
        // H5-014: the watcher gets the same Play options (it repairs the menu after a mission only with that option on).
        Assert.Equal(model.PlayOptions(),worker.WatchRequest.Campaign.Options);
        worker.Watched.SetResult(new("Exited","Game","Forge closed"));await job;
        Assert.Equal(new[]{"prepare","play","watch"},worker.Calls);
        Assert.Equal("Play",model.PrimaryLabel);Assert.True(model.CanPrimary);Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task PauseDuringPreparationNeverStartsForgeEvenIfWorkerJustFinished()
    {
        using var fixture=new IndexFixture();var worker=new Worker();var model=await Model(fixture,worker);
        var job=model.PrimaryAsync();await worker.StartedPrepare.Task.WaitAsync(TimeSpan.FromSeconds(10));var closing=model.PauseAndWaitAsync();
        Assert.True(worker.Token.IsCancellationRequested);
        worker.Prepared.SetResult(new("Ready","Ready","Prepared",PreparedId:new string('B',64)));
        await closing;await job;
        Assert.Equal(new[]{"prepare"},worker.Calls);Assert.Equal("Play",model.PrimaryLabel);Assert.False(model.IsBusy);
    }

    [Fact]
    public async Task ClosingDuringMonitoringCancelsOnlyTheMonitor()
    {
        using var fixture=new IndexFixture();var worker=new Worker();var model=await Model(fixture,worker);
        worker.Prepared.SetResult(new("Ready","Ready","Prepared",PreparedId:new string('C',64)));
        worker.Played.SetResult(new("Ready","Solo","Ready",123,ProcessCreated:456));
        var job=model.PrimaryAsync();await worker.StartedWatch.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var closing=model.PauseAndWaitAsync();Assert.True(worker.Token.IsCancellationRequested);Assert.False(closing.IsCompleted);
        worker.Watched.SetCanceled(worker.Token);await closing;await job;
        Assert.False(model.IsBusy);Assert.Contains("monitoring stopped",model.PreparationMessage);
        Assert.DoesNotContain("CAMPAIGN_MONITOR_FAILED",model.PlayDetails);
    }

    [Fact]
    public async Task PausingStartupDoesNotReportAFailureOrBeginMonitoring()
    {
        using var fixture=new IndexFixture();var worker=new Worker();var model=await Model(fixture,worker);
        worker.Prepared.SetResult(new("Ready","Ready","Prepared",PreparedId:new string('D',64)));
        var job=model.PrimaryAsync();await worker.StartedPlay.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var pausing=model.PauseAndWaitAsync();Assert.True(worker.Token.IsCancellationRequested);
        worker.Played.SetCanceled(worker.Token);await pausing;await job;
        Assert.Equal(new[]{"prepare","play"},worker.Calls);Assert.False(model.IsBusy);
        Assert.Contains("Startup paused",model.PreparationMessage);Assert.DoesNotContain("CAMPAIGN_PLAY_FAILED",model.PlayDetails);
    }

    [Fact]
    public async Task FailedPreparationKeepsDiagnosticAndDoesNotPlay()
    {
        using var fixture=new IndexFixture();var worker=new Worker();var model=await Model(fixture,worker);
        worker.Prepared.SetResult(new("Failed","Audio","Missing bank","SOURCE_BANK_MISSING","bank detail"));
        await model.PrimaryAsync();Assert.Equal(new[]{"prepare"},worker.Calls);
        Assert.Contains("SOURCE_BANK_MISSING",model.PreparationDetails);Assert.Contains("bank detail",model.Details);
        Assert.True(model.CanPrimary);Assert.False(model.IsBusy);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task EmptyLanguageBindingDoesNotEraseFailedPreparation(string? bindingValue)
    {
        using var fixture=new IndexFixture();var worker=new Worker();var model=await Model(fixture,worker);
        model.SelectedLanguage="English(US)";
        worker.Prepared.SetResult(new("Failed","Catalogue","Forge closed","FORGE_NOT_RUNNING","retained diagnostic"));
        await model.PrepareAsync();
        model.SelectedLanguage=bindingValue!;
        Assert.Equal("English(US)",model.SelectedLanguage);
        Assert.Contains("FORGE_NOT_RUNNING",model.PreparationDetails);
        Assert.Contains("retained diagnostic",model.Details);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task EmptyLanguageBindingDoesNotErasePreparedCache(string? bindingValue)
    {
        using var fixture=new IndexFixture();var worker=new Worker();var model=await Model(fixture,worker);
        model.SelectedLanguage="English(US)";
        worker.Prepared.SetResult(new("Ready","Ready","Prepared",PreparedId:new string('E',64)));
        await model.PrepareAsync();
        model.SelectedLanguage=bindingValue!;
        Assert.Equal("English(US)",model.SelectedLanguage);
        Assert.Equal("Play",model.PrimaryLabel);
    }
    [Fact]
    public async Task RealWorkerPersistsFailedPreparationResultInItsOwnedCache()
    {
        using var fixture=new IndexFixture();
        H5SoloLauncher.Core.Storage.CacheFolders.Select(fixture.Destination,fixture.Root,null);
        var result=await new IndexWorkerClient(Environment.GetEnvironmentVariable("H5SOLO_TEST_WORKER"))
            .PrepareAsync(new(fixture.Root,fixture.Cache,string.Empty,"invalid"),new Progress<IndexProgress>(_=>{}),default);
        // This real-worker test failed intermittently in full runs without leaving its reason (the build script aborted
        // before the TRX was written). Every assertion now carries the worker's own result so a recurrence explains itself.
        var worker=$"Worker result: {result.State} / {result.Phase} / {result.Code}: {result.Message}\n{result.Details}";
        Assert.True(result.State=="Failed",worker);
        var logPath=Path.Combine(fixture.Cache,"logs","index.log");
        Assert.True(File.Exists(logPath),"index.log was not written. "+worker);
        var log=File.ReadAllText(logPath);
        Assert.True(log.Contains("Preparation result:",StringComparison.Ordinal),"No preparation result in index.log. "+worker+"\nLog:\n"+log);
        Assert.True(log.Contains("\"State\":\"Failed\"",StringComparison.Ordinal),worker+"\nLog:\n"+log);
        Assert.True(result.Code is not null && log.Contains(result.Code,StringComparison.Ordinal),worker+"\nLog:\n"+log);
    }
    private sealed class Worker:IIndexWorker,IPreparationWorker,ICampaignPlayWorker,ICampaignWatchWorker
    {
        public List<string> Calls {get;}=[];
        public CancellationToken Token {get;private set;}
        public CampaignPlayRequest? PlayRequest {get;private set;}
        public CampaignWatchRequest? WatchRequest {get;private set;}
        public TaskCompletionSource<PreparationResult> Prepared {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<CampaignPlayResult> Played {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource<CampaignPlayResult> Watched {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource StartedPrepare {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource StartedPlay {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource StartedWatch {get;}=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<IndexResult> RunAsync(IndexRequest request,IProgress<IndexProgress> progress,CancellationToken cancellation)=>throw new NotSupportedException();
        public Task<PreparationResult> PrepareAsync(PrepareRequest request,IProgress<IndexProgress> progress,CancellationToken cancellation)
        {Calls.Add("prepare");Token=cancellation;StartedPrepare.SetResult();return Prepared.Task;}
        public Task<CampaignPlayResult> PlayAsync(CampaignPlayRequest request,IProgress<IndexProgress> progress,CancellationToken cancellation)
        {Calls.Add("play");Token=cancellation;PlayRequest=request;StartedPlay.SetResult();return Played.Task;}
        public Task<CampaignPlayResult> WatchAsync(CampaignWatchRequest request,IProgress<IndexProgress> progress,CancellationToken cancellation)
        {Calls.Add("watch");Token=cancellation;WatchRequest=request;StartedWatch.SetResult();return Watched.Task;}
    }
}
