using Azure;
using Azure.Communication.Email;

namespace PizzaExpress.Cloud.Guard.Adapters;

/// <summary>
/// Sends plain-text email through Azure Communication Services Email with an Azure-managed sender domain, signing in with
/// the host's managed identity (<c>DefaultAzureCredential</c>); no keys or connection strings. The identity needs the
/// "Communication and Email Service Owner" role on the Communication Services resource, assigned directly to it (not through
/// a group); Task 4 assigns it. The sender address (<c>DoNotReply@&lt;guid&gt;.azurecomm.net</c>) and the owner's address are
/// settings, never committed. Not unit-tested (it needs Azure); see the live tests.
/// </summary>
public sealed class AcsEmailTransport : IEmailTransport
{
    private readonly EmailClient _client;
    private readonly string _sender;
    private readonly string _recipient;

    public AcsEmailTransport(EmailClient client, string senderAddress, string recipientAddress)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentException.ThrowIfNullOrWhiteSpace(senderAddress);
        ArgumentException.ThrowIfNullOrWhiteSpace(recipientAddress);
        _client = client;
        _sender = senderAddress;
        _recipient = recipientAddress;
    }

    public async Task SendAsync(string subject, string plainText, CancellationToken cancellationToken)
    {
        var message = new EmailMessage(_sender, _recipient, new EmailContent(subject) { PlainText = plainText });
        var operation = await _client.SendAsync(WaitUntil.Completed, message, cancellationToken);
        if (operation.Value.Status != EmailSendStatus.Succeeded)
        {
            throw new InvalidOperationException($"Communication Services did not deliver the email (status {operation.Value.Status}).");
        }
    }
}
