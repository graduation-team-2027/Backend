using System.Data;
using AISmokingDetection.Business.Exceptions;
using AISmokingDetection.Business.Interfaces;
using AISmokingDetection.Data;
using AISmokingDetection.DTOs.Gallery;
using AISmokingDetection.Entities;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AISmokingDetection.Business.Services
{
    public class GalleryVersionService : IGalleryVersionService
    {
        private const int MaxModelVersionLength = 200;
        private const int MaxErrorMessageLength = 2000;

        private static readonly TimeSpan BuildLeaseDuration =
            TimeSpan.FromMinutes(5);

        private readonly AppDbContext _context;

        public GalleryVersionService(AppDbContext context)
        {
            _context = context;
        }

        public async Task IncrementDesiredVersionAsync(
            CancellationToken cancellationToken)
        {
            if (_context.Database.CurrentTransaction is null)
            {
                throw new InvalidOperationException(
                    "An active database transaction is required.");
            }


            var updatedAt = DateTime.UtcNow;

            var affectedRows = await _context.GalleryStates
                .Where(g => g.GalleryStateId == 1)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(g => g.DesiredVersion, g => g.DesiredVersion + 1)
                        .SetProperty(g => g.LastUpdatedAtUtc, updatedAt),
                    cancellationToken);

            if (affectedRows != 1)
            {
                throw new GalleryStateUnavailableException(
                    "GalleryState singleton is missing. Apply the Gallery Versioning migration before changing eligible face references.");
            }
        }

        public async Task<GalleryStateResponseDto> GetStateAsync(
            CancellationToken cancellationToken)
        {
            var state = await _context.GalleryStates
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    g => g.GalleryStateId == 1,
                    cancellationToken);

            if (state == null)
            {
                throw new GalleryStateUnavailableException(
                    "GalleryState singleton is missing. Apply the Gallery Versioning migration first.");
            }

            return new GalleryStateResponseDto
            {
                DesiredVersion = state.DesiredVersion,
                AppliedVersion = state.AppliedVersion,
                LastUpdatedAtUtc = state.LastUpdatedAtUtc,
                LastBuildCompletedAtUtc = state.LastBuildCompletedAtUtc
            };
        }

        public async Task<GalleryBuildResponseDto> StartBuildAsync(
            string modelVersion,
            string embeddingModelName,
            string embeddingModelVersion,
            string preprocessingVersion,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(modelVersion))
            {
                throw new ArgumentException(
                    "Model version is required.",
                    nameof(modelVersion));
            }

            modelVersion = modelVersion.Trim();

            if (string.IsNullOrWhiteSpace(embeddingModelName) ||
                string.IsNullOrWhiteSpace(embeddingModelVersion) ||
                string.IsNullOrWhiteSpace(preprocessingVersion))
            {
                throw new ArgumentException("Embedding model name, embedding model version, and preprocessing version are required.");
            }

            embeddingModelName = embeddingModelName.Trim();
            embeddingModelVersion = embeddingModelVersion.Trim();
            preprocessingVersion = preprocessingVersion.Trim();

            if (embeddingModelName.Length > MaxModelVersionLength ||
                embeddingModelVersion.Length > MaxModelVersionLength ||
                preprocessingVersion.Length > MaxModelVersionLength)
            {
                throw new ArgumentException("Embedding metadata values cannot exceed 200 characters.");
            }

            if (modelVersion.Length > MaxModelVersionLength)
            {
                throw new ArgumentException(
                    "Model version cannot exceed 200 characters.",
                    nameof(modelVersion));
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            var state = await GetGalleryStateForUpdateAsync(cancellationToken);

            if (state == null)
            {
                throw new GalleryStateUnavailableException(
                    "GalleryState singleton is missing. Apply the Gallery Versioning migration first.");
            }

            var now = DateTime.UtcNow;

            var activeBuild = await _context.GalleryBuilds
                .SingleOrDefaultAsync(
                    g => g.Status == GalleryBuildStatus.Processing,
                    cancellationToken);

            if (activeBuild != null)
            {
                if (activeBuild.LeaseExpiresAtUtc > now)
                {
                    throw new InvalidOperationException(
                        "Another gallery build is already processing.");
                }

                activeBuild.Status = GalleryBuildStatus.Failed;
                activeBuild.CompletedAtUtc = now;
                activeBuild.ErrorMessage = "Build lease expired.";

                await _context.SaveChangesAsync(cancellationToken);
            }

            var build = new GalleryBuild
            {
                Version = state.DesiredVersion,
                ModelVersion = modelVersion,
                EmbeddingModelName = embeddingModelName,
                EmbeddingModelVersion = embeddingModelVersion,
                PreprocessingVersion = preprocessingVersion,
                Status = GalleryBuildStatus.Processing,
                StartedAtUtc = now,
                LastHeartbeatAtUtc = now,
                LeaseExpiresAtUtc = now.Add(BuildLeaseDuration),
                LeaseToken = Guid.NewGuid()
            };

            _context.GalleryBuilds.Add(build);

            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (
                IsActiveBuildUniqueConstraintViolation(ex))
            {
                throw new InvalidOperationException(
                    "Another gallery build is already processing.",
                    ex);
            }

            await transaction.CommitAsync(cancellationToken);

            return MapBuild(build);
        }

        public async Task<GalleryBuildResponseDto> HeartbeatAsync(
            int galleryBuildId,
            Guid leaseToken,
            CancellationToken cancellationToken)
        {
            if (galleryBuildId <= 0)
            {
                throw new ArgumentException(
                    "Invalid gallery build ID.",
                    nameof(galleryBuildId));
            }

            if (leaseToken == Guid.Empty)
            {
                throw new ArgumentException(
                    "A valid lease token is required.",
                    nameof(leaseToken));
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            var state = await GetGalleryStateForUpdateAsync(cancellationToken);

            if (state == null)
            {
                throw new GalleryStateUnavailableException(
                    "GalleryState singleton is missing. Apply the Gallery Versioning migration first.");
            }

            var now = DateTime.UtcNow;
            var newExpiry = now.Add(BuildLeaseDuration);

            var affectedRows = await _context.GalleryBuilds
                .Where(g =>
                    g.GalleryBuildId == galleryBuildId &&
                    g.Status == GalleryBuildStatus.Processing &&
                    g.LeaseToken == leaseToken &&
                    g.LeaseExpiresAtUtc > now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(g => g.LastHeartbeatAtUtc, now)
                        .SetProperty(g => g.LeaseExpiresAtUtc, newExpiry),
                    cancellationToken);

            if (affectedRows != 1)
            {
                throw new InvalidOperationException(
                    "The gallery build lease is invalid, expired, or no longer active.");
            }

            var build = await _context.GalleryBuilds
                .AsNoTracking()
                .SingleAsync(
                    g => g.GalleryBuildId == galleryBuildId,
                    cancellationToken);

            await transaction.CommitAsync(cancellationToken);

            return MapBuild(build);
        }
        public async Task<GalleryBuildResponseDto> CompleteBuildAsync(
            int galleryBuildId,
            Guid leaseToken,
            bool success,
            string? errorMessage,
            CancellationToken cancellationToken)
        {
            if (galleryBuildId <= 0)
            {
                throw new ArgumentException(
                    "Invalid gallery build ID.",
                    nameof(galleryBuildId));
            }

            if (leaseToken == Guid.Empty)
            {
                throw new ArgumentException(
                    "A valid lease token is required.",
                    nameof(leaseToken));
            }

            if (success && !string.IsNullOrWhiteSpace(errorMessage))
            {
                throw new ArgumentException(
                    "Error message must be omitted when the build succeeds.",
                    nameof(errorMessage));
            }

            errorMessage = success ? null : errorMessage?.Trim();

            if (!success && string.IsNullOrWhiteSpace(errorMessage))
            {
                throw new ArgumentException(
                    "Error message is required when the build fails.",
                    nameof(errorMessage));
            }

            if (errorMessage?.Length > MaxErrorMessageLength)
            {
                throw new ArgumentException(
                    "Error message cannot exceed 2000 characters.",
                    nameof(errorMessage));
            }

            await using var transaction =
                await _context.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable,
                    cancellationToken);

            var state = await GetGalleryStateForUpdateAsync(cancellationToken);

            if (state == null)
            {
                throw new GalleryStateUnavailableException(
                    "GalleryState singleton is missing. Apply the Gallery Versioning migration first.");
            }

            var build = await _context.GalleryBuilds
                .SingleOrDefaultAsync(
                    g => g.GalleryBuildId == galleryBuildId,
                    cancellationToken);

            if (build == null)
            {
                throw new KeyNotFoundException(
                    "Gallery build was not found.");
            }

            var now = DateTime.UtcNow;

            if (build.Status != GalleryBuildStatus.Processing)
            {
                throw new InvalidOperationException(
                    "This gallery build has already been completed or is not processing.");
            }

            if (build.LeaseToken != leaseToken)
            {
                throw new InvalidOperationException(
                    "The gallery build lease token is invalid.");
            }

            if (build.LeaseExpiresAtUtc <= now)
            {
                throw new InvalidOperationException(
                    "The gallery build lease has expired.");
            }

            build.Status = success
                ? GalleryBuildStatus.Completed
                : GalleryBuildStatus.Failed;

            build.CompletedAtUtc = now;
            build.ErrorMessage = errorMessage;

            state.LastBuildCompletedAtUtc = now;
            state.LastUpdatedAtUtc = now;

            if (success &&
                (!state.AppliedVersion.HasValue ||
                 build.Version > state.AppliedVersion.Value))
            {
                state.AppliedVersion = build.Version;
            }

            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return MapBuild(build);
        }

        public async Task LockGalleryStateForUpdateAsync(
            CancellationToken cancellationToken)
        {
            if (_context.Database.CurrentTransaction is null)
            {
                throw new InvalidOperationException(
                    "An active database transaction is required.");
            }

            GalleryState? state;

            if (_context.Database.IsSqlServer())
            {
                state = await _context.GalleryStates
                    .FromSqlInterpolated(
                        $"SELECT * FROM [dbo].[GalleryStates] WITH (UPDLOCK, HOLDLOCK) WHERE [GalleryStateId] = {1}")
                    .AsNoTracking()
                    .SingleOrDefaultAsync(cancellationToken);
            }
            else
            {
                state = await _context.GalleryStates
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        g => g.GalleryStateId == 1,
                        cancellationToken);
            }

            if (state is null)
            {
                throw new InvalidOperationException(
                    "Gallery state was not found.");
            }
        }
private async Task<GalleryState?> GetGalleryStateForUpdateAsync(
            CancellationToken cancellationToken)
        {
            if (_context.Database.IsSqlServer())
            {
                return await _context.GalleryStates
                    .FromSqlInterpolated(
                        $"SELECT * FROM [dbo].[GalleryStates] WITH (UPDLOCK, HOLDLOCK) WHERE [GalleryStateId] = {1}")
                    .SingleOrDefaultAsync(cancellationToken);
            }

            return await _context.GalleryStates
                .SingleOrDefaultAsync(
                    g => g.GalleryStateId == 1,
                    cancellationToken);
        }
        private static bool IsActiveBuildUniqueConstraintViolation(
            DbUpdateException exception)
        {
            for (Exception? current = exception;
                 current != null;
                 current = current.InnerException)
            {
                if (current is SqlException sqlException &&
                    (sqlException.Number == 2601 ||
                     sqlException.Number == 2627) &&
                    sqlException.Message.Contains(
                        "IX_GalleryBuilds_ActiveProcessing",
                        StringComparison.Ordinal))
                {
                    return true;
                }
            }

            return false;
        }

        private static GalleryBuildResponseDto MapBuild(
            GalleryBuild build)
        {
            return new GalleryBuildResponseDto
            {
                GalleryBuildId = build.GalleryBuildId,
                Version = build.Version,
                ModelVersion = build.ModelVersion,
                EmbeddingModelName = build.EmbeddingModelName,
                EmbeddingModelVersion = build.EmbeddingModelVersion,
                PreprocessingVersion = build.PreprocessingVersion,
                Status = build.Status,
                StartedAtUtc = build.StartedAtUtc,
                LastHeartbeatAtUtc = build.LastHeartbeatAtUtc,
                LeaseExpiresAtUtc = build.LeaseExpiresAtUtc,
                LeaseToken = build.LeaseToken,
                CompletedAtUtc = build.CompletedAtUtc,
                ErrorMessage = build.ErrorMessage
            };
        }
    }
}
