using BUtil.Interop.Tasks.Core;

namespace BUtil.Interop.Tasks.Events;

public class TaskEvents
{
    public event EventHandler<TaskProgressEventArgs>? OnTaskProgress;
    public event EventHandler<DuringExecutionTasksAddedEventArgs>? OnDuringExecutionTasksAdded;
    public event EventHandler<ShareableInformationEventArgs>? OnShareableInformation;

    public void TaskProgessUpdate(Guid taskId, ProcessingStatus? status, string? title)
    {
        var handler = OnTaskProgress;
        if (handler == null)
            return;
        handler(this, new TaskProgressEventArgs(taskId, status, title));
    }

    public void DuringExecutionTasksAdded(Guid? taskId, IEnumerable<BuTask> tasks)
    {
        if (!tasks.Any())
            return;

        var handler = OnDuringExecutionTasksAdded;
        if (handler == null)
            return;
        handler(this, new DuringExecutionTasksAddedEventArgs(taskId, tasks));
    }

    public void ShareableInformation(string header, string text)
    {
        var handler = OnShareableInformation;
        if (handler == null)
            return;
        handler(this, new ShareableInformationEventArgs(header, text));
    }
}
