using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public class ProjectOverviewTests
{
    private static Document Doc(string folder, DocumentStatus status = DocumentStatus.Draft, bool expectReturn = false, string title = "T", DateTime? updated = null)
    {
        var document = new Document { Title = title, FileName = title + ".md", FolderPath = folder, Updated = updated };
        DocumentStatusField.Set(document, status, status == DocumentStatus.Out ? new HandOff(null, null, expectReturn) : null);
        return document;
    }

    [Fact]
    public void Progress_counts_finished_done_in_progress_and_keeps_obsolete_apart()
    {
        var progress = ProjectOverview.Progress([
            Doc("P"), Doc("P", DocumentStatus.Editing), Doc("P", DocumentStatus.Out, expectReturn: true),
            Doc("P", DocumentStatus.Done), Doc("P", DocumentStatus.Out), Doc("P", DocumentStatus.Out), Doc("P", DocumentStatus.Obsolete)]);

        Assert.Equal(new WorkProgress(Finished: 2, Done: 1, InProgress: 3, Obsolete: 1), progress);
        Assert.Equal(6, progress.Total);
        Assert.Equal(33, progress.Percent);
        Assert.False(progress.IsFinished);
    }

    [Fact]
    public void Progress_is_finished_when_some_went_out_for_good_and_none_is_in_progress()
    {
        Assert.True(ProjectOverview.Progress([Doc("P", DocumentStatus.Out), Doc("P", DocumentStatus.Done), Doc("P", DocumentStatus.Obsolete)]).IsFinished);
        Assert.False(ProjectOverview.Progress([Doc("P", DocumentStatus.Done)]).IsFinished);
        Assert.False(ProjectOverview.Progress([]).IsFinished);
        Assert.Equal(0, ProjectOverview.Progress([]).Percent);
    }

    [Fact]
    public void Folders_lists_a_row_per_folder_with_the_own_folder_first()
    {
        var rows = ProjectOverview.Folders([
            Doc("P/b", DocumentStatus.Out), Doc("P/a"), Doc("P", DocumentStatus.Done), Doc("P/a/sub", DocumentStatus.Editing), Doc("P/a")], "P");

        Assert.Equal(["", "a", "a/sub", "b"], rows.Select(r => r.Path));
        Assert.Equal(2, rows.Single(r => r.Path == "a").Progress.InProgress);
        Assert.True(rows.Single(r => r.Path == "b").Progress.IsFinished);
    }

    [Fact]
    public void Awaiting_return_lists_only_out_documents_with_a_return_longest_waiting_first()
    {
        var now = new DateTime(2026, 12, 18);
        var rows = ProjectOverview.AwaitingReturn([
            Doc("P", DocumentStatus.Out, expectReturn: true, title: "new", updated: now.AddDays(-2)),
            Doc("P", DocumentStatus.Out, expectReturn: true, title: "old", updated: now.AddDays(-20)),
            Doc("P", DocumentStatus.Out, title: "gone"), Doc("P", DocumentStatus.Done, title: "done")], now);

        Assert.Equal(["old", "new"], rows.Select(r => r.Document.Title));
        Assert.Equal(20, rows[0].DaysOut);
    }

    [Fact]
    public void Recently_changed_skips_obsolete_and_returns_the_newest_first()
    {
        var now = new DateTime(2026, 12, 18);
        var rows = ProjectOverview.RecentlyChanged([
            Doc("P", title: "a", updated: now.AddDays(-5)), Doc("P", title: "b", updated: now.AddDays(-1)),
            Doc("P", DocumentStatus.Obsolete, title: "x", updated: now), Doc("P", title: "c", updated: now.AddDays(-9))], 2);

        Assert.Equal(["b", "a"], rows.Select(r => r.Title));
    }

    [Fact]
    public void Forgotten_lists_old_drafts_and_documents_being_edited_longest_untouched_first()
    {
        var now = new DateTime(2026, 12, 18);
        var rows = ProjectOverview.Forgotten([
            Doc("P", title: "fresh", updated: now.AddDays(-3)), Doc("P", DocumentStatus.Editing, title: "stale", updated: now.AddDays(-40)),
            Doc("P", title: "older", updated: now.AddDays(-90)), Doc("P", DocumentStatus.Done, title: "done", updated: now.AddDays(-200))], now, 30);

        Assert.Equal(["older", "stale"], rows.Select(r => r.Title));
    }
}
