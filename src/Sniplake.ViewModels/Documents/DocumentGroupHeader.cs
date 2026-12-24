namespace Sniplake.ViewModels.Documents;

/// <summary>The header row of a group in the document list. It is not a document and cannot be selected.</summary>
public sealed class DocumentGroupHeader : DocumentRow
{
    public DocumentGroupHeader(string name, string description, int count, string color, string statusKey)
    {
        Name = name;
        Description = description;
        Count = count;
        Color = color;
        StatusKey = statusKey;
    }

    public override string Key => $"group:{StatusKey}:{Color}:{Name}";

    public override bool ShowsSameAs(DocumentRow other) =>
        other is DocumentGroupHeader header && header.Key == Key && header.Description == Description && header.Count == Count;

    public string Name { get; }

    /// <summary>What the group stands for (the purpose of a type, the meaning of a status); shown in the full view.</summary>
    public string Description { get; }

    public int Count { get; }

    public string CountText => $"· {Count}";

    /// <summary>The colour of a type group (<c>#RRGGBB</c>); empty for a status group, which uses <see cref="StatusKey"/>.</summary>
    public string Color { get; }

    /// <summary>The status of a status group, for the colour of its dot; empty for any other group.</summary>
    public string StatusKey { get; }

    public bool IsKind => Color.Length > 0;

    public bool IsStatus => StatusKey.Length > 0;

    public bool HasDescription => Description.Length > 0;

    public bool IsDraft => StatusKey == "draft";

    public bool IsEditing => StatusKey == "editing";

    public bool IsDone => StatusKey == "done";

    public bool IsOut => StatusKey == "out";

    public bool IsObsolete => StatusKey == "obsolete";
}
