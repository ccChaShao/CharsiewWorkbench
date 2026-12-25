namespace Workbench.App.Views;

public interface IWorkbenchView
{
    string Title { get; }
    string Subtitle { get; }
    void Activate();
    void Deactivate();
}
