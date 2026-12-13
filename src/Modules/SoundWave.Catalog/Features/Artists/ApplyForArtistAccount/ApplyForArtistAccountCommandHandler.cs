using MassTransit;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Contracts.IntegrationEvents;
using SoundWave.Catalog.Data.Entities;
using SoundWave.Catalog.Data.IRepository;
using SoundWave.SharedKernel.Common;
using SoundWave.SharedKernel.Data;
using SoundWave.SharedKernel.Web;

namespace SoundWave.Catalog.Features.Artists.ApplyForArtistAccount;

/// <summary>
/// Handles submitting an application for an artist account in the catalog module.
/// </summary>
internal class ApplyForArtistAccountCommandHandler(
    ICatalogRepository<ArtistAccountApproval> approvalRepository,
    ICurrentUserService currentUserService,
    IPublishEndpoint publishEndpoint,
    ILogger<ApplyForArtistAccountCommandHandler> logger)
    : IRequestHandler<ApplyForArtistAccountCommand, Result<CatalogError, Guid>>
{
    public async Task<Result<CatalogError, Guid>> Handle(
        ApplyForArtistAccountCommand request,
        CancellationToken cancellationToken)
    {
        var validationResult = await ValidateAsync(cancellationToken);
        if (!validationResult.IsSuccess)
            return validationResult;

        return await CreateAndSaveApplicationAsync(request, cancellationToken);
    }

    #region Private Methods

    private async Task<Result<CatalogError, Guid>> ValidateAsync(CancellationToken cancellationToken)
    {
        if (!currentUserService.IsAuthenticated || !currentUserService.UserId.HasValue || currentUserService.UserId.Value == Guid.Empty)
        {
            logger.LogWarning("Artist application rejected — user is not authenticated");
            return Result<CatalogError, Guid>.Failure(CatalogError.UserNotAuthenticated);
        }

        var userId = currentUserService.UserId.Value;
        var exists = await approvalRepository.GetAll().AnyAsync(a => a.UserId == userId, cancellationToken);
        if (exists)
        {
            logger.LogWarning("Artist application rejected — user {UserId} already submitted an application", userId);
            return Result<CatalogError, Guid>.Failure(CatalogError.ArtistApplicationAlreadyExists);
        }

        return Result<CatalogError, Guid>.Success(default);
    }

    private async Task<Result<CatalogError, Guid>> CreateAndSaveApplicationAsync(
        ApplyForArtistAccountCommand request,
        CancellationToken cancellationToken)
    {
        var approval = new ArtistAccountApproval
        {
            UserId = currentUserService.UserId!.Value,
            StageName = request.StageName,
            Bio = request.Bio,
            Status = ArtistApprovalStatus.Pending
        };

        await approvalRepository.Add(approval, cancellationToken);
        await publishEndpoint.Publish(new ArtistApplicationSubmittedEvent(approval.Id, approval.UserId, approval.StageName), cancellationToken);

        try
        {
            await approvalRepository.SaveChanges(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueConstraintViolation())
        {
            logger.LogWarning("Artist application rejected by unique constraint — user {UserId} already has a pending application", approval.UserId);
            return Result<CatalogError, Guid>.Failure(CatalogError.ArtistApplicationAlreadyExists, "You already have a pending artist application.");
        }

        logger.LogInformation("Artist application {ApprovalId} submitted by user {UserId} with stage name {StageName}", approval.Id, approval.UserId, approval.StageName);
        return Result<CatalogError, Guid>.Success(approval.Id);
    }

    #endregion
}
