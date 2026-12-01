using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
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
/// Integration tests for priority filtering on the HTTP API
/// (GET /api/todos?priority=...).
/// </summary>
public class PriorityTodoApiTests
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
        string? userId = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/todos",
            new { title, priority, userId });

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
    public async Task GetAll_WithPriorityHigh_ReturnsOnlyHighPriorityTodos()
    {
        // Arrange
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Low task", "Low");
        await CreateTodoAsync(client, "Normal task", "Normal");
        var high1 = await CreateTodoAsync(client, "High task 1", "High");
        var high2 = await CreateTodoAsync(client, "High task 2", "High");

        // Act
        var items = await GetTodosAsync(client, "/api/todos?priority=High");

        // Assert
        Assert.Equal(2, items.Count);
        Assert.All(items, item => Assert.Equal(TodoPriority.High, item.Priority));
        Assert.Contains(items, item => item.Id == high1.Id);
        Assert.Contains(items, item => item.Id == high2.Id);
    }

    [Fact]
    public async Task GetAll_WithoutPriority_ReturnsTodosOfAllPriorities()
    {
        // Arrange
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Low task", "Low");
        await CreateTodoAsync(client, "Normal task", "Normal");
        await CreateTodoAsync(client, "High task", "High");

        // Act
        var items = await GetTodosAsync(client, "/api/todos");

        // Assert
        Assert.Equal(3, items.Count);
        Assert.Equal(
            new[] { TodoPriority.High, TodoPriority.Normal, TodoPriority.Low },
            items.Select(item => item.Priority).ToArray());
    }

    [Fact]
    public async Task GetAll_WithPriorityUserIdAndIsCompleted_CombinesFilters()
    {
        // Arrange
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Karel high open", "High", "karel");
        var karelHighDone = await CreateTodoAsync(client, "Karel high done", "High", "karel");
        await CreateTodoAsync(client, "Karel low open", "Low", "karel");
        await CreateTodoAsync(client, "Jana high open", "High", "jana");

        var completeResponse = await client.PostAsync($"/api/todos/{karelHighDone.Id}/complete", null);
        Assert.Equal(HttpStatusCode.OK, completeResponse.StatusCode);

        // Act
        var open = await GetTodosAsync(client, "/api/todos?priority=High&userId=karel&isCompleted=false");
        var done = await GetTodosAsync(client, "/api/todos?priority=High&userId=karel&isCompleted=true");

        // Assert
        Assert.Equal("Karel high open", Assert.Single(open).Title);
        Assert.Equal("Karel high done", Assert.Single(done).Title);
    }

    [Fact]
    public async Task GetAll_PriorityWithoutMatches_ReturnsEmptyList()
    {
        // Arrange
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Normal task 1", "Normal");
        await CreateTodoAsync(client, "Normal task 2", "Normal");

        // Act
        var items = await GetTodosAsync(client, "/api/todos?priority=Low");

        // Assert
        Assert.Empty(items);
    }

    [Theory]
    [InlineData("Urgent")]
    [InlineData("5")]
    public async Task GetAll_InvalidPriority_ReturnsValidationProblemDetails(string priority)
    {
        // Arrange
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        await CreateTodoAsync(client, "Normal task", "Normal");

        // Act
        using var response = await client.GetAsync($"/api/todos?priority={Uri.EscapeDataString(priority)}");

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        // TodosController is annotated with [Produces("application/json")],
        // which also applies to the automatic ValidationProblemDetails response.
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        var node = JsonNode.Parse(await response.Content.ReadAsStringAsync());
        var problem = Assert.IsType<JsonObject>(node);

        Assert.Equal(400, problem["status"]!.GetValue<int>());
        Assert.False(string.IsNullOrWhiteSpace(problem["title"]?.GetValue<string>()));

        var errors = Assert.IsType<JsonObject>(problem["errors"]);
        var priorityError = Assert.Single(
            errors,
            error => string.Equals(error.Key, "priority", StringComparison.OrdinalIgnoreCase));
        var messages = Assert.IsType<JsonArray>(priorityError.Value);

        Assert.NotEmpty(messages);
        Assert.All(
            messages,
            message => Assert.False(string.IsNullOrWhiteSpace(message?.GetValue<string>())));
    }
}
