namespace AppUpdate;

// Takes the next part of a reply's body; false stops the transfer with UpdateError.WriteFailed.
public delegate bool BodySink(ReadOnlySpan<byte> data);

// A GET by the request rules of UPDATE-PROTOCOL.md: https, or plain http to this machine; redirects only to https,
// or from this machine to plain http on this machine.
public interface IUpdateTransport
{
    // The body of url into sink, at most maxBytes of it, all within limit. progress gets the bytes received so far.
    TransferResult Get(string url, long maxBytes, TimeSpan limit, BodySink sink, CancelFlag? cancel = null,
        Action<long>? progress = null);
}

// Set by one thread to stop a transfer that another runs; the transfer stops at its next step.
public sealed class CancelFlag
{
    volatile bool set;

    public bool IsSet => set;

    public void Set() => set = true;
}

// How a transfer or a download ended.
public sealed class TransferResult
{
    public static readonly TransferResult Done = new(UpdateError.None, null, null);

    TransferResult(UpdateError error, string? detail, DateTimeOffset? retryAt)
    {
        Error = error;
        Detail = detail;
        RetryAt = retryAt;
    }

    public UpdateError Error { get; }
    // For the log: the system's message, the status code, the sizes or digests that differ.
    public string? Detail { get; }
    // RateLimited: when the server takes the next request.
    public DateTimeOffset? RetryAt { get; }
    public bool Succeeded => Error == UpdateError.None;

    public static TransferResult Failed(UpdateError error, string? detail = null, DateTimeOffset? retryAt = null) =>
        new(error, detail, retryAt);
}
