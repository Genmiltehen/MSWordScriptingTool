using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using StreamJsonRpc;

namespace Md2Docx.Lsp;

internal static class Program
{
    private static async Task Main(string[] args)
    {
        var configAssembly = args
            .Where(a => a.StartsWith("--config=", StringComparison.Ordinal))
            .Select(a => a["--config=".Length..])
            .FirstOrDefault();

        // stdout целиком отдан под кадры LSP. Любые сообщения — только в stderr.
        await using var output = Console.OpenStandardOutput();
        await using var input = Console.OpenStandardInput();

        // Без BOM: первый байт stdout должен быть началом первого Content-Length.
        // CamelCase нужен DTO, у которых нет [DataContract] (например SemanticTokensOptions).
        var formatter = new JsonMessageFormatter(new UTF8Encoding(false))
        {
            JsonSerializer =
            {
                ContractResolver = new CamelCasePropertyNamesContractResolver(),
                NullValueHandling = NullValueHandling.Ignore
            }
        };
        var handler = new HeaderDelimitedMessageHandler(output, input, formatter);
        var server = new DocsrcLanguageServer(configAssembly);

        using var rpc = new JsonRpc(handler);
        rpc.AddLocalRpcTarget(server);
        server.Attach(rpc);
        rpc.StartListening();

        await rpc.Completion;
    }
}
