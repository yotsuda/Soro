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
    // (Each call is recorded, when SORO_MCP_RECORD says where, as it was answered: an error too. See CallRecord.)
    .WithRequestFilters(f => f.AddCallToolFilter(next => Soro.Mcp.CallRecord.Calls(Soro.Mcp.BookTools.MarkFailures(next))));
// What is kept of the files books read, not used for long (see MadeFiles).
_ = Task.Run(Soro.MadeFiles.Sweep);
await builder.Build().RunAsync();
