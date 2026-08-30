using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace MMO.Core.Networking;

public sealed class NetworkConnection : IDisposable, IAsyncDisposable
{
    public const int MaxPacketSize = 64 * 1024;
    private const int HeaderSize = sizeof(int);

    private readonly TcpClient client;
    private readonly NetworkStream stream;
    private readonly SemaphoreSlim sendLock = new(1, 1);
    private int closed;

    public int ConnectionId { get; }
    public bool IsClosed => Volatile.Read(ref closed) != 0;
    public IPEndPoint? RemoteEndPoint { get; }

    public NetworkConnection(int connectionId, TcpClient client)
    {
        ArgumentNullException.ThrowIfNull(client);
        ConnectionId = connectionId;
        this.client = client;
        stream = client.GetStream();
        RemoteEndPoint = client.Client.RemoteEndPoint as IPEndPoint;
    }

    public Task SendAsync<T>(T message, CancellationToken cancellationToken = default) =>
        SendPacketAsync(PacketSerializer.CreatePacket(message), cancellationToken);

    public Task SendAsync<T>(T message, string? requestId, CancellationToken cancellationToken = default) =>
        SendPacketAsync(PacketSerializer.CreatePacket(message, requestId), cancellationToken);

    public async Task SendPacketAsync(NetworkPacket packet, CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);

        byte[] payload = PacketSerializer.SerializePacket(packet);
        ValidatePacketLength(payload.Length);

        byte[] header = new byte[HeaderSize];
        BinaryPrimitives.WriteInt32BigEndian(header, payload.Length);

        await sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(IsClosed, this);
            await stream.WriteAsync(header, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(payload, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            sendLock.Release();
        }
    }

    public async Task<byte[]?> ReceiveAsync(CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(IsClosed, this);

        byte[] header = new byte[HeaderSize];
        if (!await ReadExactAsync(header, cancellationToken).ConfigureAwait(false))
            return null;

        int length = BinaryPrimitives.ReadInt32BigEndian(header);
        ValidatePacketLength(length);

        byte[] payload = new byte[length];
        return await ReadExactAsync(payload, cancellationToken).ConfigureAwait(false)
            ? payload
            : null;
    }

    private async Task<bool> ReadExactAsync(Memory<byte> buffer, CancellationToken cancellationToken)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int received = await stream.ReadAsync(buffer[offset..], cancellationToken).ConfigureAwait(false);
            if (received == 0)
                return false;

            offset += received;
        }

        return true;
    }

    private static void ValidatePacketLength(int length)
    {
        if (length <= 0 || length > MaxPacketSize)
            throw new InvalidDataException($"Packet length {length} is outside the allowed range (1-{MaxPacketSize} bytes).");
    }

    public void Close()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0)
            return;

        client.Dispose();
    }

    public void Dispose()
    {
        Close();
        sendLock.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        Close();
        await stream.DisposeAsync().ConfigureAwait(false);
        sendLock.Dispose();
    }
}
