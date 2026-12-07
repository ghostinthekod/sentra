using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace Sentra.ServiceDefaults;

/// <summary>The OpenAPI description of an HTTP API, from which the web app generates its client types.</summary>
public static class ApiDescription
{
    public static IServiceCollection AddSentraApiDescription(this IServiceCollection services) =>
        services
            // A number is a number: without this the description says every number may also be a string.
            // It also means a request with a number written as a string is refused. No endpoint takes a number yet.
            .ConfigureHttpJsonOptions(json => json.SerializerOptions.NumberHandling = JsonNumberHandling.Strict)
            .AddOpenApi(options => options.AddDocumentTransformer((document, _, _) =>
        {
            // The address the description was asked at says nothing about where the API is reached,
            // and leaving it out keeps the description the same wherever it is generated.
            document.Servers?.Clear();
            return Task.CompletedTask;
        }));

    /// <summary>Serves the description at /openapi/v1.json.</summary>
    public static WebApplication MapSentraApiDescription(this WebApplication app)
    {
        app.MapOpenApi();
        return app;
    }
}
