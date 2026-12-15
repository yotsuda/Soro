using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// A book made by soro_proposeBook is opened in VS Code, by its command on the PATH (not with SORO_NO_OPEN=1).
if (Environment.GetEnvironmentVariable("SORO_NO_OPEN") != "1") Soro.Mcp.BookTools.OpenInCode = "code";
var builder = Host.CreateApplicationBuilder(args);
// stdout carries the protocol: logs go to stderr.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services
    .AddMcpServer(o => o.ServerInstructions = Soro.Mcp.BookTools.Instructions)
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    // (A call that did not do what it was asked answers with `isError`: see BookTools.Failed.)
    .WithRequestFilters(f => f.AddCallToolFilter(Soro.Mcp.BookTools.MarkFailures));
// What is kept of the files books read, not used for long (see MadeFiles).
_ = Task.Run(Soro.MadeFiles.Sweep);
await builder.Build().RunAsync();
