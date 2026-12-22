using System.Globalization;
using System.Text;
using Sniplake.Core.Models;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.EventEmitters;

namespace Sniplake.Core.Storage;

/// <summary>Converts between document file text (YAML header + Markdown body) and <see cref="Document"/>.</summary>
public sealed class DocumentSerializer
{
    private const string Delimiter = "---";
    private const string DateFormat = "yyyy-MM-ddTHH:mm:ss";

    private static readonly IDeserializer Deserializer = new DeserializerBuilder().Build();

    private static readonly ISerializer Serializer = new SerializerBuilder()
        .WithEventEmitter(next => new FlowSequenceEmitter(next))
        .Build();

    /// <summary>
    /// Parses file text. Files without a header are accepted: the title is then <paramref name="fileNameWithoutExtension"/>.
    /// </summary>
    /// <exception cref="DocumentFormatException">The header is not valid YAML.</exception>
    public Document Parse(string text, string fileNameWithoutExtension)
    {
        var (header, body) = ParseRaw(text);
        return FromHeader(header ?? new Dictionary<string, object?>(), body, fileNameWithoutExtension);
    }

    /// <summary>
    /// Splits file text into the raw header values (null if the file has no header) and the body.
    /// Values are not interpreted, so placeholders such as <c>{{now}}</c> survive (used for templates).
    /// </summary>
    /// <exception cref="DocumentFormatException">The header is not valid YAML.</exception>
    public (Dictionary<string, object?>? Header, string Body) ParseRaw(string text)
    {
        if (!TrySplitHeader(text, out var yaml, out var body))
        {
            return (null, text);
        }

        try
        {
            return (Deserializer.Deserialize<Dictionary<string, object?>>(yaml) ?? new Dictionary<string, object?>(), body);
        }
        catch (YamlException ex)
        {
            throw new DocumentFormatException($"Invalid document header: {ex.Message}", ex);
        }
    }

    /// <summary>Builds a document from header values: system fields are read, everything else becomes a field.</summary>
    public Document FromHeader(IEnumerable<KeyValuePair<string, object?>> header, string content, string fallbackTitle)
    {
        var document = new Document { Title = fallbackTitle, Content = content };

        foreach (var (key, value) in header)
        {
            switch (key)
            {
                case DocumentHeaderKeys.Title:
                    document.Title = value?.ToString() is { Length: > 0 } title ? title : fallbackTitle;
                    break;
                case DocumentHeaderKeys.Tags:
                    document.Tags = ReadTags(value);
                    break;
                case DocumentHeaderKeys.Created:
                    document.Created = ReadDate(value);
                    break;
                case DocumentHeaderKeys.Updated:
                    document.Updated = ReadDate(value);
                    break;
                case DocumentHeaderKeys.CreatedBy:
                    document.CreatedBy = DocumentSignature.Clean(value?.ToString());
                    break;
                case DocumentHeaderKeys.UpdatedBy:
                    document.UpdatedBy = DocumentSignature.Clean(value?.ToString());
                    break;
                case DocumentHeaderKeys.Location:
                    document.Location = value?.ToString() is { Length: > 0 } location ? location : null;
                    break;
                case DocumentHeaderKeys.Flagged:
                    document.Flagged = bool.TryParse(value?.ToString(), out var flagged) && flagged;
                    break;
                default:
                    document.Fields[key] = value;
                    break;
            }
        }

        return document;
    }

    /// <summary>Writes the document as file text: system fields first, then the other fields, then the body.</summary>
    public string Serialize(Document document)
    {
        var header = new OrderedDictionary<string, object?>
        {
            [DocumentHeaderKeys.Title] = document.Title,
            [DocumentHeaderKeys.Tags] = document.Tags,
        };
        if (document.Created is { } created)
        {
            header[DocumentHeaderKeys.Created] = created.ToString(DateFormat, CultureInfo.InvariantCulture);
        }
        if (document.Updated is { } updated)
        {
            header[DocumentHeaderKeys.Updated] = updated.ToString(DateFormat, CultureInfo.InvariantCulture);
        }
        if (!string.IsNullOrEmpty(document.CreatedBy))
        {
            header[DocumentHeaderKeys.CreatedBy] = document.CreatedBy;
        }
        if (!string.IsNullOrEmpty(document.UpdatedBy))
        {
            header[DocumentHeaderKeys.UpdatedBy] = document.UpdatedBy;
        }
        if (!string.IsNullOrEmpty(document.Location))
        {
            header[DocumentHeaderKeys.Location] = document.Location;
        }
        if (document.Flagged)
        {
            header[DocumentHeaderKeys.Flagged] = true;
        }
        foreach (var (key, value) in document.Fields)
        {
            header[key] = value;
        }

        return SerializeRaw(header, document.Content);
    }

    /// <summary>Writes header values as they are (no interpretation) followed by the body; used for templates.</summary>
    public string SerializeRaw(IEnumerable<KeyValuePair<string, object?>> header, string body)
    {
        var ordered = new OrderedDictionary<string, object?>();
        foreach (var (key, value) in header)
        {
            ordered[key] = value;
        }
        var yaml = Serializer.Serialize(ordered).ReplaceLineEndings("\n");

        var sb = new StringBuilder();
        sb.Append(Delimiter).Append('\n');
        sb.Append(yaml);
        if (!yaml.EndsWith('\n'))
        {
            sb.Append('\n');
        }
        sb.Append(Delimiter).Append("\n\n");
        sb.Append(body);
        return sb.ToString();
    }

    /// <summary>Splits "---\nyaml\n---\nbody"; a single blank line after the closing delimiter is dropped.</summary>
    private static bool TrySplitHeader(string text, out string yaml, out string body)
    {
        yaml = body = string.Empty;

        if (text.Length > 0 && text[0] == '﻿')
        {
            text = text[1..];
        }

        var position = 0;
        if (!TryReadLine(text, ref position, out var firstLine) || firstLine.TrimEnd() != Delimiter)
        {
            return false;
        }

        var yamlStart = position;
        while (true)
        {
            var lineStart = position;
            if (!TryReadLine(text, ref position, out var line))
            {
                break;
            }

            if (line.TrimEnd() == Delimiter)
            {
                yaml = text[yamlStart..lineStart];
                body = text[position..];
                body = body.StartsWith("\r\n") ? body[2..] : body.StartsWith('\n') ? body[1..] : body;
                return true;
            }
        }

        return false; // opening delimiter without a closing one: treat the whole file as content
    }

    /// <summary>Reads the next line; <paramref name="position"/> moves past its line break.</summary>
    private static bool TryReadLine(string text, ref int position, out string line)
    {
        line = string.Empty;
        if (position >= text.Length)
        {
            return false;
        }

        var end = text.IndexOf('\n', position);
        var next = end < 0 ? text.Length : end + 1;
        var lineEnd = end < 0 ? text.Length : end;
        if (lineEnd > position && text[lineEnd - 1] == '\r')
        {
            lineEnd--;
        }

        line = text[position..lineEnd];
        position = next;
        return true;
    }

    private static List<string> ReadTags(object? value) => value switch
    {
        null => new List<string>(),
        string single => single.Length == 0 ? new List<string>() : new List<string> { single },
        IEnumerable<object?> items => items.Where(i => i is not null).Select(i => i!.ToString()!).ToList(),
        _ => new List<string> { value.ToString()! },
    };

    private static DateTime? ReadDate(object? value) =>
        value is string text && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : null;

    /// <summary>Writes sequences as <c>[a, b]</c> instead of one item per line.</summary>
    private sealed class FlowSequenceEmitter(IEventEmitter next) : ChainedEventEmitter(next)
    {
        public override void Emit(SequenceStartEventInfo eventInfo, IEmitter emitter)
        {
            eventInfo = new SequenceStartEventInfo(eventInfo.Source)
            {
                Anchor = eventInfo.Anchor,
                Tag = eventInfo.Tag,
                IsImplicit = eventInfo.IsImplicit,
                Style = SequenceStyle.Flow,
            };
            base.Emit(eventInfo, emitter);
        }
    }
}
