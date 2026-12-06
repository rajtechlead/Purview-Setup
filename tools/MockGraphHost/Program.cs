using System.Net;
using System.Net.Http;
using PurviewCopilot.Tests.MockGraph;

if (args is ["-h"] or ["--help"])
{
    Console.WriteLine("Usage: mock-graph [--port 5005]");
    return;
}

var port = ParsePort(args);
using var listener = new HttpListener();
listener.Prefixes.Add($"http://127.0.0.1:{port}/");
listener.Start();

using var graph = new MockGraph();
using var invoker = new HttpMessageInvoker(graph);
using var stop = new CancellationTokenSource();
Console.CancelKeyPress += (_, eventArgs) =>
{
    eventArgs.Cancel = true;
    stop.Cancel();
    listener.Stop();
};

Console.WriteLine($"Mock Graph listening on http://127.0.0.1:{port}/v1.0 (Ctrl+C to stop)");
Console.WriteLine("This host is loopback-only and is not used by the app or CI.");

try
{
    while (!stop.IsCancellationRequested)
    {
        var context = await listener.GetContextAsync();
        await HandleAsync(invoker, context);
    }
}
catch (HttpListenerException) when (stop.IsCancellationRequested)
{
}

static int ParsePort(string[] args)
{
    if (args.Length == 0) return 5005;
    if (args.Length == 2 && args[0] == "--port" &&
        int.TryParse(args[1], out var port) && port is > 0 and <= 65535)
    {
        return port;
    }

    throw new ArgumentException("Usage: mock-graph [--port 5005]");
}

static async Task HandleAsync(HttpMessageInvoker invoker, HttpListenerContext context)
{
    var incoming = context.Request;
    using var request = new HttpRequestMessage(new HttpMethod(incoming.HttpMethod), incoming.Url);
    if (!string.IsNullOrEmpty(incoming.Headers["Authorization"]))
    {
        request.Headers.TryAddWithoutValidation("Authorization", incoming.Headers["Authorization"]);
    }

    if (incoming.HasEntityBody)
    {
        using var body = new MemoryStream();
        await incoming.InputStream.CopyToAsync(body);
        request.Content = new ByteArrayContent(body.ToArray());
        if (!string.IsNullOrEmpty(incoming.ContentType))
        {
            request.Content.Headers.TryAddWithoutValidation("Content-Type", incoming.ContentType);
        }
    }

    HttpResponseMessage response;
    try
    {
        response = await invoker.SendAsync(request, CancellationToken.None);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{incoming.HttpMethod} {incoming.RawUrl} -> 500 {ex.Message}");
        context.Response.StatusCode = 500;
        context.Response.Close();
        return;
    }

    using (response)
    {
        var bytes = response.Content is null
            ? Array.Empty<byte>()
            : await response.Content.ReadAsByteArrayAsync();
        context.Response.StatusCode = (int)response.StatusCode;
        context.Response.ContentType = response.Content?.Headers.ContentType?.ToString() ?? "application/json";
        context.Response.ContentLength64 = bytes.Length;
        if (bytes.Length > 0) await context.Response.OutputStream.WriteAsync(bytes);
        context.Response.Close();
        Console.WriteLine($"{incoming.HttpMethod} {incoming.RawUrl} -> {(int)response.StatusCode}");
    }
}
