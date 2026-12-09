using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.Business.Exceptions;
using AISmokingDetection.Data;
using AISmokingDetection.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Data;
using System.Buffers.Binary;
using OpenCvSharp;

using Microsoft.Extensions.Logging;
namespace AISmokingDetection.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class FaceReferenceController : ControllerBase
    {
        private const long MaxFileSize = 5 * 1024 * 1024;

        private readonly AppDbContext _context;
        private readonly IFileStorageService _fileStorage;
        private readonly IGalleryVersionService _galleryVersionService;
        private readonly ILogger<FaceReferenceController> _logger;
        public FaceReferenceController(
            AppDbContext context,
            IFileStorageService fileStorage,
            IGalleryVersionService galleryVersionService,
            ILogger<FaceReferenceController> logger)
        {
            _context = context;
            _fileStorage = fileStorage;
            _galleryVersionService = galleryVersionService;
            _logger = logger;
        }

        [Authorize(Roles = "Administrator")]
        [HttpPost("{participantId:int}")]
        [RequestSizeLimit(MaxFileSize + 1024 * 1024)]
        public async Task<IActionResult> UploadFaceReference(
            int participantId,
            IFormFile? image,
            CancellationToken cancellationToken)
        {
            if (image == null || image.Length == 0)
            {
                return BadRequest(new
                {
                    message = "An image file is required."
                });
            }

            if (image.Length > MaxFileSize)
            {
                return StatusCode(StatusCodes.Status413PayloadTooLarge, new
                {
                    message = "Maximum image size is 5 MB."
                });
            }

            var participant = await _context.Participants
                .AsNoTracking()
                .AnyAsync(
                    p => p.ParticipantId == participantId && p.IsActive,
                    cancellationToken);

            if (!participant)
            {
                return NotFound(new
                {
                    message = "Active participant not found."
                });
            }

            var extension = Path.GetExtension(image.FileName)
                .ToLowerInvariant();

            if (extension != ".jpg" &&
                extension != ".jpeg" &&
                extension != ".png")
            {
                return BadRequest(new
                {
                    message = "Only JPG and PNG images are allowed."
                });
            }

            byte[] imageBytes;

            await using (var input = image.OpenReadStream())
            using (var buffer = new MemoryStream())
            {
                var chunk = new byte[81920];
                int bytesRead;

                while ((bytesRead = await input.ReadAsync(
                    chunk.AsMemory(),
                    cancellationToken)) > 0)
                {
                    if (buffer.Length + bytesRead > MaxFileSize)
                    {
                        return StatusCode(
                            StatusCodes.Status413PayloadTooLarge,
                            new
                            {
                                message = "Maximum image size is 5 MB."
                            });
                    }

                    await buffer.WriteAsync(
                        chunk.AsMemory(0, bytesRead),
                        cancellationToken);
                }

                imageBytes = buffer.ToArray();
            }

            if (!TryGetImageDimensions(
                imageBytes,
                out var isPng,
                out var imageWidth,
                out var imageHeight))
            {
                return BadRequest(new
                {
                    message = "The uploaded file is not a valid JPG or PNG image."
                });
            }

            var extensionMatchesFormat =
                isPng
                    ? extension == ".png"
                    : extension == ".jpg" || extension == ".jpeg";

            if (!extensionMatchesFormat)
            {
                return BadRequest(new
                {
                    message = "The file extension does not match the actual image format."
                });
            }

            const int maxImageDimension = 8192;
            const long maxImagePixels = 25_000_000;

            if (imageWidth > maxImageDimension ||
                imageHeight > maxImageDimension ||
                (long)imageWidth * imageHeight > maxImagePixels)
            {
                return BadRequest(new
                {
                    message = "Image dimensions exceed the allowed limits."
                });
            }

            try
            {
                using var decodedImage = Cv2.ImDecode(
                    imageBytes,
                    ImreadModes.Color);

                if (decodedImage.Empty() ||
                    decodedImage.Width != imageWidth ||
                    decodedImage.Height != imageHeight)
                {
                    return BadRequest(new
                    {
                        message = "The uploaded image could not be decoded correctly."
                    });
                }
            }
            catch (OpenCvSharpException)
            {
                return BadRequest(new
                {
                    message = "The uploaded image is corrupted or unsupported."
                });
            }
            var storageKey = $"{Guid.NewGuid():N}{extension}";
            var storageUploaded = false;

            try
            {
                var contentType = extension == ".png"
                    ? "image/png"
                    : "image/jpeg";

                await using (var content = new MemoryStream(
                    imageBytes,
                    writable: false))
                {
                    await _fileStorage.UploadAsync(
                        storageKey,
                        content,
                        contentType,
                        MaxFileSize,
                        cancellationToken);

                    storageUploaded = true;
                }

                var metadata = new FaceReferenceMetadata
                {
                    ParticipantId = participantId,
                    StorageKey = storageKey,
                    CreatedAt = DateTime.UtcNow,
                    IsActive = true,
                    Status = EnrollmentStatus.Pending,
                    FailureReason = null
                };

                _context.FaceReferenceMetadata.Add(metadata);

                await _context.SaveChangesAsync(cancellationToken);

                return StatusCode(
                    StatusCodes.Status201Created,
                    new
                    {
                        metadata.FaceReferenceMetadataId,
                        metadata.ParticipantId,
                        metadata.CreatedAt,
                        metadata.IsActive,
                        metadata.Status
                    });
            }
            catch (StorageKeyAlreadyExistsException)
            {
                return Conflict(new
                {
                    message = "A file with the generated storage key already exists. Please retry the upload."
                });
            }
            catch
            {
                if (storageUploaded)
                {
                    try
                    {
                        await _fileStorage.DeleteAsync(
                            storageKey,
                            CancellationToken.None);
                    }
                    catch (Exception cleanupException)
                    {
                        _logger.LogError(
                            cleanupException,
                            "Failed to delete uploaded face reference file after metadata persistence failed.");
                    }
                }

                throw;
            }
        }

        [Authorize(Roles = "Administrator")]
        [HttpGet("participant/{participantId:int}")]
        public async Task<IActionResult> GetParticipantFaceReferences(
            int participantId,
            CancellationToken cancellationToken)
        {
            var participantExists = await _context.Participants
                .AsNoTracking()
                .AnyAsync(
                    p => p.ParticipantId == participantId,
                    cancellationToken);

            if (!participantExists)
            {
                return NotFound(new
                {
                    message = "Participant not found."
                });
            }

            var references = await _context.FaceReferenceMetadata
                .AsNoTracking()
                .Where(r => r.ParticipantId == participantId)
                .OrderByDescending(r => r.CreatedAt)
                .Select(r => new
                {
                    r.FaceReferenceMetadataId,
                    r.ParticipantId,
                    r.CreatedAt,
                    r.IsActive,
                    r.Status,
                    r.FailureReason
                })
                .ToListAsync(cancellationToken);

            return Ok(references);
        }

        [Authorize(Roles = "Administrator")]
        [HttpPatch("{id:int}/revoke")]
        public async Task<IActionResult> RevokeFaceReference(
            int id,
            CancellationToken cancellationToken)
        {
            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            await _galleryVersionService.LockGalleryStateForUpdateAsync(
                cancellationToken);

            var reference = await _context.FaceReferenceMetadata
                .Include(r => r.Participant)
                .FirstOrDefaultAsync(
                    r => r.FaceReferenceMetadataId == id,
                    cancellationToken);

            if (reference == null)
            {
                return NotFound(new
                {
                    message = "Face reference not found."
                });
            }

            if (reference.Status == EnrollmentStatus.Revoked ||
                !reference.IsActive)
            {
                return Conflict(new
                {
                    message = "Face reference has already been revoked."
                });
            }

            var affectsGallery =
                reference.IsActive &&
                reference.Status == EnrollmentStatus.Ready &&
                reference.Participant.IsActive;

            reference.IsActive = false;
            reference.Status = EnrollmentStatus.Revoked;

            await _context.SaveChangesAsync(cancellationToken);

            if (affectsGallery)
            {
                await _galleryVersionService
                    .IncrementDesiredVersionAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);

            return Ok(new
            {
                reference.FaceReferenceMetadataId,
                reference.ParticipantId,
                reference.CreatedAt,
                reference.IsActive,
                reference.Status,
                message = "Face reference revoked successfully. Stored file was retained."
            });
        }

        private static bool TryGetImageDimensions(
            byte[] imageBytes,
            out bool isPng,
            out int width,
            out int height)
        {
            isPng = false;
            width = 0;
            height = 0;

            if (imageBytes.Length >= 24 &&
                imageBytes[0] == 0x89 &&
                imageBytes[1] == 0x50 &&
                imageBytes[2] == 0x4E &&
                imageBytes[3] == 0x47 &&
                imageBytes[4] == 0x0D &&
                imageBytes[5] == 0x0A &&
                imageBytes[6] == 0x1A &&
                imageBytes[7] == 0x0A)
            {
                var ihdrLength =
                    BinaryPrimitives.ReadUInt32BigEndian(
                        imageBytes.AsSpan(8, 4));

                var isIhdr =
                    imageBytes[12] == 0x49 &&
                    imageBytes[13] == 0x48 &&
                    imageBytes[14] == 0x44 &&
                    imageBytes[15] == 0x52;

                if (ihdrLength != 13 || !isIhdr)
                {
                    return false;
                }

                var pngWidth =
                    BinaryPrimitives.ReadUInt32BigEndian(
                        imageBytes.AsSpan(16, 4));

                var pngHeight =
                    BinaryPrimitives.ReadUInt32BigEndian(
                        imageBytes.AsSpan(20, 4));

                if (pngWidth == 0 ||
                    pngHeight == 0 ||
                    pngWidth > int.MaxValue ||
                    pngHeight > int.MaxValue)
                {
                    return false;
                }

                width = (int)pngWidth;
                height = (int)pngHeight;
                isPng = true;

                return true;
            }

            return TryGetJpegDimensions(
                imageBytes,
                out width,
                out height);
        }

        private static bool TryGetJpegDimensions(
            byte[] imageBytes,
            out int width,
            out int height)
        {
            width = 0;
            height = 0;

            if (imageBytes.Length < 4 ||
                imageBytes[0] != 0xFF ||
                imageBytes[1] != 0xD8)
            {
                return false;
            }

            var offset = 2;

            while (offset < imageBytes.Length)
            {
                if (imageBytes[offset] != 0xFF)
                {
                    return false;
                }

                while (offset < imageBytes.Length &&
                       imageBytes[offset] == 0xFF)
                {
                    offset++;
                }

                if (offset >= imageBytes.Length)
                {
                    return false;
                }

                var marker = imageBytes[offset++];

                if (marker == 0xD9 || marker == 0xDA)
                {
                    return false;
                }

                if (marker == 0xD8 ||
                    marker == 0x01 ||
                    (marker >= 0xD0 && marker <= 0xD7))
                {
                    continue;
                }

                if (offset + 2 > imageBytes.Length)
                {
                    return false;
                }

                var segmentLength =
                    (imageBytes[offset] << 8) |
                    imageBytes[offset + 1];

                if (segmentLength < 2 ||
                    offset + segmentLength > imageBytes.Length)
                {
                    return false;
                }

                var isStartOfFrame =
                    marker == 0xC0 ||
                    marker == 0xC1 ||
                    marker == 0xC2 ||
                    marker == 0xC3 ||
                    marker == 0xC5 ||
                    marker == 0xC6 ||
                    marker == 0xC7 ||
                    marker == 0xC9 ||
                    marker == 0xCA ||
                    marker == 0xCB ||
                    marker == 0xCD ||
                    marker == 0xCE ||
                    marker == 0xCF;

                if (isStartOfFrame)
                {
                    if (segmentLength < 7)
                    {
                        return false;
                    }

                    height =
                        (imageBytes[offset + 3] << 8) |
                        imageBytes[offset + 4];

                    width =
                        (imageBytes[offset + 5] << 8) |
                        imageBytes[offset + 6];

                    return width > 0 && height > 0;
                }

                offset += segmentLength;
            }

            return false;
        }
    }
}
