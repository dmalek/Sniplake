using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Sniplake.Mcp;

namespace Sniplake.Mcp.Tests;

/// <summary>
/// The Core objects the server uses also have methods that delete, move or rewrite things. The server relies on never
/// calling them; this test reads the compiled server and fails if any such call appears.
/// </summary>
public class ArchitectureTests
{
    // Type name in Sniplake.Core -> methods the server must not call. Remove an entry only together with a plan step
    // that needs it. SaveAsync is allowed since create_document (MCP3); IDocumentFolderService.CreateAsync since create_folder;
    // DocumentService stays out because it creates folders.
    private static readonly Dictionary<string, string[]> Forbidden = new()
    {
        ["IDocumentRepository"] = ["DeleteAsync", "MoveAsync", "RenameAsync"],
        ["DocumentRepository"] = ["DeleteAsync", "MoveAsync", "RenameAsync"],
        ["ITemplateService"] = ["DeleteTemplateAsync", "SaveTextAsync", "CreateTemplateAsync", "RenameTemplateAsync"],
        ["TemplateService"] = ["DeleteTemplateAsync", "SaveTextAsync", "CreateTemplateAsync", "RenameTemplateAsync"],
        ["IDocumentFolderService"] = ["EnsureAsync", "RenameAsync", "MoveAsync", "DeleteAsync"],
        ["DocumentFolderService"] = ["EnsureAsync", "RenameAsync", "MoveAsync", "DeleteAsync"],
        ["FolderTemplateAssignments"] = ["SetAsync", "MoveAsync", "RemoveAsync", "RemoveTemplateAsync"],
        ["DocumentService"] = ["CreateAsync", "RenameAsync", "MoveAsync", "DeleteAsync"],
    };

    // Types the server must never even mention: the settings are only read, by its own reader; sharing links are only the user's.
    private static readonly string[] ForbiddenTypes = ["SettingsService", "ISettingsService", "PlaceholderValueStore", "ShareLinkStore", "SharedPageService"];

    [Fact]
    public void Server_never_calls_destructive_core_methods()
    {
        var problems = new List<string>();
        using var reader = OpenServerMetadata();
        var metadata = reader.GetMetadataReader();

        foreach (var handle in metadata.MemberReferences)
        {
            var member = metadata.GetMemberReference(handle);
            if (member.Parent.Kind != HandleKind.TypeReference)
            {
                continue;
            }

            var type = metadata.GetTypeReference((TypeReferenceHandle)member.Parent);
            if (metadata.GetString(type.Namespace).StartsWith("Sniplake.Core", StringComparison.Ordinal) is false)
            {
                continue;
            }

            var typeName = metadata.GetString(type.Name);
            var methodName = metadata.GetString(member.Name);
            if (Forbidden.TryGetValue(typeName, out var methods) && (methods.Contains("*") || methods.Contains(methodName)))
            {
                problems.Add($"{typeName}.{methodName}");
            }
        }

        Assert.True(problems.Count == 0, "Sniplake.Mcp calls: " + string.Join(", ", problems));
    }

    [Fact]
    public void Server_never_mentions_forbidden_types()
    {
        var problems = new List<string>();
        using var reader = OpenServerMetadata();
        var metadata = reader.GetMetadataReader();

        foreach (var handle in metadata.TypeReferences)
        {
            var type = metadata.GetTypeReference(handle);
            var name = metadata.GetString(type.Name);
            if (ForbiddenTypes.Contains(name))
            {
                problems.Add($"{metadata.GetString(type.Namespace)}.{name}");
            }
        }

        Assert.True(problems.Count == 0, "Sniplake.Mcp mentions: " + string.Join(", ", problems));
    }

    private static PEReader OpenServerMetadata() =>
        new(File.OpenRead(typeof(McpContext).Assembly.Location));
}
