using System.Net;
using System.Text.Json;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Azrng.S3Store;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Store = Azrng.S3Store.S3Store;

namespace Common.S3Store.Test;

public class S3StoreTests
{
    private const string Bucket = "sample-bucket";
    private const string Key = "docs/item";
    private readonly Mock<IAmazonS3> _client = new(MockBehavior.Strict);
    private readonly GlobalConfig _config = new();
    private readonly Store _store;

    public S3StoreTests()
    {
        _store = new Store(NullLogger<Store>.Instance, _client.Object, _config);
    }

    [Fact]
    public async Task InvalidPolicy_ThrowsBeforeCallingS3()
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _store.ConfigBucketPolicyAsync(Bucket, (BucketReadAccess)42));
        _client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ReadOnly_GrantsOnlyObjectDownload()
    {
        _client.Setup(c => c.PutBucketPolicyAsync(It.IsAny<PutBucketPolicyRequest>(), default))
               .ReturnsAsync(new PutBucketPolicyResponse { HttpStatusCode = HttpStatusCode.NoContent });

        Assert.True(await _store.ConfigBucketPolicyAsync(Bucket, BucketReadAccess.ReadOnly));

        var call = Assert.Single(_client.Invocations);
        var request = Assert.IsType<PutBucketPolicyRequest>(call.Arguments[0]);
        using var policy = JsonDocument.Parse(request.Policy);
        var statement = Assert.Single(policy.RootElement.GetProperty("Statement").EnumerateArray());
        Assert.Equal("s3:GetObject", Assert.Single(statement.GetProperty("Action").EnumerateArray()).GetString());
        Assert.Equal($"arn:aws:s3:::{Bucket}/*", Assert.Single(statement.GetProperty("Resource").EnumerateArray()).GetString());
    }

    [Theory]
    [InlineData("NoSuchBucket")]
    [InlineData("NoSuchBucketPolicy")]
    public async Task MissingPolicyOrBucket_ReturnsEmpty(string errorCode)
    {
        _client.Setup(c => c.GetBucketPolicyAsync(Bucket, default))
               .ThrowsAsync(Error(HttpStatusCode.NotFound, errorCode));

        Assert.Empty(await _store.GetBucketPolicyAsync(Bucket));
    }

    [Fact]
    public async Task PolicyResponse_NeverReturnsAnErrorBody()
    {
        _client.SetupSequence(c => c.GetBucketPolicyAsync(Bucket, default))
               .ReturnsAsync(new GetBucketPolicyResponse { HttpStatusCode = HttpStatusCode.NotFound, Policy = "<Error/>" })
               .ReturnsAsync(new GetBucketPolicyResponse { HttpStatusCode = HttpStatusCode.Forbidden, Policy = "<Error/>" });

        Assert.Empty(await _store.GetBucketPolicyAsync(Bucket));
        var failure = await Assert.ThrowsAsync<AmazonS3Exception>(() => _store.GetBucketPolicyAsync(Bucket));
        Assert.Equal(HttpStatusCode.Forbidden, failure.StatusCode);
    }

    [Theory]
    [InlineData("docs")]
    [InlineData("docs/")]
    [InlineData("docs//")]
    public async Task Folder_NormalizesTrailingSlashesAndListsOnce(string folder)
    {
        _client.Setup(c => c.ListObjectsAsync(It.Is<ListObjectsRequest>(r =>
                   r.BucketName == Bucket && r.Prefix == "docs/" && r.MaxKeys == 1), default))
               .ReturnsAsync(new ListObjectsResponse { S3Objects = new List<S3Object> { new() { Key = Key } } });

        Assert.True(await _store.CheckBucketFolderExistAsync(Bucket, folder));
        Assert.Single(_client.Invocations);
    }

    [Fact]
    public async Task MissingBucket_DeleteIsIdempotentAndReadsAreMisses()
    {
        var missing = Error(HttpStatusCode.NotFound, "NoSuchBucket");
        _client.Setup(c => c.DeleteBucketAsync(Bucket, default)).ThrowsAsync(missing);
        _client.Setup(c => c.DeleteObjectAsync(Bucket, Key, default)).ThrowsAsync(missing);
        _client.Setup(c => c.GetObjectAsync(Bucket, Key, default)).ThrowsAsync(missing);
        _client.Setup(c => c.ListObjectsAsync(It.IsAny<ListObjectsRequest>(), default)).ThrowsAsync(missing);
        _client.Setup(c => c.PutBucketPolicyAsync(It.IsAny<PutBucketPolicyRequest>(), default)).ThrowsAsync(missing);

        Assert.True(await _store.DeleteBucketAsync(Bucket));
        Assert.True(await _store.DeleteFileAsync(Bucket, Key));
        Assert.Null(await _store.DownLoadFileAsync(Bucket, Key));
        Assert.False(await _store.DownloadToFileAsync(Bucket, Key, "unused.txt"));
        Assert.False(await _store.CheckBucketFolderExistAsync(Bucket, "docs"));
        Assert.False(await _store.ConfigBucketPolicyAsync(Bucket, BucketReadAccess.ReadOnly));
    }

    [Fact]
    public async Task Delete_DoesNotHidePermissionOrBucketNotEmptyErrors()
    {
        _client.Setup(c => c.DeleteBucketAsync(Bucket, default)).ThrowsAsync(Error(HttpStatusCode.Conflict, "BucketNotEmpty"));
        _client.Setup(c => c.DeleteObjectAsync(Bucket, Key, default)).ThrowsAsync(Error(HttpStatusCode.Forbidden, "AccessDenied"));

        await Assert.ThrowsAsync<AmazonS3Exception>(() => _store.DeleteBucketAsync(Bucket));
        await Assert.ThrowsAsync<AmazonS3Exception>(() => _store.DeleteFileAsync(Bucket, Key));
    }

    [Fact]
    public async Task PreCancelled_DoesNotSendAnyRequest()
    {
        var token = new CancellationToken(true);
        using var stream = new MemoryStream();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.CheckBucketExistAsync(Bucket, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.CreateBucketIfNotExistsAsync(Bucket, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.UploadFileAsync(Bucket, Key, stream, "text/plain", cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.UploadFileAsync(Bucket, Key, "unused.txt", cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.DownLoadFileAsync(Bucket, Key, token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _store.DeleteFileAsync(Bucket, Key, token));
        _client.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task CreateBucket_PropagatesCancellationAndAcceptsConcurrentOwner()
    {
        using var source = new CancellationTokenSource();
        var token = source.Token;
        _client.Setup(c => c.HeadBucketAsync(It.Is<HeadBucketRequest>(r => r.BucketName == Bucket), token))
               .ThrowsAsync(Error(HttpStatusCode.NotFound, "NoSuchBucket"));
        _client.SetupSequence(c => c.PutBucketAsync(Bucket, token))
               .ThrowsAsync(Error(HttpStatusCode.Conflict, "BucketAlreadyOwnedByYou"))
               .ThrowsAsync(Error(HttpStatusCode.Conflict, "BucketAlreadyExists"));

        Assert.True(await _store.CreateBucketIfNotExistsAsync(Bucket, token));
        await Assert.ThrowsAsync<AmazonS3Exception>(() => _store.CreateBucketIfNotExistsAsync(Bucket, token));
    }

    [Fact]
    public async Task UploadToExistingBucket_SendsOnlyPutObject()
    {
        _client.Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), default))
               .ReturnsAsync(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });

        using var stream = new MemoryStream();
        Assert.True(await _store.UploadFileAsync(Bucket, Key, stream, "text/plain"));
        Assert.True(await _store.UploadFileAsync(Bucket, Key, "sample.txt"));
        Assert.Equal(2, _client.Invocations.Count);
    }

    [Fact]
    public async Task MissingBucket_RetriesCompleteStreamOnceWithMetadata()
    {
        using var source = new CancellationTokenSource();
        var token = source.Token;
        var attempts = 0;
        _client.Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), token))
               .Returns((PutObjectRequest request, CancellationToken _) =>
               {
                   Assert.Equal("test", request.Metadata["owner"]);
                   Assert.Equal(42, request.InputStream.ReadByte());
                   if (++attempts == 1)
                   {
                       Assert.False(request.AutoCloseStream);
                       throw Error(HttpStatusCode.NotFound, "NoSuchBucket");
                   }

                   return Task.FromResult(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });
               });
        _client.Setup(c => c.PutBucketAsync(Bucket, token)).ReturnsAsync(new PutBucketResponse { HttpStatusCode = HttpStatusCode.OK });

        using var stream = new MemoryStream(new byte[] { 42 });
        Assert.True(await _store.UploadFileAsync(Bucket, Key, stream, "text/plain",
            new Dictionary<string, string> { ["owner"] = "test" }, token));
        Assert.Equal(2, attempts);
        _client.Verify(c => c.PutBucketAsync(Bucket, token), Times.Once);
    }

    [Fact]
    public async Task CancellationAfterMissingBucket_PreventsCreation()
    {
        using var source = new CancellationTokenSource();
        var token = source.Token;
        _client.Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), token))
               .Callback(() => source.Cancel())
               .ThrowsAsync(Error(HttpStatusCode.NotFound, "NoSuchBucket"));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            _store.UploadFileAsync(Bucket, Key, "sample.txt", cancellationToken: token));
        Assert.Single(_client.Invocations);
    }

    [Fact]
    public async Task NonSeekableStream_CreatesBucketBeforeReadingAndUploadsOnce()
    {
        var sequence = new MockSequence();
        _client.InSequence(sequence).Setup(c => c.HeadBucketAsync(It.IsAny<HeadBucketRequest>(), default))
               .ThrowsAsync(Error(HttpStatusCode.NotFound, "NoSuchBucket"));
        _client.InSequence(sequence).Setup(c => c.PutBucketAsync(Bucket, default))
               .ReturnsAsync(new PutBucketResponse { HttpStatusCode = HttpStatusCode.OK });
        using var stream = new NonSeekableStream();
        _client.InSequence(sequence).Setup(c => c.PutObjectAsync(It.Is<PutObjectRequest>(r => r.InputStream == stream), default))
               .ReturnsAsync(new PutObjectResponse { HttpStatusCode = HttpStatusCode.OK });

        Assert.True(await _store.UploadFileAsync(Bucket, Key, stream, "text/plain"));
        Assert.Equal(3, _client.Invocations.Count);
    }

    [Fact]
    public async Task FileUpload_WhenRetryFails_PropagatesFailure()
    {
        _client.Setup(c => c.PutObjectAsync(It.Is<PutObjectRequest>(r => r.FilePath == "sample.txt"), default))
               .ThrowsAsync(Error(HttpStatusCode.NotFound, "NoSuchBucket"));
        _client.Setup(c => c.PutBucketAsync(Bucket, default)).ReturnsAsync(new PutBucketResponse { HttpStatusCode = HttpStatusCode.OK });

        await Assert.ThrowsAsync<AmazonS3Exception>(() => _store.UploadFileAsync(Bucket, Key, "sample.txt"));
        _client.Verify(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), default), Times.Exactly(2));
        _client.Verify(c => c.PutBucketAsync(Bucket, default), Times.Once);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.NotFound, "NoSuchBucket")]
    [InlineData(true, HttpStatusCode.Forbidden, "AccessDenied")]
    [InlineData(true, HttpStatusCode.NotFound, "NoSuchKey")]
    public async Task Upload_OnlyCreatesAfterExplicitMissingBucket(bool autoCreate, HttpStatusCode status, string errorCode)
    {
        _config.AutoCreateBucket = autoCreate;
        _client.Setup(c => c.PutObjectAsync(It.IsAny<PutObjectRequest>(), default)).ThrowsAsync(Error(status, errorCode));

        await Assert.ThrowsAsync<AmazonS3Exception>(() => _store.UploadFileAsync(Bucket, Key, "sample.txt"));
        Assert.Single(_client.Invocations);
    }

    private static AmazonS3Exception Error(HttpStatusCode status, string code) =>
        new(code, ErrorType.Sender, code, "test-request", status);

    private sealed class NonSeekableStream : MemoryStream
    {
        public override bool CanSeek => false;
    }
}
