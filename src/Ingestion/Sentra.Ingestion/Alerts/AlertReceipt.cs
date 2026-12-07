namespace Sentra.Ingestion.Alerts;

/// <summary>What happened to a posted alert. Both outcomes are successes for the caller.</summary>
internal enum AlertReceiptStatus
{
    Accepted,
    AlreadyReceived,
}

/// <summary>The answer to an alert post.</summary>
internal sealed record AlertReceipt(AlertReceiptStatus Status);
