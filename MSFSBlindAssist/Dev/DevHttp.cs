using System.Net;
using System.Net.Sockets;
using System.Text;
using MSFSBlindAssist.Utils.Logging;

namespace MSFSBlindAssist.Dev;

/// <summary>One parsed request to the developer server.</summary>
internal sealed class DevRequest
{
    public string Method { get; init; } = "GET";
    public string Path { get; init; } = "/";
    public Dictionary<string, string> Query { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> Headers { get; init; } = new(StringComparer.OrdinalIgnoreCase);
    public string Body { get; set; } = "";

    public string? Q(string name) => Query.TryGetValue(name, out var v) ? v : null;

    public bool Flag(string name) =>
        Query.TryGetValue(name, out var v) && (v == "" || v == "1" || v.Equals("true", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Parses the request line and headers (everything before the blank line). Returns null for
    /// anything that is not <c>METHOD /path HTTP/x</c>.
    /// </summary>
    public static DevRequest? ParseHead(string head)
    {
        string[] lines = head.Split("\r\n");
        string[] requestLine = lines[0].Split(' ');
        if (requestLine.Length < 3 || !requestLine[1].StartsWith('/')) return null;

        string target = requestLine[1];
        int q = target.IndexOf('?');
        string path = q < 0 ? target : target[..q];
        var query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (q >= 0)
        {
            foreach (string pair in target[(q + 1)..].Split('&', StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = pair.IndexOf('=');
                string k = Uri.UnescapeDataString((eq < 0 ? pair : pair[..eq]).Replace('+', ' '));
                string v = eq < 0 ? "" : Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
                query[k] = v;
            }
        }

        var headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 1; i < lines.Length; i++)
        {
            int colon = lines[i].IndexOf(':');
            if (colon <= 0) continue;
            headers[lines[i][..colon].Trim()] = lines[i][(colon + 1)..].Trim();
        }

        return new DevRequest
        {
            Method = requestLine[0].ToUpperInvariant(),
            Path = Uri.UnescapeDataString(path).TrimEnd('/') is { Length: > 0 } p ? p : "/",
            Query = query,
            Headers = headers,
        };
    }
}

/// <summary>A response: status code and a plain-text body, or raw bytes of a given type (a screenshot).</summary>
internal readonly record struct DevResponse(int Status, string Body, byte[]? Bytes = null, string? ContentType = null)
{
    public static DevResponse Ok(string body) => new(200, body.EndsWith('\n') || body.Length == 0 ? body : body + "\n");
    public static DevResponse Error(int status, string message) => new(status, "error: " + message + "\n");
    public static DevResponse Binary(byte[] bytes, string contentType) => new(200, "", bytes, contentType);
}

/// <summary>
/// Minimal loopback HTTP/1.1 server on a raw <see cref="TcpListener"/>: request line, headers,
/// a Content-Length body, one plain-text response, connection closed. A raw listener rather than
/// <c>HttpListener</c> so no http.sys URL reservation or admin rights are needed. It binds the
/// loopback address only and is a developer tool, not a hardened server; the security checks
/// (token, Origin, Host) live in <see cref="DevAccess"/>.
/// </summary>
internal sealed class DevHttpServer
{
    private const int MaxHeadBytes = 64 * 1024;
    private const int MaxBodyBytes = 4 * 1024 * 1024;

    private readonly Func<DevRequest, DevResponse> _handler;
    private readonly TcpListener _listener;
    private Thread? _thread;
    private volatile bool _running;

    public DevHttpServer(int port, Func<DevRequest, DevResponse> handler)
    {
        _handler = handler;
        _listener = new TcpListener(IPAddress.Loopback, port);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public void Start()
    {
        _listener.Start();
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "MSFSBA dev server" };
        _thread.Start();
    }

    public void Stop()
    {
        _running = false;
        try { _listener.Stop(); } catch { }
    }

    private void Loop()
    {
        while (_running)
        {
            TcpClient? client = null;
            try
            {
                client = _listener.AcceptTcpClient();
                // One request at a time is plenty for a single developer driver, but a slow
                // request (a UI call waiting on a busy UI thread) must not block the next
                // /speech poll, so each connection gets its own pool work item.
                var c = client;
                client = null;
                ThreadPool.QueueUserWorkItem(_ => Serve(c));
            }
            catch (Exception ex)
            {
                if (_running) Log.Warn("DevServer", $"accept failed: {ex.Message}");
            }
            finally
            {
                client?.Dispose();
            }
        }
    }

    private void Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 15000;
                var stream = client.GetStream();
                var data = new List<byte>();
                var buf = new byte[8192];
                int headEnd;
                while ((headEnd = IndexOfHeadEnd(data)) < 0)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n <= 0) return;
                    data.AddRange(buf.AsSpan(0, n).ToArray());
                    if (data.Count > MaxHeadBytes) { Write(stream, DevResponse.Error(400, "request head too large")); return; }
                }

                var request = DevRequest.ParseHead(Encoding.ASCII.GetString(data.ToArray(), 0, headEnd));
                if (request == null) { Write(stream, DevResponse.Error(400, "bad request line")); return; }

                int length = 0;
                if (request.Headers.TryGetValue("Content-Length", out var cl)) int.TryParse(cl, out length);
                if (length < 0 || length > MaxBodyBytes) { Write(stream, DevResponse.Error(413, "body too large")); return; }
                int bodyStart = headEnd + 4;
                while (data.Count - bodyStart < length)
                {
                    int n = stream.Read(buf, 0, buf.Length);
                    if (n <= 0) break;
                    data.AddRange(buf.AsSpan(0, n).ToArray());
                }
                int have = Math.Min(length, data.Count - bodyStart);
                request.Body = have > 0 ? Encoding.UTF8.GetString(data.ToArray(), bodyStart, have) : "";

                DevResponse response;
                try { response = _handler(request); }
                catch (Exception ex) { response = DevResponse.Error(500, ex.ToString()); }
                Write(stream, response);
            }
            catch (Exception ex)
            {
                Log.Debug("DevServer", $"connection failed: {ex.Message}");
            }
        }
    }

    private static int IndexOfHeadEnd(List<byte> d)
    {
        for (int i = 0; i + 3 < d.Count; i++)
            if (d[i] == 13 && d[i + 1] == 10 && d[i + 2] == 13 && d[i + 3] == 10) return i;
        return -1;
    }

    private static void Write(NetworkStream stream, DevResponse response)
    {
        byte[] body = response.Bytes ?? Encoding.UTF8.GetBytes(response.Body);
        string type = response.ContentType ?? "text/plain; charset=utf-8";
        string reason = response.Status switch { 200 => "OK", 400 => "Bad Request", 401 => "Unauthorized", 403 => "Forbidden", 404 => "Not Found", 413 => "Payload Too Large", _ => "Error" };
        string head = $"HTTP/1.1 {response.Status} {reason}\r\nContent-Type: {type}\r\n"
                    + $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n";
        byte[] headBytes = Encoding.ASCII.GetBytes(head);
        stream.Write(headBytes, 0, headBytes.Length);
        stream.Write(body, 0, body.Length);
        stream.Flush();
    }
}

/// <summary>
/// Who may talk to the developer server. Binding loopback keeps other machines out; these checks
/// keep out a web page in a browser on THIS machine, which can send a plain POST to
/// <c>127.0.0.1</c> without asking anyone. A browser always sends <c>Origin</c> on such a
/// request and cannot add the token header without a CORS preflight this server never answers,
/// and the Host check stops a DNS-rebinding page posing as loopback.
/// </summary>
internal static class DevAccess
{
    public const string TokenHeader = "X-Dev-Token";

    /// <summary>Null when the request may proceed, otherwise the refusal to send.</summary>
    public static DevResponse? Check(DevRequest request, string token, bool tokenRequired)
    {
        if (request.Headers.ContainsKey("Origin"))
            return DevResponse.Error(403, "requests from a browser page are refused");

        if (request.Headers.TryGetValue("Host", out var host))
        {
            string h = host;
            if (h.StartsWith('['))
            {
                int end = h.IndexOf(']');
                h = end > 0 ? h[1..end] : h[1..];
            }
            else if (h.Contains(':'))
            {
                h = h[..h.LastIndexOf(':')];
            }
            if (!(h.Equals("127.0.0.1") || h.Equals("localhost", StringComparison.OrdinalIgnoreCase) || h.Equals("::1")))
                return DevResponse.Error(403, "Host must be 127.0.0.1 or localhost");
        }

        if (tokenRequired)
        {
            if (!request.Headers.TryGetValue(TokenHeader, out var given) || !FixedTimeEquals(given, token))
                return DevResponse.Error(401, $"missing or wrong {TokenHeader} header (the token is in the dev folder's devserver.token)");
        }
        return null;
    }

    private static bool FixedTimeEquals(string a, string b) =>
        System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            Encoding.UTF8.GetBytes(a), Encoding.UTF8.GetBytes(b));
}
