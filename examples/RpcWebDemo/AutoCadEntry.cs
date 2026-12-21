using Autodesk.AutoCAD.Runtime;
using AutoCADHttp;

[assembly: ExtensionApplication(typeof(RpcWebDemo.AutoCadEntry))]

namespace RpcWebDemo
{
    public sealed class AutoCadEntry : IExtensionApplication
    {
        private DemoRpcModule _module;

        public void Initialize()
        {
            _module = new DemoRpcModule(HttpServerPlugin.Ipc);
        }

        public void Terminate()
        {
            _module?.Dispose();
        }
    }
}
