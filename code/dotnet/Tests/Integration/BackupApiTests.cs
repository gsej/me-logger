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
            new CreateEventTypeRequest("Took laxative", true, "pills", DefaultQuantity: 2, HasText: true, TextLabel: "Which?"));
        var logged = await client.PostAsJsonAsync("/api/events",
            new CreateEventRequest(type.EventTypeId, Quantity: 2, Text: "Senna", Notes: "n"));
        var deleted = (await (await client.PostAsJsonAsync("/api/events", new CreateEventRequest(Description: "oops")))
            .Content.ReadFromJsonAsync<EventRecord>())!;
        await client.DeleteAsync($"/api/events/{deleted.EventId}");
        await client.DeleteAsync($"/api/event-types/{type.EventTypeId}");
        logged.EnsureSuccessStatusCode();

        var backup = (await client.GetFromJsonAsync<Backup>("/api/backup"))!;
        backup.EventTypes.Should().ContainSingle(t => t.Archived);
        backup.Events.Should().HaveCount(2).And.Contain(e => e.Deleted).And.Contain(e => e.Text == "Senna");
        backup.EventTypes!.Single().Should().Match<EventTypeRecord>(t =>
            t.DefaultQuantity == 2 && t.HasText && t.TextLabel == "Which?");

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
}
