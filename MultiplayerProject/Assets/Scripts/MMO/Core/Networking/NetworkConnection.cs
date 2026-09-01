using System;
using System.IO;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

namespace MMO.Unity.Core.Networking
{
    internal sealed class NetworkConnection : IDisposable
    {
        public const int MaxPacketSize = 64 * 1024;

        private readonly TcpClient client;
        private readonly NetworkStream stream;
        private readonly SemaphoreSlim sendLock = new SemaphoreSlim(1, 1);
        private int closed;

        public bool IsClosed => Volatile.Read(ref closed) != 0;

        public NetworkConnection(TcpClient client)
        {
            this.client = client ?? throw new ArgumentNullException(nameof(client));
            stream = client.GetStream();
        }

        public Task SendAsync<T>(T message, string requestId, CancellationToken cancellationToken)
        {
            return SendPacketAsync(PacketSerializer.CreatePacket(message, requestId), cancellationToken);
        }

        public async Task SendPacketAsync(NetworkPacket packet, CancellationToken cancellationToken)
        {
            if (IsClosed) throw new ObjectDisposedException(nameof(NetworkConnection));
            byte[] payload = PacketSerializer.SerializePacket(packet);
            ValidateLength(payload.Length);

            byte[] header =
            {
                (byte)(payload.Length >> 24),
                (byte)(payload.Length >> 16),
                (byte)(payload.Length >> 8),
                (byte)payload.Length
            };

            await sendLock.WaitAsync(cancellationToken);
            try
            {
                if (IsClosed) throw new ObjectDisposedException(nameof(NetworkConnection));
                await stream.WriteAsync(header, 0, header.Length, cancellationToken);
                await stream.WriteAsync(payload, 0, payload.Length, cancellationToken);
            }
            finally
            {
                sendLock.Release();
            }
        }

        public async Task<byte[]> ReceiveAsync(CancellationToken cancellationToken)
        {
            byte[] header = new byte[4];
            if (!await ReadExactAsync(header, cancellationToken)) return null;

            int length = (header[0] << 24) | (header[1] << 16) | (header[2] << 8) | header[3];
            ValidateLength(length);

            byte[] payload = new byte[length];
            return await ReadExactAsync(payload, cancellationToken) ? payload : null;
        }

        private async Task<bool> ReadExactAsync(byte[] buffer, CancellationToken cancellationToken)
        {
            int offset = 0;
            while (offset < buffer.Length)
            {
                int received = await stream.ReadAsync(buffer, offset, buffer.Length - offset, cancellationToken);
                if (received == 0) return false;
                offset += received;
            }
            return true;
        }

        private static void ValidateLength(int length)
        {
            if (length <= 0 || length > MaxPacketSize)
                throw new InvalidDataException($"Packet length {length} is outside the allowed range.");
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref closed, 1) != 0) return;
            client.Close();
            sendLock.Dispose();
        }
    }
}
