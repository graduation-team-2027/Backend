using AISmokingDetection.Business.Interfaces;
using Amazon.S3;
using Amazon.S3.Model;
using System.Net;
using AISmokingDetection.Business.Exceptions;
using Microsoft.Extensions.Configuration;

namespace AISmokingDetection.Business.Services
{
    public class R2FileStorageService : IFileStorageService
    {
        private readonly IAmazonS3 _s3Client;
        private readonly string _bucketName;

        public R2FileStorageService(
            IAmazonS3 s3Client,
            IConfiguration configuration)
        {
            _s3Client = s3Client;

            _bucketName = configuration["CloudflareR2:BucketName"]
                ?? throw new InvalidOperationException(
                    "Cloudflare R2 bucket name is missing.");
        }

        public async Task UploadAsync(
            string storageKey,
            Stream content,
            string contentType,
            long maxBytes,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateStorageKey(storageKey);
            ArgumentNullException.ThrowIfNull(content);

            var contentLength = ValidateUploadContent(content, maxBytes);
            await ValidateActualUploadContentAsync(
                content,
                contentLength,
                maxBytes,
                cancellationToken);

            using var limitedContent = new LimitedReadStream(content, contentLength);

            var request = new PutObjectRequest
            {
                BucketName = _bucketName,
                Key = storageKey,
                InputStream = limitedContent,
                ContentType = contentType
            };

            request.AutoResetStreamPosition = false;
            request.IfNoneMatch = "*";
            request.UseChunkEncoding = false;
            request.Headers.ContentLength = contentLength;

            try
            {
                await _s3Client.PutObjectAsync(
                    request,
                    cancellationToken);
            }
            catch (AmazonS3Exception exception) when (
                exception.StatusCode == HttpStatusCode.PreconditionFailed)
            {
                throw new StorageKeyAlreadyExistsException(
                    storageKey,
                    exception);
            }
        }

        public async Task CopyToAsync(
            string storageKey,
            Stream destination,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateStorageKey(storageKey);
            ValidateDestination(destination);

            var request = new GetObjectRequest
            {
                BucketName = _bucketName,
                Key = storageKey
            };

            using var response = await _s3Client.GetObjectAsync(
                request,
                cancellationToken);

            await response.ResponseStream.CopyToAsync(
                destination,
                cancellationToken);
        }

        public async Task DeleteAsync(
            string storageKey,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateStorageKey(storageKey);

            var request = new DeleteObjectRequest
            {
                BucketName = _bucketName,
                Key = storageKey
            };

            await _s3Client.DeleteObjectAsync(
                request,
                cancellationToken);
        }

        private static long ValidateUploadContent(
            Stream content,
            long maxBytes)
        {
            if (maxBytes <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(maxBytes));
            }

            if (!content.CanSeek)
            {
                throw new NotSupportedException(
                    "Upload stream must support seeking so its size can be validated.");
            }

            var remainingLength = content.Length - content.Position;

            if (remainingLength < 0 || remainingLength > maxBytes)
            {
                throw new InvalidDataException(
                    $"Upload exceeds maximum allowed size of {maxBytes} bytes.");
            }

            return remainingLength;
        }
        private static async Task ValidateActualUploadContentAsync(
    Stream content,
    long expectedLength,
    long maxBytes,
    CancellationToken cancellationToken)
{
    var originalPosition = content.Position;
    var buffer = new byte[81920];
    long actualLength = 0;

    try
    {
        int bytesRead;

        while ((bytesRead = await content.ReadAsync(
            buffer.AsMemory(0, buffer.Length),
            cancellationToken)) > 0)
        {
            actualLength += bytesRead;

            if (actualLength > maxBytes)
            {
                throw new InvalidDataException(
                    $"Upload exceeds maximum allowed size of {maxBytes} bytes.");
            }
        }

        if (actualLength != expectedLength)
        {
            throw new InvalidDataException(
                "Actual upload content length does not match the reported stream length.");
        }
    }
    finally
    {
        content.Position = originalPosition;
    }
}
private static void ValidateDestination(Stream destination)
        {
            ArgumentNullException.ThrowIfNull(destination);

            if (!destination.CanWrite)
            {
                throw new ArgumentException(
                    "Destination stream must be writable.",
                    nameof(destination));
            }
        }

        private static void ValidateStorageKey(string storageKey)
        {
            if (string.IsNullOrWhiteSpace(storageKey) ||
                storageKey is "." or ".." ||
                storageKey.EndsWith(' ') ||
                storageKey.EndsWith('.') ||
                Path.IsPathRooted(storageKey) ||
                Path.GetInvalidFileNameChars().Any(character => storageKey.Contains(character)) ||
                storageKey != Path.GetFileName(storageKey) ||
                storageKey.Contains('/') ||
                storageKey.Contains('\\') ||
                IsReservedWindowsDeviceName(storageKey))
            {
                throw new ArgumentException("Invalid storage key.");
            }
        }

        private static bool IsReservedWindowsDeviceName(string storageKey)
        {
            var normalizedKey = storageKey.TrimEnd(' ', '.');
            var firstDot = normalizedKey.IndexOf('.');
            var deviceName = firstDot >= 0
                ? normalizedKey[..firstDot]
                : normalizedKey;

            deviceName = deviceName.TrimEnd(' ', '.');

            if (deviceName.Equals("CON", StringComparison.OrdinalIgnoreCase) ||
                deviceName.Equals("PRN", StringComparison.OrdinalIgnoreCase) ||
                deviceName.Equals("AUX", StringComparison.OrdinalIgnoreCase) ||
                deviceName.Equals("NUL", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (deviceName.Length != 4 ||
                !(deviceName.StartsWith("COM", StringComparison.OrdinalIgnoreCase) ||
                  deviceName.StartsWith("LPT", StringComparison.OrdinalIgnoreCase)))
            {
                return false;
            }

            return deviceName[3] is >= '1' and <= '9'
                or '\u00B9'
                or '\u00B2'
                or '\u00B3';
        }
    }
}
