using BUtil.Core.ConfigurationFileModels.V2;
using BUtil.Core.FileSystem;
using BUtil.Core.Services;
using BUtil.Core.Storages;
using BUtil.Interop.Tasks;
using BUtil.Tasks.IncrementalBackup;
using System.Text.Json;
using System.Threading;

namespace BUtil.Tests.Options;

[TestClass]
public class TaskStoreNameTests
{
    private const string ExtV3 = ".v3.json";
    private static int _tasksRegistered;

    [ClassInitialize]
    public static void Initialize(TestContext _)
    {
        if (Interlocked.Exchange(ref _tasksRegistered, 1) != 0)
            return;

        StorageProviderRegistry.Register(
            "Folder",
            "Folder",
            new FolderStorageSettingsProvider(),
            typeof(FolderStorageSettingsV2),
            (_, _, _) => throw new NotSupportedException());
        IncrementalBackupTaskPlugin.Register();
    }

    [TestMethod]
    public void Save_DoesNotWriteNameToJson()
    {
        var fs = new InMemoryFileSystem();
        var name = "saved-task";

        new TaskStore(fs).Save(MakeTask(name));

        using var document = JsonDocument.Parse(fs.Files[name + ExtV3]);
        Assert.IsFalse(document.RootElement.TryGetProperty("Name", out _));
    }

    [TestMethod]
    public void Load_SetsNameFromFileName()
    {
        var fs = new InMemoryFileSystem();
        var name = "file-name-task";
        new TaskStore(fs).Save(MakeTask(name));
        fs.Files[name + ExtV3] = InsertJsonName(fs.Files[name + ExtV3], "../evil");

        var loaded = new TaskStore(fs).Load(name);

        Assert.IsNotNull(loaded);
        Assert.AreEqual(name, loaded.Name);
    }

    [TestMethod]
    public void TryValidate_RejectsUnsafeName()
    {
        var store = new TaskStore(new InMemoryFileSystem());

        Assert.IsFalse(store.TryValidate("../evil", null, out _));
        Assert.IsFalse(store.TryValidate("backup$(id)", null, out _));
        Assert.IsFalse(store.TryValidate("backup`id`", null, out _));
    }

    [TestMethod]
    public void GetNames_SkipsUnsafeFileNames()
    {
        var fs = new InMemoryFileSystem();
        var store = new TaskStore(fs);
        store.Save(MakeTask("safe-task"));
        fs.Files["backup$(id)" + ExtV3] = "{}";

        var names = store.GetNames().ToList();

        CollectionAssert.AreEqual(new[] { "safe-task" }, names);
    }

    private static TaskV2 MakeTask(string name) => new()
    {
        Name = name,
        Model = new IncrementalBackupModelOptionsV2
        {
            Password = "password",
            Items = [],
            To = new FolderStorageSettingsV2 { DestinationFolder = string.Empty },
        },
    };

    private static string InsertJsonName(string json, string name) =>
        "{" + $"\"Name\":{JsonSerializer.Serialize(name)}," + json.TrimStart()[1..];

    private sealed class InMemoryFileSystem : ILocalFileSystem
    {
        public Dictionary<string, string> Files { get; } = new(StringComparer.OrdinalIgnoreCase);

        public void EnsureFolderCreated(string folder) { }

        public bool FileExists(string path) =>
            Files.ContainsKey(Path.GetFileName(path));

        public string ReadAllText(string path) =>
            Files[Path.GetFileName(path)];

        public void WriteAllText(string path, string content) =>
            Files[Path.GetFileName(path)] = content;

        public void DeleteFile(string path) =>
            Files.Remove(Path.GetFileName(path));

        public string[] GetFiles(string folder, string pattern)
        {
            var ext = pattern.TrimStart('*');
            return [.. Files.Keys
                .Where(file => file.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
                .Select(file => Path.Combine(folder, file))];
        }
    }
}
