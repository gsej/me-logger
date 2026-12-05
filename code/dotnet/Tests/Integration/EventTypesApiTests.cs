using System.Net;
using System.Net.Http.Json;
using Api.Controllers.Models;
using AwesomeAssertions;

namespace Tests.Integration;

public class EventTypesApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task GetEventTypes_WithoutApiKey_ReturnsUnauthorized()
    {
        var response = await _factory.CreateClientWithKey(null).GetAsync("/api/event-types");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Create_AddsTypesToTheEndOfTheList()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var laxative = await Create(client, new CreateEventTypeRequest("Took laxative", true, "pills"));
        var constipated = await Create(client, new CreateEventTypeRequest("Was constipated", false, "ignored"));

        var types = await client.GetFromJsonAsync<List<EventTypeRecord>>("/api/event-types");
        types!.Select(t => t.Name).Should().Equal("Took laxative", "Was constipated");
        laxative.QuantityLabel.Should().Be("pills");
        laxative.UserId.Should().Be(ApiTestFactory.AliceUserId);
        constipated.QuantityLabel.Should().BeNull("a type without a quantity has no label");
        constipated.SortOrder.Should().BeGreaterThan(laxative.SortOrder);
    }

    [Fact]
    public async Task DefaultQuantityAndText_AreKept_AndClearedWhenTurnedOff()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        var type = await Create(client,
            new CreateEventTypeRequest("Ate", true, "portions", DefaultQuantity: 2, HasText: true, TextLabel: "What?"));

        type.DefaultQuantity.Should().Be(2);
        type.HasText.Should().BeTrue();
        type.TextLabel.Should().Be("What?");

        await client.PutAsJsonAsync($"/api/event-types/{type.EventTypeId}",
            new UpdateEventTypeRequest("Ate", false, "portions", type.SortOrder, false, DefaultQuantity: 3, HasText: false, TextLabel: "What?"));

        var updated = await client.GetFromJsonAsync<EventTypeRecord>($"/api/event-types/{type.EventTypeId}");
        updated!.HasQuantity.Should().BeFalse();
        updated.QuantityLabel.Should().BeNull();
        updated.DefaultQuantity.Should().BeNull("a type without a quantity has no default");
        updated.HasText.Should().BeFalse();
        updated.TextLabel.Should().BeNull("a type without text has no text label");
    }

    [Fact]
    public async Task Create_WithADefaultQuantityBelowOne_ReturnsBadRequest()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PostAsJsonAsync("/api/event-types",
            new CreateEventTypeRequest("Took laxative", true, DefaultQuantity: 0));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithTheNameOfAnActiveType_ReturnsConflict()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        await Create(client, new CreateEventTypeRequest("Was constipated"));

        var response = await client.PostAsJsonAsync("/api/event-types", new CreateEventTypeRequest(" was CONSTIPATED "));

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_WithABlankName_ReturnsBadRequest()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);

        var response = await client.PostAsJsonAsync("/api/event-types", new CreateEventTypeRequest("  "));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Delete_ArchivesTheType_AndUpdateCanRestoreIt()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        var type = await Create(client, new CreateEventTypeRequest("Was constipated"));

        (await client.DeleteAsync($"/api/event-types/{type.EventTypeId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await client.GetFromJsonAsync<List<EventTypeRecord>>("/api/event-types")).Should().BeEmpty();
        var all = await client.GetFromJsonAsync<List<EventTypeRecord>>("/api/event-types?includeArchived=true");
        all!.Should().ContainSingle(t => t.EventTypeId == type.EventTypeId && t.Archived);

        var restore = await client.PutAsJsonAsync($"/api/event-types/{type.EventTypeId}",
            new UpdateEventTypeRequest(type.Name, false, null, type.SortOrder, false));
        restore.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetFromJsonAsync<List<EventTypeRecord>>("/api/event-types")).Should().ContainSingle();
    }

    [Fact]
    public async Task Update_ChangesTheFieldsAndOrder()
    {
        var client = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        var first = await Create(client, new CreateEventTypeRequest("First"));
        var second = await Create(client, new CreateEventTypeRequest("Second"));

        await client.PutAsJsonAsync($"/api/event-types/{second.EventTypeId}",
            new UpdateEventTypeRequest("Second, renamed", true, "mg", first.SortOrder - 1, false));

        var types = await client.GetFromJsonAsync<List<EventTypeRecord>>("/api/event-types");
        types!.Select(t => t.Name).Should().Equal("Second, renamed", "First");
        types![0].HasQuantity.Should().BeTrue();
        types![0].QuantityLabel.Should().Be("mg");
    }

    [Fact]
    public async Task Types_AreSeparatePerUser()
    {
        var alice = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
        var bob = _factory.CreateClientWithKey(ApiTestFactory.BobKey);
        var alices = await Create(alice, new CreateEventTypeRequest("Alice's"));

        (await bob.GetFromJsonAsync<List<EventTypeRecord>>("/api/event-types")).Should().BeEmpty();
        (await bob.PutAsJsonAsync($"/api/event-types/{alices.EventTypeId}",
            new UpdateEventTypeRequest("Bob's now", false, null, 0, false))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    internal static async Task<EventTypeRecord> Create(HttpClient client, CreateEventTypeRequest request)
    {
        var response = await client.PostAsJsonAsync("/api/event-types", request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<EventTypeRecord>())!;
    }
}
