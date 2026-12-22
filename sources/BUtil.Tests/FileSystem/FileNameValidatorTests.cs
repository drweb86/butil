using BUtil.Core.FileSystem;

namespace BUtil.Tests.FileSystem;

[TestClass]
public class FileNameValidatorTests
{
    [TestMethod]
    [DataRow("Photos")]
    [DataRow("My Backup")]
    [DataRow("task (1)")]
    public void IsValid_AcceptsFileNames(string name)
    {
        Assert.IsTrue(FileNameValidator.IsValid(name));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow("..")]
    [DataRow("a..b")]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    public void IsValid_RejectsUnsafeNames(string name)
    {
        Assert.IsFalse(FileNameValidator.IsValid(name));
    }
}
