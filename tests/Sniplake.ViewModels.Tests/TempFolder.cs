namespace Sniplake.ViewModels.Tests;

internal static class TempFolder
{
    /// <summary>
    /// Deletes a test folder. The workspace saves settings.json in the background, so a short test can end before that is
    /// done and the file is still open: the delete is retried for a moment.
    /// </summary>
    public static void Delete(string path)
    {
        for (var attempt = 0; attempt < 40 && Directory.Exists(path); attempt++)
        {
            try
            {
                Directory.Delete(path, recursive: true);
            }
            catch (IOException)
            {
                Thread.Sleep(50);
            }
            catch (UnauthorizedAccessException)
            {
                Thread.Sleep(50);
            }
        }
    }
}
