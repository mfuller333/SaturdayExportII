using System.Net;
using Microsoft.AspNetCore.DataProtection;

if (args is ["mcp"])
{
    // Protocol messages only on stdout. Do not start the browser server.
    await MemoryMcp.RunAsync(new Store("console.sqlite").ReadApproved);
    return;
}
bool testing = args is ["test"];
bool benchmarking = args is ["benchmark"];
bool isolated = testing || benchmarking;
if (testing)
{
    await Checks.Run();
    AgentChecks.Run();
    await MemoryMcpChecks.RunAsync();
    await DeadlineChecks.RunAsync();
    Budget.Test();
}

if (args is ["budget"])
{
    Budget.Run();
    return;
}

if (args is ["sensitivity"])
{
    await Sensitivity.Run();
    return;
}

if (!isolated && args.Length > 0)
{
    if (args[0] is not ("saturday" or "today" or "unknown" or "both")
        || args.Skip(1).Any(a => a is not ("--approve" or "--trace" or "--fixed")))
    {
        Console.Error.WriteLine("Use saturday|today|unknown|both [--trace] [--approve] [--fixed], test, benchmark, sensitivity, budget, mcp, or no arguments for the UI.");
        Environment.ExitCode = 2;
        return;
    }
    try
    {
        var report = await new Store("console.sqlite").Run(
            args[0], args.Contains("--approve"), args.Contains("--trace"),
            fixedChecks: args.Contains("--fixed"));
        foreach (var item in report.Evidence)
        {
            Console.WriteLine(item.TimedOut ? $"{item.Agent,-12} Timed out. No observation." :
                $"{item.Agent,-12} Thread {item.ThreadId,3}   {item.Detail}");
            if (args.Contains("--trace") && item.Trace is { } route)
            {
                Console.WriteLine($"    Goal: {route.Goal}");
                foreach (var step in route.Steps)
                    Console.WriteLine($"    {step.Tool} — {step.Reason}  {step.Observation}");
                Console.WriteLine($"    Stop: {route.StopReason}");
            }
        }
        if (args.Contains("--trace"))
            Console.WriteLine($"Overlap {report.Overlap:F1} ms including simulated I/O");
        Console.WriteLine($"Vector-only: {report.Ranking.FirstOrDefault()?.Lesson.Name ?? "none"}");
        Console.WriteLine($"Investigate first: {report.Choice}");
        Console.WriteLine($"Recommendation: {report.Advice}");
    }
    catch (Exception e) when (e is ArgumentException or InvalidOperationException)
    {
        Console.Error.WriteLine(e.Message);
        Environment.ExitCode = 2;
    }
    return;
}

var builder = WebApplication.CreateBuilder();
if (benchmarking) builder.Logging.SetMinimumLevel(LogLevel.Warning);
builder.WebHost.ConfigureKestrel(server =>
{
    server.Listen(IPAddress.Loopback, isolated ? 0 : 8765);
    server.AddServerHeader = false;
    server.Limits.MaxRequestBodySize = 8192;
});
// Only the current process needs to read the lab's antiforgery tokens.
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.SuppressXFrameOptionsHeader = true; // DENY is applied to every response below.
});
builder.Services.AddRazorPages();
string path = isolated ? Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sqlite") : "dashboard.sqlite";
builder.Services.AddSingleton(new Store(path));
var app = builder.Build();
app.UseExceptionHandler(handler => handler.Run(async context =>
{
    context.Response.StatusCode = StatusCodes.Status500InternalServerError;
    await context.Response.WriteAsync("Unable to complete the lab. Check the local console.");
}));
app.Use(async (context, next) =>
{
    var request = context.Request;
    context.Response.OnStarting(() =>
    {
        var headers = context.Response.Headers;
        headers.CacheControl = "no-store";
        headers.XFrameOptions = "DENY";
        headers.XContentTypeOptions = "nosniff";
        headers["Referrer-Policy"] = "same-origin";
        headers["Cross-Origin-Resource-Policy"] = "same-origin";
        headers.ContentSecurityPolicy = "default-src 'none'; style-src 'self'; img-src 'self'; " +
            "base-uri 'none'; frame-ancestors 'none'; form-action 'self'";
        return Task.CompletedTask;
    });
    string host = $"127.0.0.1:{context.Connection.LocalPort}";
    if (!IPAddress.Loopback.Equals(context.Connection.RemoteIpAddress) || request.Host.Value != host)
    {
        context.Response.StatusCode = StatusCodes.Status400BadRequest;
        return;
    }
    if (HttpMethods.IsPost(request.Method))
    {
        if (request.ContentLength > 8192)
        {
            context.Response.StatusCode = StatusCodes.Status413PayloadTooLarge;
            context.Response.Headers.Connection = "close";
            return;
        }
        if ((request.Headers.TryGetValue("Origin", out var origin) && origin.ToString() != $"http://{host}")
            || (request.Headers.TryGetValue("Sec-Fetch-Site", out var site) && site.ToString() != "same-origin"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }
        if (!string.Equals(request.ContentType?.Split(';')[0].Trim(),
            "application/x-www-form-urlencoded", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status415UnsupportedMediaType;
            return;
        }
    }
    else if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
    {
        context.Response.StatusCode = StatusCodes.Status405MethodNotAllowed;
        context.Response.Headers.Allow = "GET, HEAD, POST";
        return;
    }
    await next();
});
app.UseStaticFiles();
app.MapRazorPages();
if (isolated)
{
    try
    {
        await app.StartAsync();
        string url = app.Urls.Single();
        if (benchmarking)
        {
            if (!await LoadBenchmark.RunAsync(url)) Environment.ExitCode = 1;
        }
        else
        {
            await WebChecks.Run(url);
            await LoadChecks.Run(url);
        }
    }
    finally
    {
        try { await app.StopAsync(); }
        finally
        {
            await app.DisposeAsync();
            File.Delete(path);
        }
    }
}
else app.Run();
