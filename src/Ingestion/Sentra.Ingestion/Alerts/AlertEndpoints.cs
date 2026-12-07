using Microsoft.AspNetCore.Http.HttpResults;
using Sentra.Contracts;

namespace Sentra.Ingestion.Alerts;

internal static class AlertEndpoints
{
    public static IEndpointRouteBuilder MapAlertEndpoints(this IEndpointRouteBuilder routes)
    {
        var alerts = routes.MapGroup("/tenants/{tenantId}/alerts");
        alerts.MapPost("/", PostAsync);
        return routes;
    }

    private static async Task<Results<Accepted<AlertReceipt>, Ok<AlertReceipt>, ValidationProblem>> PostAsync(
        string tenantId, PostAlertRequest request, ReceiveAlertHandler handler, CancellationToken ct)
    {
        if (!TenantId.IsValid(tenantId))
        {
            return TypedResults.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(tenantId)] = [$"A tenant id is not blank and has at most {TenantId.MaxLength} characters."],
            });
        }

        var receipt = new AlertReceipt(await handler.HandleAsync(new TenantId(tenantId), request, ct));
        return receipt.Status == AlertReceiptStatus.Accepted
            ? TypedResults.Accepted((string?)null, receipt)
            : TypedResults.Ok(receipt);
    }
}
