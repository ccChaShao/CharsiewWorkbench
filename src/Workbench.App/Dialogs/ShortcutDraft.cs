namespace Workbench.App.Dialogs;

public sealed record ShortcutDraft(
    string Name,
    string TargetPath,
    string Arguments,
    string? CustomIconPath,
    bool IconChanged,
    Guid? CategoryId);
