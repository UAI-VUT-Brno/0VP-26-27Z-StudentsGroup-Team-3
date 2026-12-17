using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UAI.ZeroVP.Data.Abstractions;
using UAI.ZeroVP.Data.InMemory;
using UAI.ZeroVP.DTO.Responses;

namespace UAI.ZeroVP.Tests.Integration;

/// <summary>
/// Integration tests for user identification and "My Tasks" filtering
/// on the HTTP API (GET /api/todos?userId=...).
/// </summary>
public class UserTodoApiTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private static WebApplicationFactory<Program> CreateFactory()
    {
        return new WebApplicationFactory<Program>()
            .WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");

                builder.ConfigureTestServices(services =>
                {
                    services.RemoveAll<ITodoRepository>();

                    services.AddSingleton<ITodoRepository>(
                        new InMemoryTodoRepository(
                            new InMemoryTodoOptions
                            {
                                SeedSampleData = false
                            }));
                });
            });
    }

    private static async Task<TodoItemDto> CreateTodoAsync(HttpClient client, string title, Guid userId)
    {
        var response = await client.PostAsJsonAsync(
            "/api/todos",
            new { title, priority = "Normal", userId });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);
        return created;
    }

    private static async Task<List<TodoItemDto>> GetTodosAsync(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<TodoItemDto>>(JsonOptions);
        Assert.NotNull(items);
        return items;
    }

    [Fact]
    public async Task Create_WithUserId_ReturnsUserId()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var created = await CreateTodoAsync(client, "Karel task", TestUsers.Karel);

        Assert.Equal(TestUsers.Karel, created.UserId);
    }

    [Fact]
    public async Task GetAll_WithUserId_ReturnsOnlyTodosOfThatUser()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Karel task 1", TestUsers.Karel);
        await CreateTodoAsync(client, "Karel task 2", TestUsers.Karel);
        await CreateTodoAsync(client, "Jana task", TestUsers.Jana);
        await CreateTodoAsync(client, "Third user task", Guid.NewGuid());

        var items = await GetTodosAsync(client, $"/api/todos?userId={TestUsers.Karel}");

        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(TestUsers.Karel, item.UserId));
    }

    [Fact]
    public async Task GetAll_WithUserIdAndIsCompleted_CombinesFilters()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Karel open", TestUsers.Karel);
        var karelDone = await CreateTodoAsync(client, "Karel done", TestUsers.Karel);
        await CreateTodoAsync(client, "Jana open", TestUsers.Jana);

        var completeResponse = await client.PostAsync($"/api/todos/{karelDone.Id}/complete", null);
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);

        var open = await GetTodosAsync(client, $"/api/todos?userId={TestUsers.Karel}&isCompleted=false");
        var done = await GetTodosAsync(client, $"/api/todos?userId={TestUsers.Karel}&isCompleted=true");

        Assert.Equal("Karel open", Assert.Single(open).Title);
        Assert.Equal("Karel done", Assert.Single(done).Title);
    }

    [Fact]
    public async Task GetAll_WithoutUserIdFilter_ReturnsAllOwners()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var legacyResponse = await client.PostAsJsonAsync(
            "/api/todos", new { title = "Legacy client task", priority = "Normal" });
        Assert.Equal(HttpStatusCode.BadRequest, legacyResponse.StatusCode);
        await CreateTodoAsync(client, "Jana task", TestUsers.Jana);

        await CreateTodoAsync(client, "Karel task", TestUsers.Karel);

        var all = await GetTodosAsync(client, "/api/todos");
        var emptyFilter = await GetTodosAsync(client, "/api/todos?userId=");

        Assert.Equal(2, all.Count);
        Assert.Equal(2, emptyFilter.Count);
    }

    [Fact]
    public async Task GetAll_UnknownUserId_ReturnsEmptyList()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Karel task", TestUsers.Karel);

        var items = await GetTodosAsync(client, $"/api/todos?userId={Guid.NewGuid()}");

        Assert.Empty(items);
    }

    [Theory]
    [InlineData("nobody")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task GetAll_InvalidUserId_Returns400(string userId)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await client.GetAsync($"/api/todos?userId={userId}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Create_TooLongUserId_Returns400()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/todos",
            new { title = "Task", priority = "Normal", userId = new string('x', 101) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Writes_WithMissingOwner_Return400()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var created = await CreateTodoAsync(client, "Original", TestUsers.Default);
        using var create = await client.PostAsJsonAsync("/api/todos", new { title = "New" });
        using var repeat = await client.PostAsJsonAsync("/api/todos/repeat", new
        {
            title = "Weekly", firstDueAtUtc = "2026-12-01T10:00:00Z", repeatCount = 1
        });
        using var update = await client.PutAsJsonAsync($"/api/todos/{created.Id}", new
        {
            title = "Changed", version = created.Version
        });
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, repeat.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Equal(created, Assert.Single(await GetTodosAsync(client, "/api/todos")));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task Writes_WithInvalidOwner_Return400(string? owner)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        var created = await CreateTodoAsync(client, "Original", TestUsers.Default);
        using var create = await client.PostAsJsonAsync("/api/todos", new { title = "New", userId = owner });
        using var repeat = await client.PostAsJsonAsync("/api/todos/repeat", new
        {
            title = "Weekly", userId = owner, firstDueAtUtc = "2026-12-01T10:00:00Z", repeatCount = 1
        });
        using var update = await client.PutAsJsonAsync($"/api/todos/{created.Id}", new
        {
            title = "Changed", userId = owner, version = created.Version
        });
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, repeat.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
        Assert.Equal(created, Assert.Single(await GetTodosAsync(client, "/api/todos")));
    }

    [Fact]
    public async Task RestResponses_UseCorrectMediaTypes()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var created = await CreateTodoAsync(
            client, "Media type test", TestUsers.Default);

        var missingId = Guid.NewGuid();

        using var success = await client.GetAsync("/api/todos");

        using var badRequest = await client.PostAsJsonAsync(
            "/api/todos", new { title = "Missing owner" });

        using var notFound = await client.GetAsync(
            $"/api/todos/{missingId}");

        using var deleteNotFound = await client.DeleteAsync(
            $"/api/todos/{missingId}");

        using var unknownRoute = await client.GetAsync(
            "/api/non-existent-route");

        using var conflict = await client.PutAsJsonAsync(
            $"/api/todos/{created.Id}",
            new
            {
                title = "Conflicting update",
                userId = TestUsers.Default,
                version = created.Version + 1
            });

        using var invalidContent = new StringContent(
            "title=Test",
            System.Text.Encoding.UTF8,
            "text/plain");

        using var unsupportedMedia = await client.PostAsync(
            "/api/todos", invalidContent);

        Assert.Equal(HttpStatusCode.OK, success.StatusCode);
        Assert.Equal(
            "application/json",
            success.Content.Headers.ContentType?.MediaType);

        AssertProblem(badRequest, HttpStatusCode.BadRequest);
        AssertProblem(notFound, HttpStatusCode.NotFound);
        AssertProblem(deleteNotFound, HttpStatusCode.NotFound);
        AssertProblem(unknownRoute, HttpStatusCode.NotFound);
        AssertProblem(conflict, HttpStatusCode.Conflict);
        AssertProblem(
            unsupportedMedia,
            HttpStatusCode.UnsupportedMediaType);

        static void AssertProblem(
            HttpResponseMessage response,
            HttpStatusCode expectedStatus)
        {
            Assert.Equal(expectedStatus, response.StatusCode);

            Assert.Equal(
                "application/problem+json",
                response.Content.Headers.ContentType?.MediaType);
        }
    }

    [Fact]
    public async Task Update_ChangesUserId()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var created = await CreateTodoAsync(client, "Shared task", TestUsers.Karel);

        var updateResponse = await client.PutAsJsonAsync(
            $"/api/todos/{created.Id}",
            new
            {
                title = "Shared task",
                priority = "Normal",
                isCompleted = false,
                userId = TestUsers.Jana,
                version = created.Version
            });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var karel = await GetTodosAsync(client, $"/api/todos?userId={TestUsers.Karel}");
        var jana = await GetTodosAsync(client, $"/api/todos?userId={TestUsers.Jana}");

        Assert.Empty(karel);
        Assert.Equal(created.Id, Assert.Single(jana).Id);
    }

    [Fact]
    public async Task Repeat_WithUserId_AssignsUserToAllOccurrences()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(
            "/api/todos/repeat",
            new
            {
                title = "Weekly report",
                priority = "Normal",
                userId = TestUsers.Karel,
                firstDueAtUtc = "2026-11-02T09:00:00Z",
                repeatCount = 2
            });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var items = await GetTodosAsync(client, $"/api/todos?userId={TestUsers.Karel}");

        Assert.Equal(3, items.Count);
    }
}
