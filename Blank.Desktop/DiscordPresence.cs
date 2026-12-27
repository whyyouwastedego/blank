using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;
using System.Threading.Channels;

// Project names, file paths and document contents never enter the RPC layer.
internal enum WorkspaceView { Library, Board, Note, Graph }

internal sealed class DiscordPresence : IDisposable
{
    internal const string ApplicationId = "1586717116252553280";
    const int Handshake = 0, Frame = 1, Close = 2, Ping = 3, Pong = 4;
    readonly long started = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    readonly Channel<WorkspaceView> changes = Channel.CreateBounded<WorkspaceView>(
        new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    readonly CancellationTokenSource stop = new();
    WorkspaceView? last;
    Task worker;
    bool disposed;

    internal byte[] Activity(WorkspaceView view) => JsonSerializer.SerializeToUtf8Bytes(new
    {
        cmd = "SET_ACTIVITY",
        args = new
        {
            pid = Environment.ProcessId,
            activity = new
            {
                details = view switch
                {
                    WorkspaceView.Board => "Работает на доске",
                    WorkspaceView.Note => "Работает с заметкой",
                    WorkspaceView.Graph => "Изучает граф связей",
                    _ => "Выбирает проект"
                },
                timestamps = new { start = started },
                assets = new { large_image = "blank", large_text = "Blank." }
            }
        },
        nonce = Guid.NewGuid().ToString()
    });

    internal void Show(WorkspaceView view)
    {
        if (disposed || last == view) return;
        last = view;
        changes.Writer.TryWrite(view);
        worker ??= Task.Run(() => Run(stop.Token));
    }

    async Task Run(CancellationToken token)
    {
        current = await changes.Reader.ReadAsync(token);
        while (!token.IsCancellationRequested)
        {
            try
            {
                for (int i = 0; i < 10; i++)
                {
                    using var pipe = new NamedPipeClientStream(".", $"discord-ipc-{i}", PipeDirection.InOut,
                        PipeOptions.Asynchronous, System.Security.Principal.TokenImpersonationLevel.Identification);
                    try { await pipe.ConnectAsync(100, token); }
                    catch (TimeoutException) { continue; }
                    await Session(pipe, token);
                    break;
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or TimeoutException or JsonException or InvalidOperationException)
            {
                // Discord is optional and can restart while Blank is open.
                System.Diagnostics.Debug.WriteLine(e.Message);
            }
            await Task.Delay(TimeSpan.FromSeconds(5), token);
        }
    }

    internal event Action<JsonElement> Acknowledged;

    // Only the background worker touches this value. Keep it across reconnects.
    WorkspaceView current;
    async Task Session(Stream pipe, CancellationToken token)
    {
        using var session = CancellationTokenSource.CreateLinkedTokenSource(token);
        var ct = session.Token;
        try
        {
            session.CancelAfter(TimeSpan.FromSeconds(10));
            await Send(pipe, Handshake, JsonSerializer.SerializeToUtf8Bytes(new { v = 1, client_id = ApplicationId }), ct);
            var ready = await Receive(pipe, ct);
            if (!ready.TryGetProperty("evt", out var evt) || evt.GetString() != "READY") return;
            session.CancelAfter(Timeout.InfiniteTimeSpan);
            while (changes.Reader.TryRead(out var newer)) current = newer;
            await Send(pipe, Frame, Activity(current), ct);
            var incoming = Receive(pipe, ct);
            var changed = changes.Reader.WaitToReadAsync(ct).AsTask();
            while (!ct.IsCancellationRequested)
            {
                if (await Task.WhenAny(incoming, changed) == incoming)
                {
                    var message = await incoming;
                    if (message.TryGetProperty("evt", out var kind) && kind.GetString() == "ERROR") return;
                    if (message.TryGetProperty("cmd", out var command) && command.GetString() == "SET_ACTIVITY"
                        && message.TryGetProperty("data", out var data)) Acknowledged?.Invoke(data);
                    incoming = Receive(pipe, ct);
                }
                else
                {
                    if (!await changed) return;
                    // Coalesce rapid tab changes, keeping only the most recent screen.
                    await Task.Delay(750, ct);
                    if (changes.Reader.TryRead(out var next) && next != current)
                    {
                        current = next;
                        await Send(pipe, Frame, Activity(current), ct);
                    }
                    changed = changes.Reader.WaitToReadAsync(ct).AsTask();
                }
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
        finally { session.Cancel(); }
    }

    static async Task Send(Stream pipe, int op, byte[] body, CancellationToken token)
    {
        var packet = new byte[8 + body.Length];
        BinaryPrimitives.WriteInt32LittleEndian(packet, op);
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(4), body.Length);
        body.CopyTo(packet, 8);
        await pipe.WriteAsync(packet, token);
    }

    static async Task<JsonElement> Receive(Stream pipe, CancellationToken token)
    {
        var header = new byte[8];
        while (true)
        {
            await pipe.ReadExactlyAsync(header, token);
            int op = BinaryPrimitives.ReadInt32LittleEndian(header);
            int size = BinaryPrimitives.ReadInt32LittleEndian(header.AsSpan(4));
            if (op == Close || size is < 0 or > 1024 * 1024) throw new IOException("Invalid or closed Discord pipe");
            var body = new byte[size];
            await pipe.ReadExactlyAsync(body, token);
            if (op == Ping) await Send(pipe, Pong, body, token);
            else if (op == Frame) return JsonSerializer.Deserialize<JsonElement>(body);
        }
    }

    // Disconnecting the IPC session removes its activity from Discord.
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        stop.Cancel();
        if (worker == null) stop.Dispose();
        else _ = worker.ContinueWith(_ => stop.Dispose(), TaskScheduler.Default);
    }
}
