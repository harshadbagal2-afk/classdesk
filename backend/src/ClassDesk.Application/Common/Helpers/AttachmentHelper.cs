using System.Security.Cryptography;
using ClassDesk.Application.Common.Interfaces;
using ClassDesk.Domain.Entities.Communication;
using ClassDesk.Domain.Exceptions;

namespace ClassDesk.Application.Common.Helpers;

public static class AttachmentHelper
{
    public const long MaxGeneralBytes = 15 * 1024 * 1024; // 15 MB — homework, notices, photos

    /// <summary>Study material documents (PDF, notes, Office files…).</summary>
    public const long MaxMaterialDocumentBytes = 50L * 1024 * 1024; // 50 MB

    /// <summary>Recorded lecture videos.</summary>
    public const long MaxVideoBytes = 1024L * 1024 * 1024; // 1 GB

    /// <summary>Largest request the study-material upload endpoint accepts (video + form fields).</summary>
    public const long MaxMaterialRequestBytes = MaxVideoBytes + 8L * 1024 * 1024;

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".ppt", ".pptx", ".xls", ".xlsx", ".csv",
        ".txt", ".png", ".jpg", ".jpeg", ".webp", ".zip"
    };

    public static readonly IReadOnlySet<string> VideoExtensions = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".m4v", ".webm", ".mov"
    };

    // The server decides the content type from the extension — never trust the browser's value,
    // because files are served back to users (a ".txt" claiming "text/html" must not render as a page).
    private static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".pdf"] = "application/pdf",
        [".doc"] = "application/msword",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".ppt"] = "application/vnd.ms-powerpoint",
        [".pptx"] = "application/vnd.openxmlformats-officedocument.presentationml.presentation",
        [".xls"] = "application/vnd.ms-excel",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        [".csv"] = "text/csv",
        [".txt"] = "text/plain",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".zip"] = "application/zip",
        [".mp4"] = "video/mp4",
        [".m4v"] = "video/mp4",
        [".webm"] = "video/webm",
        [".mov"] = "video/quicktime",
    };

    // Types a browser/phone may show inline (everything else is always sent as a download).
    private static readonly HashSet<string> InlineSafeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "application/pdf", "text/plain", "image/png", "image/jpeg", "image/webp",
        "video/mp4", "video/webm", "video/quicktime"
    };

    public static bool IsVideo(string? fileName) =>
        !string.IsNullOrEmpty(fileName) && VideoExtensions.Contains(Path.GetExtension(fileName));

    public static bool IsPdf(string? fileName) =>
        !string.IsNullOrEmpty(fileName) && string.Equals(Path.GetExtension(fileName), ".pdf", StringComparison.OrdinalIgnoreCase);

    /// <summary>Content type for a file name, from its extension.</summary>
    public static string ContentTypeFor(string? fileName)
    {
        var ext = string.IsNullOrEmpty(fileName) ? string.Empty : Path.GetExtension(fileName);
        return ContentTypes.TryGetValue(ext, out var type) ? type : "application/octet-stream";
    }

    public static bool CanShowInline(string contentType) => InlineSafeTypes.Contains(contentType);

    /// <summary>Homework, notice and photo attachments: documents/images up to 15 MB.</summary>
    public static Task<Attachment> SaveValidatedAttachmentAsync(
        IAppDbContext db,
        IFileStorageService fileStorage,
        Stream content,
        string fileName,
        string contentType,
        long length,
        Guid uploadedByUserId,
        CancellationToken ct)
    {
        if (length <= 0 || length > MaxGeneralBytes)
            throw new DomainException("INVALID_FILE_SIZE", "File must be between 1 byte and 15 MB.", 400);

        var safeName = Path.GetFileName(fileName);
        var ext = Path.GetExtension(safeName);
        if (string.IsNullOrEmpty(ext) || !DocumentExtensions.Contains(ext))
            throw new DomainException("INVALID_FILE_TYPE", $"File type '{ext}' is not allowed. Supported: PDF, Office docs, images, CSV, TXT, ZIP.", 400);

        return StoreAsync(db, fileStorage, content, safeName, length, uploadedByUserId, ct);
    }

    /// <summary>Study material: videos up to 1 GB, documents up to 50 MB.</summary>
    public static Task<Attachment> SaveStudyMaterialFileAsync(
        IAppDbContext db,
        IFileStorageService fileStorage,
        Stream content,
        string fileName,
        long length,
        Guid uploadedByUserId,
        CancellationToken ct)
    {
        var safeName = Path.GetFileName(fileName);
        var ext = Path.GetExtension(safeName);
        var isVideo = !string.IsNullOrEmpty(ext) && VideoExtensions.Contains(ext);
        if (!isVideo && (string.IsNullOrEmpty(ext) || !DocumentExtensions.Contains(ext)))
            throw new DomainException("INVALID_FILE_TYPE",
                "This file type can't be uploaded. Use a video (MP4, MOV, WebM), PDF, Word, PowerPoint, Excel, image, text or ZIP file.", 400);

        if (length <= 0)
            throw new DomainException("INVALID_FILE_SIZE", "The file is empty.", 400);
        if (isVideo && length > MaxVideoBytes)
            throw new DomainException("INVALID_FILE_SIZE", "Videos can be up to 1 GB. Please compress the video or upload it to YouTube and share the link.", 400);
        if (!isVideo && length > MaxMaterialDocumentBytes)
            throw new DomainException("INVALID_FILE_SIZE", "Files can be up to 50 MB.", 400);

        return StoreAsync(db, fileStorage, content, safeName, length, uploadedByUserId, ct);
    }

    private static async Task<Attachment> StoreAsync(
        IAppDbContext db,
        IFileStorageService fileStorage,
        Stream content,
        string safeName,
        long length,
        Guid uploadedByUserId,
        CancellationToken ct)
    {
        var contentType = ContentTypeFor(safeName);

        // Hash while the file is copied to storage — large videos are never held in memory.
        await using var hashing = new HashingReadStream(content);
        var storageKey = await fileStorage.SaveAsync(hashing, safeName, contentType, ct);
        if (hashing.BytesRead <= 0)
        {
            await fileStorage.DeleteAsync(storageKey, ct);
            throw new DomainException("INVALID_FILE_SIZE", "The file is empty.", 400);
        }

        var entity = new Attachment
        {
            OriginalFileName = safeName,
            StorageKey = storageKey,
            ContentType = contentType,
            SizeBytes = hashing.BytesRead > 0 ? hashing.BytesRead : length,
            ChecksumSha256 = hashing.GetHashHex(),
            UploadedByUserId = uploadedByUserId
        };
        db.Attachments.Add(entity);
        return entity;
    }

    /// <summary>Read-only pass-through stream that computes SHA-256 of everything read.</summary>
    private sealed class HashingReadStream(Stream inner) : Stream
    {
        private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        public long BytesRead { get; private set; }

        public string GetHashHex() => Convert.ToHexStringLower(_hash.GetHashAndReset());

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position { get => BytesRead; set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var n = inner.Read(buffer, offset, count);
            Track(buffer.AsSpan(offset, n));
            return n;
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            var n = await inner.ReadAsync(buffer, cancellationToken);
            Track(buffer.Span[..n]);
            return n;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        private void Track(ReadOnlySpan<byte> data)
        {
            if (data.Length == 0) return;
            _hash.AppendData(data);
            BytesRead += data.Length;
        }

        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing) _hash.Dispose();
            base.Dispose(disposing);
        }
    }
}
