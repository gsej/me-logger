using System.Net;
using System.Net.Http.Json;
using Api.Controllers.Models;
using AwesomeAssertions;

namespace Tests.Integration;

public class BackupApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Backup_ForANonAdmin_IsForbidden()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.BobKey);

        var response = await client.GetAsync("/api/backup");

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Restore_ForANonAdmin_IsForbiddenAndChangesNothing()
    {
        var alice = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await alice.PostAsJsonAsync("/api/events", new CreateEventRequest(Description: "Felt dizzy"));

        var bob = _factory.CreateClientWithKey(ApiTestFactory.BobKey);
        var response = await bob.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.BobUserId) },
            Array.Empty<EventTypeRecord>(),
            Array.Empty<EventRecord>()));

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var backup = await alice.GetFromJsonAsync<Backup>("/api/backup");
        backup!.Events!.Should().ContainSingle();
    }

    [Fact]
    public async Task Backup_WithoutApiKey_ReturnsUnauthorized()
    {
        var response = await _factory.CreateClientWithKey(null).GetAsync("/api/backup");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Backup_IncludesArchivedTypesAndDeletedEvents_AndRestoresThemExactly()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        var type = await EventTypesApiTests.Create(client,
            new CreateEventTypeRequest("Took laxative", true, "pills", DefaultQuantity: 0.5m, HasText: true, TextLabel: "Which?",
                Tags: ["Worked", "Didn't"]));
        var logged = await client.PostAsJsonAsync("/api/events",
            new CreateEventRequest(type.EventTypeId, Quantity: 2.5m, Text: "Senna", Notes: "n", Tags: ["Worked"]));
        var deleted = (await (await client.PostAsJsonAsync("/api/events", new CreateEventRequest(Description: "oops")))
            .Content.ReadFromJsonAsync<EventRecord>())!;
        await client.DeleteAsync($"/api/events/{deleted.EventId}");
        await client.DeleteAsync($"/api/event-types/{type.EventTypeId}");
        logged.EnsureSuccessStatusCode();

        var backup = (await client.GetFromJsonAsync<Backup>("/api/backup"))!;
        backup.EventTypes.Should().ContainSingle(t => t.Archived);
        backup.Events.Should().HaveCount(2).And.Contain(e => e.Deleted).And.Contain(e => e.Text == "Senna");
        backup.EventTypes!.Single().Should().Match<EventTypeRecord>(t =>
            t.DefaultQuantity == 0.5m && t.HasText && t.TextLabel == "Which?");
        backup.EventTypes!.Single().Tags.Should().Equal("Worked", "Didn't");
        backup.Events.Should().ContainSingle(e => e.Tags!.SequenceEqual(new[] { "Worked" }));

        // Restore into a fresh database and read it back.
        using var other = new ApiTestFactory();
        var otherClient = other.CreateClientWithKey(ApiTestFactory.AliceKey);
        (await otherClient.PostAsJsonAsync("/api/backup/restore", backup)).StatusCode.Should().Be(HttpStatusCode.OK);

        var restored = (await otherClient.GetFromJsonAsync<Backup>("/api/backup"))!;
        restored.Should().BeEquivalentTo(backup);
    }

    [Fact]
    public async Task Restore_ReplacesWhatWasThere()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await client.PostAsJsonAsync("/api/events", new CreateEventRequest(Description: "Before restore"));
        var snapshot = new Backup(
            [new User(ApiTestFactory.AliceUserId)],
            [],
            [new EventRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                null, "From backup", null, null, null, false)]);

        (await client.PostAsJsonAsync("/api/backup/restore", snapshot)).StatusCode.Should().Be(HttpStatusCode.OK);

        var events = await client.GetFromJsonAsync<List<EventRecord>>("/api/events");
        events!.Select(e => e.Description).Should().Equal("From backup");
        events!.Single().Tags.Should().BeEmpty("a backup from before tags existed has none");
    }

    [Fact]
    public async Task Restore_WithAnEventWhoseTypeIsMissing_ReturnsBadRequest_AndChangesNothing()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await client.PostAsJsonAsync("/api/events", new CreateEventRequest(Description: "Still here"));
        var snapshot = new Backup(
            [new User(ApiTestFactory.AliceUserId)],
            [],
            [new EventRecord(Guid.NewGuid(), ApiTestFactory.AliceUserId, DateTime.UtcNow, Guid.NewGuid(), "x", null, null, null, false)]);

        (await client.PostAsJsonAsync("/api/backup/restore", snapshot)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await client.GetFromJsonAsync<List<EventRecord>>("/api/events"))!.Single().Description.Should().Be("Still here");
    }

    [Fact]
    public async Task Restore_WithoutRecords_ReturnsBadRequest()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PostAsJsonAsync("/api/backup/restore", new Backup(null, null, null));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
    [Fact]
    public async Task Restore_RoundTripsAdminFlags()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            [new User(ApiTestFactory.AliceUserId, true), new User(ApiTestFactory.BobUserId, true)],
            [],
            []));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        backup!.Users!.Should().OnlyContain(u => u.isAdmin == true);
    }

    [Fact]
    public async Task Restore_OfABackupWithoutAdminFlags_KeepsCurrentFlags()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        // alice is admin (Admin:InitialUser). A backup from before admins has no isAdmin.
        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            [new User(ApiTestFactory.AliceUserId), new User(ApiTestFactory.BobUserId)],
            [],
            []));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        var users = backup!.Users!.ToDictionary(u => u.UserId);
        users[ApiTestFactory.AliceUserId].isAdmin.Should().BeTrue();
        users[ApiTestFactory.BobUserId].isAdmin.Should().BeFalse();
    }

    private static readonly User[] AliceAndBob =
        { new(ApiTestFactory.AliceUserId), new(ApiTestFactory.BobUserId) };

    [Fact]
    public async Task Restore_RoundTripsManages()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            AliceAndBob, Array.Empty<EventTypeRecord>(), Array.Empty<EventRecord>(),
            Manages: new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");

        backup!.Manages.Should().Equal(new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId));
    }

    [Fact]
    public async Task Restore_ReplacesManages()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await client.PostAsJsonAsync("/api/backup/restore", new Backup(AliceAndBob, Array.Empty<EventTypeRecord>(), Array.Empty<EventRecord>(),
            Manages: new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(AliceAndBob, Array.Empty<EventTypeRecord>(), Array.Empty<EventRecord>(),
            Manages: Array.Empty<ManagesRecord>()));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");
        backup!.Manages.Should().BeEmpty();
    }

    [Fact]
    public async Task Restore_OfABackupWithoutManages_KeepsCurrentRelationships()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await client.PostAsJsonAsync("/api/backup/restore", new Backup(AliceAndBob, Array.Empty<EventTypeRecord>(), Array.Empty<EventRecord>(),
            Manages: new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        // Raw JSON in the pre-"manages" shape: no manages property at all.
        var json = $$"""
            {
              "users": [ { "userId": "{{ApiTestFactory.AliceUserId}}" }, { "userId": "{{ApiTestFactory.BobUserId}}" } ],
              "eventTypes": [],
              "events": []
            }
            """;
        var response = await client.PostAsync("/api/backup/restore",
            new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");
        backup!.Manages.Should().Equal(new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId));
    }

    [Fact]
    public async Task Restore_DropsManagesForUsersNotInTheBackup()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        await client.PostAsJsonAsync("/api/backup/restore", new Backup(
            new[] { new User(ApiTestFactory.AliceUserId) }, Array.Empty<EventTypeRecord>(), Array.Empty<EventRecord>(),
            Manages: new[] { new ManagesRecord(ApiTestFactory.AliceUserId, ApiTestFactory.BobUserId) }));

        var backup = await client.GetFromJsonAsync<Backup>("/api/backup");
        backup!.Manages.Should().BeEmpty();
    }
}
