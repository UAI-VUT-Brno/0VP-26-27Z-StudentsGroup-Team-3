using Serilog;
using System.Text.Json.Serialization;
using Microsoft.OpenApi;
using ModelContextProtocol.AspNetCore;
using UAI.ZeroVP.API.Hosting;
using UAI.ZeroVP.API.Mcp;
using UAI.ZeroVP.Data.DependencyInjection;
using UAI.ZeroVP.DTO.Requests;

var builder = WebApplication.CreateBuilder(args);

// Performance tests use a local temporary file.
// Normal application runs store logs in the local user profile.
// The path can be overridden via Serilog:FilePath configuration.
var isLoadTest = builder.Environment.IsEnvironment("LoadTest");

var logFilePath = isLoadTest
    ? Path.Combine(Path.GetTempPath(), "zerovp-loadtest-.txt")
    : builder.Configuration["Serilog:FilePath"]
        ?? Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "UAI.ZeroVP",
            "logs",
            "log-.txt");

var loggerConfiguration = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override(
        "Microsoft",
        Serilog.Events.LogEventLevel.Warning)
    .WriteTo.File(
        logFilePath,
        rollingInterval: RollingInterval.Day);

// Keep console logging for local development.
// Avoids additional overhead during load tests and in production.
if (builder.Environment.IsDevelopment())
{
    loggerConfiguration.WriteTo.Console();
}

Log.Logger = loggerConfiguration.CreateLogger();

builder.Host.UseSerilog();

// --- Services -------------------------------------------------------------

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        // Serialize enums as strings for readability in curl and Swagger.
        options.JsonSerializerOptions.Converters.Add(
            new JsonStringEnumConverter());
    });

// The OpenAPI generator reads the minimal API JSON options, not the MVC ones.
// Without this, Swagger documents enums as integers although the API uses strings.
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(
        new JsonStringEnumConverter()));

// Standardized error responses using ProblemDetails (RFC 9457).
builder.Services.AddProblemDetails();

// Time abstraction registered as a singleton service across DI.
builder.Services.AddSingleton(TimeProvider.System);

// Version and start time are captured once; the instance is resolved before app.Run().
var apiVersion = builder.Configuration["Api:Version"] ?? "v1";
builder.Services.AddSingleton(sp => new ApplicationRuntimeInfo(
    sp.GetRequiredService<TimeProvider>().GetUtcNow(), apiVersion));

// In-memory storage for load tests; persistent JSON storage otherwise.
if (isLoadTest)
{
    builder.Services.AddInMemoryTodoData(options =>
    {
        options.SeedSampleData = false;
    });
}
else
{
    builder.Services.AddJsonFileTodoData(options =>
        builder.Configuration
            .GetSection(
                UAI.ZeroVP.Data.Json.JsonFileTodoOptions.SectionName)
            .Bind(options));

    // Fail fast: load and validate the storage before serving requests.
    builder.Services.AddHostedService<JsonStorageStartupCheck>();
}

// Application availability endpoint.
builder.Services.AddHealthChecks();

// OpenAPI document generator (.NET 10 Microsoft.AspNetCore.OpenApi).
builder.Services.AddOpenApi(options =>
{
    // Align generated schemas with existing request validation.
    // The generator does not mark value-type properties validated only by
    // [Range] as required (RepeatCount, Version), although requests without
    // them fail validation. Add any new required value-type property here.
    // FirstDueAtUtc is nullable only to detect a missing value; [Required]
    // makes it mandatory, so it is documented as a plain string.
    options.AddSchemaTransformer((schema, context, cancellationToken) =>
    {
        if (context.JsonTypeInfo.Type == typeof(CreateRecurringTodoRequest))
        {
            schema.Required ??= new HashSet<string>();
            schema.Required.Add("repeatCount");

            if (schema.Properties is not null &&
                schema.Properties.TryGetValue("firstDueAtUtc", out var property) &&
                property is OpenApiSchema dueDateSchema)
            {
                dueDateSchema.Type = JsonSchemaType.String;
            }
        }

        if (context.JsonTypeInfo.Type == typeof(UpdateTodoItemRequest))
        {
            schema.Required ??= new HashSet<string>();
            schema.Required.Add("version");
        }

        return Task.CompletedTask;
    });

    // Keep these descriptions consistent with the XML documentation
    // <param name="request"> of the corresponding TodosController actions.
    options.AddOperationTransformer((operation, context, cancellationToken) =>
    {
        // HTTP 204 never has a response body, regardless of controller-level Produces.
        if (operation.Responses is not null &&
            operation.Responses.TryGetValue("204", out var noContent) &&
            noContent is OpenApiResponse response)
        {
            response.Content?.Clear();
        }

        var routeValues = context.Description.ActionDescriptor.RouteValues;

        // Document the canonical response media types of the REST API.
        if (routeValues.TryGetValue("controller", out var todoControllerName) &&
            string.Equals(todoControllerName, "Todos", StringComparison.Ordinal) &&
            operation.Responses is not null)
        {
            foreach (var entry in operation.Responses)
            {
                var mediaType = entry.Key switch
                {
                    "200" or "201" => "application/json",
                    "400" or "404" or "409" or "415" => "application/problem+json",
                    _ => null
                };

                if (mediaType is not null &&
                    entry.Value is OpenApiResponse todoResponse &&
                    todoResponse.Content is not null &&
                    todoResponse.Content.TryGetValue("application/json", out var jsonMedia))
                {
                    todoResponse.Content.Clear();
                    todoResponse.Content[mediaType] = jsonMedia;
                }
            }
        }

        if (operation.RequestBody is OpenApiRequestBody requestBody &&
            routeValues.TryGetValue("controller", out var controllerName) &&
            controllerName == "Todos" &&
            routeValues.TryGetValue("action", out var actionName))
        {
            requestBody.Description = actionName switch
            {
                "Create" => "Todo creation parameters.",
                "Repeat" => "Weekly recurrence creation parameters.",
                "Update" => "Updated todo values and expected version.",
                _ => requestBody.Description
            };
        }

        return Task.CompletedTask;
    });

    options.AddDocumentTransformer((document, context, cancellationToken) =>
    {
        document.Info = new OpenApiInfo
        {
            Title = "UAI.ZeroVP – ToDo API",
            Version = apiVersion,
            Description = "Sample ToDo API for Docker learning purposes. " +
                          "Supports persistent JSON storage, shared access " +
                          "across multiple API instances, and optimistic concurrency."
        };

        // Health checks are not discovered automatically by API Explorer.
        var healthPath = new OpenApiPathItem();

        healthPath.AddOperation(HttpMethod.Get, new OpenApiOperation
        {
            Summary = "Checks API availability.",
            Description = "Returns the current health status of the API instance.",
            Responses = new OpenApiResponses
            {
                ["200"] = new OpenApiResponse
                {
                    Description = "The API is healthy or degraded.",
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["text/plain"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String
                            }
                        }
                    }
                },
                ["503"] = new OpenApiResponse
                {
                    Description = "The API is unhealthy.",
                    Content = new Dictionary<string, OpenApiMediaType>
                    {
                        ["text/plain"] = new OpenApiMediaType
                        {
                            Schema = new OpenApiSchema
                            {
                                Type = JsonSchemaType.String
                            }
                        }
                    }
                }
            }
        });

        document.Paths["/health"] = healthPath;

        return Task.CompletedTask;
    });
});

builder.Services.AddEndpointsApiExplorer();

// Register MCP services before building the application.
// MCP requires both Development and explicit configuration.
var mcpEnabled = builder.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("Mcp:Enabled");

if (mcpEnabled)
{
    var mcpJsonOptions = new System.Text.Json.JsonSerializerOptions(
        System.Text.Json.JsonSerializerDefaults.Web)
    {
        TypeInfoResolver =
            new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver()
    };

    mcpJsonOptions.Converters.Add(new JsonStringEnumConverter());

    builder.Services.AddMcpServer()
        .WithHttpTransport(options =>
        {
            options.SessionMode = HttpServerSessionMode.Stateless;
        })
        .WithTools<TodoTools>(serializerOptions: mcpJsonOptions);
}

var app = builder.Build();

// Capture the start time now, not on the first /api/info request.
app.Services.GetRequiredService<ApplicationRuntimeInfo>();

app.UseSerilogRequestLogging();

// Swagger can be enabled explicitly, including in containers.
var swaggerEnabled = app.Configuration.GetValue(
    "Swagger:Enabled",
    app.Environment.IsDevelopment());

// --- HTTP pipeline --------------------------------------------------------

// No HTTPS redirection: TLS termination is handled by a reverse proxy.
app.UseExceptionHandler();
app.UseStatusCodePages();

if (swaggerEnabled)
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "UAI.ZeroVP – ToDo API v1");
        options.RoutePrefix = "swagger";
        options.DocumentTitle = "UAI.ZeroVP – ToDo API";
    });
}

app.MapHealthChecks("/health");
app.MapControllers();

if (mcpEnabled)
{
    app.MapMcp("/mcp");
}

// Redirect to Swagger when enabled, otherwise to the todos endpoint.
app.MapGet("/", () =>
        Results.Redirect(swaggerEnabled ? "/swagger" : "/api/todos"))
    .ExcludeFromDescription();

app.Run();

/// <summary>
/// Entry point exposed for ASP.NET Core integration testing.
/// </summary>
public partial class Program { }
