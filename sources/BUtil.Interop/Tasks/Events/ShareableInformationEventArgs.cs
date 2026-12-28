namespace BUtil.Interop.Tasks.Events;

public class ShareableInformationEventArgs(string header, string text) : EventArgs
{
    public string Header { get; } = header;
    public string Text { get; } = text;
}
