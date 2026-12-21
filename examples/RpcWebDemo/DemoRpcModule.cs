using System;
using System.Globalization;
using System.IO;
using System.Text;
using AutoCADHttp.Http;

namespace RpcWebDemo
{
    // Both hosts run these callbacks in Drain. Only the AutoCAD entry point needs Autodesk references.
    public sealed class DemoRpcModule : IDisposable
    {
        private readonly IpcModule _module;

        public DemoRpcModule(IIpcService ipc)
        {
            _module = new IpcModule(ipc, "RpcWebDemo");
            try
            {
                _module.RegisterCommand("DEMO_ECHO_CALC", Calculate);
                _module.RegisterCommand("DEMO_CREATE_FILE", message => CreateFile(message, ipc.WidgetsDirectory));
            }
            catch
            {
                _module.Dispose();
                throw;
            }
        }

        public void Dispose() { _module.Dispose(); }

        private static IpcMessage Calculate(IpcMessage message)
        {
            var parameters = IpcJson.Parse(message.ParametersJson);
            decimal a, b;
            if (!ReadNumber(parameters, "a", out a) || !ReadNumber(parameters, "b", out b))
                return IpcMessage.CreateError(message.Id, "INVALID_PARAMETERS");
            try
            {
                return IpcMessage.CreateResponse(message.Id, "{\"sum\":" + (a + b).ToString(CultureInfo.InvariantCulture)
                    + ",\"product\":" + (a * b).ToString(CultureInfo.InvariantCulture) + "}");
            }
            catch (OverflowException) { return IpcMessage.CreateError(message.Id, "INVALID_PARAMETERS"); }
        }

        private static bool ReadNumber(IpcJson parameters, string name, out decimal number)
        {
            number = 0;
            IpcJson value;
            return parameters.Members.TryGetValue(name, out value) && value.Kind == "number" &&
                   decimal.TryParse(value.Raw, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
        }

        private static IpcMessage CreateFile(IpcMessage message, string root)
        {
            if (root == null)
                return IpcMessage.CreateError(message.Id, "WIDGETS_DISABLED");

            // No client-supplied paths. Refuse linked directories, just as the widget server does.
            string exports = Path.Combine(root, "_exports");
            if ((Directory.CreateDirectory(root).Attributes & FileAttributes.ReparsePoint) != 0 ||
                (Directory.CreateDirectory(exports).Attributes & FileAttributes.ReparsePoint) != 0)
                return IpcMessage.CreateError(message.Id, "INVALID_EXPORT_PATH");

            string path = Path.Combine(exports, "demo_test.txt");
            // Repeat clicks may reuse the sample. Never overwrite an unrelated file in a real widget tree.
            const string sample = "RpcWebDemo: DEMO_CREATE_FILE\n";
            if (File.Exists(path))
            {
                var existing = new FileInfo(path);
                if ((existing.Attributes & FileAttributes.ReparsePoint) != 0 ||
                    existing.Length != sample.Length || File.ReadAllText(path) != sample)
                    return IpcMessage.CreateError(message.Id, "EXPORT_EXISTS");
            }
            else
            {
                using (var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                using (var writer = new StreamWriter(file, new UTF8Encoding(false)))
                    writer.Write(sample);
            }
            return IpcMessage.CreateResponse(message.Id, "{\"downloadUrl\":\"/widgets/_exports/demo_test.txt\"}");
        }
    }
}
