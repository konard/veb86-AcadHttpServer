using System;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using AutoCADHttp.Http;
using RpcWebDemo;
using Xunit;
#if NANOCAD
using Application = HostMgd.ApplicationServices.Application;
#else
using Application = Autodesk.AutoCAD.ApplicationServices.Core.Application;
#endif

namespace AutoCADHttp.Tests
{
    // One lifecycle per process, as in AutoCAD. The server, settings, module and HTTP calls are real.
    public class RpcPluginTests
    {
        [Fact]
        public async Task Plugin_StartIdleStopRestartAndUnload()
        {
            var plugin = new HttpServerPlugin();
            var module = new AutoCadEntry();
            var ipc = (IpcService)HttpServerPlugin.Ipc;
            string folder = "widgets-" + Guid.NewGuid().ToString("N");
            string root = Path.Combine(Path.GetDirectoryName(ServerSettings.FilePath), folder);
            using (var file = new FileStream(ServerSettings.FilePath, FileMode.CreateNew, FileAccess.Write))
            using (var writer = new StreamWriter(file))
                writer.Write("{\"port\":0,\"directoryIndex\":true,\"widgetsDirectory\":\"" + folder + "\"}");
            try
            {
                plugin.Initialize();
                module.Initialize();
                Assert.Null(ipc.ListeningPort);
                plugin.HttpStart();
                plugin.HttpStatus();
                Assert.True(ipc.ListeningPort > 0);
                Assert.Equal(root, ipc.WidgetsDirectory);
                string url = "http://127.0.0.1:" + ipc.ListeningPort + "/";
                Assert.Contains(CommandLineLog.Lines, line => line.StartsWith("Server started: " + url));
                Assert.Contains("Port: " + ipc.ListeningPort, CommandLineLog.Lines);
                using (var http = new HttpClient(new HttpClientHandler { UseProxy = false })
                       { BaseAddress = new Uri(url), Timeout = TimeSpan.FromSeconds(8) })
                {
                    var ping = await http.GetStringAsync("ping");
#if NANOCAD
                    Assert.Contains("\"application\":\"nanoCAD\",\"version\":\"24\"", ping);
#else
                    Assert.Contains("\"application\":\"AutoCAD\",\"version\":\"2021\"", ping);
#endif
                    var calc = await Rpc(http, ipc, "DEMO_ECHO_CALC", "{\"a\":2.5,\"b\":-3}");
                    Assert.Equal("{\"sum\":-0.5,\"product\":-7.5}", calc.ResultJson);
                    Assert.Equal("INVALID_PARAMETERS", (await Rpc(http, ipc, "DEMO_ECHO_CALC", "{}")).ErrorCode);
                    var export = await Rpc(http, ipc, "DEMO_CREATE_FILE", "{}");
                    Assert.Equal("{\"downloadUrl\":\"/widgets/_exports/demo_test.txt\"}", export.ResultJson);
                    Assert.Equal("RpcWebDemo: DEMO_CREATE_FILE\n", await http.GetStringAsync("widgets/_exports/demo_test.txt"));
                    Assert.Equal("ok", (await Rpc(http, ipc, "DEMO_CREATE_FILE", "{}")).Status);
                    File.WriteAllText(Path.Combine(root, "_exports", "demo_test.txt"), "keep");
                    Assert.Equal("EXPORT_EXISTS", (await Rpc(http, ipc, "DEMO_CREATE_FILE", "{}")).ErrorCode);
                    File.WriteAllText(Path.Combine(root, "index.html"), "index");
                    Assert.Equal("index", await http.GetStringAsync("widgets/"));
                }

                var command = IpcMessage.CreateCommand("pending", "DEMO_CREATE_FILE");
                var pending = ipc.ExecuteCommandAsync(command, TimeSpan.FromSeconds(5));
                plugin.HttpStop();
                await Assert.ThrowsAsync<IpcTransportStoppedException>(() => pending);
                Assert.Null(ipc.ListeningPort);
                Assert.Null(ipc.WidgetsDirectory);
                plugin.HttpStart();
                var afterRestart = ipc.ExecuteCommandAsync(command, TimeSpan.FromSeconds(5));
                Application.RaiseIdle();
                Assert.Equal("EXPORT_EXISTS", (await afterRestart).ErrorCode);
                Assert.Equal("keep", File.ReadAllText(Path.Combine(root, "_exports", "demo_test.txt")));
                pending = ipc.ExecuteCommandAsync(command, TimeSpan.FromSeconds(5));
                plugin.Terminate();
                await Assert.ThrowsAsync<IpcTransportStoppedException>(() => pending);
            }
            finally
            {
                module.Terminate();
                plugin.Terminate();
                File.Delete(ServerSettings.FilePath);
                if (Directory.Exists(root)) Directory.Delete(root, true);
            }
        }

        private static async Task<IpcMessage> Rpc(HttpClient http, IpcService ipc, string command, string parameters)
        {
            var message = IpcMessage.CreateCommand("browser", command, parameters);
            using (var content = new StringContent(message.Json, Encoding.UTF8, "application/json"))
            {
                var response = http.PostAsync("rpc", content);
                await HttpTestHelpers.WaitFor(() => !ipc.Incoming.IsEmpty);
                Assert.False(response.IsCompleted);
                Application.RaiseIdle();
                using (var reply = await response)
                {
                    Assert.Equal(HttpStatusCode.OK, reply.StatusCode);
                    return IpcMessage.Parse(await reply.Content.ReadAsStringAsync());
                }
            }
        }
    }
}

// Replace only host calls. Production projects compile against each CAD API.
namespace AutoCADHttp
{
    internal static class CommandLineLog
    {
        public static readonly ConcurrentQueue<string> Lines = new ConcurrentQueue<string>();
        public static void Write(string line) { Lines.Enqueue(line); }
        public static void Post(string line) { Lines.Enqueue(line); }
        public static void Attach() { }
        public static void Detach() { }
    }
}

#if NANOCAD
namespace HostMgd.ApplicationServices
#else
namespace Autodesk.AutoCAD.ApplicationServices.Core
#endif
{
    internal static class Application
    {
        public static Version Version => new Version(24, 0);
        public static event EventHandler Idle;
        public static void RaiseIdle() { Idle?.Invoke(null, EventArgs.Empty); }
    }
}

#if NANOCAD
namespace Teigha.Runtime
#else
namespace Autodesk.AutoCAD.Runtime
#endif
{
    public interface IExtensionApplication { void Initialize(); void Terminate(); }
    internal enum CommandFlags { Modal }
    [AttributeUsage(AttributeTargets.Assembly, AllowMultiple = true)]
    internal class ExtensionApplicationAttribute : Attribute { public ExtensionApplicationAttribute(Type type) { } }
    internal class CommandClassAttribute : Attribute { public CommandClassAttribute(Type type) { } }
    internal class CommandMethodAttribute : Attribute { public CommandMethodAttribute(string name, CommandFlags flags) { } }
}
