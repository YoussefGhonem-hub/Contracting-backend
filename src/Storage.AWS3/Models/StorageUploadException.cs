namespace Storage.AWS3.Models;

/// <summary>
/// Thrown when a file could not be stored in S3 — a timeout, a network failure, a rejected
/// request. Typed rather than letting the raw <c>AmazonS3Exception</c> escape, so the API can
/// answer "the upload failed, try again" (503) instead of a bare 500 that tells the user nothing
/// and looks identical to a genuine bug.
///
/// Carries the file's name and size because that is what makes the log row actionable: a 180 MB
/// DWG timing out and a 2 KB file failing are completely different problems, and without these
/// two numbers the log cannot tell them apart.
/// </summary>
public class StorageUploadException : Exception
{
    public string? FileName { get; }
    public long FileSizeBytes { get; }

    public StorageUploadException(string? fileName, long fileSizeBytes, Exception innerException)
        : base(BuildMessage(fileName, fileSizeBytes, innerException), innerException)
    {
        FileName = fileName;
        FileSizeBytes = fileSizeBytes;
    }

    private static string BuildMessage(string? fileName, long sizeBytes, Exception inner)
        => $"Upload of '{fileName}' ({sizeBytes / 1024d / 1024d:F1} MB) to S3 failed: {inner.Message}";
}
