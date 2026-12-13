using System.Net;
using System.Net.Http.Json;
using Api.Controllers.Models;
using AwesomeAssertions;

namespace Tests.Integration;

public class EventsApiTests : IDisposable
{
    private readonly ApiTestFactory _factory = new();
    private readonly HttpClient _alice;

    public EventsApiTests()
    {
        _alice = _factory.CreateClientWithKey(ApiTestFactory.AliceKey);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task GetEvents_WithoutApiKey_ReturnsUnauthorized()
    {
        var response = await _factory.CreateClientWithKey(null).GetAsync("/api/events");

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task LogATypeWithAQuantity_StoresTheTypesNameQuantityAndNotes()
    {
        var type = await EventTypesApiTests.Create(_alice, new CreateEventTypeRequest("Took laxative", true, "pills"));
        var occurredAt = new DateTime(2026, 12, 5, 7, 45, 0, DateTimeKind.Utc);

        var logged = await Log(new CreateEventRequest(type.EventTypeId, Quantity: 2, Notes: "with breakfast", OccurredAt: occurredAt));

        logged.Description.Should().Be("Took laxative");
        logged.EventTypeId.Should().Be(type.EventTypeId);
        logged.Quantity.Should().Be(2);
        logged.Notes.Should().Be("with breakfast");
        logged.OccurredAt.Should().Be(occurredAt);
    }

    [Fact]
    public async Task LogWithoutATime_UsesNow()
    {
        var before = DateTime.UtcNow.AddSeconds(-1);

        var logged = await Log(new CreateEventRequest(Description: "Felt dizzy"));

        logged.OccurredAt.Should().BeOnOrAfter(before).And.BeOnOrBefore(DateTime.UtcNow.AddSeconds(1));
        logged.EventTypeId.Should().BeNull();
        logged.Quantity.Should().BeNull();
    }

    [Fact]
    public async Task RenamingAType_DoesNotChangeEventsAlreadyLogged()
    {
        var type = await EventTypesApiTests.Create(_alice, new CreateEventTypeRequest("Was constipated"));
        await Log(new CreateEventRequest(type.EventTypeId));

        await _alice.PutAsJsonAsync($"/api/event-types/{type.EventTypeId}",
            new UpdateEventTypeRequest("Constipated", false, null, type.SortOrder, false));

        var events = await _alice.GetFromJsonAsync<List<EventRecord>>("/api/events");
        events!.Single().Description.Should().Be("Was constipated");
    }

    [Theory]
    [InlineData(true, null)]   // a type with a quantity needs one
    [InlineData(true, 0)]      // ... of at least 1
    [InlineData(false, 1)]     // a type without a quantity takes none
    public async Task LogWithTheWrongQuantity_ReturnsBadRequest(bool hasQuantity, int? quantity)
    {
        var type = await EventTypesApiTests.Create(_alice, new CreateEventTypeRequest("Type", hasQuantity));

        var response = await _alice.PostAsJsonAsync("/api/events", new CreateEventRequest(type.EventTypeId, Quantity: quantity));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData("Pizza", "Pizza")]
    [InlineData("  ", null)]   // blank text is stored as none
    [InlineData(null, null)]   // text is optional
    public async Task LogATypeWithText_StoresTheTextSeparatelyFromTheNotes(string? text, string? expected)
    {
        var type = await EventTypesApiTests.Create(_alice, new CreateEventTypeRequest("Ate", HasText: true));

        var logged = await Log(new CreateEventRequest(type.EventTypeId, Text: text, Notes: "late"));

        logged.Text.Should().Be(expected);
        logged.Notes.Should().Be("late");
        logged.Description.Should().Be("Ate");
    }

    [Fact]
    public async Task LogTextForATypeWithoutText_OrAFreeTextEvent_ReturnsBadRequest()
    {
        var type = await EventTypesApiTests.Create(_alice, new CreateEventTypeRequest("Was constipated"));

        (await _alice.PostAsJsonAsync("/api/events", new CreateEventRequest(type.EventTypeId, Text: "x")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _alice.PostAsJsonAsync("/api/events", new CreateEventRequest(Description: "Headache", Text: "x")))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LogAFreeTextEventWithoutText_ReturnsBadRequest()
    {
        var response = await _alice.PostAsJsonAsync("/api/events", new CreateEventRequest(Description: " "));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LogAnArchivedOrAnotherUsersType_ReturnsBadRequest()
    {
        var archived = await EventTypesApiTests.Create(_alice, new CreateEventTypeRequest("Archived"));
        await _alice.DeleteAsync($"/api/event-types/{archived.EventTypeId}");
        var bobs = await EventTypesApiTests.Create(
            _factory.CreateClientWithKey(ApiTestFactory.BobKey), new CreateEventTypeRequest("Bob's"));

        (await _alice.PostAsJsonAsync("/api/events", new CreateEventRequest(archived.EventTypeId)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await _alice.PostAsJsonAsync("/api/events", new CreateEventRequest(bobs.EventTypeId)))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task LogWithTags_StoresThemTidied_AndChangingTheTypesTagsLeavesThemAlone()
    {
        var type = await EventTypesApiTests.Create(_alice, new CreateEventTypeRequest("Poo", Tags: ["Wet", "Dry"]));

        var logged = await Log(new CreateEventRequest(type.EventTypeId, Tags: [" Wet ", "Difficult", "WET", ""]));

        logged.Tags.Should().Equal(new[] { "Wet", "Difficult" }, "a tag needn't be one the type offers");

        await _alice.PutAsJsonAsync($"/api/event-types/{type.EventTypeId}",
            new UpdateEventTypeRequest("Poo", false, null, type.SortOrder, false, Tags: ["Soggy"]));

        var events = await _alice.GetFromJsonAsync<List<EventRecord>>("/api/events");
        events!.Single().Tags.Should().Equal("Wet", "Difficult");
    }

    [Fact]
    public async Task LogAFreeTextEventWithTags_StoresThem_AndWithoutTags_HasNone()
    {
        var tagged = await Log(new CreateEventRequest(Description: "Headache", Tags: ["Bad"]));
        var untagged = await Log(new CreateEventRequest(Description: "Felt dizzy"));

        tagged.Tags.Should().Equal("Bad");
        untagged.Tags.Should().BeEmpty();
    }

    [Fact]
    public async Task LogWithATooLongTag_ReturnsBadRequest()
    {
        var response = await _alice.PostAsJsonAsync("/api/events",
            new CreateEventRequest(Description: "Headache", Tags: [new string('x', 51)]));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Delete_RemovesTheEventFromTheList()
    {
        var keep = await Log(new CreateEventRequest(Description: "Keep"));
        var remove = await Log(new CreateEventRequest(Description: "Logged in error"));

        (await _alice.DeleteAsync($"/api/events/{remove.EventId}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var events = await _alice.GetFromJsonAsync<List<EventRecord>>("/api/events");
        events!.Select(e => e.EventId).Should().Equal(keep.EventId);
    }

    [Fact]
    public async Task Events_AreSeparatePerUser()
    {
        var bob = _factory.CreateClientWithKey(ApiTestFactory.BobKey);
        var alices = await Log(new CreateEventRequest(Description: "Alice's"));

        (await bob.GetFromJsonAsync<List<EventRecord>>("/api/events")).Should().BeEmpty();
        await bob.DeleteAsync($"/api/events/{alices.EventId}");
        (await _alice.GetFromJsonAsync<List<EventRecord>>("/api/events")).Should().ContainSingle();
    }

    private async Task<EventRecord> Log(CreateEventRequest request)
    {
        var response = await _alice.PostAsJsonAsync("/api/events", request);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<EventRecord>())!;
    }
}
