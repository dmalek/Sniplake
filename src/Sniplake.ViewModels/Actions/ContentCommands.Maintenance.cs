using CommunityToolkit.Mvvm.Input;
using Sniplake.Core.Localization;
using Sniplake.Core.Maintenance;
using Sniplake.ViewModels.Projects;

namespace Sniplake.ViewModels.Actions;

public sealed partial class ContentCommands
{
    private static string MaintenanceKey(MaintenanceCategoryId id) => id switch
    {
        MaintenanceCategoryId.Obsolete => "obsolete",
        MaintenanceCategoryId.OutClosed => "outClosed",
        MaintenanceCategoryId.DoneOld => "doneOld",
        _ => "recycleBin",
    };

    /// <summary>
    /// The maintenance of the chosen project: offers the obsolete, handed-off and done documents that nobody has touched for a number
    /// of days and the old items of its recycle bin. The dialog only asks; before anything is removed the person confirms once more,
    /// and each document is checked again by the service, so one that changed meanwhile stays.
    /// </summary>
    [RelayCommand]
    public Task ProjectMaintenanceAsync() => RunAsync(async session =>
    {
        // The project of the chosen node: the node itself, or the project a folder or the bin of it lies in.
        var node = _tree.SelectedNode is { IsProjectsRoot: false } chosen
            ? _tree.AllNodes().FirstOrDefault(n => n.IsProject && n.Path.Equals(chosen.ProjectName, StringComparison.OrdinalIgnoreCase))
            : null;
        if (node is null or { IsDisabled: true })
        {
            return;
        }

        var project = node.Path;
        var binEnabled = (await session.ProjectInfos.GetAsync(project)).RecycleBinEnabled;
        var all = (await session.ProjectDocuments.LoadAllAsync()).Documents;

        MaintenanceCategoryId[] documentIds = [MaintenanceCategoryId.Obsolete, MaintenanceCategoryId.OutClosed, MaintenanceCategoryId.DoneOld];
        var rows = documentIds.Select(id => NewMaintenanceRow(id)).ToList();
        var binRow = NewMaintenanceRow(MaintenanceCategoryId.RecycleBin);
        rows.Add(binRow);

        async Task FillAsync(MaintenanceRow row)
        {
            var id = (MaintenanceCategoryId)row.Key;
            var now = DateTime.Now;
            var category = id == MaintenanceCategoryId.RecycleBin
                ? MaintenanceCandidates.ForBin(await session.Bin.ListAsync(project), row.Days, now)
                : MaintenanceCandidates.ForProject(
                        all, project, rows.Where(r => r != binRow).ToDictionary(r => (MaintenanceCategoryId)r.Key, r => r.Days), now, _ => false)
                    .First(c => c.Id == id);
            row.SetItems(category.Items.Select(i => new MaintenanceItemRow(
                i.Title, MaintenanceDetail(i), i.Path, i, category.SelectedByDefault && i.Warnings == MaintenanceWarning.None)));
        }

        foreach (var row in rows)
        {
            await FillAsync(row);
        }

        var dialog = new MaintenanceViewModel(Loc.T("maintenance.hint"), rows, FillAsync, binEnabled);
        if (!await _dialogs.AskMaintenanceAsync(dialog))
        {
            return;
        }

        var targets = rows.Where(r => r != binRow)
            .SelectMany(r => r.Selected.Select(i => new MaintenanceTarget(i.Path, (MaintenanceCategoryId)r.Key, r.Days)))
            .ToList();
        var binIds = binRow.Selected.Select(i => ((MaintenanceItem)i.Tag!).BinId!).ToList();
        if (targets.Count + binIds.Count == 0)
        {
            return;
        }

        var forGood = (dialog.Permanent ? targets.Count : 0) + binIds.Count;
        var toBin = dialog.Permanent ? 0 : targets.Count;
        var question = forGood == 0 ? Loc.F("maintenance.confirmTrash", toBin)
            : toBin == 0 ? Loc.F("maintenance.confirmPermanent", forGood)
            : Loc.F("maintenance.confirmMixed", toBin, forGood);
        if (!await _dialogs.ConfirmAsync(Loc.T("maintenance.title"), question)
            || !await PrepareAsync(path => IsAtOrBelow(path, project)))
        {
            return;
        }

        var result = await session.Maintenance.RunAsync(project, targets, dialog.Permanent, binIds, binRow.Days);
        await ShowAsync(project);
        await _dialogs.ShowInfoAsync(Loc.T("maintenance.title"),
            Loc.F("maintenance.result", result.Trashed, result.Deleted + result.BinDeleted, result.Skipped, result.Failed));
    });

    private static MaintenanceRow NewMaintenanceRow(MaintenanceCategoryId id) =>
        new(id, Loc.T("maintenance.cat." + MaintenanceKey(id)), Loc.T("maintenance.cat." + MaintenanceKey(id) + ".desc"),
            canEditDays: true, MaintenanceCandidates.DefaultDays(id));

    private static string MaintenanceDetail(MaintenanceItem item)
    {
        var parts = new List<string> { Loc.F("maintenance.age", item.AgeDays) };
        if (item.Warnings.HasFlag(MaintenanceWarning.Shared))
        {
            parts.Add(Loc.T("maintenance.warn.shared"));
        }

        if (item.Warnings.HasFlag(MaintenanceWarning.LinkedFrom))
        {
            parts.Add(Loc.T("maintenance.warn.linked"));
        }

        return string.Join(" · ", parts);
    }
}
