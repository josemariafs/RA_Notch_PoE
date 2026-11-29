using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

namespace Gili
{
    /// <summary>
    /// Minimal chat client for the local OpenCode service. It uses OpenCode's one-shot
    /// text generation endpoint with DeepSeek V4.1 Flash, so it inherits the provider
    /// credentials and configuration already present in OpenCode (no API key is stored here).
    /// When a screenshot is attached it sends it through a throwaway session, because the
    /// stateless generate endpoint only accepts text.
    /// </summary>
    class AssistantService
    {
        class ServiceConfig { public string password; }
        class ServiceInfo { public string[] urls; }
        class GenerateData { public string text; }
        class GenerateResponse { public GenerateData data; }
        class ErrorBody { public string message; public string _tag; }
        class SessionRow { public string id; }
        class SessionResponse { public SessionRow data; }
        class AiError { public string message; }
        class AiPart { public string type; public string text; }
        class AiMessage
        {
            public string type;
            public List<AiPart> content;
            public string finish;
            public AiError error;
        }
        class MessageList { public List<AiMessage> data; }
        class SearchResult { public string title; public string content; public string url; }
        class SearchData { public List<SearchResult> results; }
        class SearchResponse { public SearchData data; }

        readonly JavaScriptSerializer json = new JavaScriptSerializer();
        readonly object sync = new object();
        readonly List<string[]> turns = new List<string[]>();
        string endpoint, password;
        bool busy;

        public AssistantService()
        {
            json.MaxJsonLength = 16 * 1024 * 1024; // a base64 screenshot is well over the 2 MB default
        }

        public bool Busy { get { lock (sync) return busy; } }

        public void Clear()
        {
            lock (sync) { turns.Clear(); }
        }

        public void Ask(string prompt, string image, string windowTitle, string windowApp,
                        Action<string> done, Action<string> fail)
        {
            if (string.IsNullOrEmpty(prompt)) return;
            lock (sync)
            {
                if (busy) return;
                busy = true;
            }

            var thread = new Thread(delegate ()
            {
                string answer = null, error = null;
                try { answer = AskBlocking(prompt, image, windowTitle, windowApp); }
                catch (Exception ex) { error = ex.Message; }
                lock (sync)
                {
                    busy = false;
                    if (answer != null)
                    {
                        turns.Add(new[] { prompt, answer });
                        while (turns.Count > 6) turns.RemoveAt(0);
                    }
                }
                if (answer != null) done(answer);
                else fail(error ?? "No se pudo obtener respuesta.");
            });
            thread.IsBackground = true;
            thread.Name = "AI Assistant";
            thread.Start();
        }

        string AskBlocking(string prompt, string image, string windowTitle, string windowApp)
        {
            EnsureEndpoint();
            if (string.IsNullOrEmpty(image)) return Generate(BuildPrompt(prompt, false, null, null));

            string search = WebContext(windowTitle, windowApp, prompt);
            string window = WindowContext(windowTitle, windowApp);
            return GenerateWithImage(BuildPrompt(prompt, true, window, search), image);
        }

        string Generate(string prompt)
        {
            string url = endpoint + "/api/experimental/generate/text?location%5Bdirectory%5D=" +
                         Uri.EscapeDataString(LocationDirectory());
            var payload = new Dictionary<string, object>();
            payload["prompt"] = prompt;
            payload["model"] = ModelRef();
            string text = Request("POST", url, json.Serialize(payload), 90000);
            var parsed = json.Deserialize<GenerateResponse>(text);
            if (parsed == null || parsed.data == null || parsed.data.text == null)
                throw new Exception("OpenCode devolvió una respuesta vacía.");
            return CleanAnswer(parsed.data.text);
        }

        /// <summary>
        /// Creates a temporary session, attaches the screenshot and waits for the reply.
        /// The session is deleted afterwards so the OpenCode history stays clean.
        /// </summary>
        string GenerateWithImage(string prompt, string image)
        {
            string dir = LocationDirectory(), sessionID = null;
            try
            {
                var create = new Dictionary<string, object>();
                create["title"] = "Notch · pantalla";
                create["agent"] = "plan"; // read-only agent: this question needs no tools
                create["model"] = ModelRef();
                var location = new Dictionary<string, object>();
                location["directory"] = dir;
                create["location"] = location;
                string created = Request("POST", endpoint + "/api/session", json.Serialize(create), 20000);
                var session = json.Deserialize<SessionResponse>(created);
                if (session == null || session.data == null || string.IsNullOrEmpty(session.data.id))
                    throw new Exception("OpenCode no pudo crear la sesión.");
                sessionID = session.data.id;

                var payload = new Dictionary<string, object>();
                payload["text"] = prompt;
                var file = new Dictionary<string, object>();
                file["uri"] = image;
                file["name"] = "pantalla.jpg";
                payload["files"] = new object[] { file };
                Request("POST", endpoint + "/api/session/" + sessionID + "/prompt", json.Serialize(payload), 60000);

                var clock = Stopwatch.StartNew();
                while (clock.ElapsedMilliseconds < 150000)
                {
                    try { Request("POST", endpoint + "/api/experimental/session/" + sessionID + "/wait", "", 150000); }
                    catch (Exception) { }
                    string list = Request("GET", endpoint + "/api/session/" + sessionID + "/message?order=desc&limit=20", null, 20000);
                    string answer = ExtractAnswer(list);
                    if (answer != null) return answer;
                    Thread.Sleep(350);
                }
                throw new Exception("El modelo no respondió a tiempo.");
            }
            finally
            {
                if (sessionID != null)
                {
                    try { Request("DELETE", endpoint + "/api/session/" + sessionID, null, 8000); }
                    catch (Exception) { }
                }
            }
        }

        string ExtractAnswer(string jsonText)
        {
            var list = json.Deserialize<MessageList>(jsonText);
            if (list == null || list.data == null) return null;
            foreach (var message in list.data)
            {
                if (message == null || message.type != "assistant" || message.content == null) continue;
                var text = new StringBuilder();
                foreach (var part in message.content)
                    if (part != null && part.type == "text" && !string.IsNullOrEmpty(part.text))
                        text.AppendLine(part.text);
                string answer = text.ToString().Trim();
                if (answer.Length > 0) return answer;
                if (message.error != null && !string.IsNullOrEmpty(message.error.message))
                    throw new Exception(message.error.message);
            }
            return null;
        }

        static string WindowContext(string title, string app)
        {
            if (string.IsNullOrEmpty(title) && string.IsNullOrEmpty(app)) return null;
            var text = new StringBuilder("Ventana activa: ");
            if (!string.IsNullOrEmpty(title)) text.Append("\"" + title + "\"");
            if (!string.IsNullOrEmpty(app))
            {
                if (!string.IsNullOrEmpty(title)) text.Append(" · ");
                text.Append(app);
            }
            return text.ToString();
        }

        /// <summary>
        /// Extra context for screen questions: the model should know which game or app is in
        /// front, so it can tie the screenshot to that particular title. A quick web search
        /// adds current facts that the model's training data may not have.
        /// </summary>
        string WebContext(string title, string app, string prompt)
        {
            string basis = !string.IsNullOrEmpty(title) ? title : app;
            if (string.IsNullOrEmpty(basis)) return null;
            string query = (basis + " " + prompt).Replace("\r", " ").Replace("\n", " ").Trim();
            if (query.Length > 180) query = query.Substring(0, 180);
            try
            {
                var payload = new Dictionary<string, object>();
                payload["query"] = query;
                string url = endpoint + "/api/websearch?location%5Bdirectory%5D=" +
                             Uri.EscapeDataString(LocationDirectory());
                string text = Request("POST", url, json.Serialize(payload), 20000);
                var response = json.Deserialize<SearchResponse>(text);
                if (response == null || response.data == null || response.data.results == null) return null;
                var snippets = new StringBuilder();
                int n = 0;
                foreach (var result in response.data.results)
                {
                    if (result == null || string.IsNullOrEmpty(result.content)) continue;
                    string content = result.content.Replace("\r", " ").Replace("\n", " ").Trim();
                    if (content.Length > 320) content = content.Substring(0, 317) + "…";
                    snippets.AppendLine("- " + (string.IsNullOrEmpty(result.title) ? "" : result.title + ": ") + content);
                    if (++n >= 5) break;
                }
                return snippets.Length == 0 ? null : snippets.ToString();
            }
            catch (Exception)
            {
                // Search is only extra context; never block the answer because of it.
                if (endpoint == null) { try { EnsureEndpoint(); } catch (Exception) { } }
                return null;
            }
        }

        Dictionary<string, object> ModelRef()
        {
            var model = new Dictionary<string, object>();
            model["id"] = "deepseek-v4.1-flash";
            model["providerID"] = "opencode-go";
            return model;
        }

        string Request(string method, string url, string body, int timeout)
        {
            var request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = method;
            request.Timeout = timeout;
            request.ReadWriteTimeout = timeout;
            request.KeepAlive = false;
            request.Proxy = null;
            request.Headers["Authorization"] = "Basic " +
                Convert.ToBase64String(Encoding.UTF8.GetBytes("opencode:" + password));

            try
            {
                if (body != null)
                {
                    request.ContentType = "application/json";
                    byte[] data = Encoding.UTF8.GetBytes(body);
                    using (var stream = request.GetRequestStream()) stream.Write(data, 0, data.Length);
                }
                using (var response = (HttpWebResponse)request.GetResponse())
                using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    return reader.ReadToEnd();
            }
            catch (WebException ex)
            {
                string message = ReadError(ex);
                // A restarted service changes its port and password; rediscover on the next try.
                if (ex.Status != WebExceptionStatus.ProtocolError) { endpoint = null; password = null; }
                throw new Exception(message);
            }
        }

        string ReadError(WebException ex)
        {
            try
            {
                var response = ex.Response as HttpWebResponse;
                if (response != null)
                {
                    using (var reader = new StreamReader(response.GetResponseStream(), Encoding.UTF8))
                    {
                        string text = reader.ReadToEnd();
                        var error = json.Deserialize<ErrorBody>(text);
                        if (error != null && !string.IsNullOrEmpty(error.message)) return error.message;
                    }
                }
            }
            catch (Exception) { }
            return ex.Status == WebExceptionStatus.ConnectFailure || ex.Status == WebExceptionStatus.Timeout
                ? "No se puede conectar con OpenCode. Abre OpenCode y vuelve a intentarlo."
                : "Error al consultar OpenCode: " + ex.Message;
        }

        string CleanAnswer(string text)
        {
            string answer = (text ?? "").Trim();
            if (answer.StartsWith("Asistente:", StringComparison.OrdinalIgnoreCase))
                answer = answer.Substring(10).Trim();
            return answer;
        }

        void EnsureEndpoint()
        {
            if (!string.IsNullOrEmpty(endpoint) && !string.IsNullOrEmpty(password)) return;
            password = ReadPassword();
            string output = RunOpenCode("api get /api/info");
            int start = output.IndexOf('{'), end = output.LastIndexOf('}');
            if (start < 0 || end <= start) throw new Exception("OpenCode no devolvió su dirección local.");
            var info = json.Deserialize<ServiceInfo>(output.Substring(start, end - start + 1));
            if (info == null || info.urls == null || info.urls.Length == 0)
                throw new Exception("OpenCode no está en marcha.");
            endpoint = info.urls[0].TrimEnd('/');
        }

        string ReadPassword()
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                                       @".config\opencode\service.json");
            if (!File.Exists(path))
                throw new Exception("No encuentro la configuración local de OpenCode.");
            var config = json.Deserialize<ServiceConfig>(File.ReadAllText(path, Encoding.UTF8));
            if (config == null || string.IsNullOrEmpty(config.password))
                throw new Exception("OpenCode no tiene una sesión local válida.");
            return config.password;
        }

        string RunOpenCode(string args)
        {
            string cli = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                                      @"npm\node_modules\@opencode\cli\bin\opencode.exe");
            if (!File.Exists(cli)) throw new Exception("No encuentro OpenCode en este equipo.");
            var info = new ProcessStartInfo(cli, args);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;
            info.StandardErrorEncoding = Encoding.UTF8;
            using (var process = Process.Start(info))
            {
                if (process == null) throw new Exception("No se pudo iniciar OpenCode.");
                string output = process.StandardOutput.ReadToEnd();
                process.StandardError.ReadToEnd();
                if (!process.WaitForExit(10000))
                {
                    try { process.Kill(); } catch (Exception) { }
                    throw new Exception("OpenCode no respondió a tiempo.");
                }
                if (process.ExitCode != 0)
                    throw new Exception("OpenCode no está en marcha. Abre OpenCode y vuelve a intentarlo.");
                return output;
            }
        }

        string BuildPrompt(string prompt, bool withImage, string window, string search)
        {
            var text = new StringBuilder();
            text.AppendLine("Eres un asistente breve y útil dentro del notch de Windows. Responde en español, en texto plano y de forma concisa. No uses herramientas.");
            text.AppendLine("Máximo 2 frases cortas o 3 puntos muy breves (unas 280 letras en total). Ve directo al dato principal: no repitas la pregunta, no saludes y no añadas relleno, resúmenes ni despedidas.");
            text.AppendLine();
            if (withImage)
            {
                text.AppendLine("El usuario adjunta una captura de su pantalla actual. Úsala como contexto visual para responder.");
                if (!string.IsNullOrEmpty(window))
                    text.AppendLine("Contexto del sistema: " + window + ". Si identificas el juego o la aplicación, responde con información específica de ese título.");
                if (!string.IsNullOrEmpty(search))
                {
                    text.AppendLine();
                    text.AppendLine("Resultados de una búsqueda web relacionada (pueden estar desactualizados o no ser relevantes; úsalos solo si ayudan):");
                    text.Append(search);
                    text.AppendLine();
                }
                text.AppendLine();
            }
            lock (sync)
            {
                int from = Math.Max(0, turns.Count - 4);
                for (int i = from; i < turns.Count; i++)
                {
                    text.AppendLine("Usuario: " + turns[i][0]);
                    text.AppendLine("Asistente: " + turns[i][1]);
                }
            }
            text.AppendLine("Usuario: " + prompt);
            text.Append("Asistente:");
            return text.ToString();
        }

        static string LocationDirectory()
        {
            string dir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrEmpty(dir)) return Environment.CurrentDirectory;
            return dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        }
    }
}
