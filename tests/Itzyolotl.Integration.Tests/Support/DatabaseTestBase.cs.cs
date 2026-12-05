using Itzyolotl.Domain.Entities;
using Itzyolotl.Application.Store;
using Itzyolotl.Contracts.Store;

namespace Itzyolotl.Integration.Tests.Support;

public abstract class DatabaseTestBase(SqlServerFixture fixture) : IAsyncLifetime
{
    protected SqlServerFixture Fixture { get; } = fixture;

    protected TestClock Clock { get; } =
        new(new DateTimeOffset(2026, 12, 2, 20, 0, 0, TimeSpan.FromHours(-6)));

    protected RecordingNotifier Notifier { get; } = new();

    public Task InitializeAsync() => Fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    protected static Order NewOrder(string customerName, DateTimeOffset createdAt, params OrderLine[] lines) =>
        new(Guid.NewGuid(), customerName, ServiceType.DineIn, lines, createdAt);
    protected async Task SetControlsAsync(
    bool ordersPaused,
    bool busyMode,
    bool acceptWhenClosed = false)
    {
        await using var db = Fixture.CreateContext();

        await new StoreControlsHandler(db).SetAsync(
            new StoreControlsDto(ordersPaused, busyMode, acceptWhenClosed),
            CancellationToken.None);
    }
}