namespace Sniplake.ViewModels.Editor;

/// <summary>Hands a file to the system: opens it in the app that is set for it, or shows it in the file manager. The view project implements it.</summary>
public interface IFileLauncher
{
    /// <summary>Opens the file in its external app; false when that was not possible.</summary>
    bool Open(string path);

    /// <summary>Shows the file selected in the file manager; false when that was not possible.</summary>
    bool Reveal(string path);

    /// <summary>Opens a web or e-mail address in the browser (the mail app); false when that was not possible.</summary>
    bool OpenUri(string uri);
}
