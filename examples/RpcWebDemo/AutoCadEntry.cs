#if NANOCAD
using Teigha.Runtime;
#else
using Autodesk.AutoCAD.Runtime;
#endif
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
