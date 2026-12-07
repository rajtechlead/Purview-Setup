using System.Net.Http;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Extensions;
using Microsoft.Extensions.Logging;
using PurviewCopilot.Tests.MockGraph;

if (args is ["-h"] or ["--help"])
{
    Console.WriteLine("Usage: mock-graph [--port 5005]");
    return 0;
}

int port;
try
{
    port = ParsePort(args);
}
catch (ArgumentException ex)
{
    Console.Error.WriteLine(ex.Message);
    return 1;
}

var builder = WebApplication.CreateSlimBuilder();
builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.UseUrls($"http://127.0.0.1:{port}");
var app = builder.Build();

// Kestrel supplies the loopback HTTP edge; MockGraph remains the single route implementation
// shared with the tests.
using var graph = new MockGraph();
using var invoker = new HttpMessageInvoker(graph, disposeHandler: false);

app.Run(async context =>
{
    using var request = new HttpRequestMessage(
        new HttpMethod(context.Request.Method),
        context.Request.GetEncodedUrl());

    if (context.Request.Headers.Authorization is { Count: > 0 } authorization)
    {
        request.Headers.TryAddWithoutValidation("Authorization", authorization.ToArray());
    }

    if (context.Request.ContentLength is > 0)
    {
        var body = new MemoryStream();
        await context.Request.Body.CopyToAsync(body, context.RequestAborted);
        body.Position = 0;
        request.Content = new StreamContent(body);
        if (context.Request.ContentType is { } contentType)
        {
            request.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
        }
    }

    using var response = await invoker.SendAsync(request, context.RequestAborted);
    context.Response.StatusCode = (int)response.StatusCode;
    if (response.Content is { } content)
    {
        context.Response.ContentType = content.Headers.ContentType?.ToString();
        await content.CopyToAsync(context.Response.Body, context.RequestAborted);
    }
});

Console.WriteLine($"Mock Graph listening on http://127.0.0.1:{port}/v1.0 (Ctrl+C to stop)");
Console.WriteLine("This host is loopback-only and is not used by the app or CI.");
app.Run();
return 0;

static int ParsePort(string[] args)
{
    if (args.Length == 0) return 5005;
    if (args is ["--port", var value] && int.TryParse(value, out var port) && port is > 0 and <= 65535)
    {
        return port;
    }

    throw new ArgumentException("Usage: mock-graph [--port 5005]");
}
