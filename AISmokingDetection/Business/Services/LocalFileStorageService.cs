using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.Business.Exceptions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AISmokingDetection.Business.Services
{
    public class LocalFileStorageService : IFileStorageService
    {
        private readonly string _storagePath;
        private readonly ILogger<LocalFileStorageService> _logger;

        public LocalFileStorageService()
            : this(
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "AISmokingDetection",
                    "FaceStorage"),
                NullLogger<LocalFileStorageService>.Instance)
        {
        }

        public LocalFileStorageService(string storagePath)
            : this(
                storagePath,
                NullLogger<LocalFileStorageService>.Instance)
        {
        }

        public LocalFileStorageService(
            ILogger<LocalFileStorageService> logger)
            : this(
                Path.Combine(
                    Environment.GetFolderPath(
                        Environment.SpecialFolder.LocalApplicationData),
                    "AISmokingDetection",
                    "FaceStorage"),
                logger)
        {
        }

        public LocalFileStorageService(
            string storagePath,
            ILogger<LocalFileStorageService> logger)
        {
            if (string.IsNullOrWhiteSpace(storagePath))
            {
                throw new ArgumentException(
                    "Storage path is required.",
                    nameof(storagePath));
            }

            _storagePath = Path.GetFullPath(storagePath);
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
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

            var expectedLength = ValidateUploadContent(content, maxBytes);

            await ValidateActualUploadContentAsync(
                content,
                expectedLength,
                maxBytes,
                cancellationToken);

            Directory.CreateDirectory(_storagePath);

            var filePath = Path.Combine(_storagePath, storageKey);
            var temporaryPath = Path.Combine(
                _storagePath,
                $"{Guid.NewGuid():N}.uploading");

            try
            {
                await using (var output = new FileStream(
                    temporaryPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    FileOptions.Asynchronous))
                {
                    using var limitedContent = new LimitedReadStream(content, expectedLength);

                    await limitedContent.CopyToAsync(
                        output,
                        cancellationToken);
                }

                try
                {
                    File.Move(temporaryPath, filePath);
                }
                catch (IOException exception) when (File.Exists(filePath))
                {
                    throw new StorageKeyAlreadyExistsException(
                        storageKey,
                        exception);
                }
            }
            catch
            {
                try
                {
                    if (File.Exists(temporaryPath))
                    {
                        File.Delete(temporaryPath);
                    }
                }
                catch (Exception cleanupException)
                {
                    try
                    {
                        _logger.LogError(
                            cleanupException,
                            "Failed to delete temporary face reference upload file {TemporaryFileName} after upload failed.",
                            Path.GetFileName(temporaryPath));
                    }
                    catch
                    {
                    }
                }

                throw;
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

            var filePath = Path.Combine(_storagePath, storageKey);

            await using var input = new FileStream(
                filePath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                FileOptions.Asynchronous | FileOptions.SequentialScan);

            await input.CopyToAsync(destination, cancellationToken);
        }

        public Task DeleteAsync(
            string storageKey,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ValidateStorageKey(storageKey);

            var filePath = Path.Combine(_storagePath, storageKey);

            if (File.Exists(filePath))
            {
                File.Delete(filePath);
            }

            return Task.CompletedTask;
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
