namespace AIApp.Business;

public interface IChatService
{
    Task<string> GetReplyAsync(string message, CancellationToken cancellationToken);

    IAsyncEnumerable<string> GetReplyStreamAsync(string message, CancellationToken cancellationToken);
}