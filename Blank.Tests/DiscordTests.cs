using System.IO.Pipes;
using System.Text.Json;

internal static class DiscordTests
{
    // Test both missing and valid acknowledgements without a real account or Discord.
    internal static async Task CheckSession()
    {
        var name = "blank-test-" + Guid.NewGuid().ToString("N");
        using var server = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using var client = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        var ct = timeout.Token;
        var connected = server.WaitForConnectionAsync(ct);
        await client.ConnectAsync(ct);
        await connected;

        async Task<JsonElement> Read(int opcode)
        {
            var header = new byte[8];
            await server.ReadExactlyAsync(header, ct);
            if (BitConverter.ToInt32(header) != opcode) throw new Exception("Discord opcode");
            var data = new byte[BitConverter.ToInt32(header, 4)];
            await server.ReadExactlyAsync(data, ct);
            return JsonSerializer.Deserialize<JsonElement>(data);
        }
        async Task Send(object payload)
        {
            var body = JsonSerializer.SerializeToUtf8Bytes(payload);
            await server.WriteAsync(BitConverter.GetBytes(1), ct);
            await server.WriteAsync(BitConverter.GetBytes(body.Length), ct);
            await server.WriteAsync(body, ct);
        }

        using var rpc = new DiscordPresence();
        int confirmed = 0;
        rpc.Acknowledged += _ => confirmed++;
        var run = rpc.Session(client, ct);
        var hello = await Read(0);
        if (hello.GetProperty("client_id").GetString() != DiscordPresence.ApplicationId) throw new Exception("Discord ID");
        await Send(new { evt = "READY" });
        var packet = await Read(1);
        var nonce = packet.GetProperty("nonce").GetString();
        var data = new { application_id = DiscordPresence.ApplicationId };
        await Send(new { cmd = "SET_ACTIVITY", nonce = "stale", data });
        await Send(new { cmd = "SET_ACTIVITY", nonce, data = new { application_id = "other" } });
        await Send(new { cmd = "SET_ACTIVITY", nonce, data });
        await Send(new { evt = "ERROR" });
        await run.WaitAsync(ct);
        if (confirmed != 1 || rpc.Status != "Discord принял статус") throw new Exception("Discord acknowledgement");
        Console.WriteLine("Local RPC handshake and acknowledgement OK");
    }
}
