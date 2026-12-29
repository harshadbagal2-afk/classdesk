using System.Net;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using ClassDesk.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ClassDesk.Infrastructure.Services;

/// <summary>
/// S3-compatible file storage service supporting Neon Object Storage (path-style + SigV4),
/// AWS S3, Cloudflare R2, and MinIO.
/// </summary>
public sealed class S3FileStorageService : IFileStorageService, IDisposable
{
    private const long SeekableBufferLimitBytes = 15 * 1024 * 1024; // 15 MB
    private const long TempSpoolThresholdBytes = 10 * 1024 * 1024;  // 10 MB

    private readonly AmazonS3Client _client;
    private readonly string _bucket;
    private readonly ILogger<S3FileStorageService> _logger;

    public S3FileStorageService(IOptions<FileStorageOptions> options, ILogger<S3FileStorageService> logger)
    {
        var opts = options.Value;
        _logger = logger;
        _bucket = string.IsNullOrWhiteSpace(opts.S3Bucket) ? "classdesk-uploads" : opts.S3Bucket.Trim();

        if (string.IsNullOrWhiteSpace(opts.S3Endpoint) ||
            string.IsNullOrWhiteSpace(opts.S3AccessKeyId) ||
            string.IsNullOrWhiteSpace(opts.S3SecretAccessKey))
        {
            throw new InvalidOperationException(
                "S3 file storage is enabled but AWS_ENDPOINT_URL_S3, AWS_ACCESS_KEY_ID, or AWS_SECRET_ACCESS_KEY is missing.");
        }

        var region = string.IsNullOrWhiteSpace(opts.S3Region) ? "ap-southeast-1" : opts.S3Region.Trim();
        var config = new AmazonS3Config
        {
            ServiceURL = opts.S3Endpoint.Trim(),
            AuthenticationRegion = region,
            ForcePathStyle = opts.S3ForcePathStyle,
            // Required for AWSSDK.S3 v4 compatibility with Neon Object Storage / R2 / S3-compatible gateways.
            RequestChecksumCalculation = RequestChecksumCalculation.WHEN_REQUIRED,
            ResponseChecksumValidation = ResponseChecksumValidation.WHEN_REQUIRED,
        };

        var credentials = new BasicAWSCredentials(opts.S3AccessKeyId.Trim(), opts.S3SecretAccessKey.Trim());
        _client = new AmazonS3Client(credentials, config);
        _logger.LogInformation("S3 file storage initialized (bucket={Bucket}, region={Region}, pathStyle={PathStyle})",
            _bucket, region, opts.S3ForcePathStyle);
    }

    public async Task<string> SaveAsync(Stream content, string fileName, string contentType, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(fileName);
        var safeExt = ext.Length <= 12 ? ext : string.Empty;
        var key = $"{DateTime.UtcNow:yyyy/MM}/{Guid.NewGuid():N}{safeExt}".Replace('\\', '/');

        Stream uploadStream = content;
        string? tempFilePath = null;
        MemoryStream? buffered = null;

        try
        {
            if (!content.CanSeek)
            {
                // Buffer small non-seekable streams in memory; spool large uploads to a temp file to keep RAM low.
                var ms = new MemoryStream();
                var buffer = new byte[81_920];
                long total = 0;
                int read;
                while ((read = await content.ReadAsync(buffer, ct)) > 0)
                {
                    total += read;
                    if (total > TempSpoolThresholdBytes && tempFilePath is null)
                    {
                        tempFilePath = Path.Combine(Path.GetTempPath(), $"cd-upload-{Guid.NewGuid():N}.tmp");
                        await using var fsInit = File.Create(tempFilePath);
                        ms.Position = 0;
                        await ms.CopyToAsync(fsInit, ct);
                        await fsInit.WriteAsync(buffer.AsMemory(0, read), ct);
                        await ms.DisposeAsync();
                        ms = null!;
                    }
                    else if (tempFilePath is not null)
                    {
                        await using var fsAppend = new FileStream(tempFilePath, FileMode.Append, FileAccess.Write, FileShare.None);
                        await fsAppend.WriteAsync(buffer.AsMemory(0, read), ct);
                    }
                    else
                    {
                        ms.Write(buffer, 0, read);
                    }
                }

                if (tempFilePath is not null)
                {
                    uploadStream = File.OpenRead(tempFilePath);
                }
                else
                {
                    ms.Position = 0;
                    buffered = ms;
                    uploadStream = ms;
                }
            }

            var req = new PutObjectRequest
            {
                BucketName = _bucket,
                Key = key,
                InputStream = uploadStream,
                AutoCloseStream = false,
                ContentType = string.IsNullOrWhiteSpace(contentType) ? "application/octet-stream" : contentType,
                // Disable chunked trailer signing so Neon Object Storage accepts standard SigV4 PutObject cleanly.
                UseChunkEncoding = false
            };

            await _client.PutObjectAsync(req, ct);
            return key;
        }
        finally
        {
            if (buffered is not null) await buffered.DisposeAsync();
            if (tempFilePath is not null)
            {
                if (!ReferenceEquals(uploadStream, content)) await uploadStream.DisposeAsync();
                try { File.Delete(tempFilePath); } catch { /* ignore cleanup error */ }
            }
        }
    }

    public async Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct = default)
    {
        try
        {
            var resp = await _client.GetObjectAsync(new GetObjectRequest
            {
                BucketName = _bucket,
                Key = storageKey.TrimStart('/')
            }, ct);

            // Buffer <= 15 MB into a seekable MemoryStream so PDF viewers and small media support HTTP Range requests.
            if (resp.ContentLength is > 0 and <= SeekableBufferLimitBytes)
            {
                using (resp)
                {
                    var ms = new MemoryStream((int)resp.ContentLength);
                    await resp.ResponseStream.CopyToAsync(ms, ct);
                    ms.Position = 0;
                    return ms;
                }
            }

            return new ResponseOwnedStream(resp);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound ||
                                           string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.OrdinalIgnoreCase))
        {
            throw new FileNotFoundException("Stored file not found.", storageKey, ex);
        }
    }

    public async Task DeleteAsync(string storageKey, CancellationToken ct = default)
    {
        try
        {
            await _client.DeleteObjectAsync(new DeleteObjectRequest
            {
                BucketName = _bucket,
                Key = storageKey.TrimStart('/')
            }, ct);
        }
        catch (AmazonS3Exception ex) when (ex.StatusCode == HttpStatusCode.NotFound ||
                                           string.Equals(ex.ErrorCode, "NoSuchKey", StringComparison.OrdinalIgnoreCase))
        {
            // Already deleted.
        }
    }

    public void Dispose() => _client.Dispose();

    private sealed class ResponseOwnedStream(GetObjectResponse response) : Stream
    {
        private readonly Stream _inner = response.ResponseStream;

        public override bool CanRead => _inner.CanRead;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => response.ContentLength;
        public override long Position
        {
            get => _inner.Position;
            set => throw new NotSupportedException();
        }

        public override void Flush() => _inner.Flush();
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            _inner.ReadAsync(buffer, cancellationToken);
        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            _inner.ReadAsync(buffer, offset, count, cancellationToken);
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) response.Dispose();
            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await _inner.DisposeAsync();
            response.Dispose();
            await base.DisposeAsync();
        }
    }
}
