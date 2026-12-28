using System.Globalization;
using Avalonia.Data.Converters;

namespace Sniplake.Converters;

/// <summary>
/// Maps the name of an icon (from a ViewModel) to its character in the Fluent System Icons font, the same glyphs the Windows app
/// draws (<c>SymbolRegular.*24</c>; the font is in Assets/Fonts and the resource <c>FluentIcons</c> in Theme.axaml). Show it in a
/// <c>TextBlock</c> with the class <c>icon</c>. An unknown name shows a folder.
/// </summary>
public sealed class IconGlyphConverter : IValueConverter
{
    public static readonly IconGlyphConverter Instance = new();

    private const int Folder = 0xF419; // Folder24

    private static readonly Dictionary<string, int> CodePoints = new(StringComparer.OrdinalIgnoreCase)
    {
        // navigation
        ["layers"] = 0xF4CC,      // Layer24
        ["search"] = 0xF690,      // Search24
        ["notes"] = 0xF570,       // Notebook24
        ["templates"] = 0xF403,   // DocumentBulletList24
        ["workspaces"] = 0xE662,  // FolderSwap24
        ["settings"] = 0xF6AA,    // Settings24
        ["user"] = 0xF5BE,        // Person24
        // side panel
        ["info"] = 0xF8C1,        // Wrench24 (properties)
        ["outline"] = 0xF7AF,     // TextBulletListTree24
        ["history"] = 0xF47F,     // History24
        ["panelContract"] = 0xE8B6, // PanelLeftContract24 (collapse the navigation to a rail)
        ["panelExpand"] = 0xE8BA,   // PanelLeftExpand24
        ["close"] = 0xF36A,       // Dismiss24
        // projects
        ["box"] = 0xE1BC,         // Box24 (a project)
        ["box-multiple"] = 0xE1C8, // BoxMultiple24 (the "Projects" node)
        ["return"] = 0xF19A,      // ArrowUndo24
        ["arrow-up"] = 0xF19C,    // ArrowUp24 (moving a document type up)
        ["arrow-down"] = 0xF149,  // ArrowDown24
        // document kinds (KindIcons.All)
        ["folder"] = Folder,
        ["note"] = 0xF56C,        // Document24
        ["document-search"] = 0xF3AF, // DocumentSearch24
        ["document-list"] = 0xF403,   // DocumentBulletList24
        ["task-list"] = 0xEC9A,   // TaskListSquareLtr24
        ["branch-fork"] = 0xE1DF, // BranchFork24
        ["checkmark-circle"] = 0xF299, // CheckmarkCircle24
        ["checkmark-starburst"] = 0xE30B, // CheckmarkStarburst24
        ["lightbulb"] = 0xF4D7,   // Lightbulb24
        ["bookmark"] = 0xF1F6,    // Bookmark24
        ["flag"] = 0xF40C,        // Flag24
        ["add"] = 0xF10A,         // Add24
        ["edit"] = 0xF3DE,        // Edit24 (back to editing)
        ["split-horizontal"] = 0xEB5A, // SplitHorizontal24 (the block preview under the editor)
        ["save"] = 0xF680,        // Save24
        ["delete"] = 0xF34D,      // Delete24
        ["more"] = 0xE825,        // MoreHorizontal24
        ["open"] = 0xF583,        // Open24 (in a window of its own)
        ["rename"] = 0xF66A,      // Rename24
        ["copy"] = 0xF32C,        // Copy24
        ["clipboard-paste"] = 0xF2D6, // ClipboardPaste24
        ["text-bold"] = 0xF7A5,       // TextBold24
        ["text-italic"] = 0xF7F5,     // TextItalic24
        ["text-strikethrough"] = 0xED60, // TextStrikethrough24
        ["text-clear-formatting"] = 0xF7BD, // TextClearFormatting24
        ["export"] = 0xE0CC,      // ArrowExportUp24 (a document as a file)
        ["move"] = 0xF169,        // ArrowMove24
        ["checkmark"] = 0xF295,   // Checkmark24 (Done)
        ["arrow-sync"] = 0xF191,  // ArrowSync24 (refresh the tree)
        ["collapse-all"] = 0xE0B1, // ArrowCollapseAll24 (close every node of the tree)
        ["board"] = 0xF1E3,       // Board24 (the dashboard: the page of the "Projects" node)
        ["arrow-undo"] = 0xF19A, // ArrowUndo24 (an out document is expected back)
        ["arrow-up-right"] = 0xF1A3, // ArrowUpRight24 (Out)
        ["archive"] = 0xF13A,     // Archive24 (Obsolete)
        ["arrow-exit"] = 0xE0C4,  // ArrowExit20 (the "Out for" node)
        ["arrow-enter"] = 0xE0BF, // ArrowEnter20 (the "General" node)
        ["folder-add"] = 0xF41D,  // FolderAdd24 (a new project)
        ["folder-open"] = 0xF42F, // FolderOpen24 (add an existing project)
        // folder variants (FolderIcons.All)
        ["folder-multiple"] = 0xF0ADF, // FolderMultiple24
        ["folder-document"] = 0xF0737, // FolderDocument24
        ["folder-search"] = 0xF038F,   // FolderSearch24
        ["folder-link"] = 0xF426,      // FolderLink24
        ["folder-zip"] = 0xF436,       // FolderZip24
        ["folder-mail"] = 0xE658,      // FolderMail24
        ["folder-people"] = 0xEECF,    // FolderPeople24
        ["folder-person"] = 0xF03FB,   // FolderPerson24
        ["folder-lightning"] = 0xF01EE, // FolderLightning24
        ["folder-sync"] = 0xE665,      // FolderSync24
        ["folder-arrow-right"] = 0xE64D, // FolderArrowRight24
        ["folder-arrow-up"] = 0xE652,  // FolderArrowUp24
        ["folder-prohibited"] = 0xE65D, // FolderProhibited24
        ["tag"] = 0xF77D,         // Tag24 (topics)
        ["sparkle"] = 0xEB34,     // Sparkle24
        ["filter"] = 0xF407,      // Filter24
        ["list-view"] = 0xF7F7,   // TextLineSpacing24 (density of the list)
        ["dismiss"] = 0xF367,     // Dismiss12
        ["star"] = 0xF710,        // Star24
        ["calendar"] = 0xF0285,   // Calendar24
        ["chat"] = 0xF287,        // Chat24
        ["beaker"] = 0xF1D8,      // Beaker24
        ["shield"] = 0xEAC9,      // ShieldCheckmark24
        ["code"] = 0xF2F0,        // Code24
        ["book"] = 0xF8FE,        // Book24
        ["target"] = 0xF782,      // Target24
        ["warning"] = 0xF86A,     // Warning24
        ["clipboard-task"] = 0xE362, // ClipboardTaskListLtr24
        ["gavel"] = 0xE697,       // Gavel24
        ["people"] = 0xF5A9,      // People24
        // block kinds of the "+" menu (MarkdownBlockTemplates.IconName)
        ["text-paragraph"] = 0xF7A0,   // TextAlignLeft24
        ["text-header-1"] = 0xED1F,    // TextHeader124
        ["text-header-2"] = 0xED20,    // TextHeader224
        ["text-header-3"] = 0xED21,    // TextHeader324
        ["text-bullet-list"] = 0xECDA, // TextBulletList24
        ["text-number-list"] = 0xF7FA, // TextNumberListLtr24
        ["checkbox-checked"] = 0xF28E, // CheckboxChecked24
        ["text-quote"] = 0xF801,       // TextQuote24
        ["flow"] = 0xF01D0,            // Flow24 (Mermaid diagram)
        ["table"] = 0xF75E,            // Table24
        ["line-horizontal"] = 0xF02B8, // LineHorizontal124
    };

    /// <summary>The glyph of an icon name (a folder when it is unknown).</summary>
    public static string GlyphOf(string? name) =>
        char.ConvertFromUtf32(name is not null && CodePoints.TryGetValue(name, out var code) ? code : Folder);

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        GlyphOf(value as string ?? parameter as string);

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
