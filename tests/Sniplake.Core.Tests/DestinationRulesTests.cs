using Sniplake.Core.Models;

namespace Sniplake.Core.Tests;

public class DestinationRulesTests
{
    [Theory]
    [InlineData("", "")]
    [InlineData("/", "")]
    [InlineData("Work\\SQL", "Work/SQL")]
    [InlineData("/Work/SQL/", "Work/SQL")]
    [InlineData(" Work / SQL ", "Work/SQL")]
    public void Normalize_UsesForwardSlashesWithoutEdges(string path, string expected) =>
        Assert.Equal(expected, DestinationRules.Normalize(path));

    [Fact]
    public void Of_NormalizesThePath() =>
        Assert.Equal(new FolderDestination("A/B"), FolderDestination.Of("\\A\\B\\"));

    [Theory]
    [InlineData("", DestinationProblem.ProjectNeeded)]
    [InlineData("/", DestinationProblem.ProjectNeeded)]
    [InlineData("Sniplake", DestinationProblem.None)]
    [InlineData("/Sniplake/", DestinationProblem.None)]
    [InlineData("Sniplake/Plans", DestinationProblem.None)]
    public void Check_FollowsTheRules(string path, DestinationProblem expected) =>
        Assert.Equal(expected, DestinationRules.Check(new FolderDestination(path)));

    [Theory]
    [InlineData("Work", "Work", DestinationProblem.InsideItself)]
    [InlineData("Work", "work/Sub", DestinationProblem.InsideItself)]
    [InlineData("Work", "Work2", DestinationProblem.None)]
    [InlineData("Work/Sub", "Work", DestinationProblem.None)]
    [InlineData("Work", "", DestinationProblem.None)]
    public void CheckFolderMove_RejectsItselfAndItsSubfolders(string moving, string target, DestinationProblem expected) =>
        Assert.Equal(expected, DestinationRules.CheckFolderMove(
            new FolderDestination(moving), new FolderDestination(target)));

    [Fact]
    public void CheckFolderMove_AllowsTheProjectsRoot() =>
        Assert.Equal(DestinationProblem.None, DestinationRules.CheckFolderMove(
            new FolderDestination("Work"), new FolderDestination("")));
}
