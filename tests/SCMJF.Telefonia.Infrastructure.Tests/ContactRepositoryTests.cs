using SCMJF.Telefonia.Core.Entities;
using SCMJF.Telefonia.Infrastructure.Data;

namespace SCMJF.Telefonia.Infrastructure.Tests;

public sealed class ContactRepositoryTests
{
    [Fact]
    public async Task AddAsyncRejectsASecondActiveContactForTheSameTrimmedExtension()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var repository = new ContactRepository(factory);
        var now = DateTimeOffset.UtcNow;
        await repository.AddAsync(CreateContact(" 2197 ", "Primeiro", true, now), cancellationToken);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => repository.AddAsync(CreateContact("2197", "Segundo", true, now), cancellationToken));

        Assert.Contains("2197", exception.Message, StringComparison.Ordinal);
        var active = await repository.GetActiveByExtensionAsync("2197", cancellationToken);
        Assert.NotNull(active);
        Assert.Equal("Primeiro", active.Name);
        Assert.Equal("2197", active.Extension);
    }

    [Fact]
    public async Task AddAsyncAllowsAnInactiveHistoricalContactForTheSameExtension()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        using var temporary = new TemporaryApplicationDirectory();
        var factory = await TestDatabase.CreateAsync(temporary.Paths);
        var repository = new ContactRepository(factory);
        var now = DateTimeOffset.UtcNow;

        await repository.AddAsync(CreateContact("2197", "Ativo", true, now), cancellationToken);
        await repository.AddAsync(CreateContact("2197", "Histórico", false, now), cancellationToken);

        var contacts = await repository.SearchAsync("2197", cancellationToken);
        Assert.Equal(2, contacts.Count);
    }

    private static Contact CreateContact(
        string extension,
        string name,
        bool isActive,
        DateTimeOffset now) => new()
        {
            Id = Guid.NewGuid(),
            Extension = extension,
            Name = name,
            IsActive = isActive,
            CreatedAtUtc = now,
            UpdatedAtUtc = now
        };
}
