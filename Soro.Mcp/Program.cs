using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

var builder = Host.CreateApplicationBuilder(args);
// stdout carries the protocol: logs go to stderr.
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);
builder.Services
    .AddMcpServer(o => o.ServerInstructions = Soro.Mcp.BookTools.Instructions)
    .WithStdioServerTransport()
    .WithToolsFromAssembly();
// What is kept of the files books read, not used for long (see MadeFiles).
_ = Task.Run(Soro.MadeFiles.Sweep);
await builder.Build().RunAsync();
