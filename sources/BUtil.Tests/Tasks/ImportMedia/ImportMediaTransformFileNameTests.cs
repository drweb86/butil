using BUtil.Tasks.ImportMedia;

namespace BUtil.Tests.Tasks.ImportMedia;

[TestClass]
public class ImportMediaTransformFileNameTests
{
    [TestMethod]
    public void Validate_AcceptsPresets()
    {
        foreach (var preset in ImportMediaTransformFileName.Presets)
            Assert.IsNull(ImportMediaTransformFileName.Validate(preset), preset);
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("   ")]
    public void Validate_RejectsEmpty(string? transformFileName)
    {
        Assert.IsNotNull(ImportMediaTransformFileName.Validate(transformFileName));
    }

    [TestMethod]
    [DataRow(@"..\..\..\pwned")]
    [DataRow("../outside")]
    [DataRow(@"photos\..\..\Windows")]
    [DataRow("{DATE:..}")]
    [DataRow(@"C:\Windows\Temp\pwned")]
    [DataRow("/tmp/pwned")]
    [DataRow(@"photos:evil")]
    [DataRow(@"2026\12:00")]
    public void Validate_RejectsUnsafeTransforms(string transformFileName)
    {
        Assert.IsNotNull(ImportMediaTransformFileName.Validate(transformFileName));
    }

    [TestMethod]
    public void Validate_RejectsInvalidFileNameCharacters()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Inconclusive("Invalid file-name characters differ on Unix.");
            return;
        }

        Assert.IsNotNull(ImportMediaTransformFileName.Validate(@"foo\bar*"));
        Assert.IsNotNull(ImportMediaTransformFileName.Validate(@"\Windows\Temp\pwned"));
    }

    [TestMethod]
    public void Validate_DoesNotCreateDirectoriesOutsideTemp()
    {
        var marker = "butil-transform-escape-" + Guid.NewGuid().ToString("N");
        var transform = Path.Combine("..", "..", "..", "..", "..", "..", "..", "..", marker);

        Assert.IsNotNull(ImportMediaTransformFileName.Validate(transform));

        var current = new DirectoryInfo(Path.GetFullPath(Path.GetTempPath()));
        while (current != null)
        {
            Assert.IsFalse(
                Directory.Exists(Path.Combine(current.FullName, marker)),
                current.FullName);
            current = current.Parent;
        }
    }

    [TestMethod]
    [DataRow(@"2026\12\photo")]
    [DataRow("2026/12/photo.jpg")]
    public void IsSafeRelativePath_AcceptsRelativeDestinations(string relativePath)
    {
        Assert.IsTrue(ImportMediaTransformFileName.IsSafeRelativePath(relativePath));
    }

    [TestMethod]
    [DataRow(@"..\..\pwned\file.jpg")]
    [DataRow(@"C:\pwned\file.jpg")]
    [DataRow(@"folder:ads\file.jpg")]
    public void IsSafeRelativePath_RejectsEscapes(string relativePath)
    {
        Assert.IsFalse(ImportMediaTransformFileName.IsSafeRelativePath(relativePath));
    }
}
