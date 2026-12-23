using BUtil.Storages.S3;
using System.IO;

namespace BUtil.Tests.Storages;

[TestClass]
public class S3EndpointValidatorTests
{
    private static S3StorageSettingsV2 Settings(string bucket = "my-backup-bucket") => new()
    {
        Provider = "Custom",
        AccessKey = "access-key",
        SecretKey = "secret-key",
        BucketName = bucket,
    };

    [TestMethod]
    [DataRow("my-backup-bucket")]
    [DataRow("abc")]
    [DataRow("mybucket-1250000000")]
    public void Validate_AcceptsDnsCompatibleBuckets(string bucket)
    {
        S3EndpointValidator.Validate(Settings(bucket));
    }

    [TestMethod]
    [DataRow("evil.example.com@attacker.tld")]
    [DataRow("bucket/../other")]
    [DataRow("bucket:9000")]
    [DataRow("bucket..name")]
    [DataRow("bucket#fragment")]
    [DataRow("Bucket")]
    [DataRow("-bucket")]
    [DataRow("bucket-")]
    [DataRow("ab")]
    public void Validate_RejectsBucketsThatCanChangeTheRequestHost(string bucket)
    {
        Assert.ThrowsExactly<InvalidDataException>(() => S3EndpointValidator.Validate(Settings(bucket)));
    }

    [TestMethod]
    [DataRow("https://s3.example.com")]
    [DataRow("https://s3.example.com/")]
    [DataRow("http://192.168.1.10:9000")]
    [DataRow("https://[::1]:9000")]
    public void Validate_AcceptsHostOnlyServiceUrls(string serviceUrl)
    {
        var settings = Settings();
        settings.ServiceUrl = serviceUrl;
        S3EndpointValidator.Validate(settings);
    }

    [TestMethod]
    [DataRow("https://trusted.example.com@evil.tld")]
    [DataRow("https://s3.example.com/path")]
    [DataRow("https://s3.example.com?query=1")]
    [DataRow("https://s3.example.com#fragment")]
    [DataRow("ftp://s3.example.com")]
    [DataRow("https://s3.example.com:70000")]
    [DataRow("https://s3..example.com")]
    [DataRow("https://s3.example.com\\@evil.tld")]
    public void Validate_RejectsServiceUrlsThatCanChangeTheRequestHost(string serviceUrl)
    {
        var settings = Settings();
        settings.ServiceUrl = serviceUrl;
        Assert.ThrowsExactly<InvalidDataException>(() => S3EndpointValidator.Validate(settings));
    }

    [TestMethod]
    [DataRow("us-east-1")]
    [DataRow("auto")]
    [DataRow("oss-cn-hangzhou")]
    public void Validate_AcceptsRegions(string region)
    {
        var settings = Settings();
        settings.Region = region;
        S3EndpointValidator.Validate(settings);
    }

    [TestMethod]
    [DataRow("evil.tld@attacker")]
    [DataRow("us-east-1.evil.tld")]
    [DataRow("us-east-1/path")]
    public void Validate_RejectsRegionsThatCanChangeTheAwsHost(string region)
    {
        var settings = Settings();
        settings.Region = region;
        Assert.ThrowsExactly<InvalidDataException>(() => S3EndpointValidator.Validate(settings));
    }
}
