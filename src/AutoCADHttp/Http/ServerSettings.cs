using System;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;

namespace AutoCADHttp.Http
{
    /// <summary>HTTP settings stored next to the assembly, independent of AutoCAD and the working directory.</summary>
    public sealed class ServerSettings
    {
        public const string FileName = "AutoCADHttp.settings.json";

        /// <summary>Environment variable that overrides <c>externalIpc</c> (kept for compatibility).</summary>
        public const string ExternalIpcVariable = "ACADHTTP_EXTERNAL_IPC";

        public IPAddress Address { get; private set; }
        public int Port { get; private set; }
        public string WidgetsDirectory { get; private set; }
        public bool DirectoryIndex { get; private set; }

        /// <summary>
        /// <c>JSONView</c>: when true every accepted <c>/ipc</c> JSON is also printed to the AutoCAD command line.
        /// The file stores <c>0</c> (default, also when the field is omitted) or <c>1</c>.
        /// </summary>
        public bool JsonView { get; private set; }

        /// <summary>
        /// Effective external <c>/ipc</c> URL for outgoing messages, or null when outgoing IPC is not configured.
        /// <c>ACADHTTP_EXTERNAL_IPC</c>, when set, has priority over the optional JSON field <c>externalIpc</c>.
        /// The JSON value is validated on load; the environment value is validated when the transport starts
        /// (an invalid one only disables outgoing IPC, as before).
        /// </summary>
        public string ExternalIpc { get; private set; }

        /// <summary>Where <see cref="ExternalIpc"/> comes from: the environment variable name, the file name, or null.</summary>
        public string ExternalIpcSource { get; private set; }

        public static string FilePath
        {
            get { return Path.Combine(Path.GetDirectoryName(typeof(ServerSettings).Assembly.Location), FileName); }
        }

        public static ServerSettings Load()
        {
            return LoadFromDirectory(Path.GetDirectoryName(FilePath));
        }

        /// <summary>Load from an assembly directory. Missing files/fields retain the existing defaults.</summary>
        public static ServerSettings LoadFromDirectory(string directory)
        {
            return LoadFromDirectory(directory, Environment.GetEnvironmentVariable);
        }

        internal static ServerSettings LoadFromDirectory(string directory, Func<string, string> environment)
        {
            ServerSettings settings = LoadFile(directory);
            string external = environment(ExternalIpcVariable);
            if (!string.IsNullOrWhiteSpace(external))
            {
                settings.ExternalIpc = external.Trim();
                settings.ExternalIpcSource = ExternalIpcVariable;
            }
            return settings;
        }

        private static ServerSettings LoadFile(string directory)
        {
            directory = Path.GetFullPath(directory);
            string path = Path.Combine(directory, FileName);
            var settings = new ServerSettings
            {
                Address = IPAddress.Loopback,
                Port = LocalHttpServer.DefaultPort,
                // Compatibility for installations that configured widgets before JSON settings existed.
                WidgetsDirectory = Environment.GetEnvironmentVariable("ACADHTTP_WIDGETS_DIR")
            };
            string json;
            try
            {
                using (var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var reader = new StreamReader(file, new UTF8Encoding(false, true)))
                {
                    if (file.Length > LocalHttpServer.MaxBodyBytes)
                        throw new FormatException("Settings file is too large (maximum 1 MiB).");
                    json = reader.ReadToEnd();
                }
            }
            catch (FileNotFoundException) { return settings; }
            catch (DirectoryNotFoundException) { return settings; }
            catch (FormatException ex) { throw Invalid(path, ex.Message, ex); }
            catch (DecoderFallbackException ex) { throw Invalid(path, "Settings must be valid UTF-8.", ex); }

            try
            {
                IpcJson root = IpcJson.Parse(json);
                if (root.Kind != "object")
                    throw new FormatException("Settings must be a JSON object.");
                IpcJson field;
                if (root.Members.TryGetValue("address", out field))
                {
                    IPAddress address;
                    if (field.Kind != "string" || string.IsNullOrWhiteSpace(field.String))
                        throw new FormatException("address must be a loopback IP address or localhost.");
                    if (string.Equals(field.String, "localhost", StringComparison.OrdinalIgnoreCase))
                        address = IPAddress.Loopback;
                    else if (!IPAddress.TryParse(field.String, out address) || !IPAddress.IsLoopback(address))
                        throw new FormatException("address must be a loopback IP address or localhost.");
                    settings.Address = address;
                }
                if (root.Members.TryGetValue("port", out field))
                {
                    int port;
                    if (field.Kind != "number" || !int.TryParse(field.Raw, NumberStyles.None, CultureInfo.InvariantCulture, out port) ||
                        port < 0 || port > 65535)
                        throw new FormatException("port must be an integer from 0 to 65535.");
                    settings.Port = port;
                }
                if (root.Members.TryGetValue("directoryIndex", out field))
                {
                    if (field.Kind != "boolean")
                        throw new FormatException("directoryIndex must be a boolean.");
                    settings.DirectoryIndex = field.Raw == "true";
                }
                if (root.Members.TryGetValue("JSONView", out field))
                {
                    if (field.Kind != "number" || (field.Raw != "0" && field.Raw != "1"))
                        throw new FormatException("JSONView must be the integer 0 or 1.");
                    settings.JsonView = field.Raw == "1";
                }
                if (root.Members.TryGetValue("externalIpc", out field))
                {
                    Uri endpoint;
                    if (field.Kind != "string" && field.Kind != "null")
                        throw new FormatException("externalIpc must be a string or null.");
                    // Empty/null: outgoing IPC is not configured; the incoming server still starts.
                    if (!string.IsNullOrWhiteSpace(field.String))
                    {
                        if (!IpcOutbox.TryParseEndpoint(field.String, out endpoint))
                            throw new FormatException("externalIpc must be an absolute HTTP(S) URL with the path /ipc, " +
                                                      "for example http://127.0.0.1:5001/ipc.");
                        settings.ExternalIpc = endpoint.AbsoluteUri;
                        settings.ExternalIpcSource = FileName;
                    }
                }
                if (root.Members.TryGetValue("widgetsDirectory", out field))
                {
                    if (field.Kind != "string" && field.Kind != "null")
                        throw new FormatException("widgetsDirectory must be a string or null.");
                    // Empty/null explicitly disables widgets; an omitted field keeps the environment fallback.
                    settings.WidgetsDirectory = string.IsNullOrWhiteSpace(field.String) ? null :
                        Path.GetFullPath(Path.Combine(directory, field.String));
                }
                return settings;
            }
            catch (FormatException ex) { throw Invalid(path, ex.Message, ex); }
            catch (ArgumentException ex) { throw Invalid(path, "Invalid widgetsDirectory: " + ex.Message, ex); }
            catch (NotSupportedException ex) { throw Invalid(path, "Invalid widgetsDirectory: " + ex.Message, ex); }
        }

        private static FormatException Invalid(string path, string message, Exception inner)
        {
            return new FormatException("Invalid settings in '" + path + "': " + message, inner);
        }
    }
}
