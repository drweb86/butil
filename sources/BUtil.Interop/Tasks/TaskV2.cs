using System.Text.Json.Serialization;

namespace BUtil.Interop.Tasks;

public class TaskV2
{
    public required ITaskModelOptionsV2 Model { get; set; }

    [JsonIgnore]
    public string Name { get; set; } = string.Empty;
}
