using System;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;

// Server HTTP locale (http://127.0.0.1:<porta>/) che riceve i campioni del client esterno.
// POST <samplePath> -> onSample, GET /status -> onStatus, altro -> 404/405.
// Lavora su un thread separato: non tocca oggetti Unity e non dipende da Unity.
public class AttentionHttpServer
{
    // Risposta HTTP: codice e corpo JSON.
    public struct Reply
    {
        public int statusCode;
        public string json;

        public Reply(int statusCode, string json)
        {
            this.statusCode = statusCode;
            this.json = json;
        }
    }

    const int MaxBodyBytes = 64 * 1024; // dimensione massima di un campione

    readonly int port;
    readonly string samplePath;
    // Gestori forniti da AttentionDataReader
    readonly Func<string, Reply> onSample;
    readonly Func<Reply> onStatus;
    readonly Action<string> logWarning;

    HttpListener listener;
    Thread listenerThread;

    public bool IsRunning => listener != null && listener.IsListening;
    public string BaseUrl => "http://127.0.0.1:" + port + "/";

    // I gestori ricevono il testo della richiesta e restituiscono la risposta.
    public AttentionHttpServer(int port, string samplePath, Func<string, Reply> onSample, Func<Reply> onStatus,
                               Action<string> logWarning)
    {
        this.port = port;
        this.samplePath = samplePath;
        this.onSample = onSample;
        this.onStatus = onStatus;
        this.logWarning = logWarning;
    }

    // Avvia il server su un thread in background. false se non riesce (es. porta occupata).
    public bool Start(out string error)
    {
        try
        {
            listener = new HttpListener();
            // 127.0.0.1 e non "localhost", che su alcuni sistemi si risolve in IPv6 (::1).
            listener.Prefixes.Add(BaseUrl);
            listener.Start();
        }
        catch (Exception e)
        {
            listener = null;
            error = e.Message;
            return false;
        }

        listenerThread = new Thread(ListenLoop) { IsBackground = true, Name = "AttentionHttpServer" };
        listenerThread.Start();
        error = null;
        return true;
    }

    // Ferma il server, libera la porta e attende la chiusura del thread.
    public void Stop()
    {
        HttpListener current = listener;
        listener = null;
        if (current == null) return;

        try
        {
            current.Stop();  // sblocca GetContext() nel thread di ascolto
            current.Close(); // libera la porta
        }
        catch (Exception)
        {
            // gia' chiuso: niente da fare
        }

        if (listenerThread != null && listenerThread.IsAlive)
        {
            listenerThread.Join(1000);
        }
        listenerThread = null;
    }

    // Thread di ascolto: attende una richiesta alla volta e la smista.
    void ListenLoop()
    {
        while (true)
        {
            HttpListener current = listener;
            if (current == null || !current.IsListening) return;

            HttpListenerContext context;
            try
            {
                context = current.GetContext(); // attende la prossima richiesta
            }
            catch (Exception)
            {
                return; // server fermato
            }

            try
            {
                Respond(context, Route(context.Request));
            }
            catch (Exception e)
            {
                logWarning?.Invoke("[AttentionHttpServer] Errore nella gestione di una richiesta: " + e.Message);
                TryRespond(context, new Reply(500, ErrorJson("errore interno del server")));
            }
        }
    }

    // Instrada la richiesta in base a percorso e metodo.
    Reply Route(HttpListenerRequest request)
    {
        string path = request.Url.AbsolutePath.TrimEnd('/');
        string method = request.HttpMethod.ToUpperInvariant();

        if (path == "/status")
        {
            return method == "GET" ? onStatus() : new Reply(405, ErrorJson("usa GET su /status"));
        }

        if (path == samplePath.TrimEnd('/'))
        {
            if (method != "POST") return new Reply(405, ErrorJson("usa POST su " + samplePath));
            if (request.ContentLength64 > MaxBodyBytes) return new Reply(413, ErrorJson("campione troppo grande"));

            string body;
            using (StreamReader reader = new StreamReader(request.InputStream, Encoding.UTF8))
            {
                body = reader.ReadToEnd();
            }
            return onSample(body);
        }

        return new Reply(404, ErrorJson("percorso sconosciuto: " + path + " (usa POST " + samplePath + " o GET /status)"));
    }

    // Scrive la risposta JSON e chiude la connessione.
    static void Respond(HttpListenerContext context, Reply reply)
    {
        byte[] data = Encoding.UTF8.GetBytes(reply.json ?? "{}");
        HttpListenerResponse response = context.Response;
        response.StatusCode = reply.statusCode;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = data.Length;
        response.OutputStream.Write(data, 0, data.Length);
        response.OutputStream.Close();
        response.Close();
    }

    // Come Respond, ignorando gli errori (client gia' disconnesso).
    static void TryRespond(HttpListenerContext context, Reply reply)
    {
        try { Respond(context, reply); }
        catch (Exception) { /* il client ha gia' chiuso la connessione */ }
    }

    // ---------------- Utility JSON (minime, senza librerie) ----------------

    // Corpo JSON di errore.
    public static string ErrorJson(string message)
    {
        return "{\"status\":\"error\",\"message\":\"" + Escape(message) + "\"}";
    }

    // Escaping dei caratteri speciali per le stringhe JSON.
    public static string Escape(string text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        StringBuilder sb = new StringBuilder(text.Length + 8);
        foreach (char c in text)
        {
            switch (c)
            {
                case '"': sb.Append("\\\""); break;
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}
