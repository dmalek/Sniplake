using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using Sniplake.Core.Settings;
using Sniplake.Mcp;

var options = McpOptions.Parse(args);

var builder = Host.CreateApplicationBuilder(args);

// stdout belongs to the MCP protocol: all logging goes to stderr, and never contains document text.
builder.Logging.ClearProviders();
builder.Logging.AddConsole(console => console.LogToStandardErrorThreshold = LogLevel.Trace);

var context = new McpContext(options);
builder.Services.AddSingleton(context);
var session = await context.OpenAsync();

builder.Services
    .AddMcpServer(server => server.ServerInstructions = McpInstructions.Build(session.WorkspaceName))
    .WithStdioServerTransport()
    .WithRequestFilters(filters => filters.AddCallToolFilter(next => async (request, cancellationToken) =>
    {
        // Whatever the tool writes is signed with the name of the calling application (plus the profile name, read in OpenAsync).
        context.Author.SetClient(request.Server?.ClientInfo?.Name);
        var arguments = request.Params?.Arguments;
        var tool = request.Params?.Name ?? "(unknown)";
        CallToolResult? result = null;
        Exception? error = null;
        try
        {
            try
            {
                McpArrayArguments.Normalize(tool, arguments);
            }
            catch (McpException ex)
            {
                result = new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = ex.Message }] };
                return result;
            }

            result = await next(request, cancellationToken);

            // A lost project focus is told with every answer until it is put right, so the assistant cannot miss it.
            var focus = (await context.OpenAsync(CancellationToken.None)).Focus;
            if (focus.Notice is { } notice)
            {
                result.Content.Add(new TextContentBlock { Text = "Project focus: " + notice });
            }
            // A narrowed focus is told with every answer too, so the assistant does not forget it during a conversation.
            if (focus.Scope is { } scope)
            {
                result.Content.Add(new TextContentBlock { Text = "Narrowed focus: " + scope.Describe() });
            }
            return result;
        }
        catch (Exception ex)
        {
            error = ex;
            throw;
        }
        finally
        {
            // The workspace is read again so a switch in Sniplake shows in the record at once.
            var workspace = (await context.OpenAsync(CancellationToken.None)).WorkspaceName;
            McpRequestLog.Append(options.EffectiveRequestLogPath, McpRequestRecorder.Create(tool, workspace, arguments, result, error, request.Server?.ClientInfo));
        }
    }))
    .WithToolsFromAssembly();

await builder.Build().RunAsync();
