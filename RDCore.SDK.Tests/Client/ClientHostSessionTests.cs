using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using RDCore.SDK.Client;
using RDCore.SDK.Server;

namespace RDCore.Tests.Client;

/// <summary>
/// The teardown of a language client host: whatever the session does, and however it ends, the host is asked to stop and the client shuts its child
/// server down, in that order. <see cref="RDCoreLanguageClientHost{TApp}.AfterAppRunAsync"/> is protected, and <see cref="AppHost{TApp}.RunAsync"/>
/// the only way in, which starts a whole platform; the host here only opens the entry point.
/// </summary>
[TestClass]
public sealed class ClientHostSessionTests
{
    private sealed class Host(Func<CancellationToken, Task>? session = null) : RDCoreLanguageClientHost<IRDCoreClientApp>
    {
        public Task AfterRunAsync(IServiceProvider provider) => AfterAppRunAsync(provider);

        public void Cancel() => ProcessTokenSource.Cancel();

        protected override Task RunSessionAsync(IServiceProvider provider, CancellationToken stopping)
            => session is null ? base.RunSessionAsync(provider, stopping) : session(stopping);
    }

    private sealed class Services
    {
        public readonly List<string> Calls = [];
        public readonly CancellationTokenSource Stopping = new();
        public readonly IServiceProvider Provider;

        public Services()
        {
            var lifetime = Substitute.For<IHostApplicationLifetime>();
            lifetime.ApplicationStopping.Returns(Stopping.Token);
            lifetime.When(it => it.StopApplication()).Do(_ => Calls.Add("stop"));

            var app = Substitute.For<IRDCoreClientApp>();
            app.ShutdownAsync().Returns(_ =>
            {
                Calls.Add("shutdown");
                return Task.CompletedTask;
            });

            Provider = new ServiceCollection().AddSingleton(lifetime).AddSingleton(app).BuildServiceProvider();
        }
    }

    [TestMethod]
    public async Task WhenTheSessionEnds_TheHostIsStopped_ThenTheChildServerShutDown()
    {
        var services = new Services();

        await new Host(_ => Task.CompletedTask).AfterRunAsync(services.Provider);

        CollectionAssert.AreEqual(new[] { "stop", "shutdown" }, services.Calls);
    }

    [TestMethod]
    public async Task WhenTheSessionFaults_TheTeardownRuns_AndTheFaultReachesTheCaller()
    {
        var services = new Services();
        var fault = new InvalidOperationException("the session failed");

        var thrown = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            () => new Host(_ => Task.FromException(fault)).AfterRunAsync(services.Provider));

        Assert.AreSame(fault, thrown);
        CollectionAssert.AreEqual(new[] { "stop", "shutdown" }, services.Calls);
    }

    [TestMethod]
    public async Task TheSession_IsGivenTheTokenOfTheHostStopping()
    {
        var services = new Services();
        CancellationToken given = default;

        await new Host(stopping =>
        {
            given = stopping;
            return Task.CompletedTask;
        }).AfterRunAsync(services.Provider);

        Assert.AreEqual(services.Stopping.Token, given);
    }

    [TestMethod]
    public async Task TheDefaultSession_WaitsForTheHostToStop_ThenTearsDown()
    {
        var services = new Services();

        var running = new Host().AfterRunAsync(services.Provider);
        Assert.IsFalse(running.IsCompleted, "a client with no session of its own stays up until it is asked to stop");
        CollectionAssert.AreEqual(Array.Empty<string>(), services.Calls);

        await services.Stopping.CancelAsync();
        await running.WaitAsync(TimeSpan.FromSeconds(30));

        CollectionAssert.AreEqual(new[] { "stop", "shutdown" }, services.Calls);
    }

    [TestMethod]
    public async Task TheDefaultSession_AlsoEndsWhenTheProcessIsCancelled()
    {
        var services = new Services();
        var host = new Host();

        var running = host.AfterRunAsync(services.Provider);
        host.Cancel();
        await running.WaitAsync(TimeSpan.FromSeconds(30));

        CollectionAssert.AreEqual(new[] { "stop", "shutdown" }, services.Calls);
    }
}
