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
using UAI.ZeroVP.DTO;

namespace UAI.ZeroVP.Tests.Integration;

/// <summary>
/// Integration tests for the priority filter
/// on the HTTP API (GET /api/todos?priority=...).
/// </summary>
public class PriorityFilterApiTests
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

    private static async Task<TodoItemDto> CreateTodoAsync(
        HttpClient client,
        string title,
        string priority,
        string userId = "test-user")
    {
        using var response = await client.PostAsJsonAsync(
            "/api/todos",
            new { title, priority, userId });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var created = await response.Content.ReadFromJsonAsync<TodoItemDto>(JsonOptions);
        Assert.NotNull(created);
        return created;
    }

    private static async Task CompleteTodoAsync(HttpClient client, Guid id)
    {
        using var response = await client.PostAsync($"/api/todos/{id}/complete", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static async Task<List<TodoItemDto>> GetTodosAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var items = await response.Content.ReadFromJsonAsync<List<TodoItemDto>>(JsonOptions);
        Assert.NotNull(items);
        return items;
    }

    [Fact]
    public async Task GetAll_WithPriorityHigh_ReturnsOnlyHighPriorityTodos()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Low task", "Low");
        await CreateTodoAsync(client, "Normal task", "Normal");
        var high1 = await CreateTodoAsync(client, "High task 1", "High");
        var high2 = await CreateTodoAsync(client, "High task 2", "High");

        var items = await GetTodosAsync(client, "/api/todos?priority=High");

        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(TodoPriority.High, item.Priority));
        Assert.Equal(
            new[] { high1.Id, high2.Id }.Order(),
            items.Select(item => item.Id).Order());
    }

    [Fact]
    public async Task GetAll_WithPriorityUserIdAndIsCompleted_CombinesFilters()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Karel high open", "High", "karel");
        var karelHighDone = await CreateTodoAsync(client, "Karel high done", "High", "karel");
        await CreateTodoAsync(client, "Karel low open", "Low", "karel");
        var karelLowDone = await CreateTodoAsync(client, "Karel low done", "Low", "karel");
        await CreateTodoAsync(client, "Jana high open", "High", "jana");
        var janaHighDone = await CreateTodoAsync(client, "Jana high done", "High", "jana");

        await CompleteTodoAsync(client, karelHighDone.Id);
        await CompleteTodoAsync(client, karelLowDone.Id);
        await CompleteTodoAsync(client, janaHighDone.Id);

        var open = await GetTodosAsync(
            client, "/api/todos?priority=High&userId=karel&isCompleted=false");
        var done = await GetTodosAsync(
            client, "/api/todos?priority=High&userId=karel&isCompleted=true");
        var allKarelHigh = await GetTodosAsync(
            client, "/api/todos?priority=High&userId=karel");

        Assert.Equal("Karel high open", Assert.Single(open).Title);
        Assert.Equal("Karel high done", Assert.Single(done).Title);
        Assert.Equal(
            new[] { "Karel high done", "Karel high open" },
            allKarelHigh.Select(item => item.Title).Order());
    }

    [Fact]
    public async Task GetAll_PriorityWithNoMatches_ReturnsEmptyList()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Normal task 1", "Normal");
        await CreateTodoAsync(client, "Normal task 2", "Normal");

        var items = await GetTodosAsync(client, "/api/todos?priority=Low");

        Assert.Empty(items);
    }

    [Fact]
    public async Task GetAll_WithoutPriority_ReturnsAllPriorities()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Low task", "Low");
        await CreateTodoAsync(client, "Normal task", "Normal");
        await CreateTodoAsync(client, "High task", "High");

        var items = await GetTodosAsync(client, "/api/todos");

        Assert.Equal(
            new[] { TodoPriority.High, TodoPriority.Normal, TodoPriority.Low },
            items.Select(item => item.Priority));
    }
}
