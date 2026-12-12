using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Contracts.IntegrationEvents;
using SoundWave.Catalog.Data;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Catalog.Features.Artists.RejectArtistAccount;

/// <summary>
/// Handles rejecting an artist account application with a reason.
/// </summary>
internal class RejectArtistAccountCommandHandler(
    CatalogDbContext dbContext,
    ICatalogRepository<ArtistAccountApproval> approvalRepository,
    ICurrentUserService currentUserService,
    IPublishEndpoint publishEndpoint,
    ILogger<RejectArtistAccountCommandHandler> logger)
    : IRequestHandler<RejectArtistAccountCommand, Result<CatalogError, Guid>>
{
    public async Task<Result<CatalogError, Guid>> Handle(
        RejectArtistAccountCommand request,
        CancellationToken cancellationToken)
    {
        var (approval, validationError) = await GetAndValidateAsync(request.ApplicationId, cancellationToken);
        if (validationError != CatalogError.None)
            return Result<CatalogError, Guid>.Failure(validationError);

        return await RejectApplicationAsync(approval!, request.Reason, cancellationToken);
    }

    #region Private Methods

    private async Task<(ArtistAccountApproval? Approval, CatalogError Error)> GetAndValidateAsync(
        Guid applicationId,
        CancellationToken cancellationToken)
    {
        if (!currentUserService.IsAuthenticated || !currentUserService.UserId.HasValue || currentUserService.UserId.Value == Guid.Empty)
        {
            logger.LogWarning("Artist rejection failed — admin user is not authenticated");
            return (null, CatalogError.UserNotAuthenticated);
        }

        var approval = await approvalRepository.GetAll()
            .FirstOrDefaultAsync(a => a.Id == applicationId, cancellationToken);

        if (approval is null)
        {
            logger.LogWarning("Artist rejection failed — application not found");
            return (null, CatalogError.ArtistApplicationNotFound);
        }

        if (approval.Status != ArtistApprovalStatus.Pending)
        {
            logger.LogWarning("Artist rejection failed — application {ApplicationId} is already in status {Status}", approval.Id, approval.Status);
            return (null, CatalogError.ArtistApplicationAlreadyProcessed);
        }

        return (approval, CatalogError.None);
    }

    private async Task<Result<CatalogError, Guid>> RejectApplicationAsync(
        ArtistAccountApproval approval,
        string reason,
        CancellationToken cancellationToken)
    {
        var adminUserId = currentUserService.UserId!.Value;
        var now = DateTime.UtcNow;

        await using var transaction = dbContext.Database.CurrentTransaction is null
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var updated = await approvalRepository.GetAll()
            .Where(a => a.Id == approval.Id && a.Status == ArtistApprovalStatus.Pending)
            .ExecuteUpdateAsync(s => s
                .SetProperty(a => a.Status, ArtistApprovalStatus.Rejected)
                .SetProperty(a => a.RejectionReason, reason)
                .SetProperty(a => a.ReviewedBy, adminUserId)
                .SetProperty(a => a.ReviewedAt, now), cancellationToken);

        if (updated == 0)
        {
            logger.LogWarning("Artist rejection lost concurrency race — application {ApplicationId} was already processed", approval.Id);
            return Result<CatalogError, Guid>.Failure(CatalogError.ArtistApplicationAlreadyProcessed);
        }

        approval.Status = ArtistApprovalStatus.Rejected;
        approval.RejectionReason = reason;
        approval.ReviewedBy = adminUserId;
        approval.ReviewedAt = now;

        await publishEndpoint.Publish(new ArtistApplicationRejectedEvent(approval.Id, approval.UserId, approval.RejectionReason), cancellationToken);

        await approvalRepository.SaveChanges(cancellationToken);

        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Artist application {ApplicationId} rejected by admin {AdminId} with reason: {Reason}", approval.Id, adminUserId, reason);
        return Result<CatalogError, Guid>.Success(approval.Id);
    }

    #endregion
}
