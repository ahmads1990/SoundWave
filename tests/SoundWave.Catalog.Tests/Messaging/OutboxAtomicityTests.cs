using FluentAssertions;
using MassTransit.EntityFrameworkCoreIntegration;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Moq;
using SoundWave.Catalog.Common;
using SoundWave.Catalog.Data;
using SoundWave.Catalog.Data.Entities;
using SoundWave.SharedKernel.Data;
using SoundWave.SharedKernel.Interfaces;

namespace SoundWave.Catalog.Tests.Messaging;

public class OutboxAtomicityTests : CatalogIntegrationTestBase
{
    [Fact]
    public async Task SaveChangesAsync_ShouldPersistStagedSharedKernelOutboxMessages_InSameTransaction()
    {
        var connection = DbContext.Database.GetDbConnection();
        var currentUserMock = new Mock<ICurrentUserService>();
        currentUserMock.Setup(x => x.UserId).Returns(Guid.Empty);

        var sharedOptions = new DbContextOptionsBuilder<SharedKernelDbContext>()
            .UseSqlServer(connection)
            .Options;
        await using var outboxDb = new SharedKernelDbContext(sharedOptions, currentUserMock.Object);

        var transaction = DbContext.Database.CurrentTransaction!.GetDbTransaction();
        outboxDb.Database.UseTransaction(transaction);

        var catalogOptions = new DbContextOptionsBuilder<CatalogDbContext>()
            .UseSqlServer(connection)
            .Options;
        await using var catalogDb = new CatalogDbContext(catalogOptions, currentUserMock.Object, outboxDb);
        catalogDb.Database.UseTransaction(transaction);

        var outboxId = Guid.NewGuid();
        var messageId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        outboxDb.Set<OutboxState>().Add(new OutboxState
        {
            OutboxId = outboxId,
            Created = now,
            LockId = Guid.NewGuid()
        });
        outboxDb.Set<OutboxMessage>().Add(new OutboxMessage
        {
            OutboxId = outboxId,
            MessageId = messageId,
            SentTime = now,
            DestinationAddress = new Uri("rabbitmq://localhost/test"),
            ContentType = "application/vnd.masstransit+json",
            MessageType = "urn:message:TestEvent",
            Body = "{}"
        });

        catalogDb.Genres.Add(new Genre
        {
            Name = $"TestGenre-{Guid.NewGuid():N}",
            Type = GenreType.Genre
        });

        await catalogDb.SaveChangesAsync();

        outboxDb.ChangeTracker.HasChanges().Should().BeFalse();

        var persistedMessage = await outboxDb.Set<OutboxMessage>()
            .AsNoTracking()
            .FirstOrDefaultAsync(m => m.MessageId == messageId);

        persistedMessage.Should().NotBeNull();
        persistedMessage!.OutboxId.Should().Be(outboxId);
        persistedMessage.SequenceNumber.Should().BeGreaterThan(0);
    }
}
