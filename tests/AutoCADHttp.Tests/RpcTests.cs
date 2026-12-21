using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AutoCADHttp.Http;
using Xunit;

namespace AutoCADHttp.Tests
{
    public class RpcTests
    {
        private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
        private static readonly IpcMessage Command = IpcMessage.CreateCommand("same-id", "TEST");

        [Fact]
        public async Task Drain_InterleavesRpcAndIpc_OnlyIpcUsesOutbox_EvenWithSameEnvelope()
        {
            var logs = new List<string>();
            using (var service = new IpcService(logs.Add))
            {
                var results = new List<IpcMessage>();
                int thread = Thread.CurrentThread.ManagedThreadId;
                service.RegisterCommand("Demo", "test", m =>
                {
                    Assert.Equal(thread, Thread.CurrentThread.ManagedThreadId);
                    var reply = IpcMessage.CreateResponse(m.Id);
                    results.Add(reply);
                    return reply;
                });
                var first = service.ExecuteCommandAsync(Command, Wait);
                service.Incoming.Enqueue(Command);
                var second = service.ExecuteCommandAsync(Command, Wait);
                Assert.False(first.IsCompleted);
                Assert.Empty(results);
                Assert.Equal(2, service.Drain(2));
                Assert.Equal(2, results.Count);
                Assert.False(second.IsCompleted);
                Assert.Equal(1, service.Drain());
                Assert.Same(results[0], await first);
                Assert.Same(results[2], await second);
                // No external transport: every attempted send produces a rejection log.
                Assert.Contains("outgoing same-id", Assert.Single(logs));
            }
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task Shutdown_FaultsAllWaitingCalls_WithoutRunningThemOnRestart(bool dispose)
        {
            using (var service = new IpcService())
            {
                int calls = 0;
                service.RegisterCommand("Demo", "TEST", m => { calls++; return IpcMessage.CreateResponse(m.Id); });
                var first = service.ExecuteCommandAsync(Command, Wait);
                var second = service.ExecuteCommandAsync(Command, Wait);
                if (dispose)
                    service.Dispose();
                else
                    await service.StopTransport();
                await Assert.ThrowsAsync<IpcTransportStoppedException>(() => first);
                await Assert.ThrowsAsync<IpcTransportStoppedException>(() => second);
                service.Drain();
                Assert.Equal(0, calls);
            }
        }

        [Fact]
        public async Task CancellationAndTimeout_SkipUndispatchedCommands()
        {
            using (var service = new IpcService())
            using (var stop = new CancellationTokenSource())
            {
                int calls = 0;
                service.RegisterCommand("Demo", "TEST", m => { calls++; return IpcMessage.CreateResponse(m.Id); });
                var task = service.ExecuteCommandAsync(Command, Wait, stop.Token);
                stop.Cancel();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
                await Assert.ThrowsAsync<TimeoutException>(() => service.ExecuteCommandAsync(Command, TimeSpan.FromMilliseconds(20)));
                service.Drain();
                Assert.Equal(0, calls);
            }
        }

        [Theory]
        [InlineData("GET", "application/json", "", 405)]
        [InlineData("POST", "text/plain", "{}", 415)]
        [InlineData("POST", "application/json", "{", 400)]
        [InlineData("POST", "application/json", "{\"id\":\"1\",\"type\":\"command\",\"command\":\"TEST\"}", 400)]
        [InlineData("POST", "application/json", "{\"id\":\"1\",\"type\":\"event\",\"event\":\"E\",\"parameters\":{}}", 400)]
        [InlineData("POST", "application/json", "{\"id\":\"1\",\"type\":\"response\",\"status\":\"ok\",\"result\":{}}", 400)]
        public async Task Rpc_RejectsInvalidRequestsBeforeQueueing(string method, string contentType, string body, int expected)
        {
            using (var service = new IpcService())
            {
                var router = new ApiRouter("App", "1", service.Incoming, null, service);
                var headers = new Dictionary<string, string> { { "Content-Type", contentType } };
                var response = await router.HandleAsync(new HttpRequestInfo(method, "/rpc", "HTTP/1.1", headers, body));
                Assert.Equal(expected, response.StatusCode);
                Assert.Empty(service.Incoming);
            }
        }

        [Theory]
        [InlineData("UNKNOWN_COMMAND")]
        [InlineData("COMMAND_FAILED")]
        public async Task Rpc_ReturnsCorrelatedHandlerErrorsWithHttp200(string code)
        {
            using (var service = new IpcService())
            {
                if (code == "COMMAND_FAILED")
                    service.RegisterCommand("Demo", "TEST", m => { throw new Exception(); });
                var router = new ApiRouter("App", "1", service.Incoming, null, service);
                var headers = new Dictionary<string, string> { { "Content-Type", "application/json; charset=utf-8" } };
                var task = router.HandleAsync(new HttpRequestInfo("POST", "/rpc", "HTTP/1.1", headers, Command.Json));
                service.Drain();
                var response = await task;
                Assert.Equal(200, response.StatusCode);
                Assert.Equal(IpcMessage.CreateError(Command.Id, code).Json, response.Body);
            }
        }

        [Fact]
        public async Task NoDrain_RealHttpReturns504BeforeSocketDeadline()
        {
            using (var service = new IpcService())
            using (var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromSeconds(12) })
            {
                var router = new ApiRouter("App", "1", service.Incoming, null, service);
                using (var server = new LocalHttpServer(IPAddress.Loopback, 0, router.HandleAsync, null))
                {
                    server.Start();
                    using (var body = new StringContent(Command.Json, Encoding.UTF8, "application/json"))
                    using (var response = await client.PostAsync(server.BaseUrl + "rpc", body))
                    {
                        Assert.Equal(HttpStatusCode.GatewayTimeout, response.StatusCode);
                        Assert.Equal(IpcMessage.CreateError(Command.Id, "RPC_TIMEOUT").Json, await response.Content.ReadAsStringAsync());
                    }
                }
            }
        }
    }
}
