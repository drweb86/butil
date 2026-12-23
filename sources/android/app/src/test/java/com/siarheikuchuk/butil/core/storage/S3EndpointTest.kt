package com.siarheikuchuk.butil.core.storage

import org.junit.Assert.assertEquals
import org.junit.Test

class S3EndpointTest {
    private fun settings(
        bucket: String = "my-backup-bucket",
        provider: String = "Custom",
        serviceUrl: String = "https://s3.example.com",
        region: String = "",
    ) = S3Settings(
        provider = provider,
        serviceUrl = serviceUrl,
        region = region,
        accessKey = "access-key",
        secretKey = "secret-key",
        bucketName = bucket,
    )

    @Test
    fun endpoint_AcceptsHostAndPort() {
        val endpoint = S3Storage.endpoint(settings(serviceUrl = "http://192.168.1.10:9000"))
        assertEquals("192.168.1.10:9000", endpoint.hostHeader)
        assertEquals("http", endpoint.scheme)
        assertEquals("http://192.168.1.10:9000/my-backup-bucket", endpoint.url("", ""))
    }

    @Test
    fun endpoint_AcceptsVirtualHostedProvider() {
        val endpoint = S3Storage.endpoint(
            settings(provider = "AlibabaCloudOSS", serviceUrl = "https://oss-cn-hangzhou.aliyuncs.com"),
        )
        assertEquals("my-backup-bucket.oss-cn-hangzhou.aliyuncs.com", endpoint.hostHeader)
    }

    @Test
    fun endpoint_RejectsBucketsThatCanChangeTheRequestHost() {
        val buckets = listOf(
            "evil.example.com@attacker.tld",
            "bucket/../other",
            "bucket:9000",
            "bucket..name",
            "bucket#fragment",
            "Bucket",
            "-bucket",
            "bucket-",
            "ab",
        )
        buckets.forEach { bucket ->
            expectInvalid("bucket=$bucket") { S3Storage.endpoint(settings(bucket = bucket)) }
        }
    }

    @Test
    fun endpoint_RejectsServiceUrlsThatCanChangeTheRequestHost() {
        val urls = listOf(
            "https://trusted.example.com@evil.tld",
            "https://s3.example.com/path",
            "https://s3.example.com?query=1",
            "https://s3.example.com#fragment",
            "ftp://s3.example.com",
            "https://s3.example.com:70000",
            "https://s3..example.com",
            "https://s3.example.com\\@evil.tld",
        )
        urls.forEach { url ->
            expectInvalid("url=$url") { S3Storage.endpoint(settings(serviceUrl = url)) }
        }
    }

    @Test
    fun endpoint_RejectsRegionsThatCanChangeTheAwsHost() {
        listOf("evil.tld@attacker", "us-east-1.evil.tld", "us-east-1/path").forEach { region ->
            expectInvalid("region=$region") {
                S3Storage.endpoint(settings(provider = "AWSS3", serviceUrl = "", region = region))
            }
        }
    }

    private fun expectInvalid(case: String, action: () -> Unit) {
        try {
            action()
            org.junit.Assert.fail("Expected invalid settings to be rejected: $case")
        } catch (_: IllegalArgumentException) {
        }
    }
}
